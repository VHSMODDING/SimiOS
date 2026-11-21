using FSO.Files.Formats.IFF.Chunks;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// SimiOS's own texts (menus, multiplayer, ages...) follow the game's language: French
    /// when the game is in French, English otherwise.
    /// </summary>
    public static class Lang
    {
        public static bool French => STR.DefaultLangCode == STRLangCode.French;
        public static string T(string fr, string en) => French ? fr : en;

        /// <summary>A text in the game's language, for the languages given (English otherwise).</summary>
        public static string Pick(string en, string fr, string de = null, string es = null, string it = null, string nl = null, string pt = null, string sv = null)
        {
            string r = null;
            switch (STR.DefaultLangCode)
            {
                case STRLangCode.French: r = fr; break;
                case STRLangCode.German: r = de; break;
                case STRLangCode.Spanish: r = es; break;
                case STRLangCode.Italian: r = it; break;
                case STRLangCode.Dutch: r = nl; break;
                case STRLangCode.Portuguese: r = pt; break;
                case STRLangCode.Swedish: r = sv; break;
            }
            return r ?? en;
        }

        /// <summary>
        /// Numbers ("§35 658"): the system's French separator is a narrow no-break space the
        /// game font does not have (drawn as "*"), so use a plain space, or a comma in English.
        /// </summary>
        public static System.Globalization.NumberFormatInfo NumberFormat
        {
            get
            {
                var format = (System.Globalization.NumberFormatInfo)System.Globalization.CultureInfo.InvariantCulture.NumberFormat.Clone();
                format.NumberGroupSeparator = French ? " " : ",";
                return format;
            }
        }
    }
}
