using System.Linq;
using Content.Server.Backmen.Disease.Components;
using Content.Server.Backmen.Disease.Server;
using Content.Server.Backmen.Virology;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared.Backmen.Disease;
using Content.Shared.Backmen.Virology;
using Content.Shared.Backmen.Disease.Swab;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Materials;
using Content.Shared.Nutrition.Components;
using Content.Shared.Paper;
using Content.Shared.Power;
using Content.Shared.Tools.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server.Backmen.Disease;

public sealed partial class DiseaseDiagnosisSystem : EntitySystem
{
    [Dependency] private SharedDoAfterSystem _doAfterSystem = default!;
    [Dependency] private PopupSystem _popupSystem = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private InventorySystem _inventorySystem = default!;
    [Dependency] private PaperSystem _paperSystem = default!;
    [Dependency] private StationSystem _stationSystem = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _sharedSoundSystem = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SharedMaterialStorageSystem _storageSystem = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private VirusRegistrySystem _virusRegistry = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DiseaseSwabComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<DiseaseSwabComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<DiseaseDiagnoserComponent, AfterInteractUsingEvent>(OnAfterInteractUsing);
        SubscribeLocalEvent<DiseaseVaccineCreatorComponent, AfterInteractUsingEvent>(OnAfterInteractUsingVaccine);
        // Visuals
        SubscribeLocalEvent<DiseaseMachineComponent, PowerChangedEvent>(OnPowerChanged);
        // Private Events
        SubscribeLocalEvent<DiseaseDiagnoserComponent, DiseaseMachineFinishedEvent>(OnDiagnoserFinished);
        SubscribeLocalEvent<DiseaseSwabComponent, DiseaseSwabDoAfterEvent>(OnSwabDoAfter);
    }

    /// <summary>
    /// This handles running disease machines
    /// to handle their delay and visuals.
    /// </summary>
    public override void Update(float frameTime)
    {
        var q = EntityQueryEnumerator<DiseaseMachineRunningComponent, DiseaseMachineComponent>();
        while (q.MoveNext(out var owner, out _, out var diseaseMachine))
        {
            diseaseMachine.Accumulator += frameTime;

            if (diseaseMachine.Accumulator >= diseaseMachine.Delay)
            {
                diseaseMachine.Accumulator -= diseaseMachine.Delay;
                var ev = new DiseaseMachineFinishedEvent(diseaseMachine, true);
                RaiseLocalEvent(owner, ev);
                if (ev.Dequeue)
                    RemCompDeferred<DiseaseMachineRunningComponent>(owner);
            }
        }
    }

    ///
    /// Event Handlers
    ///
    /// <summary>
    /// This handles using swabs on other people
    /// and checks that the swab isn't already used
    /// and the other person's mouth is accessible
    /// and then adds a random disease from that person
    /// to the swab if they have any
    /// </summary>
    private void OnAfterInteract(EntityUid uid, DiseaseSwabComponent swab, ref AfterInteractEvent args)
    {
        if (args.Target == null || !args.CanReach || !HasComp<DiseaseCarrierComponent>(args.Target))
            return;

        if (swab.Used)
        {
            _popupSystem.PopupEntity(Loc.GetString("swab-already-used"), args.User, args.User);
            return;
        }

        if (_inventorySystem.TryGetSlotEntity(args.Target.Value, "mask", out var maskUid) &&
            TryComp<IngestionBlockerComponent>(maskUid, out var blocker) &&
            blocker.Enabled)
        {
            _popupSystem.PopupEntity(Loc.GetString("swab-mask-blocked",
                    ("target", Identity.Entity(args.Target.Value, EntityManager)),
                    ("mask", maskUid)),
                args.User,
                args.User);
            return;
        }

        _doAfterSystem.TryStartDoAfter(new DoAfterArgs(EntityManager,
            args.User,
            swab.SwabDelay,
            new DiseaseSwabDoAfterEvent(),
            uid,
            target: args.Target,
            used: uid)
        {
            BreakOnMove = true,
            NeedHand = true
        });
    }

    /// <summary>
    /// This handles the disease diagnoser machine up
    /// until it's turned on. It has some slight
    /// differences in checks from the vaccinator.
    /// </summary>
    private void OnAfterInteractUsing(EntityUid uid, DiseaseDiagnoserComponent component, AfterInteractUsingEvent args)
    {
        var machine = Comp<DiseaseMachineComponent>(uid);
        if (args.Handled || !args.CanReach)
            return;

        if (HasComp<DiseaseMachineRunningComponent>(uid) || !this.IsPowered(uid, EntityManager))
            return;

        if (!HasComp<HandsComponent>(args.User) ||
            HasComp<ToolComponent>(args.Used)) // Don't want to accidentally breach wrenching or whatever
            return;

        DiseasePrototype? disease = null;
        VirusGenome? virus = null;
        var consumeSwab = false;
        var isValidSample = false;

        if (TryComp<DiseaseSwabComponent>(args.Used, out var swab))
        {
            if (!swab.Used)
            {
                _popupSystem.PopupEntity(
                    Loc.GetString("diagnoser-cant-use-swab", ("machine", uid), ("swab", args.Used)),
                    uid,
                    args.User);
                return;
            }

            consumeSwab = true;
            disease = swab.Disease;
            virus = swab.VirusGenome?.Clone();
            isValidSample = true;
        }
        else
        {
            foreach (var (_, solution) in _solutionContainer.EnumerateSolutions(args.Used))
            {
                var genomes = VirusBloodHelper.CollectGenomes(solution.Comp.Solution);
                if (genomes.Count == 0)
                    continue;

                virus = genomes[0];
                isValidSample = true;
                break;
            }
        }

        if (!isValidSample)
        {
            _popupSystem.PopupEntity(Loc.GetString("diagnoser-cant-use-swab", ("machine", uid), ("swab", args.Used)),
                uid,
                args.User);
            return;
        }

        args.Handled = true;

        _popupSystem.PopupEntity(
            Loc.GetString("machine-insert-item", ("machine", uid), ("item", args.Used), ("user", args.User)),
            uid,
            args.User);


        machine.Disease = disease;
        machine.VirusGenome = virus;
        if (consumeSwab)
            QueueDel(args.Used);

        EnsureComp<DiseaseMachineRunningComponent>(uid);
        UpdateAppearance(uid, true, true);
        _sharedSoundSystem.PlayPvs("/Audio/Machines/diagnoser_printing.ogg", uid);
    }

    /// <summary>
    /// This handles the vaccinator machine up
    /// until it's turned on. It has some slight
    /// differences in checks from the diagnoser.
    /// </summary>
    private void OnAfterInteractUsingVaccine(EntityUid uid,
        DiseaseVaccineCreatorComponent component,
        AfterInteractUsingEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        if (HasComp<DiseaseMachineRunningComponent>(uid) || !this.IsPowered(uid, EntityManager))
            return;

        if (!HasComp<HandsComponent>(args.User) ||
            HasComp<ToolComponent>(args.Used)) //This check ensures tools don't break without yaml ordering jank
            return;

        DiseasePrototype? disease = null;
        VirusGenome? virus = null;
        var consumeSample = false;

        if (TryComp<DiseaseSwabComponent>(args.Used, out var swab))
        {
            if ((swab.Disease == null && swab.VirusGenome == null)
                || (swab.Disease != null && !swab.Disease.Infectious && swab.VirusGenome == null))
            {
                _popupSystem.PopupEntity(
                    Loc.GetString("diagnoser-cant-use-swab", ("machine", uid), ("swab", args.Used)),
                    uid,
                    args.User);
                return;
            }

            disease = swab.Disease;
            virus = swab.VirusGenome?.Clone();
            consumeSample = true;
        }
        else
        {
            foreach (var (_, solution) in _solutionContainer.EnumerateSolutions(args.Used))
            {
                var genomes = VirusBloodHelper.CollectGenomes(solution.Comp.Solution);
                if (genomes.Count == 0)
                    continue;

                virus = genomes[0].Clone();
                break;
            }

            if (virus == null)
            {
                _popupSystem.PopupEntity(
                    Loc.GetString("diagnoser-cant-use-swab", ("machine", uid), ("swab", args.Used)),
                    uid,
                    args.User);
                return;
            }
        }

        if (!_storageSystem.CanChangeMaterialAmount(uid, "Biomass", (0 - component.BiomassCost)))
        {
            _popupSystem.PopupEntity(Loc.GetString("diagnoser-chat-error", ("units", component.BiomassCost)),
                uid,
                args.User);

            return;
        }


        args.Handled = true;

        _popupSystem.PopupEntity(
            Loc.GetString("machine-insert-item", ("machine", uid), ("item", args.Used), ("user", args.User)),
            uid,
            args.User);

        var machine = Comp<DiseaseMachineComponent>(uid);
        machine.VirusGenome = virus;
        machine.Disease = virus == null ? disease : null;
        if (consumeSample)
            QueueDel(args.Used);

        EnsureComp<DiseaseMachineRunningComponent>(uid);
        UpdateAppearance(uid, true, true);
        _sharedSoundSystem.PlayPvs("/Audio/Machines/vaccinator_running.ogg", uid);
    }

    /// <summary>
    /// This handles swab examination text
    /// so you can tell if they are used or not.
    /// </summary>
    private void OnExamined(EntityUid uid, DiseaseSwabComponent swab, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (swab.Used)
            args.PushMarkup(Loc.GetString("swab-used"));
        else
            args.PushMarkup(Loc.GetString("swab-unused"));
    }

    /// <summary>
    /// This assembles a disease report
    /// With its basic details and
    /// specific cures (i.e. not spaceacillin).
    /// The cure resist field tells you how
    /// effective spaceacillin etc will be.
    /// </summary>
    private FormattedMessage AssembleDiseaseReport(DiseasePrototype disease)
    {
        FormattedMessage report = new();
        var diseaseName = Loc.GetString(disease.Name);
        report.AddMarkup(Loc.GetString("diagnoser-disease-report-name", ("disease", diseaseName)));
        report.PushNewline();

        if (disease.Infectious)
        {
            report.AddMarkup(Loc.GetString("diagnoser-disease-report-infectious"));
            report.PushNewline();
        }
        else
        {
            report.AddMarkup(Loc.GetString("diagnoser-disease-report-not-infectious"));
            report.PushNewline();
        }

        string cureResistLine = string.Empty;
        cureResistLine += disease.CureResist switch
        {
            < 0f => Loc.GetString("diagnoser-disease-report-cureresist-none"),
            <= 0.05f => Loc.GetString("diagnoser-disease-report-cureresist-low"),
            <= 0.14f => Loc.GetString("diagnoser-disease-report-cureresist-medium"),
            _ => Loc.GetString("diagnoser-disease-report-cureresist-high")
        };
        report.AddMarkup(cureResistLine);
        report.PushNewline();

        // Add Cures
        if (disease.Cures.Count == 0)
        {
            report.AddMarkup(Loc.GetString("diagnoser-no-cures"));
        }
        else
        {
            report.PushNewline();
            report.AddMarkup(Loc.GetString("diagnoser-cure-has"));
            report.PushNewline();

            foreach (var cure in disease.Cures)
            {
                report.AddMarkup(cure.CureText());
                report.PushNewline();
            }
        }

        return report;
    }

    public bool ServerHasDisease(Entity<DiseaseServerComponent> server, DiseasePrototype disease)
    {
        return server.Comp.Diseases.Any(serverDisease => serverDisease.ID == disease.ID);
    }

    ///
    /// Appearance stuff
    ///
    /// <summary>
    /// Appearance helper function to
    /// set the component's power and running states.
    /// </summary>
    public void UpdateAppearance(EntityUid uid, bool isOn, bool isRunning)
    {
        if (!TryComp<AppearanceComponent>(uid, out var appearance))
            return;

        _appearance.SetData(uid, DiseaseMachineVisuals.IsOn, isOn, appearance);
        _appearance.SetData(uid, DiseaseMachineVisuals.IsRunning, isRunning, appearance);
    }

    /// <summary>
    /// Makes sure the machine is visually off/on.
    /// </summary>
    private void OnPowerChanged(EntityUid uid, DiseaseMachineComponent component, ref PowerChangedEvent args)
    {
        UpdateAppearance(uid, args.Powered, false);
    }

    /// <summary>
    /// Copies a disease prototype to the swab
    /// after the doafter completes.
    /// </summary>
    private void OnSwabDoAfter(EntityUid uid, DiseaseSwabComponent component, DoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !TryComp<DiseaseCarrierComponent>(args.Args.Target, out var carrier) ||
            !TryComp<DiseaseSwabComponent>(args.Args.Used, out var swab))
            return;

        swab.Used = true;
        _popupSystem.PopupEntity(
            Loc.GetString("swab-swabbed", ("target", Identity.Entity(args.Args.Target.Value, EntityManager))),
            args.Args.Target.Value,
            args.Args.User);

        var diseaseCount = carrier.Diseases.Count;
        var virusCount = carrier.Viruses.Count;
        if (diseaseCount + virusCount == 0)
            return;

        if (_random.Next(diseaseCount + virusCount) < diseaseCount)
            swab.Disease = _random.Pick(carrier.Diseases);
        else
            swab.VirusGenome = _random.Pick(carrier.Viruses).Genome.Clone();
    }

    /// <summary>
    /// Prints a diagnostic report with its findings.
    /// Also cancels the animation.
    /// </summary>
    private void OnDiagnoserFinished(EntityUid uid,
        DiseaseDiagnoserComponent component,
        DiseaseMachineFinishedEvent args)
    {
        var isPowered = this.IsPowered(uid, EntityManager);
        UpdateAppearance(uid, isPowered, false);
        // spawn a piece of paper.
        var printed = Spawn(args.Machine.MachineOutput, Transform(uid).Coordinates);

        if (!TryComp<PaperComponent>(printed, out var paper))
            return;

        string reportTitle;
        FormattedMessage contents = new();
        if (args.Machine.VirusGenome != null)
        {
            var virus = args.Machine.VirusGenome;
            reportTitle = Loc.GetString("diagnoser-virus-report", ("virus", _virusRegistry.GetName(virus)));
            contents = AssembleVirusReport(virus);

            if (!RegisterVirusOnStation(uid, virus)
                && component.RewardedVirusGenomes.Add(virus.GetGenomeId()))
                Spawn(ResearchDisk5000, Transform(uid).Coordinates);
        }
        else if (args.Machine.Disease != null)
        {
            var diseaseName = Loc.GetString(args.Machine.Disease.Name);
            reportTitle = Loc.GetString("diagnoser-disease-report", ("disease", diseaseName));
            contents = AssembleDiseaseReport(args.Machine.Disease);

            var known = false;

            var q = EntityQueryEnumerator<DiseaseServerComponent>();
            while (q.MoveNext(out var owner, out var server))
            {
                if (_stationSystem.GetOwningStation(owner) != _stationSystem.GetOwningStation(uid))
                    continue;

                if (ServerHasDisease((owner, server), args.Machine.Disease))
                {
                    known = true;
                }
                else
                {
                    server.Diseases.Add(args.Machine.Disease);
                }
            }

            if (!known)
            {
                Spawn(ResearchDisk5000, Transform(uid).Coordinates);
            }
        }
        else
        {
            reportTitle = Loc.GetString("diagnoser-disease-report-none");
            contents.AddMarkup(Loc.GetString("diagnoser-disease-report-none-contents"));
        }

        _metaData.SetEntityName(printed, reportTitle);

        _paperSystem.SetContent((printed, EnsureComp<PaperComponent>(printed)), contents.ToMarkup());
    }

    private bool RegisterVirusOnStation(EntityUid machine, VirusGenome genome)
    {
        var known = false;
        var genomeId = genome.GetGenomeId();

        var query = EntityQueryEnumerator<DiseaseServerComponent>();
        while (query.MoveNext(out var owner, out var server))
        {
            if (_stationSystem.GetOwningStation(owner) != _stationSystem.GetOwningStation(machine))
                continue;

            if (server.VirusGenomes.Any(existing => existing.GetGenomeId() == genomeId))
            {
                known = true;
                continue;
            }

            server.VirusGenomes.Add(genome.Clone());
        }

        return known;
    }

    private FormattedMessage AssembleVirusReport(VirusGenome genome)
    {
        FormattedMessage report = new();
        var properties = genome.GetProperties(_prototypeManager);
        var routes = VirusGenomeEvaluator.GetTransmissionRoutes(genome, _prototypeManager);
        var routeNames = new List<string>
        {
            Loc.GetString("diagnoser-virus-route-blood"),
        };

        if (routes.HasFlag(VirusTransmissionRoutes.Contact))
            routeNames.Add(Loc.GetString("diagnoser-virus-route-contact"));
        if (routes.HasFlag(VirusTransmissionRoutes.Air))
            routeNames.Add(Loc.GetString("diagnoser-virus-route-air"));

        report.AddMarkup(Loc.GetString("diagnoser-virus-report-name", ("virus", _virusRegistry.GetName(genome))));
        report.PushNewline();
        report.AddMarkup(Loc.GetString("diagnoser-virus-report-routes",
            ("routes", string.Join(", ", routeNames))));
        report.PushNewline();
        var dangerKey = properties.Severity switch
        {
            <= 1.5f => "diagnoser-virus-danger-mild",
            <= 2.5f => "diagnoser-virus-danger-moderate",
            <= 3.5f => "diagnoser-virus-danger-serious",
            _ => "diagnoser-virus-danger-severe",
        };
        report.AddMarkup(Loc.GetString("diagnoser-virus-report-danger",
            ("danger", Loc.GetString(dangerKey))));
        report.PushNewline();
        report.AddMarkup(Loc.GetString("diagnoser-virus-report-protection",
            ("advice", Loc.GetString("diagnoser-virus-protection-advice"))));
        report.PushNewline();
        report.PushNewline();
        report.AddMarkup(Loc.GetString("diagnoser-virus-report-symptoms"));

        if (genome.Genes.Count == 0)
        {
            report.PushNewline();
            report.AddMarkup(Loc.GetString("diagnoser-virus-report-no-symptoms"));
        }
        else foreach (var gene in genome.Genes)
        {
            if (!_prototypeManager.TryIndex(gene.Symptom, out var symptom))
                continue;

            report.PushNewline();
            report.AddMarkup(Loc.GetString(
                gene.Neutered
                    ? "diagnoser-virus-symptom-neutered"
                    : "diagnoser-virus-symptom",
                ("symptom", Loc.GetString(symptom.Name)),
                ("description", Loc.GetString(symptom.Description))));

            if (!gene.Neutered
                && symptom.CureReagent is { } cure
                && cure.Id != "Spaceacillin")
            {
                report.PushNewline();
                var cureName = Loc.TryGetString($"reagent-name-{cure.Id}", out var localized)
                    ? localized
                    : cure.Id;
                report.AddMarkup(Loc.GetString("diagnoser-virus-symptom-cure", ("cure", cureName)));
            }

            if (gene.Neutered || symptom.Thresholds.Count == 0)
                continue;

            var thresholds = new List<string>();
            foreach (var threshold in symptom.Thresholds)
            {
                thresholds.Add(Loc.GetString(
                    "diagnoser-virus-threshold-entry",
                    ("stat", Loc.GetString($"diagnoser-virus-stat-{threshold.Stat.ToString().ToLowerInvariant()}")),
                    ("min", threshold.Min)));
            }

            report.PushNewline();
            report.AddMarkup(Loc.GetString(
                "diagnoser-virus-thresholds",
                ("thresholds", string.Join(", ", thresholds))));
        }

        var legacyCures = CollectLegacyCures(genome);
        report.PushNewline();
        report.PushNewline();
        report.AddMarkup(Loc.GetString("diagnoser-virus-report-treatment"));
        report.PushNewline();

        foreach (var cure in legacyCures)
        {
            report.AddMarkup(Loc.GetString("diagnoser-virus-treatment-legacy", ("cure", cure)));
            report.PushNewline();
        }

        report.AddMarkup(Loc.GetString("diagnoser-virus-treatment-common"));
        report.PushNewline();
        report.AddMarkup(Loc.GetString("diagnoser-virus-report-immunity"));
        report.PushNewline();
        report.PushNewline();
        report.AddMarkup(Loc.GetString("diagnoser-virus-report-details",
            ("resistance", properties.Resistance),
            ("stealth", properties.Stealth),
            ("stageSpeed", properties.StageSpeed),
            ("transmissibility", properties.Transmissibility)));

        return report;
    }

    private List<string> CollectLegacyCures(VirusGenome genome)
    {
        var cures = new List<string>();
        foreach (var gene in genome.Genes)
        {
            if (gene.Neutered
                || !_prototypeManager.TryIndex(gene.Symptom, out var symptom)
                || symptom.LegacyDisease is not { } legacyId
                || !_prototypeManager.TryIndex(legacyId, out var legacy))
                continue;

            foreach (var cure in legacy.Cures)
            {
                var text = cure.CureText();
                if (!string.IsNullOrWhiteSpace(text) && !cures.Contains(text))
                    cures.Add(text);
            }
        }

        return cures;
    }

    private readonly EntProtoId ResearchDisk5000 = "ResearchDisk5000";
}
