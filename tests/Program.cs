using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Shift.Tests
{
    internal sealed class TestKeyboard : IKeyboard
    {
        public Bindings Active;
        public event Action<ModifierKeys, bool> CapturedCaps;
        public event Action<string> Warning;
        public void Caps(ModifierKeys mods, bool up) => CapturedCaps?.Invoke(mods, up);
        public void Fail() => Warning?.Invoke(Ui.SwitchFailed);
        public string Enable(Bindings bindings)
        {
            if (bindings.Layout.Key == Key.F23) return Ui.Taken;
            Active = bindings;
            return null;
        }
        public void Pause() => Active = null;
        public string BeginCapture() { Pause(); return null; }
        public void Dispose() => Pause();
    }

    internal static class Tests
    {
        private static readonly string Session = Guid.NewGuid().ToString("N");
        private static readonly string Root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "runs", Session);
        private static readonly string KeyPath = @"Software\ShiftTests-" + Session;
        private static readonly StartupRegistration Startup = new StartupRegistration(
            Path.Combine(Root, "Shift.exe"), KeyPath + @"\Startup", KeyPath + @"\Approval");
        private static int checks;

        private static void Check(bool pass, string label)
        {
            if (!pass) throw new InvalidOperationException(label);
            ++checks;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try
            {
                Directory.CreateDirectory(Root);
                if (args.Length == 3 && args[0] == "--installation-probe")
                    Guide(args[1], args[2] == "pending");
                else
                {
                    Logic();
                    NativeRequest();
                    NativeRegistration();
                    Check(Startup.Read() == StartupState.Off, "initial startup state");
                    Check(Startup.SetEnabled(true) && Startup.Read() == StartupState.On, "enable isolated startup");
                    using (var key = Registry.CurrentUser.OpenSubKey(KeyPath + @"\Startup"))
                        Check((string)key.GetValue("Shift") == "\"" + Path.Combine(Root, "Shift.exe") +
                            "\" --startup", "quoted startup path");
                    Check(Startup.SetEnabled(false) && Startup.Read() == StartupState.Off, "disable startup");
                    File.WriteAllText(Path.Combine(Root, InstallationWelcome.FileName), "pending");
                    Guide(Root, true);
                    Guide(Root, false);
                    Views();
                    Edit();
                }
                Console.WriteLine("PASS " + checks + " checks. Artifacts " + Root);
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
            finally
            {
                Registry.CurrentUser.DeleteSubKeyTree(KeyPath, false);
                app.Shutdown();
            }
        }

        private static void Logic()
        {
            var f = new CapsFilter();
            var pair = Bindings.Default;
            Check(pair.Layout.ToString() == "Caps Lock" && pair.Caps.ToString() == "Shift + Caps Lock", "defaults");
            Check(f.Process(false, 0, false, false, pair) == CapsEffect.Layout, "Caps switches layout");
            Check(f.Process(false, 0, false, false, pair) == CapsEffect.Consume, "suppress autorepeat");
            Check(f.Process(true, ModifierKeys.Shift, false, false, pair) == CapsEffect.Consume, "eat matching release");
            Check(f.Process(false, 0, true, false, pair) == CapsEffect.LayoutAndUnlock, "let Caps turn itself off");
            Check(f.Process(true, 0, false, false, pair) == CapsEffect.Pass, "native release");
            Check(f.Process(false, ModifierKeys.Shift, false, false, pair) == CapsEffect.Pass, "Shift+Caps uses native toggle");
            Check(f.Process(true, 0, true, false, pair) == CapsEffect.Pass, "early Shift release");
            var custom = new Bindings(pair.Layout, new Shortcut(ModifierKeys.Control, Key.CapsLock));
            Check(f.Process(false, ModifierKeys.Shift, false, false, custom) == CapsEffect.Consume, "old chord removed");
            Check(f.Process(true, 0, false, false, custom) == CapsEffect.Consume, "old chord release");
            Check(f.Process(false, ModifierKeys.Control, false, false, custom) == CapsEffect.Pass, "custom toggle");
            Check(f.Process(true, 0, true, false, custom) == CapsEffect.Pass, "custom toggle release");
            Check(f.Process(false, 0, false, true, pair) == CapsEffect.CaptureDown, "capture press");
            Check(f.Process(true, 0, false, true, pair) == CapsEffect.CaptureUp, "capture release");
            Check(new Bindings(pair.Layout, pair.Layout).Validate() == Ui.Taken, "duplicate");
            Check(new Shortcut(0, Key.RightShift).Validate() == Ui.Invalid, "modifier only");
            Check(new Shortcut(0, Key.F12).Validate() == Ui.Reserved, "reserved");
            Check(Marshal.SizeOf(typeof(NativeKeyboard.Input)) == (IntPtr.Size == 8 ? 40 : 28), "native INPUT size");
            var a = new IntPtr(1);
            var b = new IntPtr(2);
            var c = new IntPtr(3);
            Check(LayoutSwitcher.Following(new[] { a, b, c }, a) == b, "advance");
            Check(LayoutSwitcher.Following(new[] { a, b, c }, c) == a, "wrap");
            Check(LayoutSwitcher.Following(new[] { a, c }, b) == a, "removed layout");
            Check(LayoutSwitcher.Following(new[] { a }, a) == IntPtr.Zero, "only one");
            Check(LayoutSwitcher.Following(Array.Empty<IntPtr>(), a) == IntPtr.Zero, "empty");
            var file = new ShortcutFile(Root);
            file.Save(pair);
            Check(file.Read().Caps.Matches(pair.Caps), "read");
            File.WriteAllText(Path.Combine(Root, "shortcuts.txt"), "0,20,0,20");
            try { file.Read(); throw new Exception("invalid duplicate not detected"); }
            catch (InvalidDataException) { ++checks; }
            file.Save(pair);
        }

        // Request a switch only in our own test window and consume the message
        // before Windows applies it. No input is generated on the desktop.
        private static void NativeRequest()
        {
            IntPtr[] layouts = LayoutSwitcher.Available();
            Console.WriteLine("Installed layouts: " + layouts.Length);
            Check(layouts.Length > 0, "enumerate installed keyboards");
            using (var target = new HwndSource(new HwndSourceParameters("Shift message test")
                { WindowStyle = 0, Width = 5, Height = 5, PositionX = -18000, PositionY = -18000 }))
            {
                IntPtr received = IntPtr.Zero;
                target.AddHook((IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
                {
                    if (msg == 0x50) { received = lp; handled = true; }
                    return IntPtr.Zero;
                });
                var result = LayoutSwitcher.Next(target.Handle);
                Idle();
                Check(layouts.Length == 1 ? result == Ui.Single :
                    result == null && layouts.Contains(received), "WM_INPUTLANGCHANGEREQUEST to private window");
            }
        }

        private static void NativeRegistration()
        {
            using (var icon = Tray.LoadIcon("Shift"))
            using (var pause = Tray.LoadIcon("Paused"))
                Check(icon.Width >= 16 && pause.Width == icon.Width, "normal and paused tray icons");

            // Test the OS hotkey service with two rarely used chords. Never
            // enable a global keyboard hook or generate keystrokes in tests.
            const ModifierKeys mods = ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Shift;
            var pair = new Bindings(new Shortcut(mods, Key.F23), new Shortcut(mods, Key.F24));
            using (var first = new HwndSource(new HwndSourceParameters("Shift test A") { WindowStyle = 0 }))
            using (var second = new HwndSource(new HwndSourceParameters("Shift test B") { WindowStyle = 0 }))
            using (var a = new NativeKeyboard(first))
            using (var b = new NativeKeyboard(second))
            {
                Check(a.Enable(pair) == null, "register two native shortcuts");
                Check(b.Enable(pair) == Ui.Taken, "native shortcut conflict");
                a.Pause();
                Check(b.Enable(pair) == null, "pause returns shortcuts to Windows");
                b.Pause();
                Check(a.Enable(pair) == null, "resume registration");
            }
        }

        private static SettingsWindow Make(string directory, TestKeyboard keyboard) =>
            new SettingsWindow(new ShortcutFile(Root), Startup, new InstallationWelcome(directory), keyboard)
            {
                WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, Left = -18000, Top = -18000
            };

        private static void Idle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        private static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        private static void Guide(string directory, bool pending)
        {
            var welcome = new InstallationWelcome(directory);
            var w = Make(directory, new TestKeyboard());
            bool open = w.InitializeShortcut();
            Check(welcome.Pending == pending, "do not consume guide in background");
            if (pending) Check(open, "guide will open");
            w.Show();
            Idle();
            Check(w.ShowingHelp == pending && !welcome.Pending, "guide shown once");
            w.Hide();
            w.Show();
            Check(!w.ShowingHelp, "guide not repeated on reopening");
            Click(w.HelpButton);
            Check(w.ShowingHelp, "manual help");
            Click(w.GotItButton);
            Check(!w.ShowingHelp, "dismiss");
            w.CloseForExit();
        }

        private static void Render(FrameworkElement element, string filename)
        {
            element.UpdateLayout();
            Idle();
            element.UpdateLayout();
            var image = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth),
                (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            image.Render(element);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var output = File.Create(Path.Combine(Root, filename + ".png"))) encoder.Save(output);
        }

        private static void Views()
        {
            Ui.Select(new CultureInfo("sv-SE"));
            Check(Ui.Locale == "en", "fallback");
            Ui.Select(new CultureInfo("zh-TW"));
            Check(Ui.Locale == "zh-Hant", "traditional Chinese");
            var keys = Ui.Messages.Keys.OrderBy(k => k).ToArray();
            Check(Ui.Locales.Count() == 21, "21 locale variants");
            foreach (var lang in Ui.Locales)
            {
                Ui.Select(new CultureInfo(lang));
                Check(Ui.Locale == lang && keys.SequenceEqual(Ui.Messages.Keys.OrderBy(k => k)), lang + " keys");
                Check(Ui.Messages.Values.All(t => !string.IsNullOrWhiteSpace(t)), lang + " missing text");
                var w = Make(Root, new TestKeyboard());
                Check(!w.InitializeShortcut(true), "silent startup");
                w.Show();
                Render(w, lang);
                Check(w.ActualHeight < 500 && w.ActualHeight > 300, lang + " settings size " + w.ActualHeight);
                Check(w.RecordButton.FocusVisualStyle == null && w.CapsRecordButton.FocusVisualStyle == null, "no stock focus");
                Check(w.RecordIcon.ActualWidth == 16 && w.RecordIcon.ActualHeight == 16, "record icon");
                Click(w.HelpButton);
                Render(w, lang + "-help");
                Check(w.ShowingHelp && w.HelpHeading.Text == Ui.HelpTitle && w.ActualHeight < 625,
                    lang + " help size " + w.ActualHeight);
                Click(w.GotItButton);
                var menu = new TrayMenu(w, () => { });
                Check((string)menu.PauseItem.Header == Ui.Pause && (string)menu.ExitItem.Header == Ui.Exit, lang + " tray");
                if (lang == "ru")
                {
                    menu.Measure(new Size(500, 500));
                    menu.Arrange(new Rect(menu.DesiredSize));
                    Render(menu, "menu");
                }
                w.CloseForExit();
            }
            Console.WriteLine("PASS rendered settings, help and tray resources for all locales");
        }

        private static void Edit()
        {
            Ui.Select(new CultureInfo("ru-RU"));
            var keyboard = new TestKeyboard();
            var w = Make(Root, keyboard);
            w.InitializeShortcut();
            w.Show();
            Idle();
            w.StartupSwitch.IsChecked = true;
            Check(Startup.Read() == StartupState.On, "startup toggle on");
            w.StartupSwitch.IsChecked = false;
            Check(Startup.Read() == StartupState.Off, "startup toggle off");
            Click(w.RecordButton);
            Render(w, "record");
            Check(w.Recording && keyboard.Active == null, "disarm while recording");
            w.CaptureKey(Key.Pause, 0);
            Check(w.Current.Layout.Key == Key.CapsLock, "wait for release");
            w.ReleaseKey(Key.Pause, 0);
            Check(!w.Recording && keyboard.Active.Layout.Key == Key.Pause, "single-key shortcut");
            Click(w.CapsRecordButton);
            w.CaptureKey(Key.Pause, 0);
            w.ReleaseKey(Key.Pause, 0);
            Check(keyboard.Active.Caps.Matches(Bindings.Default.Caps) && w.Hint.Text == Ui.Taken, "duplicate rollback");
            Click(w.CapsRecordButton);
            w.CaptureKey(Key.F8, ModifierKeys.Control | ModifierKeys.Alt);
            w.ReleaseKey(Key.F8, 0);
            Check(keyboard.Active.Caps.ToString() == "Ctrl + Alt + F8", "second combination");
            Click(w.RecordButton);
            w.CaptureKey(Key.F23, 0);
            w.ReleaseKey(Key.F23, 0);
            Check(keyboard.Active.Layout.Key == Key.Pause && w.Hint.Text == Ui.Taken, "registration rollback");
            Click(w.RecordButton);
            keyboard.Caps(0, false);
            keyboard.Caps(0, true);
            var stored = new ShortcutFile(Root).Read();
            Check(stored.Layout.Key == Key.CapsLock && stored.Caps.Key == Key.F8, "Caps capture and atomic save");
            Click(w.CapsRecordButton);
            w.CaptureKey(Key.Escape, 0);
            Check(!w.Recording && keyboard.Active.Caps.Key == Key.F8, "cancel");
            w.TogglePause();
            Check(w.Paused && keyboard.Active == null && !w.RecordButton.IsEnabled, "pause releases shortcuts");
            Render(w, "paused");
            Click(w.ResumeButton);
            Check(!w.Paused && keyboard.Active != null, "resume");
            keyboard.Fail();
            Check(w.Hint.Text == Ui.SwitchFailed, "warning");
            w.CloseForExit();
            Check(keyboard.Active == null, "clean exit");
        }
    }
}
