using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server.Backmen.Hygiene;

/// <summary>
/// Records the attacker whose melee hit may stain their hands once damage is actually dealt.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(HygieneTriggerSystem))]
public sealed partial class PendingMeleeStainComponent : Component
{
    [DataField]
    public EntityUid Attacker;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ExpiresAt;
}
