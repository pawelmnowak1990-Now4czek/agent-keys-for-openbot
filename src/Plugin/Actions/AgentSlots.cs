namespace Loupedeck.AgentKeysPlugin
{
    using System;
    using System.Threading;

    using AgentKeys.Core;

    // One key for one agent, with its live state, that opens the page of this agent. The Logi service makes a folder from a class
    // and cannot give it a parameter, so there is one class for each place. The engine remembers which agent has which place.
    public abstract class AgentSlotFolder : AgentPageFolder
    {
        private static readonly TimeSpan Frame = TimeSpan.FromSeconds(0.25);

        private readonly Int32 _slot;
        private readonly Object _gate = new();
        private Timer _dots;

        protected AgentSlotFolder(Int32 slot)
        {
            this._slot = slot;
            this.SetNames();
        }

        private protected override Func<String> OnlyAgent => () => this._engine.AgentInSlot(this._slot);

        public override Boolean Load()
        {
            base.Load();
            this.SetNames();
            this._engine.AgentChanged += this.OnStateChanged;
            this._engine.AgentsChanged += this.OnNamesChanged;
            this._engine.ProblemChanged += this.RefreshKey;
            PluginRuntime.TextsChanged += this.OnNamesChanged;
            return true;
        }

        public override Boolean Unload()
        {
            this.StopDots();
            this._engine.AgentChanged -= this.OnStateChanged;
            this._engine.AgentsChanged -= this.OnNamesChanged;
            this._engine.ProblemChanged -= this.RefreshKey;
            PluginRuntime.TextsChanged -= this.OnNamesChanged;
            return base.Unload();
        }

        public override String GetButtonDisplayName(PluginImageSize imageSize) => this.DisplayName;

        public override BitmapImage GetButtonImage(PluginImageSize imageSize)
        {
            if (PluginRuntime.Engine.AgentInSlot(this._slot) is not { } id)
            {
                return KeyImages.FreeSlot(imageSize, PluginRuntime.Texts, this._slot + 1);
            }

            var view = PluginRuntime.Engine.View(id);
            if (view.Status == AgentStatus.Working)
            {
                lock (this._gate)
                {
                    this._dots ??= new Timer(_ => this.NextDots(), null, Frame, Frame);
                }
            }

            return KeyImages.Agent(imageSize, PluginRuntime.Texts, view, Phase, folder: true);
        }

        private void SetNames()
        {
            var id = PluginRuntime.Engine.AgentInSlot(this._slot);
            this.DisplayName = id == null ? PluginRuntime.Texts.FreeSlot(this._slot + 1) : PluginRuntime.Engine.NameOf(id);
            this.GroupName = id == null ? PluginRuntime.Texts.FreeSlots : PluginRuntime.Texts.AgentsWithPage;
        }

        private void OnNamesChanged()
        {
            var before = (this.DisplayName, this.GroupName);
            this.SetNames();
            if ((this.DisplayName, this.GroupName) != before)
            {
                (this.Plugin as AgentKeysPlugin)?.ActionListChanged();
            }

            this.RefreshKey();
        }

        private void OnStateChanged(String id)
        {
            if (id == this._engine.AgentInSlot(this._slot))
            {
                this.RefreshKey();
            }
        }

        // The key that opens the folder is not a command of the folder, so the plugin itself tells the service about it.
        private void RefreshKey() => (this.Plugin as AgentKeysPlugin)?.FolderKeyChanged(this);

        private void NextDots()
        {
            if (this._engine?.AgentInSlot(this._slot) is { } id && this._engine.WorkingAgents().Contains(id))
            {
                this.RefreshKey();
            }
            else
            {
                this.StopDots();
            }
        }

        private void StopDots()
        {
            lock (this._gate)
            {
                this._dots?.Dispose();
                this._dots = null;
            }
        }
    }

    // Do not rename these classes: the keys of the users store their names. KeypadEngine.Slots is their number.
    public sealed class AgentSlot01 : AgentSlotFolder
    {
        public AgentSlot01()
            : base(0)
        {
        }
    }

    public sealed class AgentSlot02 : AgentSlotFolder
    {
        public AgentSlot02()
            : base(1)
        {
        }
    }

    public sealed class AgentSlot03 : AgentSlotFolder
    {
        public AgentSlot03()
            : base(2)
        {
        }
    }

    public sealed class AgentSlot04 : AgentSlotFolder
    {
        public AgentSlot04()
            : base(3)
        {
        }
    }

    public sealed class AgentSlot05 : AgentSlotFolder
    {
        public AgentSlot05()
            : base(4)
        {
        }
    }

    public sealed class AgentSlot06 : AgentSlotFolder
    {
        public AgentSlot06()
            : base(5)
        {
        }
    }

    public sealed class AgentSlot07 : AgentSlotFolder
    {
        public AgentSlot07()
            : base(6)
        {
        }
    }

    public sealed class AgentSlot08 : AgentSlotFolder
    {
        public AgentSlot08()
            : base(7)
        {
        }
    }

    public sealed class AgentSlot09 : AgentSlotFolder
    {
        public AgentSlot09()
            : base(8)
        {
        }
    }

    public sealed class AgentSlot10 : AgentSlotFolder
    {
        public AgentSlot10()
            : base(9)
        {
        }
    }

    public sealed class AgentSlot11 : AgentSlotFolder
    {
        public AgentSlot11()
            : base(10)
        {
        }
    }

    public sealed class AgentSlot12 : AgentSlotFolder
    {
        public AgentSlot12()
            : base(11)
        {
        }
    }

    public sealed class AgentSlot13 : AgentSlotFolder
    {
        public AgentSlot13()
            : base(12)
        {
        }
    }

    public sealed class AgentSlot14 : AgentSlotFolder
    {
        public AgentSlot14()
            : base(13)
        {
        }
    }

    public sealed class AgentSlot15 : AgentSlotFolder
    {
        public AgentSlot15()
            : base(14)
        {
        }
    }

    public sealed class AgentSlot16 : AgentSlotFolder
    {
        public AgentSlot16()
            : base(15)
        {
        }
    }
}
