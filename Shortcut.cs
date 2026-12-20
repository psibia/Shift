using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using System.Security;

namespace Shift
{
    internal sealed class Shortcut
    {
        public bool Matches(Shortcut other) => other != null && Modifiers == other.Modifiers && VirtualKey == other.VirtualKey;
        public ModifierKeys Modifiers { get; }
        public Key Key { get; }
        public int VirtualKey => KeyInterop.VirtualKeyFromKey(Key);

        public Shortcut(ModifierKeys modifiers, Key key)
        {
            Modifiers = modifiers;
            Key = key;
        }

        public static bool IsModifier(Key key) =>
            key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt ||
            key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin;

        public string Validate()
        {
            if (Key == Key.F12) return Ui.Reserved;
            if (VirtualKey <= 0 || Key == Key.Escape || IsModifier(Key) || ((int)Modifiers & ~15) != 0)
                return Ui.Invalid;
            return null;
        }

        public static IEnumerable<string> Labels(ModifierKeys modifiers, Key key)
        {
            if (modifiers.HasFlag(ModifierKeys.Control)) yield return "Ctrl";
            if (modifiers.HasFlag(ModifierKeys.Alt)) yield return "Alt";
            if (modifiers.HasFlag(ModifierKeys.Shift)) yield return "Shift";
            if (modifiers.HasFlag(ModifierKeys.Windows)) yield return "Win";
            if (key == Key.None) yield break;
            if (key >= Key.D0 && key <= Key.D9) yield return (key - Key.D0).ToString();
            else if (key >= Key.NumPad0 && key <= Key.NumPad9) yield return "Num " + (key - Key.NumPad0);
            else if (key == Key.CapsLock) yield return "Caps Lock";
            else if (key == Key.Return) yield return "Enter";
            else if (key == Key.Prior) yield return "Page Up";
            else if (key == Key.Next) yield return "Page Down";
            else yield return new KeyConverter().ConvertToInvariantString(key);
        }

        public override string ToString() => string.Join(" + ", Labels(Modifiers, Key));
    }

    internal sealed class Bindings
    {
        internal static readonly Bindings Default = new Bindings(new Shortcut(ModifierKeys.None, Key.CapsLock),
            new Shortcut(ModifierKeys.Shift, Key.CapsLock));

        internal Shortcut Layout { get; }
        internal Shortcut Caps { get; }

        internal Bindings(Shortcut layout, Shortcut caps)
        {
            Layout = layout;
            Caps = caps;
        }

        internal string Validate() => Layout.Validate() ?? Caps.Validate() ?? (Layout.Matches(Caps) ? Ui.Taken : null);
    }

    internal sealed class ShortcutFile
    {
        private readonly string path;
        public ShortcutFile(string directory) => path = Path.Combine(directory, "shortcuts.txt");

        public Bindings Read()
        {
            if (!File.Exists(path)) return null;
            var parts = File.ReadAllText(path).Trim().Split(',');
            if (parts.Length != 4) throw new InvalidDataException();
            var result = new Bindings(Parse(parts[0], parts[1]), Parse(parts[2], parts[3]));
            if (result.Validate() != null) throw new InvalidDataException();
            return result;
        }

        private static Shortcut Parse(string mask, string key)
        {
            if (!int.TryParse(mask, out int bits) || !int.TryParse(key, out int vk) || vk < 1 || vk > 254)
                throw new InvalidDataException();
            return new Shortcut((ModifierKeys)bits, KeyInterop.KeyFromVirtualKey(vk));
        }

        public void Save(Bindings shortcuts)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllText(temp, string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}",
                (int)shortcuts.Layout.Modifiers, shortcuts.Layout.VirtualKey,
                (int)shortcuts.Caps.Modifiers, shortcuts.Caps.VirtualKey));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        internal static bool IsFileError(Exception ex) =>
            ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException || ex is InvalidDataException;
    }
}
