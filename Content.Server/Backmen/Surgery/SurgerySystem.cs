using Content.Server.Backmen.Body.Systems;
using Content.Server.Chat.Systems;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Server.Popups;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Medical.Surgery.Conditions;
using Content.Shared.Medical.Surgery.Effects.Step;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Server.Atmos.Rotting;
using Content.Shared.Prototypes;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using System.Linq;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Backmen.Surgery;
using Content.Shared.Backmen.Surgery.Steps;
using Content.Shared.Backmen.Surgery.Steps.Parts;
using Content.Server.Backmen.Nutrition;
using Content.Server.Backmen.Surgery.Pain.Systems;
using Content.Shared.Backmen.Medical;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Backmen.Surgery.Traumas.Systems;
using Content.Shared.Backmen.Nutrition;
using Content.Shared.Backmen.Surgery.Consciousness.Systems;
using Content.Shared.Backmen.Surgery.Pain;
using Content.Shared.Nutrition.Components;
using Content.Shared.Medical.Surgery.Steps;
using Content.Shared.Backmen.Surgery.Effects.Step;
using Content.Shared.Backmen.Surgery.Tools;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage.Systems;
using Content.Shared.Verbs;
using Content.Shared.Storage;
using Content.Server.Tools.Innate;

namespace Content.Server.Backmen.Surgery;

public sealed partial class SurgerySystem : SharedSurgerySystem
{
    [Dependency] private BkmBodySystem _body = default!;
    [Dependency] private BodySystem _organBody = default!;
    [Dependency] private SharedTargetingSystem _targeting = default!;

    private static readonly EntProtoId SurgeryGraftArachneAbdomen = "SurgeryGraftArachneAbdomen";
    private static readonly EntProtoId SurgeryGraftArachneFront = "SurgeryGraftArachneFront";
    private static readonly EntProtoId SurgeryGraftSpiderLegLeft = "SurgeryGraftSpiderLegLeft";
    private static readonly EntProtoId SurgeryGraftSpiderLegRight = "SurgeryGraftSpiderLegRight";
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WoundSystem _wounds = default!;
    [Dependency] private ConsciousnessSystem _consciousness = default!;
    [Dependency] private ServerPainSystem _pain = default!;
    [Dependency] private RottingSystem _rot = default!;
    [Dependency] private BlindableSystem _blindableSystem = default!;
    [Dependency] private TraumaSystem _organTrauma = default!;

