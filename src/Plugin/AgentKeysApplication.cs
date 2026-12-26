namespace Loupedeck.AgentKeysPlugin
{
    using System;

    // The service needs this class. The plugin does not belong to one application, so the names are empty.
    public class AgentKeysApplication : ClientApplication
    {
        protected override String GetProcessName() => "";

        protected override String GetBundleName() => "";

        public override ClientApplicationStatus GetApplicationStatus() => ClientApplicationStatus.Unknown;
    }
}
