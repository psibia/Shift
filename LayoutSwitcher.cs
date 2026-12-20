using System;
using System.Runtime.InteropServices;

namespace Shift
{
    internal static class LayoutSwitcher
    {
        private const uint ChangeRequest = 0x0050;

        internal static IntPtr Following(IntPtr[] layouts, IntPtr current)
        {
            if (layouts.Length == 0) return IntPtr.Zero;
            int index = Array.IndexOf(layouts, current);
            for (int step = 1; step <= layouts.Length; step++)
            {
                IntPtr next = layouts[(index + step) % layouts.Length];
                if (next != IntPtr.Zero && next != current) return next;
            }
            return IntPtr.Zero;
        }

        internal static IntPtr[] Available()
        {
            int count = GetKeyboardLayoutList(0, null);
            if (count <= 0) return Array.Empty<IntPtr>();
            var result = new IntPtr[count];
            int actual = GetKeyboardLayoutList(result.Length, result);
            if (actual < count) Array.Resize(ref result, Math.Max(actual, 0));
            return result;
        }

        internal static string Next(IntPtr window)
        {
            uint thread = GetWindowThreadProcessId(window, IntPtr.Zero);
            if (thread == 0) return Ui.SwitchFailed;
            var info = new GuiInfo { Size = Marshal.SizeOf(typeof(GuiInfo)) };
            IntPtr focus = GetGUIThreadInfo(thread, ref info) && info.Focus != IntPtr.Zero ? info.Focus : window;
            uint inputThread = GetWindowThreadProcessId(focus, IntPtr.Zero);
            if (inputThread == 0) return Ui.SwitchFailed;
            var current = GetKeyboardLayout(inputThread);
            var list = Available();
            if (list.Length == 0 || current == IntPtr.Zero) return Ui.SwitchFailed;
            IntPtr next = Following(list, current);
            if (next == IntPtr.Zero) return Ui.Single;
            // Ask the focused application to select a specific installed HKL.
            // The target can decline, e.g. when it manages input itself.
            return PostMessage(focus, ChangeRequest, IntPtr.Zero, next) ? null : Ui.SwitchFailed;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GuiInfo
        {
            public int Size, Flags;
            public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr process);
        [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
        [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll")] private static extern int GetKeyboardLayoutList(int capacity, [Out] IntPtr[] layouts);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostMessage(IntPtr target, uint message, IntPtr wParam, IntPtr lParam);
    }
}
