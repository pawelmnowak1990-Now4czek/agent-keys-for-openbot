namespace Loupedeck.AgentKeysPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;

    using AgentKeys.Core;

    // The page of an agent: what it does, what it asks, and the answers. The steps and the rules are in ../../Core/AgentPage.cs.
    // Who has none of these keys on the keypad has a plugin that only reads.
    public abstract class AgentPageFolder : PluginDynamicFolder
    {
        private static readonly TimeSpan Cycle = TimeSpan.FromSeconds(1.2);
        private static readonly TimeSpan Frame = TimeSpan.FromSeconds(0.25);
        private const Int32 FramesBetweenQuestions = 8; // asks OpenBot every 2 seconds, only while a page is open

        private AgentPage _page;
        private protected KeypadEngine _engine;
        private Timer _timer;
        private volatile Boolean _open;
        private Int32 _frame;
        private Int32 _asking;

        // The service does not say when the user leaves the page or comes back. But it asks only for the pictures of keys that the
        // keypad shows. So the page asks for one of its pictures again and again, and without an answer it is not visible.
        private Int32 _drawn;
        private volatile Boolean _hidden;

        // Null: the folder starts with the list of agents.
        private protected virtual Func<String> OnlyAgent => null;

        // The list has only the agents that wait for the user.
        private protected virtual Boolean OnlyWaiting => false;

        // The service puts its own key, which closes the folder, first on each page. So 8 keys are for the plugin.
        public override PluginDynamicFolderNavigation GetNavigationArea(DeviceType _) => PluginDynamicFolderNavigation.ButtonArea;

        public override Boolean Load()
        {
            this._engine = PluginRuntime.Engine;
            PluginRuntime.FindVoice(this.Plugin?.AssemblyFilePath);
            this._page = new AgentPage(this._engine, null, this.OnlyAgent, PluginRuntime.Voice, this.OnlyWaiting);
            if (PluginRuntime.Voice != null)
            {
                PluginRuntime.Voice.Changed += this.OnChanged;
            }
            this._page.Changed += this.OnChanged;
            this._engine.AgentsChanged += this.OnChanged;
            this._engine.AgentChanged += this.OnAgentChanged;
            PluginRuntime.TextsChanged += this.OnChanged;
            return true;
        }

        public override Boolean Unload()
        {
            this.StopTimer();
            this._page.Changed -= this.OnChanged;
            if (PluginRuntime.Voice != null)
            {
                PluginRuntime.Voice.Changed -= this.OnChanged;
            }

            this._engine.AgentsChanged -= this.OnChanged;
            this._engine.AgentChanged -= this.OnAgentChanged;
            PluginRuntime.TextsChanged -= this.OnChanged;
            return true;
        }

        public override Boolean Activate()
        {
            this._page.Reset();
            this._open = true;
            this._hidden = false;
            Interlocked.Exchange(ref this._drawn, 1);
            this._timer ??= new Timer(_ => this.NextFrame(), null, Frame, Frame);
            this.RefreshPictures();
            this.Watch(this.AskAsync());
            return true;
        }

        // The service calls this seldom: not when the user leaves the page with its first key.
        public override Boolean Deactivate()
        {
            this._open = false;
            this.StopTimer();
            PluginRuntime.Voice?.Clear();
            this._page.Reset();
            return true;
        }

        public override IEnumerable<String> GetButtonPressActionNames(DeviceType _) =>
            this._page.Keys().Select(this.CreateCommandName).ToArray();

        public override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize) =>
            this.Tile(actionParameter) is not { } tile ? null
            : tile.Kind is PageTileKind.Agent or PageTileKind.Back ? this._engine.NameOf(tile.AgentId)
            : tile.Label.Length > 0 ? tile.Label : " ";

        public override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            if (this.Tile(actionParameter) is not { } tile)
            {
                return null;
            }

            Interlocked.Exchange(ref this._drawn, 1);
            // The list is on the keypad, so it must stay fresh. It shows what an agent asks, also when the agent went on.
            var asking = this.OnlyWaiting ? this._engine.Waiting(onKeypad: true).Agents.FirstOrDefault(agent => agent.Id == tile.AgentId) : null;

            if (this._hidden)
            {
                this._hidden = false;
                PluginRuntime.Log?.Invoke("The page of agents is back on the keypad.");
                this.Watch(this.AskAsync());
            }

            if (actionParameter.StartsWith("sends|", StringComparison.Ordinal))
            {
                PluginRuntime.Voice?.Shown(this.Name);
            }

            var image = tile.Kind switch
            {
                PageTileKind.Agent or PageTileKind.Back => KeyImages.Agent(imageSize, PluginRuntime.Texts, this._engine.View(tile.AgentId) is var view && asking != null ? asking : view, Phase, back: tile.Kind == PageTileKind.Back),
                PageTileKind.Nobody => KeyImages.Waiting(imageSize, PluginRuntime.Texts, this._engine.Waiting(onKeypad: true)),
                PageTileKind.NoAgents => KeyImages.ShowOpenBot(imageSize, PluginRuntime.Texts, this._engine.Problem),
                _ => KeyImages.Page(imageSize, tile),
            };
            this._page.Shown(actionParameter, tile);
            return image;
        }

        // The microphone key needs the press, the repeats while it is down, and the release.
        public override Boolean ProcessButtonEvent2(String actionParameter, DeviceButtonEvent2 buttonEvent)
        {
            if (actionParameter?.StartsWith("talk|", StringComparison.Ordinal) != true)
            {
                return base.ProcessButtonEvent2(actionParameter, buttonEvent);
            }

            switch (buttonEvent.EventType)
            {
                case DeviceButtonEventType.Press:
                    this._page.Talk(actionParameter, true, PluginRuntime.Texts, watched: true, place: this.Name);
                    break;
                case DeviceButtonEventType.LongPress or DeviceButtonEventType.RepeatPress:
                    PluginRuntime.Voice?.Beat();
                    break;
                case DeviceButtonEventType.Release:
                    this._page.Talk(actionParameter, false, PluginRuntime.Texts);
                    break;
            }

            return true;
        }

        public override void RunCommand(String actionParameter)
        {
            if (actionParameter?.StartsWith("talk|", StringComparison.Ordinal) == true)
            {
                // The keypad gave no separate events: the first press starts, the second one ends.
                this._page.Talk(actionParameter, true, PluginRuntime.Texts, place: this.Name);
            }
            else if (!String.IsNullOrEmpty(actionParameter))
            {
                this.Watch(this._page.PressAsync(actionParameter));
            }
        }

        // The place in one cycle of the three dots.
        private protected static Double Phase => DateTime.UtcNow.TimeOfDay / Cycle % 1;

        private PageTile Tile(String actionParameter) =>
            String.IsNullOrEmpty(actionParameter) ? null : this._page?.Tile(actionParameter, PluginRuntime.Texts);

        private async void Watch(Task task)
        {
            try
            {
                await task.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The plugin stops.
            }
            catch (Exception e)
            {
                PluginRuntime.Log?.Invoke($"The agent page failed: {e.GetType().Name}");
            }
        }

        // Moves the dots of the agents that work, and from time to time asks what the agent of the page waits for.
        private void NextFrame()
        {
            if (!this._open)
            {
                return;
            }

            try
            {
                foreach (var id in this._hidden ? [] : this._page.AgentsOnKeys().Where(this._engine.Works))
                {
                    this.OnAgentChanged(id);
                }
            }
            catch (Exception e)
            {
                PluginRuntime.Log?.Invoke($"The agent page failed: {e.GetType().Name}");
            }

            if (Interlocked.Increment(ref this._frame) % FramesBetweenQuestions != 0)
            {
                return;
            }

            if (Interlocked.Exchange(ref this._drawn, 0) == 0)
            {
                if (!this._hidden)
                {
                    this._hidden = true;
                    PluginRuntime.Log?.Invoke("The page of agents is not on the keypad any more.");
                }
            }
            else if (Interlocked.Exchange(ref this._asking, 1) == 0)
            {
                this.Watch(this.AskAsync());
            }

            this.Picture(this._page.Keys()[0]);
            foreach (var key in this._page.Unseen())
            {
                this.Picture(key);
            }
        }

        private async Task AskAsync()
        {
            Interlocked.Exchange(ref this._asking, 1);
            try
            {
                await this._page.RefreshAsync().ConfigureAwait(false);
                foreach (var key in this._page.Keys().Where(key => key.StartsWith("time|", StringComparison.Ordinal) || key.StartsWith("queue|", StringComparison.Ordinal)))
                {
                    this.Picture(key);
                }
            }
            finally
            {
                Interlocked.Exchange(ref this._asking, 0);
            }
        }

        private void StopTimer()
        {
            this._timer?.Dispose();
            this._timer = null;
        }

        private void OnAgentChanged(String id)
        {
            this.Picture("agent|" + id);
            this.Picture("state|" + id);
            this.Picture("back|" + id);
        }

        private protected void OnChanged()
        {
            if (this._open)
            {
                this.ButtonActionNamesChanged();
                this.RefreshPictures();
            }
        }

        private void RefreshPictures()
        {
            if (!this._open)
            {
                return;
            }

            // Not through Picture, which makes the whole list again for each key.
            foreach (var key in this._page.Keys().Distinct())
            {
                this.CommandImageChanged(key);
            }
        }

        private void Picture(String key)
        {
            if (this._open && this._page.Keys().Contains(key))
            {
                this.CommandImageChanged(key);
            }
        }
    }

    // The "Agents" key: first the list of all agents.
    // Do not rename this class: the keys of the users store its name.
    public class AgentsFolder : AgentPageFolder
    {
        public AgentsFolder()
        {
            this.DisplayName = PluginRuntime.Texts.AgentsGroup;
            this.GroupName = "OpenBot";
        }

        public override String GetButtonDisplayName(PluginImageSize imageSize) => PluginRuntime.Texts.AgentsGroup;

        public override BitmapImage GetButtonImage(PluginImageSize imageSize) => KeyImages.AgentsFolder(imageSize, PluginRuntime.Texts);
    }
}
