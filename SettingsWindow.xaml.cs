using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Shift
{
    internal partial class SettingsWindow : Window
    {
        private readonly IKeyboard keyboard;
        private readonly ShortcutFile file;
        private readonly StartupRegistration startup;
        private readonly InstallationWelcome welcome;
        private readonly DispatcherTimer clearHint = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        private Bindings current = Bindings.Default;
        private Shortcut pending;
        private bool recording, editingCaps, exiting, syncingStartup, welcomePending;
        private string shortcutError;

        internal event Action<string> TrayTextChanged;
        internal event Action<string> Notice;
        internal bool Paused { get; private set; }
        internal bool Recording => recording;
        internal Bindings Current => current;

        internal SettingsWindow(ShortcutFile file, StartupRegistration startup, InstallationWelcome welcome = null,
            IKeyboard keyboard = null)
        {
            this.welcome = welcome ?? new InstallationWelcome(AppDomain.CurrentDomain.BaseDirectory);
            this.startup = startup;
            InitializeComponent();
            Ui.Apply(this);
            Title = "Shift — " + Ui.Settings;
            ShortcutCaption.Text = Ui.Layout;
            CapsCaption.Text = Ui.CapsAction;
            ResumeButton.Content = Ui.Paused + "   ·   " + Ui.Resume;
            StartupSwitch.Content = Ui.Startup;
            AutomationProperties.SetName(StartupSwitch, Ui.Startup);
            Activated += (s, e) => RefreshStartup();
            SetTip(CloseButton, Ui.Hide);
            SetTip(HelpButton, Ui.HelpTitle);
            AutomationProperties.SetName(HelpButton, Ui.HelpTitle);
            HelpHeading.Text = Ui.HelpTitle;
            HelpTrayText.Text = Ui.HelpTray;
            GotItButton.Content = Ui.GotIt;
            Emphasize(HelpRecordText, Ui.HelpRecord, Ui.Record);
            AutomationProperties.SetName(CloseButton, Ui.Hide);
            SetTip(RecordButton, Ui.Chord);
            SetTip(CapsRecordButton, Ui.Chord);
            using (var icon = Application.GetResourceStream(
                new Uri("/Shift;component/Assets/Shift.ico", UriKind.Relative)).Stream)
            {
                var frames = new IconBitmapDecoder(icon, BitmapCreateOptions.PreservePixelFormat,
                    BitmapCacheOption.OnLoad).Frames;
                Mark.Source = frames[frames.Count - 1];
            }
            this.file = file;
            var hwnd = new WindowInteropHelper(this).EnsureHandle();
            this.keyboard = keyboard ?? new NativeKeyboard(HwndSource.FromHwnd(hwnd));
            this.keyboard.CapturedCaps += (modifiers, up) =>
            {
                if (up) ReleaseKey(Key.CapsLock, modifiers);
                else CaptureKey(Key.CapsLock, modifiers);
            };
            this.keyboard.Warning += Report;
            clearHint.Tick += (s, e) => ShowHint(shortcutError);
            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible)
                {
                    if (welcomePending)
                    {
                        welcomePending = false;
                        SetHelpVisible(true);
                        if (!this.welcome.MarkShown()) ShowHint(Ui.SaveFailed);
                    }
                    RefreshStartup();
                    RefreshTray();
                }
                else
                {
                    if (exiting) return;
                    if (ShowingHelp) SetHelpVisible(false);
                    if (recording) FinishRecording();
                }
            };
        }

        private void OnStartupChanged(object sender, RoutedEventArgs e)
        {
            if (syncingStartup || !IsLoaded || !StartupSwitch.IsEnabled) return;
            bool requested = StartupSwitch.IsChecked == true;
            bool saved = startup.SetEnabled(requested);
            RefreshStartup(requested, saved);
        }

        private void RefreshStartup(bool? requested = null, bool saved = true)
        {
            var state = startup.Read();
            bool enabled = state == StartupState.On;
            syncingStartup = true;
            try { StartupSwitch.IsChecked = enabled; }
            finally { syncingStartup = false; }
            StartupSwitch.IsEnabled = !recording && (state == StartupState.Off || enabled);
            string message = null;
            if (state == StartupState.DisabledByWindows) message = Ui.StartupBlocked;
            else if (state == StartupState.Unavailable || !saved || (requested.HasValue && requested != enabled))
                message = Ui.StartupFailed;
            StartupHint.Text = message;
            StartupHint.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
        }


        internal bool InitializeShortcut(bool startup = false)
        {
            welcomePending = welcome.Pending;
            Bindings saved = null;
            try
            {
                saved = file.Read();
                if (saved == null) file.Save(current);
                else current = saved;
            }
            catch (Exception ex) when (ShortcutFile.IsFileError(ex))
            {
                shortcutError = Ui.LoadFailed;
            }
            shortcutError = keyboard.Enable(current) ?? shortcutError;
            Redraw();
            return welcomePending || (!startup && (saved == null || shortcutError != null));
        }

        internal bool ShowingHelp => HelpPanel.Visibility == Visibility.Visible;

        private static void Emphasize(TextBlock target, string template, string value)
        {
            int slot = template.IndexOf("{0}", StringComparison.Ordinal);
            target.Inlines.Clear();
            target.Inlines.Add(new Run(template.Substring(0, slot)));
            target.Inlines.Add(new Run(value)
            {
                FlowDirection = template == Ui.HelpRecord ? target.FlowDirection : FlowDirection.LeftToRight,
                Foreground = new SolidColorBrush(Color.FromRgb(136, 244, 219)),
                FontWeight = FontWeights.SemiBold
            });
            target.Inlines.Add(new Run(template.Substring(slot + 3)));
        }

        private void OpenHelp(object sender, RoutedEventArgs e) => SetHelpVisible(true);
        private void DismissHelp(object sender, RoutedEventArgs e) => SetHelpVisible(false);

        private void SetHelpVisible(bool visible)
        {
            if (visible)
            {
                if (recording) FinishRecording();
                Emphasize(HelpSwitchText, Ui.HelpSwitch, current.Layout.ToString().Replace(' ', '\u00A0'));
                Emphasize(HelpCapsText, Ui.HelpCaps, current.Caps.ToString().Replace(' ', '\u00A0'));
            }
            HelpPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            OptionsPanel.Visibility = HelpButton.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
            GotItButton.IsDefault = visible;
            ShowHint(shortcutError);
            if (!visible && IsVisible) RefreshStartup();
        }

        internal void OpenSettings()
        {
            if (exiting) return;
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            if (ShowActivated) Activate();
        }

        internal void CloseForExit()
        {
            exiting = true;
            Close();
        }

        protected override void OnClosed(EventArgs e)
        {
            exiting = true;
            clearHint.Stop();
            keyboard.Dispose();
            base.OnClosed(e);
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            if (exiting) return;
            e.Cancel = true;
            Hide();
        }

        private void HideSettings(object sender, RoutedEventArgs e) => Hide();

        private void DragHeader(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && !e.Handled) DragMove();
        }

        private void ClipCorners(object sender, SizeChangedEventArgs e)
        {
            ((Grid)sender).Clip = new RectangleGeometry(new Rect(e.NewSize), 23, 23);
        }

        private void OnDeactivate(object sender, EventArgs e)
        {
            if (recording) FinishRecording();
        }

        private void Report(string error)
        {
            if (IsVisible) ShowHint(error, true);
            else Notice?.Invoke(error);
        }

        private void Resume(object sender, RoutedEventArgs e) => TogglePause();

        internal void TogglePause()
        {
            if (!Paused)
            {
                pending = null;
                recording = false;
                keyboard.Pause();
                Paused = true;
                shortcutError = null;
            }
            else
            {
                shortcutError = keyboard.Enable(current);
                Paused = false;
                if (shortcutError != null) OpenSettings();
            }
            Redraw();
        }

        internal void RefreshTray()
        {
            string status = Paused ? Ui.Paused : shortcutError ?? Ui.Layout + "   " + current.Layout;
            TrayTextChanged?.Invoke("Shift\n" + status);
        }

        private void OnRecord(object sender, RoutedEventArgs e) => StartRecording(false);
        private void OnCapsRecord(object sender, RoutedEventArgs e) => StartRecording(true);

        internal ToolTip CreateTip()
        {
            var tip = new ToolTip { Style = (Style)Resources[typeof(ToolTip)] };
            Ui.Apply(tip);
            return tip;
        }

        private void SetTip(FrameworkElement owner, string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                owner.ToolTip = null;
                return;
            }
            if (!(owner.ToolTip is ToolTip tip))
            {
                tip = CreateTip();
                owner.ToolTip = tip;
            }
            tip.Content = text;
        }

        internal void StartRecording(bool caps)
        {
            if (Paused) return;
            if (recording) { FinishRecording(); return; }
            var error = keyboard.BeginCapture();
            if (error != null)
            {
                shortcutError = keyboard.Enable(current);
                Report(error);
                return;
            }
            pending = null;
            editingCaps = caps;
            recording = true;
            Redraw();
            Keyboard.Focus(caps ? CapsRecordButton : RecordButton);
        }

        private void FinishRecording(bool restore = true)
        {
            if (!recording) return;
            recording = false;
            pending = null;
            if (restore) shortcutError = keyboard.Enable(current);
            Redraw();
        }

        private void Redraw()
        {
            ResumeButton.Visibility = Paused ? Visibility.Visible : Visibility.Collapsed;
            RecordButton.IsEnabled = !Paused && !(recording && editingCaps);
            CapsRecordButton.IsEnabled = !Paused && !(recording && !editingCaps);
            RecordLabel.Text = recording && !editingCaps ? Ui.Cancel : Ui.Record;
            CapsRecordLabel.Text = recording && editingCaps ? Ui.Cancel : Ui.Record;
            RecordIcon.Visibility = recording && !editingCaps ? Visibility.Collapsed : Visibility.Visible;
            CapsRecordIcon.Visibility = recording && editingCaps ? Visibility.Collapsed : Visibility.Visible;
            DrawKeys(current.Layout.Modifiers, current.Layout.Key, false);
            DrawKeys(current.Caps.Modifiers, current.Caps.Key, true);
            if (recording) DrawKeys(ModifierKeys.None, Key.None);
            if (IsVisible) RefreshStartup();
            ShowHint(recording ? null : shortcutError);
            RefreshTray();
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (!recording)
            {
                if (key == Key.Escape)
                {
                    e.Handled = true;
                    if (ShowingHelp) SetHelpVisible(false);
                    else Hide();
                }
                return;
            }
            e.Handled = true;
            if (!e.IsRepeat) CaptureKey(key, Keyboard.Modifiers);
        }

        internal void CaptureKey(Key key, ModifierKeys modifiers)
        {
            if (!recording) return;
            if (key == Key.Escape) { FinishRecording(); return; }
            if (pending != null) return;
            ShowHint(null);
            if (Shortcut.IsModifier(key))
            {
                DrawKeys(modifiers, Key.None);
                return;
            }
            var candidate = new Shortcut(modifiers, key);
            string error = candidate.Validate();
            if (error != null)
            {
                DrawKeys(modifiers, Key.None);
                ShowHint(error);
                return;
            }
            pending = candidate;
            DrawKeys(modifiers, key);
        }

        private void OnKeyUp(object sender, KeyEventArgs e)
        {
            if (!recording) return;
            e.Handled = true;
            ReleaseKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers);
        }

        internal void ReleaseKey(Key key, ModifierKeys modifiers)
        {
            if (!recording) return;
            if (pending == null)
            {
                DrawKeys(modifiers, Key.None);
                return;
            }
            if (pending.Key != key) return;
            // Commit on key release so the recording gesture cannot trigger a switch.
            var next = editingCaps ? new Bindings(current.Layout, pending) : new Bindings(pending, current.Caps);
            pending = null;
            string error = next.Validate();
            if (error == null)
            {
                error = keyboard.Enable(next);
                if (error == null)
                {
                    try { file.Save(next); }
                    catch (Exception ex) when (ShortcutFile.IsFileError(ex)) { error = Ui.SaveFailed; }
                }
            }
            if (error != null)
            {
                FinishRecording();
                ShowHint(error, true);
                return;
            }
            current = next;
            shortcutError = null;
            FinishRecording(false);
        }

        private void ShowHint(string message, bool temporary = false)
        {
            clearHint.Stop();
            Hint.Text = message;
            Hint.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
            HelpHint.Text = message;
            HelpHint.Visibility = Hint.Visibility;
            if (temporary) clearHint.Start();
        }

        private void DrawKeys(ModifierKeys modifiers, Key key, bool? second = null)
        {
            bool caps = second ?? editingCaps;
            var badges = caps ? CapsKeys : Keycaps;
            var placeholder = caps ? CapsEmpty : EmptyKeys;
            badges.Children.Clear();
            foreach (var label in Shortcut.Labels(modifiers, key))
            {
                if (badges.Children.Count > 0)
                    badges.Children.Add(new TextBlock
                    {
                        Text = "+", Margin = new Thickness(6, 0, 6, 0), Foreground = ShortcutCaption.Foreground,
                        VerticalAlignment = VerticalAlignment.Center, FontSize = 13
                    });
                badges.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(7), MinWidth = 29, Height = 29,
                    Background = new SolidColorBrush(Color.FromArgb(40, 167, 226, 239)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(64, 205, 235, 255)),
                    BorderThickness = new Thickness(1, 1, 1, 2), Padding = new Thickness(8, 0, 8, 0),
                    Child = new TextBlock
                    {
                        Text = label, FontSize = 13, FontWeight = FontWeights.SemiBold,
                        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
                    }
                });
            }
            placeholder.Text = recording ? Ui.Press : Ui.Unassigned;
            placeholder.Visibility = badges.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            SetTip(badges, string.Join(" + ", Shortcut.Labels(modifiers, key)));
        }
    }
}
