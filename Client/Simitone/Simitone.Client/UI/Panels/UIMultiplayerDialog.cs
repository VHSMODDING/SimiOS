using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using Microsoft.Xna.Framework;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Model;
using System;

namespace Simitone.Client.UI.Panels
{
    /// <summary>
    /// Multiplayer on the local network: host one of your saves as a shared city, or join a city
    /// hosted by another player. The network part comes with the city host.
    /// </summary>
    public class UIMultiplayerDialog : UIMobileDialog
    {
        public UIMultiplayerDialog()
        {
            Caption = "Multijoueur";
            var scale = Math.Clamp(ScrHeight / 1000f, 0.45f, 1f);
            var body = new UIContainer();
            body.ScaleX = body.ScaleY = scale;
            body.Position = new Vector2(0, 80 - 80 * scale);
            Add(body);
            SetHeight((int)(520 * scale) + 20);
            var width = (int)(Width / scale);
            const int W = 460, GAP = 60;
            var left = (width - (W * 2 + GAP)) / 2;

            var intro = new UILabel();
            intro.CaptionStyle = intro.CaptionStyle.Clone();
            intro.CaptionStyle.Size = 24;
            intro.CaptionStyle.Color = Color.White;
            intro.Caption = "Jouez à deux dans la même ville, sur le même réseau local.";
            intro.Position = new Vector2(left, 110);
            body.Add(intro);

            var host = new UIBigButton(true) { Caption = "Héberger une partie", Width = W };
            host.Position = new Vector2(left, 190);
            host.OnButtonClick += (b) => Soon("Héberger une partie",
                "Vous choisirez une de vos parties et l'autre joueur pourra la rejoindre. Le jeu en réseau arrive à la prochaine étape.");
            body.Add(host);

            var join = new UIBigButton(true) { Caption = "Rejoindre une partie", Width = W };
            join.Position = new Vector2(left + W + GAP, 190);
            join.OnButtonClick += (b) => Soon("Rejoindre une partie",
                "Les villes hébergées sur votre réseau apparaîtront ici. Le jeu en réseau arrive à la prochaine étape.");
            body.Add(join);

            var close = new UIBigButton(false) { Caption = "Fermer", Width = 300 };
            close.Position = new Vector2((width - 300) / 2, 340);
            close.OnButtonClick += (b) => Close();
            body.Add(close);
        }

        private void Soon(string title, string message)
        {
            UIMobileAlert alert = null;
            alert = new UIMobileAlert(new UIAlertOptions()
            {
                Title = title,
                Message = message,
                Buttons = UIAlertButton.Ok((b) => alert.Close())
            });
            UIScreen.GlobalShowDialog(alert, true);
        }
    }
}
