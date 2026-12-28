using System.Linq;
using Content.Shared.ActionBlocker;
using Content.Shared.Backmen.Emoting;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared.Backmen.Emoting.Interactions;

public sealed partial class SlapInteractionSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly SoundPathSpecifier SlapSound = new("/Audio/_Goobstation/Effects/Emotes/slap.ogg");
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly TimeSpan SlapCooldown = TimeSpan.FromSeconds(1);
    private static readonly SpriteSpecifier SlapIcon =
        new SpriteSpecifier.Rsi(new ResPath("/Textures/_Goobstation/Interface/Emotes/emote_menu.rsi"), "slap");
    private readonly Dictionary<EntityUid, TimeSpan> _nextSlap = new();

    [SubscribeLocalEvent]
    private void OnGetInteractions(GetEmoteInteractionsEvent args)
    {
        var user = args.User;
        var target = args.Target;
        if (user == target
            || !args.CanInteract
            || !args.CanAccess
            || args.Contains("slap")
            || !_mobState.IsAlive(user)
            || !_mobState.IsAlive(target))
            return;

        args.Interactions.Add(new EmoteInteraction
        {
            Id = "slap",
            Name = Loc.GetString("interaction-Slap-name"),
            Description = Loc.GetString("interaction-Slap-description"),
            Icon = SlapIcon,
            Priority = 10,
            Act = () => Slap(user, target),
        });
    }

    private void Slap(EntityUid user, EntityUid target)
    {
        if (!Exists(user) || !Exists(target) || !_mobState.IsAlive(user) || !_mobState.IsAlive(target))
            return;

        var now = _timing.CurTime;
        if (_nextSlap.TryGetValue(user, out var next) && now < next)
            return;

        if (!_actionBlocker.CanAttack(user, target))
            return;

        _nextSlap[user] = now + SlapCooldown;
        if (_nextSlap.Count > 64)
        {
            foreach (var (uid, time) in _nextSlap.ToArray())
            {
                if (TerminatingOrDeleted(uid) || now >= time)
                    _nextSlap.Remove(uid);
            }
        }

        var damage = new DamageSpecifier(_proto.Index(Blunt), FixedPoint2.New(2));
        _damageable.TryChangeDamage(target, damage, origin: user);
        _audio.PlayPvs(SlapSound, target);

        _popup.PopupEntity(
            Loc.GetString("interaction-Slap-success-self-popup",
                ("target", Identity.Entity(target, EntityManager))),
            user,
            user);
        _popup.PopupEntity(
            Loc.GetString("interaction-Slap-success-target-popup",
                ("user", Identity.Entity(user, EntityManager))),
            target,
            target);
    }
}
