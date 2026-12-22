using Content.IntegrationTests.Fixtures;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Body;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Surgery;

/// <summary>
/// Legacy limb items (cybernetic prosthetics and joke pizza arms) get their OrganComponent
/// category assigned at runtime during attachment. The client surgery UI must receive that
/// category to recognize the inserted part and advance from "insert part" to sealing.
/// </summary>
[TestFixture]
public sealed class ProstheticSurgeryUiSyncTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task RuntimeAssignedLegacyLimbCategory_ReplicatesToClient()
    {
        var map = await Pair.CreateTestMap();
        NetEntity humanNet = default;
        NetEntity pizzaNet = default;
        NetEntity cyberneticNet = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var body = entMan.System<BodySystem>();

            var human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            humanNet = entMan.GetNetEntity(human);

            // Pizza arm: no OrganComponent in the prototype, created when the limb is attached.
            Assert.That(body.TryGetOrganByCategory(human, "ArmLeft", out var oldArm), Is.True);
            Assert.That(bodySys.RemoveOrgan(oldArm.Owner), Is.True);
            var pizza = entMan.SpawnAtPosition("PizzaLeftArm", map.GridCoords);
            entMan.EnsureComponent<OrganComponent>(pizza);
            body.SetOrganCategory(pizza, "ArmLeft");
            Assert.That(bodySys.InsertOrganIntoBody(human, pizza), Is.True);
            pizzaNet = entMan.GetNetEntity(pizza);

            // Cybernetic arm: OrganComponent exists in the prototype but its Category is set at attachment.
            Assert.That(body.TryGetOrganByCategory(human, "ArmRight", out var oldRightArm), Is.True);
            Assert.That(bodySys.RemoveOrgan(oldRightArm.Owner), Is.True);
            var cybernetic = entMan.SpawnAtPosition("JawsOfLifeRightArm", map.GridCoords);
            Assert.That(entMan.HasComponent<OrganComponent>(cybernetic), Is.True);
            body.SetOrganCategory(cybernetic, "ArmRight");
            Assert.That(bodySys.InsertOrganIntoBody(human, cybernetic), Is.True);
            cyberneticNet = entMan.GetNetEntity(cybernetic);
        });

        await Pair.RunTicksSync(20);

        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.EntMan.GetComponent<OrganComponent>(Client.EntMan.GetEntity(pizzaNet)).Category,
                Is.EqualTo("ArmLeft"), "The client must receive the runtime-assigned pizza arm category.");
            Assert.That(Client.EntMan.GetComponent<OrganComponent>(Client.EntMan.GetEntity(cyberneticNet)).Category,
                Is.EqualTo("ArmRight"), "The client must receive the runtime-assigned cybernetic arm category.");

            var clientBody = Client.EntMan.GetEntity(humanNet);
            var body = Client.EntMan.System<BodySystem>();
            Assert.That(body.TryGetOrganByCategory(clientBody, "Chest", out var chest), Is.True);

            var surgery = Client.EntMan.System<Content.Client.Backmen.Surgery.SurgerySystem>();
            var attachLeftArm = surgery.GetSingleton("SurgeryAttachLeftArm")!.Value;
            var attachRightArm = surgery.GetSingleton("SurgeryAttachRightArm")!.Value;

            Assert.That(surgery.IsStepComplete(clientBody, chest.Owner, "SurgeryStepInsertFeature", attachLeftArm), Is.True,
                "The client surgery UI must recognize the inserted pizza arm and advance to sealing.");
            Assert.That(surgery.IsStepComplete(clientBody, chest.Owner, "SurgeryStepInsertFeature", attachRightArm), Is.True,
                "The client surgery UI must recognize the inserted cybernetic arm and advance to sealing.");
        });
    }
}
