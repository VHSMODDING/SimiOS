using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.Model;
using Microsoft.Xna.Framework;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Model;
using Simitone.Client.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Simitone.Client.UI.Panels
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
            var ip = new UIBigButton(false) { Caption = Lang.T("Adresse IP…", "IP address…"), Width = 320 };
            ip.CaptionStyle.Size = 30;
            ip.Position = new Vector2(Left, y);
            ip.OnButtonClick += (b) => AskAddress();
            Body.Add(ip);

            var close = new UIBigButton(false) { Caption = Lang.T("Fermer", "Close"), Width = 300 };
            close.Position = new Vector2(Left + CONTENT_W - 300, y);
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

        private void AskAddress()
        {
            UIMobileAlert ask = null;
            ask = new UIMobileAlert(new UIAlertOptions()
            {
                Title = Lang.T("Adresse IP de l'hôte", "Host IP address"),
                Message = Lang.T("L'adresse de l'hôte se trouve chez lui dans Réglages système > Réseau (par exemple 192.168.1.20).", "The host finds their address in System Settings > Network (for example 192.168.1.20)."),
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
                var info = Path.Combine(folder, "SimitoneSave.txt");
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
