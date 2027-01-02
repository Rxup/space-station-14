using Content.Shared.Backmen.Circulation;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Backmen.Surgery.Traumas.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(fieldDeltas: true)]
public sealed partial class BleedInflicterComponent : Component
{
    /// <summary>
    /// Arterial bleeding is much faster than a surface wound. Unlike ordinary
    /// wound bleeding it does not taper off and needs a tourniquet or surgery.
    /// </summary>
    public const float ArteryBleedMultiplier = 12f;

    public const float VeinBleedMultiplier = 4f;

    [ViewVariables(VVAccess.ReadOnly), AutoNetworkedField]
    public bool IsBleeding = false;

    /// <summary>
    ///     The minimum severity it requires for the wound to have for the bleeds to be applied
    /// </summary>
    [DataField, AutoNetworkedField]
    public FixedPoint2 SeverityThreshold = FixedPoint2.Zero;

    [ViewVariables(VVAccess.ReadOnly)]
    public FixedPoint2 BleedingAmount => BleedingAmountRaw * Scaling;

    [ViewVariables(VVAccess.ReadOnly), AutoNetworkedField]
    public FixedPoint2 BleedingAmountRaw = FixedPoint2.Zero;

    // these are calculated when the wound is spawned.
    /// <summary>
    ///     The time at which the scaling of bleeding started
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly), AutoNetworkedField]
    public TimeSpan ScalingFinishesAt = TimeSpan.Zero;

    /// <summary>
    ///     The time at which the scaling will end
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly), AutoNetworkedField]
    public TimeSpan ScalingStartsAt = TimeSpan.Zero;

    [DataField]
    public FixedPoint2 ScalingSpeed = FixedPoint2.New(1);

    [ViewVariables(VVAccess.ReadOnly), AutoNetworkedField]
    public FixedPoint2 SeverityPenalty = FixedPoint2.New(1);

    [ViewVariables(VVAccess.ReadOnly), AutoNetworkedField]
    public FixedPoint2 Scaling = FixedPoint2.New(1);

    [DataField, ViewVariables(VVAccess.ReadOnly), AutoNetworkedField]
    public FixedPoint2 ScalingLimit = FixedPoint2.New(1.4);

    [DataField]
    public List<ProtoId<DamageTypePrototype>> CauterizedBy = [];

    [ViewVariables(VVAccess.ReadOnly), AutoNetworkedField]
    public Dictionary<string, (int Priority, bool CanBleed)> BleedingModifiers = new();

    /// <summary>
    /// When set, this wound has a deep vessel injury that only a tourniquet or
    /// surgery can stop.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadOnly), AutoNetworkedField]
    public BloodVesselKind VesselKind = BloodVesselKind.None;

    public static float GetVesselBleedMultiplier(BloodVesselKind kind) => kind switch
    {
        BloodVesselKind.Artery => ArteryBleedMultiplier,
        BloodVesselKind.Vein => VeinBleedMultiplier,
        _ => 1f,
    };
}
