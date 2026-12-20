using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Shift
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool startup = Array.Exists(args, arg => string.Equals(arg, StartupRegistration.Argument,
                StringComparison.OrdinalIgnoreCase));
            bool open = Array.Exists(args, arg => string.Equals(arg, "--open",
                StringComparison.OrdinalIgnoreCase));
            // Inno Setup checks this mutex before replacing or uninstalling a running copy.
            using (var running = new Mutex(false, @"Local\Shift.LayoutSwitcher.Running.BC56A47F"))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset,
                @"Local\Shift.LayoutSwitcher.Show.BC56A47F", out bool first))
            {
                if (!first)
                {
                    if (!startup) show.Set();
                    return;
                }

                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Shift Keyboard");
                var window = new SettingsWindow(new ShortcutFile(folder),
                    StartupRegistration.ForCurrentUser());
                Run(app, window, show, startup, open);
            }
        }

        internal static void Run(Application app, SettingsWindow window, EventWaitHandle show,
            bool startup = false, bool open = false)
        {
            app.MainWindow = window;
            using (var tray = new Tray(window, () => Quit(app, window)))
            {
                var listener = ThreadPool.RegisterWaitForSingleObject(show, (state, timeout) =>
                    app.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(window.OpenSettings)),
                    null, Timeout.Infinite, false);
                try
                {
                    bool showAtLaunch = window.InitializeShortcut(startup);
                    if (showAtLaunch || (open && !startup)) window.OpenSettings();
                    app.Run();
                }
                finally { listener.Unregister(null); }
            }
        }

        internal static void Quit(Application app, SettingsWindow window)
        {
            window.CloseForExit();
            app.Shutdown();
        }
    }

    internal sealed class Tray : IDisposable
    {
        private readonly Forms.NotifyIcon icon;
        private readonly TrayMenu menu;
        private readonly ToolTip hover;
        private readonly ToolTip notice;
        private readonly DispatcherTimer hoverTimer = new DispatcherTimer();
        private readonly DispatcherTimer noticeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        private System.Drawing.Point pointer;
        private readonly Icon arrowIcon;
        private readonly Icon pausedIcon;
        private readonly SettingsWindow settings;

        public Tray(SettingsWindow settings, Action quit)
        {
            this.settings = settings;
            arrowIcon = LoadIcon("Shift");
            pausedIcon = LoadIcon("Paused");

            menu = new TrayMenu(settings, quit);
            hover = settings.CreateTip();
            hover.Content = "Shift";
            hover.Placement = PlacementMode.MousePoint;
            hover.VerticalOffset = 14;
            notice = settings.CreateTip();
            notice.Placement = PlacementMode.AbsolutePoint;
            noticeTimer.Tick += (s, e) => HideNotice();
            hoverTimer.Tick += OnHoverTimer;

            icon = new Forms.NotifyIcon { Icon = arrowIcon, Visible = true };
            icon.MouseMove += OnIconMove;
            icon.MouseDown += (s, e) => HideHover();
            icon.MouseClick += (s, e) =>
            {
                HideHover();
                HideNotice();
                if (e.Button == Forms.MouseButtons.Left) settings.OpenSettings();
                if (e.Button == Forms.MouseButtons.Right)
                {
                    settings.RefreshTray();
                    menu.IsOpen = true;
                }
            };
            settings.TrayTextChanged += UpdateText;
            settings.Notice += Notify;
        }

        internal static Icon LoadIcon(string name)
        {
            using (var stream = Application.GetResourceStream(
                new Uri("/Shift;component/Assets/" + name + ".ico", UriKind.Relative)).Stream)
                return new Icon(stream, Forms.SystemInformation.SmallIconSize);
        }

        private void UpdateText(string text)
        {
            hover.Content = text;
            var desired = settings.Paused ? pausedIcon : arrowIcon;
            if (icon.Icon != desired) icon.Icon = desired;
        }

        private void OnIconMove(object sender, Forms.MouseEventArgs args)
        {
            if (menu.IsOpen || notice.IsOpen || args.Button != Forms.MouseButtons.None) return;
            pointer = Forms.Cursor.Position;
            if (hoverTimer.IsEnabled) return;
            hoverTimer.Interval = TimeSpan.FromMilliseconds(420);
            hoverTimer.Start();
        }

        private void OnHoverTimer(object sender, EventArgs e)
        {
            // NotifyIcon has no MouseLeave event. Check only while hovering.
            if (pointer != Forms.Cursor.Position || menu.IsOpen || notice.IsOpen)
            {
                HideHover();
                return;
            }
            if (hover.IsOpen) return;
            settings.RefreshTray();
            hover.IsOpen = true;
            hoverTimer.Interval = TimeSpan.FromMilliseconds(120);
        }

        private void HideHover()
        {
            hoverTimer.Stop();
            hover.IsOpen = false;
        }

        private void Notify(string text)
        {
            HideHover();
            noticeTimer.Stop();
            notice.Content = "Shift\n" + text;
            notice.HorizontalOffset = SystemParameters.WorkArea.Right - 14;
            notice.VerticalOffset = SystemParameters.WorkArea.Bottom - 14;
            notice.IsOpen = true;
            noticeTimer.Start();
        }

        private void HideNotice()
        {
            noticeTimer.Stop();
            notice.IsOpen = false;
        }

        public void Dispose()
        {
            settings.TrayTextChanged -= UpdateText;
            settings.Notice -= Notify;
            icon.Visible = false;
            icon.Dispose();
            menu.IsOpen = false;
            HideHover();
            HideNotice();
            arrowIcon.Dispose();
            pausedIcon.Dispose();
        }
    }
}
