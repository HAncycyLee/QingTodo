using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("QingTodo")]
[assembly: AssemblyDescription("桌面待办 · Windows desktop to-do list")]
[assembly: AssemblyProduct("QingTodo")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]

namespace QingTodo
{
    internal static class Program
    {
        internal static readonly string Exe = Assembly.GetExecutingAssembly().Location;
        internal static readonly bool Sandbox = Path.GetFileNameWithoutExtension(Exe).EndsWith(".Test");
        internal static readonly string AppTitle = Sandbox ? "桌面待办 · 测试" : "桌面待办";
        private static readonly string Key = @"Local\QingTodo_8FEAC1D2" + (Sandbox ? "_Test" : "");

        [STAThread]
        public static int Main(string[] args)
        {
            bool first;
            using (var single = new Mutex(true, Key, out first))
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, Key + "_Show"))
            {
                if (!first)
                {
                    if (Array.IndexOf(args, "--login") < 0) wake.Set();
                    return 0;
                }
                string dir = Sandbox ? Path.Combine(Path.GetDirectoryName(Exe), "test-profile") :
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QingTodo");
                try
                {
                    var app = new Application();
                    var store = new Store(dir);
                    Board board = store.Load();
                    var controller = new Widget(store, board, Array.IndexOf(args, "--login") >= 0);
                    // Allow a local update to verify first render without keeping a log or reading tasks.
                    if (Array.IndexOf(args, "--verify-start") >= 0)
                        controller.Window.ContentRendered += delegate {
                            EventWaitHandle ready;
                            if (controller.Window.IsVisible && controller.Window.ActualWidth > 0 &&
                                EventWaitHandle.TryOpenExisting(Key + "_Rendered", out ready))
                                using (ready) ready.Set();
                        };
                    var registration = ThreadPool.RegisterWaitForSingleObject(wake, delegate {
                        if (!app.Dispatcher.HasShutdownStarted)
                            app.Dispatcher.BeginInvoke(new Action(controller.Reveal));
                    }, null, Timeout.Infinite, false);
                    try { return app.Run(controller.Window); }
                    finally { registration.Unregister(null); }
                }
                catch (Exception ex)
                {
                    string details = ex.GetBaseException().Message;
                    try { File.WriteAllText(Path.Combine(dir,"error.log"), ex.ToString(), Encoding.UTF8); }
                    catch { }
                    MessageBox.Show("无法打开桌面待办。请检查本地文件夹。\n" + dir + "\n\n" + details,
                        AppTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
                    return 1;
                }
            }
        }
    }

    internal static class Desktop
    {
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(
            IntPtr parent, IntPtr after, string className, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder sb, int max);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,
            int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        private const int ExStyle = -20, ToolWindow = 0x80;
        private const uint NoMoveSizeActivate = 0x0001 | 0x0002 | 0x0010 | 0x0200;
        private const int TopmostStyle = 0x8;
        private const uint Previous = 3;
        private static IntPtr iconHost;
        private static string widgetClass;
        private static bool followingDesktop;

        public static void Configure(IntPtr hwnd)
        {
            SetWindowLong(hwnd, ExStyle, GetWindowLong(hwnd, ExStyle) | ToolWindow);
            widgetClass = ClassName(hwnd);
            followingDesktop = false;
        }

        public static void Raise(Window window, IntPtr hwnd, bool activate)
        {
            followingDesktop = false;
            if (IsIconic(hwnd)) ShowWindow(hwnd, 4);  // SW_SHOWNOACTIVATE
            SetWindowPos(hwnd, window.Topmost ? new IntPtr(-1) : IntPtr.Zero, 0,0,0,0, NoMoveSizeActivate);
            if (activate) SetForegroundWindow(hwnd);
        }

        private static string ClassName(IntPtr hwnd)
        {
            var buffer = new StringBuilder(256);
            GetClassName(hwnd,buffer,buffer.Capacity);
            return buffer.ToString();
        }

        private static bool HostsIcons(IntPtr hwnd)
        {
            return hwnd != IntPtr.Zero && IsWindowVisible(hwnd) &&
                FindWindowEx(hwnd,IntPtr.Zero,"SHELLDLL_DefView",null) != IntPtr.Zero;
        }

        // Explorer can move the icons between Progman and one of several WorkerW
        // windows, or recreate the host entirely after a restart or wallpaper change.
        internal static IntPtr IconHost()
        {
            if (HostsIcons(iconHost)) return iconHost;
            IntPtr shell = GetShellWindow();
            if (HostsIcons(shell)) return iconHost = shell;
            uint shellPid;
            if (GetWindowThreadProcessId(shell,out shellPid) == 0) return IntPtr.Zero;
            IntPtr worker = IntPtr.Zero;
            while ((worker = FindWindowEx(IntPtr.Zero,worker,"WorkerW",null)) != IntPtr.Zero)
            {
                uint pid;
                if (GetWindowThreadProcessId(worker,out pid) != 0 && pid == shellPid && HostsIcons(worker))
                    return iconHost = worker;
            }
            return iconHost = IntPtr.Zero;
        }

        // WPF registers a distinct top-level class for this HWND. Searching below
        // the actual desktop works even when the taskbar or another app has focus.
        internal static bool Behind(IntPtr hwnd, IntPtr host)
        {
            return host != IntPtr.Zero && !String.IsNullOrEmpty(widgetClass) &&
                FindWindowEx(IntPtr.Zero,host,widgetClass,null) == hwnd;
        }

        internal static void FollowHost(Window window, IntPtr hwnd, IntPtr host)
        {
            if (hwnd == IntPtr.Zero || !window.IsVisible || window.Topmost || host == IntPtr.Zero)
            {
                followingDesktop = false;
                return;
            }
            bool behind = Behind(hwnd,host);
            bool minimized = IsIconic(hwnd);
            if (!behind && !followingDesktop && !minimized) return;
            if (minimized)
            {
                // This widget has no minimize command. Explicit tray hiding uses Hide()
                // and returns above. A system minimize should not wait for shell focus.
                ShowWindow(hwnd,4); // restore without activation
                behind = true;
            }
            if (!behind && GetForegroundWindow() == hwnd) { followingDesktop = false; return; }

            // Stay immediately above the desktop, never above a working application.
            // When Show Desktop is undone, the host moves back down: follow it once.
            var anchor = GetWindow(host,Previous);
            if (anchor == hwnd) { if (behind) followingDesktop = true; return; }
            if (anchor != IntPtr.Zero && (GetWindowLong(anchor,ExStyle) & TopmostStyle) != 0)
                anchor = IntPtr.Zero; // top of the ordinary band, not HWND_TOPMOST
            if (SetWindowPos(hwnd,anchor,0,0,0,0,NoMoveSizeActivate))
                followingDesktop = behind;
        }

        public static void CheckShell(Window window, IntPtr hwnd)
        {
            FollowHost(window, hwnd, window.IsVisible && !window.Topmost ? IconHost() : IntPtr.Zero);
        }

        public static Rect Area(Window window, double left, double top)
        {
            var matrix = PresentationSource.FromVisual(window).CompositionTarget.TransformToDevice;
            var screen = Forms.Screen.FromPoint(new System.Drawing.Point(
                (int)((left + window.Width / 2) * matrix.M11), (int)((top + 42) * matrix.M22)));
            var rect = screen.WorkingArea;
            return new Rect(rect.Left / matrix.M11, rect.Top / matrix.M22,
                rect.Width / matrix.M11, rect.Height / matrix.M22);
        }
    }

    internal static class Login
    {
        private static readonly string Link = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Startup), "QingTodo.lnk");
        public static bool Enabled { get { return File.Exists(Link); } }

        public static void Toggle()
        {
            if (Program.Sandbox) return;
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic shortcut = shell.CreateShortcut(Link);
            if (Enabled)
            {
                if (!String.Equals((string)shortcut.TargetPath, Program.Exe, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("启动文件夹已有同名的其他快捷方式。");
                File.Delete(Link);
            }
            else
            {
                shortcut.TargetPath = Program.Exe;
                shortcut.WorkingDirectory = Path.GetDirectoryName(Program.Exe);
                shortcut.Arguments = "--login";
                shortcut.Description = "登录 Windows 时显示桌面待办";
                shortcut.Save();
            }
        }
    }
}
