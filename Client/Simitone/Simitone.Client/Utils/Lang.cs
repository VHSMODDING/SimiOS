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
    }
}
