using FSO.Client.Controllers;
using FSO.Client.Model.Archive;
using FSO.Client.UI.Controls;
using FSO.Common;
using Microsoft.Xna.Framework;

namespace FSO.Client.UI.Archive
{
    public enum UIArchiveJoinKind
    {
        Lan,
        Online
    }

    internal class UIArchiveJoinDialog : UIDialog
    {
        public UITextBox NameInput;
        public UITextBox AddressInput;
        public UIButton JoinButton;

        public UIArchiveJoinDialog(UIArchiveJoinKind kind = UIArchiveJoinKind.Online) : base(UIDialogStyle.Close, true)
        {
            Caption = kind == UIArchiveJoinKind.Lan ? ArchiveLocale.JoinLanTitle : ArchiveLocale.JoinOnlineTitle;
            var vbox = new UIVBoxContainer();

            var clientConfig = ClientArchiveConfiguration.Default;

            var description = kind == UIArchiveJoinKind.Lan
                ? ArchiveLocale.JoinLanDescription
                : ArchiveLocale.JoinOnlineDescription;

            vbox.Add(new UILabel()
            {
                Caption = description,
                Size = new Vector2(300, 100),
                Wrapped = true
            });

            vbox.Add(new UILabel()
            {
                Caption = ArchiveLocale.DisplayName
            });

            vbox.Add(NameInput = new UITextBox()
            {
                Size = new Microsoft.Xna.Framework.Vector2(150, 25)
            });

            vbox.Add(new UILabel()
            {
                Caption = kind == UIArchiveJoinKind.Lan ? ArchiveLocale.LanAddressLabel : ArchiveLocale.OnlineAddressLabel
            });

            vbox.Add(AddressInput = new UITextBox()
            {
                Size = new Microsoft.Xna.Framework.Vector2(300, 25)
            });

            var vbox2 = new UIVBoxContainer() { HorizontalAlignment = UIContainerHorizontalAlignment.Right };

            vbox2.Add(JoinButton = new UIButton()
            {
                Caption = ArchiveLocale.JoinButton,
                Disabled = true
            });

            vbox2.AutoSize(); //TODO: somehow force horiz size from parent?

            vbox.Add(vbox2);

            vbox.AutoSize();
            vbox.Position = new Vector2(20, 45);

            SetSize((int)vbox.Size.X + 40, (int)vbox.Size.Y + 70);

            Add(vbox);

            NameInput.CurrentText = clientConfig.PlayerName;
            AddressInput.CurrentText = clientConfig.LastJoinedHost;

            NameInput.OnChange += ValidateInputs;
            AddressInput.OnChange += ValidateInputs;

            JoinButton.OnButtonClick += Join;
            CloseButton.OnButtonClick += Close;

            ValidateInputs(NameInput);
        }

        private void SaveConfig()
        {
            var clientConfig = ClientArchiveConfiguration.Default;

            clientConfig.PlayerName = NameInput.CurrentText;
            clientConfig.LastJoinedHost = AddressInput.CurrentText;
            clientConfig.Save();
        }

        private void Close(Framework.UIElement button)
        {
            SaveConfig();
            FindController<ConnectArchiveController>().SwitchMode(ConnectArchiveMode.Landing);
        }

        private void Join(Framework.UIElement button)
        {
            SaveConfig(); 
            FSOFacade.Controller.ConnectToArchive(NameInput.CurrentText, AddressInput.CurrentText, false);
        }

        private void ValidateInputs(Framework.UIElement element)
        {
            JoinButton.Disabled = NameInput.CurrentText.Length == 0 || AddressInput.CurrentText.Length == 0;
        }
    }
}
