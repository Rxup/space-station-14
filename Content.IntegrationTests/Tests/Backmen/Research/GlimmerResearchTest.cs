using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Backmen.Psionics.Glimmer;
using Content.Server.Examine;
using Content.Server.Power.Components;
using Content.Server.Research.Components;
using Content.Server.Research.Systems;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Backmen.Psionics.Glimmer;
using Content.Shared.Backmen.Research;
using Content.Shared.Atmos;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Research.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Research;

[TestFixture]
public sealed class GlimmerResearchTest : GameTest
{
    private static readonly EntProtoId ResearchServer = "ResearchAndDevelopmentServer";
    private static readonly EntProtoId GlimmerProber = "GlimmerProber";
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task Defaults_EnablePsionicsAndReduceResearchGain()
    {
        var cfg = Server.ResolveDependency<IConfigurationManager>();

        Assert.That(cfg.GetCVar(CCVars.GlimmerEnabled), Is.True);
        Assert.That(cfg.GetCVar(CCVars.PsionicRollsEnabled), Is.True);
        Assert.That(cfg.GetCVar(CCVars.ResearchPointsMultiplier), Is.EqualTo(0.4f).Within(0.0001f));
    }

    [Test]
    [EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.GlimmerEnabled), true)]
    public async Task DisablingGlimmerAtRuntime_ClearsValue()
    {
        var glimmer = Server.EntMan.System<GlimmerSystem>();
        var cfg = Server.ResolveDependency<IConfigurationManager>();

        await Server.WaitPost(() => glimmer.Glimmer = 420);
        Assert.That(glimmer.Glimmer, Is.EqualTo(420));

        await Server.WaitPost(() => cfg.SetCVar(CCVars.GlimmerEnabled, false));
        Assert.That(glimmer.Glimmer, Is.Zero, "Disabling glimmer at runtime must clear its stored value.");
    }

    [Test]
    [EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.GlimmerEnabled), false)]
    public async Task GlimmerProber_ProducesNoResearchWithoutNoosphere()
    {
        var map = await Pair.CreateTestMap();
        await AddAtmosphere(map.MapUid);

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var research = entMan.System<ResearchSystem>();
            var (server, _) = SpawnServerAndSource(entMan, research, map.GridCoords, GlimmerProber);

            Assert.That(research.GetPointsPerSecond(server), Is.Zero,
                "The glimmer prober must not generate research points while glimmer is disabled.");
        });
    }

    [Test]
    [EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.GlimmerEnabled), true)]
    public async Task GlimmerProber_ProducesReducedResearchWhenEnabled()
    {
        var map = await Pair.CreateTestMap();
        await AddAtmosphere(map.MapUid);

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var research = entMan.System<ResearchSystem>();
            var (server, source) = SpawnServerAndSource(entMan, research, map.GridCoords, GlimmerProber);
            var client = entMan.GetComponent<ResearchClientComponent>(source);

            Assert.That(entMan.HasComponent<ApcPowerReceiverComponent>(server), Is.False,
                "Test setup: the research server must not require an APC.");
            Assert.That(research.IsResearchServerOperating(server), Is.True,
                "Test setup: the research server must be able to operate.");
            Assert.That(client.Server, Is.EqualTo(server));
            Assert.That(research.CanProduce((source, entMan.GetComponent<ResearchPointSourceComponent>(source))), Is.True,
                "Test setup: the glimmer prober must be able to produce research.");

            Assert.That(research.GetPointsPerSecond(server), Is.EqualTo(8),
                "20 points/s from the prober must be reduced by 60% to 8 points/s.");
        });
    }

    [Test]
    [EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.GlimmerEnabled), false)]
    public async Task DisabledGlimmerProber_ExaminedAsNoosphereNotFound()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var prober = entMan.SpawnAtPosition(GlimmerProber, map.GridCoords);
            var examiner = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var examine = entMan.System<ExamineSystem>();

            var text = examine.GetExamineText(prober, examiner).ToString();
            Assert.That(text, Does.Contain(Loc.GetString("glimmer-prober-examine-noosphere-not-found")),
                "A disabled glimmer prober must mention the missing noosphere when examined.");
        });
    }

    [Test]
    [EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.ResearchPointsMultiplier), 0.4f)]
    public async Task GeneralResearchGains_AreScaledButSpendingIsNot()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var research = entMan.System<ResearchSystem>();
            var server = entMan.SpawnAtPosition(ResearchServer, map.GridCoords);

            research.ModifyServerPoints(server, 100);
            Assert.That(entMan.GetComponent<ResearchServerComponent>(server).Points, Is.EqualTo(40),
                "A 100-point research gain must become 40 points.");

            research.ModifyServerPoints(server, -25);
            Assert.That(entMan.GetComponent<ResearchServerComponent>(server).Points, Is.EqualTo(15),
                "Spending research points must not be scaled.");
        });
    }

    [Test]
    [EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.ResearchPointsMultiplier), 0.4f)]
    public async Task ResearchDisk_IsNotAffectedByResearchPointMultiplier()
    {
        var map = await Pair.CreateTestMap();
        EntityUid disk = default;
        EntityUid server = default;
        EntityUid user = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            disk = entMan.SpawnAtPosition("ResearchDisk", map.GridCoords);
            server = entMan.SpawnAtPosition(ResearchServer, map.GridCoords);
            user = entMan.SpawnAtPosition(MobHuman, map.GridCoords);

            var ev = new AfterInteractEvent(
                user,
                disk,
                server,
                entMan.GetComponent<TransformComponent>(disk).Coordinates,
                true);
            entMan.EventBus.RaiseLocalEvent(disk, ev);
        });

        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            Assert.That(entMan.Deleted(disk), Is.True,
                "A research disk must still be consumed when it grants points.");
            Assert.That(entMan.GetComponent<ResearchServerComponent>(server).Points, Is.EqualTo(1000),
                "A research disk must grant its full point value regardless of the research multiplier.");
        });
    }

    private static (EntityUid Server, EntityUid Source) SpawnServerAndSource(
        IEntityManager entMan,
        ResearchSystem research,
        Robust.Shared.Map.EntityCoordinates coords,
        EntProtoId sourceProto)
    {
        var server = entMan.SpawnAtPosition(ResearchServer, coords);
        entMan.RemoveComponent<ApcPowerReceiverComponent>(server);
        entMan.RemoveComponent<ResearchServerScalingPowerComponent>(server);

        var source = entMan.SpawnAtPosition(sourceProto, coords);
        entMan.RemoveComponent<ApcPowerReceiverComponent>(source);
        research.RegisterClient(source, server);

        return (server, source);
    }

    private async Task AddAtmosphere(EntityUid mapUid)
    {
        await Server.WaitPost(() =>
        {
            var atmos = Server.EntMan.System<AtmosphereSystem>();
            var moles = new float[Atmospherics.AdjustedNumberOfGases];
            moles[(int) Gas.Oxygen] = 21.824779f;
            moles[(int) Gas.Nitrogen] = 82.10312f;
            atmos.SetMapAtmosphere(mapUid, false, new GasMixture(moles, Atmospherics.T20C));
        });
    }
}
