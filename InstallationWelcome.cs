using System;
using System.IO;
using System.Security;

namespace Shift
{
    // This file belongs to one installation, not to the roaming preferences.
    // Setup copies it only if absent and removes it on uninstall.
    internal sealed class InstallationWelcome
    {
        internal const string FileName = "Shift.install";
        private readonly string path;

        internal InstallationWelcome(string directory)
        {
            path = Path.Combine(directory, FileName);
        }

        internal bool Pending
        {
            get
            {
                try { return File.Exists(path) && File.ReadAllText(path).Trim() == "pending"; }
                catch (Exception e) when (AccessError(e)) { return false; }
            }
        }

        internal bool MarkShown()
        {
            try
            {
                if (Pending) File.WriteAllText(path, "seen");
                return !Pending;
            }
            catch (Exception e) when (AccessError(e)) { return false; }
        }

        private static bool AccessError(Exception e) =>
            e is IOException || e is UnauthorizedAccessException || e is SecurityException;
    }
}
