using Content.Shared.Backmen.Body.OrganRelations;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Steps.Parts;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body;
using Content.Shared.Body.Events;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.Shared.Backmen.Surgery.Body.Subsystems;

/// <summary>
/// Nubody version of the old GenerateChildPartSystem: attached cybernetic arms and legs
/// create their dependent hand/foot organ through the regular organ insertion path.
/// </summary>
public sealed partial class GenerateChildPartSystem : EntitySystem
{
    [Dependency] private BodySystem _organBody = default!;
    [Dependency] private BkmBodySharedSystem _body = default!;
    [Dependency] private OrganRelationSystem _organRelation = default!;
    [Dependency] private OrganRelationInitializerSystem _organRelations = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GenerateChildPartComponent, OrganAddedToBodyEvent>(OnPartAdded);
        SubscribeLocalEvent<GenerateChildPartComponent, OrganRemovedFromBodyEvent>(OnPartRemoved);
    }

    private void OnPartAdded(Entity<GenerateChildPartComponent> ent, ref OrganAddedToBodyEvent args)
    {
        if (!_net.IsServer
            || string.IsNullOrEmpty(ent.Comp.Id)
            || !TryComp<OrganComponent>(ent, out var parentOrgan)
            || parentOrgan.Category is not { } parentCategory
            || !SurgeryBodyPartMapping.TryGetDependentCategory(parentCategory, out var childCategory))
            return;

        if (_organBody.TryGetOrganByCategory(args.Body, childCategory, out var existing))
        {
            ent.Comp.ChildPart = existing;
            ent.Comp.Active = true;
            Dirty(ent, ent.Comp);
            return;
        }

        // A distal organ may already exist in a detached bundle and be moved here by the
        // surgery reattachment path. Do not spawn a duplicate in that case.
        foreach (var child in _organRelation.AllChildren(ent.Owner))
        {
            if (TerminatingOrDeleted(child)
                || !TryComp<OrganComponent>(child, out var childOrgan)
                || childOrgan.Category != childCategory
                || EntityManager.System<DestroyedOrganSystem>().IsDestroyed(child))
                continue;

            // The old child may live in its own detached bundle (limb amputation pops the
            // hand/foot separately). Attach it before adopting it into ChildPart; otherwise
            // the component points to an organ that was never put back on the patient.
            if (childOrgan.Body != args.Body && !_body.InsertOrganIntoBody(args.Body, child))
                continue;

            ent.Comp.ChildPart = child;
            ent.Comp.Active = true;
            Dirty(ent, ent.Comp);
            return;
        }

        var childUid = Spawn(ent.Comp.Id, MapCoordinates.Nullspace);
        if (!HasComp<OrganComponent>(childUid))
            EnsureComp<OrganComponent>(childUid);

        _organBody.SetOrganCategory(childUid, childCategory);

        if (!_body.InsertOrganIntoBody(args.Body, childUid))
        {
            Del(childUid);
            return;
        }

        EnsureComp<OrganReattachedComponent>(childUid);
        ent.Comp.ChildPart = childUid;
        ent.Comp.Active = true;
        Dirty(ent, ent.Comp);

        if (TryComp<BodyComponent>(args.Body, out var bodyComp))
            _organRelations.WireRelationships((args.Body, bodyComp));
    }

    private void OnPartRemoved(Entity<GenerateChildPartComponent> ent, ref OrganRemovedFromBodyEvent args)
    {
        if (!_net.IsServer)
            return;

        var child = ent.Comp.ChildPart;
        ent.Comp.ChildPart = null;
        ent.Comp.Active = false;
        Dirty(ent, ent.Comp);

        // During limb amputation the distal organ is moved into the detached bundle first.
        // Only clean up a child that was left behind on the source body.
        if (child is not { } childUid
            || TerminatingOrDeleted(childUid)
            || !TryComp<OrganComponent>(childUid, out var childOrgan)
            || childOrgan.Body != args.OldBody
            || HasComp<BkmDetachedBodyComponent>(args.OldBody))
            return;

        _body.RemoveOrgan(childUid, childOrgan);
        if (Exists(childUid) && !TerminatingOrDeleted(childUid))
            QueueDel(childUid);
    }
}
