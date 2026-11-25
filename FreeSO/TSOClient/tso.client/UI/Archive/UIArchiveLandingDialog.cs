using FSO.Client.Controllers;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace FSO.Client.UI.Archive
{
    internal class UIArchiveLandingDialog : UIDialog
    {
        public UIButton CreateButton;
        public UIButton JoinLanButton;
        public UIButton JoinOnlineButton;
        public UIButton QuickStartButton;

        public Texture2D FreeSOLogoImage;
        public Texture2D HostServerButtonImage;
        public Texture2D JoinServerButtonImage;
        public Texture2D QuickStartButtonImage;

        public TextStyle LargeButtonTextStyle;
        public UILabel CreateButtonText;
        public UILabel JoinLanButtonText;
        public UILabel JoinOnlineButtonText;
        public UILabel QuickStartButtonText;

        public UIImage FreeSOLogo;

        public UIArchiveLandingDialog() : base(UIDialogStyle.Standard, true)
        {
            var ui = Content.Content.Get().CustomUI;

            SetSize(640, 263);

            LargeButtonTextStyle = TextStyle.DefaultLabel.Clone();

            LargeButtonTextStyle.Size = 17;
            LargeButtonTextStyle.Shadow = true;
            LargeButtonTextStyle.Color = Color.White;

            FreeSOLogoImage = ui.Get("archive_logo_1x.png").Get(GameFacade.GraphicsDevice);
            QuickStartButtonImage = ui.Get("archive_quickstartbtn.png").Get(GameFacade.GraphicsDevice);
            HostServerButtonImage = ui.Get("archive_hostbtn.png").Get(GameFacade.GraphicsDevice);
            JoinServerButtonImage = ui.Get("archive_joinbtn.png").Get(GameFacade.GraphicsDevice);

            int margin = 6;
            int btnW = HostServerButtonImage.Width / 4;
            int btnH = HostServerButtonImage.Height;
            int totalW = btnW * 3 + margin * 2;
            int startX = (Width - totalW) / 2;

            FreeSOLogo = new UIImage(FreeSOLogoImage)
            {
                Position = new Vector2((Width - FreeSOLogoImage.Width) / 2, -31)
            };

            DynamicOverlay.Add(FreeSOLogo);

            QuickStartButton = new UIButton(QuickStartButtonImage)
            {
                Position = new Vector2((Width - QuickStartButtonImage.Width / 4) / 2, Height - 36),
                Size = new Vector2(QuickStartButtonImage.Width / 4, QuickStartButtonImage.Height),
                CaptionStyle = LargeButtonTextStyle,
                Caption = "Quick Start"
            };

            DynamicOverlay.Add(QuickStartButton);

            Add(CreateButton = new UIButton(HostServerButtonImage)
            {
                Position = new Vector2(startX, 80)
            });

            Add(JoinLanButton = new UIButton(JoinServerButtonImage)
            {
                Position = new Vector2(startX + btnW + margin, 80)
            });

            Add(JoinOnlineButton = new UIButton(JoinServerButtonImage)
            {
                Position = new Vector2(startX + (btnW + margin) * 2, 80)
            });

            Add(CreateButtonText = new UILabel()
            {
                Position = new Vector2(CreateButton.X + btnW / 2, CreateButton.Y + 10),
                Size = new Vector2(0, 1),
                Alignment = Framework.TextAlignment.Center | Framework.TextAlignment.Top,
                CaptionStyle = LargeButtonTextStyle,
                Caption = ArchiveLocale.Host
            });

            Add(JoinLanButtonText = new UILabel()
            {
                Position = new Vector2(JoinLanButton.X + btnW / 2, JoinLanButton.Y + 10),
                Size = new Vector2(0, 1),
                Alignment = Framework.TextAlignment.Center | Framework.TextAlignment.Top,
                CaptionStyle = LargeButtonTextStyle,
                Caption = ArchiveLocale.JoinLan
            });

            Add(JoinOnlineButtonText = new UILabel()
            {
                Position = new Vector2(JoinOnlineButton.X + btnW / 2, JoinOnlineButton.Y + 10),
                Size = new Vector2(0, 1),
                Alignment = Framework.TextAlignment.Center | Framework.TextAlignment.Top,
                CaptionStyle = LargeButtonTextStyle,
                Caption = ArchiveLocale.JoinOnline
            });

            Add(new UILabel()
            {
                Caption = ArchiveLocale.LandingSubtitle,
                Position = new Vector2(Width / 2, 59),
                Alignment = Framework.TextAlignment.Center | Framework.TextAlignment.Top,
                Size = new Vector2(0, 1)
            });

            CreateButton.Tooltip = ArchiveLocale.HostTooltip;
            JoinLanButton.Tooltip = ArchiveLocale.JoinLanTooltip;
            JoinOnlineButton.Tooltip = ArchiveLocale.JoinOnlineTooltip;

            CreateButton.OnButtonClick += Create;
            JoinLanButton.OnButtonClick += JoinLan;
            JoinOnlineButton.OnButtonClick += JoinOnline;
            QuickStartButton.OnButtonClick += QuickStart;

            QuickStartButton.Tooltip = "Quick Start will begin a singleplayer session of the last used archive data.";
        }

        private void QuickStart(Framework.UIElement button)
        {
            throw new NotImplementedException();
        }

        private void JoinLan(Framework.UIElement button)
        {
            FindController<ConnectArchiveController>().SwitchMode(ConnectArchiveMode.JoinLan);
        }

        private void JoinOnline(Framework.UIElement button)
        {
            FindController<ConnectArchiveController>().SwitchMode(ConnectArchiveMode.JoinOnline);
        }

        private void Create(Framework.UIElement button)
        {
            FindController<ConnectArchiveController>().SwitchMode(ConnectArchiveMode.Create);
        }
    }
}
