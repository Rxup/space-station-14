using Content.Server.Medical.Components;
using Content.Server.Backmen.Tourniquet;
using Content.Shared.Backmen.Circulation;
using Content.Shared.Backmen.Surgery.Pain.Systems;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Backmen.Body.Systems; // backmen: body
using Content.Shared.Damage.Components;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Backmen.Medical;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Backmen.Surgery.Traumas.Components;
using Content.Shared.Backmen.Surgery.Wounds; // backmen: wounding
using Content.Shared.MedicalScanner;
using Robust.Shared.Utility;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.PowerCell;
using Content.Shared.Temperature.Components;
using Content.Shared.Traits.Assorted;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
// start-backmen: analyzer-authoritative-damage
using Content.Shared.Backmen.Surgery.Consciousness;
using Content.Shared.Backmen.Surgery.Consciousness.Components;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
// end-backmen: analyzer-authoritative-damage
using Content.Shared.Backmen.Surgery.Wounds.Systems; // backmen: wounding
using Content.Server.Backmen.Surgery.Consciousness.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using System.Linq;

namespace Content.Server.Medical;

public sealed partial class HealthAnalyzerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PowerCellSystem _cell = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfterSystem = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainerSystem = default!;
    [Dependency] private SharedContainerSystem _containerSystem = default!;
    [Dependency] private BkmBodySharedSystem _bodySystem = default!; // backmen: body
    [Dependency] private WoundSystem _woundSystem = default!; // backmen edit
    [Dependency] private UserInterfaceSystem _uiSystem = default!;
    [Dependency] private TransformSystem _transformSystem = default!;
    [Dependency] private SharedPopupSystem _popupSystem = default!;
    [Dependency] private SharedBloodstreamSystem _bloodstreamSystem = default!;
    [Dependency] private ServerConsciousnessSystem _consciousnessSystem = default!; // backmen: pain
    [Dependency] private PainSystem _pain = default!; // backmen: pain
    [Dependency] private HungerSystem _hungerSystem = default!; // backmen: analyzer-satiation
    [Dependency] private ThirstSystem _thirstSystem = default!; // backmen: analyzer-satiation
    [Dependency] private MobStateSystem _mobState = default!; // backmen: circulation dead readout
    // start-backmen: analyzer-authoritative-damage
    [Dependency] private EntityQuery<ConsciousnessComponent> _consciousnessQuery = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    // end-backmen: analyzer-authoritative-damage

    public override void Initialize()
    {
        SubscribeLocalEvent<HealthAnalyzerComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<HealthAnalyzerComponent, HealthAnalyzerDoAfterEvent>(OnDoAfter);
        SubscribeLocalEvent<HealthAnalyzerComponent, EntGotInsertedIntoContainerMessage>(OnInsertedIntoContainer);
        SubscribeLocalEvent<HealthAnalyzerComponent, ItemToggledEvent>(OnToggled);
        SubscribeLocalEvent<HealthAnalyzerComponent, DroppedEvent>(OnDropped);
        // start-backmen: surgery
        Subs.BuiEvents<HealthAnalyzerComponent>(HealthAnalyzerUiKey.Key, subs =>
        {
            subs.Event<HealthAnalyzerPartMessage>(OnHealthAnalyzerPartSelected);
        });
        // end-backmen: surgery
    }

    public override void Update(float frameTime)
    {
        var analyzerQuery = EntityQueryEnumerator<HealthAnalyzerComponent, TransformComponent>();
        while (analyzerQuery.MoveNext(out var uid, out var component, out var transform))
        {
            //Update rate limited to 1 second
            if (component.NextUpdate > _timing.CurTime)
                continue;

            if (component.ScannedEntity is not {} patient)
                continue;

            if (Deleted(patient))
            {
                StopAnalyzingEntity((uid, component), patient);
                continue;
            }

            // backmen: surgery Change Start
            if (component.CurrentBodyPart != null
                && (Deleted(component.CurrentBodyPart)
                || TryComp(component.CurrentBodyPart, out BodyPartComponent? bodyPartComponent)
                && bodyPartComponent.Body is null))
            {
                BeginAnalyzingEntity((uid, component), patient, null);
                continue;
            }
            // backmen: surgery Change End

            component.NextUpdate = _timing.CurTime + component.UpdateInterval;

            //Get distance between health analyzer and the scanned entity
            //null is infinite range
            var patientCoordinates = Transform(patient).Coordinates;
            if (component.MaxScanRange != null && !_transformSystem.InRange(patientCoordinates, transform.Coordinates, component.MaxScanRange.Value))
            {
                //Range too far, disable updates
                StopAnalyzingEntity((uid, component), patient);
                continue;
            }

            UpdateScannedUser(uid, patient, true, component.CurrentBodyPart);
        }
    }

    /// <summary>
    /// Trigger the doafter for scanning
    /// </summary>
    private void OnAfterInteract(Entity<HealthAnalyzerComponent> uid, ref AfterInteractEvent args)
    {
        if (args.Target == null || !args.CanReach || !HasComp<MobStateComponent>(args.Target) || !_cell.HasDrawCharge(uid.Owner, user: args.User))
            return;

        _audio.PlayPvs(uid.Comp.ScanningBeginSound, uid);

        var doAfterCancelled = !_doAfterSystem.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, uid.Comp.ScanDelay, new HealthAnalyzerDoAfterEvent(), uid, target: args.Target, used: uid)
        {
            BreakOnMove = true,
            NeedHand = true
        });

        if (args.Target == args.User || doAfterCancelled || uid.Comp.Silent)
            return;

        var msg = Loc.GetString("health-analyzer-popup-scan-target", ("user", Identity.Entity(args.User, EntityManager)));
        _popupSystem.PopupEntity(msg, args.Target.Value, args.Target.Value, PopupType.Medium);
    }

    private void OnDoAfter(Entity<HealthAnalyzerComponent> uid, ref HealthAnalyzerDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target == null || !_cell.HasDrawCharge(uid.Owner, user: args.User))
            return;

        if (!uid.Comp.Silent)
            _audio.PlayPvs(uid.Comp.ScanningEndSound, uid);

        OpenUserInterface(args.User, uid);
        BeginAnalyzingEntity(uid, args.Target.Value);
        args.Handled = true;
    }

    /// <summary>
    /// Turn off when placed into a storage item or moved between slots/hands
    /// </summary>
    private void OnInsertedIntoContainer(Entity<HealthAnalyzerComponent> uid, ref EntGotInsertedIntoContainerMessage args)
    {
        if (uid.Comp.ScannedEntity is { } patient)
            _toggle.TryDeactivate(uid.Owner);
    }

    /// <summary>
    /// Disable continuous updates once turned off
    /// </summary>
    private void OnToggled(Entity<HealthAnalyzerComponent> ent, ref ItemToggledEvent args)
    {
        if (!args.Activated && ent.Comp.ScannedEntity is { } patient)
            StopAnalyzingEntity(ent, patient);
    }

    /// <summary>
    /// Turn off the analyser when dropped
    /// </summary>
    private void OnDropped(Entity<HealthAnalyzerComponent> uid, ref DroppedEvent args)
    {
        if (uid.Comp.ScannedEntity is { } patient)
            _toggle.TryDeactivate(uid.Owner);
    }

    private void OpenUserInterface(EntityUid user, EntityUid analyzer)
    {
        if (!_uiSystem.HasUi(analyzer, HealthAnalyzerUiKey.Key))
            return;

        _uiSystem.OpenUi(analyzer, HealthAnalyzerUiKey.Key, user);
    }

    /// <summary>
    /// Mark the entity as having its health analyzed, and link the analyzer to it
    /// </summary>
    /// <param name="healthAnalyzer">The health analyzer that should receive the updates</param>
    /// <param name="target">The entity to start analyzing</param>
    private void BeginAnalyzingEntity(Entity<HealthAnalyzerComponent> healthAnalyzer, EntityUid target, EntityUid? part = null)
    {
        //Link the health analyzer to the scanned entity
        healthAnalyzer.Comp.ScannedEntity = target;
        healthAnalyzer.Comp.CurrentBodyPart = part;

        _toggle.TryActivate(healthAnalyzer.Owner);
        UpdateScannedUser(healthAnalyzer, target, true, part);
    }

    /// <summary>
    /// Remove the analyzer from the active list, and remove the component if it has no active analyzers
    /// </summary>
    /// <param name="healthAnalyzer">The health analyzer that's receiving the updates</param>
    /// <param name="target">The entity to analyze</param>
    private void StopAnalyzingEntity(Entity<HealthAnalyzerComponent> healthAnalyzer, EntityUid target)
    {
        //Unlink the analyzer
        healthAnalyzer.Comp.ScannedEntity = null;
        healthAnalyzer.Comp.CurrentBodyPart = null;

        _toggle.TryDeactivate(healthAnalyzer.Owner);

        UpdateScannedUser(healthAnalyzer, target, false);
    }

    // Start-backmen: surgery
    /// <summary>
    /// Handle the selection of a body part on the health analyzer
    /// </summary>
    /// <param name="healthAnalyzer">The health analyzer that's receiving the updates</param>
    /// <param name="args">The message containing the selected part</param>
    private void OnHealthAnalyzerPartSelected(Entity<HealthAnalyzerComponent> healthAnalyzer, ref HealthAnalyzerPartMessage args)
    {
        if (!TryGetEntity(args.Owner, out var owner))
            return;

        // start-backmen: analyzer-body-organs
        if (args.Part is { } netPart
            && TryGetEntity(netPart, out var partEntity)
            && TryComp<OrganComponent>(partEntity.Value, out var selectedOrgan)
            && selectedOrgan.Body == owner.Value
            && selectedOrgan.Category is { } selectedCategory
            && SurgeryBodyPartMapping.IsExternalCategory(selectedCategory)
            && HasComp<WoundableComponent>(partEntity.Value))
        {
            BeginAnalyzingEntity(healthAnalyzer, owner.Value, partEntity.Value);
            return;
        }
        // end-backmen: analyzer-body-organs

        if (args.BodyPart == null)
        {
            BeginAnalyzingEntity(healthAnalyzer, owner.Value, null);
        }
        else
        {
            var bodyPart = SharedTargetingSystem.NormalizeTarget(args.BodyPart.Value);
            var (targetType, targetSymmetry) = _bodySystem.ConvertTargetBodyPart(bodyPart);
            if (_bodySystem.TryGetWoundableTargetByType(owner.Value, targetType, targetSymmetry, out var part))
                BeginAnalyzingEntity(healthAnalyzer, owner.Value, part);
        }
    }
