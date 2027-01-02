using Content.Shared.Backmen.Medical;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Backmen.Surgery.Wounds;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body.Part; // backmen: analyzer-body-organs
using Content.Shared.Nutrition.Components;
using Robust.Shared.Serialization;

namespace Content.Shared.MedicalScanner;

// start-backmen: analyzer-readability
/// <summary>
/// Pain bands shown by the health analyzer. The thresholds mirror the nerve-system
/// reflex thresholds so the analyzer reports pain shock once it actually begins.
/// </summary>
public enum HealthAnalyzerPainStage
{
    None,
    Pain,
    Agony,
    PainShock,
    Extreme,
}

/// <summary>
/// Thresholds for the health analyzer pain scale. Keep in sync with
/// <c>NerveSystemComponent.PainThresholds</c> (PainGrunt 2.5, Agony 35,
/// PainShock 80, PainShockAndAgony 120).
/// </summary>
public static class HealthAnalyzerPainScale
{
    public const float PainThreshold = 2.5f;
    public const float PainFlinchThreshold = 10f;
    public const float AgonyThreshold = 35f;
    public const float PainShockThreshold = 80f;
    public const float ExtremePainThreshold = 120f;
    public const float DefaultMaxPain = 250f;

    public static HealthAnalyzerPainStage GetStage(float pain)
    {
        if (pain >= ExtremePainThreshold)
            return HealthAnalyzerPainStage.Extreme;

        if (pain >= PainShockThreshold)
            return HealthAnalyzerPainStage.PainShock;

        if (pain >= AgonyThreshold)
            return HealthAnalyzerPainStage.Agony;

        if (pain >= PainThreshold)
            return HealthAnalyzerPainStage.Pain;

        return HealthAnalyzerPainStage.None;
    }
}
// end-backmen: analyzer-readability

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

    /// <summary>
    /// Consciousness points currently lost to blood loss. Blood loss is a
    /// consciousness modifier rather than Airloss damage, so it is reported here
    /// instead of in <see cref="Groups"/> or <see cref="Types"/>.
    /// </summary>
    public float BloodlossConsciousness;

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
    public bool ArteryInjured;
    public bool VeinInjured;
    public bool Tourniqueted;

    public HealthAnalyzerBodyOrgan()
    {
    }

    public HealthAnalyzerBodyOrgan(NetEntity entity, string category, BodyPartType partType,
        BodyPartSymmetry symmetry, WoundableSeverity severity,
        bool arteryInjured = false, bool veinInjured = false, bool tourniqueted = false)
    {
        Entity = entity;
        Category = category;
        PartType = partType;
        Symmetry = symmetry;
        Severity = severity;
        ArteryInjured = arteryInjured;
        VeinInjured = veinInjured;
        Tourniqueted = tourniqueted;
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
    public float SystolicPressure => State.SystolicPressure;
    public float DiastolicPressure => State.DiastolicPressure;
    public float PulseRate => State.PulseRate;
    public float Perfusion => State.Perfusion;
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
    public float SystolicPressure;
    public float DiastolicPressure;
    public float PulseRate;
    public float Perfusion;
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

    public HealthAnalyzerUiState(NetEntity? targetEntity, float temperature, float bloodLevel, bool? scanMode, bool? bleeding, bool? unrevivable, Dictionary<TargetBodyPart, WoundableSeverity>? body, NetEntity? part = null, Dictionary<string, float>? painCauses = null, float? totalPain = null, bool? painImmune = null, float hungerLevel = float.NaN, float thirstLevel = float.NaN, HungerThreshold? hungerAlert = null, ThirstThreshold? thirstAlert = null, List<HealthAnalyzerOrganAlert>? organAlerts = null, HealthAnalyzerDamageDisplay? damage = null, List<HealthAnalyzerBoneAlert>? boneAlerts = null, List<HealthAnalyzerBodyOrgan>? organs = null, float systolicPressure = float.NaN, float diastolicPressure = float.NaN, float pulseRate = float.NaN, float perfusion = float.NaN) // backmen: bone-damage-alerts, analyzer-body-organs
    {
        TargetEntity = targetEntity;
        Temperature = temperature;
        BloodLevel = bloodLevel;
        SystolicPressure = systolicPressure;
        DiastolicPressure = diastolicPressure;
        PulseRate = pulseRate;
        Perfusion = perfusion;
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
