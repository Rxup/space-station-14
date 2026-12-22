using Content.Shared.Backmen.Surgery.Graph;
using Content.Shared.Construction.Prototypes;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Client.Backmen.Surgery.Graph;

public sealed class SurgeryGuideBoundUserInterface : BoundUserInterface
{
    private SurgeryGuideMenu? _menu;

    public SurgeryGuideBoundUserInterface(EntityUid owner, Enum key) : base(owner, key)
    {
    }

    protected override void Open()
    {
        base.Open();

        if (!EntMan.TryGetComponent<SurgeryGuideTargetComponent>(Owner, out var comp))
            return;

        _menu = this.CreateWindow<SurgeryGuideMenu>();
        _menu.Category = comp.Category;
        _menu.OnSurgerySelected += OnSurgerySelected;
        _menu.OnCleanUp += OnCleanUp;
        _menu.Populate();
    }

    private void OnSurgerySelected(ProtoId<ConstructionPrototype> surgery)
    {
        SendPredictedMessage(new SurgeryGuideStartSurgeryMessage(surgery));
    }

    private void OnCleanUp()
    {
        SendPredictedMessage(new SurgeryGuideStartCleanupMessage());
    }
}