// End-backmen: surgery

    /// <summary>
    /// Creates a HealthAnalyzerState based on the current state of an entity.
    /// </summary>
    public HealthAnalyzerUiState GetHealthAnalyzerUiState(EntityUid? target, EntityUid? part = null)
    {
        if (!target.HasValue || !HasComp<DamageableComponent>(target))
            return new HealthAnalyzerUiState();

        var entity = target.Value;
        var bodyTemperature = float.NaN;

        if (TryComp<TemperatureComponent>(entity, out var temp))
            bodyTemperature = temp.CurrentTemperature;

        var bloodAmount = float.NaN;
        var systolicPressure = float.NaN;
        var diastolicPressure = float.NaN;
        var pulseRate = float.NaN;
        var perfusion = float.NaN;
        var bleeding = false;
        var unrevivable = false;

        if (TryComp<CirculationComponent>(entity, out var circulation))
        {
            systolicPressure = circulation.SystolicPressure;
            diastolicPressure = circulation.DiastolicPressure;
            pulseRate = circulation.PulseRate;
            perfusion = circulation.Perfusion;
        }

        if (TryComp<MobStateComponent>(entity, out var mobState) && _mobState.IsDead(entity, mobState))
        {
            systolicPressure = 0f;
            diastolicPressure = 0f;
            pulseRate = 0f;
            perfusion = 0f;
        }

        if (TryComp<BloodstreamComponent>(entity, out var bloodstream) &&
            _solutionContainerSystem.ResolveSolution(entity, bloodstream.BloodSolutionName,
                ref bloodstream.BloodSolution, out _))
        {
            bloodAmount = _bloodstreamSystem.GetBloodLevel(entity);
            bleeding = bloodstream.BleedAmount > 0;
        }

        if (TryComp<UnrevivableComponent>(entity, out var unrevivableComp) && unrevivableComp.Analyzable)
            unrevivable = true;

        Dictionary<TargetBodyPart, WoundableSeverity>? body = null;
        if (HasComp<BodyComponent>(entity))
            body = _woundSystem.GetWoundableStatesOnBody(entity);

        var painCauses = _consciousnessSystem.GetPainCauses(entity);
        var totalPain = _consciousnessSystem.GetTotalPain(entity);
        var painImmune = _pain.IsPainImmune(entity);

        // start-backmen: analyzer-satiation
        var hungerLevel = float.NaN;
        HungerThreshold? hungerAlert = null;
        if (TryComp<HungerComponent>(entity, out var hunger))
        {
            hungerLevel = _hungerSystem.GetHungerLevel(hunger);
            if (hunger.CurrentThreshold is HungerThreshold.Peckish or HungerThreshold.Starving)
                hungerAlert = hunger.CurrentThreshold;
        }

        var thirstLevel = float.NaN;
        ThirstThreshold? thirstAlert = null;
        if (TryComp<ThirstComponent>(entity, out var thirst))
        {
            thirstLevel = _thirstSystem.GetThirstLevel(thirst);
            if (thirst.CurrentThirstThreshold is ThirstThreshold.Thirsty or ThirstThreshold.Parched)
                thirstAlert = thirst.CurrentThirstThreshold;
        }
        // end-backmen: analyzer-satiation

        // start-backmen: organ-damage-alerts
        List<HealthAnalyzerOrganAlert>? organAlerts = null;
        if (HasComp<BodyComponent>(entity))
        {
            var seen = new HashSet<ProtoId<OrganCategoryPrototype>>();
            organAlerts = new List<HealthAnalyzerOrganAlert>();

            void TryAddOrganAlert(EntityUid organId, OrganComponent organ)
            {
                if (organ.Category is not { } category)
                    return;

                if (organ.OrganSeverity == OrganSeverity.Normal
                    && organ.OrganIntegrity >= organ.IntegrityCap)
                    return;

                if (!seen.Add(category))
                    return;

                organAlerts.Add(new HealthAnalyzerOrganAlert
                {
                    Category = category,
                    Severity = organ.OrganSeverity,
                    IntegrityPercent = organ.IntegrityCap > 0
                        ? (float) (organ.OrganIntegrity / organ.IntegrityCap * 100)
                        : 0f,
                    IsInternal = !SurgeryBodyPartMapping.IsExternalCategory(category),
                });
            }

            foreach (var (organId, organ) in _bodySystem.GetBodyOrgans(entity))
                TryAddOrganAlert(organId, organ);

            foreach (var woundable in _bodySystem.GetWoundableTargets(entity))
            {
                foreach (var (organId, organ) in _bodySystem.GetOrgansForWoundable(woundable))
                    TryAddOrganAlert(organId, organ);
            }

            if (organAlerts.Count == 0)
                organAlerts = null;
        }
        // end-backmen: organ-damage-alerts

        // start-backmen: bone-damage-alerts
        List<HealthAnalyzerBoneAlert>? boneAlerts = null;
        if (HasComp<BodyComponent>(entity))
        {
            boneAlerts = new List<HealthAnalyzerBoneAlert>();
            var seenParts = new HashSet<TargetBodyPart>();

            foreach (var woundable in _bodySystem.GetWoundableTargets(entity))
            {
                if (!TryComp<WoundableComponent>(woundable, out var woundableComp))
                    continue;

                var boneEnt = woundableComp.Bone.ContainedEntities.FirstOrNull();
                if (boneEnt == null || !TryComp<BoneComponent>(boneEnt, out var bone))
                    continue;

                if (bone.BoneSeverity == BoneSeverity.Normal && bone.BoneIntegrity >= bone.IntegrityCap)
                    continue;

                TargetBodyPart? targetPart = null;
                if (TryComp<BodyPartComponent>(woundable, out var bodyPart))
                    targetPart = _bodySystem.GetTargetBodyPart(bodyPart);
                else if (TryComp<OrganComponent>(woundable, out var organ)
                         && organ.Category is { } category
                         && TargetBodyPartMapping.TryGetTargetPart(category, out var mapped))
                    targetPart = mapped;

                if (targetPart is not { } resolvedPart || !seenParts.Add(resolvedPart))
                    continue;

                var severity = bone.BoneSeverity;
                if (severity == BoneSeverity.Normal)
                    severity = BoneSeverity.Damaged;

                boneAlerts.Add(new HealthAnalyzerBoneAlert
                {
                    BodyPart = resolvedPart,
                    Severity = severity,
                });
            }

            if (boneAlerts.Count == 0)
                boneAlerts = null;
        }
        // end-backmen: bone-damage-alerts

        // start-backmen: analyzer-authoritative-damage
        var damageDisplay = GetDamageDisplay(entity, part, painCauses);

        // start-backmen: analyzer-body-organs
        List<HealthAnalyzerBodyOrgan>? bodyOrgans = null;
        if (HasComp<BodyComponent>(entity))
        {
            bodyOrgans = new List<HealthAnalyzerBodyOrgan>();
            var tourniquetedParts = new HashSet<EntityUid>();
            if (_containerSystem.TryGetContainer(
                    entity,
                    TourniquetSystem.TourniquetContainerId,
                    out var tourniquetContainer))
            {
                foreach (var contained in tourniquetContainer.ContainedEntities)
                {
                    if (TryComp<TourniquetComponent>(contained, out var tourniquet)
                        && tourniquet.BodyPartTourniqueted is { } tourniquetedPart)
                    {
                        tourniquetedParts.Add(tourniquetedPart);
                    }
                }
            }

            foreach (var woundable in _bodySystem.GetWoundableTargets(entity))
            {
                if (!TryComp<OrganComponent>(woundable, out var organ)
                    || organ.Category is not { } category
                    || !SurgeryBodyPartMapping.TryGetBodyPartType(category, out var organPartType, out var organSymmetry))
                    continue;

                var woundableComp = CompOrNull<WoundableComponent>(woundable);
                var severity = woundableComp?.WoundableSeverity ?? WoundableSeverity.Healthy;
                var arteryInjured = false;
                var veinInjured = false;

                if (woundableComp != null)
                {
                    foreach (var wound in _woundSystem.GetWoundableWoundsWithComp<BleedInflicterComponent>(
                                 woundable, woundableComp))
                    {
                        if (wound.Comp2.VesselKind == BloodVesselKind.Artery)
                            arteryInjured = true;
                        else if (wound.Comp2.VesselKind == BloodVesselKind.Vein)
                            veinInjured = true;

                        if (arteryInjured && veinInjured)
                            break;
                    }
                }

                bodyOrgans.Add(new HealthAnalyzerBodyOrgan(
                    GetNetEntity(woundable),
                    category.Id,
                    organPartType,
                    organSymmetry ?? BodyPartSymmetry.None,
                    severity,
                    arteryInjured,
                    veinInjured,
                    tourniquetedParts.Contains(woundable)));
            }

            if (bodyOrgans.Count == 0)
                bodyOrgans = null;
        }
        // end-backmen: analyzer-body-organs

        return new HealthAnalyzerUiState(
            GetNetEntity(entity),
            bodyTemperature,
            bloodAmount,
            null,
            bleeding,
            unrevivable,
            body,
            part != null ? GetNetEntity(part) : null,
            painCauses,
            totalPain,
            painImmune,
            hungerLevel,
            thirstLevel,
            hungerAlert,
            thirstAlert,
            organAlerts,
            damageDisplay,
            boneAlerts,
            bodyOrgans, // backmen: analyzer-body-organs
            systolicPressure,
            diastolicPressure,
            pulseRate,
            perfusion);
    }

    private HealthAnalyzerDamageDisplay GetDamageDisplay(
        EntityUid target,
        EntityUid? part,
        Dictionary<string, float>? painCauses)
    {
        var groups = new Dictionary<string, float>();
        var types = new Dictionary<string, float>();

        if (part != null && TryComp<WoundableComponent>(part, out var woundable))
        {
            foreach (var wound in _woundSystem.GetWoundableWounds(part.Value, woundable))
            {
                if (wound.Comp.IsScar || wound.Comp.DamageGroup == null)
                    continue;

                AddWoundDamage(groups, types, wound.Comp.DamageGroup.ID, wound.Comp.DamageType, wound.Comp.WoundSeverityPoint);
            }
        }
        else if (TryComp<BodyComponent>(target, out var body) && _consciousnessQuery.HasComp(target))
        {
            foreach (var wound in _woundSystem.GetBodyWounds(target, body))
            {
                if (wound.Comp.IsScar || wound.Comp.DamageGroup == null)
                    continue;

                AddWoundDamage(groups, types, wound.Comp.DamageGroup.ID, wound.Comp.DamageType, wound.Comp.WoundSeverityPoint);
            }

            AddNonWoundDamageFromPainCauses(painCauses, groups, types);
        }
        else if (TryComp<DamageableComponent>(target, out var damageable))
        {
            var damageEnt = (target, damageable);
            foreach (var (groupId, amount) in _damageable.GetDamagePerGroup(damageEnt))
            {
                if (amount <= FixedPoint2.Zero)
                    continue;

                groups[groupId] = (float) amount;
            }

            foreach (var (typeId, amount) in _damageable.GetAllDamage(damageEnt).DamageDict)
            {
                if (amount <= FixedPoint2.Zero)
                    continue;

                types[typeId] = (float) amount;
            }
        }

        var total = groups.Values.Sum();
        var display = new HealthAnalyzerDamageDisplay(total, groups, types);

        if (painCauses != null
            && painCauses.TryGetValue("Bloodloss", out var bloodloss)
            && bloodloss > 0)
        {
            // Bloodloss is a consciousness modifier, not Airloss damage.
            display.BloodlossConsciousness = bloodloss;
        }

        return display;
    }

    private static void AddWoundDamage(
        Dictionary<string, float> groups,
        Dictionary<string, float> types,
        string groupId,
        string typeId,
        FixedPoint2 severity)
    {
        if (severity <= FixedPoint2.Zero)
            return;

        var amount = (float) severity;

        if (!groups.TryAdd(groupId, amount))
            groups[groupId] += amount;

        if (!types.TryAdd(typeId, amount))
            types[typeId] += amount;
    }

    private static void AddNonWoundDamageFromPainCauses(
        Dictionary<string, float>? painCauses,
        Dictionary<string, float> damageGroups,
        Dictionary<string, float> damageTypes)
    {
        if (painCauses == null)
            return;

        const string airlossGroup = "Airloss";

        if (painCauses.TryGetValue(ConsciousnessModifierIds.Asphyxiation, out var asphyxiation)
            && asphyxiation > 0)
        {
            if (!damageGroups.TryAdd(airlossGroup, asphyxiation))
                damageGroups[airlossGroup] += asphyxiation;

            if (!damageTypes.TryAdd(ConsciousnessModifierIds.Asphyxiation, asphyxiation))
                damageTypes[ConsciousnessModifierIds.Asphyxiation] += asphyxiation;
        }

        // Bloodloss is reported separately on HealthAnalyzerDamageDisplay.BloodlossConsciousness;
        // it is a consciousness modifier and must not be counted as Airloss damage.
    }
    // end-backmen: analyzer-authoritative-damage

    /// <summary>
    /// Send an update for the target to the healthAnalyzer
    /// </summary>
    public void UpdateScannedUser(EntityUid healthAnalyzer, EntityUid target, bool scanMode, EntityUid? part = null)
    {
        if (!_uiSystem.HasUi(healthAnalyzer, HealthAnalyzerUiKey.Key))
            return;

        var uiState = GetHealthAnalyzerUiState(target, part);
        uiState.ScanMode = scanMode;

        _uiSystem.ServerSendUiMessage(healthAnalyzer, HealthAnalyzerUiKey.Key, new HealthAnalyzerScannedUserMessage(uiState));
    }
}
