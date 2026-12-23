// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations;
using PowerSharp.Tests.Formats;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.OperationLog;

/// <summary>
/// The recording hook and the log entries (T40.30.01, FR-ENH-260): which batches the operations engine reports to the operation log, what an
/// entry holds (time from the <see cref="TimeProvider"/>, actor, versions and the operations as JSON), the opt-in through
/// <see cref="CreateOptions"/> and <see cref="LoadOptions"/>, and the validation of the actor.
/// </summary>
/// <remarks>
/// The expected JSON is written by hand from the operation records, compared as JSON trees, and checked to be compact separately. The expected
/// versions come from the results the engine returns and from the presentation itself, and the expected time from the test clock.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-260")]
public sealed class RecorderTests
{
    private static readonly Guid s_seed = new("6c1f0a3e-2b7d-4e58-9a41-d3e5f7081b26");
    private static readonly OperationEngine s_engine = new(new OperationRegistryBuilder().Add(new EngineTestModule()).Add(new UnwritableModule()).Build());

    // ------------------------------------------------------------------ applied batches

    [TestMethod]
    public void Apply_AppliedBatch_IsLoggedWithTimeActorVersionsAndOperations()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero));
        using var deck = Deck.Create(clock);

        ApplyResult result = s_engine.Apply(deck.Presentation, Batch(deck), new ApplyOptions { Actor = "agent:planner" });

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        OperationLogEntry entry = Assert.ContainsSingle(deck.Presentation.OperationLog);
        Assert.AreEqual(1L, entry.Sequence);
        Assert.AreEqual(new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero), entry.Timestamp);
        Assert.AreEqual(TimeSpan.Zero, entry.Timestamp.Offset);
        Assert.AreEqual("agent:planner", entry.Actor);
        Assert.AreEqual(result.VersionBefore, entry.VersionBefore);
        Assert.AreEqual(result.VersionAfter, entry.VersionAfter);
        Assert.AreEqual(deck.Presentation.Version, entry.VersionAfter);
        Assert.IsGreaterThan(entry.VersionBefore, entry.VersionAfter);
        string expected = "[{\"op\":\"addBox\",\"id\":\"a\",\"as\":\"box\",\"slide\":\"" + deck.SlideRef + "\",\"name\":\"B1\"},"
            + "{\"op\":\"renameShape\",\"target\":\"$box\",\"name\":\"B2\"},"
            + "{\"op\":\"renameShape\",\"target\":\"" + deck.TitleRef + "\",\"name\":\"T2\"}]";
        AssertJson(expected, entry.OperationsJson);
    }

    [TestMethod]
    public void Apply_OperationsJson_IsCompactAndStartsWithTheOpDiscriminator()
    {
        using var deck = Deck.Create(new TestClock());

        _ = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }]);

        string json = deck.Presentation.OperationLog[0].OperationsJson;
        Assert.StartsWith("[{\"op\":\"renameShape\",", json, StringComparison.Ordinal);
        Assert.DoesNotContain(' ', json);
        Assert.DoesNotContain('\n', json);
        Assert.DoesNotContain('\r', json);
    }

    [TestMethod]
    public void Apply_SameBatchUnderAnotherCulture_GivesTheSameJsonText()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            using var first = Deck.Create(new TestClock());
            using var second = Deck.Create(new TestClock());
            _ = s_engine.Apply(first.Presentation, Batch(first));
            CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo("tr-TR");
            _ = s_engine.Apply(second.Presentation, Batch(second));

            Assert.AreEqual(first.Presentation.OperationLog[0].OperationsJson, second.Presentation.OperationLog[0].OperationsJson);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [TestMethod]
    public void Apply_SeveralBatches_GetConsecutiveSequencesLaterTimesAndChainedVersions()
    {
        var clock = new TestClock();
        using var deck = Deck.Create(clock);

        ApplyResult first = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }]);
        clock.Advance(TimeSpan.FromMinutes(5));
        ApplyResult second = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T3" }]);

        Assert.HasCount(2, deck.Presentation.OperationLog);
        OperationLogEntry one = deck.Presentation.OperationLog[0];
        OperationLogEntry two = deck.Presentation.OperationLog[1];
        Assert.AreEqual(1L, one.Sequence);
        Assert.AreEqual(2L, two.Sequence);
        Assert.AreEqual(TestClock.DefaultStart, one.Timestamp);
        Assert.AreEqual(TestClock.DefaultStart.AddMinutes(5), two.Timestamp);
        Assert.AreEqual(first.VersionAfter, one.VersionAfter);
        Assert.AreEqual(second.VersionBefore, two.VersionBefore);
        Assert.AreEqual(one.VersionAfter, two.VersionBefore);
    }

    [TestMethod]
    public void Apply_ChangeMadeOutsideTheEngine_IsNotLogged_ButShowsAsAGapInTheVersions()
    {
        using var deck = Deck.Create(new TestClock());
        _ = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }]);

        deck.Title.Name = "direct";
        _ = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T3" }]);

        Assert.HasCount(2, deck.Presentation.OperationLog);
        Assert.IsGreaterThan(deck.Presentation.OperationLog[0].VersionAfter, deck.Presentation.OperationLog[1].VersionBefore);
    }

    [TestMethod]
    public void Apply_WithoutActor_RecordsTheDefaultActor_AndTheCallActorWins()
    {
        using var deck = Deck.Create(new TestClock(), new OperationLogOptions { DefaultActor = "system" });

        _ = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }]);
        _ = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T3" }], new ApplyOptions { Actor = "user:ada" });

        Assert.AreEqual("system", deck.Presentation.OperationLog[0].Actor);
        Assert.AreEqual("user:ada", deck.Presentation.OperationLog[1].Actor);
    }

    [TestMethod]
    public void Apply_WithoutAnyActor_RecordsNull()
    {
        using var deck = Deck.Create(new TestClock());

        _ = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }]);

        Assert.IsNull(deck.Presentation.OperationLog[0].Actor);
    }

    [TestMethod]
    public void Apply_ActorWithNonAsciiText_IsKeptAsGiven()
    {
        using var deck = Deck.Create(new TestClock());

        _ = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }], new ApplyOptions { Actor = "Zo\u00EB \u2713 \uD83D\uDE00" });

        Assert.AreEqual("Zo\u00EB \u2713 \uD83D\uDE00", deck.Presentation.OperationLog[0].Actor);
    }

    [TestMethod]
    public void Apply_NonAtomicPartialBatch_RecordsTheOperationsThatWereApplied()
    {
        using var deck = Deck.Create(new TestClock());
        DeckOperation[] batch =
        [
            new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" },
            new RenameShapeOperation { Target = deck.MissingRef, Name = "x" },
            new RenameShapeOperation { Target = deck.TitleRef, Name = "T4" },
        ];

        ApplyResult result = s_engine.Apply(deck.Presentation, batch, new ApplyOptions(Atomic: false));

        Assert.AreEqual(ApplyStatus.Partial, result.Status);
        OperationLogEntry entry = Assert.ContainsSingle(deck.Presentation.OperationLog);
        AssertJson(
            "[{\"op\":\"renameShape\",\"target\":\"" + deck.TitleRef + "\",\"name\":\"T2\"},"
            + "{\"op\":\"renameShape\",\"target\":\"" + deck.TitleRef + "\",\"name\":\"T4\"}]",
            entry.OperationsJson);
        Assert.AreEqual(result.VersionAfter, entry.VersionAfter);
    }

    // ------------------------------------------------------------------ batches that are not logged

    [TestMethod]
    public void DryRun_IsNotLogged()
    {
        using var deck = Deck.Create(new TestClock());

        ApplyResult result = s_engine.Apply(deck.Presentation, Batch(deck), new ApplyOptions(DryRun: true) { Actor = "agent" });

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.IsTrue(result.IsDryRun);
        Assert.IsEmpty(deck.Presentation.OperationLog);
    }

    [TestMethod]
    public void AtomicBatchWithAFailingOperation_IsRejectedAndNotLogged()
    {
        using var deck = Deck.Create(new TestClock());
        DeckOperation[] batch =
        [
            new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" },
            new RenameShapeOperation { Target = deck.MissingRef, Name = "x" },
        ];

        ApplyResult result = s_engine.Apply(deck.Presentation, batch);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.IsEmpty(deck.Presentation.OperationLog);
        Assert.AreEqual("Title", deck.Title.Name);
    }

    [TestMethod]
    public void BatchRejectedByTheVersionGuard_IsNotLogged()
    {
        using var deck = Deck.Create(new TestClock());

        ApplyResult result = s_engine.Apply(
            deck.Presentation,
            [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }],
            new ApplyOptions(IfMatchVersion: deck.Presentation.Version + 1));

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.IsEmpty(deck.Presentation.OperationLog);
    }

    [TestMethod]
    public void RequestRejectedByTheReader_IsNotLogged()
    {
        using var deck = Deck.Create(new TestClock());

        ApplyResult result = s_engine.ApplyJson(deck.Presentation, """{"ops":[{"op":"noSuchOperation"}]}""", null, "host");

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.IsEmpty(deck.Presentation.OperationLog);
    }

    [TestMethod]
    public void EmptyBatch_AndBatchThatChangesNothing_AreNotLogged()
    {
        using var deck = Deck.Create(new TestClock());

        _ = s_engine.Apply(deck.Presentation, []);
        ApplyResult peeked = s_engine.Apply(deck.Presentation, [new PeekOperation { Target = deck.TitleRef }]);

        Assert.AreEqual(ApplyStatus.Applied, peeked.Status);
        Assert.IsEmpty(deck.Presentation.OperationLog);
    }

    [TestMethod]
    public void BatchWhoseOperationsCannotBeWritten_IsRejectedWithPsa3809_AndLeavesNoTrace()
    {
        using var deck = Deck.Create(new TestClock());
        long version = deck.Presentation.Version;

        ApplyResult result = s_engine.Apply(
            deck.Presentation,
            [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }, new UnwritableOperation { Target = deck.TitleRef, Name = "T3" }]);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("PSA3809", Assert.ContainsSingle(result.Errors).Code);
        Assert.AreEqual("RolledBack|RolledBack", string.Join("|", result.Operations.Select(static o => o.Status)));
        Assert.IsEmpty(deck.Presentation.OperationLog);
        Assert.AreEqual("Title", deck.Title.Name);
        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual(version, result.VersionAfter);
    }

    [TestMethod]
    public void LogOff_ByDefault_KeepsAnEmptyLog_AndAppliesAsBefore()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        Slide slide = AddSlide(presentation);
        TextShape title = AddTextShape(slide, "Title");

        ApplyResult result = s_engine.Apply(presentation, [new RenameShapeOperation { Target = "slide:" + Id(slide.Id) + "/shape:" + Id(title.Id), Name = "T2" }]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.AreEqual("T2", title.Name);
        Assert.IsEmpty(presentation.OperationLog);
        Assert.IsNull(presentation.OperationLogRecorder);
    }

    // ------------------------------------------------------------------ the entry points of the engine

    [TestMethod]
    public void ApplyRequest_IsLoggedWithTheActorOfItsOptions()
    {
        using var deck = Deck.Create(new TestClock());

        _ = s_engine.Apply(
            deck.Presentation,
            new ApplyRequest([new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }], new ApplyOptions { Actor = "user:grace" }));

        Assert.AreEqual("user:grace", Assert.ContainsSingle(deck.Presentation.OperationLog).Actor);
    }

    [TestMethod]
    public void ApplyJson_String_IsLoggedLikeTheTypedBatch()
    {
        using var typed = Deck.Create(new TestClock());
        using var json = Deck.Create(new TestClock());
        _ = s_engine.Apply(typed.Presentation, [new RenameShapeOperation { Target = typed.TitleRef, Name = "T2", Id = "r" }], new ApplyOptions { Actor = "host:web" });

        ApplyResult result = s_engine.ApplyJson(
            json.Presentation,
            "{\"ops\":[{\"op\":\"renameShape\",\"id\":\"r\",\"target\":\"" + json.TitleRef + "\",\"name\":\"T2\"}]}",
            null,
            "host:web");

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        OperationLogEntry entry = Assert.ContainsSingle(json.Presentation.OperationLog);
        Assert.AreEqual(typed.Presentation.OperationLog[0], entry);
        Assert.AreEqual("host:web", entry.Actor);
        AssertJson("[{\"op\":\"renameShape\",\"id\":\"r\",\"target\":\"" + json.TitleRef + "\",\"name\":\"T2\"}]", entry.OperationsJson);
    }

    [TestMethod]
    public void ApplyJson_WithoutActor_RecordsTheDefaultActor()
    {
        using var deck = Deck.Create(new TestClock(), new OperationLogOptions { DefaultActor = "system" });

        _ = s_engine.ApplyJson(deck.Presentation, "{\"ops\":[{\"op\":\"renameShape\",\"target\":\"" + deck.TitleRef + "\",\"name\":\"T2\"}]}");

        Assert.AreEqual("system", Assert.ContainsSingle(deck.Presentation.OperationLog).Actor);
    }

    [TestMethod]
    public void ApplyJson_Utf8_IsLoggedWithTheActor()
    {
        using var deck = Deck.Create(new TestClock());
        byte[] request = Encoding.UTF8.GetBytes("{\"ops\":[{\"op\":\"renameShape\",\"target\":\"" + deck.TitleRef + "\",\"name\":\"T2\"}]}");

        ApplyResult result = s_engine.ApplyJson(deck.Presentation, request.AsMemory(), null, "agent:b");

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        OperationLogEntry entry = Assert.ContainsSingle(deck.Presentation.OperationLog);
        Assert.AreEqual("agent:b", entry.Actor);
        AssertJson("[{\"op\":\"renameShape\",\"target\":\"" + deck.TitleRef + "\",\"name\":\"T2\"}]", entry.OperationsJson);
    }

    [TestMethod]
    public void ApplyJson_DryRunEnvelope_IsNotLogged()
    {
        using var deck = Deck.Create(new TestClock());

        _ = s_engine.ApplyJson(deck.Presentation, "{\"dryRun\":true,\"ops\":[{\"op\":\"renameShape\",\"target\":\"" + deck.TitleRef + "\",\"name\":\"T2\"}]}", null, "a");

        Assert.IsEmpty(deck.Presentation.OperationLog);
    }

    // ------------------------------------------------------------------ opt-in and options

    [TestMethod]
    public void Options_Defaults_AreOffWithTheDefaultSettings()
    {
        Assert.IsFalse(new CreateOptions().EnableOperationLog);
        Assert.IsFalse(new LoadOptions().EnableOperationLog);
        Assert.AreEqual(OperationLogOptions.Default, new CreateOptions().OperationLog);
        Assert.AreEqual(OperationLogOptions.Default, new LoadOptions().OperationLog);
        Assert.IsNull(OperationLogOptions.Default.DefaultActor);
        Assert.AreEqual(256, OperationLogOptions.MaxActorLength);
        new CreateOptions().Validate();
        new LoadOptions().Validate();
    }

    [TestMethod]
    public void Options_With_CopiesAndKeepsTheOriginal()
    {
        OperationLogOptions original = new();

        OperationLogOptions changed = original with { DefaultActor = "system" };

        Assert.IsNull(original.DefaultActor);
        Assert.AreEqual("system", changed.DefaultActor);
        Assert.AreNotEqual(original, changed);
        Assert.AreEqual(new OperationLogOptions { DefaultActor = "system" }, changed);
        changed.Validate();
        Assert.IsTrue((new CreateOptions { EnableOperationLog = true, OperationLog = changed }).EnableOperationLog);
        Assert.AreEqual(changed, (new LoadOptions { EnableOperationLog = true, OperationLog = changed }).OperationLog);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("a\nb")]
    [DataRow("tab\there")]
    public void InvalidActor_IsRefusedEverywhereItCanBeGiven(string actor)
    {
        using var deck = Deck.Create(new TestClock());

        ArgumentException defaultActor = Assert.Throws<ArgumentException>(new OperationLogOptions { DefaultActor = actor }.Validate);
        ArgumentException create = Assert.Throws<ArgumentException>(new CreateOptions { OperationLog = new OperationLogOptions { DefaultActor = actor } }.Validate);
        ArgumentException load = Assert.Throws<ArgumentException>(new LoadOptions { OperationLog = new OperationLogOptions { DefaultActor = actor } }.Validate);
        ArgumentException apply = Assert.Throws<ArgumentException>(() => new ApplyOptions { Actor = actor });
        ArgumentException json = Assert.Throws<ArgumentException>(() => s_engine.ApplyJson(deck.Presentation, """{"ops":[]}""", null, actor));
        ArgumentException utf8 = Assert.Throws<ArgumentException>(() => s_engine.ApplyJson(deck.Presentation, Encoding.UTF8.GetBytes("""{"ops":[]}"""), null, actor));

        Assert.AreEqual("DefaultActor", defaultActor.ParamName);
        Assert.AreEqual("OperationLog", create.ParamName);
        Assert.AreEqual("OperationLog", load.ParamName);
        Assert.AreEqual("Actor", apply.ParamName);
        Assert.AreEqual("actor", json.ParamName);
        Assert.AreEqual("actor", utf8.ParamName);
    }

    [TestMethod]
    public void UnpairedSurrogate_InTheActor_IsRefused()
    {
        // Built at run time: an attribute argument cannot carry an unpaired surrogate.
        string high = new(['a', '\uD800', 'b']);
        string low = new(['a', '\uDC00']);
        string trailingHigh = new(['a', '\uD800']);

        foreach (string actor in new[] { high, low, trailingHigh })
        {
            _ = Assert.Throws<ArgumentException>(() => new ApplyOptions { Actor = actor });
            _ = Assert.Throws<ArgumentException>(new OperationLogOptions { DefaultActor = actor }.Validate);
        }

        Assert.AreEqual("a\uD83D\uDE00b", new ApplyOptions { Actor = "a\uD83D\uDE00b" }.Actor);
    }

    [TestMethod]
    public void Actor_OfExactlyTheLongestLength_IsAccepted_AndOneMoreIsRefused()
    {
        string longest = new('a', 256);

        new OperationLogOptions { DefaultActor = longest }.Validate();
        Assert.AreEqual(longest, new ApplyOptions { Actor = longest }.Actor);
        _ = Assert.Throws<ArgumentException>(() => new ApplyOptions { Actor = longest + "a" });
        _ = Assert.Throws<ArgumentException>(new OperationLogOptions { DefaultActor = longest + "a" }.Validate);
    }

    [TestMethod]
    public void Create_NullOperationLogOptions_IsRefused()
    {
        var options = new CreateOptions { EnableOperationLog = true, OperationLog = null! };

        ArgumentException thrown = Assert.Throws<ArgumentException>(() => Presentation.Create(options));

        Assert.AreEqual("OperationLog", thrown.ParamName);
    }

    [TestMethod]
    public void ApplyOptions_Equality_ConsidersTheActor()
    {
        Assert.AreEqual(new ApplyOptions { Actor = "a" }, new ApplyOptions { Actor = "a" });
        Assert.AreNotEqual(new ApplyOptions { Actor = "a" }, new ApplyOptions { Actor = "b" });
        Assert.AreNotEqual(new ApplyOptions(), new ApplyOptions { Actor = "a" });
        Assert.IsNull(ApplyOptions.Default.Actor);
    }

    // ------------------------------------------------------------------ load

    [TestMethod]
    public void Load_WithEnableOperationLog_StartsAnEmptyLogWithTheClockOfTheLoad()
    {
        var clock = new TestClock(new DateTimeOffset(2027, 1, 2, 3, 4, 5, TimeSpan.Zero));
        var reader = new FakePresentationReader(DocumentFormat.Pptx);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("x"));
        var options = new LoadOptions { Format = DocumentFormat.Pptx, TimeProvider = clock, EnableOperationLog = true, OperationLog = new OperationLogOptions { DefaultActor = "loader" } };

        using var presentation = Presentation.Load(stream, options, new FormatTable([reader], []));

        Assert.IsEmpty(presentation.OperationLog);
        Slide slide = AddSlide(presentation);
        TextShape title = AddTextShape(slide, "Title");
        _ = s_engine.Apply(presentation, [new RenameShapeOperation { Target = "slide:" + Id(slide.Id) + "/shape:" + Id(title.Id), Name = "T2" }]);
        OperationLogEntry entry = Assert.ContainsSingle(presentation.OperationLog);
        Assert.AreEqual(new DateTimeOffset(2027, 1, 2, 3, 4, 5, TimeSpan.Zero), entry.Timestamp);
        Assert.AreEqual("loader", entry.Actor);
    }

    [TestMethod]
    public async Task LoadAsync_WithEnableOperationLog_StartsALog()
    {
        var reader = new FakePresentationReader(DocumentFormat.Otp);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("x"));
        var options = new LoadOptions { Format = DocumentFormat.Otp, EnableOperationLog = true };

        using Presentation presentation = await Presentation.LoadAsync(stream, options, new FormatTable([reader], []), CancellationToken.None);

        Assert.IsNotNull(presentation.OperationLogRecorder);
        Assert.IsEmpty(presentation.OperationLog);
    }

    [TestMethod]
    public void Load_WithoutEnableOperationLog_HasNoRecorder()
    {
        var reader = new FakePresentationReader(DocumentFormat.Pptx);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("x"));

        using var presentation = Presentation.Load(stream, new LoadOptions { Format = DocumentFormat.Pptx }, new FormatTable([reader], []));

        Assert.IsNull(presentation.OperationLogRecorder);
    }

    [TestMethod]
    public void Load_InvalidOperationLogOptions_ThrowsBeforeReading()
    {
        var reader = new FakePresentationReader(DocumentFormat.Pptx);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("x"));
        var options = new LoadOptions { Format = DocumentFormat.Pptx, EnableOperationLog = true, OperationLog = new OperationLogOptions { DefaultActor = "" } };

        ArgumentException thrown = Assert.Throws<ArgumentException>(() => Presentation.Load(stream, options, new FormatTable([reader], [])));

        Assert.AreEqual("OperationLog", thrown.ParamName);
        Assert.IsEmpty(reader.Calls);
    }

    // ------------------------------------------------------------------ history

    [TestMethod]
    public void Undo_DoesNotRemoveEntries_TheLogOnlyGrows()
    {
        using var deck = Deck.Create(new TestClock(), null, enableHistory: true);
        _ = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }]);

        _ = deck.Presentation.History!.Undo();

        Assert.AreEqual("Title", deck.Title.Name);
        _ = Assert.ContainsSingle(deck.Presentation.OperationLog);
    }

    // ------------------------------------------------------------------ helpers

    private static DeckOperation[] Batch(Deck deck)
    {
        return
        [
            new AddBoxOperation { Slide = deck.SlideRef, Name = "B1", As = "box", Id = "a" },
            new RenameShapeOperation { Target = "$box", Name = "B2" },
            new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" },
        ];
    }

    // Compares two JSON texts as trees, so that the order of members in an object does not matter; the text itself is checked elsewhere.
    private static void AssertJson(string expected, string actual)
    {
        var want = JsonNode.Parse(expected);
        var got = JsonNode.Parse(actual);
        Assert.IsTrue(JsonNode.DeepEquals(want, got), "Expected " + expected + " but was " + actual);
    }

    /// <summary>A presentation with one slide and a text shape named "Title", with the operation log on.</summary>
    internal sealed class Deck : IDisposable
    {
        private Deck(Presentation presentation, Slide slide, TextShape title)
        {
            Presentation = presentation;
            Slide = slide;
            Title = title;
        }

        public Presentation Presentation { get; }

        public Slide Slide { get; }

        public TextShape Title { get; }

        public string SlideRef => "slide:" + Id(Slide.Id);

        public string TitleRef => SlideRef + "/shape:" + Id(Title.Id);

        public string MissingRef => SlideRef + "/shape:4000";

        public static Deck Create(TimeProvider clock, OperationLogOptions? log = null, bool enableHistory = false)
        {
            var options = new CreateOptions
            {
                IdSeed = s_seed,
                TimeProvider = clock,
                EnableOperationLog = true,
                OperationLog = log ?? OperationLogOptions.Default,
                EnableHistory = enableHistory,
            };
            var presentation = Presentation.Create(options);
            Slide slide = AddSlide(presentation);
            TextShape title = AddTextShape(slide, "Title");

            // The comment collection is created on first read, which removing a shape does; create it now so that no later read changes the version.
            _ = slide.Comments;
            return new Deck(presentation, slide, title);
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }
    }
}

