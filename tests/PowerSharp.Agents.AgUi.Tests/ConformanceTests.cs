// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Agents.TestKit;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agents.AgUi.Tests;

/// <summary>
/// Plays the scenarios of the host as an AG-UI client (TR-AGT-003). <see cref="StreamRules"/> checks each stream against the published schema and the rules of order, the host
/// must do the same as without the protocol, and what goes over the wire is in a golden file.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AGT-003")]
[Requirement("TR-AGT-001")]
public sealed class ConformanceTests
{
    private const string Prefix = "Scenarios.";

    public static IEnumerable<string> Names => typeof(ConformanceTests).Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal))
        .Select(name => Path.GetFileNameWithoutExtension(name[Prefix.Length..]))
        .Order(StringComparer.Ordinal);

    [TestMethod]
    [DynamicData(nameof(Names))]
    public async Task Scenario_ThroughTheProtocol_IsTheSameAndConforms(string name)
    {
        string script = Encoding.UTF8.GetString(SpecSchema.ReadFixture(Prefix + name + ".json"));
        await using var door = new ScenarioAgUiDoor();
        string transcript;
        await using (var runner = new ScenarioRunner(script, door: door))
        {
            transcript = await runner.RunAsync();
        }

        await using (var reference = new ScenarioRunner(script, door: new ReferenceDoor()))
        {
            Assert.AreEqual(await reference.RunAsync(), transcript);
        }

        Snapshot.Match(door.Streams.ToString(), name);
    }

    [TestMethod]
    public void Scenarios_AreAllHere()
    {
        Assert.HasCount(14, Names);
    }

    [TestMethod]
    public void Schema_IsTheRevisionThatIsWrittenDown()
    {
        Assert.AreEqual("4b5c93226838a0e72d88e6c5df20633c686c49fcb75d9be2815c6cbf9e48e71a", SpecSchema.Instance.Digest);
    }

    [TestMethod]
    [DataRow("""{"type":"RUN_STARTED","threadId":"t"}""")]
    [DataRow("""{"type":"RUN_STARTED","threadId":"t","runId":"r","later":1}""")]
    [DataRow("""{"type":"TEXT_MESSAGE_CONTENT","messageId":"m","delta":null}""")]
    [DataRow("""{"type":"RUN_FINISHED","threadId":"t","runId":"r","outcome":{"type":"interrupt","interrupts":[]}}""")]
    [DataRow("""{"type":"STATE_DELTA","delta":[{"op":"change","path":"/a"}]}""")]
    [DataRow("""{"type":"NEW_EVENT"}""")]
    public void Schema_RefusesWhatDoesNotConform(string json)
    {
        Assert.IsNotEmpty(SpecSchema.Instance.Validate(JsonElement.Parse(json)), "Without this, a stream that conforms would mean nothing.");
    }
}
