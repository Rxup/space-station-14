// start-backmen: death-recap
using System.Linq;
using System.Text;
using Content.Shared.Backmen.Body;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Body.Organs;
using Content.Shared.Backmen.Surgery.Consciousness;
using Content.Shared.Backmen.Surgery.Consciousness.Components;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
// end-backmen: death-recap
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.Explosion;
using Content.Shared.FixedPoint;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Robust.Shared.Prototypes;
// start-backmen: death-recap
using Robust.Shared.Timing;
// end-backmen: death-recap

namespace Content.Shared.GhostTypes;

public sealed partial class StoreDamageTakenOnMindSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    // start-backmen: death-recap
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedBloodstreamSystem _bloodstream = default!;
    [Dependency] private BkmBodySharedSystem _body = default!;

    /// <summary>
    /// How many hits are kept on the component. The recap shows only the last few.
    /// </summary>
    public const int MaxStoredHits = 8;

    /// <summary>
    /// How many of the most recent hits are shown to the player.
    /// </summary>
    public const int MaxDisplayedHits = 5;

    private const string BloodlossIdentifier = "Bloodloss";
    private const string DeathThresholdIdentifier = "DeathThreshold";
    private const string ExplosionCause = "Explosion";
    // end-backmen: death-recap

    public override void Initialize()
    {
        SubscribeLocalEvent<StoreDamageTakenOnMindComponent, DestructionEventArgs>(SaveBodyOnGib);
        SubscribeLocalEvent<StoreDamageTakenOnMindComponent, MobStateChangedEvent>(SaveBodyOnThreshold);
        SubscribeLocalEvent<StoreDamageTakenOnMindComponent, BeforeExplodeEvent>(DeathByExplosion);
    }

    /// <summary>
    /// Saves the damage of a player body inside their MindComponent after a DestructionEventArgs
    /// </summary>
    private void SaveBodyOnGib(Entity<StoreDamageTakenOnMindComponent> ent, ref DestructionEventArgs args)
    {
        SaveBody(ent.Owner);
        // start-backmen: death-recap
        SaveDeathCause(ent.Owner);
        // end-backmen: death-recap
    }

    /// <summary>
    /// Saves the damage of a player body inside their MindComponent after a damage threshold event
    /// </summary>
    private void SaveBodyOnThreshold(Entity<StoreDamageTakenOnMindComponent> ent, ref MobStateChangedEvent args)
    {
        // start-backmen: death-recap
        if (args.NewMobState == MobState.Dead)
        {
            SaveBody(ent.Owner);
            SaveDeathCause(ent.Owner);
            return;
        }

        ClearSpecialCause(ent);

        // A new life starts from a clean recap: previous hits must not leak into the next death.
        if (args.NewMobState == MobState.Alive)
            ClearRecap(ent.Owner);

        SaveBody(ent.Owner);
        // end-backmen: death-recap
    }

    private void DeathByExplosion(Entity<StoreDamageTakenOnMindComponent> ent, ref BeforeExplodeEvent args)
    {
        // start-backmen: death-recap
        SaveSpecialCauseOfDeath(ent, ExplosionCause);
        // end-backmen: death-recap
    }

    /// <summary>
    /// Gets an entity Mind and stores it's current body damages inside of it's LastBodyDamageComponent
    /// </summary>
    private void SaveBody(EntityUid ent)
    {
        if (!TryComp<DamageableComponent>(ent, out var damageable)
            || !TryComp<MindContainerComponent>(ent, out var mindContainer)
            || !HasComp<MindComponent>(mindContainer.Mind))
            return;

        EnsureComp<LastBodyDamageComponent>(mindContainer.Mind.Value, out var storedDamage);

        var protoDict = new Dictionary<ProtoId<DamageGroupPrototype>, FixedPoint2>();
        foreach (var stringDict in _damageable.GetDamagePerGroup((ent, damageable)))  // Translates the strings into ProtoId's before saving the Dictionary
        {
            if (!_proto.TryIndex(stringDict.Key, out DamageGroupPrototype? proto))
                continue;
            protoDict.TryAdd(proto, stringDict.Value);
        }

        storedDamage.DamagePerGroup = protoDict;
        storedDamage.Damage = _damageable.GetAllDamage((ent, damageable));
        Dirty(mindContainer.Mind.Value, storedDamage);
    }

    /// <summary>
    /// Saves an specific cause of death inside of an entity LastBodyDamageComponent
    /// </summary>
    private void SaveSpecialCauseOfDeath(EntityUid ent, ProtoId<SpecialCauseOfDeathPrototype> cause)
    {
        if (!TryComp<MindContainerComponent>(ent, out var mindContainer)
            || !HasComp<MindComponent>(mindContainer.Mind))
            return;

        EnsureComp<LastBodyDamageComponent>(mindContainer.Mind.Value, out var storedDamage);

        storedDamage.SpecialCauseOfDeath = cause;
        Dirty(mindContainer.Mind.Value, storedDamage);
    }

    /// <summary>
    /// Clears the specific cause of death of an entity LastBodyDamageComponent
    /// </summary>
    private void ClearSpecialCause(EntityUid ent)
    {
        if (!TryComp<MindContainerComponent>(ent, out var mindContainer)
            || !HasComp<MindComponent>(mindContainer.Mind))
            return;

        EnsureComp<LastBodyDamageComponent>(mindContainer.Mind.Value, out var storedDamage);

        storedDamage.SpecialCauseOfDeath = null;
        Dirty(mindContainer.Mind.Value, storedDamage);
    }

    // start-backmen: death-recap
    /// <summary>
    /// Classifies the death from the state of the body at the moment of death, then stores it on the mind.
    /// This never touches the pre-existing ghost sprite fields.
    /// </summary>
    private void SaveDeathCause(EntityUid ent)
    {
        if (!TryComp<MindContainerComponent>(ent, out var mindContainer)
            || !HasComp<MindComponent>(mindContainer.Mind))
            return;

        var mind = mindContainer.Mind.Value;
        EnsureComp<LastBodyDamageComponent>(mind, out var storedDamage);

        var (cause, detail) = GetDeathCause(ent, storedDamage);
        storedDamage.CauseOfDeath = cause;
        storedDamage.CauseDetail = detail;
        storedDamage.DeathTime = (float) _timing.CurTime.TotalSeconds;
        Dirty(mind, storedDamage);
    }

    /// <summary>
    /// Priority rules:
    /// explosion &gt; lost required body part / destroyed vital organ &gt; dominant loss of
    /// consciousness from bloodloss &gt; dominant loss from asphyxiation &gt; low blood level
    /// fallback &gt; recent hits (trauma) &gt; unknown.
    /// </summary>
    private (DeathRecapCause Cause, string? Detail) GetDeathCause(EntityUid body, LastBodyDamageComponent storedDamage)
    {
        if (storedDamage.SpecialCauseOfDeath == ExplosionCause)
            return (DeathRecapCause.Explosion, null);

        if (TryComp<ConsciousnessComponent>(body, out var consciousness))
        {
            foreach (var (identifier, required) in consciousness.RequiredConsciousnessParts)
            {
                if (!required.Item2 || !required.Item3)
                    continue;

                return (DeathRecapCause.VitalOrgan, identifier switch
                {
                    "nerveSystem" => "brain",
                    "chest" => "chest",
                    "head" => "head",
                    _ => identifier,
                });
            }
        }

        if (HasDestroyedOrgan<HeartComponent>(body))
            return (DeathRecapCause.Heart, "heart");

        if (HasDestroyedOrgan<LungComponent>(body))
            return (DeathRecapCause.VitalOrgan, "lungs");

        if (TryComp<ConsciousnessComponent>(body, out consciousness))
        {
            var (bloodloss, asphyxiation, other) = GetConsciousnessLoss(consciousness);

            if (bloodloss > FixedPoint2.Zero || asphyxiation > FixedPoint2.Zero)
            {
                if (bloodloss >= asphyxiation && bloodloss >= other)
                    return (DeathRecapCause.Bloodloss, null);

                if (asphyxiation > FixedPoint2.Zero && asphyxiation >= bloodloss && asphyxiation >= other)
                    return (DeathRecapCause.Asphyxiation, null);
            }
        }

        if (TryComp<BloodstreamComponent>(body, out var bloodstream)
            && _bloodstream.GetBloodLevel((body, bloodstream)) <= (float) bloodstream.LethalBloodlossThreshold)
            return (DeathRecapCause.Bloodloss, null);

        if (storedDamage.RecentHits.Count > 0)
            return (DeathRecapCause.Trauma, null);

        return (DeathRecapCause.Unknown, null);
    }

    private static (FixedPoint2 Bloodloss, FixedPoint2 Asphyxiation, FixedPoint2 Other)
        GetConsciousnessLoss(ConsciousnessComponent consciousness)
    {
        var bloodloss = FixedPoint2.Zero;
        var asphyxiation = FixedPoint2.Zero;
        var other = FixedPoint2.Zero;

        foreach (var ((_, identifier), modifier) in consciousness.Modifiers)
        {
            if (modifier.Change >= FixedPoint2.Zero || identifier == DeathThresholdIdentifier)
                continue;

            var loss = -modifier.Change;
            if (identifier == BloodlossIdentifier)
                bloodloss += loss;
            else if (identifier == ConsciousnessModifierIds.Asphyxiation)
                asphyxiation += loss;
            else
                other += loss;
        }

        return (bloodloss, asphyxiation, other);
    }

    private bool HasDestroyedOrgan<T>(EntityUid body) where T : IComponent
    {
        foreach (var organ in _body.GetBodyOrganEntityComps<T>(body))
        {
            if (organ.Comp2.OrganSeverity == OrganSeverity.Destroyed
                || HasComp<DestroyedOrganComponent>(organ.Owner))
                return true;
        }

        return false;
    }

    private void ClearRecap(EntityUid ent)
    {
        if (!TryComp<MindContainerComponent>(ent, out var mindContainer)
            || mindContainer.Mind is not { } mind)
            return;

        ResetRecap(mind);
    }

    /// <summary>
    /// Drops the stored hit history and death cause for a mind. Used when a fresh life starts
    /// so the previous death does not leak into the next one.
    /// </summary>
    public void ResetRecap(EntityUid mind)
    {
        if (!TryComp<LastBodyDamageComponent>(mind, out var storedDamage))
            return;

        storedDamage.RecentHits.Clear();
        storedDamage.CauseOfDeath = null;
        storedDamage.CauseDetail = null;
        storedDamage.DeathTime = null;
        Dirty(mind, storedDamage);
    }

    /// <summary>
    /// Builds the compact, plain-text death recap shown to the player in chat.
    /// Public so that tests and other UI code can reuse the same text.
    /// </summary>
    public string FormatDeathRecap(LastBodyDamageComponent storedDamage, float? now = null)
    {
        var cause = storedDamage.CauseOfDeath ?? DeathRecapCause.Unknown;
        var causeText = Loc.GetString(GetDeathCauseLocKey(cause));

        if (storedDamage.CauseDetail is { } detail)
        {
            var detailKey = $"death-recap-detail-{detail}";
            var detailText = Loc.GetString(detailKey);
            if (detailText == detailKey)
                detailText = detail;

            causeText = Loc.GetString("death-recap-cause-with-detail", ("cause", causeText), ("detail", detailText));
        }

        var sb = new StringBuilder();
        sb.Append(Loc.GetString("death-recap-title", ("cause", causeText)));

        var deathTime = storedDamage.DeathTime ?? now ?? (float) _timing.CurTime.TotalSeconds;
        var first = Math.Max(0, storedDamage.RecentHits.Count - MaxDisplayedHits);
        if (first < storedDamage.RecentHits.Count)
        {
            sb.Append('\n');
            sb.Append(Loc.GetString("death-recap-recent-hits"));

            for (var i = first; i < storedDamage.RecentHits.Count; i++)
            {
                sb.Append('\n');
                sb.Append(FormatHit(storedDamage.RecentHits[i], deathTime));
            }
        }

        return sb.ToString();
    }

    private string FormatHit(DeathRecapHit hit, float deathTime)
    {
        var damage = FormatHitDamage(hit);
        var part = Loc.GetString(GetBodyPartLocKey(hit.TargetPart));
        var source = string.IsNullOrWhiteSpace(hit.Source)
            ? Loc.GetString("death-recap-source-unknown")
            : hit.Source;

        var seconds = (int) MathF.Round(MathF.Max(0f, deathTime - hit.Time));
        if (seconds <= 0)
        {
            return Loc.GetString("death-recap-hit-now",
                ("damage", damage), ("part", part), ("source", source));
        }

        return Loc.GetString("death-recap-hit",
            ("damage", damage), ("part", part), ("source", source), ("seconds", seconds));
    }

    private string FormatHitDamage(DeathRecapHit hit)
    {
        if (hit.Damage.Count == 0)
            return hit.Total.ToString();

        var types = hit.Damage
            .Where(pair => pair.Value > FixedPoint2.Zero)
            .OrderByDescending(pair => pair.Value)
            .Select(pair => $"{pair.Value} {GetDamageTypeName(pair.Key)}");

        return string.Join(", ", types);
    }

    private string GetDamageTypeName(ProtoId<DamageTypePrototype> type)
    {
        return _proto.TryIndex<DamageTypePrototype>(type, out var proto)
            ? proto.LocalizedName
            : type.Id;
    }

    private static string GetDeathCauseLocKey(DeathRecapCause cause)
    {
        return cause switch
        {
            DeathRecapCause.Trauma => "death-recap-cause-trauma",
            DeathRecapCause.Bloodloss => "death-recap-cause-bloodloss",
            DeathRecapCause.Asphyxiation => "death-recap-cause-asphyxiation",
            DeathRecapCause.Heart => "death-recap-cause-heart",
            DeathRecapCause.VitalOrgan => "death-recap-cause-vital-organ",
            DeathRecapCause.Explosion => "death-recap-cause-explosion",
            _ => "death-recap-cause-unknown",
        };
    }

    private static string GetBodyPartLocKey(TargetBodyPart? part)
    {
        return part switch
        {
            TargetBodyPart.Head => "death-recap-part-head",
            TargetBodyPart.Chest => "death-recap-part-chest",
            TargetBodyPart.LeftArm => "death-recap-part-left-arm",
            TargetBodyPart.LeftHand => "death-recap-part-left-hand",
            TargetBodyPart.RightArm => "death-recap-part-right-arm",
            TargetBodyPart.RightHand => "death-recap-part-right-hand",
            TargetBodyPart.LeftLeg => "death-recap-part-left-leg",
            TargetBodyPart.LeftFoot => "death-recap-part-left-foot",
            TargetBodyPart.RightLeg => "death-recap-part-right-leg",
            TargetBodyPart.RightFoot => "death-recap-part-right-foot",
            _ => "death-recap-part-body",
        };
    }
}
// end-backmen: death-recap
