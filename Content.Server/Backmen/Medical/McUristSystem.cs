using System.Collections.Generic;
using System.Linq;
using Content.Shared.Backmen.Body.OrganRelations;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Backmen.Surgery.Traumas.Systems;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Body;
using Content.Shared.Body.Events;
using Content.Shared.Body.Part;
using Content.Shared.FixedPoint;
using Robust.Shared.Random;

namespace Content.Server.Backmen.Medical;

/// <summary>
/// Gives McUrist a random set of limb wounds and organ damage on spawn.
/// The total wound severity stays below the human death threshold of 200.
/// </summary>
public sealed partial class McUristSystem : EntitySystem
{
    private const int MinTotalDamage = 60;
    private const int MaxTotalDamage = 110;
    private const float MaxLimbDamageRatio = 0.75f;
    private const int MinDamagedLimbs = 4;
    private const string OrganDamageId = "McUristRandomDamage";

    private static readonly (BodyPartType Part, BodyPartSymmetry Symmetry)[] LimbParts =
    [
        (BodyPartType.Arm, BodyPartSymmetry.Left),
        (BodyPartType.Arm, BodyPartSymmetry.Right),
        (BodyPartType.Hand, BodyPartSymmetry.Left),
        (BodyPartType.Hand, BodyPartSymmetry.Right),
        (BodyPartType.Leg, BodyPartSymmetry.Left),
        (BodyPartType.Leg, BodyPartSymmetry.Right),
        (BodyPartType.Foot, BodyPartSymmetry.Left),
        (BodyPartType.Foot, BodyPartSymmetry.Right),
    ];

    private static readonly string[] LimbWoundTypes = ["Blunt", "Slash", "Piercing", "Heat"];

    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private BkmBodySharedSystem _body = default!;
    [Dependency] private WoundSystem _wounds = default!;
    [Dependency] private TraumaSystem _trauma = default!;

    private readonly HashSet<EntityUid> _spawning = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<McUristComponent, InitialBodySpawnedEvent>(OnInitialBodySpawned,
            after: [typeof(OrganRelationInitializerSystem), typeof(BkmBodySharedSystem)]);
        SubscribeLocalEvent<WoundableComponent, BeforeTraumaInducedEvent>(OnBeforeTraumaInduced);
    }

    private void OnInitialBodySpawned(EntityUid uid, McUristComponent component, InitialBodySpawnedEvent args)
    {
        _spawning.Add(uid);
        try
        {
            ApplyRandomInjuries(uid);
        }
        finally
        {
            _spawning.Remove(uid);
        }

        RemCompDeferred<McUristComponent>(uid);
    }

    private void OnBeforeTraumaInduced(Entity<WoundableComponent> ent, ref BeforeTraumaInducedEvent args)
    {
        if (!_body.TryGetWoundableBodyPartInfo(ent, out var body, out _, out _)
            || !_spawning.Contains(body))
        {
            return;
        }

        // Keep McUrist's predefined random wounds from rolling extra bone/organ/nerve traumas.
        // Those rolls can push the total pain over the lethal threshold on spawn.
        args.Cancelled = true;
    }

    private void ApplyRandomInjuries(EntityUid uid)
    {
        var limbs = GetLimbTargets(uid);
        if (limbs.Count == 0)
            return;

        _random.Shuffle(limbs);

        var targetDamage = _random.Next(MinTotalDamage, MaxTotalDamage + 1);
        var selectedLimbs = new List<(EntityUid Target, float Cap)>();
        var capacity = 0f;

        foreach (var limb in limbs)
        {
            selectedLimbs.Add(limb);
            capacity += limb.Cap * MaxLimbDamageRatio;

            if (selectedLimbs.Count >= MinDamagedLimbs && capacity >= targetDamage)
                break;
        }

        var selectedCapacity = selectedLimbs.Sum(limb => limb.Cap);
        if (selectedCapacity <= 0f)
            return;

        foreach (var limb in selectedLimbs)
        {
            var severity = targetDamage * limb.Cap / selectedCapacity;
            var woundType = LimbWoundTypes[_random.Next(LimbWoundTypes.Length)];
            _wounds.TryInduceWound(limb.Target, woundType, FixedPoint2.New(severity), out _);
        }

        DamageRandomOrgans(uid);
    }

    private List<(EntityUid Target, float Cap)> GetLimbTargets(EntityUid uid)
    {
        var result = new List<(EntityUid Target, float Cap)>();

        foreach (var (part, symmetry) in LimbParts)
        {
            if (!_body.TryGetWoundableTargetByType(uid, part, symmetry, out var target))
                continue;

            if (!TryComp<WoundableComponent>(target, out var woundable))
                continue;

            var cap = woundable.IntegrityCap.Float();
            if (cap > 0f)
                result.Add((target, cap));
        }

        return result;
    }

    private void DamageRandomOrgans(EntityUid uid)
    {
        if (!_body.TryGetWoundableTargetByType(uid, BodyPartType.Chest, null, out var chest))
            return;

        var organs = _body.GetOrgansForWoundable(chest).ToList();
        if (organs.Count == 0)
            return;

        _random.Shuffle(organs);
        var organsToDamage = Math.Min(_random.Next(1, 4), organs.Count);

        for (var i = 0; i < organsToDamage; i++)
        {
            var (organUid, organComp) = organs[i];
            var severity = FixedPoint2.New(_random.Next(2, 8));
            _trauma.TryAddOrganDamageModifier(
                organUid,
                severity,
                uid,
                OrganDamageId,
                organComp);
        }
    }
}
