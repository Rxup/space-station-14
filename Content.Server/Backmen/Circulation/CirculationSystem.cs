using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Circulation;
using Content.Shared.Backmen.Surgery.Body.Organs;
using Content.Shared.Backmen.Surgery.Consciousness;
using Content.Shared.Backmen.Surgery.Consciousness.Components;
using Content.Shared.Backmen.Surgery.Consciousness.Systems;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Shared.Timing;

namespace Content.Server.Backmen.Circulation;

/// <summary>
/// Drives blood pressure from the amount of fluid in the bloodstream and the
/// current state of the heart. Blood and reagents themselves remain in the
/// ordinary bloodstream solution, so metabolism and transfusions keep working.
/// </summary>
public sealed partial class CirculationSystem : EntitySystem
{
    private const float NormalPulse = 70f;
    private const float NormalMeanPressure = 100f;
    private const float NormalPulsePressure = 40f;
    private const float ShockSystolicThreshold = 90f;
    private const float ShockSeverityRange = 70f;
    private const float MaxHypotensionLoss = 0.65f;
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private BkmBodySharedSystem _body = default!;
    [Dependency] private ConsciousnessSystem _consciousness = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CirculationComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<CirculationComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextUpdate = _timing.CurTime + UpdateInterval;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CirculationComponent, BloodstreamComponent>();
        while (query.MoveNext(out var uid, out var circulation, out var bloodstream))
        {
            if (Paused(uid) || now < circulation.NextUpdate)
                continue;

            circulation.NextUpdate = now + UpdateInterval;

            if (!circulation.UsesHeart
                && HasComp<BodyComponent>(uid)
                && _body.TryGetBodyOrganEntityComps<HeartComponent>((uid, null), out _))
            {
                circulation.UsesHeart = true;
            }

            // A body that never had a heart (for example a slime person) and
            // non-body mobs with a bloodstream still depend on blood volume.
            // Bodies whose heart was removed had UsesHeart set and stay in
            // circulatory arrest because GetHeartFactor returns zero.
            var heartFactor = circulation.UsesHeart && HasComp<BodyComponent>(uid)
                ? GetHeartFactor(uid)
                : 1f;
            UpdatePressure(uid, circulation, bloodstream, heartFactor);
            Dirty(uid, circulation);
        }
    }

    private void UpdatePressure(
        EntityUid uid,
        CirculationComponent circulation,
        BloodstreamComponent bloodstream,
        float heartFactor)
    {
        if (!TryGetCirculatingVolumeFraction(uid, bloodstream, out var volumeFraction))
        {
            circulation.SystolicPressure = float.NaN;
            circulation.DiastolicPressure = float.NaN;
            circulation.PulseRate = float.NaN;
            circulation.CardiacOutput = float.NaN;
            circulation.Perfusion = float.NaN;
            ClearHypotension(uid);
            return;
        }

        var volumeFactor = MathF.Sqrt(Math.Clamp(volumeFraction, 0f, 1.5f));
        var cardiacOutput = heartFactor * volumeFactor;

        var meanPressure = NormalMeanPressure * cardiacOutput;
        var pulsePressure = NormalPulsePressure * cardiacOutput;
        var systolic = meanPressure + pulsePressure * 0.5f;
        var diastolic = MathF.Max(0f, meanPressure - pulsePressure * 0.5f);

        // Low circulating volume triggers a compensatory tachycardia while the
        // heart is still able to respond.
        var pulse = heartFactor > 0f
            ? NormalPulse + Math.Clamp(1f - volumeFraction, 0f, 1f) * 70f * heartFactor
            : 0f;

        circulation.SystolicPressure = systolic;
        circulation.DiastolicPressure = diastolic;
        circulation.PulseRate = pulse;
        circulation.CardiacOutput = cardiacOutput;
        circulation.Perfusion = Math.Clamp(cardiacOutput, 0f, 1f);

        ApplyHypotension(uid, systolic);
    }

    private float GetHeartFactor(EntityUid uid)
    {
        if (!_body.TryGetBodyOrganEntityComps<HeartComponent>((uid, null), out var hearts))
            return 0f;

        var best = 0f;
        foreach (var heart in hearts)
        {
            var organ = heart.Comp2;
            if (!organ.Enabled || organ.OrganSeverity == OrganSeverity.Destroyed || organ.IntegrityCap <= 0)
                continue;

            var factor = Math.Clamp((float) (organ.OrganIntegrity / organ.IntegrityCap), 0f, 1f);
            best = MathF.Max(best, factor);
        }

        return best;
    }

    private bool TryGetCirculatingVolumeFraction(
        EntityUid uid,
        BloodstreamComponent bloodstream,
        out float fraction)
    {
        fraction = 0f;
        var referenceVolume = (float) bloodstream.BloodReferenceSolution.Volume;
        if (referenceVolume <= 0f)
            return false;

        var solutionEnt = bloodstream.BloodSolution;
        if (!_solutions.ResolveSolution(
                uid,
                bloodstream.BloodSolutionName,
                ref solutionEnt,
                out var bloodSolution))
        {
            return false;
        }

        // TemporarySolution is blood that already left circulation and is
        // waiting to spill, so only the circulating bloodstream counts.
        fraction = bloodSolution.Volume.Float() / referenceVolume;
        return true;
    }

    private void ApplyHypotension(EntityUid uid, float systolic)
    {
        if (!TryComp<ConsciousnessComponent>(uid, out var consciousnessComp))
            return;

        if (!float.IsFinite(systolic))
        {
            ClearHypotension(uid);
            return;
        }

        var severity = Math.Clamp(
            (ShockSystolicThreshold - systolic) / ShockSeverityRange,
            0f,
            1f);

        if (severity <= 0f)
        {
            ClearHypotension(uid);
            return;
        }

        if (!_consciousness.TryGetNerveSystem((uid, consciousnessComp), out _))
            return;

        // The body is the stable modifier owner: replacing the brain must not
        // leave an old hypotension penalty keyed to the removed organ.
        var change = -consciousnessComp.Cap * MaxHypotensionLoss * severity;
        _consciousness.SetConsciousnessModifier(
            (uid, consciousnessComp),
            uid,
            change,
            ConsciousnessModifierIds.Hypotension,
            ConsciousnessModType.Generic);
    }

    private void ClearHypotension(EntityUid uid)
    {
        if (!TryComp<ConsciousnessComponent>(uid, out var consciousnessComp))
            return;

        _consciousness.RemoveConsciousnessModifier(
            (uid, consciousnessComp),
            uid,
            ConsciousnessModifierIds.Hypotension);
    }
}
