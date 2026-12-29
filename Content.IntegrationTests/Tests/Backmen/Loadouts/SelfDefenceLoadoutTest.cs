using Content.IntegrationTests.Fixtures;
using Content.Shared.Preferences.Loadouts;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Loadouts;

[TestFixture]
public sealed class SelfDefenceLoadoutTest : GameTest
{
    private static readonly ProtoId<RoleLoadoutPrototype>[] DepartmentHeads =
    {
        "JobCaptain",
        "JobHeadOfPersonnel",
        "JobQuartermaster",
        "JobChiefEngineer",
        "JobResearchDirector",
        "JobHeadOfSecurity",
        "JobChiefMedicalOfficer",
    };

    private static readonly ProtoId<LoadoutGroupPrototype> SelfDefenceDevices = "SelfDefenceDevices";
    private static readonly ProtoId<LoadoutPrototype> TelescopicBaton = "TelescopicBaton";
    private static readonly ProtoId<LoadoutPrototype> Flash = "Flash";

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
            foreach (var job in DepartmentHeads)
            {
                var role = Server.ProtoMan.Index(job);
                Assert.That(role.Groups, Does.Contain(SelfDefenceDevices),
                    $"{job} is missing the self-defence loadout group.");
            }

            var group = Server.ProtoMan.Index(SelfDefenceDevices);
            Assert.That(group.Loadouts, Does.Contain(TelescopicBaton));
            Assert.That(group.Loadouts, Does.Contain(Flash));
            Assert.That(group.Loadouts[0], Is.EqualTo(TelescopicBaton),
                "The default self-defence loadout must stay TelescopicBaton so CMO keeps its starting Flash.");
        });
    }
}
