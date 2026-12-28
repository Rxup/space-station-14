using Content.Shared.Backmen.Projectiles.ImpactMarks;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client.Backmen.Projectiles.ImpactMarks;

/// <summary>
/// Draws persistent bullet holes and dents as extra sprite layers on structures.
/// </summary>
public sealed partial class BulletHolesVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly string[] DentStates = { "impact1", "impact2", "impact3" };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BulletHolesComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<BulletHolesComponent, AfterAutoHandleStateEvent>(OnHandleState);
    }

    private void OnStartup(Entity<BulletHolesComponent> ent, ref ComponentStartup args)
    {
        UpdateHoles(ent);
    }

    private void OnHandleState(Entity<BulletHolesComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateHoles(ent);
    }

    private void UpdateHoles(Entity<BulletHolesComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var holes = ent.Comp.Holes;
        for (var i = 0; i < holes.Count; i++)
        {
            var hole = holes[i];
            var key = GetLayerKey(i);
            var state = hole.Type switch
            {
                BulletHoleType.Scorch => "scorch",
                BulletHoleType.Dent => DentStates[hole.Variant % DentStates.Length],
                _ => "bullet_hole",
            };

            if (!_sprite.LayerMapTryGet((ent.Owner, sprite), key, out var index, false))
            {
                index = _sprite.AddLayer((ent.Owner, sprite), new SpriteSpecifier.Rsi(ent.Comp.Sprite, state));
                _sprite.LayerMapSet((ent.Owner, sprite), key, index);
            }
            else
            {
                _sprite.LayerSetRsi((ent.Owner, sprite), index, ent.Comp.Sprite, state);
            }

            _sprite.LayerSetOffset((ent.Owner, sprite), index, hole.Offset);
            _sprite.LayerSetRotation((ent.Owner, sprite), index, hole.Rotation);
        }

        for (var i = holes.Count; i < 15; i++)
        {
            if (_sprite.LayerMapTryGet((ent.Owner, sprite), GetLayerKey(i), out var index, false))
                _sprite.RemoveLayer((ent.Owner, sprite), index, false);
        }
    }

    private static string GetLayerKey(int index) => $"backmen-impact-{index}";
}
