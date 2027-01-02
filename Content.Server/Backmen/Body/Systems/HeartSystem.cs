using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Circulation;
using Content.Shared.Body.Events;
using Content.Server.Backmen.DelayedDeath;
using Content.Shared.Backmen.Surgery.Body.Organs;

namespace Content.Server.Backmen.Body.Systems;

public sealed partial class HeartSystem : EntitySystem
{
    [Dependency] private BkmBodySharedSystem _bodySystem = default!;
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HeartComponent, OrganAddedToBodyEvent>(HandleAddition);
        SubscribeLocalEvent<HeartComponent, OrganRemovedFromBodyEvent>(HandleRemoval);
        SubscribeLocalEvent<BrainComponent, OrganAddedToBodyEvent>(HandleBrainAddition);
    }

    private void HandleRemoval(EntityUid uid, HeartComponent _, ref OrganRemovedFromBodyEvent args)
    {
        if (TerminatingOrDeleted(uid) || TerminatingOrDeleted(args.OldBody))
            return;

        // TODO: Add some form of very violent bleeding effect.
        EnsureComp<DelayedDeathComponent>(args.OldBody);
        MarkCirculatoryHeart(args.OldBody);
    }

    private void HandleAddition(EntityUid uid, HeartComponent _, ref OrganAddedToBodyEvent args)
    {
        if (TerminatingOrDeleted(uid) || TerminatingOrDeleted(args.Body))
            return;

        if (_bodySystem.TryGetBodyOrganEntityComps<BrainComponent>(args.Body, out var _))
            RemComp<DelayedDeathComponent>(args.Body);
        MarkCirculatoryHeart(args.Body);
    }

    private void HandleBrainAddition(EntityUid uid, BrainComponent _, ref OrganAddedToBodyEvent args)
    {
        if (TerminatingOrDeleted(uid) || TerminatingOrDeleted(args.Body))
            return;

        if (_bodySystem.TryGetBodyOrganEntityComps<HeartComponent>(args.Body, out var _))
            RemComp<DelayedDeathComponent>(args.Body);
    }

    private void MarkCirculatoryHeart(EntityUid body)
    {
        if (TerminatingOrDeleted(body) || !HasComp<BloodstreamComponent>(body))
            return;

        var circulation = EnsureComp<CirculationComponent>(body);
        circulation.UsesHeart = true;
        circulation.NextUpdate = TimeSpan.Zero;
        Dirty(body, circulation);
    }
    // Shitmed-End
}
