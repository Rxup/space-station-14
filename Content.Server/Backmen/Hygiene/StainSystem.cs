using System.Linq;
using Content.Server.Backmen.Disease;
using Content.Server.Backmen.Virology;
using Content.Server.Chemistry.TileReactions;
using Content.Server.Forensics;
using Content.Shared.Backmen.Disease;
using Content.Shared.Backmen.Virology;
using Content.Shared.Backmen.FootPrint;
using Content.Shared.Backmen.Hygiene;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Clothing.Components;
using Content.Shared.Forensics;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Backmen.Hygiene;

/// <summary>
/// Tracks and visually represents reagents and grime on items, clothing and mobs.
/// </summary>
public sealed partial class StainSystem : SharedStainSystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedItemSystem _itemSystem = default!;
    [Dependency] private EntityQuery<StainableComponent> _stainQuery = default!;
    [Dependency] private EntityQuery<ItemComponent> _itemQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobQuery = default!;
    [Dependency] private EntityQuery<InventoryComponent> _inventoryQuery = default!;
    [Dependency] private EntityQuery<ClothingComponent> _clothingQuery = default!;
    [Dependency] private EntityQuery<ForensicsComponent> _forensicsQuery = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private DiseaseSystem _diseases = default!;
    [Dependency] private VirusSystem _virusSystem = default!;
    [Dependency] private IRobustRandom _random = default!;

    private const float MinIntensity = 0.01f;
    private const float TouchStainFraction = 0.5f;
    private const float ResidueShare = 0.85f;
    private const float TouchWashPerUnit = 0.1f;
    public const float ContactPathogenInfectionChance = 0.25f;

    private static readonly FixedPoint2 TouchStainMax = FixedPoint2.New(10f);
    private static readonly FixedPoint2 BodyCapacity = FixedPoint2.New(35f);

    private static readonly HashSet<ProtoId<ReagentPrototype>> BloodReagents = new()
    {
        "Blood", "InsectBlood", "CopperBlood", "AmmoniaBlood",
        "SulfurBlood", "ZombieBlood", "SyntheticBlood", "InactiveBlood",
    };

    private static readonly (string Slot, float Weight)[] BodyLayers =
    {
        ("outerClothing", 1f), ("jumpsuit", 0.85f), ("back", 0.9f), ("belt", 0.9f), ("neck", 0.9f),
        ("suitstorage", 0.8f), ("gloves", 0.6f), ("shoes", 0.35f),
    };

    private static readonly (string Slot, float Weight)[] HandLayers =
    {
        ("gloves", 1f), ("outerClothing", 0.25f), ("jumpsuit", 0.2f),
    };

    private static readonly (string Slot, float Weight)[] FeetLayers =
    {
        ("shoes", 1f), ("jumpsuit", 0.25f), ("outerClothing", 0.15f),
    };

    private static readonly (string Slot, float Weight)[] HeadLayers =
    {
        ("head", 1f), ("mask", 1f), ("eyes", 0.8f), ("neck", 0.4f),
    };

    private static readonly string[] BodyCover = { "outerClothing", "jumpsuit" };
    private static readonly string[] HandCover = { "gloves" };
    private static readonly string[] FeetCover = { "shoes" };
    private static readonly string[] HeadCover = { "head", "mask" };
    private static readonly string[] HandSlots = { "gloves" };
    private static readonly string[] FaceSlots = { "head", "mask", "eyes" };
    private const float CoveredSkinWeight = 0.35f;

    private readonly HashSet<EntityUid> _nearby = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ReagentTouchedEvent>(OnReagentTouched);
        SubscribeLocalEvent<ForensicsCleanedEvent>(OnForensicsCleaned);
        SubscribeLocalEvent<StainableComponent, ContactInteractionEvent>(OnStainContact);
    }

    public bool Stains(ReagentPrototype reagent)
    {
        return reagent.EvaporationSpeed <= FixedPoint2.Zero && !Cleans(reagent);
    }

    public bool Cleans(ReagentPrototype reagent)
    {
        foreach (var reaction in reagent.TileReactions)
        {
            if (reaction is CleanTileReaction)
                return true;
        }

        return false;
    }

    public bool CanHoldStain(EntityUid uid)
    {
        return _itemQuery.HasComp(uid) || _mobQuery.HasComp(uid);
    }

    public bool Stain(EntityUid target, Solution source, FixedPoint2 amount, EntityUid? pathogenSource = null)
    {
        if (amount <= FixedPoint2.Zero || source.Volume <= FixedPoint2.Zero || !CanHoldStain(target))
            return false;

        var staining = new Solution();
        var hasStaining = false;
        foreach (var (reagent, quantity) in source.Contents)
        {
            if (_proto.TryIndex<ReagentPrototype>(reagent.Prototype, out var proto) && Stains(proto))
            {
                staining.AddReagent(reagent, quantity);
                hasStaining = true;
            }
        }

        if (!hasStaining)
            return false;

        staining.ScaleTo(amount);

        if (!_stainQuery.TryComp(target, out var comp))
        {
            comp = AddComp<StainableComponent>(target);
            comp.MaxVolume = Capacity(target);
        }

        if (!_mobQuery.HasComp(target))
            AddDna((target, comp), staining);

        comp.Reagents.AddSolution(staining, _proto);
        if (comp.Reagents.Volume > comp.MaxVolume)
            comp.Reagents.ScaleTo(comp.MaxVolume);

        AddPathogens((target, comp), pathogenSource);
        AddViruses((target, comp), staining);
        AddSourceViruses((target, comp), pathogenSource);
        UpdateAppearance((target, comp));
        return true;
    }

    private FixedPoint2 Capacity(EntityUid uid)
    {
        if (_mobQuery.HasComp(uid) || _clothingQuery.HasComp(uid) || !_itemQuery.TryComp(uid, out var item))
            return BodyCapacity;

        return _itemSystem.GetItemSizeWeight((uid, item)) switch
        {
            <= 1 => FixedPoint2.New(4f),
            <= 2 => FixedPoint2.New(7f),
            <= 4 => FixedPoint2.New(12f),
            <= 8 => FixedPoint2.New(18f),
            <= 16 => FixedPoint2.New(25f),
            _ => FixedPoint2.New(30f),
        };
    }

    public void StainMob(
        EntityUid mob,
        Solution source,
        FixedPoint2 amount,
        StainRegion region,
        EntityUid? pathogenSource = null)
    {
        if (amount <= FixedPoint2.Zero || source.Volume <= FixedPoint2.Zero)
            return;

        var (layers, cover) = Layers(region);
        foreach (var (slot, weight) in layers)
        {
            if (_inventory.TryGetSlotEntity(mob, slot, out var worn))
                Stain(worn.Value, source, amount * weight, pathogenSource);
        }

        var covered = false;
        foreach (var slot in cover)
            covered |= _inventory.TryGetSlotEntity(mob, slot, out _);

        Stain(mob, source, covered ? amount * CoveredSkinWeight : amount, pathogenSource);
    }

    public void StainAt(
        EntityCoordinates coordinates,
        float radius,
        Solution source,
        FixedPoint2 amount,
        EntityUid? exclude,
        EntityUid? pathogenSource = null)
    {
        _nearby.Clear();
        _lookup.GetEntitiesInRange(coordinates, radius, _nearby, LookupFlags.Dynamic | LookupFlags.Sundries);
        foreach (var uid in _nearby)
        {
            if (uid == exclude)
                continue;

            if (_inventoryQuery.HasComp(uid))
                StainMob(uid, source, amount, StainRegion.Body, pathogenSource);
            else
                Stain(uid, source, amount, pathogenSource);
        }
    }

    public FixedPoint2 Wash(EntityUid target, float fraction)
    {
        WashFootPrints(target, fraction);

        if (!_stainQuery.TryComp(target, out var comp))
            return FixedPoint2.Zero;

        if (fraction >= 1f)
        {
            comp.Pathogens.Clear();
            comp.Viruses.Clear();
        }

        if (comp.Reagents.Volume <= FixedPoint2.Zero)
            return FixedPoint2.Zero;

        var before = comp.Reagents.Volume;
        var bloodBefore = BloodVolume(comp.Reagents);
        if (fraction >= 1f)
            comp.Reagents.RemoveAllSolution();
        else
            comp.Reagents.ScaleSolution(1f - Math.Clamp(fraction, 0f, 1f));

        if (comp.Reagents.Volume < FixedPoint2.New(0.05f))
        {
            comp.Reagents.RemoveAllSolution();
            comp.Pathogens.Clear();
            comp.Viruses.Clear();
        }

        var bloodRemoved = bloodBefore - BloodVolume(comp.Reagents);
        if (bloodRemoved > FixedPoint2.Zero)
            comp.ResidueVolume = FixedPoint2.Min(comp.MaxVolume, comp.ResidueVolume + bloodRemoved * ResidueShare);

        UpdateAppearance((target, comp));
        return before - comp.Reagents.Volume;
    }

    private void WashFootPrints(EntityUid target, float fraction)
    {
        if (fraction <= 0f || !TryComp<FootPrintsComponent>(target, out var prints))
            return;

        var remaining = 1f - Math.Clamp(fraction, 0f, 1f);
        var alpha = prints.PrintsColor.A * remaining;
        if (alpha < prints.MinVisibleAlpha)
        {
            prints.Clear();
            return;
        }

        prints.PrintsColor = prints.PrintsColor.WithAlpha(alpha);
        prints.ColorQuantity *= remaining;
        prints.ReagentToTransfer?.ScaleSolution(remaining);
    }

    public void CleanResidue(EntityUid target, float fraction)
    {
        if (!_stainQuery.TryComp(target, out var comp) || comp.ResidueVolume <= FixedPoint2.Zero)
            return;

        comp.ResidueVolume *= 1f - Math.Clamp(fraction, 0f, 1f);
        if (comp.ResidueVolume < FixedPoint2.New(0.05f))
        {
            comp.ResidueVolume = FixedPoint2.Zero;
            comp.ResidueDna.Clear();
        }

        UpdateAppearance((target, comp));
    }

    public void Scrub(EntityUid target)
    {
        Wash(target, 1f);
        CleanResidue(target, 1f);
    }

    private void OnForensicsCleaned(ref ForensicsCleanedEvent args)
    {
        if (!TerminatingOrDeleted(args.Target))
            Scrub(args.Target);
    }

    public void CleanForensics(EntityUid target, bool fingerprints, bool fibers, bool dna, bool residues)
    {
        if (!_forensicsQuery.TryComp(target, out var forensics))
            return;

        if (fingerprints)
            forensics.Fingerprints.Clear();
        if (fibers)
            forensics.Fibers.Clear();
        if (dna && forensics.CanDnaBeCleaned)
            forensics.DNAs.Clear();
        if (residues)
            forensics.Residues.Clear();

    }

    private void AddDna(Entity<StainableComponent> target, Solution staining)
    {
        ForensicsComponent? forensics = null;
        foreach (var (reagent, _) in staining.Contents)
        {
            if (reagent.Data is not { } data)
                continue;

            foreach (var entry in data)
            {
                if (entry is not DnaData dna || string.IsNullOrEmpty(dna.DNA))
                    continue;

                if (IsBloodReagent(reagent.Prototype))
                    target.Comp.ResidueDna.Add(dna.DNA);

                forensics ??= EnsureComp<ForensicsComponent>(target);
                forensics.DNAs.Add(dna.DNA);
            }
        }

    }

    public bool IsBloodReagent(ProtoId<ReagentPrototype> prototype)
    {
        return BloodReagents.Contains(prototype);
    }

    private FixedPoint2 BloodVolume(Solution solution)
    {
        var total = FixedPoint2.Zero;
        foreach (var (reagent, quantity) in solution.Contents)
        {
            if (IsBloodReagent(reagent.Prototype))
                total += quantity;
        }

        return total;
    }

    public void WashMob(EntityUid mob, float fraction, bool held)
    {
        WashMob(mob, fraction, fraction, held ? fraction : 0f);
    }

    public void WashMob(EntityUid mob, float skinFraction, float wornFraction, float heldFraction)
    {
        Wash(mob, skinFraction);
        CleanResidue(mob, skinFraction);

        var slots = _inventory.GetSlotEnumerator(mob);
        while (slots.NextItem(out var worn, out _))
        {
            Wash(worn, wornFraction);
            CleanResidue(worn, wornFraction);
        }

        if (heldFraction <= 0f)
            return;

        foreach (var item in _hands.EnumerateHeld(mob))
        {
            Wash(item, heldFraction);
            CleanResidue(item, heldFraction);
        }
    }

    public void WashHands(EntityUid mob, float fraction)
    {
        foreach (var slot in HandSlots)
        {
            if (!_inventory.TryGetSlotEntity(mob, slot, out var worn))
                continue;

            Wash(worn.Value, fraction);
            CleanResidue(worn.Value, fraction);
            CleanForensics(worn.Value, false, false, false, true);
        }

        Wash(mob, fraction * 0.5f);
        CleanResidue(mob, fraction * 0.5f);
        CleanForensics(mob, false, false, false, true);
    }

    public void WashFace(EntityUid mob, float fraction)
    {
        foreach (var slot in FaceSlots)
        {
            if (_inventory.TryGetSlotEntity(mob, slot, out var worn))
            {
                Wash(worn.Value, fraction);
                CleanResidue(worn.Value, fraction);
            }
        }

        Wash(mob, fraction * 0.35f);
        CleanResidue(mob, fraction * 0.35f);
    }

    public bool IsStained(EntityUid uid)
    {
        return _stainQuery.TryComp(uid, out var comp) && comp.Intensity > MinIntensity;
    }

    public bool HasBlood(EntityUid uid)
    {
        if (!_stainQuery.TryComp(uid, out var comp))
            return false;

        foreach (var (reagent, _) in comp.Reagents.Contents)
        {
            if (IsBloodReagent(reagent.Prototype))
                return true;
        }

        return false;
    }

    public bool HasPathogens(EntityUid uid)
    {
        return _stainQuery.TryComp(uid, out var comp)
            && (comp.Pathogens.Count > 0 || comp.Viruses.Count > 0);
    }

    public bool HasPathogen(EntityUid uid, ProtoId<DiseasePrototype> disease)
    {
        return _stainQuery.TryComp(uid, out var comp)
            && (comp.Pathogens.Contains(disease)
                || comp.Viruses.Any(virus => virus.LegacyDisease == disease));
    }

    private void AddPathogens(Entity<StainableComponent> target, EntityUid? source)
    {
        if (source is not { } sourceUid
            || !_diseases.Enabled
            || TerminatingOrDeleted(sourceUid)
            || !TryComp<DiseaseCarrierComponent>(sourceUid, out var carrier))
            return;

        foreach (var disease in carrier.Diseases)
        {
            if (disease.Infectious)
                target.Comp.Pathogens.Add(disease.ID);
        }
    }

    private static void AddViruses(Entity<StainableComponent> target, Solution source)
    {
        foreach (var quantity in source.Contents)
        {
            if (quantity.Reagent.Data is not { } data)
                continue;

            foreach (var dataEntry in data)
            {
                if (dataEntry is not VirusData virus)
                    continue;

                var genome = virus.Genome.Clone();
                var id = genome.GetGenomeId();
                if (id == "EMPTY"
                    || target.Comp.Viruses.Any(existing => existing.GetGenomeId() == id))
                    continue;

                target.Comp.Viruses.Add(genome);
            }
        }
    }

    private void AddSourceViruses(Entity<StainableComponent> target, EntityUid? source)
    {
        if (source is not { } sourceUid
            || !_diseases.Enabled
            || TerminatingOrDeleted(sourceUid)
            || !TryComp<DiseaseCarrierComponent>(sourceUid, out var carrier))
            return;

        foreach (var virus in carrier.Viruses)
        {
            var genome = virus.Genome.Clone();
            var id = genome.GetGenomeId();
            if (id == "EMPTY"
                || target.Comp.Viruses.Any(existing => existing.GetGenomeId() == id))
                continue;

            target.Comp.Viruses.Add(genome);
        }
    }

    private void OnStainContact(Entity<StainableComponent> ent, ref ContactInteractionEvent args)
    {
        if (!_diseases.Enabled
            || TerminatingOrDeleted(args.Other)
            || !TryComp<DiseaseCarrierComponent>(args.Other, out var carrier))
            return;

        if (ent.Comp.Pathogens.Count > 0)
        {
            var disease = _random.Pick(ent.Comp.Pathogens);
            _diseases.TryInfect((args.Other, carrier), disease, ContactPathogenInfectionChance);
        }

        if (ent.Comp.Viruses.Count > 0)
        {
            var virus = _random.Pick(ent.Comp.Viruses);
            _virusSystem.TryInfect((args.Other, carrier), virus, ContactPathogenInfectionChance);
        }
    }

    public bool WashEntity(EntityUid uid, float skinFraction, float wornFraction, float heldFraction)
    {
        if (_inventoryQuery.HasComp(uid))
        {
            CleanForensics(uid, false, false, false, true);
            WashMob(uid, skinFraction, wornFraction, heldFraction);
            return true;
        }

        if (_mobQuery.HasComp(uid))
        {
            Wash(uid, skinFraction);
            CleanResidue(uid, skinFraction);
            return true;
        }

        if (_itemQuery.HasComp(uid))
        {
            Wash(uid, heldFraction);
            CleanResidue(uid, heldFraction);
            return true;
        }

        return false;
    }

    private void OnReagentTouched(ref ReagentTouchedEvent args)
    {
        if (args.Solution.Volume <= FixedPoint2.Zero || TerminatingOrDeleted(args.Target))
            return;

        var stain = FixedPoint2.Zero;
        var clean = FixedPoint2.Zero;
        foreach (var (reagent, quantity) in args.Solution.Contents)
        {
            if (!_proto.TryIndex<ReagentPrototype>(reagent.Prototype, out var proto))
                continue;

            if (Stains(proto))
                stain += quantity;
            else
                clean += quantity;
        }

        if (clean > FixedPoint2.Zero)
        {
            var fraction = Math.Clamp(clean.Float() * TouchWashPerUnit, 0f, 1f);
            if (_inventoryQuery.HasComp(args.Target))
            {
                WashMob(args.Target, fraction, false);
            }
            else
            {
                Wash(args.Target, fraction);
                CleanResidue(args.Target, fraction);
            }
        }

        if (stain <= FixedPoint2.Zero)
            return;

        var amount = FixedPoint2.Min(stain * TouchStainFraction, TouchStainMax);
        if (_inventoryQuery.HasComp(args.Target))
            StainMob(args.Target, args.Solution, amount, StainRegion.Body);
        else
            Stain(args.Target, args.Solution, amount);
    }

    private void UpdateAppearance(Entity<StainableComponent> ent)
    {
        var comp = ent.Comp;
        var max = comp.MaxVolume > FixedPoint2.Zero ? comp.MaxVolume.Float() : 1f;
        var intensity = Math.Clamp(comp.Reagents.Volume.Float() / max, 0f, 1f);
        var blood = Math.Clamp(BloodVolume(comp.Reagents).Float() / max, 0f, 1f);
        var residue = Math.Clamp(comp.ResidueVolume.Float() / max, 0f, 1f);
        var color = comp.Reagents.Volume > FixedPoint2.Zero
            ? comp.Reagents.GetColor(_proto).WithAlpha(1f)
            : Color.Transparent;

        if (MathF.Abs(intensity - comp.Intensity) < 0.005f
            && MathF.Abs(blood - comp.Blood) < 0.005f
            && MathF.Abs(residue - comp.Residue) < 0.005f
            && color == comp.Color)
            return;

        comp.Intensity = intensity;
        comp.Blood = blood;
        comp.Residue = residue;
        comp.Color = color;
        Dirty(ent);
    }

    private static ((string Slot, float Weight)[] Layers, string[] Cover) Layers(StainRegion region)
    {
        return region switch
        {
            StainRegion.Hands => (HandLayers, HandCover),
            StainRegion.Feet => (FeetLayers, FeetCover),
            StainRegion.Head => (HeadLayers, HeadCover),
            _ => (BodyLayers, BodyCover),
        };
    }
}
