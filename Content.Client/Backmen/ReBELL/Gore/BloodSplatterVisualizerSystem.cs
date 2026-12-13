using Content.Shared.Backmen.ReBELL.Gore;
using Robust.Client.GameObjects;

namespace Content.Client.Backmen.ReBELL.Gore;

/// <summary>
///     Применяет цвет крови к спрайту следа: на сервере <c>SpriteComponent.Color</c> выставить нельзя.
/// </summary>
public sealed partial class BloodSplatterVisualizerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BloodSplatterComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<BloodSplatterComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnStartup(Entity<BloodSplatterComponent> ent, ref ComponentStartup args)
    {
        Apply(ent);
    }

    private void OnState(Entity<BloodSplatterComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Apply(ent);
    }

    private void Apply(Entity<BloodSplatterComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        _sprite.SetColor((ent.Owner, sprite), ent.Comp.Color);

        // Окна тоже сидят на WallTops, поэтому кровь должна рисоваться после них.
        sprite.RenderOrder = 1;
    }
}
