using Content.Shared.Backmen.Medical;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Backmen.Surgery.Wounds;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body.Part; // backmen: analyzer-body-organs
using Content.Shared.Nutrition.Components;
using Robust.Shared.Serialization;

namespace Content.Shared.MedicalScanner;

// start-backmen: analyzer-authoritative-damage
/// <summary>
/// Authoritative wound/damage totals for the health analyzer UI (computed on server).
/// </summary>
[Serializable, NetSerializable]
public sealed class HealthAnalyzerDamageDisplay
{
    public float Total;
    public Dictionary<string, float> Groups = new();
    public Dictionary<string, float> Types = new();

    public HealthAnalyzerDamageDisplay()
    {
    }

    public HealthAnalyzerDamageDisplay(float total, Dictionary<string, float> groups, Dictionary<string, float> types)
    {
        Total = total;
        Groups = groups;
        Types = types;
    }
}
// end-backmen: analyzer-authoritative-damage

// start-backmen: analyzer-body-organs
/// <summary>
/// Описание внешнего органа для карты тела в анализаторе (включая уникальные органы арахн).
/// </summary>
[Serializable, NetSerializable]
public sealed class HealthAnalyzerBodyOrgan
{
    public NetEntity Entity;
    public string Category = string.Empty;
    public BodyPartType PartType;
    public BodyPartSymmetry Symmetry;
    public WoundableSeverity Severity;

    public HealthAnalyzerBodyOrgan()
    {
    }

    public HealthAnalyzerBodyOrgan(NetEntity entity, string category, BodyPartType partType,
        BodyPartSymmetry symmetry, WoundableSeverity severity)
    {
        Entity = entity;
        Category = category;
        PartType = partType;
        Symmetry = symmetry;
        Severity = severity;
    }
}

// end-backmen: analyzer-body-organs
/// <summary>
/// On interacting with an entity retrieves the entity UID for use with getting the current damage of the mob.
/// </summary>
[Serializable, NetSerializable]
public sealed class HealthAnalyzerScannedUserMessage : BoundUserInterfaceMessage
{
    public HealthAnalyzerUiState State;

    public NetEntity? TargetEntity => State.TargetEntity;
    public float Temperature => State.Temperature;
    public float BloodLevel => State.BloodLevel;
    public bool? ScanMode => State.ScanMode;
    public bool? Bleeding => State.Bleeding;
    public bool? Unrevivable => State.Unrevivable;
    public Dictionary<TargetBodyPart, WoundableSeverity>? Body => State.Body;
    public NetEntity? Part => State.Part;
    public Dictionary<string, float>? PainCauses => State.PainCauses;
    public float? TotalPain => State.TotalPain;
    public bool? PainImmune => State.PainImmune;
    // start-backmen: analyzer-satiation
    public float HungerLevel => State.HungerLevel;
    public float ThirstLevel => State.ThirstLevel;
    public HungerThreshold? HungerAlert => State.HungerAlert;
    public ThirstThreshold? ThirstAlert => State.ThirstAlert;
    // end-backmen: analyzer-satiation
    // start-backmen: organ-damage-alerts
    public List<HealthAnalyzerOrganAlert>? OrganAlerts => State.OrganAlerts;
    // end-backmen: organ-damage-alerts
    // start-backmen: bone-damage-alerts
    public List<HealthAnalyzerBoneAlert>? BoneAlerts => State.BoneAlerts;
    // end-backmen: bone-damage-alerts
    // start-backmen: analyzer-authoritative-damage
    public HealthAnalyzerDamageDisplay? Damage => State.Damage;
    // end-backmen: analyzer-authoritative-damage
    // start-backmen: analyzer-body-organs
    public List<HealthAnalyzerBodyOrgan>? Organs => State.Organs;
    // end-backmen: analyzer-body-organs

    public HealthAnalyzerScannedUserMessage(HealthAnalyzerUiState state)
    {
        State = state;
    }
}

