using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Store;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Backmen.Flesh;

[RegisterComponent, NetworkedComponent]
public sealed partial class FleshCultistComponent : Component
{
    /// <summary>
    /// Starting hunger must leave room for one humanoid devour (saturation 80) under <see cref="MaxHunger"/>.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite)] public FixedPoint2 Hunger = 100;

    [ViewVariables(VVAccess.ReadWrite), DataField("hungerСonsumption")]
    public FixedPoint2 HungerСonsumption = -0.07; // 80 hunger in 30 minutes

    [ViewVariables(VVAccess.ReadWrite), DataField("maxHunger")]
    public FixedPoint2 MaxHunger = 200;

    [ViewVariables(VVAccess.ReadWrite), DataField("startingEvolutionPoint")]
    public FixedPoint2 StartingEvolutionPoint = 30;

    [ViewVariables(VVAccess.ReadWrite),
     DataField("bulletAcidSpawnId")]
    public EntProtoId BulletAcidSpawnId = "BulletSplashAcid";

    [ViewVariables(VVAccess.ReadWrite), DataField("speciesWhitelist")]
    public List<string> SpeciesWhitelist = new()
    {
        "Human",
        "Reptilian",
        "Dwarf",
        "Oni",
        "Vox",
        "HumanoidFoxes",
        "Shadowkin",
        "Harpy",
    };

    [DataField("adrenalinReagents")] public List<ReagentQuantity> AdrenalinReagents = new()
    {
        new ReagentQuantity("Ephedrine", 10, null),
    };

    [DataField("healDevourReagents")] public List<ReagentQuantity> HealDevourReagents = new()
    {
        new ReagentQuantity("Omnizine", 15, null),
        new ReagentQuantity("DexalinPlus", 5, null),
        new ReagentQuantity("Iron", 5, null)
    };

    [DataField("healBloodAbsorbReagents")] public List<ReagentQuantity> HealBloodAbsorbReagents = new()
    {
        new ReagentQuantity("Omnizine", 1, null),
        new ReagentQuantity("DexalinPlus", 0.50, null),
        new ReagentQuantity("Iron", 0.50, null)
    };

    [DataField("bloodAbsorbSound")]
    public SoundSpecifier BloodAbsorbSound = new SoundPathSpecifier("/Audio/Effects/Fluids/splat.ogg");

    [DataField("devourTime")] public float DevourTime = 10f;

    [DataField("devourSound")]
    public SoundSpecifier DevourSound = new SoundPathSpecifier("/Audio/Animals/Flesh/devour_flesh_cultist.ogg");

    [DataField("stolenCurrencyPrototype")]
    public ProtoId<CurrencyPrototype> StolenCurrencyPrototype = "StolenMutationPoint";

    [ViewVariables(VVAccess.ReadWrite),
     DataField("fleshBladeSpawnId")]
    public EntProtoId BladeSpawnId = "FleshBlade";

    [ViewVariables(VVAccess.ReadWrite),
     DataField("fleshFistSpawnId")]
    public EntProtoId FistSpawnId = "FleshFist";

    [ViewVariables(VVAccess.ReadWrite),
     DataField("clawSpawnId")]
    public EntProtoId ClawSpawnId = "FleshClaw";

    [ViewVariables(VVAccess.ReadWrite),
     DataField("spikeHandGunSpawnId")]
    public EntProtoId SpikeHandGunSpawnId = "FleshSpikeHandGun";

    [ViewVariables(VVAccess.ReadWrite),
     DataField("armorSpawnId")]
    public EntProtoId ArmorSpawnId = "ClothingOuterArmorFlesh";

    [ViewVariables(VVAccess.ReadWrite),
     DataField("spiderLegsSpawnId")]
    public EntProtoId SpiderLegsSpawnId = "ClothingFleshSpiderLegs";

    [ViewVariables(VVAccess.ReadWrite),
     DataField("fleshMutationMobId")]
    public EntProtoId FleshMutationMobId = "MobFleshAbom";

    [ViewVariables(VVAccess.ReadWrite), DataField("soundMutation")]
    public SoundSpecifier SoundMutation = new SoundPathSpecifier("/Audio/Animals/Flesh/flesh_cultist_mutation.ogg");

    [DataField("fleshHeartId"),
     ViewVariables(VVAccess.ReadWrite)]
    public EntProtoId FleshHeartId = "FleshHeart";

    [ViewVariables(VVAccess.ReadWrite), DataField("soundThrowWorm")]
    public SoundSpecifier? SoundThrowWorm = new SoundPathSpecifier("/Audio/Animals/Flesh/throw_worm.ogg");

    [ViewVariables(VVAccess.ReadWrite),
     DataField("wormMobSpawnId")]
    public EntProtoId WormMobSpawnId = "MobFleshWorm";

    [ViewVariables] public float Accumulator = 0;

    [ViewVariables] public float AccumulatorStarveNotify = 0;


    public EntityUid? FleshCultistShop;
    public EntityUid? FleshCultistDevour;
    public EntityUid? FleshCultistAbsorbBloodPool;
}
