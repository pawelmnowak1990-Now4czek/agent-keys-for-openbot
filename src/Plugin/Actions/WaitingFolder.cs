namespace Loupedeck.AgentKeysPlugin
{
    using System;

    using AgentKeys.Core;

    // The key "Who waits": how many agents wait for the user. A press always opens something: the page of the only one that
    // waits, a list of those that wait, or all agents when nobody waits. What the page sends is in AgentPage.
    // Do not rename this class: the keys of the users store its name.
    public class WaitingFolder : AgentPageFolder
    {
        public WaitingFolder()
        {
            this.DisplayName = PluginRuntime.Texts.WhoWaits;
            this.GroupName = "OpenBot";
        }

        private protected override Boolean OnlyWaiting => true;

        public override Boolean Load()
        {
            base.Load();
            this._engine.WaitingChanged += this.OnWaitingChanged;
            PluginRuntime.TextsChanged += this.OnNameChanged;
            return true;
        }

        public override Boolean Unload()
        {
            this._engine.WaitingChanged -= this.OnWaitingChanged;
            PluginRuntime.TextsChanged -= this.OnNameChanged;
            return base.Unload();
        }

        public override Boolean Activate()
        {
            var waiting = this._engine.Waiting(onKeypad: false);
            PluginRuntime.Log?.Invoke($"Who waits: {waiting.Agents.Count}, {waiting.Problem}.");
            return base.Activate();
        }

        public override String GetButtonDisplayName(PluginImageSize imageSize) => PluginRuntime.Texts.WhoWaits;

        public override BitmapImage GetButtonImage(PluginImageSize imageSize) => KeyImages.Waiting(imageSize, PluginRuntime.Texts, PluginRuntime.Engine.Waiting(onKeypad: true));

        private void OnWaitingChanged()
        {
            // The key that opens the folder is not a command of the folder, so the plugin itself tells the service about it.
            (this.Plugin as AgentKeysPlugin)?.FolderKeyChanged(this);
            this.OnChanged();
        }

        private void OnNameChanged()
        {
            this.DisplayName = PluginRuntime.Texts.WhoWaits;
            (this.Plugin as AgentKeysPlugin)?.ActionListChanged();
            (this.Plugin as AgentKeysPlugin)?.FolderKeyChanged(this);
        }
    }
}
