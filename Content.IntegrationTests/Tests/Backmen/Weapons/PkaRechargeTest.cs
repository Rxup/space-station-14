using System;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Backmen.Weapons;

public sealed class PkaRechargeTest : InteractionTest
{
    private const string Pka = "WeaponProtoKineticAccelerator";
    private const string FireRateUpgrade = "PKAUpgradeFireRateTier2";
    private const float UpgradeCoefficient = 3f;

    private async Task<EntityUid> SpawnPkaWithUpgrade()
    {
        var pkaNet = await PlaceInHands(Pka);
        var pka = ToServer(pkaNet);

        await Server.WaitAssertion(() =>
        {
            var upgrade = SEntMan.SpawnEntity(FireRateUpgrade, SEntMan.GetCoordinates(PlayerCoords));
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainer(pka, "upgrades", out var container), Is.True);
            Assert.That(containers.Insert(upgrade, container!), Is.True);
            SGun.RefreshModifiers(pka);
        });

        return pka;
    }

    [Test]
    public async Task FireRateUpgradeSpeedsBasicAmmoRecharge()
    {
        var pka = await SpawnPkaWithUpgrade();

        await Server.WaitAssertion(() =>
        {
            var recharge = SEntMan.GetComponent<RechargeBasicEntityAmmoComponent>(pka);
            var rechargeSystem = SEntMan.System<RechargeBasicEntityAmmoSystem>();
            var before = STiming.CurTime;
            recharge.NextCharge = null;

            rechargeSystem.Reset(pka);

            var expected = TimeSpan.FromSeconds(recharge.RechargeCooldown / UpgradeCoefficient);
            Assert.That(recharge.NextCharge, Is.Not.Null);
            Assert.That((recharge.NextCharge!.Value - before).TotalSeconds,
                Is.EqualTo(expected.TotalSeconds).Within(0.01),
                "The fire rate upgrade should speed up basic ammo recharge by the same coefficient.");
        });
    }

    [Test]
    public async Task EmptyPkaClickDoesNotBlockNextShot()
    {
        var pka = await SpawnPkaWithUpgrade();
        await Pair.RunSeconds(2.5f);

        await Server.WaitAssertion(() =>
        {
            var ammo = SEntMan.GetComponent<BasicEntityAmmoProviderComponent>(pka);
            var recharge = SEntMan.GetComponent<RechargeBasicEntityAmmoComponent>(pka);
            ammo.Count = 0;
            recharge.NextCharge = STiming.CurTime + TimeSpan.FromSeconds(30);
        });

        await AttemptShoot((NetCoordinates?) null, assert: false);

        await Server.WaitAssertion(() =>
        {
            var ammo = SEntMan.GetComponent<BasicEntityAmmoProviderComponent>(pka);
            ammo.Count = 1;
        });

        await AttemptShoot((NetCoordinates?) null);
    }
}
