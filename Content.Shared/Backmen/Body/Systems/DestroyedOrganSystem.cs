using Content.Shared.Backmen.Surgery.Tools;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Examine;
using Content.Shared.Body;

namespace Content.Shared.Backmen.Body.Systems;

/// <summary>
///     Shared marker/examine behaviour for organs that were destroyed by trauma.
/// </summary>
public sealed partial class DestroyedOrganSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<OrganComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<DestroyedOrganComponent, SurgeryToolExaminedEvent>(OnSurgeryToolExamined);
    }

    public bool IsDestroyed(EntityUid organ)
    {
        return HasComp<DestroyedOrganComponent>(organ)
            || TryComp<OrganComponent>(organ, out var organComp)
            && organComp.OrganSeverity == OrganSeverity.Destroyed;
    }

    private void OnExamined(Entity<OrganComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !IsDestroyed(ent.Owner))
            return;

        args.PushMarkup(Loc.GetString("destroyed-organ-examine"));
    }

    private void OnSurgeryToolExamined(Entity<DestroyedOrganComponent> ent, ref SurgeryToolExaminedEvent args)
    {
        args.Message.AddMarkupPermissive(Loc.GetString("destroyed-organ-examine"));
        args.Message.PushNewline();
    }
}
