using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace QingTodo
{
    internal sealed partial class Widget
    {
        public readonly Window Window;
        private readonly Board board;
        private readonly Store store;
        private readonly TextBox entry;
        private readonly StackPanel rows;
        private readonly ScrollViewer scroller;
        private readonly Forms.NotifyIcon tray;
        private readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        private readonly DispatcherTimer undoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        private Todo deleted;
        private int deletedIndex;
        private bool dirty;
        private int doneCount;
        private IntPtr handle;
        private DateTime date;
        private double startWidth, startHeight;
        private Point startPoint;
        private T Get<T>(string name) where T : FrameworkElement { return (T)Window.FindName(name); }
        private Button ButtonFor(string name) { return Get<Button>(name); }

        public Widget(Store store, Board board, bool login)
        {
            this.store = store;
            this.board = board;
            using (Stream stream = typeof(Widget).Assembly.GetManifestResourceStream("Board.xaml"))
                Window = (Window)XamlReader.Load(stream);
            Window.Title = Program.AppTitle;
            Window.ShowActivated = !login;
            // Older builds stored a fixed height of 344 before the user resized the card.
            if (!board.FitContent.HasValue)
                board.FitContent = !board.Left.HasValue || (board.Height == 344 && board.Width == 360);
            Window.Width = Clamp(board.Width, Window.MinWidth, Window.MaxWidth);
            Window.Height = Clamp(board.Height, Window.MinHeight, Window.MaxHeight);
            Window.Left = board.Left ?? SystemParameters.WorkArea.Right - Window.Width - 18;
            Window.Top = board.Top ?? SystemParameters.WorkArea.Top + 24;
            entry = Get<TextBox>("Entry");
            rows = Get<StackPanel>("Rows");
            scroller = Get<ScrollViewer>("Scroller");
            dragScroll.Tick += ScrollWhileDragging;
            SetUpDetails();
            SetUpPriorities();
            entry.TextChanged += delegate { UpdateEditor(); };
            entry.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Return) { e.Handled = true; Submit(); }
            };
            ButtonFor("Submit").Click += delegate { Submit(); };
            ButtonFor("Pin").Click += delegate { TogglePin(); };
            ButtonFor("More").Click += delegate { OpenMenu(); };
            ButtonFor("Completed").Click += delegate {
                if (!board.Items.Any(t => t.Done)) return;
                board.Expanded = !board.Expanded;
                Change();
                if (board.Expanded) ShowEnd();
                else scroller.ScrollToTop();
            };
            ButtonFor("Undo").Click += delegate { UndoRemove(); };
            undoTimer.Tick += delegate { ShowUndo(false); };
            MouseButtonEventHandler moveWindow = delegate(object sender, MouseButtonEventArgs e) {
                if (e.LeftButton != MouseButtonState.Pressed) return;
                e.Handled = true;
                Window.DragMove();
                if (current != null) { homeLeft = Window.Left; homeTop = Window.Top; }
                FitAndRemember(true);
            };
            Get<Grid>("Heading").MouseLeftButtonDown += moveWindow;
            Get<Grid>("NoteHeading").MouseLeftButtonDown += moveWindow;
            var grip = Get<Thumb>("Grip");
            grip.DragStarted += delegate {
                startWidth = Window.Width;
                startHeight = Window.Height;
                startPoint = Mouse.GetPosition(Window);
            };
            grip.DragDelta += delegate {
                Vector delta = Mouse.GetPosition(Window) - startPoint;
                ResizeTo(startWidth + delta.X, startHeight + delta.Y);
            };
            grip.DragCompleted += delegate { FitAndRemember(true); };
            Window.SourceInitialized += delegate {
                handle = new WindowInteropHelper(Window).Handle;
                Desktop.Configure(handle);
                HwndSource.FromHwnd(handle).AddHook(WindowMessage);
                FitAndRemember(false);
            };
            Window.Loaded += delegate {
                clock.Start();
                if (store.Recovered) MessageBox.Show(Window, "已从上一版备份恢复清单，原文件保存在本地数据目录。", Program.AppTitle);
            };
            Window.Closing += Closing;
            Window.Closed += delegate {
                clock.Stop();
                dragScroll.Stop();
                noteTimer.Stop();
                undoTimer.Stop();
                tray.Visible = false;
                tray.Dispose();
            };
            tray = new Forms.NotifyIcon { Text = Program.AppTitle,
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Program.Exe), Visible = true };
            tray.MouseClick += delegate(object sender, Forms.MouseEventArgs args) {
                if (args.Button == Forms.MouseButtons.Left) Reveal();
            };
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("显示待办清单", null, delegate { Reveal(); });
            menu.Items.Add("退出", null, delegate { Window.Close(); });
            tray.ContextMenuStrip = menu;
            clock.Tick += delegate {
                UpdateDate();
                Desktop.CheckShell(Window, handle);
            };
            UpdateDate();
            SetPalette();
            ApplyPin();
            Render();
        }

        private IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == 0x007E || (message == 0x001A && wParam.ToInt64() == 0x002F)) // display or work area changed
                Window.Dispatcher.BeginInvoke(new Action(delegate { if (Window.IsVisible) FitAndRemember(false); }));
            return IntPtr.Zero;
        }

        private void UpdateDate()
        {
            if (date == DateTime.Today) return;
            date = DateTime.Today;
            Get<TextBlock>("Month").Text = date.ToString("MM", CultureInfo.InvariantCulture);
            Get<TextBlock>("Day").Text = date.ToString("dd", CultureInfo.InvariantCulture);
            Get<TextBlock>("Weekday").Text = date.ToString("dddd", CultureInfo.GetCultureInfo("zh-CN"));
        }

        private void SetPalette()
        {
            ColorPair("Paper",   "#FCFBF8", "#242425");
            ColorPair("Rim",     "#FFFEFC", "#414040");
            ColorPair("Ink",     "#272520", "#F3EFE7");
            ColorPair("Muted",   "#79746B", "#B1ACA4");
            ColorPair("Accent",  "#A05D3F", "#DBAB7B");
            ColorPair("Outline", "#AEA89F", "#827F79");
            ColorPair("Hover",   "#F1EEE8", "#353535");
            ColorPair("Rule",    "#E6E2DC", "#41403D");
            ColorPair("Delete",  "#AC5546", "#DD9288");
            ColorPair("Later",   "#526F75", "#9CBBB9");
        }

        private void ColorPair(string key, string light, string dark)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(board.Dark ? dark : light));
            brush.Freeze();
            Window.Resources[key] = brush;
        }

        private Brush ColorFor(string key) { return (Brush)Window.FindResource(key); }

        private void ToggleDark()
        {
            board.Dark = !board.Dark;
            SetPalette();
            LabelPriority(ButtonFor("NewPriority"), newPriority);
            ApplyPin();
            Change();
        }

        private void FitRows()
        {
            bool hasRows = rows.Children.Count != 0;
            const double chrome = 154; // margin, one-pixel rim, date and input
            Window.MinHeight = hasRows ? chrome + 51 : chrome;
            if (board.FitContent == true)
            {
                // Measure without a scrollbar. The list scrolls instead of growing past the cap.
                rows.Measure(new Size(Window.Width - 41, Double.PositiveInfinity));
                var content = hasRows ? Math.Ceiling(rows.DesiredSize.Height) + 11 : 0;
                Window.Height = Clamp(chrome + content, Window.MinHeight, 460);
            }
            if (handle != IntPtr.Zero && Window.IsVisible) FitAndRemember(false);
        }

        private static double Clamp(double x, double min, double max)
        {
            return Math.Max(min, Math.Min(x, max));
        }
        private static Visibility Visible(bool on) { return on ? Visibility.Visible : Visibility.Collapsed; }

        private void ResizeTo(double width, double height)
        {
            var area = Desktop.Area(Window, Window.Left, Window.Top);
            double oldWidth = Window.Width, oldHeight = Window.Height;
            Window.Width = Clamp(width, Window.MinWidth, Math.Min(Window.MaxWidth, area.Right - Window.Left));
            Window.Height = Clamp(height, Window.MinHeight, Math.Min(Window.MaxHeight, area.Bottom - Window.Top));
            if (current == null && (Window.Width != oldWidth || Window.Height != oldHeight)) board.FitContent = false;
        }

        private void FitAndRemember(bool remember)
        {
            Rect area = Desktop.Area(Window, Window.Left, Window.Top);
            Window.Width = Math.Min(Window.Width, Math.Max(Window.MinWidth, area.Width));
            Window.Height = Math.Min(Window.Height, Math.Max(Window.MinHeight, area.Height));
            Window.Left = Clamp(Window.Left, area.Left, area.Right - Window.Width);
            Window.Top = Clamp(Window.Top, area.Top, area.Bottom - Window.Height);
            if (!remember) return;
            board.Left = current == null ? Window.Left : homeLeft;
            board.Top = current == null ? Window.Top : homeTop;
            board.Width = Window.Width;
            board.Height = current == null ? Window.Height : homeHeight;
            if (current != null) board.DetailHeight = Window.Height;
            Persist();
        }

        public void Reveal()
        {
            if (!Window.IsVisible) Window.Show();
            if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal;
            FitAndRemember(false);
            Desktop.Raise(Window, handle, true);
            Window.Activate();
            if (current == null) entry.Focus(); else notes.Focus();
        }

        private void ApplyPin()
        {
            Window.Topmost = board.Pinned;
            foreach (var name in new [] {"Pin", "DetailPin"})
            {
                var pin = ButtonFor(name);
                Get<TextBlock>(name + "Icon").Text = board.Pinned ? "\uE841" : "\uE718";
                pin.ToolTip = board.Pinned ? "取消置顶" : "始终置顶";
                pin.Foreground = ColorFor(board.Pinned ? "Accent" : "Muted");
                pin.Background = board.Pinned ? ColorFor("Hover") : Brushes.Transparent;
                AutomationProperties.SetName(pin, (string)pin.ToolTip);
            }
        }

        private void TogglePin()
        {
            board.Pinned = !board.Pinned;
            ApplyPin();
            Persist();
        }

        private ContextMenu StyledMenu(FrameworkElement target, bool byMouse)
        {
            var menu = new ContextMenu { PlacementTarget = target,
                Placement = byMouse ? PlacementMode.MousePoint : PlacementMode.Bottom,
                FontFamily = Window.FontFamily, FontSize = 13, HorizontalOffset = byMouse ? 0 : target.ActualWidth - 175,
                Style = (Style)Window.FindResource("Menu") };
            foreach (string key in new [] {"Paper","Rule","Hover","Accent","Ink"})
                menu.Resources[key] = ColorFor(key);
            return menu;
        }

        private ContextMenu MakeMenu()
        {
            var menu = StyledMenu(ButtonFor("More"), false);
            var theme = new MenuItem { Header = "深色外观", IsChecked = board.Dark };
            theme.Click += delegate { ToggleDark(); };
            menu.Items.Add(theme);
            var fit = new MenuItem { Header = "自动调整高度", IsChecked = board.FitContent == true };
            fit.Click += delegate {
                board.FitContent = board.FitContent != true;
                FitRows();
                FitAndRemember(true);
            };
            menu.Items.Add(fit);
            if (board.Items.Any(t => !t.Done))
            {
                bool fold = board.Items.Any(t => !t.Done && !board.Collapsed.Contains(t.Priority));
                var all = new MenuItem { Header = fold ? "折叠所有分组" : "展开所有分组" };
                all.Click += delegate {
                    foreach (var p in Order) board.SetCollapsed(p, fold);
                    Change();
                    scroller.ScrollToTop();
                };
                menu.Items.Add(all);
            }
            var startup = new MenuItem { Header = "登录时自动启动", IsChecked = Login.Enabled, IsEnabled = !Program.Sandbox };
            startup.Click += delegate {
                try { Login.Toggle(); }
                catch (Exception ex) { MessageBox.Show(Window, ex.Message, "无法更改启动选项"); }
            };
            menu.Items.Add(startup);
            var reset = new MenuItem { Header = "恢复默认布局" };
            reset.Click += delegate {
                Board defaults = new Board();
                Window.Width = defaults.Width;
                Window.Height = defaults.Height;
                Window.Top = SystemParameters.WorkArea.Top + 24;
                Window.Left = SystemParameters.WorkArea.Right - Window.Width - 18;
                board.FitContent = true;
                board.DetailHeight = null;
                FitRows();
                FitAndRemember(true);
            };
            menu.Items.Add(reset);
            if (deleted != null)
            {
                var undo = new MenuItem { Header = "撤销上次删除" };
                undo.Click += delegate { UndoRemove(); };
                menu.Items.Add(undo);
            }
            menu.Items.Add(new Separator { Background = ColorFor("Rule"), Margin = new Thickness(10,4,10,4), Height = 1 });
            var hide = new MenuItem { Header = "隐藏到系统托盘" };
            hide.Click += delegate { Window.Hide(); };
            menu.Items.Add(hide);
            var quit = new MenuItem { Header = "退出" };
            quit.Click += delegate { Window.Close(); };
            menu.Items.Add(quit);
            foreach (var item in menu.Items.OfType<MenuItem>()) item.Style = (Style)Window.FindResource("MenuOption");
            return menu;
        }

        private void OpenMenu()
        {
            var menu = MakeMenu();
            menu.IsOpen = true;
        }

        private bool Persist()
        {
            try { store.Save(board); dirty = false; return true; }
            catch (Exception ex)
            {
                dirty = true;
                MessageBox.Show("更改尚未保存。请检查文件夹后重试。\n" + store.DirectoryPath + "\n" + ex.Message,
                    Program.AppTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
        }

        private void Closing(object sender, CancelEventArgs args)
        {
            if (current != null) SaveNote();
            else if (dirty) Persist();
            if (dirty)
                args.Cancel = MessageBox.Show("还有更改无法保存。仍然退出吗？", Program.AppTitle,
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes;
        }

        private void Change() { Render(); Persist(); }
        private void ShowEnd() { scroller.UpdateLayout(); scroller.ScrollToEnd(); }

        private void Submit()
        {
            string text = Board.Normalize(entry.Text);
            if (text.Length == 0) { entry.Focus(); return; }
            var target = board.Add(text, newPriority);
            SelectNewPriority(Priority.Normal);
            entry.Clear();
            Change();
            IntoView(target);
            entry.Focus();
        }

        private void UpdateEditor()
        {
            bool blank = entry.Text.Length == 0;
            var submit = ButtonFor("Submit");
            submit.Content = blank ? "\uE710" : "\uE73E";
            Get<TextBlock>("Hint").Visibility = Visible(blank);
            bool choosing = !blank || newPriority != Priority.Normal;
            ButtonFor("NewPriority").Visibility = Visible(choosing);
            bool undo = undoTimer.IsEnabled && !choosing;
            ButtonFor("Undo").Visibility = Visible(undo);
            ButtonFor("Completed").Visibility = Visible(doneCount > 0 && !choosing && !undo);
        }

        private void Remove(Todo item)
        {
            deleted = item;
            deletedIndex = board.Items.IndexOf(item);
            board.Items.Remove(item);
            Change();
            ShowUndo(true);
        }

        private void ShowUndo(bool on)
        {
            undoTimer.Stop();
            if (on) undoTimer.Start();
            UpdateEditor();
        }

        private void UndoRemove()
        {
            if (deleted == null) return;
            var item = deleted;
            deleted = null;
            board.Items.Insert(Math.Min(deletedIndex, board.Items.Count), item);
            if (item.Done) board.Expanded = true;
            else board.SetCollapsed(item.Priority, false);
            ShowUndo(false);
            Change();
            IntoView(item);
        }
    }
}
