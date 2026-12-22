using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Backmen.Body.OrganRelations;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Body;

/// <summary>
/// Nubody external organs live flat in the body container, so their Woundable hierarchy
/// must mirror <see cref="OrganRelationSystem"/> instead of container insertion.
/// </summary>
[TestFixture]
public sealed class NubodyWoundableTopologyTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private static readonly Dictionary<ProtoId<OrganCategoryPrototype>, ProtoId<OrganCategoryPrototype>> ExpectedParents = new()
    {
        { "Head", "Chest" },
        { "ArmLeft", "Chest" },
        { "ArmRight", "Chest" },
        { "LegLeft", "Chest" },
        { "LegRight", "Chest" },
        { "HandLeft", "ArmLeft" },
        { "HandRight", "ArmRight" },
        { "FootLeft", "LegLeft" },
        { "FootRight", "LegRight" },
    };

    [Test]
    public async Task HumanNubody_WoundableHierarchyMirrorsOrganRelations()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BodySystem>();
            var woundSys = entMan.System<WoundSystem>();

            var body = entMan.SpawnEntity("MobHuman", map.MapCoords);
            Assert.That(bodySys.TryGetOrganByCategory(body, "Chest", out var chest), Is.True,
                "Human should have a chest organ.");

            var organs = new Dictionary<ProtoId<OrganCategoryPrototype>, EntityUid>
            {
                ["Chest"] = chest.Owner,
            };

            foreach (var childCategory in ExpectedParents.Keys)
            {
                Assert.That(bodySys.TryGetOrganByCategory(body, childCategory, out var organ), Is.True,
                    $"Human should have organ {childCategory}.");
                organs[childCategory] = organ.Owner;
            }

            var chestWoundable = entMan.GetComponent<WoundableComponent>(chest.Owner);
            Assert.That(chestWoundable.ParentWoundable, Is.Null, "Chest must be the topology root.");
            Assert.That(chestWoundable.RootWoundable, Is.EqualTo(chest.Owner));
            Assert.That(woundSys.IsWoundableRoot(chest.Owner), Is.True);

            foreach (var (childCategory, parentCategory) in ExpectedParents)
            {
                var child = organs[childCategory];
                var parent = organs[parentCategory];
                var childWoundable = entMan.GetComponent<WoundableComponent>(child);
                var parentWoundable = entMan.GetComponent<WoundableComponent>(parent);

                Assert.Multiple(() =>
                {
                    Assert.That(childWoundable.ParentWoundable, Is.EqualTo(parent),
                        $"{childCategory} should have parent woundable {parentCategory}.");
                    Assert.That(childWoundable.RootWoundable, Is.EqualTo(chest.Owner),
                        $"{childCategory} root woundable should be the chest.");
                    Assert.That(parentWoundable.ChildWoundables, Does.Contain(child),
                        $"{parentCategory} should list {childCategory} as a woundable child.");
                    Assert.That(woundSys.IsWoundableRoot(child), Is.False,
                        $"{childCategory} must not be a woundable root.");
                });
            }

            var armLeft = organs["ArmLeft"];
            var handLeft = organs["HandLeft"];

            var handChildren = woundSys.GetAllWoundableChildren(handLeft).Select(x => x.Owner).ToHashSet();
            Assert.That(handChildren, Is.EquivalentTo(new[] { handLeft }),
                "Hand should have no woundable children besides itself.");

            var armChildren = woundSys.GetAllWoundableChildren(armLeft).Select(x => x.Owner).ToHashSet();
            Assert.That(armChildren, Is.EquivalentTo(new[] { armLeft, handLeft }),
                "Arm should contain exactly itself and its hand.");

            var chestChildren = woundSys.GetAllWoundableChildren(chest.Owner).Select(x => x.Owner).ToHashSet();
            Assert.That(chestChildren, Is.EquivalentTo(organs.Values),
                "Chest should reach every external woundable of the human body.");
        });
    }

    [Test]
    public async Task Orphan_DetachesWoundableAndRelateRestoresIt()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BodySystem>();
            var relationSys = entMan.System<OrganRelationSystem>();
            var woundSys = entMan.System<WoundSystem>();

            var body = entMan.SpawnEntity("MobHuman", map.MapCoords);
            Assert.That(bodySys.TryGetOrganByCategory(body, "Chest", out var chest), Is.True);
            Assert.That(bodySys.TryGetOrganByCategory(body, "ArmLeft", out var arm), Is.True);
            Assert.That(bodySys.TryGetOrganByCategory(body, "HandLeft", out var hand), Is.True);

            relationSys.Orphan(hand.Owner);

            var armWoundable = entMan.GetComponent<WoundableComponent>(arm.Owner);
            var handWoundable = entMan.GetComponent<WoundableComponent>(hand.Owner);

            Assert.Multiple(() =>
            {
                Assert.That(handWoundable.ParentWoundable, Is.Null,
                    "Orphaned hand should lose its woundable parent.");
                Assert.That(handWoundable.RootWoundable, Is.EqualTo(hand.Owner),
                    "Orphaned hand should become its own woundable root.");
                Assert.That(armWoundable.ChildWoundables, Does.Not.Contain(hand.Owner),
                    "Arm should drop the orphaned hand.");
                Assert.That(woundSys.IsWoundableRoot(hand.Owner), Is.True);
                Assert.That(armWoundable.ParentWoundable, Is.EqualTo(chest.Owner),
                    "The arm itself stays attached to the chest.");
                Assert.That(armWoundable.RootWoundable, Is.EqualTo(chest.Owner));
            });

            relationSys.Relate(arm.Owner, hand.Owner);

            Assert.Multiple(() =>
            {
                Assert.That(handWoundable.ParentWoundable, Is.EqualTo(arm.Owner),
                    "Re-related hand should be attached to its arm again.");
                Assert.That(handWoundable.RootWoundable, Is.EqualTo(chest.Owner));
                Assert.That(armWoundable.ChildWoundables, Does.Contain(hand.Owner));
                Assert.That(woundSys.IsWoundableRoot(hand.Owner), Is.False);
            });
        });
    }

    [Test]
    public async Task AmputateArm_DetachesArmAndHandWoundablesFromPatient()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BodySystem>();
            var woundSys = entMan.System<WoundSystem>();

            var body = entMan.SpawnEntity("MobHuman", map.MapCoords);
            Assert.That(bodySys.TryGetOrganByCategory(body, "Chest", out var chest), Is.True);
            Assert.That(bodySys.TryGetOrganByCategory(body, "ArmLeft", out var arm), Is.True);
            Assert.That(bodySys.TryGetOrganByCategory(body, "HandLeft", out var hand), Is.True);

            woundSys.AmputateWoundable(chest.Owner, arm.Owner);

            var chestWoundable = entMan.GetComponent<WoundableComponent>(chest.Owner);
            var armWoundable = entMan.GetComponent<WoundableComponent>(arm.Owner);
            var handWoundable = entMan.GetComponent<WoundableComponent>(hand.Owner);

            Assert.Multiple(() =>
            {
                Assert.That(chestWoundable.ChildWoundables, Does.Not.Contain(arm.Owner),
                    "Chest should no longer list the amputated arm.");
                Assert.That(armWoundable.ParentWoundable, Is.Null);
                Assert.That(armWoundable.RootWoundable, Is.EqualTo(arm.Owner));
                Assert.That(handWoundable.ParentWoundable, Is.Null,
                    "The hand is amputated together with its arm and becomes its own root.");
                Assert.That(handWoundable.RootWoundable, Is.EqualTo(hand.Owner));
                Assert.That(woundSys.IsWoundableRoot(arm.Owner), Is.True);
                Assert.That(woundSys.IsWoundableRoot(hand.Owner), Is.True);
            });
        });
    }

    [Test]
    public async Task ArachneGraft_WoundableHierarchyFollowsGraftRelations()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var bodyOrgans = entMan.System<BodySystem>();
            var organRelations = entMan.System<OrganRelationInitializerSystem>();

            var body = entMan.SpawnEntity("MobHuman", map.MapCoords);
            Assert.That(bodyOrgans.TryGetOrganByCategory(body, "Chest", out var chest), Is.True);
            var chestUid = chest.Owner;

            // Mirror graftarachne: remove human legs before installing the spider parts.
            foreach (var category in new ProtoId<OrganCategoryPrototype>[] { "LegLeft", "LegRight" })
            {
                if (bodyOrgans.TryGetOrganByCategory(body, category, out var leg))
                    bodySys.RemoveOrgan(leg);
            }

            InsertGraft(entMan, bodySys, bodyOrgans, organRelations, body, "BioSynthArachneFront", "ArachneFront");
            InsertGraft(entMan, bodySys, bodyOrgans, organRelations, body, "BioSynthArachneAbdomen", "ArachneAbdomen");

            foreach (var slot in SurgeryBodyPartMapping.SpiderLegLeftSlots)
                InsertGraft(entMan, bodySys, bodyOrgans, organRelations, body, "BioSynthSpiderLegLeft", slot);

            foreach (var slot in SurgeryBodyPartMapping.SpiderLegRightSlots)
                InsertGraft(entMan, bodySys, bodyOrgans, organRelations, body, "BioSynthSpiderLegRight", slot);

            Assert.That(bodyOrgans.TryGetOrganByCategory(body, "ArachneFront", out var front), Is.True);
            Assert.That(bodyOrgans.TryGetOrganByCategory(body, "ArachneAbdomen", out var abdomen), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<WoundableComponent>(front.Owner).ParentWoundable, Is.EqualTo(chestUid));
                Assert.That(entMan.GetComponent<WoundableComponent>(front.Owner).RootWoundable, Is.EqualTo(chestUid));
                Assert.That(entMan.GetComponent<WoundableComponent>(abdomen.Owner).ParentWoundable, Is.EqualTo(chestUid));
                Assert.That(entMan.GetComponent<WoundableComponent>(abdomen.Owner).RootWoundable, Is.EqualTo(chestUid));
            });

            foreach (var slot in SurgeryBodyPartMapping.SpiderLegLeftSlots)
            {
                Assert.That(bodyOrgans.TryGetOrganByCategory(body, slot, out var leg), Is.True, slot.ToString());
                Assert.That(entMan.GetComponent<WoundableComponent>(leg.Owner).ParentWoundable, Is.EqualTo(abdomen.Owner),
                    $"{slot} should hang off the spider abdomen.");
                Assert.That(entMan.GetComponent<WoundableComponent>(leg.Owner).RootWoundable, Is.EqualTo(chestUid),
                    $"{slot} root should be the chest.");
            }

            foreach (var slot in SurgeryBodyPartMapping.SpiderLegRightSlots)
            {
                Assert.That(bodyOrgans.TryGetOrganByCategory(body, slot, out var leg), Is.True, slot.ToString());
                Assert.That(entMan.GetComponent<WoundableComponent>(leg.Owner).ParentWoundable, Is.EqualTo(front.Owner),
                    $"{slot} should hang off the spider cephalothorax.");
                Assert.That(entMan.GetComponent<WoundableComponent>(leg.Owner).RootWoundable, Is.EqualTo(chestUid),
                    $"{slot} root should be the chest.");
            }

            // Detaching the graft moves its subtree into a bundle and re-roots it at the graft itself.
            Assert.That(bodySys.RemoveOrgan(abdomen.Owner, abdomen.Comp), Is.True);
            var abdomenWoundable = entMan.GetComponent<WoundableComponent>(abdomen.Owner);
            Assert.Multiple(() =>
            {
                Assert.That(abdomenWoundable.ParentWoundable, Is.Null);
                Assert.That(abdomenWoundable.RootWoundable, Is.EqualTo(abdomen.Owner));
            });

            foreach (var slot in SurgeryBodyPartMapping.SpiderLegLeftSlots)
            {
                Assert.That(bodyOrgans.TryGetOrganByCategory(body, slot, out _), Is.False,
                    $"{slot} should leave the body together with its abdomen.");

                var leg = FindDetachedChild(entMan, abdomen.Owner, slot);
                Assert.That(leg, Is.Not.EqualTo(EntityUid.Invalid), $"{slot} should stay related to the abdomen.");
                Assert.That(entMan.GetComponent<WoundableComponent>(leg).ParentWoundable, Is.EqualTo(abdomen.Owner));
                Assert.That(entMan.GetComponent<WoundableComponent>(leg).RootWoundable, Is.EqualTo(abdomen.Owner));
            }
        });
    }

    private static void InsertGraft(
        IEntityManager entMan,
        BkmBodySharedSystem bodySys,
        BodySystem bodyOrgans,
        OrganRelationInitializerSystem organRelations,
        EntityUid body,
        EntProtoId graftId,
        ProtoId<OrganCategoryPrototype> category)
    {
        if (!entMan.TryGetComponent(body, out BodyComponent? bodyComp))
            return;

        if (bodyOrgans.TryGetOrganByCategory((body, bodyComp), category, out _))
            return;

        var graft = entMan.SpawnEntity(graftId, MapCoordinates.Nullspace);

        if (SurgeryBodyPartMapping.IsSpiderLegCategory(category))
            bodyOrgans.SetOrganCategory(graft, category);

        bodySys.InsertOrganIntoBody(body, graft);
        organRelations.WireGraftRelationships((body, bodyComp));
        bodySys.SyncLegEntitiesForBody((body, bodyComp));
    }

    private static EntityUid FindDetachedChild(IEntityManager entMan, EntityUid parent, ProtoId<OrganCategoryPrototype> category)
    {
        foreach (var child in entMan.System<OrganRelationSystem>().AllChildren(parent))
        {
            if (entMan.TryGetComponent(child, out OrganComponent? organ) && organ.Category == category)
                return child.Owner;
        }

        return EntityUid.Invalid;
    }
}
