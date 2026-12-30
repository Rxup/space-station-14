using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server.Backmen.Flesh;

[RegisterComponent]
public sealed partial class FleshPudgeComponent : Component
{
    /// <summary>
    /// WorldTargetAction
    /// </summary>
    [DataField("actionThrowWorm", required: true)]
    public EntProtoId ActionThrowWorm = "ActionThrowWorm";

    public EntityUid? ThrowWormAction;

    /// <summary>
    /// WorldTargetAction
    /// </summary>
    [DataField("actionAcidSpit", required: true)]
    public EntProtoId ActionAcidSpit = "ActionAcidSpit";
    public EntityUid? AcidSpitAction;

    /// <summary>
    /// InstantAction
    /// </summary>
    [DataField("actionAbsorbBloodPool", required: true)]
    public EntProtoId ActionAbsorbBloodPool = "ActionAbsorbBloodPool";
    public EntityUid? AbsorbBloodPoolAction;

    [ViewVariables(VVAccess.ReadWrite), DataField("soundThrowWorm")]
    public SoundSpecifier? SoundThrowWorm = new SoundPathSpecifier("/Audio/Animals/Flesh/throw_worm.ogg");

    [ViewVariables(VVAccess.ReadWrite),
     DataField("wormMobSpawnId")]
    public EntProtoId WormMobSpawnId = "MobFleshWorm";

    [ViewVariables(VVAccess.ReadWrite),
     DataField("bulletAcidSpawnId")]
    public EntProtoId BulletAcidSpawnId = "BulletSplashAcid";

    [DataField("healBloodAbsorbReagents")] public List<ReagentQuantity> HealBloodAbsorbReagents = new()
    {
        new ReagentQuantity("Omnizine", 1, null),
        new ReagentQuantity("DexalinPlus", 0.50, null),
        new ReagentQuantity("Iron", 0.50, null)
    };

    [DataField("bloodAbsorbSound")]
    public SoundSpecifier BloodAbsorbSound = new SoundPathSpecifier("/Audio/Effects/Fluids/splat.ogg");
}