    private readonly List<EntProtoId> _surgeries = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SurgeryToolComponent, GetVerbsEvent<UtilityVerb>>(OnUtilityVerb);
        SubscribeLocalEvent<SurgeryRelieveStarvingPainEffectComponent, SurgeryStepEvent>(OnRelieveStarvingPainStep);
        SubscribeLocalEvent<SurgeryRelieveStarvingPainEffectComponent, SurgeryStepCompleteCheckEvent>(OnRelieveStarvingPainCheck);
        SubscribeLocalEvent<SurgeryTargetComponent, SurgeryStepDamageEvent>(OnSurgeryStepDamage);
        // You might be wondering "why aren't we using StepEvent for these two?" reason being that StepEvent fires off regardless of success on the previous functions
        // so this would heal entities even if you had a used or incorrect organ.
        SubscribeLocalEvent<SurgeryDamageChangeEffectComponent, SurgeryStepDamageChangeEvent>(OnSurgeryDamageChange);
        SubscribeLocalEvent<SurgeryOrganDamageEffectComponent, SurgeryStepDamageChangeEvent>(OnSurgeryOrganDamageChange);
        SubscribeLocalEvent<SurgerySpecialDamageChangeEffectComponent, SurgeryStepDamageChangeEvent>(OnSurgerySpecialDamageChange);
        SubscribeLocalEvent<SurgeryStepEmoteEffectComponent, SurgeryStepEvent>(OnStepScreamComplete);
        SubscribeLocalEvent<SurgeryStepSpawnEffectComponent, SurgeryStepEvent>(OnStepSpawnComplete);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        LoadPrototypes();
    }

    protected override void RefreshUI(EntityUid body)
    {
        var surgeries = new Dictionary<NetEntity, List<EntProtoId>>();
        var missingParts = new Dictionary<string, SurgeryMissingPartChoice>();
        var bothHumanLegsMissing = IsBothHumanLegsMissing(body);
        var hasArachneOrgan = _body.BodyHasArachneOrgan(body);

        foreach (var surgery in _surgeries)
        {
            if (GetSingleton(surgery) is not { } surgeryEnt)
                continue;

            var arachneGraft = HasComp<SurgeryOrganGraftAttachComponent>(surgeryEnt);

            foreach (var part in _targeting.GetSurgeryTargets(body))
            {
                if (arachneGraft)
                    continue;

                var ev = new SurgeryValidEvent(body, part);
                RaiseLocalEvent(surgeryEnt, ref ev);

                if (ev.Cancelled)
                    continue;

                surgeries.GetOrNew(GetNetEntity(part)).Add(surgery);
            }

            if (!TryComp<SurgeryPartRemovedConditionComponent>(surgeryEnt, out var removedComp)
                || !_body.BodyExpectsReattachPart(body, removedComp.Part, removedComp.Symmetry, removedComp.Connection)
                || _body.TryGetWoundableTargetByType(body, removedComp.Part, removedComp.Symmetry, out _))
                continue;

            if (hasArachneOrgan
                && SurgeryBodyPartMapping.TryGetCategory(removedComp.Part, removedComp.Symmetry, out var removedCategory)
                && SurgeryBodyPartMapping.IsHumanLegOrFootCategory(removedCategory))
                continue;

            if (!TryComp<SurgeryPartConditionComponent>(surgeryEnt, out var partCond)
                || !_body.TryGetWoundableTargetByType(body, partCond.Part, partCond.Symmetry, out var anchor))
                continue;

            var evMissing = new SurgeryValidEvent(body, anchor);
            RaiseLocalEvent(surgeryEnt, ref evMissing);

            if (evMissing.Cancelled)
                continue;

            var key = $"human:{removedComp.Part}:{removedComp.Symmetry}";
            if (!missingParts.TryGetValue(key, out var choice))
            {
                var partName = SharedTargetingSystem.FormatBodyPartType(removedComp.Part, removedComp.Symmetry);
                var label = Loc.GetString("surgery-ui-part-missing", ("part", partName));
                choice = new SurgeryMissingPartChoice(GetNetEntity(anchor), label, []);
                missingParts[key] = choice;
            }

            choice.Surgeries.Add(surgery);
        }

        AddArachneMissingPartRows(body, missingParts);

        var damagedOrgans = new List<HealthAnalyzerOrganAlert>();
        foreach (var (_, organ) in _body.GetBodyOrgans(body))
        {
            if (organ.Category is not { } category
                || SurgeryBodyPartMapping.IsExternalCategory(category)
                || organ.OrganSeverity == OrganSeverity.Normal && organ.OrganIntegrity >= organ.IntegrityCap)
                continue;

            damagedOrgans.Add(new HealthAnalyzerOrganAlert
            {
                Category = category,
                Severity = organ.OrganSeverity,
                IntegrityPercent = organ.IntegrityCap > 0
                    ? (float) (organ.OrganIntegrity / organ.IntegrityCap * 100)
                    : 0f,
                IsInternal = true,
            });
        }

        Log.Debug($"Setting UI state with {surgeries}, {body} and {SurgeryUIKey.Key}");
        _ui.SetUiState(body, SurgeryUIKey.Key, new SurgeryBuiState(surgeries, missingParts.Values.ToList(), damagedOrgans));
        /*
            Reason we do this is because when applying a BUI State, it rolls back the state on the entity temporarily,
            which just so happens to occur right as we're checking for step completion, so we end up with the UI
            not updating at all until you change tools or reopen the window. I love shitcode.
        */
        _ui.ServerSendUiMessage(body, SurgeryUIKey.Key, new SurgeryBuiRefreshMessage());
    }

    private void SetDamage(EntityUid body,
        DamageSpecifier damage,
        float partMultiplier,
        EntityUid user,
        EntityUid part)
    {
        if (!TryComp<BodyPartComponent>(part, out var partComp)
            && !TryComp<OrganComponent>(part, out _))
            return;

        if (TryComp<BodyPartComponent>(part, out partComp))
        {
            // kinda funky but still works
            if (damage.GetTotal() < 0)
            {
                foreach (var (type, amount) in damage.DamageDict.ToList())
                {
                    _wounds.TryHaltAllBleeding(part, force: true);
                    _wounds.TryHealWoundsOnWoundable(part, -amount, type, out _, ignoreMultipliers: true);
                }
            }
            else
            {
                _damageable.ChangeDamage(body,
                    damage,
                    true,
                    origin: user,
                    partMultiplier: partMultiplier,
                    targetPart: _body.GetTargetBodyPart(partComp));
            }

            return;
        }

        if (damage.GetTotal() < 0)
        {
            foreach (var (type, amount) in damage.DamageDict.ToList())
            {
                _wounds.TryHaltAllBleeding(part, force: true);
                _wounds.TryHealWoundsOnWoundable(part, -amount, type, out _, ignoreMultipliers: true);
            }
        }
        else
        {
            // Arachne graft organs are external woundables but intentionally have no legacy
            // TargetBodyPart slot. Send damage straight to the operated organ instead of
            // silently falling back to the chest.
            if (_targeting.GetTargetBodyPart(part) is { } targetPart)
            {
                _damageable.ChangeDamage(body,
                    damage,
                    true,
                    origin: user,
                    partMultiplier: partMultiplier,
                    targetPart: targetPart);
            }
            else
            {
                _damageable.ChangeDamage(part,
                    damage,
                    true,
                    origin: user,
                    partMultiplier: partMultiplier);
            }
        }
    }

    private void AttemptStartSurgery(Entity<SurgeryToolComponent> ent, EntityUid user, EntityUid target)
    {
        if (!IsLyingDown(target, user))
            return;

        if (TryComp<SurgeryTargetComponent>(user, out var userSurgery) && !userSurgery.CanOperate)
        {
            _popup.PopupEntity(Loc.GetString("surgery-error-cannot-operate"), user, user);
            return;
        }

        if (TryComp<SurgeryTargetComponent>(target, out var targetSurgery) && !targetSurgery.CanBeOperatedOn)
        {
            _popup.PopupEntity(Loc.GetString("surgery-error-cannot-be-operated-on"), user, user);
            return;
        }

        if (user == target && !_config.GetCVar(Shared.Backmen.CCVar.CCVars.CanOperateOnSelf))
        {
            _popup.PopupEntity(Loc.GetString("surgery-error-self-surgery"), user, user);
            return;
        }

        _ui.OpenUi(target, SurgeryUIKey.Key, user);
        RefreshUI(target);
    }

    private void OnUtilityVerb(Entity<SurgeryToolComponent> ent, ref GetVerbsEvent<UtilityVerb> args)
    {
        if (!args.CanInteract
            || !args.CanAccess
            || !HasComp<SurgeryTargetComponent>(args.Target)
            || TryComp<SurgeryTargetComponent>(args.User, out var userSurgery) && !userSurgery.CanOperate
            || TryComp<SurgeryTargetComponent>(args.Target, out var targetSurgery) && !targetSurgery.CanBeOperatedOn)
            return;

        var user = args.User;
        var target = args.Target;

        var verb = new UtilityVerb()
        {
            Act = () => AttemptStartSurgery(ent, user, target),
            Icon = new SpriteSpecifier.Rsi(new("/Textures/Objects/Specific/Medical/Surgery/scalpel.rsi/"), "scalpel"),
            Text = Loc.GetString("surgery-verb-text"),
            Message = Loc.GetString("surgery-verb-message"),
            DoContactInteraction = true
        };

        args.Verbs.Add(verb);
    }

    private void OnSurgeryStepDamage(Entity<SurgeryTargetComponent> ent, ref SurgeryStepDamageEvent args) =>
        SetDamage(args.Body, args.Damage, args.PartMultiplier, args.User, args.Part);

    private void OnSurgeryDamageChange(Entity<SurgeryDamageChangeEffectComponent> ent, ref SurgeryStepDamageChangeEvent args)
    {
        var damageChange = ent.Comp.Damage;
        if (HasComp<ForcedSleepingStatusEffectComponent>(args.Body))
            damageChange = damageChange * ent.Comp.SleepModifier;

        SetDamage(args.Body, damageChange, 0.5f, args.User, args.Part);
    }

    private void OnSurgeryOrganDamageChange(Entity<SurgeryOrganDamageEffectComponent> ent, ref SurgeryStepDamageChangeEvent args)
    {
        if (!_organBody.TryGetOrganByCategory(args.Body, ent.Comp.Category, out var organ))
            return;

        var amount = ent.Comp.Amount;
        if (amount > FixedPoint2.Zero)
        {
            if (!_organTrauma.TryAddOrganDamageModifier(organ.Owner, amount, ent.Owner,
                    ent.Comp.ModifierIdentifier, organ.Comp))
            {
                _organTrauma.TryChangeOrganDamageModifier(organ.Owner, amount, ent.Owner,
                    ent.Comp.ModifierIdentifier, organ.Comp);
            }

            return;
        }

        var remaining = -amount;
        foreach (var modifier in organ.Comp.IntegrityModifiers.ToArray())
        {
            if (remaining <= FixedPoint2.Zero)
                break;

            if (modifier.Value <= remaining)
            {
                remaining -= modifier.Value;
                _organTrauma.TryRemoveOrganDamageModifier(organ.Owner, modifier.Key.Item2,
                    modifier.Key.Item1, organ.Comp);
            }
            else
            {
                _organTrauma.TryChangeOrganDamageModifier(organ.Owner, -remaining, modifier.Key.Item2,
                    modifier.Key.Item1, organ.Comp);
                remaining = FixedPoint2.Zero;
            }
        }
    }

    private void OnSurgerySpecialDamageChange(Entity<SurgerySpecialDamageChangeEffectComponent> ent, ref SurgeryStepDamageChangeEvent args)
    {
        if (ent.Comp.DamageType == "Rot")
            _rot.ReduceAccumulator(args.Body, TimeSpan.FromSeconds(2147483648));
        else if (ent.Comp.DamageType == "Eye"
            && TryComp(args.Body, out BlindableComponent? blindComp)
            && blindComp.EyeDamage > 0)
            _blindableSystem.AdjustEyeDamage((args.Body, blindComp), -blindComp.EyeDamage);
    }

    private void OnStepScreamComplete(Entity<SurgeryStepEmoteEffectComponent> ent, ref SurgeryStepEvent args)
    {
        if (HasComp<ForcedSleepingStatusEffectComponent>(args.Body))
            return;

        _chat.TryEmoteWithChat(args.Body, ent.Comp.Emote);
    }
    private void OnStepSpawnComplete(Entity<SurgeryStepSpawnEffectComponent> ent, ref SurgeryStepEvent args) =>
        SpawnAtPosition(ent.Comp.Entity, Transform(args.Body).Coordinates);

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<EntityPrototype>())
            return;

        LoadPrototypes();
    }

    private void LoadPrototypes()
    {
        _surgeries.Clear();
        foreach (var entity in _prototypes.EnumeratePrototypes<EntityPrototype>())
            if (entity.HasComponent<SurgeryComponent>())
                _surgeries.Add(new EntProtoId(entity.ID));
    }

    private static bool IsBothHumanLegsMissing(EntityUid body, BodySystem organBody)
    {
        return !organBody.TryGetOrganByCategory(body, "LegLeft", out _)
               && !organBody.TryGetOrganByCategory(body, "LegRight", out _);
    }

    private bool IsBothHumanLegsMissing(EntityUid body) => IsBothHumanLegsMissing(body, _organBody);

    private bool TryGetChestAnchor(EntityUid body, out EntityUid anchor) =>
        _body.TryGetWoundableTargetByType(body, BodyPartType.Chest, null, out anchor);

    private bool IsSurgeryValidOnAnchor(EntityUid body, EntityUid surgeryEnt, EntityUid anchor)
    {
        var ev = new SurgeryValidEvent(body, anchor);
        RaiseLocalEvent(surgeryEnt, ref ev);
        return !ev.Cancelled;
    }

    private void TryAddMissingPartSurgery(
        EntityUid body,
        Dictionary<string, SurgeryMissingPartChoice> missingParts,
        string key,
        string label,
        EntProtoId surgeryId)
    {
        if (!TryGetChestAnchor(body, out var anchor)
            || GetSingleton(surgeryId) is not { } surgeryEnt
            || !IsSurgeryValidOnAnchor(body, surgeryEnt, anchor))
            return;

        if (!missingParts.TryGetValue(key, out var choice))
        {
            choice = new SurgeryMissingPartChoice(GetNetEntity(anchor), label, []);
            missingParts[key] = choice;
        }

        if (!choice.Surgeries.Contains(surgeryId))
            choice.Surgeries.Add(surgeryId);
    }

    private static bool HasMissingSpiderLegSlot(EntityUid body, BodyPartSymmetry side, BodySystem organBody)
    {
        var slots = side == BodyPartSymmetry.Left
            ? SurgeryBodyPartMapping.SpiderLegLeftSlots
            : SurgeryBodyPartMapping.SpiderLegRightSlots;

        foreach (var slot in slots)
        {
            if (!organBody.TryGetOrganByCategory(body, slot, out _))
                return true;
        }

        return false;
    }

    private void AddArachneMissingPartRows(EntityUid body, Dictionary<string, SurgeryMissingPartChoice> missingParts)
    {
        var bothHumanLegsMissing = IsBothHumanLegsMissing(body);
        var hasAbdomen = _organBody.TryGetOrganByCategory(body, "ArachneAbdomen", out _);
        var hasFront = _organBody.TryGetOrganByCategory(body, "ArachneFront", out _);

        if (bothHumanLegsMissing && !hasFront)
        {
            TryAddMissingPartSurgery(body, missingParts, "arachne:front",
                Loc.GetString("surgery-ui-part-missing-arachne-front"), SurgeryGraftArachneFront);
        }

        if (hasFront && !hasAbdomen)
        {
            TryAddMissingPartSurgery(body, missingParts, "arachne:abdomen",
                Loc.GetString("surgery-ui-part-missing-arachne-abdomen"), SurgeryGraftArachneAbdomen);
        }

        if (hasAbdomen && HasMissingSpiderLegSlot(body, BodyPartSymmetry.Left, _organBody))
        {
            TryAddMissingPartSurgery(body, missingParts, "arachne:spider-leg-left",
                Loc.GetString("surgery-ui-part-missing-spider-leg-left"), SurgeryGraftSpiderLegLeft);
        }

        if (hasFront && HasMissingSpiderLegSlot(body, BodyPartSymmetry.Right, _organBody))
        {
            TryAddMissingPartSurgery(body, missingParts, "arachne:spider-leg-right",
                Loc.GetString("surgery-ui-part-missing-spider-leg-right"), SurgeryGraftSpiderLegRight);
        }
    }

    // start-backmen: surgery-get-tools-storage
    protected override List<EntityUid> GetTools(EntityUid surgeon)
    {
        var tools = base.GetTools(surgeon);
        var seen = new HashSet<EntityUid>(tools);
        var toScan = new Queue<EntityUid>(tools);

        while (toScan.Count > 0)
        {
            var item = toScan.Dequeue();
            if (!TryComp<StorageComponent>(item, out var storage))
                continue;

            foreach (var stored in storage.Container.ContainedEntities)
            {
                if (!seen.Add(stored))
                    continue;

                tools.Add(stored);
                toScan.Enqueue(stored);
            }
        }

        if (TryComp<InnateToolComponent>(surgeon, out var innate))
        {
            foreach (var toolUid in innate.ToolUids)
            {
                if (seen.Add(toolUid))
                    tools.Add(toolUid);
            }
        }

        return tools;
    }
    // end-backmen: surgery-get-tools-storage

    private void OnRelieveStarvingPainStep(Entity<SurgeryRelieveStarvingPainEffectComponent> ent, ref SurgeryStepEvent args)
    {
        RemComp<TendWoundSealPerformedComponent>(args.Part);

        if (!_consciousness.TryGetNerveSystem(args.Body, out var nerveSys)
            || !_pain.TryGetPainModifier(nerveSys.Value, args.Part, "Starving", out var modifier))
            return;

        var remaining = modifier.Value.Change * (FixedPoint2.New(1) - ent.Comp.PainReduction);
        if (remaining <= FixedPoint2.Zero)
            _pain.TryRemovePainModifier(nerveSys.Value, args.Part, "Starving");
        else
            _pain.TryChangePainModifier(nerveSys.Value, args.Part, "Starving", remaining, painType: PainType.Starving);

        if (TryComp<HungerPainTrackerComponent>(args.Body, out var tracker))
        {
            EntityManager.System<HungerPainSystem>().ResetStarvingPain(args.Body, (float)remaining);
        }
    }

    private void OnRelieveStarvingPainCheck(Entity<SurgeryRelieveStarvingPainEffectComponent> ent, ref SurgeryStepCompleteCheckEvent args)
    {
        if (_consciousness.TryGetNerveSystem(args.Body, out var nerveSys)
            && _pain.TryGetPainModifier(nerveSys.Value, args.Part, "Starving", out _))
            args.Cancelled = true;
    }
}
