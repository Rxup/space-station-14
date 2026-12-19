using Content.Shared.Backmen.Targeting;
using Content.Shared.MedicalScanner;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.HealthAnalyzer.UI
{
    [UsedImplicitly]
    public sealed class HealthAnalyzerBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private HealthAnalyzerWindow? _window;

        public HealthAnalyzerBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();

            _window = this.CreateWindow<HealthAnalyzerWindow>();
            _window.OnBodyPartSelected += SendBodyPartMessage;
            _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        }

        protected override void ReceiveMessage(BoundUserInterfaceMessage message)
        {
            if (_window == null)
                return;

            if (message is not HealthAnalyzerScannedUserMessage cast)
                return;

            _window.Populate(cast);
        }

        // start-backmen: analyzer-body-organs
        private void SendBodyPartMessage(NetEntity? part, EntityUid target) =>
            SendMessage(new HealthAnalyzerPartMessage(EntMan.GetNetEntity(target), null, part));
        // end-backmen: analyzer-body-organs

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (!disposing || _window == null)
                return;

            _window.OnBodyPartSelected -= SendBodyPartMessage;
        }
    }
}