/// <summary>
/// Contains the current state of a health analyzer control. Used for the health analyzer and cryo pod.
/// </summary>
[Serializable, NetSerializable]
public struct HealthAnalyzerUiState
{
    public readonly NetEntity? TargetEntity;
    public float Temperature;
    public float BloodLevel;
    public bool? ScanMode;
    public bool? Bleeding;
    public bool? Unrevivable;
    public Dictionary<TargetBodyPart, WoundableSeverity>? Body; // backmen: surgery
    public NetEntity? Part; // backmen: surgery
    public Dictionary<string, float>? PainCauses; // backmen: pain
    public float? TotalPain; // backmen: pain
    public bool? PainImmune; // backmen: pain
    // start-backmen: analyzer-satiation
    public float HungerLevel;
    public float ThirstLevel;
    public HungerThreshold? HungerAlert;
    public ThirstThreshold? ThirstAlert;
    // end-backmen: analyzer-satiation
    // start-backmen: organ-damage-alerts
    public List<HealthAnalyzerOrganAlert>? OrganAlerts;
    // end-backmen: organ-damage-alerts
    // start-backmen: bone-damage-alerts
    public List<HealthAnalyzerBoneAlert>? BoneAlerts;
    // end-backmen: bone-damage-alerts
    // start-backmen: analyzer-authoritative-damage
    public HealthAnalyzerDamageDisplay? Damage;
    // end-backmen: analyzer-authoritative-damage
    // start-backmen: analyzer-body-organs
    public List<HealthAnalyzerBodyOrgan>? Organs;
    // end-backmen: analyzer-body-organs

    public HealthAnalyzerUiState(NetEntity? targetEntity, float temperature, float bloodLevel, bool? scanMode, bool? bleeding, bool? unrevivable, Dictionary<TargetBodyPart, WoundableSeverity>? body, NetEntity? part = null, Dictionary<string, float>? painCauses = null, float? totalPain = null, bool? painImmune = null, float hungerLevel = float.NaN, float thirstLevel = float.NaN, HungerThreshold? hungerAlert = null, ThirstThreshold? thirstAlert = null, List<HealthAnalyzerOrganAlert>? organAlerts = null, HealthAnalyzerDamageDisplay? damage = null, List<HealthAnalyzerBoneAlert>? boneAlerts = null, List<HealthAnalyzerBodyOrgan>? organs = null) // backmen: bone-damage-alerts, analyzer-body-organs
    {
        TargetEntity = targetEntity;
        Temperature = temperature;
        BloodLevel = bloodLevel;
        ScanMode = scanMode;
        Bleeding = bleeding;
        Unrevivable = unrevivable;
        Body = body; // backmen: surgery
        Part = part; // backmen: surgery
        PainCauses = painCauses; // backmen: pain
        TotalPain = totalPain; // backmen: pain
        PainImmune = painImmune; // backmen: pain
        // start-backmen: analyzer-satiation
        HungerLevel = hungerLevel;
        ThirstLevel = thirstLevel;
        HungerAlert = hungerAlert;
        ThirstAlert = thirstAlert;
        // end-backmen: analyzer-satiation
        // start-backmen: organ-damage-alerts
        OrganAlerts = organAlerts;
        // end-backmen: organ-damage-alerts
        Damage = damage; // backmen: analyzer-authoritative-damage
        BoneAlerts = boneAlerts; // backmen: bone-damage-alerts
        Organs = organs; // backmen: analyzer-body-organs
    }
}

[Serializable, NetSerializable]
public sealed class HealthAnalyzerPartMessage(NetEntity? owner, TargetBodyPart? bodyPart, NetEntity? part = null) : BoundUserInterfaceMessage // backmen: analyzer-body-organs
{
    public readonly NetEntity? Owner = owner;
    public readonly TargetBodyPart? BodyPart = bodyPart;
    // start-backmen: analyzer-body-organs
    public readonly NetEntity? Part = part;
    // end-backmen: analyzer-body-organs
}
