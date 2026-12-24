// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Agents.TestKit;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agents.A2A.Tests;

/// <summary>
/// Plays the scenarios of the host as an A2A client (TR-AGT-005). <see cref="A2AStream"/> checks each event against the published definition and the rules of order, the host must do
/// the same as without the protocol, and what goes over the wire is in a golden file, which is the same for both bindings.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AGT-005")]
[Requirement("TR-AGT-001")]
[Requirement("SR-AGT-030")]
public sealed class ConformanceTests
{
    private const string Prefix = "Scenarios.";

    // A client of A2A has no selection: only the model of this one asks for it.
    private const string WithClientState = "edit-with-a-selection";

    public static IEnumerable<string> AllNames => typeof(ConformanceTests).Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal))
        .Select(name => Path.GetFileNameWithoutExtension(name[Prefix.Length..]))
        .Order(StringComparer.Ordinal);

    public static IEnumerable<object[]> Scenarios => AllNames.Where(name => name != WithClientState).SelectMany(name => Enum.GetValues<Way>().Select(way => new object[] { name, way }));

    [TestMethod]
    [DynamicData(nameof(Scenarios))]
    public async Task Scenario_ThroughTheProtocol_IsTheSameAndConforms(string name, Way way)
    {
        string script = Encoding.UTF8.GetString(ProtocolSchema.ReadFixture(Prefix + name + ".json"));
        await using var door = new ScenarioA2ADoor(way);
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
        Assert.HasCount(14, AllNames);
        Assert.HasCount(26, Scenarios);
        Assert.Contains("currentSlide", Encoding.UTF8.GetString(ProtocolSchema.ReadFixture(Prefix + WithClientState + ".json")));
    }

    [TestMethod]
    public void Definitions_AreTheRevisionThatIsWrittenDown()
    {
        CollectionAssert.AreEqual(
            (string[])["6b6560c726289734799b7d5883be84e4cc0452600736db0f811341bac43b8d62", "e195bf96ab630c69797851970203e1b2b6b19528f2e9803b7d904b91a5104016"], ProtocolSchema.Instance.Digests.ToArray());
        CollectionAssert.AreEqual((string[])["id", "status"], ProtocolSchema.Instance.RequiredOf("Task").ToArray());
        CollectionAssert.AreEqual((string[])["tasks", "nextPageToken", "pageSize", "totalSize"], ProtocolSchema.Instance.RequiredOf("ListTasksResponse").ToArray());
    }

    [TestMethod]
    [DataRow("Task", """{"id":"t"}""")]
    [DataRow("Task", """{"id":"t","status":{"state":"TASK_STATE_WORKING"},"later":1}""")]
    [DataRow("Task", """{"id":"t","context_id":"c","status":{"state":"TASK_STATE_WORKING"}}""")]
    [DataRow("Task", """{"id":"t","status":{"state":"working"}}""")]
    [DataRow("Task", """{"id":"t","status":{"state":"TASK_STATE_WORKING","timestamp":"2026-01-01T00:00:00+01:00"}}""")]
    [DataRow("Part", """{"text":"a","url":"b"}""")]
    [DataRow("Part", """{"mediaType":"text/plain"}""")]
    [DataRow("Part", """{"raw":"a-_b"}""")]
    [DataRow("StreamResponse", """{}""")]
    [DataRow("StreamResponse", """{"statusUpdate":{"taskId":"t","status":{"state":"TASK_STATE_WORKING"}}}""")]
    [DataRow("ListTasksResponse", """{"tasks":[],"pageSize":1,"totalSize":0}""")]
    [DataRow("ListTasksResponse", """{"tasks":[{"id":"t"}],"pageSize":1,"totalSize":0,"nextPageToken":""}""")]
    public void Definitions_RefuseWhatDoesNotConform(string message, string json)
    {
        Assert.IsNotEmpty(ProtocolSchema.Instance.Validate(JsonElement.Parse(json), message), "Without this, an answer that conforms would mean nothing.");
    }

    [TestMethod]
    public void EachError_HasTheCodesOfTheSpecification()
    {
        // The tables in sections 5.4 and 9.5 of A2A 1.0.
        (A2AError Error, int Rpc, int Http, string Status, string? Reason)[] table =
        [
            (A2AError.TaskNotFound, -32001, 404, "NOT_FOUND", "TASK_NOT_FOUND"),
            (A2AError.TaskNotCancelable, -32002, 400, "FAILED_PRECONDITION", "TASK_NOT_CANCELABLE"),
            (A2AError.PushNotificationNotSupported, -32003, 400, "FAILED_PRECONDITION", "PUSH_NOTIFICATION_NOT_SUPPORTED"),
            (A2AError.UnsupportedOperation, -32004, 400, "FAILED_PRECONDITION", "UNSUPPORTED_OPERATION"),
            (A2AError.ContentTypeNotSupported, -32005, 400, "INVALID_ARGUMENT", "CONTENT_TYPE_NOT_SUPPORTED"),
            (A2AError.VersionNotSupported, -32009, 400, "FAILED_PRECONDITION", "VERSION_NOT_SUPPORTED"),
            (A2AError.ParseError, -32700, 400, "INVALID_ARGUMENT", null),
            (A2AError.InvalidRequest, -32600, 400, "INVALID_ARGUMENT", null),
            (A2AError.MethodNotFound, -32601, 404, "NOT_FOUND", null),
            (A2AError.InvalidParams, -32602, 400, "INVALID_ARGUMENT", null),
            (A2AError.Internal, -32603, 500, "INTERNAL", null),
        ];
        foreach ((A2AError error, int rpc, int http, string status, string? reason) in table)
        {
            Assert.AreEqual((rpc, http, status, reason), (error.RpcCode, error.HttpStatus, error.Status, error.Reason));
        }
    }

    [TestMethod]
    public void EachFailureOfTheHost_HasItsError()
    {
        // The A2A column of spec 41 section 5.5, as far as the failure is not a state of the task. TaskMappingTests and InteractionRoundTripTests have the states.
        (string Code, A2AError Error)[] table =
        [
            ("PSA4101", A2AError.InvalidParams),
            ("PSA4102", A2AError.UnsupportedOperation),
            ("PSA4103", A2AError.UnsupportedOperation),
            ("PSA4104", A2AError.InvalidParams),
            ("PSA4105", A2AError.UnsupportedOperation),
            ("PSA4106", A2AError.UnsupportedOperation),
            ("PSA4107", A2AError.Internal),
            ("PSA4108", A2AError.Internal),
            ("PSA4109", A2AError.Internal),
            ("PSA4110", A2AError.InvalidParams),
            ("PSA4111", A2AError.Internal),
            ("PSA4112", A2AError.ContentTypeNotSupported),
            ("PSA4113", A2AError.VersionNotSupported),
            ("PSA4114", A2AError.Internal),
        ];
        foreach ((string code, A2AError error) in table)
        {
            A2AException mapped = A2AErrorMapper.Map(new AgentHostException(code), "message");
            Assert.AreSame(error, mapped.Error, code);
            Assert.AreEqual(code, mapped.Code);
            Assert.AreEqual("message", mapped.Field);
        }

        Assert.AreSame(A2AError.Unavailable, A2AErrorMapper.Map(new ObjectDisposedException("a")).Error);
        A2AException defect = A2AErrorMapper.Map(new InvalidOperationException("a secret"));
        Assert.AreSame(A2AError.Internal, defect.Error);
        Assert.DoesNotContain("secret", defect.Message);
    }
}
