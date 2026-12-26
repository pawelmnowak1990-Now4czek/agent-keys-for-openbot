namespace Loupedeck.AgentKeysPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    using AgentKeys.Core;

    // The "Avatars" key: opens a page of keys where the user chooses an avatar. The steps are in ../../Core/AvatarPicker.cs.
    // Do not rename this class: the keys of the users store its name.
    public class AvatarsFolder : PluginDynamicFolder
    {
        private AvatarPicker _picker;
        private KeypadEngine _engine;
        private volatile Boolean _open;

        public AvatarsFolder()
        {
            this.DisplayName = PluginRuntime.Texts.Avatars;
            this.GroupName = "OpenBot";
        }

        // The first key of each page goes one step back, so the plugin places it itself.
        public override PluginDynamicFolderNavigation GetNavigationArea(DeviceType _) => PluginDynamicFolderNavigation.None;

        public override Boolean Load()
        {
            this._engine = PluginRuntime.Engine;
            this._picker = new AvatarPicker(this._engine);
            this._engine.AgentsChanged += this.OnChanged;
            PluginRuntime.TextsChanged += this.OnChanged;
            return true;
        }

        public override Boolean Unload()
        {
            this._engine.AgentsChanged -= this.OnChanged;
            PluginRuntime.TextsChanged -= this.OnChanged;
            return true;
        }

        public override Boolean Activate()
        {
            this._picker.Reset();
            this._open = true;
            this.RefreshPictures(); // names and avatars can have changed since the last time
            return true;
        }

        public override Boolean Deactivate()
        {
            this._open = false;
            this._picker.Reset();
            return true;
        }

        public override String GetButtonDisplayName(PluginImageSize imageSize) => PluginRuntime.Texts.Avatars;

        public override BitmapImage GetButtonImage(PluginImageSize imageSize) => KeyImages.AvatarsFolder(imageSize, PluginRuntime.Texts);

        public override IEnumerable<String> GetButtonPressActionNames(DeviceType _) =>
            this._picker.Keys().Select(key => key == AvatarPicker.Exit ? NavigateUpActionName : this.CreateCommandName(key)).ToArray();

        public override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize) =>
            this.Tile(actionParameter) is { } tile ? (tile.Label.Length > 0 ? tile.Label : tile.Name) : null;

        public override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize) =>
            this.Tile(actionParameter) is not { } tile ? null
            : tile.Kind == PickerTileKind.NoAgents ? KeyImages.ShowOpenBot(imageSize, PluginRuntime.Texts, this._engine.Problem)
            : KeyImages.Picker(imageSize, tile);

        public override void RunCommand(String actionParameter)
        {
            if (!String.IsNullOrEmpty(actionParameter))
            {
                this._picker.Press(actionParameter);
                this.Refresh();
            }
        }

        private PickerTile Tile(String actionParameter) =>
            String.IsNullOrEmpty(actionParameter) ? null : this._picker?.Tile(actionParameter, PluginRuntime.Texts);

        // The service connects the folder only when it is in use, so do not call it while the folder is closed.
        private void OnChanged()
        {
            if (this._open)
            {
                this.Refresh();
            }
        }

        private void Refresh()
        {
            this.ButtonActionNamesChanged();
            this.RefreshPictures();
        }

        // Also for the keys that the service already knows: the mark of the present choice moves.
        private void RefreshPictures()
        {
            foreach (var key in this._picker.Keys().Where(key => key != AvatarPicker.Exit).Distinct())
            {
                this.CommandImageChanged(key);
            }
        }
    }
}
