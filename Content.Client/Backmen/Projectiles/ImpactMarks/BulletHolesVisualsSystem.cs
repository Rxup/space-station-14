using Content.Shared.Backmen.Projectiles.ImpactMarks;
using Content.Client.IconSmoothing;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client.Backmen.Projectiles.ImpactMarks;

/// <summary>
/// Draws persistent bullet holes and dents as extra sprite layers on structures.
/// </summary>
public sealed partial class BulletHolesVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    private static readonly string[] DentStates = { "impact1", "impact2", "impact3" };
    private readonly Dictionary<EntityUid, int> _createdLayers = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BulletHolesComponent, ComponentStartup>(OnStartup, after: new[] { typeof(IconSmoothSystem) });
        SubscribeLocalEvent<BulletHolesComponent, AfterAutoHandleStateEvent>(OnHandleState);
        SubscribeLocalEvent<BulletHolesComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<BulletHolesComponent, AppearanceChangeEvent>(OnAppearanceChanged,
            after: new[] { typeof(ClientRandomIconSmoothSystem) });
    }

    private void OnStartup(Entity<BulletHolesComponent> ent, ref ComponentStartup args)
    {
        UpdateHoles(ent);
    }

    private void OnHandleState(Entity<BulletHolesComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateHoles(ent);
    }

    private void OnShutdown(Entity<BulletHolesComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
        {
            _createdLayers.Remove(ent.Owner);
            return;
        }

        if (_spriteQuery.TryComp(ent, out var sprite))
            RemoveHoleLayers(ent.Owner, (ent.Owner, (SpriteComponent?) sprite));
        else
            _createdLayers.Remove(ent.Owner);
    }

    private void OnAppearanceChanged(Entity<BulletHolesComponent> ent, ref AppearanceChangeEvent args)
    {
        UpdateHoles(ent);
    }

    private void UpdateHoles(Entity<BulletHolesComponent> ent)
    {
        if (!_spriteQuery.TryComp(ent, out var sprite))
            return;

        RemoveHoleLayers(ent.Owner, (ent.Owner, (SpriteComponent?) sprite));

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

            var index = _sprite.AddLayer((ent.Owner, sprite), new SpriteSpecifier.Rsi(ent.Comp.Sprite, state));
            _sprite.LayerMapSet((ent.Owner, sprite), key, index);

            _sprite.LayerSetOffset((ent.Owner, sprite), index, hole.Offset);
            _sprite.LayerSetRotation((ent.Owner, sprite), index, hole.Rotation);
        }

        if (holes.Count > 0)
            _createdLayers[ent.Owner] = holes.Count;
    }

    private void RemoveHoleLayers(EntityUid uid, Entity<SpriteComponent?> sprite)
    {
        if (!_createdLayers.Remove(uid, out var count))
            return;

        for (var i = 0; i < count; i++)
        {
            if (_sprite.LayerMapTryGet(sprite, GetLayerKey(i), out var index, false))
                _sprite.RemoveLayer(sprite, index, false);
        }
    }

    private static string GetLayerKey(int index) => $"backmen-impact-{index}";
}
