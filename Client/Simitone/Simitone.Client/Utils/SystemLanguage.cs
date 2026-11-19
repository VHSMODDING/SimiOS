using System;
using System.Diagnostics;
using System.Globalization;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// The computer's language, for the launcher's texts and the game language chosen by default
    /// on the first start. On macOS, apps opened from the Finder often have no LANG set, so the
    /// language comes from the system's preferences (AppleLanguages).
    /// </summary>
    public static class SystemLanguage
    {
        private static string _code;

        /// <summary>Two letters ("fr", "en"...) and, for English, the region ("en-GB").</summary>
        public static string Code
        {
            get
            {
                if (_code != null) return _code;
                _code = FromMacPreferences() ?? CultureInfo.CurrentUICulture.Name;
                if (string.IsNullOrEmpty(_code)) _code = "en";
                return _code;
            }
        }

        public static bool French => Code.StartsWith("fr", StringComparison.OrdinalIgnoreCase);

        /// <summary>Launcher texts: French on a French system, English otherwise.</summary>
        public static string T(string fr, string en) => French ? fr : en;

        private static string FromMacPreferences()
        {
            if (!OperatingSystem.IsMacOS()) return null;
            try
            {
                var info = new ProcessStartInfo("/usr/bin/defaults", "read -g AppleLanguages")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (var process = Process.Start(info))
                {
                    var output = process.StandardOutput.ReadToEnd();
                    process.WaitForExit(2000);
                    //(\n    "fr-FR",\n    "en-FR"\n): the first one is the system language
                    var start = output.IndexOf('"');
                    if (start < 0) return null;
                    var end = output.IndexOf('"', start + 1);
                    return end > start ? output.Substring(start + 1, end - start - 1) : null;
                }
            }
            catch (Exception) { return null; }
        }

        /// <summary>The Sims' language number for the system language (English US if the game has none).</summary>
        public static byte GameLanguageCode()
        {
            var code = Code.ToLowerInvariant();
            if (code.StartsWith("en-gb") || code.StartsWith("en-au") || code.StartsWith("en-ie")) return 2;
            switch (code.Length >= 2 ? code.Substring(0, 2) : code)
            {
                case "fr": return 3;
                case "de": return 4;
                case "it": return 5;
                case "es": return 6;
                case "nl": return 7;
                case "da": return 8;
                case "sv": return 9;
                case "nb": case "no": case "nn": return 10;
                case "fi": return 11;
                case "ru": return 13;
                case "pt": return 14;
                case "ja": return 15;
                case "pl": return 16;
                default: return 1;
            }
        }
    }
}
