namespace Loupedeck.AgentKeysPlugin
{
    using System;
    using System.Globalization;

    using AgentKeys.Core;

    // One key for each OpenBot agent. All logic is in ../Core.
    public class AgentKeysPlugin : Plugin
    {
        public override Boolean UsesApplicationApiOnly => true;

        // Works with any application in front.
        public override Boolean HasNoApplication => true;

        public AgentKeysPlugin()
        {
            PluginRuntime.Log = text => this.Log.Info(text);
            this.UpdateLanguage();
        }

        public override void Load()
        {
            this.UpdateLanguage();
            PluginRuntime.FindVoice(this.AssemblyFilePath);
            if (this.Localization != null)
            {
                this.Localization.LoupedeckLanguageChanged += this.OnLanguageChanged;
            }

            PluginRuntime.Engine.ProblemChanged += this.UpdateStatus;
            PluginRuntime.Engine.Start();
        }

        public override void Unload()
        {
            if (this.Localization != null)
            {
                this.Localization.LoupedeckLanguageChanged -= this.OnLanguageChanged;
            }

            PluginRuntime.Shutdown();
        }

        // The picture of the key that opens a folder. The service knows this key as "#DynamicFolder" with the name of the folder.
        internal void FolderKeyChanged(PluginDynamicFolder folder) => this.OnActionImageChanged(GenericActionNames.DynamicFolder, folder.Name);

        // The names in the action list of Options+.
        internal void ActionListChanged() => this.PluginActionsChanged(true, false);

        private void OnLanguageChanged(Object sender, LanguageChangedEventArgs e)
        {
            this.UpdateLanguage();
            this.UpdateStatus();
        }

        // The language of Options+. Without it, the language of macOS.
        private void UpdateLanguage()
        {
            String language = null;
            try
            {
                language = this.Localization?.LoupedeckLanguage;
            }
            catch (Exception)
            {
                // The service has not connected the plugin yet; Load() asks again.
            }

            PluginRuntime.SetTexts(Texts.For(String.IsNullOrEmpty(language) ? CultureInfo.CurrentUICulture.Name : language));
        }

        private void UpdateStatus()
        {
            var engine = PluginRuntime.Engine;
            var message = PluginRuntime.Texts.InOptions(engine.Problem);
            var status = message == null ? Loupedeck.PluginStatus.Normal
                : engine.Problem == Problem.UnsupportedProcessor ? Loupedeck.PluginStatus.Error
                : Loupedeck.PluginStatus.Warning;
            this.OnPluginStatusChanged(status, message);
        }
    }

    // One engine for the plugin. The service creates the actions before it calls Load().
    internal static class PluginRuntime
    {
        private static readonly Object Gate = new();
        private static KeypadEngine _engine;

        public static Action<String> Log { get; set; }

        public static Texts Texts { get; private set; } = Texts.English;

        public static event Action TextsChanged;

        public static KeypadEngine Engine
        {
            get
            {
                lock (Gate)
                {
                    return _engine ??= new KeypadEngine(new EngineOptions { Log = text => Log?.Invoke(text) });
                }
            }
        }

        /// <summary>The microphone. Null when the package has no helper.</summary>
        public static Voice Voice { get; private set; }

        public static void FindVoice(String assembly)
        {
            var helper = Path.Combine(Path.GetDirectoryName(assembly ?? typeof(PluginRuntime).Assembly.Location) ?? String.Empty, "AgentKeysVoice.app");
            if (Voice != null)
            {
                return;
            }

            if (Directory.Exists(helper))
            {
                var program = Path.Combine(helper, "Contents", "MacOS", "AgentKeysVoice");
                Voice = AgentKeys.Core.Voice.CanRun(program) ? Engine.NewVoice(helper) : null;
                if (Voice == null)
                {
                    Log?.Invoke("The voice helper cannot run.");
                }
            }

            if (Voice != null)
            {
                Log?.Invoke("The voice helper is in the package.");
            }
        }

        public static void SetTexts(Texts texts)
        {
            if (texts != Texts)
            {
                Texts = texts;
                TextsChanged?.Invoke();
            }
        }

        public static void Shutdown()
        {
            KeypadEngine engine;
            lock (Gate)
            {
                engine = _engine;
                _engine = null;
            }

            Voice?.Dispose();
            Voice = null;

            engine?.Dispose();
        }
    }
}
