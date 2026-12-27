namespace Loupedeck.AgentKeysPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;

    using AgentKeys.Core;

    // The "Agents" key: the list of agents, and for each one a page with what it does, what it asks, and the answers.
    // The steps and the rules are in ../../Core/AgentPage.cs. Who does not put this key on the keypad has a plugin that only reads.
    // Do not rename this class: the keys of the users store its name.
    public class AgentsFolder : PluginDynamicFolder
    {
        private static readonly TimeSpan Cycle = TimeSpan.FromSeconds(1.2);
        private static readonly TimeSpan Frame = TimeSpan.FromSeconds(0.25);
        private const Int32 FramesBetweenQuestions = 8; // asks OpenBot every 2 seconds, only while a page is open

        private AgentPage _page;
        private KeypadEngine _engine;
        private Timer _timer;
        private volatile Boolean _open;
        private Int32 _frame;
        private Int32 _asking;

        public AgentsFolder()
        {
            this.DisplayName = PluginRuntime.Texts.AgentsGroup;
            this.GroupName = "OpenBot";
        }

        // The first key of each page goes one step back, so the plugin places it itself.
        public override PluginDynamicFolderNavigation GetNavigationArea(DeviceType _) => PluginDynamicFolderNavigation.None;

        public override Boolean Load()
        {
            this._engine = PluginRuntime.Engine;
            this._page = new AgentPage(this._engine);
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
            this._engine.AgentsChanged -= this.OnChanged;
            this._engine.AgentChanged -= this.OnAgentChanged;
            PluginRuntime.TextsChanged -= this.OnChanged;
            return true;
        }

        public override Boolean Activate()
        {
            this._page.Reset();
            this._open = true;
            this._timer ??= new Timer(_ => this.NextFrame(), null, Frame, Frame);
            this.RefreshPictures();
            return true;
        }

        public override Boolean Deactivate()
        {
            this._open = false;
            this.StopTimer();
            this._page.Reset();
            return true;
        }

        public override String GetButtonDisplayName(PluginImageSize imageSize) => PluginRuntime.Texts.AgentsGroup;

        public override BitmapImage GetButtonImage(PluginImageSize imageSize) => KeyImages.AgentsFolder(imageSize, PluginRuntime.Texts);

        public override IEnumerable<String> GetButtonPressActionNames(DeviceType _) =>
            this._page.Keys().Select(key => key == AgentPage.Exit ? NavigateUpActionName : this.CreateCommandName(key)).ToArray();

        public override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize) =>
            this.Tile(actionParameter) is not { } tile ? null
            : tile.Kind == PageTileKind.Agent ? this._engine.NameOf(tile.AgentId)
            : tile.Label.Length > 0 ? tile.Label : " ";

        public override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            if (this.Tile(actionParameter) is not { } tile)
            {
                return null;
            }

            return tile.Kind switch
            {
                PageTileKind.Agent => KeyImages.Agent(imageSize, PluginRuntime.Texts, this._engine.View(tile.AgentId), DateTime.UtcNow.TimeOfDay / Cycle % 1),
                PageTileKind.NoAgents => KeyImages.ShowOpenBot(imageSize, PluginRuntime.Texts, this._engine.Problem),
                _ => KeyImages.Page(imageSize, tile, this._engine.CharacterOf(tile.AgentId).Character, this._engine.NameOf(tile.AgentId)),
            };
        }

        public override void RunCommand(String actionParameter)
        {
            if (!String.IsNullOrEmpty(actionParameter))
            {
                this.Watch(this._page.PressAsync(actionParameter));
            }
        }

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
                foreach (var id in this._page.AgentsOnKeys().Where(id => this._engine.View(id).Status == AgentStatus.Working))
                {
                    this.OnAgentChanged(id);
                }
            }
            catch (Exception e)
            {
                PluginRuntime.Log?.Invoke($"The agent page failed: {e.GetType().Name}");
            }

            if (Interlocked.Increment(ref this._frame) % FramesBetweenQuestions == 0 && Interlocked.Exchange(ref this._asking, 1) == 0)
            {
                this.Watch(this.AskAsync());
            }
        }

        private async Task AskAsync()
        {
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
        }

        private void OnChanged()
        {
            if (this._open)
            {
                this.ButtonActionNamesChanged();
                this.RefreshPictures();
            }
        }

        private void RefreshPictures()
        {
            foreach (var key in this._page.Keys().Where(key => key != AgentPage.Exit).Distinct())
            {
                this.Picture(key);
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
}
