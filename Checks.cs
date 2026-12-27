using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QingTodo
{
    internal static class Checks
    {
        static int count;
        static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
            Console.WriteLine("PASS " + message);
            ++count;
        }

        [STAThread]
        public static int Main()
        {
            string temp = Path.Combine(Path.GetTempPath(), "QingTodo_" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new Store(temp);
                var board = store.Load();
                Check(board.Items.Count == 0 && !board.Pinned, "empty, unpinned first run");
                File.WriteAllText(store.FileName, "{\"Items\":[{\"Text\":\"旧任务\",\"Done\":true}],\"Left\":210,\"Top\":55,\"Width\":350,\"Height\":340}");
                var old = store.Load();
                Check(old.Items[0].Priority == Priority.Normal && old.Collapsed.Count == 0, "old tasks default to normal with all groups open");
                Check(old.Items[0].Text == "旧任务" && old.Items[0].Done && old.Items[0].Notes == null && old.Left == 210 && old.Height == 340,
                    "read an existing pre-notes list without migration or loss");
                Check(board.Add(" \t\n  ") == null && board.Items.Count == 0, "reject whitespace");
                var a = board.Add(" 整理\n笔记  ");
                var b = board.Add("买咖啡 ☕");
                var c = board.Add("整理 笔记");
                Check(a.Text == "整理 笔记" && b.Text == "买咖啡 ☕", "Chinese, symbols and pasted line breaks");
                b.Done = true;
                Check(!board.MoveBefore(b, a) && !board.MoveBefore(a, b), "completed tasks excluded from sorting");
                Check(board.MoveBefore(c, a) && board.Items[0] == c && board.Items[1] == a, "reorder duplicate names");
                Check(board.MoveBefore(c, null) && board.Items.Last() == c, "move to last");
                board.Pinned = true;
                board.Height = 488;
                board.Left = -560;
                store.Save(board);
                var reload = store.Load();
                Check(reload.Items[1].Done && reload.Items[1].Text == b.Text && reload.Pinned &&
                    reload.Left == -560 && reload.Height == 488, "persist completion, position, size and pinning");
                board.Items.RemoveAt(0);
                store.Save(board);
                Check(store.Load().Items.Count == 2 && File.Exists(store.FileName + ".bak"), "atomic replacement and backup");
                board.Items[1].Text = "新名称";
                store.Save(board);
                Check(store.Load().Items[1].Text == "新名称", "edit and repeated saves");
                File.WriteAllText(store.FileName, "{broken");
                Check(store.Load().Items[1].Text == "整理 笔记" && store.Recovered &&
                    Directory.GetFiles(temp,"*.damaged-*").Length == 1, "backup recovery preserves damaged original");
                File.WriteAllText(store.FileName, "{}");
                File.WriteAllText(store.FileName + ".bak", "{}");
                bool refused = false;
                try { store.Load(); } catch (InvalidDataException) { refused = true; }
                Check(refused && File.ReadAllText(store.FileName) == "{}", "never silently replace unreadable data");
                using (var xml = typeof(Checks).Assembly.GetManifestResourceStream("Board.xaml"))
                {
                    var window = (Window)XamlReader.Load(xml);
                    window.Width = window.MinWidth;
                    window.Height = window.MinHeight;
                    var root = (FrameworkElement)window.Content;
                    root.Measure(new Size(window.Width,window.Height));
                    root.Arrange(new Rect(0,0,window.Width,window.Height));
                    root.UpdateLayout();
                    Check(((TextBox)window.FindName("Entry")).ActualWidth > 120 && window.FindName("Grip") != null,
                        "embedded WPF layout at minimum size");
                    window.Close();
                }
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var widgetStore = new Store(temp);
                widgetStore.Save(new Board());
                var widget = new Widget(widgetStore, widgetStore.Load(), true);
                try { widget.CheckView(Check); }
                finally { widget.Window.Close(); }
                widgetStore.Save(new Board());
                var grouped = new Widget(widgetStore, widgetStore.Load(), true);
                try { grouped.CheckGroups(Check); }
                finally { grouped.Window.Close(); }
                var reopened = new Widget(widgetStore, widgetStore.Load(), true);
                try { reopened.CheckReopen(Check); reopened.CheckDesktopLayer(Check); }
                finally { reopened.Window.Close(); }
                app.Shutdown();
                Console.WriteLine("Passed: " + count);
                return 0;
            }
            catch (Exception ex) { Console.WriteLine(ex); return 1; }
            finally
            {
                if (Directory.Exists(temp))
                {
                    foreach (var file in Directory.GetFiles(temp)) File.Delete(file);
                    Directory.Delete(temp);
                }
            }
        }
    }
    internal sealed partial class Widget
    {
        // Use real, non-activating HWNDs for the shell host and two other applications.
        // This exercises the native stacking code without minimizing the user's windows.
        private static Window LayerWindow()
        {
            var window = new Window { Width=180, Height=140, ShowActivated=false, ShowInTaskbar=false,
                Opacity=0, WindowStyle=WindowStyle.None, AllowsTransparency=true, Left=0, Top=0 };
            window.Show();
            return window;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        internal void CheckDesktopLayer(Action<bool,string> check)
        {
            clock.Stop();
            var shell = LayerWindow();
            var regular = LayerWindow();
            var second = LayerWindow();
            try
            {
                var desk = new WindowInteropHelper(shell).Handle;
                var app = new WindowInteropHelper(regular).Handle;
                var other = new WindowInteropHelper(second).Handle;
                var top = IntPtr.Zero;
                const uint flags=0x213;
                var front = GetForegroundWindow();
                var liveHost = Desktop.IconHost();
                check(liveHost!=IntPtr.Zero,"Explorer desktop icon host located");
                check(SetWindowPos(handle,liveHost,0,0,0,0,flags) && Desktop.Behind(handle,liveHost),
                    "precondition: real Explorer desktop covers unpinned test window");
                Desktop.CheckShell(Window,handle);
                check(!Desktop.Behind(handle,liveHost) && (GetWindowLong(handle,-20)&8)==0 && GetForegroundWindow()!=handle,
                    "compatible with Explorer desktop ordering without focus or pin");
                check(Desktop.Behind(handle,app) && Desktop.Behind(handle,other),
                    "real desktop recovery leaves other apps in front");
                front = GetForegroundWindow();
                for (int i=0;i<2;i++)
                {
                    SetWindowPos(handle,top,0,0,0,0,flags);
                    SetWindowPos(app,top,0,0,0,0,flags);
                    SetWindowPos(desk,top,0,0,0,0,flags);
                    SetWindowPos(other,top,0,0,0,0,flags);
                    check(Desktop.Behind(handle,desk),"precondition: desktop covers unpinned widget");
                    Desktop.FollowHost(Window,handle,desk);
                    check(!Desktop.Behind(handle,desk) && Desktop.Behind(handle,other),
                        "clear desktop while staying under another app and preserving foreground");
                    check((GetWindowLong(handle,-20)&8)==0 && GetForegroundWindow()==front,
                        "no native topmost flag or focus grab");
                    SetWindowPos(desk,app,0,0,0,0,flags);
                    Desktop.FollowHost(Window,handle,desk);
                    check(Desktop.Behind(handle,app) && !Desktop.Behind(handle,desk),
                        "return below ordinary apps when desktop lowers");
                }
                SetWindowPos(desk,top,0,0,0,0,flags);
                Window.WindowState=WindowState.Minimized;
                check(Window.WindowState==WindowState.Minimized, "precondition: system minimized visible card");
                clock.Start();
                var frame = new System.Windows.Threading.DispatcherFrame();
                var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(560) };
                wait.Tick += delegate { wait.Stop(); frame.Continue = false; };
                wait.Start();
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                clock.Stop();
                check(Window.WindowState==WindowState.Normal && GetForegroundWindow()!=handle &&
                    (GetWindowLong(handle,-20)&8)==0,"restore a minimized widget on timer without foreground or pin");
                Window.Hide();
                Desktop.FollowHost(Window,handle,desk);
                check(!Window.IsVisible, "leave explicit tray hide alone");
                Window.Show();
                Window.Topmost=true;
                Desktop.FollowHost(Window,handle,desk);
                check((GetWindowLong(handle,-20)&8)!=0, "respect explicit pin");
                Window.Topmost=false;
            }
            finally { second.Close(); regular.Close(); shell.Close(); }
        }

        private void Snapshot(string name)
        {
            Window.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)Window.Width, (int)Window.Height,96,96,PixelFormats.Pbgra32);
            bitmap.Render((Visual)Window.Content);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name + ".png")))
                png.Save(stream);
        }

        private void InvokeButton(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Window.UpdateLayout();
        }

        private Border[] TaskRows()
        {
            return rows.Children.OfType<Border>().Where(b => b.Tag is Todo).ToArray();
        }

        private Border GroupHeading(Priority p)
        {
            return rows.Children.OfType<Border>().Single(b => Object.Equals(b.Tag, p));
        }

        private void PressHeading(Priority p, bool add = false)
        {
            var panel = (DockPanel)GroupHeading(p).Child;
            InvokeButton((Button)panel.Children[add ? 0 : 1]);
        }

        private void Choose(MenuItem option)
        {
            option.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Window.UpdateLayout();
        }

        private void SelectFromMenu(FrameworkElement anchor, Todo task, Priority p)
        {
            var menu = PriorityMenu(anchor,task == null ? newPriority : task.Priority, false,
                selected => { if (task == null) SelectNewPriority(selected); else AssignPriority(task,selected); });
            var option = menu.Items.OfType<MenuItem>().Single(x => x.Header.ToString() == PriorityName(p));
            Choose(option);
        }

        internal void CheckGroups(Action<bool,string> check)
        {
            Window.Opacity = 0;
            Window.Show();
            var a = board.Add("预订周末的车票");
            var b = board.Add("整理读书笔记");
            var c = board.Add("选几张旅行照片");
            b.Notes = "把喜欢的段落和页码一起记下来。";
            Change();
            Window.UpdateLayout();
            check(TaskRows().Select(r=>r.Tag).SequenceEqual(board.Items.Cast<object>()), "all existing tasks keep initial sequence");
            var header = GroupHeading(Priority.Important);
            MarkDrop(TaskRows()[0],header.TranslatePoint(new Point(0,10),rows).Y);
            check(marker == header && nextItem == null && dropPriority == Priority.Important &&
                board.MoveBefore(a,nextItem,dropPriority), "drop onto empty important header");
            ClearMarker();
            Change();
            SelectFromMenu(TaskRows()[2],c,Priority.Later);
            check(store.Load().Items.Single(t => t.Text == c.Text).Priority == Priority.Later && TaskRows()[2].Tag == c,
                "menu sets lower priority without changing other rows");
            PressHeading(Priority.Important);
            check(board.Collapsed.Contains(Priority.Important) && TaskRows().Length == 2 && TaskRows().All(r => r.Tag != a),
                "fold one group without hiding the others");
            header = GroupHeading(Priority.Important);
            MarkDrop(TaskRows()[1],header.TranslatePoint(new Point(0,10),rows).Y);
            check(marker == header && nextItem == a && board.MoveBefore(c,nextItem,dropPriority), "move to a folded header");
            ClearMarker();
            Change();
            check(TaskRows().Length == 1 && TaskRows()[0].Tag == b && store.Load().Collapsed.Contains(Priority.Important),
                "drop preserves folded state and remaining row");
            PressHeading(Priority.Important);
            check(TaskRows().Select(r=>r.Tag).SequenceEqual(new object[] {c,a,b}), "reopen in drop order");
            var top = TaskRows()[0];
            var normal = TaskRows()[2];
            MarkDrop(top,normal.TranslatePoint(new Point(0,normal.ActualHeight - 2),rows).Y);
            check(marker == normal && nextItem == null && dropPriority == Priority.Normal && board.MoveBefore(c,nextItem,dropPriority),
                "insert after last row inside another group");
            ClearMarker();
            Change();
            Window.UpdateLayout();
            OpenDetails(c);
            notes.Text = "选几张海边的照片，洗出来夹在相册里。";
            SelectFromMenu(ButtonFor("DetailPriority"),c,Priority.Later);
            var changed = store.Load().Items.Single(t=>t.Text==c.Text);
            check(changed.Priority == Priority.Later && changed.Notes == notes.Text && current == c && notes.IsVisible,
                "priority selection in details flushes pending edits and stays in editor");
            GoBack();
            Window.UpdateLayout();
            PressHeading(Priority.Normal);
            PressHeading(Priority.Normal,true);
            entry.Text = "给窗台的薄荷浇水";
            Submit();
            Window.UpdateLayout();
            check(!board.Collapsed.Contains(Priority.Normal) && board.Items.Last().Priority == Priority.Normal,
                "add in folded group reveals new task");
            PressHeading(Priority.Important,true);
            check(newPriority == Priority.Important && ButtonFor("NewPriority").IsVisible, "header plus preselects priority");
            entry.Text = "归还图书馆的书";
            Submit();
            Window.UpdateLayout();
            check(board.Items.Last().Priority==Priority.Important && newPriority == Priority.Normal,
                "add to important then restore normal default");
            entry.Text = "整理资料";
            SelectFromMenu(ButtonFor("NewPriority"),null,Priority.Later);
            check(entry.Text == "整理资料" && newPriority == Priority.Later && ButtonFor("NewPriority").IsVisible, "choose priority while entering a draft");
            Submit();
            check(store.Load().Items.Last().Priority == Priority.Later, "new priority persists");
            PressHeading(Priority.Later);
            scroller.ScrollToTop();
            Snapshot("priority");
            ToggleDark();
            Snapshot("priority-dark");
            ToggleDark();
            Choose(MakeMenu().Items.OfType<MenuItem>().Single(m=>m.Header.ToString()=="折叠所有分组"));
            check(TaskRows().Length == 0 && store.Load().Collapsed.Count == 3 && Window.Height < 300, "fold all compacts the card");
            Snapshot("folded");
            Choose(MakeMenu().Items.OfType<MenuItem>().Single(m=>m.Header.ToString()=="展开所有分组"));
            check(TaskRows().Length == 6 && board.Collapsed.Count == 0, "unfold all restores every task");
            var item = TaskRows().Single(r=>r.Tag == a);
            InvokeButton((Button)((DockPanel)item.Child).Children[0]);
            PressHeading(Priority.Important);
            InvokeButton(ButtonFor("Completed"));
            check(a.Done && TaskRows().Last().Tag==a && a.Priority==Priority.Important, "completed stays separate and retains priority");
            InvokeButton((Button)((DockPanel)TaskRows().Last().Child).Children[0]);
            check(!a.Done && !board.Collapsed.Contains(Priority.Important) && TaskRows()[0].Tag == a, "restoring reveals original priority");
            Remove(c);
            InvokeButton(ButtonFor("Undo"));
            check(c.Priority == Priority.Later && c.Notes == changed.Notes && board.Items.Contains(c), "undo removal keeps priority and notes");
            PressHeading(Priority.Later);
            PressHeading(Priority.Normal);
        }

        internal void CheckReopen(Action<bool,string> check)
        {
            Window.Opacity = 0;
            Window.Show();
            Window.UpdateLayout();
            check(board.Collapsed.Count == 2 && TaskRows().Length == 2 && TaskRows().All(r=>((Todo)r.Tag).Priority == Priority.Important),
                "launch again keeps folded groups and priorities");
            PressHeading(Priority.Normal);
            check(TaskRows().Length == 4 && board.Collapsed.SequenceEqual(new[]{Priority.Later}), "after restart unfold only the selected group");
        }

        internal void CheckView(Action<bool,string> check)
        {
            Window.Opacity = 0;
            Window.Show();
            Window.UpdateLayout();
            check(handle != IntPtr.Zero && Window.IsVisible && entry.ActualWidth > 160, "native desktop window and entry");
            double emptyHeight = Window.Height;
            check(emptyHeight == Window.MinHeight && !ButtonFor("Completed").IsVisible, "empty card has no redundant controls");
            Snapshot("empty");
            entry.Text = "整理读书笔记";
            InvokeButton(ButtonFor("Submit"));
            entry.Text = "取快递";
            Submit();
            entry.Text = "给绿植浇水";
            Submit();
            check(TaskRows().Length == 3 && entry.Text == "" && store.Load().Items[0].Text == "整理读书笔记", "add through widget");
            Window.UpdateLayout();
            check(Window.Height > emptyHeight && scroller.ScrollableHeight < 1, "card expands to fit three tasks");
            Snapshot("active");
            var first = board.Items[0];
            var second = board.Items[1];
            var third = board.Items[2];
            var topRow = TaskRows()[0];
            var middleRow = TaskRows()[1];
            var bottomRow = TaskRows()[2];
            MarkDrop(bottomRow, topRow.TranslatePoint(new Point(0,1),rows).Y);
            check(marker == topRow && nextItem == first, "drag up above first row");
            MarkDrop(topRow, middleRow.TranslatePoint(new Point(0,middleRow.ActualHeight-1),rows).Y);
            check(marker == bottomRow && nextItem == third, "drag down between two rows");
            MarkDrop(topRow, bottomRow.TranslatePoint(new Point(0,bottomRow.ActualHeight-1),rows).Y);
            check(marker == bottomRow && nextItem == null, "drag down to last position");
            ClearMarker();
            entry.Text = "下一条";
            var buttons = (StackPanel)((DockPanel)middleRow.Child).Children[1];
            InvokeButton((Button)buttons.Children[1]);
            check(current == second && notes.IsVisible && !entry.IsVisible && notes.AcceptsReturn, "open a multiline detail view from a task");
            Snapshot("detail-blank");
            noteTitle.Text = "下楼取快递";
            string body = "驿站在北门旁边，晚上八点关门。\r\n\r\n取两件包裹，记得带上旧纸箱。";
            notes.Text = body;
            check(noteTimer.IsEnabled && saveStatus.Text == "正在保存…", "changes schedule autosave");
            var pump = new System.Windows.Threading.DispatcherFrame();
            var cutoff = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(720) };
            cutoff.Tick += delegate { cutoff.Stop(); pump.Continue = false; };
            cutoff.Start();
            System.Windows.Threading.Dispatcher.PushFrame(pump);
            check(!noteTimer.IsEnabled && saveStatus.Text == "已保存" && store.Load().Items[1].Notes == body, "idle timer persists Chinese notes and blank lines");
            Snapshot("detail");
            check(!ButtonFor("Append").IsVisible, "hide the end shortcut for short notes");
            InvokeButton(ButtonFor("Back"));
            check(second.Text == "下楼取快递" && entry.Text == "下一条" && entry.IsVisible, "return to list keeps unsent task and updates title");
            check(TaskRows()[1].ActualHeight == TaskRows()[0].ActualHeight, "notes never expand a list row");
            OpenDetails(first);
            check(notes.Text == "" && !notes.CanUndo, "new task has an isolated editor and undo history");
            noteTitle.Text = second.Text;
            notes.Text = "另一条独立记录";
            GoBack();
            check(store.Load().Items[0].Notes == "另一条独立记录" && store.Load().Items[1].Notes == body, "immediate back saves independently for matching titles");
            OpenDetails(first);
            noteTitle.Text = "整理读书笔记";
            notes.Text = "";
            GoBack();
            entry.Clear();
            var row = TaskRows()[0];
            InvokeButton((Button)((DockPanel)row.Child).Children[0]);
            check(first.Done && TaskRows().Length == 2 && !board.Expanded, "check off and collapse");
            InvokeButton(ButtonFor("Completed"));
            check(board.Expanded && TaskRows().Length == 3 && TaskRows().Last().Tag == first, "show completed tasks");
            Snapshot("tasks");
            ToggleDark();
            Snapshot("dark");
            OpenDetails(first);
            check(current.Done && notes.IsVisible, "completed items also open");
            notes.Text = "把喜欢的段落和页码一起记下来。\r\n\r\n周五读书会，带上那本散文集。";
            SaveNote();
            Snapshot("detail-dark");
            GoBack();
            Window.UpdateLayout();
            check(store.Load().Dark && Window.Foreground == ColorFor("Ink") &&
                ((TextBlock)((DockPanel)TaskRows()[0].Child).Children[2]).Foreground == ColorFor("Ink"),
                "dark palette applies to window and rows and persists");
            var menu = MakeMenu();
            check(((MenuItem)menu.Items[0]).IsChecked && ((MenuItem)menu.Items[1]).IsChecked, "menu shows active appearance and sizing");
            menu.Opacity = 0;
            menu.IsOpen = true;
            menu.UpdateLayout();
            check(menu.ActualWidth > 140 && menu.ActualHeight > 140, "menu options have room");
            menu.IsOpen = false;
            ToggleDark();
            check(!store.Load().Dark && store.Load().Items.Count == 3, "light palette restores without altering tasks");
            Remove(second);
            check(!board.Items.Contains(second) && ButtonFor("Undo").IsVisible, "remove with undo available");
            InvokeButton(ButtonFor("Undo"));
            check(board.Items[1] == second && !ButtonFor("Undo").IsVisible && store.Load().Items[1].Notes == body, "undo restores original position and notes");
            InvokeButton(ButtonFor("Pin"));
            check(Window.Topmost && store.Load().Pinned, "pin and save");
            InvokeButton(ButtonFor("Pin"));
            Window.Left = -100000;
            Window.Top = -100000;
            FitAndRemember(true);
            var screen = Desktop.Area(Window,Window.Left,Window.Top);
            check(screen.Contains(new Point(Window.Left,Window.Top)) && store.Load().Top == Window.Top, "recover and save offscreen position");
            Window.Left = screen.Left + 80;
            Window.Top = screen.Top + 95;
            ResizeTo(420, 390);
            FitAndRemember(true);
            Board saved = store.Load();
            check(saved.FitContent == false && saved.Width == 420 && saved.Height == 390 && saved.Left == Window.Left && saved.Top == Window.Top,
                "save new window size and placement");
            ResizeTo(0,0);
            check(Window.Width == Window.MinWidth && Window.Height == Window.MinHeight, "resize stops at minimum");
            board.Add("把这篇比较长的材料读完，整理出要点，周五前讨论下一步");
            Render();
            Window.UpdateLayout();
            check(Window.Height == Window.MinHeight && board.FitContent == false, "manual height survives a list update");
            check(scroller.ScrollableHeight > 0 && entry.ActualWidth > 120, "long content scrolls at minimum size");
            var longRow = TaskRows()[2];
            MarkDrop(TaskRows()[0],longRow.TranslatePoint(new Point(0, longRow.ActualHeight/2 - 1),rows).Y);
            var longText = (TextBlock)((DockPanel)longRow.Child).Children[2];
            check(longRow.ActualHeight == TaskRows()[0].ActualHeight && longText.TextTrimming == TextTrimming.CharacterEllipsis &&
                marker == longRow && nextItem == board.Items[3], "long title stays on one line and still sorts");
            ClearMarker();
            scroller.ScrollToEnd();
            Snapshot("small");
            double offset = scroller.VerticalOffset;
            double listHeight = Window.Height;
            OpenDetails(board.Items[3]);
            check(noteTitle.Text == board.Items[3].Text && noteTitle.TextWrapping == TextWrapping.Wrap,
                "full title in detail view");
            notes.Text = String.Join("\r\n",Enumerable.Repeat("检查材料和讨论记录。", 180));
            Window.UpdateLayout();
            check(ButtonFor("Append").IsVisible, "show the end shortcut when paragraphs overflow");
            InvokeButton(ButtonFor("Append"));
            check(notes.CaretIndex == notes.Text.Length && notes.VerticalOffset > 0, "jump to end of long notes");
            ResizeTo(Window.Width,444);
            FitAndRemember(true);
            GoBack();
            Window.UpdateLayout();
            check(Window.Height == listHeight && store.Load().DetailHeight == 444 && Math.Abs(scroller.VerticalOffset - offset) < 1, "detail resize preserves list size and scroll position");
            OpenDetails(board.Items[3]);
            check(Window.Height == 444 && notes.Text == store.Load().Items[3].Notes && notes.VerticalOffset == 0,
                "reopen long note at top at remembered height");
            noteTitle.Text = "  ";
            GoBack();
            check(!String.IsNullOrWhiteSpace(store.Load().Items[3].Text), "empty title preserves last valid title");
            OpenDetails(second);
            notes.Text = "退出前的记录";
            var closing = new System.ComponentModel.CancelEventArgs();
            Closing(Window, closing);
            check(!closing.Cancel && store.Load().Items[1].Notes == "退出前的记录", "save last edits immediately on close");
            GoBack();
            Window.Hide();
            check(!Window.IsVisible, "hide without quitting");
        }
    }
}
