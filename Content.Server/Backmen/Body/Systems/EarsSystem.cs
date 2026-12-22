using System.Linq;
using Content.Shared.Backmen.Body.Components;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Body.Organs;
using Content.Shared.Body;
using Content.Shared.Body.Events;

namespace Content.Server.Backmen.Body.Systems;

/// <summary>
/// Tracks whether a body has working ears and exposes that state to chat delivery.
/// Bodies that never had ears are unaffected; losing the last working ear makes the
/// body deaf until an ear organ is enabled or inserted again.
/// </summary>
public sealed partial class EarsSystem : EntitySystem
{
    [Dependency] private BkmBodySharedSystem _body = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EarsComponent, OrganAddedToBodyEvent>(OnEarsAdded);
        SubscribeLocalEvent<EarsComponent, OrganRemovedFromBodyEvent>(OnEarsRemoved);
        SubscribeLocalEvent<EarsComponent, OrganEnabledEvent>(OnEarsEnabled);
        SubscribeLocalEvent<EarsComponent, OrganDisabledEvent>(OnEarsDisabled);
    }

    /// <summary>
    /// Whether the entity can receive chat that is delivered by hearing.
    /// </summary>
    public bool CanHear(EntityUid listener)
    {
        return !HasComp<DeafComponent>(listener);
    }

    private void OnEarsAdded(Entity<EarsComponent> ent, ref OrganAddedToBodyEvent args)
    {
        SyncDeafness(args.Body);
    }

    private void OnEarsRemoved(Entity<EarsComponent> ent, ref OrganRemovedFromBodyEvent args)
    {
        SyncDeafness(args.OldBody);
    }

    private void OnEarsEnabled(Entity<EarsComponent> ent, ref OrganEnabledEvent args)
    {
        if (args.Organ.Comp.Body is { } body)
            SyncDeafness(body);
    }

    private void OnEarsDisabled(Entity<EarsComponent> ent, ref OrganDisabledEvent args)
    {
        if (args.Organ.Comp.Body is { } body)
            SyncDeafness(body);
    }

    private void SyncDeafness(EntityUid body)
    {
        if (TerminatingOrDeleted(body))
            return;

        var hasWorkingEars = _body.TryGetBodyOrganEntityComps<EarsComponent>((body, null), out var ears)
            && ears.Any(ear => ear.Comp2.Enabled);

        if (hasWorkingEars)
        {
            RemComp<DeafComponent>(body);
            return;
        }

        if (HasComp<BodyComponent>(body))
            EnsureComp<DeafComponent>(body);
    }
}
