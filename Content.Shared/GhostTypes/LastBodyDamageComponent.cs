using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
// start-backmen: death-recap
using Content.Shared.Backmen.Targeting;
// end-backmen: death-recap
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
// start-backmen: death-recap
using Robust.Shared.Serialization;
// end-backmen: death-recap

namespace Content.Shared.GhostTypes;

/// <summary>
/// Added to the Mind of an entity by the StoreDamageTakenOnMindSystem, allowing storage of the damage values their body had.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class LastBodyDamageComponent : Component
{
    /// <summary>
    /// Dictionary DamageGroupPrototype proto ids to how much damage was received from that damage type.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<ProtoId<DamageGroupPrototype>, FixedPoint2>? DamagePerGroup;

    /// <summary>
    /// Collection of possible damage types, stored by the StoreDamageTakenOnMind.
    /// </summary>
    [DataField, AutoNetworkedField]
    public DamageSpecifier? Damage;

    /// <summary>
    /// Special death cause that's saved after an event related to it is triggered
    /// For example, a BeforeExplodeEvent will save "Explosion" as the special cause of death
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<SpecialCauseOfDeathPrototype>? SpecialCauseOfDeath = null;

    // start-backmen: death-recap
    /// <summary>
    /// Last individual hits that landed on the body, oldest first.
    /// Filled from body-routed <see cref="Damage.Systems.DamageDealtEvent"/>s by the server death recap system,
    /// capped at a handful of entries and cleared when the player starts a new life.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<DeathRecapHit> RecentHits = new();

    /// <summary>
    /// Coarse, player-readable cause of death, computed when the body dies.
    /// </summary>
    [DataField, AutoNetworkedField]
    public DeathRecapCause? CauseOfDeath = null;

    /// <summary>
    /// Optional detail for <see cref="CauseOfDeath"/>, for example "heart", "brain" or "chest".
    /// Kept as a stable identifier so the formatter can localize it.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string? CauseDetail = null;

    /// <summary>
    /// Game time (in seconds) at which the death recap was finalized.
    /// Used to display how long before death a hit landed.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float? DeathTime = null;
    // end-backmen: death-recap
}

// start-backmen: death-recap
/// <summary>
/// One recorded hit shown in the death recap.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class DeathRecapHit
{
    /// <summary>
    /// Positive damage actually dealt by this hit, per damage type.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<DamageTypePrototype>, FixedPoint2> Damage = new();

    /// <summary>
    /// Sum of <see cref="Damage"/>, cached for display and sorting.
    /// </summary>
    [DataField]
    public FixedPoint2 Total;

    /// <summary>
    /// Body part the hit was aimed at, if the damage event carried one. Null means the body as a whole.
    /// </summary>
    [DataField]
    public TargetBodyPart? TargetPart;

    /// <summary>
    /// Display name of the damage source captured at the time of the hit.
    /// The origin might be gone by the time of death, so the name is stored as a string.
    /// </summary>
    [DataField]
    public string? Source;

    /// <summary>
    /// Game time of the hit, in seconds. See <see cref="LastBodyDamageComponent.DeathTime"/>.
    /// </summary>
    [DataField]
    public float Time;
}

/// <summary>
/// Coarse classification of why a player died, shown at the top of the death recap.
/// </summary>
[Serializable, NetSerializable]
public enum DeathRecapCause : byte
{
    Unknown,
    /// <summary>Trauma from the last hits (or pain/shock caused by them).</summary>
    Trauma,
    Bloodloss,
    Asphyxiation,
    /// <summary>The heart was destroyed.</summary>
    Heart,
    /// <summary>A vital organ or required body part (brain, lungs, chest, head) was destroyed or lost.</summary>
    VitalOrgan,
    Explosion,
}
// end-backmen: death-recap

/// <summary>
/// Prototype for special causes of death (such as "Explosion")
/// </summary>
[Prototype]
public sealed partial class SpecialCauseOfDeathPrototype : IPrototype
{
    [ViewVariables, IdDataField]
    public string ID { get; private set; } = string.Empty;

    // Specifies the amount of possible sprites for a special cause of death
    // These values are set up in the special_cause_of_death_types.yml file
    [DataField]
    public int NumOfStates;
}
