using Content.IntegrationTests.Fixtures;
using Content.Shared.Preferences.Loadouts;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Loadouts;

[TestFixture]
public sealed class SelfDefenceLoadoutTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task DepartmentHeadsCanChooseSelfDefenceDevices()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var job in new[]
                     {
                         "JobCaptain",
                         "JobHeadOfPersonnel",
                         "JobQuartermaster",
                         "JobChiefEngineer",
                         "JobResearchDirector",
                         "JobHeadOfSecurity",
                         "JobChiefMedicalOfficer",
                     })
            {
                var role = Server.ProtoMan.Index<RoleLoadoutPrototype>(job);
                Assert.That(role.Groups, Does.Contain(new ProtoId<LoadoutGroupPrototype>("SelfDefenceDevices")),
                    $"{job} is missing the self-defence loadout group.");
            }

            var group = Server.ProtoMan.Index<LoadoutGroupPrototype>("SelfDefenceDevices");
            Assert.That(group.Loadouts, Does.Contain(new ProtoId<LoadoutPrototype>("TelescopicBaton")));
            Assert.That(group.Loadouts, Does.Contain(new ProtoId<LoadoutPrototype>("Flash")));
        });
    }
}
