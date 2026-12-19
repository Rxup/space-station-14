using Content.Shared.Backmen.CCVar;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;

namespace Content.Client.Backmen.ReBELL.Gore;

/// <summary>
///     ReBELL 2: всплески крови на экране при получении колющего, режущего или дробящего урона.
///     Работает только для локального игрока; цвет берётся из крови в bloodstream.
/// </summary>
public sealed partial class DamageBloodOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly Color DefaultBloodColor = Color.FromHex("#8A0303");

    private DamageBloodOverlay? _bloodOverlay;

    public override void Initialize()
    {
        base.Initialize();

        _bloodOverlay = new DamageBloodOverlay();
        _overlay.AddOverlay(_bloodOverlay);

        SubscribeLocalEvent<DamageableComponent, DamageChangedEvent>(OnDamageChanged);

    }


    private void OnDamageChanged(Entity<DamageableComponent> ent, ref DamageChangedEvent args)
    {
        if (_player.LocalEntity != ent.Owner
            || !args.DamageIncreased
            || args.DamageDelta is not { } delta)
        {
            return;
        }

        var strength = GetPhysicalStrength(delta);
        if (strength <= 0f)
            return;

        var multiplier = Math.Clamp(_cfg.GetCVar(CCVars.ReBELLDamageBlood), 0f, 2f);
        _bloodOverlay?.AddHit(strength * multiplier, GetBloodColor(ent.Owner));
    }

    /// <summary>
    ///     Цвет крови жертвы — из реагента в bloodstream, как у следов на стенах.
    /// </summary>
    private Color GetBloodColor(EntityUid uid)
    {
        if (!TryComp<BloodstreamComponent>(uid, out var bloodstream)
            || !_solutions.TryGetSolution(uid, BloodstreamComponent.DefaultBloodSolutionName, out _, out var solution)
            || solution.Contents.Count == 0)
        {
            return DefaultBloodColor;
        }

        var reagent = solution.Contents[0].Reagent;
        if (_proto.TryIndex(reagent.Prototype, out ReagentPrototype? reagentProto))
            return reagentProto.SubstanceColor;

        return DefaultBloodColor;
    }

    private static float GetPhysicalStrength(DamageSpecifier delta)
    {
        var total = 0f;

        foreach (var (type, value) in delta.DamageDict)
        {
            if (type.Id is not ("Blunt" or "Slashing" or "Piercing"))
                continue;

            if (value > 0)
                total += value.Float();
        }

        return Math.Clamp(total / 20f, 0f, 1.5f);
    }

    public override void Shutdown()
    {
        if (_bloodOverlay != null)
        {
            _overlay.RemoveOverlay(_bloodOverlay);
            _bloodOverlay.Dispose();
            _bloodOverlay = null;
        }

        base.Shutdown();
    }
}
