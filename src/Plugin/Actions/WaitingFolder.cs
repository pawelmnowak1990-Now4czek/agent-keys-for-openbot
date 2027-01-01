namespace Loupedeck.AgentKeysPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;

    using AgentKeys.Core;

    // The key "Who waits": how many agents wait for the user. With one, a press opens its chat. With more, it opens a list of
    // only these agents, and a press there opens the chat. It sends nothing to an agent.
    // Do not rename this class: the keys of the users store its name.
    public class WaitingFolder : PluginDynamicFolder
    {
        private const String Nobody = "nobody";

        // The service must first end the opening of the folder.
        private static readonly TimeSpan BeforeClose = TimeSpan.FromMilliseconds(50);

        private KeypadEngine _engine;
        private volatile Boolean _open;

        public WaitingFolder()
        {
            this.DisplayName = PluginRuntime.Texts.WhoWaits;
            this.GroupName = "OpenBot";
        }

        public override PluginDynamicFolderNavigation GetNavigationArea(DeviceType _) => PluginDynamicFolderNavigation.ButtonArea;

        public override Boolean Load()
        {
            this._engine = PluginRuntime.Engine;
            this._engine.WaitingChanged += this.OnChanged;
            this._engine.AgentChanged += this.OnAgentChanged;
            PluginRuntime.TextsChanged += this.OnTextsChanged;
            return true;
        }

        public override Boolean Unload()
        {
            this._open = false;
            this._engine.WaitingChanged -= this.OnChanged;
            this._engine.AgentChanged -= this.OnAgentChanged;
            PluginRuntime.TextsChanged -= this.OnTextsChanged;
            return true;
        }

        public override Boolean Activate()
        {
            // The list is only for a choice. Without one, do the one thing that helps and close again.
            var waiting = this._engine.Waiting(onKeypad: false);
            this._open = waiting.Agents.Count > 1;
            PluginRuntime.Log?.Invoke($"Who waits: {waiting.Agents.Count}, {waiting.Problem}.");
            if (this._open)
            {
                this.OnChanged();
                return true;
            }

            if (waiting.Agents.Count == 1)
            {
                this._engine.OpenChat(waiting.Agents[0].Id);
            }
            else if (waiting.Problem != Problem.None || !waiting.Sure)
            {
                this._engine.ShowOpenBot();
            }

            _ = this.CloseSoonAsync();
            return true;
        }

        public override Boolean Deactivate()
        {
            this._open = false;
            return true;
        }

        public override String GetButtonDisplayName(PluginImageSize imageSize) => PluginRuntime.Texts.WhoWaits;

        public override BitmapImage GetButtonImage(PluginImageSize imageSize) => KeyImages.Waiting(imageSize, PluginRuntime.Texts, PluginRuntime.Engine.Waiting(onKeypad: true));

        public override IEnumerable<String> GetButtonPressActionNames(DeviceType _) => this.Keys().Select(this.CreateCommandName).ToArray();

        public override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize) =>
            String.IsNullOrEmpty(actionParameter) ? null : actionParameter == Nobody ? PluginRuntime.Texts.WhoWaits : PluginRuntime.Engine.NameOf(actionParameter);

        // Each picture also tells the engine that the list is on the keypad, so it stays fresh.
        public override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            if (String.IsNullOrEmpty(actionParameter))
            {
                return null;
            }

            var waiting = PluginRuntime.Engine.Waiting(onKeypad: true);
            return actionParameter == Nobody ? KeyImages.Waiting(imageSize, PluginRuntime.Texts, waiting) : KeyImages.Agent(imageSize, PluginRuntime.Texts, PluginRuntime.Engine.View(actionParameter), 0);
        }

        public override void RunCommand(String actionParameter)
        {
            if (actionParameter == Nobody)
            {
                this.Close();
            }
            else if (!String.IsNullOrEmpty(actionParameter))
            {
                PluginRuntime.Engine.OpenChat(actionParameter);
            }
        }

        // The agents, or one key that says that nobody waits any more. The service does not say when the user leaves the list, so
        // this does not count as "on the keypad": else the plugin would ask OpenBot for ever.
        private IReadOnlyList<String> Keys() =>
            PluginRuntime.Engine.Waiting(onKeypad: false).Agents.Select(agent => agent.Id).DefaultIfEmpty(Nobody).ToArray();

        private async Task CloseSoonAsync()
        {
            try
            {
                await Task.Delay(BeforeClose).ConfigureAwait(false);
                this.Close();
            }
            catch (Exception e)
            {
                PluginRuntime.Log?.Invoke($"The list of waiting agents did not close: {e.GetType().Name}");
            }
        }

        private void OnChanged()
        {
            // The key that opens the folder is not a command of the folder, so the plugin itself tells the service about it.
            (this.Plugin as AgentKeysPlugin)?.FolderKeyChanged(this);
            if (this._open)
            {
                this.ButtonActionNamesChanged();
                foreach (var key in this.Keys())
                {
                    this.CommandImageChanged(key);
                }
            }
        }

        private void OnAgentChanged(String id)
        {
            if (this._open)
            {
                this.CommandImageChanged(id);
            }
        }

        private void OnTextsChanged()
        {
            this.DisplayName = PluginRuntime.Texts.WhoWaits;
            (this.Plugin as AgentKeysPlugin)?.ActionListChanged();
            this.OnChanged();
        }
    }
}
