// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.State;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-070")]
[Requirement("SR-AGT-010")]
public sealed class AgentUiStateContractTests
{
    // The example of spec 41 section 5.2, with whole IDs.
    private const string Sample = """
        {
          "schemaVersion": 1,
          "seq": 412,
          "workspace": { "id": "w_9f", "title": "Q3 review", "version": 87, "etag": "0011223344556677-87", "slideSize": { "widthEmu": 12192000, "heightEmu": 6858000 },
                         "canUndo": true, "canRedo": false, "saved": true, "error": null },
          "slides": [ { "ref": "slide:256", "index": 1, "title": "Q3 review", "hidden": false, "layout": "Title Slide", "rev": 80,
                        "lint": { "error": 0, "warning": 1, "info": 0 } } ],
          "run": { "id": "r_41", "threadId": "t_7c", "state": "waiting", "channel": "agui", "startedAt": "2026-12-05T10:15:30Z",
                   "usage": { "modelCalls": 3, "toolCalls": 7, "inputTokens": 18234, "outputTokens": 912 }, "versions": [85, 86, 87] },
          "interactions": [ { "id": "i_c2", "kind": "approval", "title": "Delete 3 slides?", "expiresAt": "2026-12-05T10:46:02Z", "toolCallId": "call_7" } ],
          "lint": { "counts": { "error": 0, "warning": 4, "info": 9 }, "truncated": false,
                    "top": [ { "code": "PSL3820", "severity": "warning", "ref": "slide:258/shape:4", "message": "Text overflows its shape" } ] },
          "artifacts": [ { "id": "a_03", "name": "q3-review.pdf", "mediaType": "application/pdf", "size": 482113, "version": 87 } ],
          "plan": null,
          "focus": { "slide": "slide:258", "refs": ["slide:258/shape:4"] }
        }
        """;

    private static readonly AgentUiState s_state = new()
    {
        Seq = 412,
        Workspace = new WorkspaceSummary("w_9f", "Q3 review", 87, "0011223344556677-87", new SlideDimensions(12_192_000, 6_858_000), true, false, true, null),
        Slides =
        [
            new SlideSummary
            {
                Ref = ElementRef.Parse("slide:256"), Index = 1, Title = "Q3 review", Hidden = false, Layout = "Title Slide", Rev = 80, Lint = new LintCounts(0, 1, 0),
            },
        ],
        Run = new RunSummary(
            "r_41",
            "t_7c",
            RunState.Waiting,
            ChangeChannel.AgUi,
            new DateTimeOffset(2026, 12, 5, 12, 15, 30, TimeSpan.FromHours(2)),
            new RunUsage(3, 7, 18_234, 912),
            [85, 86, 87]),
        Interactions =
        [
            new InteractionSummary("i_c2", InteractionKind.Approval, "Delete 3 slides?", new DateTimeOffset(2026, 12, 5, 10, 46, 2, TimeSpan.Zero)) { ToolCallId = "call_7" },
        ],
        Lint = new LintSummary(
            new LintCounts(0, 4, 9), false, [new LintEntry("PSL3820", DiagnosticSeverity.Warning, ElementRef.Parse("slide:258/shape:4"), "Text overflows its shape")]),
        Artifacts = [new ArtifactSummary("a_03", "q3-review.pdf", "application/pdf", 482_113) { Version = 87 }],
        Focus = new StateFocus(ElementRef.Parse("slide:258"), [ElementRef.Parse("slide:258/shape:4")]),
    };

    [TestMethod]
    public void ToJson_TheExampleOfTheSpec_IsTheSameByteForByte()
    {
        Assert.AreEqual(JsonNode.Parse(Sample)!.ToJsonString(), s_state.ToJson());
        AssertValid("agent-ui-state", s_state.ToJson());
    }

