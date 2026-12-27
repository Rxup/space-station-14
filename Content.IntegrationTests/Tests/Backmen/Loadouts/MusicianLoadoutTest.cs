using Content.IntegrationTests.Fixtures;
using Content.Shared.Preferences.Loadouts;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Loadouts;

[TestFixture]
public sealed class MusicianLoadoutTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task MusicianCanChooseInstruments()
    {
        await Server.WaitAssertion(() =>
        {
            var musician = Server.ProtoMan.Index<RoleLoadoutPrototype>("JobMusician");
            Assert.That(musician.Groups, Does.Contain(new ProtoId<LoadoutGroupPrototype>("Instruments")));

            var instruments = Server.ProtoMan.Index<LoadoutGroupPrototype>("Instruments");
            Assert.That(instruments.Loadouts, Is.Not.Empty);
            Assert.That(instruments.MaxLimit, Is.GreaterThan(0));
        });
    }
}
