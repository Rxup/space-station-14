using Content.Server.Chat.Managers;
using Content.Server.Backmen.Surgery.Consciousness.Systems;
using Content.Shared.Backmen.Damage;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Ghost;
using Content.Shared.GhostTypes;
using Content.Shared.FixedPoint;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Enums;
using Robust.Server.Player;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.Backmen.Medical;

/// <summary>
/// Delivers the compact death recap to the player as a local chat message.
/// The data itself is collected on <see cref="LastBodyDamageComponent"/> by the shared
/// <see cref="StoreDamageTakenOnMindSystem"/>; this system only announces it once per life.
/// </summary>
public sealed partial class DeathRecapSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private StoreDamageTakenOnMindSystem _storeDamage = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>
    /// Minds that already received their recap for the current life. Prevents a second message
    /// when the player ghosts after an ordinary death.
    /// </summary>
    private readonly HashSet<EntityUid> _announcedMinds = new();

    public override void Initialize()
    {
        base.Initialize();

        // MindContainerComponent + MobStateChangedEvent is a free pair. StoreDamageTakenOnMindSystem
        // owns StoreDamageTakenOnMindComponent + MobStateChangedEvent and has already computed the
        // cause when this handler runs.
        SubscribeLocalEvent<MindContainerComponent, MobStateChangedEvent>(
            OnMobStateChanged,
            after: [typeof(StoreDamageTakenOnMindSystem)]);

        // Different pair from the shared system: used only for ghosts (bodies destroyed outright
        // never pass through MobState.Dead) and to reset the recap when a new living body is taken.
        SubscribeLocalEvent<MindContainerComponent, MindAddedMessage>(OnMindAdded);

        // MindContainerComponent + DamageDealtEvent is a free pair (ConsciousnessComponent
        // already owns DamageDealtEvent). Recording must happen before ServerConsciousnessSystem
        // applies the hit, otherwise the lethal hit would be recorded after the death was processed.
        // The event bus expands ordering types with their subclasses, so the concrete server
        // system type is used here to make the ordering unambiguous.
        SubscribeLocalEvent<MindContainerComponent, DamageDealtEvent>(
            OnDamageDealt,
            before: [typeof(ServerConsciousnessSystem), typeof(BackmenDamageModelSystem)]);
    }

    /// <summary>
    /// Records the last hits that reached the body so the recap can show what killed the player.
    /// Only body-routed damage reaches this handler (bullets, melee, ...). Direct part damage, e.g.
    /// from explosions, still uses <see cref="LastBodyDamageComponent.SpecialCauseOfDeath"/>.
    /// </summary>
    private void OnDamageDealt(Entity<MindContainerComponent> ent, ref DamageDealtEvent args)
    {
        if (ent.Comp.Mind is not { } mind || !HasComp<MindComponent>(mind))
            return;

        // Do not record damage that lands on an already dead body: the recap was finalized on death.
        if (TryComp<MobStateComponent>(ent, out var mobState) && mobState.CurrentState == MobState.Dead)
            return;

        Dictionary<ProtoId<DamageTypePrototype>, FixedPoint2>? damage = null;
        var total = FixedPoint2.Zero;

        foreach (var (type, amount) in args.Damage.DamageDict)
        {
            if (amount <= FixedPoint2.Zero)
                continue;

            damage ??= new Dictionary<ProtoId<DamageTypePrototype>, FixedPoint2>();
            damage[type] = amount;
            total += amount;
        }

        if (damage == null || total <= FixedPoint2.Zero)
            return;

        EnsureComp<LastBodyDamageComponent>(mind, out var storedDamage);

        string? source = null;
        if (args.Origin is { } origin && TryComp(origin, out MetaDataComponent? meta))
            source = meta.EntityName;

        storedDamage.RecentHits.Add(new DeathRecapHit
        {
            Damage = damage,
            Total = total,
            TargetPart = args.TargetPart,
            Source = source,
            Time = (float) _timing.CurTime.TotalSeconds,
        });

        if (storedDamage.RecentHits.Count > StoreDamageTakenOnMindSystem.MaxStoredHits)
        {
            storedDamage.RecentHits.RemoveRange(
                0,
                storedDamage.RecentHits.Count - StoreDamageTakenOnMindSystem.MaxStoredHits);
        }

        Dirty(mind, storedDamage);
    }

    private void OnMobStateChanged(Entity<MindContainerComponent> ent, ref MobStateChangedEvent args)
    {
        if (ent.Comp.Mind is not { } mind)
            return;

        if (args.NewMobState == MobState.Alive)
        {
            _announcedMinds.Remove(mind);
            return;
        }

        if (args.NewMobState != MobState.Dead || args.OldMobState == MobState.Dead)
            return;

        Announce(mind, ent.Owner);
    }

    private void OnMindAdded(Entity<MindContainerComponent> ent, ref MindAddedMessage args)
    {
        var mind = args.Mind;

        if (HasComp<GhostComponent>(ent.Owner))
        {
            // Gibbed/exploded bodies are deleted without a MobState.Dead transition.
            // The ghost is the first point where the player can be told what happened.
            Announce(mind.Owner, ent.Owner);
            return;
        }

        // A new living body means a new life: drop the previous recap and allow a new announcement.
        if (TryComp<MobStateComponent>(ent.Owner, out var mobState)
            && mobState.CurrentState != MobState.Dead)
        {
            _announcedMinds.Remove(mind.Owner);
            _storeDamage.ResetRecap(mind.Owner);
        }
    }

    private void Announce(EntityUid mindId, EntityUid target)
    {
        if (_announcedMinds.Contains(mindId)
            || !TryComp<MindComponent>(mindId, out var mind)
            || !TryComp<LastBodyDamageComponent>(mindId, out var recap)
            || recap.CauseOfDeath == null)
            return;

        ICommonSession? session = null;

        if (_player.TryGetSessionByEntity(target, out var attachedSession))
            session = attachedSession;
        else if (mind.UserId is { } userId && _player.TryGetSessionById(userId, out var mindSession))
            session = mindSession;

        // Disconnected sessions (or sessions still awaiting a channel) cannot receive chat.
        if (session == null || session.Status is not (SessionStatus.Connected or SessionStatus.InGame))
            return;

        var message = _storeDamage.FormatDeathRecap(recap);
        _chat.DispatchServerMessage(session, message, suppressLog: true);
        _announcedMinds.Add(mindId);
    }
}
