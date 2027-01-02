using System.Linq;
using Content.Server.Backmen.Disease;
using Content.Server.Backmen.Disease.Effects;
using Content.Server.Chat.Systems;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Disease;
using Content.Shared.Backmen.Disease.Events;
using Content.Shared.Backmen.Virology;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Clothing.Components;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Timing;

namespace Content.Server.Backmen.Virology;

/// <summary>
/// Simulates dynamic symptom-based viruses. Legacy disease prototypes remain
/// handled by <see cref="DiseaseSystem"/>; both systems can coexist on a host.
/// </summary>
public sealed partial class VirusSystem : EntitySystem
{
    private static readonly ProtoId<ReagentPrototype> Spaceacillin = "Spaceacillin";
    private const int MinAirSpreadStage = 4;
    private const int MinLegacyHarmStage = 4;
    private const float MutationLoadPenaltyPerGene = 0.25f;

    [Dependency] private DiseaseSystem _diseases = default!;
    [Dependency] private BkmBodySharedSystem _body = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private ISerializationManager _serialization = default!;

    private readonly HashSet<Entity<DiseaseCarrierComponent>> _spreadTargets = new();
    private readonly List<(Entity<DiseaseCarrierComponent> Carrier, string DiseaseId)> _pendingCures = new();
    private readonly List<ActiveVirus> _contactCandidates = new();
    private Dictionary<string, ProtoId<VirusSymptomPrototype>>? _legacySymptoms;
    private bool _syncingBlood;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DiseaseCarrierComponent, ContactInteractionEvent>(OnContactInteraction);
        SubscribeLocalEvent<BloodstreamComponent, SolutionChangedEvent>(OnBloodSolutionChanged);
        _prototype.PrototypesReloaded += OnPrototypesReloaded;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _prototype.PrototypesReloaded -= OnPrototypesReloaded;
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<VirusSymptomPrototype>())
            _legacySymptoms = null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_diseases.Enabled)
            return;

        var query = EntityQueryEnumerator<DiseaseCarrierComponent>();
        while (query.MoveNext(out var owner, out var carrier))
        {
            if (carrier.Viruses.Count == 0 || Paused(owner))
                continue;

            if (TryComp<MobStateComponent>(owner, out var mobState) && _mobState.IsDead(owner, mobState))
                continue;

            for (var i = carrier.Viruses.Count - 1; i >= 0; i--)
            {
                var virus = carrier.Viruses[i];
                virus.Accumulator += frameTime;

                var cured = false;
                while (virus.Accumulator >= 1f && !cured)
                {
                    virus.Accumulator -= 1f;
                    cured = ProcessSecond(owner, carrier, virus);
                }

                if (!cured)
                    continue;

                RemoveVirus(carrier, virus, addImmunity: true);
            }
        }

        ProcessPendingCures();
    }

    private bool ProcessSecond(EntityUid owner, DiseaseCarrierComponent carrier, ActiveVirus virus)
    {
        TryGetBloodSolution(owner, out _, out var blood);
        var hasSpaceacillin = blood != null && blood.ContainsPrototype(Spaceacillin);
        var slowdown = hasSpaceacillin ? 0.5f : 1f;
        var properties = virus.Properties;

        virus.TotalSeconds += 1f;

        // Stage progression follows the tgstation stage-speed curve. Each stage
        // needs two successful rolls (half-stage), so early stages last longer.
        var stageChance = MathF.Max(0.2f * properties.StageSpeed, 0f) + 1.5f;
        var stageRoll = Math.Clamp(stageChance * slowdown * 2f / 100f, 0f, 1f);
        if (virus.Stage < 5 && _random.Prob(stageRoll))
        {
            if (virus.HalfStage)
            {
                virus.HalfStage = false;
                virus.Stage++;
                if (virus.Stage >= 5)
                    virus.Peaked = true;
            }
            else
            {
                virus.HalfStage = true;
            }
        }

        if (virus.Stage >= 5)
            virus.Peaked = true;

        // Recovery can happen before the peak, as in tgstation. Reaching the
        // peak no longer disables it; the peak only grants a recovery bonus.
        virus.PeakedCycles += virus.Stage / 5f;
        var cyclesToBeat = SeverityCycles(properties.Severity);
        var recoveryChance = virus.PeakedCycles / (cyclesToBeat / 2f);
        if (virus.Peaked)
            recoveryChance *= 1.2f;
        if (hasSpaceacillin)
            recoveryChance += 2f;

        var recoveryProbability = Math.Clamp(recoveryChance / 100f, 0f, 1f);
        if (_random.Prob(recoveryProbability))
        {
            if (virus.Stage <= 1)
            {
                var cureChance = Math.Clamp(10f * MathF.Pow(0.94f, properties.Resistance), 3.5f, 12f);
                if (_random.Prob(Math.Clamp(cureChance * 6f / 100f, 0f, 1f)))
                    return true;
            }
            else
            {
                virus.Stage--;
            }
        }

        if (virus.LegacyDiseases.Count > 0)
            ProcessLegacyCures(owner, carrier, virus);

        var activeGenes = virus.Genome.Genes.Count(gene => !gene.Neutered);
        var mutationPenalty = 1f
            + MutationLoadPenaltyPerGene * Math.Max(0, activeGenes - VirusGenome.MaxSymptoms);

        for (var i = 0; i < virus.Genome.Genes.Count; i++)
        {
            if (i >= virus.SymptomStates.Count)
                break;

            var gene = virus.Genome.Genes[i];
            if (gene.Neutered)
                continue;

            if (!_prototype.TryIndex(gene.Symptom, out var symptom))
                continue;

            if (virus.Stage < symptom.MinStage || virus.Stage > symptom.MaxStage)
                continue;

            if (symptom.RequiredOrgan is { } required
                && !_body.GetBodyOrgans(owner).Any(organ => organ.Component.Category == required))
                continue;

            var state = virus.SymptomStates[i];
            state.Remedied = symptom.CureReagent is { } cure
                && blood != null
                && blood.ContainsPrototype(cure.Id);

            if (state.Remedied)
                continue;

            state.Timer -= 1f;
            if (state.Timer > 0f)
                continue;

            state.Timer = GetSymptomDelay(symptom);
            var threshold = GetThresholdMultipliers(virus, symptom);
            var activationChance = Math.Clamp(
                symptom.ActivationChance * threshold.Probability / mutationPenalty,
                0f,
                1f);
            if (!_random.Prob(activationChance))
                continue;

            ActivateSymptom(owner, carrier, virus, symptom, threshold.Probability);
        }

        return false;
    }

    private void ProcessLegacyCures(
        EntityUid owner,
        DiseaseCarrierComponent carrier,
        ActiveVirus virus)
    {
        foreach (var legacy in virus.LegacyDiseases.Values)
        {
            var stage = GetLegacyStage(legacy, virus.Stage);

            foreach (var cure in legacy.Cures)
            {
                if (!cure.Stages.Contains(stage))
                    continue;

                try
                {
                    RaiseLocalEvent(owner, cure.GenerateEvent((owner, carrier), legacy.ID));
                }
                catch (Exception exception)
                {
                    Log.Error($"Failed to apply legacy disease cure {cure.GetType().Name}: {exception}");
                }
            }
        }
    }

    private void ActivateSymptom(
        EntityUid owner,
        DiseaseCarrierComponent carrier,
        ActiveVirus virus,
        VirusSymptomPrototype symptom,
        float thresholdProbability)
    {
        if (symptom.LegacyDisease is { } legacyDisease)
        {
            ActivateLegacySymptom(owner, carrier, virus, legacyDisease, thresholdProbability);
            return;
        }

        if (symptom.Kind != VirusSymptomKind.None)
        {
            if (!string.IsNullOrEmpty(symptom.Emote))
                _chat.TryEmoteWithChat(owner, symptom.Emote, forceEmote: true);

            // Sneezing and coughing are an airborne vector on their own, as in
            // tgstation; the strain does not have to cross the generic
            // transmissibility threshold for these symptoms to spread.
            SpreadAir(owner, virus, symptom, thresholdProbability);
        }

        var syntheticDisease = virus.Genome.LegacyDisease
            ?? new ProtoId<DiseasePrototype>(virus.Genome.GetGenomeId());
        foreach (var effect in symptom.Effects)
        {
            var chance = Math.Clamp(effect.Probability * thresholdProbability, 0f, 1f);
            if (!_random.Prob(chance))
                continue;

            try
            {
                RaiseLocalEvent(owner, effect.GenerateEvent((owner, carrier), syntheticDisease));
            }
            catch (Exception exception)
            {
                Log.Error($"Failed to apply virus symptom effect {effect.GetType().Name}: {exception}");
            }
        }
    }

    private void ActivateLegacySymptom(
        EntityUid owner,
        DiseaseCarrierComponent carrier,
        ActiveVirus virus,
        ProtoId<DiseasePrototype> legacyId,
        float thresholdProbability)
    {
        if (!virus.LegacyDiseases.TryGetValue(legacyId.Id, out var legacy))
            return;

        // Classic disease effects pause while the host is in hard crit or dead,
        // matching the old DiseaseSystem. Cures are handled separately.
        if (_mobState.IsIncapacitated(owner))
            return;

        var stage = GetLegacyStage(legacy, virus.Stage);

        foreach (var effect in legacy.Effects)
        {
            if (!effect.Stages.Contains(stage))
                continue;

            if (virus.Stage < MinLegacyHarmStage && IsHarmfulLegacyEffect(effect))
                continue;

            var chance = Math.Clamp(effect.Probability * thresholdProbability, 0f, 1f);
            if (!_random.Prob(chance))
                continue;

            if (effect is DiseaseSnough snough)
            {
                SneezeCough(owner, virus, snough.EmoteId.Id, snough.AirTransmit);
                continue;
            }

            try
            {
                RaiseLocalEvent(owner, effect.GenerateEvent((owner, carrier), legacyId));
            }
            catch (Exception exception)
            {
                Log.Error($"Failed to apply legacy disease effect {effect.GetType().Name}: {exception}");
            }
        }
    }

    private static bool IsHarmfulLegacyEffect(DiseaseEffect effect)
    {
        return effect switch
        {
            DiseaseHealthChange healthChange => healthChange.Damage.DamageDict.Values.Any(value => value > 0),
            DiseaseAdjustReagent => true,
            DiseasePolymorph => true,
            DiseaseCyborgConversion => true,
            _ => false,
        };
    }

    private void SpreadAir(
        EntityUid source,
        ActiveVirus virus,
        VirusSymptomPrototype symptom,
        float thresholdProbability)
    {
        if (HasMask(source) || virus.Stage < MinAirSpreadStage)
            return;

        SpreadGenome(source, virus.Genome, symptom.SpreadRange, symptom.SpreadChance * thresholdProbability);
    }

    /// <summary>
    /// Emits a sneeze/cough and spreads the *current* genome, not a classic
    /// prototype, so mixed and mutated strains keep all their symptoms.
    /// </summary>
    public void SneezeCough(EntityUid source, ActiveVirus virus, string emoteId, bool airTransmit = true)
    {
        if (_mobState.IsDead(source))
            return;

        var attempt = new AttemptSneezeCoughEvent(emoteId);
        RaiseLocalEvent(source, attempt);
        if (attempt.Cancelled)
            return;

        if (!string.IsNullOrEmpty(emoteId))
            _chat.TryEmoteWithChat(source, emoteId, forceEmote: true);

        if (!airTransmit || HasMask(source))
            return;

        if (virus.Stage < MinAirSpreadStage)
            return;

        SpreadGenome(source, virus.Genome, 2f, 0.3f, protectTargetsWithMasks: false);
    }

    private void SpreadGenome(
        EntityUid source,
        VirusGenome genome,
        float range,
        float chance,
        bool protectTargetsWithMasks = true)
    {
        var sourcePosition = _transform.GetMapCoordinates(source);
        _spreadTargets.Clear();
        _lookup.GetEntitiesInRange(sourcePosition, range, _spreadTargets, LookupFlags.Uncontained);

        foreach (var target in _spreadTargets)
        {
            if (target.Owner == source)
                continue;

            var targetPosition = _transform.GetMapCoordinates(target);
            if (!_interaction.InRangeUnobstructed(sourcePosition, targetPosition, range))
                continue;

            var targetChance = protectTargetsWithMasks && HasMask(target.Owner)
                ? chance * 0.25f
                : chance;

            TryInfect(target, genome, targetChance);
        }
    }

    private bool HasMask(EntityUid uid)
    {
        return _inventory.TryGetSlotEntity(uid, "mask", out var mask)
            && TryComp<IngestionBlockerComponent>(mask, out var blocker)
            && blocker.Enabled;
    }

    private void OnContactInteraction(EntityUid uid, DiseaseCarrierComponent carrier, ContactInteractionEvent args)
    {
        if (!_diseases.Enabled || carrier.Viruses.Count == 0)
            return;

        if (args.Other == uid || !TryComp<DiseaseCarrierComponent>(args.Other, out var target))
            return;

        _contactCandidates.Clear();
        foreach (var virus in carrier.Viruses)
        {
            if (virus.Properties.Spread >= VirusSpreadMode.Fluids)
                _contactCandidates.Add(virus);
        }

        if (_contactCandidates.Count == 0)
            return;

        var chosen = _random.Pick(_contactCandidates);
        TryInfect((args.Other, target), chosen.Genome, 0.25f);
    }

    private void OnBloodSolutionChanged(Entity<BloodstreamComponent> ent, ref SolutionChangedEvent args)
    {
        if (_syncingBlood || !_diseases.Enabled)
            return;

        if (ent.Comp.BloodSolution is not { } blood
            || args.Solution.Owner != blood.Owner
            || !TryComp<DiseaseCarrierComponent>(ent, out var carrier))
            return;

        var genomes = VirusBloodHelper.CollectGenomes(args.Solution.Comp.Solution);
        if (genomes.Count == 0)
        {
            // The whole blood volume may have been replaced while the infection
            // stays active. Restore the virus data on the new blood so samples
            // and transfusions still match the carrier's active strains.
            if (carrier.Viruses.Count > 0)
                SynchronizeBlood(ent.Owner, carrier);

            return;
        }

        var infected = false;
        foreach (var genome in genomes)
            infected |= TryInfect((ent.Owner, carrier), genome, 1f, syncBlood: false);

        if (infected || carrier.Viruses.Count > 0)
            SynchronizeBlood(ent.Owner, carrier);
    }

    /// <summary>
    /// Attempts to infect a carrier with a dynamic strain.
    /// </summary>
    public bool TryInfect(
        Entity<DiseaseCarrierComponent> carrier,
        VirusGenome genome,
        float chance = 0.7f,
        bool syncBlood = true,
        bool forced = false)
    {
        if (!_diseases.Enabled || genome.Genes.Count == 0)
            return false;

        var genomeId = genome.GetGenomeId();
        if (genomeId == "EMPTY" || carrier.Comp.VirusImmunities.Contains(genomeId))
            return false;

        if (genome.LegacyDisease is { } legacyDisease
            && carrier.Comp.PastDiseases.Contains(legacyDisease))
            return false;

        if (carrier.Comp.Viruses.Any(virus => virus.Genome.GetGenomeId() == genomeId))
            return false;

        var properties = genome.GetProperties(_prototype);
        var infectionChance = chance - carrier.Comp.DiseaseResist;
        if (!forced && (infectionChance <= 0f || !_random.Prob(Math.Clamp(infectionChance, 0f, 1f))))
            return false;

        if (!forced && carrier.Comp.Viruses.Count > 0)
        {
            var existing = carrier.Comp.Viruses[0];
            if (properties.Transmissibility <= existing.Properties.Resistance)
                return false;

            RemoveVirus(
                carrier.Comp,
                existing,
                addImmunity: false,
                syncBlood: false,
                removeDiseasedMarker: false);
        }

        var active = new ActiveVirus
        {
            Genome = genome.Clone(),
            Properties = properties,
        };

        InitializeSymptomStates(active);
        InitializeLegacyDiseases(active);
        carrier.Comp.Viruses.Add(active);
        EnsureComp<DiseasedComponent>(carrier.Owner);

        if (syncBlood)
            SynchronizeBlood(carrier.Owner, carrier.Comp);

        return true;
    }

    /// <summary>
    /// Maps the new five-stage virus progression onto the stage list of a
    /// classic disease. Single-stage diseases always use stage zero.
    /// </summary>
    public static int GetLegacyStage(DiseasePrototype legacy, int virusStage)
    {
        if (legacy.Stages.Count <= 1)
            return 0;

        var maxLegacyStage = legacy.Stages.Count - 1;
        var progress = Math.Clamp((virusStage - 1) / 4f, 0f, 1f);
        return Math.Min(
            (int) MathF.Floor(progress * maxLegacyStage + 0.5f),
            maxLegacyStage);
    }

    /// <summary>
    /// Looks for a classic-disease symptom package for a legacy prototype.
    /// </summary>
    public bool TryCreateLegacyGenome(DiseasePrototype disease, out VirusGenome genome)
    {
        var legacySymptoms = GetLegacySymptoms();
        if (!legacySymptoms.TryGetValue(disease.ID, out var symptomId))
        {
            genome = default!;
            return false;
        }

        genome = new VirusGenome(new[] { new VirusGene(symptomId) })
        {
            LegacyDisease = disease.ID,
        };
        return true;
    }

    private Dictionary<string, ProtoId<VirusSymptomPrototype>> GetLegacySymptoms()
    {
        if (_legacySymptoms != null)
            return _legacySymptoms;

        _legacySymptoms = new Dictionary<string, ProtoId<VirusSymptomPrototype>>();
        foreach (var symptom in _prototype.EnumeratePrototypes<VirusSymptomPrototype>())
        {
            if (symptom.LegacyDisease is { } legacy)
                _legacySymptoms[legacy.Id] = symptom.ID;
        }

        return _legacySymptoms;
    }

    private void InitializeLegacyDiseases(ActiveVirus active)
    {
        active.LegacyDiseases.Clear();
        foreach (var gene in active.Genome.Genes)
        {
            if (!_prototype.TryIndex(gene.Symptom, out var symptom)
                || symptom.LegacyDisease is not { } legacyId
                || active.LegacyDiseases.ContainsKey(legacyId.Id)
                || !_prototype.TryIndex(legacyId, out var legacy))
                continue;

            active.LegacyDiseases[legacyId.Id] = _serialization.CreateCopy(legacy, notNullableOverride: true);
        }
    }

    /// <summary>
    /// Queues a legacy/reagent cure for a virus strain until the end of the
    /// current update, so iterating carriers cannot be invalidated mid-tick.
    /// </summary>
    public bool QueueCure(Entity<DiseaseCarrierComponent> carrier, string diseaseId)
    {
        foreach (var virus in carrier.Comp.Viruses)
        {
            if (virus.LegacyDiseases.ContainsKey(diseaseId)
                || virus.Genome.GetGenomeId() == diseaseId)
            {
                _pendingCures.Add((carrier, diseaseId));
                return true;
            }
        }

        return false;
    }

    private void ProcessPendingCures()
    {
        if (_pendingCures.Count == 0)
            return;

        var pending = _pendingCures.ToList();
        _pendingCures.Clear();

        foreach (var (carrier, diseaseId) in pending)
        {
            if (!Exists(carrier.Owner))
                continue;

            for (var i = carrier.Comp.Viruses.Count - 1; i >= 0; i--)
            {
                var virus = carrier.Comp.Viruses[i];
                if (!virus.LegacyDiseases.ContainsKey(diseaseId)
                    && virus.Genome.GetGenomeId() != diseaseId)
                    continue;

                RemoveVirus(carrier.Comp, virus, addImmunity: true);
            }
        }
    }

    public void CureVirus(Entity<DiseaseCarrierComponent> carrier, ActiveVirus virus)
    {
        RemoveVirus(carrier.Comp, virus, addImmunity: true);
    }

    private void RemoveVirus(
        DiseaseCarrierComponent carrier,
        ActiveVirus virus,
        bool addImmunity,
        bool syncBlood = true,
        bool removeDiseasedMarker = true)
    {
        carrier.Viruses.Remove(virus);

        if (addImmunity)
        {
            if (!IsImmunityProof(virus.Genome))
                carrier.VirusImmunities.Add(virus.Genome.GetGenomeId());

            if (virus.Genome.LegacyDisease is { } legacy)
                carrier.PastDiseases.Add(legacy);
        }

        if (syncBlood)
            SynchronizeBlood(carrier.Owner, carrier);

        if (removeDiseasedMarker && carrier.Viruses.Count == 0 && carrier.Diseases.Count == 0)
            RemCompDeferred<DiseasedComponent>(carrier.Owner);
    }

    private bool IsImmunityProof(VirusGenome genome)
    {
        foreach (var gene in genome.Genes)
        {
            if (!gene.Neutered
                && _prototype.TryIndex(gene.Symptom, out var symptom)
                && symptom.ImmunityProof)
                return true;
        }

        return false;
    }

    private void InitializeSymptomStates(ActiveVirus active)
    {
        active.SymptomStates.Clear();
        foreach (var gene in active.Genome.Genes)
        {
            var delay = 2f;
            if (_prototype.TryIndex(gene.Symptom, out var symptom))
                delay = symptom.SymptomDelay;

            active.SymptomStates.Add(new VirusSymptomRuntime
            {
                Timer = delay,
            });
        }
    }

    private float GetSymptomDelay(VirusSymptomPrototype symptom)
    {
        var variation = Math.Clamp(symptom.DelayVariation, 0f, 1f);
        return MathF.Max(0.1f, symptom.SymptomDelay * (1f + (_random.NextFloat() * 2f - 1f) * variation));
    }

    private static (float Probability, float Potency) GetThresholdMultipliers(
        ActiveVirus virus,
        VirusSymptomPrototype symptom)
    {
        var probability = 1f;
        var potency = 1f;
        var properties = virus.Properties;

        foreach (var threshold in symptom.Thresholds)
        {
            var value = threshold.Stat switch
            {
                VirusStat.Resistance => properties.Resistance,
                VirusStat.Stealth => properties.Stealth,
                VirusStat.StageSpeed => properties.StageSpeed,
                VirusStat.Transmissibility => properties.Transmissibility,
                _ => 0,
            };

            if (value < threshold.Min)
                continue;

            probability *= threshold.ProbabilityMultiplier;
            potency *= threshold.PotencyMultiplier;
        }

        return (probability, potency);
    }

    private static float SeverityCycles(float severity)
    {
        // More severe strains take longer to shake off naturally; Spaceacillin
        // and vaccinations are the intended shortcuts for them.
        return severity switch
        {
            <= 1f => 40f,
            <= 2f => 70f,
            <= 3f => 100f,
            <= 4f => 130f,
            <= 5f => 160f,
            _ => 180f,
        };
    }

    public void SynchronizeBlood(EntityUid uid, DiseaseCarrierComponent carrier)
    {
        if (!TryGetBloodSolution(uid, out var solutionEntity, out var solution))
            return;

        HashSet<ProtoId<ReagentPrototype>>? bloodReagents = null;
        if (TryComp<BloodstreamComponent>(uid, out var bloodstream))
        {
            bloodReagents = bloodstream.BloodReferenceSolution.Contents
                .Select(quantity => quantity.Reagent.Prototype)
                .ToHashSet();
        }

        _syncingBlood = true;
        try
        {
            var genomes = carrier.Viruses.Select(virus => virus.Genome).ToList();
            if (VirusBloodHelper.SetGenomes(solution!, genomes, bloodReagents))
                _solutions.UpdateChemicals(solutionEntity, needsReactionsProcessing: false);
        }
        finally
        {
            _syncingBlood = false;
        }
    }

    private bool TryGetBloodSolution(
        EntityUid uid,
        out Entity<SolutionComponent> solutionEntity,
        out Solution? solution)
    {
        solutionEntity = default;
        solution = null;

        if (!TryComp<BloodstreamComponent>(uid, out var bloodstream)
            || !_solutions.ResolveSolution(
                uid,
                bloodstream.BloodSolutionName,
                ref bloodstream.BloodSolution,
                out solution)
            || bloodstream.BloodSolution is not { } resolved)
            return false;

        solutionEntity = resolved;
        return true;
    }
}
