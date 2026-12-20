using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Shift
{
    internal partial class TrayMenu : ContextMenu
    {
        internal TrayMenu(SettingsWindow window, Action quit)
        {
            InitializeComponent();
            Ui.Apply(this);
            SettingsItem.Header = Ui.Settings;
            void Refresh()
            {
                PauseItem.Header = window.Paused ? Ui.Resume : Ui.Pause;
                PauseIcon.Data = System.Windows.Media.Geometry.Parse(window.Paused
                    ? "M 5,2 L 17,10 5,18 Z" : "M 6,3 V17 M 14,3 V17");
            }
            Refresh();
            Opened += (s, e) => Refresh();
            ExitItem.Header = Ui.Exit;
            SettingsItem.Click += (s, e) => window.OpenSettings();
            PauseItem.Click += (s, e) => window.TogglePause();
            ExitItem.Click += (s, e) => quit();
        }

        protected override void OnOpened(RoutedEventArgs e)
        {
            base.OnOpened(e);
            // The main window can be hidden. Give the menu its own foreground
            // handle so Windows dismisses it when the user clicks elsewhere.
            if (PresentationSource.FromVisual(this) is HwndSource source)
                SetForegroundWindow(source.Handle);
        }

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr handle);
    }
}
