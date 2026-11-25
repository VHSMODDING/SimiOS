using FSO.Common.Utils;
using FSO.SimAntics.NetPlay.Drivers;
using FSO.SimAntics.NetPlay.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// Live visits in multiplayer: the player on a lot hosts it (TCP 37572) and the other player
    /// joins it with their own Sim. The lot is simulated by its host (VMServerDriver); the visitor
    /// runs it in lockstep (VMClientDriver). This only carries the engine's messages:
    /// frames [int32 length][byte message type][data].
    /// </summary>
    public static class LotNet
    {
        public const int PORT = 37572;
        public static int PortFor(uint cityPlayerID) => PORT + (int)Math.Min(2u, cityPlayerID >= 70000 ? cityPlayerID - 70000 : 0u);

        // ---------------- hosting the lot we are on ----------------

        private static TcpListener Listener;
        private static VMServerDriver Server;
        private static readonly List<VMNetClient> Clients = new List<VMNetClient>();
        private static int PendingSharedClaims;

        public static bool Hosting => Server != null;
        public static bool HasVisitors { get { lock (Clients) return Clients.Count > 0; } }

        /// <summary>Lets the other player join the lot being played.</summary>
        private static DateTime LastFailure;

        public static void Host(VMServerDriver server)
        {
            if (server == null || Server == server) return;
            if ((DateTime.Now - LastFailure).TotalSeconds < 10) return; //port busy: retry now and then, not every frame
            StopHosting();
            try
            {
                var port = PortFor(CityNet.LocalPlayerID);
                Listener = new TcpListener(IPAddress.Any, port);
                Listener.Start();
                Log("listening on " + port + " for city player " + CityNet.LocalPlayerID);
            }
            catch (Exception e)
            {
                Log("cannot host the lot: " + e.Message);
                LastFailure = DateTime.Now;
                Listener = null;
                return;
            }
            Server = server;
            server.OnTickBroadcast += Broadcast;
            server.OnDirectMessage += Direct;
            server.OnDropClient += Drop;
            var listener = Listener;
            new Thread(() => AcceptLoop(listener)) { IsBackground = true, Name = "LotNet accept" }.Start();
            Log("hosting the lot");
        }

        public static void StopHosting()
        {
            if (Server != null)
            {
                Server.OnTickBroadcast -= Broadcast;
                Server.OnDirectMessage -= Direct;
                Server.OnDropClient -= Drop;
            }
            Server = null;
            PendingSharedClaims = 0;
            var listener = Listener;
            Listener = null;
            if (listener != null) new Thread(() => { try { listener.Stop(); } catch { } }) { IsBackground = true }.Start();
            lock (Clients)
            {
                foreach (var cli in Clients) Close(cli.NetHandle as TcpClient);
                Clients.Clear();
            }
        }

        private static void AcceptLoop(TcpListener listener)
        {
            while (listener == Listener)
            {
                TcpClient tcp;
                try { tcp = listener.AcceptTcpClient(); }
                catch (Exception) { return; }
                //only the other player of the city (CityNet) may join this lot, not anyone on the network
                var from = (tcp.Client.RemoteEndPoint as IPEndPoint)?.Address;
                if (!CityNet.Connected || from == null || !CityNet.IsCityPlayerAddress(from))
                {
                    Log("refused a visitor from " + from + " (not the city's other player)");
                    Close(tcp);
                    continue;
                }
                tcp.NoDelay = true;
                var cli = new VMNetClient { RemoteIP = tcp.Client.RemoteEndPoint?.ToString(), NetHandle = tcp };
                new Thread(() => ServerRead(cli, tcp)) { IsBackground = true, Name = "LotNet client" }.Start();
            }
        }

        private static void ServerRead(VMNetClient cli, TcpClient tcp)
        {
            var reader = new BinaryReader(tcp.GetStream());
            try
            {
                while (true)
                {
                    var msg = ReadMessage(reader, cli.AvatarState == null ? 1024 * 1024 : 256 * 1024 * 1024);
                    if (cli.AvatarState == null)
                    {
                        //the visitor first says who they are, then joins
                        if (msg.Type != VMNetMessageType.AvatarData) continue;
                        var state = new VMNetAvatarPersistState();
                        state.Deserialize(new BinaryReader(new MemoryStream(msg.Data)));
                        var from = (tcp.Client.RemoteEndPoint as IPEndPoint)?.Address;
                        if (!CityNet.IsCityPlayer(from, state.PersistID)) throw new Exception("unknown city player");
                        if (state.CustomGUID == 0 && !ApproveSharedHousehold(state.Name)) throw new Exception("household join refused");
                        cli.PersistID = state.PersistID;
                        cli.AvatarState = state;
                        lock (Clients) Clients.Add(cli);
                        Log("visitor joining: " + state.Name);
                        GameThread.NextUpdate((s) =>
                        {
                            Server?.ConnectClient(cli);
                            if (state.CustomGUID == 0 && PendingSharedClaims > 0) PendingSharedClaims--;
                        });
                    }
                    else
                    {
                        GameThread.NextUpdate((s) => Server?.HandleMessage(cli, msg));
                    }
                }
            }
            catch (Exception e)
            {
                Log("visitor left: " + e.Message);
            }
            lock (Clients) Clients.Remove(cli);
            Close(tcp);
            if (cli.AvatarState != null) GameThread.NextUpdate((s) => Server?.DisconnectClient(cli));
        }

        /// <summary>Asks the player hosting this lot before another player can control a free resident.</summary>
        private static bool ApproveSharedHousehold(string name)
        {
            var answered = new ManualResetEventSlim(false);
            var accepted = false;
            var expired = false;
            GameThread.NextUpdate((s) =>
            {
                var screen = FSO.Client.GameFacade.Screens?.CurrentUIScreen as SimiOS.Client.UI.Screens.TS1GameScreen;
                var family = screen?.vm?.TS1State?.CurrentFamily;
                var freeCount = family == null ? 0 : screen.vm.Context.ObjectQueries.Avatars.OfType<FSO.SimAntics.VMAvatar>().Count(x => !x.IsPet
                    && family.FamilyGUIDs.Contains(x.Object.OBJ.GUID) && x.PersistID < 65537
                    && x.Position != FSO.LotView.Model.LotTilePos.OUT_OF_WORLD);
                var free = freeCount > PendingSharedClaims;
                if (!free) { answered.Set(); return; }
                if (TestMode.NetTest == "guest" || TestMode.NetTest == "guest2")
                {
                    accepted = true;
                    PendingSharedClaims++;
                    answered.Set();
                    return;
                }
                SimiOS.Client.UI.Panels.UIMobileAlert ask = null;
                ask = new SimiOS.Client.UI.Panels.UIMobileAlert(new FSO.Client.UI.Controls.UIAlertOptions
                {
                    Title = Lang.T("Rejoindre votre foyer", "Join your household"),
                    Message = Lang.T("« " + name + " » souhaite rejoindre votre foyer. Accepter ?",
                                     "“" + name + "” wants to join your household. Accept?"),
                    Buttons = FSO.Client.UI.Controls.UIAlertButton.YesNo(
                        (b) => { if (!expired) { accepted = true; PendingSharedClaims++; } ask.Close(); answered.Set(); },
                        (b) => { ask.Close(); answered.Set(); })
                });
                FSO.Client.UI.Framework.UIScreen.GlobalShowDialog(ask, true);
            });
            var inTime = answered.Wait(TimeSpan.FromSeconds(30));
            if (!inTime) expired = true;
            return inTime && accepted;
        }

        private static void Broadcast(VMNetMessage msg, HashSet<VMNetClient> ignore)
        {
            List<VMNetClient> targets;
            lock (Clients) targets = new List<VMNetClient>(Clients);
            foreach (var cli in targets)
                if (ignore == null || !ignore.Contains(cli)) Send(cli.NetHandle as TcpClient, msg);
        }

        private static void Direct(VMNetClient cli, VMNetMessage msg) => Send(cli.NetHandle as TcpClient, msg);

        private static void Drop(VMNetClient cli)
        {
            lock (Clients) Clients.Remove(cli);
            Close(cli.NetHandle as TcpClient);
        }

        // ---------------- visiting the other player's lot ----------------

        private static TcpClient Visit;
        public static bool Visiting => Visit != null;
        public static event Action OnVisitEnded;

        /// <summary>Joins the lot hosted at "address" as the Sim "guid". Returns the driver to give the VM.</summary>
        public static VMClientDriver Join(string address, uint persistID, VMNetAvatarPersistState avatar, OnStateChangeDelegate onState, uint hostCityID = 70000)
        {
            LeaveVisit();
            var driver = new VMClientDriver(onState);
            var tcp = new TcpClient();
            Visit = tcp;
            driver.OnClientCommand += (data) => Send(tcp, new VMNetMessage(VMNetMessageType.Command, data));
            //the visit can end from the lot's side (desync, kicked out...): back home, never stuck on an empty lot
            driver.OnShutdown += (reason) =>
            {
                Log("visit shut down: " + reason);
                var wasVisiting = Visit == tcp;
                LeaveVisit();
                if (wasVisiting) GameThread.NextUpdate((s) => OnVisitEnded?.Invoke());
            };
            new Thread(() =>
            {
                try
                {
                    var connect = tcp.BeginConnect(address, PortFor(hostCityID), null, null);
                    if (!connect.AsyncWaitHandle.WaitOne(5000)) throw new Exception(Lang.T("pas de réponse", "no answer"));
                    tcp.EndConnect(connect);
                    tcp.NoDelay = true;
                    var data = new MemoryStream();
                    avatar.SerializeInto(new BinaryWriter(data));
                    Send(tcp, new VMNetMessage(VMNetMessageType.AvatarData, data.ToArray()));
                    Log("visiting " + address);
                    var reader = new BinaryReader(tcp.GetStream());
                    while (tcp == Visit) driver.ServerMessage(ReadMessage(reader));
                }
                catch (Exception e)
                {
                    Log("visit ended: " + e.Message);
                }
                if (tcp == Visit)
                {
                    Visit = null;
                    Close(tcp);
                    GameThread.NextUpdate((s) => OnVisitEnded?.Invoke());
                }
            }) { IsBackground = true, Name = "LotNet visit" }.Start();
            return driver;
        }

        public static void LeaveVisit()
        {
            var tcp = Visit;
            Visit = null;
            Close(tcp);
        }

        // ---------------- frames ----------------

        private static VMNetMessage ReadMessage(BinaryReader reader, int limit = 256 * 1024 * 1024)
        {
            var length = reader.ReadInt32();
            if (length < 1 || length > limit) throw new Exception("bad frame");
            var type = (VMNetMessageType)reader.ReadByte();
            return new VMNetMessage(type, reader.ReadBytes(length - 1));
        }

        /// <summary>
        /// Frames waiting to go out, one queue and one writing thread per connection: the game thread never waits
        /// on the network (a slow visitor used to freeze the host's game while a write was stuck).
        /// </summary>
        private class Outbox
        {
            public readonly Queue<byte[]> Frames = new Queue<byte[]>();
            public long Bytes;
            public bool Closed;
        }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TcpClient, Outbox> Outboxes =
            new System.Runtime.CompilerServices.ConditionalWeakTable<TcpClient, Outbox>();
        /// <summary>Over this much waiting, the connection is hopeless: it is dropped (the visit ends) rather than lagging forever.</summary>
        private const long MAX_BACKLOG = 64 * 1024 * 1024;

        private static void Send(TcpClient tcp, VMNetMessage msg)
        {
            if (tcp == null) return;
            var data = msg.Data ?? new byte[0];
            var frame = new byte[5 + data.Length];
            BitConverter.GetBytes(data.Length + 1).CopyTo(frame, 0);
            frame[4] = (byte)msg.Type;
            data.CopyTo(frame, 5);
            bool start = false, overflow = false;
            Outbox box;
            lock (Outboxes)
            {
                if (!Outboxes.TryGetValue(tcp, out box)) { box = new Outbox(); Outboxes.Add(tcp, box); start = true; }
            }
            lock (box)
            {
                if (box.Closed) return;
                box.Frames.Enqueue(frame);
                box.Bytes += frame.Length;
                if (box.Bytes > MAX_BACKLOG) { overflow = true; box.Closed = true; box.Frames.Clear(); }
                Monitor.Pulse(box);
            }
            if (overflow) { Log("connection too slow, dropped"); Close(tcp); return; }
            if (start) new Thread(() => WriteLoop(tcp, box)) { IsBackground = true, Name = "LotNet send" }.Start();
        }

        private static void WriteLoop(TcpClient tcp, Outbox box)
        {
            try
            {
                var stream = tcp.GetStream();
                while (true)
                {
                    byte[] frame;
                    lock (box)
                    {
                        while (box.Frames.Count == 0 && !box.Closed) Monitor.Wait(box, 1000);
                        if (box.Closed) return;
                        frame = box.Frames.Dequeue();
                        box.Bytes -= frame.Length;
                    }
                    stream.Write(frame, 0, frame.Length);
                }
            }
            catch (Exception)
            {
                lock (box) { box.Closed = true; box.Frames.Clear(); }
                Close(tcp);
            }
        }

        private static void Close(TcpClient tcp)
        {
            if (tcp == null) return;
            if (Outboxes.TryGetValue(tcp, out var box)) lock (box) { box.Closed = true; box.Frames.Clear(); Monitor.Pulse(box); }
            new Thread(() => { try { tcp.Close(); } catch { } }) { IsBackground = true }.Start();
        }

        private static void Log(string text)
        {
            Console.WriteLine("LotNet: " + text);
            TestMode.Log("lotnet " + text);
        }
    }
}