    [TestMethod]
    public void ToJson_OtherCulture_GivesTheSame()
    {
        string expected = s_state.ToJson();
        CultureInfo before = CultureInfo.CurrentCulture;
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberGroupSeparator = "'";
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.DateTimeFormat.DateSeparator = "/";
        culture.DateTimeFormat.TimeSeparator = ".";
        CultureInfo.CurrentCulture = culture;
        try
        {
            Assert.AreEqual(expected, s_state.ToJson());
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [TestMethod]
    public void ToJson_WithoutValues_WritesNullForMembersAndNothingInLists()
    {
        AgentUiState state = s_state with
        {
            Workspace = s_state.Workspace with { Error = "PSA4114" },
            Slides = [s_state.Slides[0] with { Title = null, Layout = null }],
            Run = null,
            Interactions = [s_state.Interactions[0] with { ToolCallId = null }],
            Artifacts = [s_state.Artifacts[0] with { Version = null }],
            Plan = new PlanSummary([new PlanStep("Write the title", PlanStepStatus.Active)]),
            Focus = null,
        };

        string json = state.ToJson();

        AssertValid("agent-ui-state", json);
        JsonObject members = JsonNode.Parse(json)!.AsObject();
        Assert.IsTrue(members.ContainsKey("run") && members.ContainsKey("focus"));
        Assert.IsFalse(members["slides"]![0]!.AsObject().ContainsKey("title"));
        Assert.IsFalse(members["slides"]![0]!.AsObject().ContainsKey("layout"));
        Assert.IsFalse(members["interactions"]![0]!.AsObject().ContainsKey("toolCallId"));
        Assert.IsFalse(members["artifacts"]![0]!.AsObject().ContainsKey("version"));
        Assert.AreEqual("""{"steps":[{"text":"Write the title","status":"active"}]}""", members["plan"]!.ToJsonString());
    }

    [TestMethod]
    public void ToJson_TextOfTheDeck_KeepsLettersAndEscapesMarksAndMarkup()
    {
        string json = (s_state with { Slides = [s_state.Slides[0] with { Title = "Zürich \u6771\u4EAC </script> \u202Eabc\u0000" }] }).ToJson();

        Assert.Contains("Zürich \u6771\u4EAC \\u003C/script\\u003E \\u202Eabc\\u0000", json);
    }

    [TestMethod]
    [Requirement("FR-AGT-071")]
    public void ClientState_ExampleOfTheSpec_IsRead()
    {
        const string Json = """{ "currentSlide": "slide:258", "selection": ["slide:258/shape:4"], "view": { "zoom": 1.0 } }""";

        ClientState client = JsonSerializer.Deserialize(Json, AgentUiStateJsonContext.Default.ClientState)!;

        Assert.AreEqual(ElementRef.Parse("slide:258"), client.CurrentSlide);
        Assert.AreEqual(ElementRef.Parse("slide:258/shape:4"), client.Selection.Single());
        Assert.AreEqual(1.0, client.View!.Zoom);
        AssertValid("agent-client-state", Json);
        AssertValid("agent-client-state", "{}");
        Assert.IsEmpty(JsonSerializer.Deserialize("{}", AgentUiStateJsonContext.Default.ClientState)!.Selection);
        string tooMany = "{\"selection\":[" + string.Join(',', Enumerable.Repeat("\"slide:1\"", ClientState.MaxSelection + 1)) + "]}";
        Assert.IsFalse(Schema("agent-client-state").Validate(JsonElement.Parse(tooMany)).IsValid);
    }

    [TestMethod]
    public async Task StateOfAHost_IsValid()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One", "Two");
        _ = await host.ApplyAsync(TestHost.Ann, id, """{"op":"addSlide","layout":{"type":"blank"}}""");

        AssertValid("agent-ui-state", (await host.GetStateAsync(TestHost.Ann, id)).ToJson());
    }

    internal static void AssertValid(string schema, string json)
    {
        using var document = JsonDocument.Parse(json);
        JsonSchemaValidationResult result = Schema(schema).Validate(document.RootElement);
        Assert.IsTrue(result.IsValid, string.Join("; ", result.Violations));
    }

    // The published schemas are in the core assembly.
    private static JsonSchemaValidator Schema(string name)
    {
        string resource = typeof(Presentation).Assembly.GetManifestResourceNames().Single(item => item.EndsWith("." + name + ".schema.json", StringComparison.Ordinal));
        using Stream stream = typeof(Presentation).Assembly.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        using var document = JsonDocument.Parse(reader.ReadToEnd());
        return JsonSchemaValidator.Create(document.RootElement.Clone());
    }
}
