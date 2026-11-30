using FSO.Client;
using FSO.Common;
using FSO.Common.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// Multiplayer city link on the local network, up to three players.
    ///
    /// The host owns the city: its save, its clock. It announces itself on the network
    /// (UDP broadcast) and accepts two guests (one TCP link each). Guests receive a copy of the save,
    /// follow the host's clock, and exchange presence through the host.
    ///
    /// Messages are frames: [int32 length][byte type][payload]. Network threads only queue work
    /// for the game thread (GameThread.NextUpdate).
    /// </summary>
    public static class CityNet
    {
        public const int TCP_PORT = 37570, DISCOVERY_PORT = 37571;
        public const string PROTOCOL = "simios-city-7"; //7: validated household transfers and transactional city reception
        public const int MAX_PLAYERS = 3;

        public sealed class PlayerInfo
        {
            public string Name, Address;
            public int House;
            public uint UID;
            public HashSet<uint> Busy = new HashSet<uint>();
            public bool Host;
            public bool LotHost;
        }

        public enum NetMode { Off, Host, Guest }
        public static NetMode Mode { get; private set; } = NetMode.Off;
        public static bool Active => Mode != NetMode.Off;
        /// <summary>Playing together: the other player is there and was let in by the host.</summary>
        public static bool Connected
        {
            get { if (Mode != NetMode.Host) return Peer != null && Accepted; lock (PeersLock) return HostPeers.Any(x => x.Accepted); }
        }
        private static bool Accepted;
        /// <summary>Host: a player asking to join, until the host answers.</summary>
        public static string PendingName { get; private set; }

        /// <summary>The player's name (asked on the first start), or the computer's.</summary>
        public static string PlayerName => PlayerProfile.Name ?? Environment.MachineName.Replace(".local", "");
        public static string PeerName => OtherPlayers.FirstOrDefault()?.Name;
        /// <summary>The other player's address (to join the lot they are on).</summary>
        public static string PeerAddress => OtherPlayers.FirstOrDefault()?.Address;
        public static string SaveName { get; private set; }
        public static uint LocalPlayerID { get; private set; } = 70000;

        /// <summary>Where the other player is: house number (0: neighbourhood view).</summary>
        public static int PeerHouse => OtherPlayers.FirstOrDefault()?.House ?? -1;
        public static IReadOnlyList<PlayerInfo> OtherPlayers
        {
            get { lock (PlayersLock) return Players.Values.Where(x => x.Name != PlayerName).Select(Clone).ToList(); }
        }
        public static PlayerInfo PlayerAtHouse(int house)
        {
            lock (PlayersLock) return Clone(Players.Values.FirstOrDefault(x => x.Name != PlayerName && x.House == house && x.LotHost)
                ?? Players.Values.FirstOrDefault(x => x.Name != PlayerName && x.House == house));
        }
        public static PlayerInfo PlayerNamed(string name)
        {
            lock (PlayersLock) return Players.TryGetValue(name ?? "", out var player) ? Clone(player) : null;
        }
        public static bool IsCityPlayerAddress(IPAddress address)
        {
            if (address == null) return false;
            lock (PlayersLock) return Players.Values.Any(x => SameAddress(address, x.Address));
        }
        public static bool IsCityPlayer(IPAddress address, uint uid)
        {
            if (address == null || uid < 70000) return false;
            lock (PlayersLock) return Players.Values.Any(x => x.Name != PlayerName && x.UID == uid && SameAddress(address, x.Address));
        }
        public static event Action OnChanged;
        public static string Status = "";

        /// <summary>Guest: the host's weather settings (null when not a guest), so both see the same sky.</summary>
        public static string HostWeatherMode;

        /// <summary>
        /// The whole city is paused (either player can pause, either can resume): both players'
        /// time stops, and each sees who paused it.
        /// </summary>
        public static bool Paused { get; private set; }
        public static string PausedBy { get; private set; }

        /// <summary>Our Sim invites the other player over (their phone rings).</summary>
        public static void SendInvite(string simName)
        {
            if (!Connected) return;
            try { SendAll(Msg.Invite, Encoding.UTF8.GetBytes(simName.Replace("|", "") + "|" + PlayerName)); } catch (Exception) { }
        }

        public static void SetPaused(bool paused)
        {
            if (!Connected || Paused == paused) return;
            Paused = paused;
            PausedBy = PlayerName;
            try { SendAll(Msg.Pause, Encoding.UTF8.GetBytes((paused ? "1|" : "0|") + PlayerName)); } catch (Exception) { }
            Changed();
        }
        public static int HostWeatherIntensity = 50;

        private enum Msg : byte { Hello = 1, Welcome = 2, SaveData = 3, Clock = 4, Presence = 5, Refused = 6, Bye = 7, FamilyUpdate = 8, FamilySynced = 9, Busy = 10, Weather = 11, Pause = 12, Invite = 13, Roster = 14, FamilySyncFailed = 15 }

        private sealed class PeerLink
        {
            public TcpClient Client;
            public NetworkStream Stream;
            public readonly object SendLock = new object();
            public string Name;
            public bool Accepted;
            public uint UID;
        }

        private static TcpListener Listener;
        private static TcpClient Peer;
        private static PeerLink GuestLink;
        private static readonly List<PeerLink> HostPeers = new List<PeerLink>();
        private static readonly object PeersLock = new object();
        private static readonly Dictionary<string, PlayerInfo> Players = new Dictionary<string, PlayerInfo>();
        private static readonly object PlayersLock = new object();
        private static UdpClient Beacon;
        private static Timer BeaconTimer, ClockTimer;
        private static int MyHouse;

        // ---------------- hosting ----------------

        /// <summary>Hosts the save being played: announce it and wait for a guest.</summary>
        public static void StartHost(string saveName)
        {
            Stop();
            Mode = NetMode.Host;
            SaveName = saveName;
            LocalPlayerID = 70000;
            lock (PlayersLock) Players[PlayerName] = new PlayerInfo { Name = PlayerName, Host = true, House = 0, UID = LocalPlayerID };
            Status = Lang.T("En attente d'un joueur…", "Waiting for a player…");
            try
            {
                Listener = new TcpListener(IPAddress.Any, TCP_PORT);
                Listener.Start();
                new Thread(AcceptLoop) { IsBackground = true, Name = "CityNet accept" }.Start();

                Beacon = new UdpClient { EnableBroadcast = true };
                BeaconTimer = new Timer((o) => SendBeacon(), null, 0, 1000);
                //(the clock is read on the game thread, never while the game changes it)
                ClockTimer = new Timer((o) => GameThread.NextUpdate((s) => SendClock()), null, 2000, 5000);
            }
            catch (Exception e)
            {
                Status = Lang.T("Impossible d'héberger : ", "Cannot host: ") + e.Message;
                Log(Status);
                Mode = NetMode.Off;
            }
            Changed();
        }

        private static void SendBeacon()
        {
            try
            {
                lock (PeersLock) if (HostPeers.Count(x => x.Accepted) >= MAX_PLAYERS - 1) return;
                var msg = Encoding.UTF8.GetBytes(string.Join("|", PROTOCOL, PlayerName, SaveName, TCP_PORT));
                Beacon?.Send(msg, msg.Length, new IPEndPoint(IPAddress.Broadcast, DISCOVERY_PORT));
            }
            catch (Exception) { }
        }

        private static void AcceptLoop()
        {
            while (Mode == NetMode.Host && Listener != null)
            {
                TcpClient client;
                try { client = Listener.AcceptTcpClient(); }
                catch (Exception) { return; }
                lock (PeersLock)
                {
                    if (HostPeers.Count(x => x.Accepted) >= MAX_PLAYERS - 1 || HostPeers.Any(x => !x.Accepted))
                    {
                        try { Write(client.GetStream(), Msg.Refused, Encoding.UTF8.GetBytes(Lang.T("La ville est complète ou une demande est en cours.", "The city is full or a request is pending."))); client.Close(); } catch { }
                        continue;
                    }
                }
                Attach(client);
            }
        }

        // ---------------- joining ----------------

        public class HostInfo
        {
            public string Name, Save, Address;
            public int Port;
            public DateTime Seen;
            public override string ToString() => Save + " (" + Name + ")";
        }

        private static UdpClient DiscoveryListener;
        private static readonly Dictionary<string, HostInfo> Found = new Dictionary<string, HostInfo>();

        /// <summary>Listens for cities announced on the network.</summary>
        public static void StartDiscovery()
        {
            StopDiscovery();
            try
            {
                DiscoveryListener = new UdpClient();
                DiscoveryListener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                DiscoveryListener.Client.Bind(new IPEndPoint(IPAddress.Any, DISCOVERY_PORT));
                //wake up regularly to notice when to stop: closing a socket that a thread is
                //blocked on hangs on macOS
                DiscoveryListener.Client.ReceiveTimeout = 500;
                new Thread(DiscoveryLoop) { IsBackground = true, Name = "CityNet discovery" }.Start();
            }
            catch (Exception e)
            {
                Log("discovery failed: " + e.Message);
            }
        }

        public static void StopDiscovery()
        {
            //the discovery thread sees this and closes its socket itself
            DiscoveryListener = null;
        }

        /// <summary>Closes a socket off the game thread (closing can wait for a blocked reader).</summary>
        private static void CloseLater(IDisposable socket)
        {
            if (socket == null) return;
            new Thread(() => { try { socket.Dispose(); } catch { } }) { IsBackground = true, Name = "CityNet close" }.Start();
        }

        private static void DiscoveryLoop()
        {
            var listener = DiscoveryListener;
            while (listener != null && listener == DiscoveryListener)
            {
                try
                {
                    if (listener.Available == 0 && !listener.Client.Poll(500000, SelectMode.SelectRead)) continue;
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    var data = listener.Receive(ref from);
                    var parts = Encoding.UTF8.GetString(data).Split('|');
                    if (parts.Length < 4 || parts[0] != PROTOCOL) continue;
                    lock (Found)
                    {
                        Found[from.Address + ":" + parts[3]] = new HostInfo
                        {
                            Name = parts[1], Save = parts[2], Address = from.Address.ToString(),
                            Port = int.TryParse(parts[3], out var port) ? port : TCP_PORT, Seen = DateTime.Now
                        };
                    }
                }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.TimedOut) { }
                catch (Exception) { break; }
            }
            try { listener?.Dispose(); } catch { }
        }

        /// <summary>Cities heard from in the last few seconds.</summary>
        public static List<HostInfo> Hosts
        {
            get
            {
                lock (Found) return Found.Values.Where(x => (DateTime.Now - x.Seen).TotalSeconds < 5).OrderBy(x => x.Name).ToList();
            }
        }

        /// <summary>Called on the game thread once the city's save has been received and saved.</summary>
        public static event Action<string, string> OnSaveReceived; //folder, name

        public static void Join(string address, int port = TCP_PORT)
        {
            Stop();
            Mode = NetMode.Guest;
            Status = Lang.T("Connexion à ", "Connecting to ") + address + "…";
            Changed();
            new Thread(() =>
            {
                try
                {
                    var client = new TcpClient();
                    var connect = client.BeginConnect(address, port, null, null);
                    if (!connect.AsyncWaitHandle.WaitOne(5000)) throw new Exception(Lang.T("pas de réponse", "no answer"));
                    client.EndConnect(connect);
                    Attach(client);
                    Send(Msg.Hello, Encoding.UTF8.GetBytes(string.Join("|", PROTOCOL, PlayerName.Replace("|", ""))));
                    Status = Lang.T("En attente de l'accord de l'hôte…", "Waiting for the host to let you in…");
                    Changed();
                }
                catch (Exception e)
                {
                    Status = Lang.T("Connexion impossible : ", "Cannot connect: ") + e.Message;
                    Log(Status);
                    Mode = NetMode.Off;
                    Changed();
                }
            }) { IsBackground = true, Name = "CityNet connect" }.Start();
        }

        // ---------------- connection ----------------

        private static void Attach(TcpClient client)
        {
            client.NoDelay = true;
            var link = new PeerLink { Client = client, Stream = client.GetStream() };
            if (Mode == NetMode.Host) lock (PeersLock) HostPeers.Add(link);
            else
            {
                GuestLink = link;
                Peer = client; //legacy connection-state checks
            }
            new Thread(() => ReadLoop(link)) { IsBackground = true, Name = "CityNet read" }.Start();
        }

        private static void ReadLoop(PeerLink link)
        {
            var client = link.Client;
            var stream = client.GetStream();
            var reader = new BinaryReader(stream);
            try
            {
                while (LinkActive(link))
                {
                    var length = reader.ReadInt32();
                    //until the host lets the player in, only small messages (a hello, an answer): no city-sized
                    //frames from someone nobody accepted
                    var limit = (link.Accepted || Mode == NetMode.Guest) ? 512 * 1024 * 1024 : 64 * 1024;
                    if (length < 1 || length > limit) throw new Exception("bad frame");
                    var type = (Msg)reader.ReadByte();
                    var payload = reader.ReadBytes(length - 1);
                    if (payload.Length != length - 1) throw new EndOfStreamException("incomplete frame");
                    if (!Allowed(link, type)) { Log("ignored " + type + " before being let in"); continue; }
                    Handle(link, type, payload);
                }
            }
            catch (Exception e)
            {
                Disconnected(link, e.Message);
            }
        }

        private static bool LinkActive(PeerLink link)
        {
            if (Mode != NetMode.Host) return GuestLink == link;
            lock (PeersLock) return HostPeers.Contains(link);
        }

        /// <summary>
        /// Host: a player not let in yet may only say hello or leave (no household written into the city, no
        /// pause, no invite). Guest: before the host's welcome, only its answer counts.
        /// </summary>
        private static bool Allowed(PeerLink link, Msg type)
        {
            if (link.Accepted || (Mode == NetMode.Guest && Accepted)) return true;
            if (Mode == NetMode.Host) return type == Msg.Hello || type == Msg.Bye;
            return type == Msg.Welcome || type == Msg.Refused || type == Msg.Bye;
        }

        private static readonly object DisconnectLock = new object();
        private static void Disconnected(PeerLink link, string why)
        {
            lock (DisconnectLock)
            {
                if (Mode == NetMode.Host)
                {
                    lock (PeersLock) if (!HostPeers.Remove(link)) return;
                    CloseLater(link.Client);
                    if (!string.IsNullOrEmpty(link.Name)) lock (PlayersLock) Players.Remove(link.Name);
                    PendingName = null;
                    Status = Lang.T("Un joueur est parti.", "A player left.");
                    BroadcastRoster();
                    Changed();
                }
                else
                {
                    if (GuestLink != link) return;
                    DisconnectedOnce(why);
                }
            }
        }

        private static void Disconnected(string why)
        {
            var link = GuestLink;
            if (link != null) Disconnected(link, why);
        }

        private static void DisconnectedOnce(string why)
        {
            Log("peer left: " + why);
            HostWeatherMode = null;
            Paused = false;
            Accepted = false;
            PendingName = null;
            var wasGuest = Mode == NetMode.Guest;
            CloseLater(Peer);
            GuestLink = null;
            Peer = null;
            lock (PlayersLock) Players.Clear();
            if (wasGuest)
            {
                FSO.SimAntics.Utils.SimiOSNeighbourGenerator.FamilyIDFloor = 0;
                Status = Lang.T("L'hôte a quitté la partie.", "The host left the game.");
                Mode = NetMode.Off;
            }
            else Status = Lang.T("Le joueur est parti. En attente d'un joueur…", "The player left. Waiting for a player…");
            Changed();
        }

        private static void Handle(PeerLink link, Msg type, byte[] payload)
        {
            if (Mode == NetMode.Host && (type == Msg.Welcome || type == Msg.SaveData || type == Msg.Clock
                || type == Msg.Weather || type == Msg.Roster || type == Msg.FamilySynced || type == Msg.FamilySyncFailed || type == Msg.Refused)) return;
            if (Mode == NetMode.Guest && (type == Msg.Hello || type == Msg.FamilyUpdate)) return;
            var text = (type == Msg.SaveData || type == Msg.FamilyUpdate) ? null : Encoding.UTF8.GetString(payload);
            switch (type)
            {
                case Msg.Hello: //host side
                    if (link.Accepted) return;
                    var hello = text.Split('|');
                    if (hello.Length < 2 || hello[0] != PROTOCOL)
                    {
                        Send(link, Msg.Refused, Encoding.UTF8.GetBytes(Lang.T("Version de SimiOS différente.", "Different SimiOS version.")));
                        Disconnected(link, "protocol mismatch");
                        return;
                    }
                    //the host decides who comes in
                    link.Name = hello[1].Trim();
                    if (link.Name.Length > 64) link.Name = link.Name.Substring(0, 64);
                    if (link.Name.Length == 0) { Disconnected(link, "empty player name"); return; }
                    PendingName = link.Name;
                    Status = PendingName + Lang.T(" demande à rejoindre la ville…", " asks to join the city…");
                    Log(Status);
                    GameThread.NextUpdate((s) => AskHost(link, link.Name));
                    Changed();
                    break;
                case Msg.Welcome: //guest side: the host let us in
                    var welcome = text.Split('|');
                    Accepted = true;
                    link.Accepted = true;
                    LocalPlayerID = welcome.Length > 2 && uint.TryParse(welcome[2], out var localUid) ? localUid : 70001;
                    Log("assigned city player id " + LocalPlayerID);
                    //households we create are numbered apart from the host's (no clash when both create one)
                    FSO.SimAntics.Utils.SimiOSNeighbourGenerator.FamilyIDFloor = (ushort)((LocalPlayerID - 70000) * 1000);
                    Status = Lang.T("Réception de la ville…", "Receiving the city…");
                    lock (PlayersLock) Players[welcome[0]] = new PlayerInfo { Name = welcome[0], Host = true, Address = (link.Client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() };
                    SaveName = welcome.Length > 1 ? welcome[1] : Lang.T("Ville", "City");
                    Changed();
                    break;
                case Msg.SaveData:
                    var folder = Unpack(payload);
                    Status = Lang.T("Ville reçue.", "City received.");
                    Log("city save received: " + folder);
                    GameThread.NextUpdate((s) => OnSaveReceived?.Invoke(folder, SaveName + Lang.T(" (avec ", " (with ") + PeerName + ")"));
                    Changed();
                    break;
                case Msg.Clock:
                    Log("clock " + text);
                    if (Mode == NetMode.Guest) GameThread.NextUpdate((s) => WorldClock.SetShared(text));
                    break;
                case Msg.Invite: //the other player's Sim phoned to invite us over
                    var inv = text.Split('|');
                    if (Mode == NetMode.Host) BroadcastExcept(link, Msg.Invite, payload);
                    GameThread.NextUpdate((s) => PhoneInvite.Invited(inv[0], inv.Length > 1 ? inv[1] : link.Name));
                    break;
                case Msg.Pause: //the other player paused or resumed the city
                    var pause = text.Split('|');
                    Paused = pause[0] == "1";
                    PausedBy = pause.Length > 1 ? pause[1] : PeerName;
                    if (Mode == NetMode.Host) BroadcastExcept(link, Msg.Pause, payload);
                    Log((Paused ? "paused by " : "resumed by ") + PausedBy);
                    Changed();
                    break;
                case Msg.Weather: //guest: the host's weather settings rule the city
                    var w = text.Split('|');
                    HostWeatherMode = w[0];
                    HostWeatherIntensity = w.Length > 1 && int.TryParse(w[1], out var wi) ? wi : 50;
                    break;
                case Msg.Presence:
                    var presence = text.Split('|');
                    var presenceName = Mode == NetMode.Host ? link.Name : (presence.Length > 1 ? presence[0] : link.Name);
                    var houseText = presence.Length > 1 ? presence[1] : presence[0];
                    var peerHouse = int.TryParse(houseText, out var house) ? house : 0;
                    var lotHost = presence.Length < 3 || presence[2] == "1";
                    UpdatePlayer(presenceName, peerHouse, null, null, lotHost);
                    //the household living there is the other player's, unless someone plays it already (they may be visiting)
                    if (peerHouse > 0)
                    {
                        var peerName = presenceName;
                        var at = (short)peerHouse;
                        GameThread.NextUpdate((s) =>
                        {
                            var fam = FSO.Content.Content.Get().Neighborhood.GetFamilyForHouse(at);
                            if (fam != null && fam.FamilyGUIDs.Length > 0 && SaveManager.GetOwner((int)fam.ChunkID) == null)
                                SaveManager.SetOwner((int)fam.ChunkID, peerName);
                        });
                    }
                    if (Mode == NetMode.Host) { BroadcastExcept(link, Msg.Presence, Encoding.UTF8.GetBytes(presenceName + "|" + peerHouse + "|" + (lotHost ? "1" : "0"))); BroadcastRoster(); }
                    Changed();
                    break;
                case Msg.Refused:
                    Status = Lang.T("Refusé : ", "Refused: ") + text;
                    Log(Status);
                    Stop();
                    break;
                case Msg.Bye:
                    Disconnected(link, "bye");
                    break;
                case Msg.FamilyUpdate: //host: the guest saved their household
                    GameThread.NextUpdate((s) =>
                    {
                        try
                        {
                            var result = CitySync.Apply(payload, link.Name);
                            Log("guest household saved into the city: " + result);
                            Send(link, Msg.FamilySynced, Encoding.UTF8.GetBytes(result));
                        }
                        catch (Exception e)
                        {
                            Log("guest household rejected: " + e.Message);
                            Send(link, Msg.FamilySyncFailed, Encoding.UTF8.GetBytes(e.Message));
                        }
                    });
                    break;
                case Msg.Busy: //the Sims the other player has (NPC registry)
                    var busy = new HashSet<uint>();
                    foreach (var part in text.Split(','))
                        if (uint.TryParse(part, out var guid)) busy.Add(guid);
                    var busyParts = text.Split('|');
                    var busyName = Mode == NetMode.Host ? link.Name : (busyParts.Length > 1 ? busyParts[0] : link.Name);
                    var busyText = busyParts.Length > 1 ? busyParts[1] : busyParts[0];
                    busy.Clear();
                    foreach (var part in busyText.Split(',')) if (uint.TryParse(part, out var guid)) busy.Add(guid);
                    UpdatePlayer(busyName, null, busy, null);
                    if (Mode == NetMode.Host) BroadcastExcept(link, Msg.Busy, Encoding.UTF8.GetBytes(busyName + "|" + busyText));
                    break;
                case Msg.FamilySyncFailed:
                    Status = Lang.T("La sauvegarde n'a pas été transmise à l'hôte : ", "The save was not sent to the host: ") + text;
                    Log(Status);
                    Changed();
                    GameThread.NextUpdate((s) =>
                    {
                        SimiOS.Client.UI.Panels.UIMobileAlert alert = null;
                        alert = new SimiOS.Client.UI.Panels.UIMobileAlert(new FSO.Client.UI.Controls.UIAlertOptions
                        {
                            Title = Lang.T("Synchronisation impossible", "Sync failed"),
                            Message = Status,
                            Buttons = FSO.Client.UI.Controls.UIAlertButton.Ok((b) => alert.Close())
                        });
                        FSO.Client.UI.Framework.UIScreen.GlobalShowDialog(alert, true);
                    });
                    break;
                case Msg.FamilySynced: //guest: the host has it
                    Log("household saved by the host: " + text);
                    GameThread.NextUpdate((s) => OnFamilySynced?.Invoke(text));
                    break;
                case Msg.Roster:
                    ApplyRoster(text);
                    Changed();
                    break;
            }
        }

        /// <summary>Host: "(name) wants to join your city. Let them in?"</summary>
        private static void AskHost(PeerLink link, string name)
        {
            if (!LinkActive(link) || PendingName != name) return;
            if (TestMode.NetTest == "host") { AnswerJoin(link, true); return; } //tests let the guest in
            SimiOS.Client.UI.Panels.UIMobileAlert ask = null;
            ask = new SimiOS.Client.UI.Panels.UIMobileAlert(new FSO.Client.UI.Controls.UIAlertOptions()
            {
                Title = Lang.T("Un joueur veut vous rejoindre", "A player wants to join"),
                Message = Lang.T("« " + name + " » veut rejoindre votre ville « " + SaveName + " ». L'accepter ?",
                                 "“" + name + "” wants to join your city “" + SaveName + "”. Let them in?"),
                Buttons = FSO.Client.UI.Controls.UIAlertButton.YesNo(
                    (b) => { ask.Close(); AnswerJoin(link, true); },
                    (b) => { ask.Close(); AnswerJoin(link, false); })
            });
            FSO.Client.UI.Framework.UIScreen.GlobalShowDialog(ask, true);
        }

        private static void AnswerJoin(PeerLink link, bool yes)
        {
            var name = PendingName;
            PendingName = null;
            if (!LinkActive(link) || name == null || link.Name != name) { Changed(); return; }
            lock (PlayersLock)
            {
                if (Players.ContainsKey(name)) yes = false;
            }
            if (!yes)
            {
                Log("refused " + name);
                try { Send(link, Msg.Refused, Encoding.UTF8.GetBytes(Lang.T("L'hôte a refusé votre demande.", "The host turned you down."))); } catch (Exception) { }
                lock (PeersLock) HostPeers.Remove(link);
                CloseLater(link.Client);
                Status = Lang.T("En attente d'un joueur…", "Waiting for a player…");
                Changed();
                return;
            }
            link.Accepted = true;
            var address = (link.Client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString();
            lock (PlayersLock)
            {
                var used = new HashSet<uint>(Players.Values.Select(x => x.UID));
                link.UID = Enumerable.Range(1, MAX_PLAYERS - 1).Select(x => 70000u + (uint)x).First(x => !used.Contains(x));
                Players[name] = new PlayerInfo { Name = name, Address = address, House = 0, UID = link.UID };
            }
            Accepted = true;
            Status = name + Lang.T(" a rejoint la ville.", " joined the city.");
            Log(Status);
            SendCity(link);
            BroadcastRoster();
            Changed();
        }

        /// <summary>Host: sends the save being played to the guest.</summary>
        private static void SendCity(PeerLink link)
        {
            try
            {
                Send(link, Msg.Welcome, Encoding.UTF8.GetBytes(PlayerName + "|" + SaveName + "|" + link.UID));
                Send(link, Msg.SaveData, Pack(SaveManager.CurrentPath));
                var time = WorldClock.Now();
                if (time != null) Send(link, Msg.Clock, Encoding.UTF8.GetBytes(time));
                var settings = FSO.Client.GlobalSettings.Default;
                Send(link, Msg.Weather, Encoding.UTF8.GetBytes(settings.WeatherMode + "|" + settings.WeatherIntensity));
                Send(link, Msg.Presence, Encoding.UTF8.GetBytes(PlayerName + "|" + MyHouse));
            }
            catch (Exception e)
            {
                Log("could not send the city: " + e.Message);
            }
        }

        private static void SendClock()
        {
            if (Mode != NetMode.Host || !Connected) return;
            var time = WorldClock.Now();
            if (time != null) SendAll(Msg.Clock, Encoding.UTF8.GetBytes(time));
            var settings = FSO.Client.GlobalSettings.Default;
            SendAll(Msg.Weather, Encoding.UTF8.GetBytes(settings.WeatherMode + "|" + settings.WeatherIntensity));
        }

        /// <summary>Guest: the household just saved goes into the host's city save.</summary>
        public static void SendFamily(FSO.Files.Formats.IFF.Chunks.FAMI family, int house)
        {
            if (Mode != NetMode.Guest || Peer == null || family == null) return;
            try
            {
                SendAll(Msg.FamilyUpdate, CitySync.Build(family, house));
                Log("household sent to the host");
            }
            catch (Exception e)
            {
                Log("could not send the household: " + e.Message);
            }
        }

        /// <summary>Sims on the other player's lot or in their household (they cannot come here).</summary>
        public static HashSet<uint> PeerBusy
        {
            get { lock (PlayersLock) return new HashSet<uint>(Players.Values.Where(x => x.Name != PlayerName).SelectMany(x => x.Busy)); }
        }

        public static void SendBusy(IEnumerable<uint> guids)
        {
            var set = new HashSet<uint>(guids);
            var text = PlayerName + "|" + string.Join(",", set);
            UpdatePlayer(PlayerName, null, set, null);
            SendAll(Msg.Busy, Encoding.UTF8.GetBytes(text));
        }

        /// <summary>Guest: called once the host has saved our household.</summary>
        public static event Action<string> OnFamilySynced;

        /// <summary>Tells the other player where we are (house number, 0 for the neighbourhood view).</summary>
        public static void SetPresence(int house, bool lotHost = true)
        {
            MyHouse = house;
            UpdatePlayer(PlayerName, house, null, null, lotHost);
            SendAll(Msg.Presence, Encoding.UTF8.GetBytes(PlayerName + "|" + house + "|" + (lotHost ? "1" : "0")));
        }

        private static void Send(Msg type, byte[] payload)
        {
            SendAll(type, payload);
        }

        private static void SendAll(Msg type, byte[] payload)
        {
            if (Mode == NetMode.Host)
            {
                List<PeerLink> links;
                lock (PeersLock) links = HostPeers.Where(x => x.Accepted).ToList();
                foreach (var link in links) Send(link, type, payload);
            }
            else if (GuestLink != null) Send(GuestLink, type, payload);
        }

        private static void Send(PeerLink link, Msg type, byte[] payload)
        {
            var stream = link?.Stream;
            if (stream == null) return;
            try
            {
                lock (link.SendLock) Write(stream, type, payload);
            }
            catch (Exception e)
            {
                Disconnected(link, e.Message);
            }
        }

        private static void BroadcastExcept(PeerLink source, Msg type, byte[] payload)
        {
            List<PeerLink> links;
            lock (PeersLock) links = HostPeers.Where(x => x.Accepted && x != source).ToList();
            foreach (var link in links) Send(link, type, payload);
        }

        private static void Write(Stream stream, Msg type, byte[] payload)
        {
            var header = new byte[5];
            BitConverter.GetBytes(payload.Length + 1).CopyTo(header, 0);
            header[4] = (byte)type;
            stream.Write(header, 0, 5);
            stream.Write(payload, 0, payload.Length);
            stream.Flush();
        }

        // ---------------- save transfer ----------------

        private static byte[] Pack(string folder)
        {
            using (var mem = new MemoryStream())
            {
                using (var zip = new ZipArchive(mem, ZipArchiveMode.Create, true))
                {
                    foreach (var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                    {
                        var rel = Path.GetRelativePath(folder, file).Replace('\\', '/');
                        zip.CreateEntryFromFile(file, rel, CompressionLevel.Fastest);
                    }
                }
                return mem.ToArray();
            }
        }

        private static string Unpack(byte[] data)
        {
            var identity = (PeerName ?? "") + "\n" + (SaveName ?? "");
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity))).Substring(0, 24);
            var root = Path.Combine(FSOEnvironment.UserDir, "Saves");
            Directory.CreateDirectory(root);
            var folder = Path.Combine(root, "city-" + hash);
            var staging = Path.Combine(root, ".city-staging-" + Guid.NewGuid().ToString("N"));
            var backupRoot = Path.Combine(FSOEnvironment.UserDir, "CityBackups");
            Directory.CreateDirectory(backupRoot);
            var backup = Path.Combine(backupRoot, "city-" + hash);
            try
            {
                Directory.CreateDirectory(staging);
                using (var mem = new MemoryStream(data))
                using (var zip = new ZipArchive(mem, ZipArchiveMode.Read))
                {
                    if (zip.Entries.Count > 10000) throw new InvalidDataException("too many save files");
                    long total = 0;
                    foreach (var entry in zip.Entries)
                    {
                        if (entry.Length > 256L * 1024 * 1024 || (total += entry.Length) > 1024L * 1024 * 1024)
                            throw new InvalidDataException("city save is too large");
                        var target = Path.GetFullPath(Path.Combine(staging, entry.FullName));
                        var prefix = Path.GetFullPath(staging).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                        if (!target.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                            throw new InvalidDataException("invalid save path");
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        if (entry.Name != "") entry.ExtractToFile(target, false);
                    }
                }
                if (!File.Exists(Path.Combine(staging, "Neighborhood.iff"))) throw new InvalidDataException("missing neighborhood");
                // Preserve the last known good copy until the replacement is fully extracted.
                if (Directory.Exists(backup)) Directory.Delete(backup, true);
                if (Directory.Exists(folder)) Directory.Move(folder, backup);
                try { Directory.Move(staging, folder); }
                catch { if (Directory.Exists(backup) && !Directory.Exists(folder)) Directory.Move(backup, folder); throw; }
                return folder;
            }
            finally { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
        }

        private static PlayerInfo Clone(PlayerInfo player)
        {
            if (player == null) return null;
            return new PlayerInfo { Name = player.Name, Address = player.Address, House = player.House, UID = player.UID, Host = player.Host, LotHost = player.LotHost, Busy = new HashSet<uint>(player.Busy) };
        }

        private static bool SameAddress(IPAddress address, string text)
        {
            if (!IPAddress.TryParse(text, out var other)) return false;
            if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
            if (other.IsIPv4MappedToIPv6) other = other.MapToIPv4();
            return address.Equals(other) || (IPAddress.IsLoopback(address) && IPAddress.IsLoopback(other));
        }

        private static void UpdatePlayer(string name, int? house, HashSet<uint> busy, string address, bool? lotHost = null)
        {
            if (string.IsNullOrEmpty(name)) return;
            lock (PlayersLock)
            {
                if (!Players.TryGetValue(name, out var player)) Players[name] = player = new PlayerInfo { Name = name };
                if (house != null) player.House = house.Value;
                if (busy != null) player.Busy = busy;
                if (!string.IsNullOrEmpty(address)) player.Address = address;
                if (lotHost != null) player.LotHost = lotHost.Value;
            }
        }

        private static string RosterText()
        {
            lock (PlayersLock) return string.Join("\n", Players.Values.Select(x =>
                Convert.ToBase64String(Encoding.UTF8.GetBytes(x.Name ?? "")) + "|" + (x.Address ?? "") + "|" + x.House + "|" + (x.Host ? "1" : "0") + "|" + x.UID + "|" + (x.LotHost ? "1" : "0")));
        }

        private static void ApplyRoster(string text)
        {
            var keep = new Dictionary<string, PlayerInfo>();
            foreach (var row in text.Split('\n'))
            {
                var parts = row.Split('|');
                if (parts.Length < 6) continue;
                string name;
                try { name = Encoding.UTF8.GetString(Convert.FromBase64String(parts[0])); } catch { continue; }
                if (string.IsNullOrEmpty(name)) continue;
                PlayerInfo old;
                lock (PlayersLock) Players.TryGetValue(name, out old);
                keep[name] = new PlayerInfo
                {
                    Name = name, Address = string.IsNullOrEmpty(parts[1]) ? old?.Address : parts[1], House = int.TryParse(parts[2], out var h) ? h : 0,
                    Host = parts[3] == "1", UID = uint.TryParse(parts[4], out var uid) ? uid : 0, LotHost = parts[5] == "1", Busy = old?.Busy ?? new HashSet<uint>()
                };
            }
            lock (PlayersLock)
            {
                Players.Clear();
                foreach (var pair in keep) Players[pair.Key] = pair.Value;
                if (!Players.ContainsKey(PlayerName)) Players[PlayerName] = new PlayerInfo { Name = PlayerName, House = MyHouse };
            }
        }

        private static void BroadcastRoster()
        {
            if (Mode == NetMode.Host) SendAll(Msg.Roster, Encoding.UTF8.GetBytes(RosterText()));
        }

        // ---------------- stop ----------------

        public static void Stop()
        {
            if (Mode != NetMode.Off && TestMode.Enabled) TestMode.Log("citynet stop from: " + Environment.StackTrace.Replace("\n", " <- "));
            FSO.SimAntics.Utils.SimiOSNeighbourGenerator.FamilyIDFloor = 0;
            HostWeatherMode = null;
            Paused = false;
            Accepted = false;
            PendingName = null;
            if (Connected) { try { SendAll(Msg.Bye, new byte[0]); } catch { } }
            try { BeaconTimer?.Dispose(); } catch { }
            try { ClockTimer?.Dispose(); } catch { }
            CloseLater(Beacon);
            var listener = Listener;
            if (listener != null) new Thread(() => { try { listener.Stop(); } catch { } }) { IsBackground = true }.Start();
            CloseLater(Peer);
            List<PeerLink> oldPeers;
            lock (PeersLock) { oldPeers = HostPeers.ToList(); HostPeers.Clear(); }
            foreach (var link in oldPeers) CloseLater(link.Client);
            BeaconTimer = ClockTimer = null;
            Beacon = null;
            Listener = null;
            Peer = null;
            GuestLink = null;
            lock (PlayersLock) Players.Clear();
            Mode = NetMode.Off;
            Changed();
        }

        private static void Changed()
        {
            GameThread.NextUpdate((s) => OnChanged?.Invoke());
        }

        private static void Log(string text)
        {
            Console.WriteLine("CityNet: " + text);
            TestMode.Log("citynet " + text);
        }
    }
}
