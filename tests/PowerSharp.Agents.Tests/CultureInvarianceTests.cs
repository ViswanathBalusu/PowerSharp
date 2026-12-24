// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Agents.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests;

/// <summary>The rows with a culture need culture data: the configuration InvariantGlobalizationOff runs them.</summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-009")]
[Requirement("FR-AGT-003")]
public sealed class CultureInvarianceTests
{
    private const string Expected =
        """{"schemaVersion":1,"thread":{"id":"I-thread","workspaceId":"w_00000000000000000000000000000001","createdAt":"2026-01-01T10:30:00Z","updatedAt":"2026-01-01T10:30:01.5Z","messageCount":1234},"messages":[{"role":"interaction","interactionId":"i_00000000000000000000000000000002","kind":"outlineReview","title":"I","status":"resolved","response":null,"id":"m_00000000000000000000000000000003","createdAt":"2026-01-01T10:30:00Z","runId":null}]}""";

    [TestMethod]
    [DataRow("")]
    [DataRow("tr-TR")]
    [DataRow("ar-SA")]
    [DataRow("de-DE")]
    public void StoredJson_AnyCulture_IsTheSame(string culture)
    {
        if (culture.Length > 0)
        {
            TestGlobalization.RequireCultureData();
        }

        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo beforeUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var ids = new FixedIdSource();
            string workspace = EntityId.New(ids, EntityKind.Workspace);
            string interaction = EntityId.New(ids, EntityKind.Interaction);

            // A time with an offset is written in UTC.
            var created = new DateTimeOffset(2026, 1, 1, 13, 30, 0, TimeSpan.FromHours(3));
            var file = new ThreadFile(
                1,
                new ThreadInfo("I-thread", workspace, created, created.AddSeconds(1.5), 1234),
                [new InteractionMessage(EntityId.New(ids, EntityKind.Message), created, null, interaction, InteractionKind.OutlineReview, "I", InteractionStatus.Resolved)]);

            string json = JsonSerializer.Serialize(file, StoreJsonContext.Default.ThreadFile);
            ThreadFile back = JsonSerializer.Deserialize(json, StoreJsonContext.Default.ThreadFile)!;

            Assert.AreEqual(Expected, json);
            Assert.AreEqual(json, JsonSerializer.Serialize(back, StoreJsonContext.Default.ThreadFile));
            Assert.AreEqual(TimeSpan.Zero, back.Thread.CreatedAt.Offset);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
            CultureInfo.CurrentUICulture = beforeUi;
        }
    }

    [TestMethod]
    public void StoredJson_OptionalMembersMissingAndUnknownOnes_IsRead()
    {
        const string Json =
            """{"schemaVersion":1,"new":[1],"file":{"id":"a","kind":"artifact","name":"n","mediaType":"m","createdAt":"2026-01-01T00:00:00Z","other":{}}}""";

        StoredFile file = JsonSerializer.Deserialize(Json, StoreJsonContext.Default.StoredFileFile)!.File;

        Assert.AreEqual(new StoredFile("a", StoredFileKind.Artifact, "n", "m", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)), file);
        _ = Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize("""{"schemaVersion":1}""", StoreJsonContext.Default.StoredFileFile));
        _ = Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize(Json.Replace("\"a\"", "null", StringComparison.Ordinal), StoreJsonContext.Default.StoredFileFile));
    }

    [TestMethod]
    [DataRow("tr-TR")]
    [DataRow("ar-SA")]
    [DataRow("de-DE")]
    [Requirement("IR-AGT-003")]
    public void EventJson_AnyCulture_IsTheSame(string culture)
    {
        AgentEvent item = new RunFinished(RunOutcome.Completed, [], new RunUsage(1, 2, 3456789, 4) { DurationMs = 1234567 }) { Sequence = -1000, RunId = "r_I", Time = TestClock.DefaultStart };
        string expected = item.ToJson();
        TestGlobalization.RequireCultureData();
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            Assert.AreEqual(expected, item.ToJson());
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