/// <summary>An operation that renames a shape and cannot be written to JSON once it has been applied.</summary>
internal sealed record UnwritableOperation() : DeckOperation("unwritable")
{
    /// <summary>Gets the shape ref.</summary>
    public string Target { get; init; } = string.Empty;

    /// <summary>Gets the new name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the switch the applier turns on: from then on <see cref="Poison"/> throws.</summary>
    [JsonIgnore]
    public ArmedSwitch Switch { get; } = new();

    /// <summary>Gets a value that is null until the operation was applied, and then throws when it is read, which a serializer does.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Poison => Switch.IsArmed ? throw new InvalidOperationException("The operation cannot be written.") : null;

    /// <summary>A flag shared by the operation and its applier.</summary>
    internal sealed class ArmedSwitch
    {
        /// <summary>Gets or sets a value indicating whether the operation was applied.</summary>
        public bool IsArmed { get; set; }
    }
}

/// <summary>The module of <see cref="UnwritableOperation"/>.</summary>
internal sealed class UnwritableModule : IOperationModule
{
    private static readonly OperationDescriptor[] s_operations =
    [
        new OperationDescriptor<UnwritableOperation>(
            "unwritable",
            "Shapes",
            OperationFlags.None,
            UnwritableJsonContext.Default.UnwritableOperation,
            static () => JsonElement.Parse(
                "{ \"type\": \"object\", \"additionalProperties\": false, \"required\": [\"op\", \"target\", \"name\"], \"properties\": { "
                + "\"op\": { \"type\": \"string\" }, \"id\": { \"type\": \"string\" }, \"as\": { \"type\": \"string\" }, "
                + "\"target\": { \"type\": \"string\" }, \"name\": { \"type\": \"string\" }, \"poison\": { \"type\": \"string\" } } }"),
            static (operation, context) => context.TryResolveTarget(operation.Target, "/target", out Shape? _),
            static (operation, context) =>
            {
                context.ResolveTarget<Shape>(operation.Target).Name = operation.Name;
                operation.Switch.IsArmed = true;
            }),
    ];

    public string Name => "PowerSharp.Tests.OperationLog";

    public IReadOnlyList<OperationDescriptor> Operations => s_operations;
}

/// <summary>The source-generated context of <see cref="UnwritableOperation"/>.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(UnwritableOperation))]
internal sealed partial class UnwritableJsonContext : JsonSerializerContext;
