namespace Loupedeck.AgentKeysPlugin
{
    using System;

    using AgentKeys.Core;

    // Shows the OpenBot window. When something is wrong, the key also says what.
    // The name in the action list comes from the localization folder of the package.
    public class ShowOpenBotCommand : PluginDynamicCommand
    {
        private KeypadEngine _engine;

        public ShowOpenBotCommand()
            : base(Texts.English.ShowOpenBot, "Shows the OpenBot window. Sends nothing.", "OpenBot")
        {
        }

        protected override Boolean OnLoad()
        {
            this._engine = PluginRuntime.Engine;
            this._engine.ProblemChanged += this.ActionImageChanged;
            PluginRuntime.TextsChanged += this.ActionImageChanged;
            return true;
        }

        protected override Boolean OnUnload()
        {
            this._engine.ProblemChanged -= this.ActionImageChanged;
            PluginRuntime.TextsChanged -= this.ActionImageChanged;
            return true;
        }

        protected override void RunCommand(String actionParameter) => PluginRuntime.Engine.ShowOpenBot();

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize) =>
            KeyImages.ShowOpenBot(imageSize, PluginRuntime.Texts, PluginRuntime.Engine.Problem);
    }
}
