using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace QingTodo
{
    internal sealed partial class Widget
    {
        private Border dragRow, marker;
        private bool dragging;
        private Point dragStart;
        private Todo nextItem;
        private Priority dropPriority;
        private readonly DispatcherTimer dragScroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };

        private void Render()
        {
            rows.Children.Clear();
            int done = board.Items.Count(x => x.Done);
            int left = board.Items.Count - done;
            bool expanded = board.Expanded && done > 0;
            if (done == 0) board.Expanded = false;
            doneCount = done;
            Get<TextBlock>("CountDone").Text = "已完成  " + done;
            Get<TextBlock>("Chevron").Text = expanded ? "\uE70E" : "\uE70D";
            ButtonFor("Completed").ToolTip = expanded ? "收起已完成" : "查看已完成";
            Get<TextBlock>("EmptyText").Text = left == 0 && !expanded ? (done > 0 ? "全部完成" : "暂无待办") : "";
            UpdateEditor();
            if (left > 0)
            {
                var groups = board.Items.Where(t => !t.Done).ToLookup(t => t.Priority);
                foreach (var priority in Order)
                {
                    var items = groups[priority];
                    AddHeader(priority, items.Count());
                    if (!board.Collapsed.Contains(priority))
                        foreach (var item in items) AddRow(item);
                }
            }
            if (expanded)
            {
                AddHeader(null,done);
                foreach (var item in board.Items.Where(t => t.Done)) AddRow(item);
            }
            FitRows();
        }

        private void IntoView(Todo item)
        {
            var row = rows.Children.OfType<Border>().FirstOrDefault(el => el.Tag == item);
            if (row == null) return;
            scroller.UpdateLayout();
            row.BringIntoView();
        }

        private Button ActionButton(string glyph, string description, Action action)
        {
            var button = new Button { Style = (Style)Window.FindResource("Glyph"),
                Content = glyph, Width = 26, Height = 27, FontSize = 13, ToolTip = description };
            AutomationProperties.SetName(button,description);
            button.Click += delegate { action(); };
            return button;
        }

        private void AddRow(Todo item)
        {
            var row = new Border { CornerRadius = new CornerRadius(8), Tag = item, Background = Brushes.Transparent,
                BorderThickness = new Thickness(0,2,0,2), Padding = new Thickness(6,3,6,3) };
            var line = new DockPanel();
            row.Child = line;
            var check = new Button { Style = (Style)Window.FindResource("Check"),
                Tag = item.Done ? "done" : "open", ToolTip = item.Done ? "恢复待办" : "标为完成" };
            AutomationProperties.SetName(check, check.ToolTip + " " + item.Text);
            check.Click += delegate {
                item.Done = !item.Done;
                if (!item.Done) board.SetCollapsed(item.Priority, false);
                Change();
                if (!item.Done) IntoView(item);
            };
            line.Children.Add(check);
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            bool hasNotes = !String.IsNullOrWhiteSpace(item.Notes);
            var remove = ActionButton("\uE74D", "删除", delegate { Remove(item); });
            remove.Foreground = ColorFor("Delete");
            actions.Children.Add(remove);
            var details = ActionButton(hasNotes ? "\uE8A5" : "\uE76C", "查看详情", delegate { OpenDetails(item); });
            details.FontSize = hasNotes ? 13 : 11;
            if (hasNotes) details.Foreground = ColorFor("Accent");
            AutomationProperties.SetName(details, "查看详情 " + item.Text);
            actions.Children.Add(details);
            DockPanel.SetDock(actions,Dock.Right);
            line.Children.Add(actions);

            var text = new TextBlock { Text = item.Text, TextWrapping = TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 14.5,
                Background = Brushes.Transparent, Padding = new Thickness(6,5,5,5),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = ColorFor(item.Done ? "Muted" : "Ink"),
                Cursor = Cursors.Hand, ToolTip = item.Done ? "点击查看详情" : "单击查看详情，右键改组，拖动排序" };
            if (item.Done) text.TextDecorations = TextDecorations.Strikethrough;
            line.Children.Add(text);
            Action highlight = delegate {
                bool active = row.IsMouseOver || row.IsKeyboardFocusWithin;
                remove.Opacity = active ? 1 : 0;
                remove.IsHitTestVisible = active;
                details.Opacity = active || hasNotes ? 1 : 0;
                row.Background = active ? ColorFor("Hover") : Brushes.Transparent;
            };
            row.MouseEnter += delegate { highlight(); };
            row.MouseLeave += delegate { highlight(); };
            row.IsKeyboardFocusWithinChanged += delegate { highlight(); };
            highlight();
            row.PreviewMouseRightButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                e.Handled = true;
                PriorityMenu(row, item.Priority, true, p => AssignPriority(item,p)).IsOpen = true;
            };

            text.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                dragStart = e.GetPosition(scroller);
                if (text.CaptureMouse()) dragRow = row;
                e.Handled = true;
            };
            text.MouseMove += delegate(object sender, MouseEventArgs e) {
                if (dragRow != row || e.LeftButton != MouseButtonState.Pressed) return;
                Point point = e.GetPosition(scroller);
                if (!dragging && Math.Abs(point.Y - dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                dragging = true;
                if (item.Done) return;
                row.Opacity = .5;
                if (point.Y < 20 || point.Y > scroller.ActualHeight - 20) dragScroll.Start();
                else dragScroll.Stop();
                MarkDrop(row, e.GetPosition(rows).Y);
            };
            text.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                if (dragRow != row) return;
                bool move = dragging && !item.Done && new Rect(scroller.RenderSize).Contains(e.GetPosition(scroller));
                if (move) MarkDrop(row, e.GetPosition(rows).Y);
                move = move && marker != null;
                bool open = !dragging && new Rect(text.RenderSize).Contains(e.GetPosition(text));
                Todo target = nextItem;
                Priority destination = dropPriority;
                text.ReleaseMouseCapture();
                if (move && board.MoveBefore(item,target,destination)) { Change(); IntoView(item); }
                else if (open) OpenDetails(item);
                e.Handled = true;
            };
            text.LostMouseCapture += delegate {
                dragRow = null;
                nextItem = null;
                dragging = false;
                row.Opacity = 1;
                dragScroll.Stop();
                ClearMarker();
            };
            rows.Children.Add(row);
        }

        private void ScrollWhileDragging(object sender, EventArgs args)
        {
            if (dragRow == null || !dragging) { dragScroll.Stop(); return; }
            var point = Mouse.GetPosition(scroller);
            if (!new Rect(scroller.RenderSize).Contains(point)) return;
            int dy = point.Y < 20 ? -12 : (point.Y > scroller.ActualHeight - 20 ? 12 : 0);
            if (dy == 0) return;
            scroller.ScrollToVerticalOffset(scroller.VerticalOffset + dy);
            scroller.UpdateLayout();
            MarkDrop(dragRow, Mouse.GetPosition(rows).Y);
        }

        private void ClearMarker()
        {
            if (marker == null) return;
            if (marker.Tag is Priority) marker.Background = Brushes.Transparent;
            else
            {
                marker.BorderBrush = Brushes.Transparent;
                marker.BorderThickness = new Thickness(0,2,0,2);
                marker.Padding = new Thickness(6,3,6,3);
            }
            marker = null;
            nextItem = null;
        }

        // A header is a drop target even when its group is empty or folded. A drop inside
        // the list instead uses the midpoints of visible tasks in that group only.
        private void MarkDrop(Border row, double y)
        {
            ClearMarker();
            var children = rows.Children.OfType<Border>();
            Border header = null;
            foreach (var child in children)
            {
                double top = child.TranslatePoint(new Point(),rows).Y;
                if (top > y) break;
                if (child.Tag == null || (child.Tag is Todo && ((Todo)child.Tag).Done)) return;
                if (child.Tag is Priority) header = child;
            }
            if (header == null) return;
            dropPriority = (Priority)header.Tag;
            if (y < header.TranslatePoint(new Point(0,header.ActualHeight),rows).Y ||
                board.Collapsed.Contains(dropPriority))
            {
                marker = header;
                marker.Background = ColorFor("Hover");
                nextItem = board.Items.FirstOrDefault(t => !t.Done && t != row.Tag && t.Priority == dropPriority);
                return;
            }
            foreach (var other in children)
            {
                var target = other.Tag as Todo;
                if (other == row || target == null || target.Done || target.Priority != dropPriority) continue;
                marker = other;
                double middle = other.TranslatePoint(new Point(0, other.ActualHeight / 2), rows).Y;
                if (y < middle) { nextItem = target; break; }
            }
            if (marker == null) return;
            marker.BorderThickness = nextItem != null ? new Thickness(0,2,0,0) : new Thickness(0,0,0,2);
            marker.Padding = nextItem != null ? new Thickness(6,3,6,5) : new Thickness(6,5,6,3);
            marker.BorderBrush = ColorFor("Accent");
        }
    }
}
