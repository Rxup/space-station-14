using System.Linq;
using Content.Shared.Backmen.Body.Components;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Body.Organs;
using Content.Shared.Body;
using Content.Shared.Body.Events;
using Content.Shared.Speech;
using Content.Shared.StatusEffectNew;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Server.Backmen.Body.Systems;

/// <summary>
/// Makes a body mute while it has no working tongue. A dedicated permanent status
/// effect is used so re-adding a tongue cannot remove mute from a trait, reagent
/// or another independent source.
/// </summary>
public sealed partial class TongueSystem : EntitySystem
{
    public static readonly EntProtoId TongueMuteEffect = "StatusEffectNoTongue";

    [Dependency] private BkmBodySharedSystem _body = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TongueComponent, OrganAddedToBodyEvent>(OnTongueAdded);
        SubscribeLocalEvent<TongueComponent, OrganRemovedFromBodyEvent>(OnTongueRemoved);
        SubscribeLocalEvent<TongueComponent, OrganEnabledEvent>(OnTongueEnabled);
        SubscribeLocalEvent<TongueComponent, OrganDisabledEvent>(OnTongueDisabled);
        SubscribeLocalEvent<SpeechComponent, ComponentStartup>(OnSpeechStartup);
    }

    private void OnTongueAdded(Entity<TongueComponent> ent, ref OrganAddedToBodyEvent args)
    {
        if (TerminatingOrDeleted(args.Body))
            return;

        EnsureComp<TongueOwnerComponent>(args.Body);
        SyncMuteness(args.Body);
    }

    private void OnTongueRemoved(Entity<TongueComponent> ent, ref OrganRemovedFromBodyEvent args)
    {
        SyncMuteness(args.OldBody);
    }

    private void OnTongueEnabled(Entity<TongueComponent> ent, ref OrganEnabledEvent args)
    {
        if (args.Organ.Comp.Body is { } body)
            SyncMuteness(body);
    }

    private void OnTongueDisabled(Entity<TongueComponent> ent, ref OrganDisabledEvent args)
    {
        if (args.Organ.Comp.Body is { } body)
            SyncMuteness(body);
    }

    private void OnSpeechStartup(Entity<SpeechComponent> ent, ref ComponentStartup args)
    {
        // Only bodies that have had a tongue are governed by it. Some species and
        // non-organ mobs never have a tongue and must remain unaffected.
        if (HasComp<TongueOwnerComponent>(ent.Owner))
            SyncMuteness(ent.Owner);
    }

    private void SyncMuteness(EntityUid body)
    {
        if (TerminatingOrDeleted(body) || !HasComp<SpeechComponent>(body))
            return;

        var hasWorkingTongue = _body.TryGetBodyOrganEntityComps<TongueComponent>((body, null), out var tongues)
            && tongues.Any(tongue => tongue.Comp2.Enabled);

        if (hasWorkingTongue)
            _statusEffects.TryRemoveStatusEffect(body, TongueMuteEffect);
        else
            _statusEffects.TrySetStatusEffectDuration(body, TongueMuteEffect);
    }
}
