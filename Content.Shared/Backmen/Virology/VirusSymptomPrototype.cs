using Content.Shared.Backmen.Disease;
using Content.Shared.Body;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.Backmen.Virology;

[Prototype]
public sealed partial class VirusSymptomPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public LocId Name = string.Empty;

    [DataField]
    public LocId Description = string.Empty;

    [DataField]
    public int Level = 1;

    [DataField]
    public int Severity = 1;

    [DataField]
    public int Resistance;

    [DataField]
    public int Stealth;

    [DataField]
    public int StageSpeed;

    [DataField]
    public int Transmissibility;

    [DataField]
    public float SymptomDelay = 2f;

    [DataField]
    public float DelayVariation = 0.25f;

    [DataField]
    public bool CanGenerateRandomly = true;

    [DataField]
    public bool StartsNeutered;

    [DataField]
    public bool ImmunityProof;

    [DataField]
    public ProtoId<OrganCategoryPrototype>? RequiredOrgan;

    [DataField]
    public ProtoId<ReagentPrototype>? CureReagent = "Spaceacillin";

    [DataField]
    public float ActivationChance = 1f;

    /// <summary>
    /// First virus stage on which this symptom can activate.
    /// </summary>
    [DataField]
    public int MinStage = 1;

    /// <summary>
    /// Last virus stage on which this symptom can activate.
    /// </summary>
    [DataField]
    public int MaxStage = 5;

    /// <summary>
    /// When set, this symptom runs the effects and stages of a classic
    /// DiseasePrototype instead of using its own effects.
    /// </summary>
    [DataField]
    public ProtoId<DiseasePrototype>? LegacyDisease;

    /// <summary>
    /// Whether the symptom can transmit the virus through the air.
    /// Used by the diagnoser report; classic diseases may spread through
    /// their embedded DiseaseSnough effects.
    /// </summary>
    [DataField]
    public bool SpreadsByAir;

    [DataField]
    public VirusSymptomKind Kind = VirusSymptomKind.None;

    [DataField]
    public string? Emote;

    [DataField]
    public float SpreadChance = 0.3f;

    [DataField]
    public float SpreadRange = 2f;

    /// <summary>
    /// Threshold bonuses. All matching thresholds are applied to the
    /// symptom's activation chance and effect probability.
    /// </summary>
    [DataField]
    public List<VirusSymptomThreshold> Thresholds = new();

    /// <summary>
    /// Effects executed when the symptom fires. They are shared with the
    /// regular disease system so simple effects do not need duplicate code.
    /// </summary>
    [DataField("effects", serverOnly: true)]
    public List<DiseaseEffect> Effects = new(0);
}

public enum VirusSymptomKind : byte
{
    None,
    Sneeze,
    Cough,
}

[DataDefinition, Serializable, NetSerializable]
public sealed partial class VirusSymptomThreshold
{
    [DataField]
    public VirusStat Stat = VirusStat.StageSpeed;

    [DataField]
    public int Min;

    [DataField]
    public float ProbabilityMultiplier = 1f;

    [DataField]
    public float PotencyMultiplier = 1f;
}
