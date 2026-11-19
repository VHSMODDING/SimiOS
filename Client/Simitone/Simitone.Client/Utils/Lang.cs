using FSO.Files.Formats.IFF.Chunks;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// Simitone's own texts (menus, multiplayer, ages...) follow the game's language: French
    /// when the game is in French, English otherwise.
    /// </summary>
    public static class Lang
    {
        public static bool French => STR.DefaultLangCode == STRLangCode.French;
        public static string T(string fr, string en) => French ? fr : en;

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
