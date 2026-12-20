using Content.IntegrationTests.Fixtures;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Body;

/// <summary>
/// Covers the legacy <see cref="BodyPartComponent"/> visual fallback: ordinary body part items without a
/// <see cref="VisualOrganComponent"/> should render on the body layer using their own sprite and the body's
/// skin colour, without changing the explicit VisualOrgan limbs.
/// </summary>
[TestFixture]
public sealed class BodyPartVisualFallbackTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private static readonly Color FirstSkinColor = Color.FromHex("#7B4B3A");
    private static readonly Color SecondSkinColor = Color.FromHex("#4C7C3F");

    private static void RemoveOrgan(IEntityManager entMan, EntityUid body, ProtoId<OrganCategoryPrototype> category)
    {
        var bodySys = entMan.System<BkmBodySharedSystem>();
        var organBody = entMan.System<BodySystem>();

        Assert.That(organBody.TryGetOrganByCategory(body, category, out var organ), Is.True,
            $"Body should have a {category} organ to remove.");
        Assert.That(bodySys.RemoveOrgan(organ.Owner), Is.True, $"Failed to remove {category}.");
    }

    /// <summary>
    /// Mirrors the legacy limb attach path in SharedSurgerySystem: ensure the old BodyPart item is an organ,
    /// assign its category, then insert it into the body.
    /// </summary>
    private static EntityUid AttachLegacyLimb(
        IEntityManager entMan,
        EntityUid body,
        EntProtoId proto,
        ProtoId<OrganCategoryPrototype> category)
    {
        var bodySys = entMan.System<BkmBodySharedSystem>();
        var organBody = entMan.System<BodySystem>();

        var part = entMan.SpawnEntity(proto, MapCoordinates.Nullspace);
        entMan.EnsureComponent<OrganComponent>(part);
        organBody.SetOrganCategory(part, category);
        Assert.That(bodySys.InsertOrganIntoBody(body, part), Is.True,
            $"Failed to attach {proto} as {category}.");

        // Mirror the real TryAttachLimbAsOrgan path, which re-applies the body profile after
        // insertion (RefreshBodyAppearance). Runtime-attached explicit VisualOrgans rely on this
        // profile event being replicated to the client.
        if (organBody.TryGetOrganByCategory(body, "Chest", out var chest)
            && entMan.TryGetComponent<VisualOrganComponent>(chest.Owner, out var chestVisual))
        {
            entMan.System<SharedVisualBodySystem>().ApplyProfile(body, chestVisual.Profile);
        }

        return part;
    }

    private static void AssertBodyLayer(
        IEntityManager entMan,
        EntityUid body,
        HumanoidVisualLayers layerKey,
        string expectedRsiSuffix,
        string expectedState,
        Color? expectedColor = null)
    {
        var spriteSys = entMan.System<SpriteSystem>();
        Assert.That(entMan.TryGetComponent(body, out SpriteComponent? sprite), Is.True,
            "Body should have a sprite.");
        Assert.That(spriteSys.LayerMapTryGet((body, sprite), layerKey, out var index, false), Is.True,
            $"Body should have a {layerKey} sprite layer.");

        var layer = sprite![index];
        Assert.That(layer.RsiState.Name, Is.EqualTo(expectedState),
            $"{layerKey} should display state {expectedState}.");
        Assert.That(layer.ActualRsi, Is.Not.Null, $"{layerKey} should resolve an RSI.");
        Assert.That(layer.ActualRsi!.Path.ToString(), Does.EndWith(expectedRsiSuffix),
            $"{layerKey} should use {expectedRsiSuffix}.");

        if (expectedColor is { } color)
        {
            Assert.That(layer.Color, Is.EqualTo(color),
                $"{layerKey} should be tinted with the body's skin colour.");
        }
    }

    private static void AssertLayerCleared(IEntityManager entMan, EntityUid body, HumanoidVisualLayers layerKey)
    {
        var spriteSys = entMan.System<SpriteSystem>();
        Assert.That(entMan.TryGetComponent(body, out SpriteComponent? sprite), Is.True,
            "Body should have a sprite.");
        Assert.That(spriteSys.LayerMapTryGet((body, sprite), layerKey, out var index, false), Is.True,
            $"Body should have a {layerKey} sprite layer.");
        Assert.That(sprite![index].RsiState.IsValid, Is.False,
            $"{layerKey} should be cleared after removing the legacy limb.");
    }

    [Test]
    public async Task LegacyBodyPart_RendersItemSpriteAndTracksBodyProfile()
    {
        var map = await Pair.CreateTestMap();
        NetEntity netMob = default;
        NetEntity netArm = default;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var mob = entMan.SpawnEntity("MobHuman", map.MapCoords);
            netMob = entMan.GetNetEntity(mob);
            entMan.System<SharedVisualBodySystem>().ApplyProfile(mob, new OrganProfileData
            {
                Sex = Sex.Male,
                SkinColor = FirstSkinColor,
                EyeColor = Color.White,
            });
        });

        await Pair.RunTicksSync(20);

        await Server.WaitAssertion(() => RemoveOrgan(Server.EntMan, Server.EntMan.GetEntity(netMob), "ArmLeft"));

        await Pair.RunTicksSync(20);

        await Client.WaitAssertion(() => AssertLayerCleared(Client.EntMan, Client.EntMan.GetEntity(netMob),
            HumanoidVisualLayers.LArm));

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var arm = AttachLegacyLimb(entMan, entMan.GetEntity(netMob), "LeftArmHuman", "ArmLeft");
            netArm = entMan.GetNetEntity(arm);

            Assert.That(entMan.HasComponent<VisualOrganComponent>(arm), Is.False,
                "Legacy LeftArmHuman should not gain an explicit VisualOrganComponent.");
        });

        await Pair.RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            var entMan = Client.EntMan;
            var mob = entMan.GetEntity(netMob);
            var arm = entMan.GetEntity(netArm);

            Assert.That(entMan.HasComponent<BodyPartComponent>(arm), Is.True);
            Assert.That(entMan.HasComponent<VisualOrganComponent>(arm), Is.False,
                "The visual fallback must not add a VisualOrganComponent to the legacy item.");
            AssertBodyLayer(entMan, mob, HumanoidVisualLayers.LArm,
                "Mobs/Species/Human/parts.rsi", "l_arm", FirstSkinColor);
        });

        // Changing the body profile must also recolour an already attached legacy part.
        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            entMan.System<SharedVisualBodySystem>().ApplyProfile(entMan.GetEntity(netMob), new OrganProfileData
            {
                Sex = Sex.Male,
                SkinColor = SecondSkinColor,
                EyeColor = Color.White,
            });
        });

        await Pair.RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            var entMan = Client.EntMan;
            AssertBodyLayer(entMan, entMan.GetEntity(netMob), HumanoidVisualLayers.LArm,
                "Mobs/Species/Human/parts.rsi", "l_arm", SecondSkinColor);
        });

        // Removing the legacy part again clears the layer so it can host another limb.
        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            Assert.That(entMan.System<BkmBodySharedSystem>().RemoveOrgan(entMan.GetEntity(netArm)), Is.True);
        });

        await Pair.RunTicksSync(20);

        await Client.WaitAssertion(() => AssertLayerCleared(Client.EntMan, Client.EntMan.GetEntity(netMob),
            HumanoidVisualLayers.LArm));

        // A legacy part from another species uses its own item RSI state on the same layer.
        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            AttachLegacyLimb(entMan, entMan.GetEntity(netMob), "LeftArmSkeleton", "ArmLeft");
        });

        await Pair.RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            AssertBodyLayer(Client.EntMan, Client.EntMan.GetEntity(netMob), HumanoidVisualLayers.LArm,
                "Mobs/Species/Skeleton/parts.rsi", "l_arm");
        });

        // The right side maps to the right layer, not just the left one.
        await Server.WaitAssertion(() => RemoveOrgan(Server.EntMan, Server.EntMan.GetEntity(netMob), "ArmRight"));

        await Pair.RunTicksSync(20);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            AttachLegacyLimb(entMan, entMan.GetEntity(netMob), "RightArmHuman", "ArmRight");
        });

        await Pair.RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            AssertBodyLayer(Client.EntMan, Client.EntMan.GetEntity(netMob), HumanoidVisualLayers.RArm,
                "Mobs/Species/Human/parts.rsi", "r_arm", SecondSkinColor);
        });
    }

    [Test]
    public async Task ExplicitVisualOrganLimbs_StillRenderTheirVisualOrganData()
    {
        var map = await Pair.CreateTestMap();
        NetEntity netMob = default;
        NetEntity netPizza = default;
        NetEntity netCybernetic = default;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var mob = entMan.SpawnEntity("MobHuman", map.MapCoords);
            netMob = entMan.GetNetEntity(mob);
            entMan.System<SharedVisualBodySystem>().ApplyProfile(mob, new OrganProfileData
            {
                Sex = Sex.Male,
                SkinColor = FirstSkinColor,
                EyeColor = Color.White,
            });
            RemoveOrgan(entMan, mob, "ArmLeft");
        });

        await Pair.RunTicksSync(20);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var pizza = AttachLegacyLimb(entMan, entMan.GetEntity(netMob), "PizzaLeftArm", "ArmLeft");
            netPizza = entMan.GetNetEntity(pizza);
            Assert.That(entMan.HasComponent<VisualOrganComponent>(pizza), Is.True);
        });

        await Pair.RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            AssertBodyLayer(Client.EntMan, Client.EntMan.GetEntity(netMob), HumanoidVisualLayers.LArm,
                "_Shitmed/Mobs/Species/Misc/Pizza/parts.rsi", "l_arm");
        });

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            Assert.That(entMan.System<BkmBodySharedSystem>().RemoveOrgan(entMan.GetEntity(netPizza)), Is.True);
        });

        await Pair.RunTicksSync(20);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var cybernetic = AttachLegacyLimb(entMan, entMan.GetEntity(netMob), "JawsOfLifeLeftArm", "ArmLeft");
            netCybernetic = entMan.GetNetEntity(cybernetic);
            Assert.That(entMan.HasComponent<VisualOrganComponent>(cybernetic), Is.True);
        });

        await Pair.RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            var entMan = Client.EntMan;
            Assert.That(entMan.HasComponent<VisualOrganComponent>(entMan.GetEntity(netCybernetic)), Is.True);
            AssertBodyLayer(entMan, entMan.GetEntity(netMob), HumanoidVisualLayers.LArm,
                "_Shitmed/Mobs/Species/Cybernetics/bishop/bishop_main.rsi", "l_arm-combined");
        });
    }
}
