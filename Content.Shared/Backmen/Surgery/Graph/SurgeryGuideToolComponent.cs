using Content.Shared.Inventory;
using Content.Shared.Whitelist;

namespace Content.Shared.Backmen.Surgery.Graph;

[RegisterComponent]
[Access(typeof(SurgeryGuideToolSystem))]
public sealed partial class SurgeryGuideToolComponent : Component
{
    [DataField(required: true)]
    public SlotFlags SlotsToCheck;

    [DataField]
    public EntityWhitelist? Whitelist;

    [DataField]
    public EntityWhitelist? Blacklist;

    [DataField(required: true)]
    public LocId SlotsDenialPopup;

    [DataField(required: true)]
    public LocId DownDenialPopup;
}
