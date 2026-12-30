using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Paper;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Backmen.Paper;

public sealed class PaperUseInHandTest : InteractionTest
{
    [Test]
    public async Task UseInHandOpensPaperUi()
    {
        EntityUid paper = default;
        await Server.WaitPost(() =>
        {
            paper = SEntMan.SpawnEntity("Paper", SEntMan.GetCoordinates(PlayerCoords));
        });
        await Pickup(SEntMan.GetNetEntity(paper));

        await UseInHand();
        await RunTicks(3);

        Assert.That(IsUiOpen(PaperComponent.PaperUiKey.Key), Is.True,
            "Using paper in hand should open the paper UI.");
    }
}
