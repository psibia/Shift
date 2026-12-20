using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace Shift
{
    // Embedded in the executable so that moving Shift.exe never loses a translation.
    internal static class Ui
    {
        private static readonly Dictionary<string, Dictionary<string, string>> Catalog =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> current;

        static Ui()
        {
            using (var reader = new StreamReader(typeof(Ui).Assembly.GetManifestResourceStream("Shift.Translations.txt")))
            {
                Dictionary<string, string> section = null;
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    if (line.StartsWith("[") && line.EndsWith("]"))
                    {
                        section = new Dictionary<string, string>();
                        Catalog.Add(line.Substring(1, line.Length - 2), section);
                        continue;
                    }
                    int pos = line.IndexOf('=');
                    section.Add(line.Substring(0, pos), line.Substring(pos + 1));
                }
            }
            Select(CultureInfo.CurrentUICulture);
        }

        internal static IEnumerable<string> Locales => Catalog.Keys;
        internal static string Locale { get; private set; }
        internal static IReadOnlyDictionary<string, string> Messages => current;
        internal static bool IsRtl => Locale == "ar";

        internal static void Select(CultureInfo culture)
        {
            // UI language follows the user's Windows display language, never the keyboard layout.
            string lang = culture.TwoLetterISOLanguageName;
            if (lang == "zh")
            {
                string tag = culture.Name.ToLowerInvariant();
                bool traditional = tag.Contains("hant") || tag == "zh-cht" ||
                    tag == "zh-tw" || tag == "zh-hk" || tag == "zh-mo";
                lang = traditional ? "zh-Hant" : "zh-Hans";
            }
            Locale = Catalog.ContainsKey(lang) ? lang : "en";
            current = Catalog[Locale];
        }

        internal static void Apply(FrameworkElement element)
        {
            element.Language = XmlLanguage.GetLanguage(Locale);
            element.FlowDirection = IsRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            string fonts;
            switch (Locale)
            {
                case "zh-Hans": fonts = "Microsoft YaHei UI, Segoe UI"; break;
                case "zh-Hant": fonts = "Microsoft JhengHei UI, Segoe UI"; break;
                case "ja": fonts = "Yu Gothic UI, Meiryo, Segoe UI"; break;
                case "ko": fonts = "Malgun Gothic, Segoe UI"; break;
                case "hi": case "bn": fonts = "Nirmala UI, Segoe UI"; break;
                case "th": fonts = "Leelawadee UI, Segoe UI"; break;
                default: fonts = "Segoe UI"; break;
            }
            System.Windows.Documents.TextElement.SetFontFamily(element, new FontFamily(fonts));
        }

        internal static string HelpTitle => current[nameof(HelpTitle)];
        internal static string HelpRecord => current[nameof(HelpRecord)];
        internal static string GotIt => current[nameof(GotIt)];
        internal static string Startup => current[nameof(Startup)];
        internal static string StartupFailed => current[nameof(StartupFailed)];
        internal static string StartupBlocked => current[nameof(StartupBlocked)];
        internal static string Settings => current[nameof(Settings)];
        internal static string Exit => current[nameof(Exit)];
        internal static string Hide => current[nameof(Hide)];
        internal static string Record => current[nameof(Record)];
        internal static string Cancel => current[nameof(Cancel)];
        internal static string Chord => current[nameof(Chord)];
        internal static string Press => current[nameof(Press)];
        internal static string Unassigned => current[nameof(Unassigned)];
        internal static string Reserved => current[nameof(Reserved)];
        internal static string Invalid => current[nameof(Invalid)];
        internal static string Taken => current[nameof(Taken)];
        internal static string RegisterFailed(object value) => string.Format(current[nameof(RegisterFailed)], value);
        internal static string SaveFailed => current[nameof(SaveFailed)];
        internal static string LoadFailed => current[nameof(LoadFailed)];
        internal static string Layout => current[nameof(Layout)];
        internal static string CapsAction => current[nameof(CapsAction)];
        internal static string Pause => current[nameof(Pause)];
        internal static string Resume => current[nameof(Resume)];
        internal static string Paused => current[nameof(Paused)];
        internal static string HelpSwitch => current[nameof(HelpSwitch)];
        internal static string HelpCaps => current[nameof(HelpCaps)];
        internal static string HelpTray => current[nameof(HelpTray)];
        internal static string Single => current[nameof(Single)];
        internal static string SwitchFailed => current[nameof(SwitchFailed)];
        internal static string CapsFailed => current[nameof(CapsFailed)];
    }
}
