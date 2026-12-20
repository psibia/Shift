using System;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Shift
{
    internal interface IKeyboard : IDisposable
    {
        event Action<ModifierKeys, bool> CapturedCaps;
        event Action<string> Warning;
        string Enable(Bindings bindings);
        string BeginCapture();
        void Pause();
    }

    internal enum CapsEffect { Pass, Consume, Layout, LayoutAndUnlock, CaptureDown, CaptureUp }

    // Keep the decision for one physical press until key-up, even if Shift is
    // released first. Windows handles an actual Caps toggle (including the LED).
    internal sealed class CapsFilter
    {
        private bool held, swallow, capturing;

        public CapsEffect Process(bool up, ModifierKeys modifiers, bool capsOn, bool record, Bindings bindings)
        {
            if (up)
            {
                if (!held) return CapsEffect.Pass;
                held = false;
                if (capturing && record) return CapsEffect.CaptureUp;
                return swallow ? CapsEffect.Consume : CapsEffect.Pass;
            }
            if (held) return CapsEffect.Consume;
            held = true;
            capturing = record;
            swallow = record;
            if (record) return CapsEffect.CaptureDown;
            if (bindings == null) return CapsEffect.Pass;

            if (bindings.Layout.Key == Key.CapsLock && bindings.Layout.Modifiers == modifiers)
            {
                swallow = !capsOn;
                return capsOn ? CapsEffect.LayoutAndUnlock : CapsEffect.Layout;
            }
            if (bindings.Caps.Key == Key.CapsLock && bindings.Caps.Modifiers == modifiers)
                return CapsEffect.Pass;
            // With bare Caps assigned to layout switching, a stray modifier
            // must not accidentally turn uppercase back on.
            if (bindings.Layout.Key == Key.CapsLock && bindings.Layout.Modifiers == ModifierKeys.None)
            {
                swallow = true;
                return CapsEffect.Consume;
            }
            return CapsEffect.Pass;
        }
    }

    internal sealed class NativeKeyboard : IKeyboard
    {
        private const int VkCaps = 0x14, KeyHook = 13, WmHotKey = 0x312, NoRepeat = 0x4000;
        private const int LayoutId = 0x5341, CapsId = 0x5342;
        private readonly HwndSource source;
        private readonly IntPtr handle;
        private readonly KeyboardCallback callback;
        private IntPtr hook;
        private CapsFilter filter;
        private Bindings active;
        private bool recording, layoutRegistered, capsRegistered;
        private int generation;

        public event Action<ModifierKeys, bool> CapturedCaps;
        public event Action<string> Warning;

        public NativeKeyboard(HwndSource source)
        {
            this.source = source;
            handle = source.Handle;
            callback = OnKeyboard;
            source.AddHook(OnMessage);
        }

        public string Enable(Bindings bindings)
        {
            Pause();
            string error = bindings.Validate();
            if (error != null) return error;
            // Non-Caps chords use only the hotkey service. A physical Caps Lock
            // for the Caps action needs no intervention at all.
            if (bindings.Layout.Key == Key.CapsLock) error = InstallFilter();
            else error = Register(bindings.Layout, LayoutId, out layoutRegistered);
            if (error == null && bindings.Caps.Key != Key.CapsLock)
                error = Register(bindings.Caps, CapsId, out capsRegistered);
            if (error != null) { Pause(); return error; }
            active = bindings;
            return null;
        }

        public string BeginCapture()
        {
            Pause();
            recording = true;
            string error = InstallFilter();
            if (error != null) Pause();
            return error;
        }

        private string InstallFilter()
        {
            filter = new CapsFilter();
            hook = SetWindowsHookEx(KeyHook, callback, GetModuleHandle(null), 0);
            return hook == IntPtr.Zero ? Ui.RegisterFailed(Marshal.GetLastWin32Error()) : null;
        }

        private string Register(Shortcut key, int id, out bool registered)
        {
            registered = RegisterHotKey(handle, id, (int)key.Modifiers | NoRepeat, key.VirtualKey);
            if (registered) return null;
            int error = Marshal.GetLastWin32Error();
            return error == 1409 ? Ui.Taken : Ui.RegisterFailed(error);
        }

        public void Pause()
        {
            generation++;
            active = null;
            recording = false;
            if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
            if (layoutRegistered) UnregisterHotKey(handle, LayoutId);
            if (capsRegistered) UnregisterHotKey(handle, CapsId);
            layoutRegistered = capsRegistered = false;
        }

        public void Dispose()
        {
            Pause();
            if (!source.IsDisposed) source.RemoveHook(OnMessage);
        }

        private static bool Down(int vk) => GetAsyncKeyState(vk) < 0;
        private static bool CapsOn => (GetKeyState(VkCaps) & 1) != 0;
        private static ModifierKeys Modifiers() =>
            (Down(0x10) ? ModifierKeys.Shift : 0) | (Down(0x11) ? ModifierKeys.Control : 0) |
            (Down(0x12) ? ModifierKeys.Alt : 0) | (Down(0x5b) || Down(0x5c) ? ModifierKeys.Windows : 0);

        private IntPtr OnKeyboard(int code, IntPtr message, IntPtr data)
        {
            // Ignore all non-Caps events and generated input. This callback runs
            // on the message thread. Defer layout work until the hook returns.
            if (code == 0 && Marshal.ReadInt32(data) == VkCaps)
            {
                int flags = Marshal.ReadInt32(data, 8);
                if ((flags & 0x10) == 0)
                {
                    bool up = (flags & 0x80) != 0;
                    var mods = Modifiers();
                    bool capture = recording && GetForegroundWindow() == handle;
                    var effect = filter.Process(up, mods, CapsOn, capture, active);
                    if (effect == CapsEffect.Layout || effect == CapsEffect.LayoutAndUnlock ||
                        effect == CapsEffect.CaptureDown || effect == CapsEffect.CaptureUp)
                        Queue(effect, mods, GetForegroundWindow());
                    if (effect != CapsEffect.Pass && effect != CapsEffect.LayoutAndUnlock)
                        return new IntPtr(1);
                }
            }
            return CallNextHookEx(IntPtr.Zero, code, message, data);
        }

        private void Queue(CapsEffect effect, ModifierKeys modifiers, IntPtr target)
        {
            int ticket = generation;
            source.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (ticket != generation) return;
                if (recording)
                {
                    if (GetForegroundWindow() == handle)
                        CapturedCaps?.Invoke(modifiers, effect == CapsEffect.CaptureUp);
                }
                else if (active != null) Switch(target, false);
            }));
        }

        private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr id, IntPtr data, ref bool handled)
        {
            if (msg != WmHotKey || active == null) return IntPtr.Zero;
            int chord = data.ToInt32();
            var key = new Shortcut((ModifierKeys)(chord & 15), KeyInterop.KeyFromVirtualKey(chord >> 16));
            if (id.ToInt32() == LayoutId && layoutRegistered && active.Layout.Matches(key))
            {
                handled = true;
                Switch(GetForegroundWindow(), CapsOn);
            }
            else if (id.ToInt32() == CapsId && capsRegistered && active.Caps.Matches(key))
            {
                handled = true;
                if (!ToggleCaps()) Warning?.Invoke(Ui.CapsFailed);
            }
            return IntPtr.Zero;
        }

        private void Switch(IntPtr target, bool resetCaps)
        {
            if (target == IntPtr.Zero || target != GetForegroundWindow()) return;
            if (resetCaps && !ToggleCaps()) Warning?.Invoke(Ui.CapsFailed);
            string error = LayoutSwitcher.Next(target);
            if (error != null) Warning?.Invoke(error);
        }

        // Only a user-assigned non-Caps shortcut can reach this path. The
        // standard configuration never generates keystrokes.
        private static bool ToggleCaps()
        {
            var press = new Input { Type = 1, Keyboard = new KeyboardInput { VirtualKey = VkCaps, ScanCode = 0x3a } };
            var release = press;
            release.Keyboard.Flags = 2;
            return SendInput(2, new[] { press, release }, Marshal.SizeOf(typeof(Input))) == 2;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct KeyboardInput
        {
            public ushort VirtualKey, ScanCode;
            public uint Flags, Time;
            public UIntPtr Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Input
        {
            public uint Type;
            public KeyboardInput Keyboard;
            // Native INPUT reserves enough space for MOUSEINPUT, which is
            // eight bytes larger than KEYBDINPUT on both x86 and x64.
            public uint Padding1, Padding2;
        }

        private delegate IntPtr KeyboardCallback(int code, IntPtr message, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int type, KeyboardCallback callback, IntPtr module, uint thread);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern short GetKeyState(int key);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr handle, int id, int mod, int key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr handle, int id);
        [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] keys, int size);
    }
}
