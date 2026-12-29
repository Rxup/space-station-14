using Content.Shared.Alert;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.Backmen.Emoting.Duo;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(DuoEmoteSystem))]
public sealed partial class DuoEmoteOfferingComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Target;

    [DataField, AutoNetworkedField]
    public ProtoId<DuoEmotePrototype> Emote;

    [DataField, AutoNetworkedField]
    public EntityUid? Item;

    [DataField, AutoNetworkedField]
    public string? Choice;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ExpiresAt;

    [DataField]
    public ProtoId<AlertPrototype> OfferingAlert = "DuoEmoteOffering";
}

public sealed partial class AcceptDuoEmoteAlertEvent : BaseAlertEvent;

public sealed partial class RetractDuoEmoteAlertEvent : BaseAlertEvent;
