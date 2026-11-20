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
using System.Text;
using System.Threading;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// Multiplayer city link on the local network, two players.
    ///
    /// The host owns the city: its save, its clock. It announces itself on the network
    /// (UDP broadcast) and accepts one guest (TCP). The guest receives a copy of the save, follows
    /// the host's clock, and both tell each other where they are (presence).
    ///
    /// Messages are frames: [int32 length][byte type][payload]. Network threads only queue work
    /// for the game thread (GameThread.NextUpdate).
    /// </summary>
    public static class CityNet
    {
        public const int TCP_PORT = 37570, DISCOVERY_PORT = 37571;
        public const string PROTOCOL = "simios-city-5"; //4: TSO objects, casino; 5: visitors pay from their own money (both players need the same build)

        public enum NetMode { Off, Host, Guest }
        public static NetMode Mode { get; private set; } = NetMode.Off;
        public static bool Active => Mode != NetMode.Off;
        /// <summary>Playing together: the other player is there and was let in by the host.</summary>
        public static bool Connected => Peer != null && Accepted;
        private static bool Accepted;
        /// <summary>Host: a player asking to join, until the host answers.</summary>
        public static string PendingName { get; private set; }

        /// <summary>The player's name (asked on the first start), or the computer's.</summary>
        public static string PlayerName => PlayerProfile.Name ?? Environment.MachineName.Replace(".local", "");
        public static string PeerName { get; private set; }
        /// <summary>The other player's address (to join the lot they are on).</summary>
        public static string PeerAddress => (Peer?.Client?.RemoteEndPoint as IPEndPoint)?.Address.ToString();
        public static string SaveName { get; private set; }

        /// <summary>Where the other player is: house number (0: neighbourhood view).</summary>
        public static int PeerHouse { get; private set; } = -1;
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
            try { Send(Msg.Invite, Encoding.UTF8.GetBytes(simName.Replace("|", "") + "|" + PlayerName)); } catch (Exception) { }
        }

        public static void SetPaused(bool paused)
        {
            if (!Connected || Paused == paused) return;
            Paused = paused;
            PausedBy = PlayerName;
            try { Send(Msg.Pause, Encoding.UTF8.GetBytes((paused ? "1|" : "0|") + PlayerName)); } catch (Exception) { }
            Changed();
        }
        public static int HostWeatherIntensity = 50;

        private enum Msg : byte { Hello = 1, Welcome = 2, SaveData = 3, Clock = 4, Presence = 5, Refused = 6, Bye = 7, FamilyUpdate = 8, FamilySynced = 9, Busy = 10, Weather = 11, Pause = 12, Invite = 13 }

        private static TcpListener Listener;
        private static TcpClient Peer;
        private static NetworkStream PeerStream;
        private static readonly object SendLock = new object();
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
                if (Peer != null) return; //only two players: stop announcing once someone joined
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
                if (Peer != null)
                {
                    //two players for now
                    try { Write(client.GetStream(), Msg.Refused, Encoding.UTF8.GetBytes(Lang.T("La ville est complète.", "The city is full."))); client.Close(); } catch { }
                    continue;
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
                    Send(Msg.Hello, Encoding.UTF8.GetBytes(string.Join("|", PROTOCOL, PlayerName)));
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
            Peer = client;
            PeerStream = client.GetStream();
            new Thread(() => ReadLoop(client)) { IsBackground = true, Name = "CityNet read" }.Start();
        }

        private static void ReadLoop(TcpClient client)
        {
            var stream = client.GetStream();
            var reader = new BinaryReader(stream);
            try
            {
                while (client == Peer)
                {
                    var length = reader.ReadInt32();
                    //until the host lets the player in, only small messages (a hello, an answer): no city-sized
                    //frames from someone nobody accepted
                    var limit = (Accepted || Mode == NetMode.Guest) ? 512 * 1024 * 1024 : 64 * 1024;
                    if (length < 1 || length > limit) throw new Exception("bad frame");
                    var type = (Msg)reader.ReadByte();
                    var payload = reader.ReadBytes(length - 1);
                    if (!Allowed(type)) { Log("ignored " + type + " before being let in"); continue; }
                    Handle(type, payload);
                }
            }
            catch (Exception e)
            {
                if (client == Peer) Disconnected(e.Message);
            }
        }

        /// <summary>
        /// Host: a player not let in yet may only say hello or leave (no household written into the city, no
        /// pause, no invite). Guest: before the host's welcome, only its answer counts.
        /// </summary>
        private static bool Allowed(Msg type)
        {
            if (Accepted) return true;
            if (Mode == NetMode.Host) return type == Msg.Hello || type == Msg.Bye;
            return type == Msg.Welcome || type == Msg.Refused || type == Msg.Bye;
        }

        private static readonly object DisconnectLock = new object();
        private static void Disconnected(string why)
        {
            //(the reading thread and a failed send can both see the link drop: once only)
            lock (DisconnectLock)
            {
                if (Peer == null) return;
                DisconnectedOnce(why);
            }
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
            Peer = null;
            PeerStream = null;
            PeerName = null;
            PeerHouse = -1;
            PeerBusy = new HashSet<uint>();
            if (wasGuest)
            {
                FSO.SimAntics.Utils.SimiOSNeighbourGenerator.FamilyIDFloor = 0;
                Status = Lang.T("L'hôte a quitté la partie.", "The host left the game.");
                Mode = NetMode.Off;
            }
            else Status = Lang.T("Le joueur est parti. En attente d'un joueur…", "The player left. Waiting for a player…");
            Changed();
        }

        private static void Handle(Msg type, byte[] payload)
        {
            var text = (type == Msg.SaveData) ? null : Encoding.UTF8.GetString(payload);
            switch (type)
            {
                case Msg.Hello: //host side
                    var hello = text.Split('|');
                    if (hello.Length < 2 || hello[0] != PROTOCOL)
                    {
                        Send(Msg.Refused, Encoding.UTF8.GetBytes(Lang.T("Version de SimiOS différente.", "Different SimiOS version.")));
                        return;
                    }
                    //the host decides who comes in
                    PendingName = hello[1];
                    Status = PendingName + Lang.T(" demande à rejoindre la ville…", " asks to join the city…");
                    Log(Status);
                    GameThread.NextUpdate((s) => AskHost(hello[1]));
                    Changed();
                    break;
                case Msg.Welcome: //guest side: the host let us in
                    var welcome = text.Split('|');
                    Accepted = true;
                    //households we create are numbered apart from the host's (no clash when both create one)
                    FSO.SimAntics.Utils.SimiOSNeighbourGenerator.FamilyIDFloor = 1000;
                    Status = Lang.T("Réception de la ville…", "Receiving the city…");
                    PeerName = welcome[0];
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
                    GameThread.NextUpdate((s) => PhoneInvite.Invited(inv[0], inv.Length > 1 ? inv[1] : PeerName));
                    break;
                case Msg.Pause: //the other player paused or resumed the city
                    var pause = text.Split('|');
                    Paused = pause[0] == "1";
                    PausedBy = pause.Length > 1 ? pause[1] : PeerName;
                    Log((Paused ? "paused by " : "resumed by ") + PausedBy);
                    Changed();
                    break;
                case Msg.Weather: //guest: the host's weather settings rule the city
                    var w = text.Split('|');
                    HostWeatherMode = w[0];
                    HostWeatherIntensity = w.Length > 1 && int.TryParse(w[1], out var wi) ? wi : 50;
                    break;
                case Msg.Presence:
                    PeerHouse = int.TryParse(text, out var house) ? house : 0;
                    //the household living there is the other player's, unless someone plays it already (they may be visiting)
                    if (PeerHouse > 0)
                    {
                        var peerName = PeerName;
                        var at = (short)PeerHouse;
                        GameThread.NextUpdate((s) =>
                        {
                            var fam = FSO.Content.Content.Get().Neighborhood.GetFamilyForHouse(at);
                            if (fam != null && fam.FamilyGUIDs.Length > 0 && SaveManager.GetOwner((int)fam.ChunkID) == null)
                                SaveManager.SetOwner((int)fam.ChunkID, peerName);
                        });
                    }
                    Changed();
                    break;
                case Msg.Refused:
                    Status = Lang.T("Refusé : ", "Refused: ") + text;
                    Log(Status);
                    Stop();
                    break;
                case Msg.Bye:
                    Disconnected("bye");
                    break;
                case Msg.FamilyUpdate: //host: the guest saved their household
                    GameThread.NextUpdate((s) =>
                    {
                        var result = CitySync.Apply(payload);
                        Log("guest household saved into the city: " + result);
                        Send(Msg.FamilySynced, Encoding.UTF8.GetBytes(result));
                    });
                    break;
                case Msg.Busy: //the Sims the other player has (NPC registry)
                    var busy = new HashSet<uint>();
                    foreach (var part in text.Split(','))
                        if (uint.TryParse(part, out var guid)) busy.Add(guid);
                    PeerBusy = busy;
                    break;
                case Msg.FamilySynced: //guest: the host has it
                    Log("household saved by the host: " + text);
                    GameThread.NextUpdate((s) => OnFamilySynced?.Invoke(text));
                    break;
            }
        }

        /// <summary>Host: "(name) wants to join your city. Let them in?"</summary>
        private static void AskHost(string name)
        {
            if (Peer == null || PendingName != name) return;
            if (TestMode.NetTest == "host") { AnswerJoin(true); return; } //tests let the guest in
            SimiOS.Client.UI.Panels.UIMobileAlert ask = null;
            ask = new SimiOS.Client.UI.Panels.UIMobileAlert(new FSO.Client.UI.Controls.UIAlertOptions()
            {
                Title = Lang.T("Un joueur veut vous rejoindre", "A player wants to join"),
                Message = Lang.T("« " + name + " » veut rejoindre votre ville « " + SaveName + " ». L'accepter ?",
                                 "“" + name + "” wants to join your city “" + SaveName + "”. Let them in?"),
                Buttons = FSO.Client.UI.Controls.UIAlertButton.YesNo(
                    (b) => { ask.Close(); AnswerJoin(true); },
                    (b) => { ask.Close(); AnswerJoin(false); })
            });
            FSO.Client.UI.Framework.UIScreen.GlobalShowDialog(ask, true);
        }

        private static void AnswerJoin(bool yes)
        {
            var name = PendingName;
            PendingName = null;
            if (Peer == null || name == null) { Changed(); return; }
            if (!yes)
            {
                Log("refused " + name);
                try { Send(Msg.Refused, Encoding.UTF8.GetBytes(Lang.T("L'hôte a refusé votre demande.", "The host turned you down."))); } catch (Exception) { }
                var peer = Peer;
                Peer = null;
                PeerStream = null;
                CloseLater(peer);
                Status = Lang.T("En attente d'un joueur…", "Waiting for a player…");
                Changed();
                return;
            }
            PeerName = name;
            Accepted = true;
            Status = PeerName + Lang.T(" a rejoint la ville.", " joined the city.");
            Log(Status);
            SendCity();
            Changed();
        }

        /// <summary>Host: sends the save being played to the guest.</summary>
        private static void SendCity()
        {
            try
            {
                Send(Msg.Welcome, Encoding.UTF8.GetBytes(PlayerName + "|" + SaveName));
                Send(Msg.SaveData, Pack(SaveManager.CurrentPath));
                SendClock();
                Send(Msg.Presence, Encoding.UTF8.GetBytes(MyHouse.ToString()));
            }
            catch (Exception e)
            {
                Log("could not send the city: " + e.Message);
            }
        }

        private static void SendClock()
        {
            if (Mode != NetMode.Host || Peer == null) return;
            var time = WorldClock.Now();
            if (time != null) Send(Msg.Clock, Encoding.UTF8.GetBytes(time));
            var settings = FSO.Client.GlobalSettings.Default;
            Send(Msg.Weather, Encoding.UTF8.GetBytes(settings.WeatherMode + "|" + settings.WeatherIntensity));
        }

        /// <summary>Guest: the household just saved goes into the host's city save.</summary>
        public static void SendFamily(FSO.Files.Formats.IFF.Chunks.FAMI family, int house)
        {
            if (Mode != NetMode.Guest || Peer == null || family == null) return;
            try
            {
                Send(Msg.FamilyUpdate, CitySync.Build(family, house));
                Log("household sent to the host");
            }
            catch (Exception e)
            {
                Log("could not send the household: " + e.Message);
            }
        }

        /// <summary>Sims on the other player's lot or in their household (they cannot come here).</summary>
        public static HashSet<uint> PeerBusy { get; private set; } = new HashSet<uint>();

        public static void SendBusy(IEnumerable<uint> guids)
        {
            if (Peer != null) Send(Msg.Busy, Encoding.UTF8.GetBytes(string.Join(",", guids)));
        }

        /// <summary>Guest: called once the host has saved our household.</summary>
        public static event Action<string> OnFamilySynced;

        /// <summary>Tells the other player where we are (house number, 0 for the neighbourhood view).</summary>
        public static void SetPresence(int house)
        {
            MyHouse = house;
            if (Peer != null) Send(Msg.Presence, Encoding.UTF8.GetBytes(house.ToString()));
        }

        private static void Send(Msg type, byte[] payload)
        {
            var stream = PeerStream;
            if (stream == null) return;
            try
            {
                lock (SendLock) Write(stream, type, payload);
            }
            catch (Exception e)
            {
                Disconnected(e.Message);
            }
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
            //one folder per hosted city: joining again refreshes it with the host's save
            var name = "city-" + new string(PeerName.Where(char.IsLetterOrDigit).ToArray()) + "-" + new string((SaveName ?? "").Where(char.IsLetterOrDigit).ToArray());
            var folder = Path.Combine(FSOEnvironment.UserDir, "Saves", name);
            if (Directory.Exists(folder))
            {
                try { Directory.Delete(folder, true); } catch (Exception) { }
            }
            Directory.CreateDirectory(folder);
            using (var mem = new MemoryStream(data))
            using (var zip = new ZipArchive(mem, ZipArchiveMode.Read))
            {
                foreach (var entry in zip.Entries)
                {
                    var target = Path.GetFullPath(Path.Combine(folder, entry.FullName));
                    //no paths outside the save (with the separator: "city-a-b" must not let "city-a-bc" through)
                    var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    if (!target.StartsWith(root)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    if (entry.Name != "") entry.ExtractToFile(target, true);
                }
            }
            return folder;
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
            if (Peer != null) { try { Send(Msg.Bye, new byte[0]); } catch { } }
            try { BeaconTimer?.Dispose(); } catch { }
            try { ClockTimer?.Dispose(); } catch { }
            CloseLater(Beacon);
            var listener = Listener;
            if (listener != null) new Thread(() => { try { listener.Stop(); } catch { } }) { IsBackground = true }.Start();
            CloseLater(Peer);
            BeaconTimer = ClockTimer = null;
            Beacon = null;
            Listener = null;
            Peer = null;
            PeerStream = null;
            PeerName = null;
            PeerHouse = -1;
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
