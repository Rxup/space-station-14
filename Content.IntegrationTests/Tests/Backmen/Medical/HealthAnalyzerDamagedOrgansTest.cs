using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.Surgery.Trauma.Systems;
using Content.Server.Medical;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Body;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

[TestFixture]
public sealed class HealthAnalyzerDamagedOrgansTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task DamagedInternalHeart_IsReportedInAnalyzerOrganAlerts()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var human = entMan.SpawnEntity(MobHuman, map.MapCoords);
            Assert.That(entMan.System<BodySystem>().TryGetOrganByCategory(human, "Heart", out var heart), Is.True);

            var trauma = entMan.System<ServerTraumaSystem>();
            Assert.That(trauma.TryAddOrganDamageModifier(heart, FixedPoint2.New(5), heart, "test"), Is.True);
            if (entMan.GetComponent<OrganComponent>(heart).OrganSeverity == OrganSeverity.Normal)
                trauma.SetOrganSeverity(heart, OrganSeverity.Damaged);

            var state = entMan.System<HealthAnalyzerSystem>().GetHealthAnalyzerUiState(human);
            Assert.That(state.OrganAlerts, Is.Not.Null);
            Assert.That(state.OrganAlerts!.Any(alert => alert.Category == "Heart" && alert.IsInternal), Is.True,
                "A damaged internal heart must be included in the analyzer organ alerts.");

            var heartAlert = state.OrganAlerts!.Single(alert => alert.Category == "Heart");
            Assert.That(heartAlert.Severity, Is.Not.EqualTo(OrganSeverity.Normal));
            Assert.That(heartAlert.IntegrityPercent, Is.LessThan(100f).And.GreaterThanOrEqualTo(0f));
        });
    }
}
