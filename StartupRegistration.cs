using Microsoft.Win32;
using System;
using System.IO;
using System.Security;

namespace Shift
{
    internal enum StartupState { Off, On, DisabledByWindows, Unavailable }

    internal sealed class StartupRegistration
    {
        internal const string Argument = "--startup";
        private const string Name = "Shift";
        private const string CurrentVersion = @"Software\Microsoft\Windows\CurrentVersion";
        private readonly string entries;
        private readonly string approvals;
        private readonly string executable;
        private readonly string command;

        internal static StartupRegistration ForCurrentUser() =>
            new StartupRegistration(System.Windows.Forms.Application.ExecutablePath,
                CurrentVersion + @"\Run", CurrentVersion + @"\Explorer\StartupApproved\Run");

        // Tests supply isolated keys outside the Windows startup locations.
        internal StartupRegistration(string executable, string entries, string approvals)
        {
            this.entries = entries;
            this.approvals = approvals;
            this.executable = Path.GetFullPath(executable);
            command = "\"" + this.executable + "\" " + Argument;
        }

        private static bool Same(string left, string right) =>
            string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

        private bool IsCurrent(string value) =>
            Same(value, command) || Same(value, executable) || Same(value, "\"" + executable + "\"");

        private bool IsMovedCopy(string value)
        {
            // A portable Shift may have moved. Repair its stale entry only on an explicit click.
            const string suffix = "\" " + Argument;
            if (value == null || !value.StartsWith("\"") || value.Length <= suffix.Length + 1 ||
                !value.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return false;
            string path = value.Substring(1, value.Length - suffix.Length - 1);
            return path.EndsWith(@"\Shift.exe", StringComparison.OrdinalIgnoreCase) && !File.Exists(path);
        }

        private static bool RegistryError(Exception ex) =>
            ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException;

        internal StartupState Read()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(entries))
                {
                    var entry = key?.GetValue(Name);
                    if (entry == null) return StartupState.Off;
                    if (!IsCurrent(entry as string))
                        return IsMovedCopy(entry as string) ? StartupState.Off : StartupState.Unavailable;
                }
                // Respect a separate opt-out in Windows Settings / Task Manager.
                // Never write to the shell's approval flags.
                using (var key = Registry.CurrentUser.OpenSubKey(approvals))
                {
                    var flags = key?.GetValue(Name) as byte[];
                    if (flags != null && flags.Length > 0 && (flags[0] == 3 || flags[0] == 7))
                        return StartupState.DisabledByWindows;
                }
                return StartupState.On;
            }
            catch (Exception ex) when (RegistryError(ex)) { return StartupState.Unavailable; }
        }

        internal bool SetEnabled(bool enabled)
        {
            try
            {
                using (var key = enabled ? Registry.CurrentUser.CreateSubKey(entries) :
                    Registry.CurrentUser.OpenSubKey(entries, writable: true))
                {
                    if (key == null) return !enabled;
                    object entry = key.GetValue(Name);
                    if (entry != null && !IsCurrent(entry as string) && !(enabled && IsMovedCopy(entry as string)))
                        return false;
                    if (enabled)
                    {
                        if (command.Length > 260) return false;
                        key.SetValue(Name, command, RegistryValueKind.String);
                    }
                    else key.DeleteValue(Name, throwOnMissingValue: false);
                }
                return true;
            }
            catch (Exception ex) when (RegistryError(ex)) { return false; }
        }
    }
}
