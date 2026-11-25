using FSO.Common;

namespace FSO.Client.UI.Archive
{
    internal static class ArchiveLocale
    {
        private static bool Fr => (GlobalSettings.Default.CurrentLang ?? "").ToLowerInvariant() == "french";

        public static string Host => Fr ? "Héberger" : "Host";
        public static string JoinLan => Fr ? "Rejoindre LAN" : "Join LAN";
        public static string JoinOnline => Fr ? "Rejoindre en ligne" : "Join online";

        public static string LandingSubtitle => Fr
            ? "Héberge une ville, rejoins la LAN d'un ami, ou rejoins un serveur en ligne."
            : "Host a city, join a friend's LAN party, or join an online server.";

        public static string HostTooltip => Fr
            ? "Héberge ta propre ville. Les autres joueurs peuvent te rejoindre en LAN ou par Internet ; tu décides qui entre."
            : "Host your own city. Other players can join from your LAN or over the Internet; you decide who gets in.";
        public static string JoinLanTooltip => Fr
            ? "Rejoins un hôte sur ton réseau local. Tape son IP locale (ex. 192.168.1.42)."
            : "Join a host on your local network. Type their local IP address (e.g. 192.168.1.42).";
        public static string JoinOnlineTooltip => Fr
            ? "Rejoins un hôte via Internet. Tape son IP publique ou son nom de domaine."
            : "Join a host over the Internet. Type their public IP address or domain name.";

        public static string JoinLanTitle => Fr ? "Rejoindre une partie LAN" : "Join LAN party";
        public static string JoinOnlineTitle => Fr ? "Rejoindre un serveur en ligne" : "Join online server";

        public static string JoinLanDescription => Fr
            ? "Rejoins une partie LAN hébergée par quelqu'un sur ton réseau local. Tape l'IP locale de l'hôte (par exemple 192.168.1.42). L'hôte verra ta demande, alors utilise un pseudo qui permet de te reconnaître."
            : "Join a LAN party hosted by someone on your local network. Enter the host's local IP address (for example 192.168.1.42). The host will be asked to let you in, so use a display name that makes it clear who you are.";
        public static string JoinOnlineDescription => Fr
            ? "Rejoins un serveur hébergé en ligne par un autre joueur. Tape l'IP publique ou le nom de domaine de l'hôte. L'hôte verra ta demande, alors utilise un pseudo qui permet de te reconnaître."
            : "Join a server hosted online by another player. Enter the host's public IP address or domain name. The host will be asked to let you in, so use a display name that makes it clear who you are.";

        public static string DisplayName => Fr ? "Pseudo :" : "Display name:";
        public static string LanAddressLabel => Fr ? "IP locale de l'hôte :" : "Host's local IP:";
        public static string OnlineAddressLabel => Fr ? "Adresse de l'hôte :" : "Host's address:";
        public static string JoinButton => Fr ? "Rejoindre" : "Join";
    }
}
