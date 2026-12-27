using Robust.Shared.Configuration;

namespace Content.Shared.Backmen.CCVar;

// ReSharper disable once InconsistentNaming
[CVarDefs]
public sealed partial class CCVars
{
    public static readonly CVarDef<bool>
        GameBarotraumaEnabled = CVarDef.Create("game.barotrauma", true, CVar.SERVERONLY);

    public static readonly CVarDef<bool>
        GameDiseaseEnabled = CVarDef.Create("game.disease", true, CVar.SERVERONLY);

    /// <summary>
    /// Whether the Shipyard is enabled.
    /// </summary>
    public static readonly CVarDef<bool> Shipyard =
        CVarDef.Create("shuttle.shipyard", true, CVar.SERVERONLY);

    public static readonly CVarDef<bool>
        EconomyWagesEnabled = CVarDef.Create("economy.wages_enabled", true, CVar.SERVERONLY);

    public static readonly CVarDef<bool>
        WhitelistRolesEnabled = CVarDef.Create("game.whitelist_role_enabled", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Shipwrecked
    /// </summary>
    public static readonly CVarDef<int> ShipwreckedMaxPlayers =
        CVarDef.Create("shipwrecked.max_players", 15);

    /*
 * FleshCult
 */

    public static readonly CVarDef<int> FleshCultMinPlayers =
        CVarDef.Create("fleshcult.min_players", 25, CVar.SERVERONLY);

    public static readonly CVarDef<int> FleshCultMaxCultist =
        CVarDef.Create("fleshcult.max_cultist", 6, CVar.SERVERONLY);

    public static readonly CVarDef<int> FleshCultPlayersPerCultist =
        CVarDef.Create("fleshcult.players_per_cultist", 7, CVar.SERVERONLY);

    /*
     * bloodsucker
     */

    public static readonly CVarDef<int> BloodsuckerMaxPerBloodsucker =
        CVarDef.Create("bloodsucker.max", 5, CVar.SERVERONLY);

    public static readonly CVarDef<int> BloodsuckerPlayersPerBloodsucker =
        CVarDef.Create("bloodsucker.players_per", 10, CVar.SERVERONLY);

    /*
     * Blob
     */

    public static readonly CVarDef<int> BlobMax =
        CVarDef.Create("blob.max", 3, CVar.SERVERONLY);

    public static readonly CVarDef<int> BlobPlayersPer =
        CVarDef.Create("blob.players_per", 20, CVar.SERVERONLY);

    public static readonly CVarDef<bool> BlobCanGrowInSpace =
        CVarDef.Create("blob.grow_space", true, CVar.SERVER);

    /*
     * SpecForces
     */
    public static readonly CVarDef<int> SpecForceDelay =
        CVarDef.Create("specforce.delay", 2, CVar.SERVERONLY);

    /*
     * Ghost Respawn
     */

    public static readonly CVarDef<float> GhostRespawnTime =
        CVarDef.Create("ghost.respawn_time", 15f, CVar.SERVER | CVar.REPLICATED);

    public static readonly CVarDef<int> GhostRespawnMaxPlayers =
        CVarDef.Create("ghost.respawn_max_players", 40, CVar.SERVERONLY);

    /// <summary>
    /// Default volume setting of the boombox audio
    /// </summary>
    public static readonly CVarDef<float> BoomboxVolume =
        CVarDef.Create("boombox.volume", 0.5f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /*
     * Bind Standing - Ataraxia
     */

    public static readonly CVarDef<bool> AutoGetUp =
        CVarDef.Create("laying.auto_get_up", true, CVar.CLIENT | CVar.ARCHIVE | CVar.REPLICATED);

    public static readonly CVarDef<bool> OfferModeIndicatorsPointShow =
        CVarDef.Create("hud.offer_mode_indicators_point_show", true, CVar.ARCHIVE | CVar.CLIENTONLY);

    /*
    Atmos
    */
    /// <summary>
    ///     Whether pipes will unanchor on ANY conflicting connection. May break maps.
    ///     If false, allows you to stack pipes as long as new directions are added (i.e. in a new pipe rotation, layer or multi-Z link), otherwise unanchoring them.
    /// </summary>
    public static readonly CVarDef<bool> StrictPipeStacking =
        CVarDef.Create("atmos.strict_pipe_stacking", false, CVar.SERVERONLY);

    public static readonly CVarDef<bool> EnableFootPrints =
        CVarDef.Create("footprint.enabled", true, CVar.SERVERONLY);

    public static readonly CVarDef<bool> RMCActiveInputMoverEnabled =
        CVarDef.Create("rmc.active_input_mover_enabled", false, CVar.REPLICATED | CVar.SERVER);

    /*
     * ReBELL 2: освещение
     */

    /// <summary>
    ///     0 — выключено, 1 — только ореолы, 2 — ореолы + лучи.
    /// </summary>
    public static readonly CVarDef<int> ReBELLLightGlow =
        CVarDef.Create("rebell.light_glow", 2, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     Множитель яркости ореолов/лучей.
    /// </summary>
    public static readonly CVarDef<float> ReBELLLightGlowStrength =
        CVarDef.Create("rebell.light_glow_strength", 0.65f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     Насколько сильно проваливать тени и полутона. 0 — не трогать, 1 — максимум.
    ///     v2: новое имя, чтобы не подхватывать сохранённое старое значение 0.65.
    /// </summary>
    public static readonly CVarDef<float> ReBELLShadowCrush =
        CVarDef.Create("rebell.shadow_crush_v2", 0.5f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     Whether dynamic shadows cast by mobs are rendered.
    /// </summary>
    public static readonly CVarDef<bool> ReBELLMobShadowsEnabled =
        CVarDef.Create("rebell.mob_shadows_enabled", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     Сила динамических теней от мобов. Тень направлена от ближайших источников света.
    /// </summary>
    public static readonly CVarDef<float> ReBELLMobShadows =
        CVarDef.Create("rebell.mob_shadows", 0.7f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     Максимальная скорость поворота тени (рад/с). Чем меньше, тем плавнее и медленнее.
    /// </summary>
    public static readonly CVarDef<float> ReBELLMobShadowTurnSpeed =
        CVarDef.Create("rebell.mob_shadow_turn_speed", 3.5f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     Сколько источников света может отбрасывать отдельную тень (1–4).
    ///     Как в шейдерах Minecraft: две лампы — две независимые тени.
    /// </summary>
    public static readonly CVarDef<int> ReBELLMobShadowSources =
        CVarDef.Create("rebell.mob_shadow_sources", 2, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     Общая экспозиция кадра. 1 — как есть, меньше — темнее.
    ///     v2: новое имя, чтобы не подхватывать сохранённое старое значение 0.92.
    /// </summary>
    public static readonly CVarDef<float> ReBELLExposure =
        CVarDef.Create("rebell.exposure_v2", 1.02f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /*
     * ReBELL 2: урон и кровь
     */

    /// <summary>
    ///     Интенсивность кровавых следов на стенах/окнах при физическом уроне. 0 — выключено.
    /// </summary>
    public static readonly CVarDef<int> ReBELLGoreIntensity =
        CVarDef.Create("rebell.gore_intensity", 2, CVar.SERVERONLY);

    /// <summary>
    ///     Сила экранных всплесков крови при получении физического урона. 0 — выключено.
    /// </summary>
    public static readonly CVarDef<float> ReBELLDamageBlood =
        CVarDef.Create("rebell.damage_blood", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);
}
