using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace QingTodo
{
    internal sealed partial class Widget
    {
        private static readonly Priority[] Order = { Priority.Important, Priority.Normal, Priority.Later };
        private Priority newPriority = Priority.Normal;

        private static string PriorityName(Priority priority)
        {
            if (priority == Priority.Important) return "重要";
            if (priority == Priority.Later) return "稍后";
            return "普通";
        }

        private Brush PriorityColor(Priority priority)
        {
            if (priority == Priority.Important) return ColorFor("Accent");
            if (priority == Priority.Later) return ColorFor("Later");
            return ColorFor("Ink");
        }

        private static TextBlock Arrow(bool closed)
        {
            return new TextBlock {
                Text = closed ? "\uE76C" : "\uE70D", FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 10, FontWeight = FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center
            };
        }

        private void LabelPriority(Button button, Priority priority)
        {
            var contents = new StackPanel { Orientation = Orientation.Horizontal };
            contents.Children.Add(new TextBlock { Text = PriorityName(priority), Margin = new Thickness(0,0,7,0) });
            contents.Children.Add(Arrow(false));
            button.Content = contents;
            button.Foreground = PriorityColor(priority);
            AutomationProperties.SetName(button, "重要程度，" + PriorityName(priority));
        }

        private void SetUpPriorities()
        {
            var add = ButtonFor("NewPriority");
            add.Click += delegate {
                var menu = PriorityMenu(add, newPriority, false, SelectNewPriority);
                menu.Closed += delegate { entry.Focus(); };
                menu.IsOpen = true;
            };
            var change = ButtonFor("DetailPriority");
            change.Click += delegate {
                var item = current;
                if (item == null) return;
                PriorityMenu(change, item.Priority, false, p => AssignPriority(item,p)).IsOpen = true;
            };
        }

        private ContextMenu PriorityMenu(FrameworkElement source, Priority selected, bool byMouse, Action<Priority> pick)
        {
            var menu = StyledMenu(source, byMouse);
            foreach (var p in Order)
            {
                var option = new MenuItem {
                    Header = PriorityName(p), IsChecked = p == selected, Foreground = PriorityColor(p),
                    Style = (Style)Window.FindResource("MenuOption")
                };
                option.Click += delegate { pick(p); };
                menu.Items.Add(option);
            }
            return menu;
        }

        private void SelectNewPriority(Priority priority)
        {
            newPriority = priority;
            LabelPriority(ButtonFor("NewPriority"), priority);
            UpdateEditor();
        }

        private void AssignPriority(Todo item, Priority priority)
        {
            if (item.Priority == priority || !board.Items.Contains(item)) return;
            if (current == item)
            {
                if (!SaveNote()) return;
                item.Priority = priority;
                LabelPriority(ButtonFor("DetailPriority"), priority);
                saveStatus.Text = Persist() ? "已保存" : "保存失败";
            }
            else
            {
                // Preserve the user's place while they sort a long list by right-clicking.
                item.Priority = priority;
                Change();
            }
        }

        private void AddHeader(Priority? priority, int count)
        {
            bool completed = !priority.HasValue;
            bool closed = !completed && board.Collapsed.Contains(priority.Value);
            var header = new Border { Tag = priority, Height = 34, CornerRadius = new CornerRadius(7),
                Background = Brushes.Transparent, Padding = new Thickness(5,1,4,1) };
            var line = new DockPanel();
            header.Child = line;
            string name = completed ? "已完成" : PriorityName(priority.Value);
            var add = ActionButton("\uE710", "添加到“" + name + "”", delegate {
                SelectNewPriority(priority.Value);
                entry.Focus();
            });
            if (completed) add.Visibility = Visibility.Hidden;
            add.FontSize = 12;
            add.Width = 30;
            add.Opacity = 0;
            DockPanel.SetDock(add,Dock.Right);
            line.Children.Add(add);
            var toggle = new Button {
                Padding = new Thickness(11,0,7,0), HorizontalContentAlignment = HorizontalAlignment.Stretch,
                ToolTip = completed ? "收起已完成" : (closed ? "展开" : "折叠") + name + "，也可将待办拖到这里"
            };
            AutomationProperties.SetName(toggle, (closed ? "展开" : "折叠") + name + "，" + count + " 项");
            var label = new DockPanel();
            var arrow = Arrow(closed);
            arrow.Margin = new Thickness(0,0,10,0);
            arrow.Foreground = ColorFor("Muted");
            label.Children.Add(arrow);
            label.Children.Add(new TextBlock {
                Text = name, Foreground = completed ? ColorFor("Muted") : PriorityColor(priority.Value),
                FontFamily = (FontFamily)Window.FindResource("Serif"),
                FontSize = 14, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center
            });
            label.Children.Add(new TextBlock {
                Text = count.ToString(), FontFamily = new FontFamily("Segoe UI"), FontSize = 12,
                FontWeight = FontWeights.Normal, Foreground = ColorFor("Muted"),
                Margin = new Thickness(9,1,11,0), VerticalAlignment = VerticalAlignment.Center
            });
            label.Children.Add(new Border { Background = ColorFor("Rule"), Height = 1, VerticalAlignment = VerticalAlignment.Center });
            toggle.Content = label;
            toggle.Click += delegate {
                if (completed) board.Expanded = false;
                else board.SetCollapsed(priority.Value, !closed);
                Change();
                // When unfolding the last section, keep its header and first row in sight.
                if (closed && count > 0)
                    IntoView(board.Items.First(t => !t.Done && t.Priority == priority.Value));
            };
            line.Children.Add(toggle);
            Action revealAdd = delegate { add.Opacity = header.IsMouseOver || header.IsKeyboardFocusWithin ? 1 : 0; };
            header.MouseEnter += delegate { revealAdd(); };
            header.MouseLeave += delegate { revealAdd(); };
            header.IsKeyboardFocusWithinChanged += delegate { revealAdd(); };
            rows.Children.Add(header);
        }
    }
}
