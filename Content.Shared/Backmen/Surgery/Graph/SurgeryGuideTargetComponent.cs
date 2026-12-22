using Content.Shared.Construction.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.Backmen.Surgery.Graph;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SurgeryGuideTargetComponent : Component
{
    [DataField, AutoNetworkedField]
    public string Category = "Surgery";
}

[Serializable, NetSerializable]
public enum SurgeryGuideUiKey : byte
{
    Key
}

[Serializable, NetSerializable]
public sealed class SurgeryGuideStartSurgeryMessage(ProtoId<ConstructionPrototype> prototype) : BoundUserInterfaceMessage
{
    public ProtoId<ConstructionPrototype> Prototype = prototype;
}

[Serializable, NetSerializable]
public sealed class SurgeryGuideStartCleanupMessage() : BoundUserInterfaceMessage;
