using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.Model;
using Microsoft.Xna.Framework;
using SimiOS.Client.UI.Controls;
using SimiOS.Client.UI.Model;
using SimiOS.Client.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SimiOS.Client.UI.Panels
{
    /// <summary>
    /// Join: the cities announced on the local network (refreshed live), or an address typed in.
    /// Once the host's save has arrived, it is loaded and the game goes on to the neighbourhood.
    /// </summary>
    public class UIJoinDialog : UIMobileDialog
    {
        private Action Play;
        private UIContainer Body, Rows;
        private UILabel StatusLabel;
        private string LastList = "";
        private int Left;
        private const int ROW_H = 115, ROWS = 3, CONTENT_W = 1000;

        public static UIJoinDialog Current;

        public UIJoinDialog(Action play)
        {
            Current = this;
            Play = play;
            Caption = Lang.T("Rejoindre une partie", "Join a game");
            var scale = Math.Clamp(ScrHeight / 1000f, 0.45f, 1f);
            Body = new UIContainer();
            Body.ScaleX = Body.ScaleY = scale;
            Body.Position = new Vector2(0, 80 - 80 * scale);
            Add(Body);
            SetHeight((int)((110 + ROWS * ROW_H + 200) * scale) + 20);
            var width = (int)(Width / scale);
            Left = (width - CONTENT_W) / 2;

            StatusLabel = new UILabel();
            StatusLabel.CaptionStyle = StatusLabel.CaptionStyle.Clone();
            StatusLabel.CaptionStyle.Size = 22;
            StatusLabel.CaptionStyle.Color = new Color(200, 200, 200);
            StatusLabel.Position = new Vector2(Left, 100);
            Body.Add(StatusLabel);

            Rows = new UIContainer();
            Body.Add(Rows);

            var y = 110 + ROWS * ROW_H + 60;
            var lanIp = new UIBigButton(false) { Caption = "LAN", Width = 360 };
            lanIp.CaptionStyle.Size = 30;
            lanIp.Position = new Vector2(Left, y);
            lanIp.OnButtonClick += (b) => AskAddress(online: false);
            Body.Add(lanIp);

            var onlineIp = new UIBigButton(false) { Caption = "ONLINE", Width = 360 };
            onlineIp.CaptionStyle.Size = 30;
            onlineIp.Position = new Vector2(Left + 380, y);
            onlineIp.OnButtonClick += (b) => AskAddress(online: true);
            Body.Add(onlineIp);

            var close = new UIBigButton(false) { Caption = Lang.T("Fermer", "Close"), Width = 240 };
            close.Position = new Vector2(Left + CONTENT_W - 240, y);
            close.OnButtonClick += (b) => { if (CityNet.Mode == CityNet.NetMode.Guest && !CityNet.Connected) CityNet.Stop(); Close(); };
            Body.Add(close);

            CityNet.OnSaveReceived += SaveReceived;
            CityNet.StartDiscovery();
            RefreshRows();
        }

        public override void Removed()
        {
            base.Removed();
            CityNet.OnSaveReceived -= SaveReceived;
            CityNet.StopDiscovery();
            if (Current == this) Current = null;
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            StatusLabel.Caption = CityNet.Mode == CityNet.NetMode.Guest
                ? CityNet.Status
                : Lang.T("Recherche des villes sur le réseau local…", "Looking for cities on the local network…");
            var list = string.Join(";", CityNet.Hosts.Select(x => x.Address + x.Save));
            if (list != LastList) { LastList = list; RefreshRows(); }
        }

        private UILabel Text(string text, int size, Color color)
        {
            var label = new UILabel();
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = size;
            label.CaptionStyle.Color = color;
            label.Caption = text;
            return label;
        }

        private void RefreshRows()
        {
            foreach (var child in new List<UIElement>(Rows.GetChildren())) Rows.Remove(child);
            var hosts = CityNet.Hosts;
            if (hosts.Count == 0)
            {
                var none = Text(Lang.T("Aucune ville trouvée pour l'instant.", "No city found yet."), 24, Color.White);
                none.Position = new Vector2(Left, 160);
                Rows.Add(none);
            }
            for (int i = 0; i < Math.Min(ROWS, hosts.Count); i++)
            {
                var host = hosts[i];
                var y = 150 + i * ROW_H;
                var name = Text(host.Save, 30, Color.White);
                name.Position = new Vector2(Left, y + 8);
                Rows.Add(name);
                var detail = Text(Lang.T("hébergée par ", "hosted by ") + host.Name + " · " + host.Address, 20, new Color(200, 200, 200));
                detail.Position = new Vector2(Left, y + 52);
                Rows.Add(detail);
                var join = new UIBigButton(true) { Caption = Lang.T("Rejoindre", "Join"), Width = 260 };
                join.CaptionStyle.Size = 30;
                join.Position = new Vector2(Left + CONTENT_W - 260, y);
                join.OnButtonClick += (b) => CityNet.Join(host.Address, host.Port);
                Rows.Add(join);
            }
        }

        private void AskAddress(bool online)
        {
            UIMobileAlert ask = null;
            ask = new UIMobileAlert(new UIAlertOptions()
            {
                Title = online
                    ? Lang.T("Adresse de l'hôte (en ligne)", "Host address (online)")
                    : Lang.T("IP locale de l'hôte (LAN)", "Host's local IP (LAN)"),
                Message = online
                    ? Lang.T("Tape l'IP publique ou le nom de domaine de l'hôte. Il doit avoir ouvert le port côté box, ou utiliser un VPN type Tailscale.", "Type the host's public IP or domain name. They must have forwarded the port on their router, or use a VPN like Tailscale.")
                    : Lang.T("Tape l'IP locale de l'hôte sur le même réseau WiFi/câble (par exemple 192.168.1.20). Il la trouve dans Réglages système > Réseau.", "Type the host's local IP on the same WiFi/wired network (for example 192.168.1.20). They find it in System Settings > Network."),
                TextEntry = true,
                Buttons = UIAlertButton.Ok((b) =>
                {
                    var address = (ask.ResponseText ?? "").Trim();
                    ask.Close();
                    if (address != "") CityNet.Join(address);
                })
            });
            UIScreen.GlobalShowDialog(ask, true);
        }

        /// <summary>The host's save has arrived: play it.</summary>
        private void SaveReceived(string folder, string name)
        {
            try
            {
                //keep the host's city (its map), from the host's own save info that came with the save
                var city = "ud1";
                var info = Path.Combine(folder, "SimiOSSave.txt");
                if (File.Exists(info))
                    foreach (var line in File.ReadAllLines(info))
                        if (line.StartsWith("city=") && line.Length > 5) city = line.Substring(5).Trim();
                File.WriteAllLines(info, new[] { "name=" + name, "city=" + city, "multiplayer=guest" });
            }
            catch (Exception) { }
            var full = Path.GetFullPath(folder).TrimEnd('/');
            var save = SaveManager.List().FirstOrDefault(x => Path.GetFullPath(x.Path).TrimEnd('/') == full);
            if (save == null) return;
            SaveManager.Load(save);
            Close();
            Play?.Invoke();
        }

        /// <summary>Test mode: join the first city found.</summary>
        public bool JoinFirst()
        {
            var host = CityNet.Hosts.FirstOrDefault();
            if (host == null) return false;
            CityNet.Join(host.Address, host.Port);
            return true;
        }
    }
}
