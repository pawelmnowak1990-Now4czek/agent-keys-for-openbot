namespace Loupedeck.AgentKeysPlugin
{
    using System;
    using System.Threading;

    using AgentKeys.Core;

    // One key for each agent. The action parameter is the agent id, so a new name does not break a key.
    // Do not rename this class: the keys of the users store its name.
    public class AgentCommand : PluginDynamicCommand
    {
        // Shown in the action list while there are no agents. "@" cannot be in an agent id.
        public const String NoAgents = "@no-agents";

        private static readonly TimeSpan Cycle = TimeSpan.FromSeconds(1.2);
        private static readonly TimeSpan Frame = TimeSpan.FromSeconds(0.25);

        private readonly Object _gate = new();
        private KeypadEngine _engine;
        private Timer _timer;

        public AgentCommand()
            : base() => this.SyncParameters();

        protected override Boolean OnLoad()
        {
            this._engine = PluginRuntime.Engine;
            this._engine.AgentChanged += this.ActionImageChanged;
            this._engine.AgentsChanged += this.OnAgentsChanged;
            this._engine.ProblemChanged += this.OnProblemChanged;
            PluginRuntime.TextsChanged += this.OnAgentsChanged;
            this.SyncParameters();
            return true;
        }

        protected override Boolean OnUnload()
        {
            this.StopAnimation();
            this._engine.AgentChanged -= this.ActionImageChanged;
            this._engine.AgentsChanged -= this.OnAgentsChanged;
            this._engine.ProblemChanged -= this.OnProblemChanged;
            PluginRuntime.TextsChanged -= this.OnAgentsChanged;
            return true;
        }

        // TRIAL: does the keypad say how long a key on the main page is down? Changes nothing.
        protected override Boolean ProcessButtonEvent2(String actionParameter, DeviceButtonEvent2 buttonEvent)
        {
            PluginRuntime.Log?.Invoke($"Agent key: {buttonEvent.EventType} after {buttonEvent.PressDuration} ms.");
            return base.ProcessButtonEvent2(actionParameter, buttonEvent);
        }

        protected override void RunCommand(String actionParameter)
        {
            if (actionParameter == NoAgents)
            {
                PluginRuntime.Engine.ShowOpenBot();
            }
            else if (!String.IsNullOrEmpty(actionParameter))
            {
                PluginRuntime.Engine.OpenChat(actionParameter);
            }
        }

        protected override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize) =>
            String.IsNullOrEmpty(actionParameter) ? PluginRuntime.Texts.AgentsGroup
            : actionParameter == NoAgents ? PluginRuntime.Texts.NoAgentsYet
            : PluginRuntime.Engine.View(actionParameter).Name;

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            if (String.IsNullOrEmpty(actionParameter))
            {
                return null;
            }

            if (actionParameter == NoAgents)
            {
                return KeyImages.ShowOpenBot(imageSize, PluginRuntime.Texts, PluginRuntime.Engine.Problem);
            }

            var view = PluginRuntime.Engine.View(actionParameter);
            if (view.Status == AgentStatus.Working)
            {
                this.StartAnimation();
            }

            return KeyImages.Agent(imageSize, PluginRuntime.Texts, view, DateTime.UtcNow.TimeOfDay / Cycle % 1);
        }

        private void SyncParameters()
        {
            var texts = PluginRuntime.Texts;
            var agents = PluginRuntime.Engine.Agents;
            this.RemoveAllParameters();
            foreach (var (agent, hasAccess) in agents)
            {
                this.AddParameter(agent.Id, agent.Name, hasAccess ? texts.AgentsGroup : texts.NoAccessGroup);
            }

            if (agents.Count == 0)
            {
                this.AddParameter(NoAgents, texts.NoAgentsYet, texts.AgentsGroup);
            }
        }

        private void OnAgentsChanged()
        {
            this.SyncParameters();
            this.ParametersChanged();
            this.ActionImageChanged();
        }

        private void OnProblemChanged() => this.ActionImageChanged(NoAgents);

        // The timer runs only while the key of a working agent is on the keypad.
        private void StartAnimation()
        {
            lock (this._gate)
            {
                this._timer ??= new Timer(_ => this.NextFrame(), null, Frame, Frame);
            }
        }

        private void StopAnimation()
        {
            lock (this._gate)
            {
                this._timer?.Dispose();
                this._timer = null;
            }
        }

        private void NextFrame()
        {
            var working = this._engine?.WorkingAgents();
            if (working == null || working.Count == 0)
            {
                this.StopAnimation();
                return;
            }

            foreach (var id in working)
            {
                this.ActionImageChanged(id);
            }
        }
    }
}
