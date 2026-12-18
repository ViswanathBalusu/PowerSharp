// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Transactions;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>
/// The apply pipeline (T38.03.07, FR-AIX-031, FR-AIX-032, FR-AIX-034, FR-AIX-035, FR-AIX-139, FR-AIX-141): statuses, all-or-nothing and
/// partial batches, dry runs, the version guard, the schema routes of typed and JSON requests, applier exceptions and the code registry.
/// </summary>
/// <remarks>
/// The fake module below adds boxes to a slide, renames and deletes shapes, and has operations that throw, that change the deck although
/// declared read-only, and that make a change the transaction cannot undo. Expected refs are read from the model after the batch, expected
/// codes, pointers and catalog texts are written by hand from spec 38 and <c>codes.json</c>, and "unchanged" is checked with
/// <see cref="ModelStateDump"/>, which reads the whole model by reflection.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-031")]
[Requirement("FR-AIX-032")]
[Requirement("FR-AIX-034")]
[Requirement("FR-AIX-035")]
[Requirement("FR-AIX-139")]
[Requirement("FR-AIX-141")]
public sealed class OperationEngineTests
{
    private const string InternalErrorTemplate = "An unexpected exception occurred in an applier; the batch was rolled back.";

    private static readonly OperationRegistry s_registry = new OperationRegistryBuilder().Add(new EngineTestModule()).Build();
    private static readonly OperationEngine s_engine = new(s_registry);

    // ------------------------------------------------------------------ applied batches (FR-AIX-035)

    [TestMethod]
    public void Apply_ValidBatch_IsAppliedWithRefsVersionsAndOneCommit()
    {
        using var deck = Deck.Create();
        int commits = 0;
        DeckTransactionEvents.Of(deck.Presentation).Committed += _ => commits++;
        long before = deck.Presentation.Version;

        ApplyResult result = s_engine.Apply(
            deck.Presentation,
            [
                new AddBoxOperation { Slide = deck.SlideRef, Name = "B1", As = "box", Id = "a" },
                new RenameShapeOperation { Target = "$box", Name = "B2" },
                new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" },
            ]);

        Shape box = deck.ShapeNamed("B2");
        string boxRef = "slide:" + Id(deck.Slide.Id) + "/shape:" + Id(box.Id);
        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.IsTrue(result.Succeeded);
        Assert.IsFalse(result.IsDryRun);
        Assert.IsEmpty(result.Errors);
        Assert.AreEqual("0 addBox Applied|1 renameShape Applied|2 renameShape Applied", Statuses(result));
        Assert.AreEqual("a", result.Operations[0].Id);
        Assert.AreEqual(boxRef, Refs(result.Operations[0].Created));
        Assert.AreEqual(string.Empty, Refs(result.Operations[0].Changed));
        Assert.AreEqual(boxRef, Refs(result.Operations[1].Changed));
        Assert.AreEqual(deck.TitleRef, Refs(result.Operations[2].Changed));
        Assert.AreEqual("T2", deck.Title.Name);
        Assert.AreEqual(before, result.VersionBefore);
        Assert.AreEqual(deck.Presentation.Version, result.VersionAfter);
        Assert.IsGreaterThan(before, result.VersionAfter);
        Assert.AreEqual(1, commits);
        Assert.IsNull(DeckTransaction.GetOpen(deck.Presentation));
    }

    [TestMethod]
    public void Apply_DeleteOperation_ReportsTheRefTheShapeHad()
    {
        using var deck = Deck.Create();

        ApplyResult result = s_engine.Apply(deck.Presentation, [new DeleteShapeOperation { Target = deck.TitleRef }]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.AreEqual(deck.TitleRef, Refs(result.Operations[0].Deleted));
        Assert.IsNull(deck.Title.Tree);
    }

    [TestMethod]
    public void Apply_EmptyBatch_IsAppliedAndChangesNothing()
    {
        using var deck = Deck.Create();
        int commits = 0;
        DeckTransactionEvents.Of(deck.Presentation).Committed += _ => commits++;
        long before = deck.Presentation.Version;

        ApplyResult result = s_engine.Apply(deck.Presentation, []);

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.IsEmpty(result.Operations);
        Assert.AreEqual(before, result.VersionAfter);
        Assert.AreEqual(before, deck.Presentation.Version);
        Assert.AreEqual(0, commits);
    }

    [TestMethod]
    public void Apply_BatchThatChangesNothing_DoesNotCommitOrChangeTheVersion()
    {
        using var deck = Deck.Create();
        int commits = 0;
        DeckTransactionEvents.Of(deck.Presentation).Committed += _ => commits++;
        long before = deck.Presentation.Version;

        ApplyResult result = s_engine.Apply(deck.Presentation, [new PeekOperation { Target = deck.TitleRef }]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.AreEqual(before, result.VersionAfter);
        Assert.AreEqual(0, commits);
    }

    [TestMethod]
    public void Apply_Request_UsesItsOptions()
    {
        using var deck = Deck.Create();

        ApplyResult result = s_engine.Apply(
            deck.Presentation,
            new ApplyRequest([new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }], new ApplyOptions(DryRun: true)));

        Assert.IsTrue(result.IsDryRun);
        Assert.AreEqual("Title", deck.Title.Name);
    }

    // ------------------------------------------------------------------ dry runs (FR-AIX-032)

    [TestMethod]
    public void DryRun_LeavesTheDeckAndItsVersion_AndReportsWhatTheRealRunReports()
    {
        using var dry = Deck.Create();
        using var real = Deck.Create();
        var dump = new ModelStateDump();
        string before = dump.Dump(dry.Presentation);
        long version = dry.Presentation.Version;
        int commits = 0;
        DeckTransactionEvents.Of(dry.Presentation).Committed += _ => commits++;

        ApplyResult dryResult = s_engine.Apply(dry.Presentation, Batch(dry), new ApplyOptions(DryRun: true));
        ApplyResult realResult = s_engine.Apply(real.Presentation, Batch(real));

        ModelStateDump.AssertSame(before, dump.Dump(dry.Presentation));
        Assert.AreEqual(version, dry.Presentation.Version);
        Assert.AreEqual(version, dryResult.VersionBefore);
        Assert.AreEqual(version, dryResult.VersionAfter);
        Assert.AreEqual(0, commits);
        Assert.IsTrue(dryResult.IsDryRun);
        Assert.AreEqual(ApplyStatus.Applied, realResult.Status);
        Assert.AreEqual(Describe(realResult), Describe(dryResult));
        Assert.AreEqual("B2", real.ShapeNamed("B2").Name);

        static DeckOperation[] Batch(Deck deck)
        {
            return
            [
                new AddBoxOperation { Slide = deck.SlideRef, Name = "B1", As = "box" },
                new RenameShapeOperation { Target = "$box", Name = "B2" },
                new DeleteShapeOperation { Target = deck.TitleRef },
            ];
        }
    }

    [TestMethod]
    public void DryRun_OfAFailingBatch_ReportsTheSameErrorsAsTheRealRun()
    {
        using var deck = Deck.Create();
        DeckOperation[] batch = [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }, new RenameShapeOperation { Target = deck.MissingRef, Name = "x" }];

        ApplyResult dryResult = s_engine.Apply(deck.Presentation, batch, new ApplyOptions(DryRun: true));
        ApplyResult realResult = s_engine.Apply(deck.Presentation, batch);

        Assert.AreEqual(ApplyStatus.Rejected, dryResult.Status);
        Assert.AreEqual(Describe(realResult), Describe(dryResult));
    }

    [TestMethod]
    public void DryRun_ThenRealRunOnTheSameDeck_GiveTheSameResult_ForOperationsThatAllocateNoIds()
    {
        using var deck = Deck.Create();
        DeckOperation[] batch = [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2", As = "t" }, new RenameShapeOperation { Target = "$t", Name = "T3" }];

        ApplyResult dryResult = s_engine.Apply(deck.Presentation, batch, new ApplyOptions(DryRun: true));
        ApplyResult realResult = s_engine.Apply(deck.Presentation, batch);

        Assert.AreEqual(Describe(realResult), Describe(dryResult));
        Assert.AreEqual(dryResult.VersionBefore, realResult.VersionBefore);
        Assert.AreEqual("T3", deck.Title.Name);
    }

    [TestMethod]
    public void DryRun_VersionsUsedInside_AreNeverHandedOutAgain()
    {
        using var deck = Deck.Create();
        var seen = new List<long>();
        deck.Presentation.VersionStamp.Changed += change => seen.Add(change.Version);
        long before = deck.Presentation.Version;

        _ = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }], new ApplyOptions(DryRun: true));
        long highestInside = seen.Max();
        Assert.AreEqual(before, deck.Presentation.Version);
        deck.Title.Name = "After";

        Assert.IsGreaterThan(before, highestInside);
        Assert.AreEqual(highestInside + 1, deck.Presentation.Version);
    }

    // ------------------------------------------------------------------ all or nothing and partial (FR-AIX-031)

    [TestMethod]
    public void Atomic_FailingOperation_RollsBackTheBatch_AndSkipsTheRest()
    {
        using var deck = Deck.Create();
        var dump = new ModelStateDump();
        string before = dump.Dump(deck.Presentation);
        long version = deck.Presentation.Version;

        ApplyResult result = s_engine.Apply(deck.Presentation, Mixed(deck));

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("0 renameShape RolledBack|1 addBox RolledBack|2 renameShape Failed|3 renameShape Skipped", Statuses(result));
        Assert.AreEqual(string.Empty, Refs(result.Operations[0].Changed), "Rolled-back operations report no refs.");
        OpError error = Assert.ContainsSingle(result.Errors);
        Assert.AreEqual("PSA3803", error.Code);
        Assert.AreEqual(2, error.OperationIndex);
        Assert.AreEqual("c", error.OperationId);
        Assert.AreEqual("/ops/2/target", error.JsonPointer);
        Assert.AreEqual(deck.MissingRef, error.Target);
        Assert.IsNotNull(error.Hint);
        ModelStateDump.AssertSame(before, dump.Dump(deck.Presentation));
        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual(version, result.VersionAfter);
    }

    [TestMethod]
    public void NonAtomic_FailingOperation_IsRolledBackAlone_AndTheBatchIsPartial()
    {
        using var deck = Deck.Create();
        long version = deck.Presentation.Version;

        ApplyResult result = s_engine.Apply(deck.Presentation, Mixed(deck), new ApplyOptions(Atomic: false));

        Assert.AreEqual(ApplyStatus.Partial, result.Status);
        Assert.AreEqual("0 renameShape Applied|1 addBox Applied|2 renameShape Failed|3 renameShape Applied", Statuses(result));
        Assert.AreEqual("PSA3803", Assert.ContainsSingle(result.Errors).Code);
        Assert.AreEqual("T4", deck.Title.Name);
        Assert.AreEqual("B1", deck.ShapeNamed("B1").Name);
        Assert.IsGreaterThan(version, result.VersionAfter);
        Assert.AreEqual(deck.Presentation.Version, result.VersionAfter);
    }

    [TestMethod]
    public void NonAtomic_EveryOperationFails_IsRejectedAndLeavesTheVersion()
    {
        using var deck = Deck.Create();
        long version = deck.Presentation.Version;

        ApplyResult result = s_engine.Apply(
            deck.Presentation,
            [new RenameShapeOperation { Target = deck.MissingRef, Name = "x" }, new ExplodeOperation { Target = deck.TitleRef }],
            new ApplyOptions(Atomic: false));

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("0 renameShape Failed|1 explode Failed", Statuses(result));
        Assert.AreEqual("PSA3803|PSA3809", Codes(result));
        Assert.AreEqual("Title", deck.Title.Name);
        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual(version, result.VersionAfter);
    }

    [TestMethod]
    public void NonAtomic_ErrorsPastTheLimit_AreCounted()
    {
        using var deck = Deck.Create();
        DeckOperation[] batch = [.. Enumerable.Range(0, 150).Select(_ => (DeckOperation)new RenameShapeOperation { Target = deck.MissingRef, Name = "x" })];

        ApplyResult result = s_engine.Apply(deck.Presentation, batch, new ApplyOptions(Atomic: false));

        Assert.AreEqual(100, OperationEngine.MaxErrors);
        Assert.HasCount(100, result.Errors);
        Assert.IsTrue(result.HasMoreErrors);
        Assert.HasCount(150, result.Operations);
        Assert.AreEqual(OperationStatus.Failed, result.Operations[149].Status);
    }

    [TestMethod]
    public void Alias_DeclaredTwice_IsPSA3810AtTheSecondAs()
    {
        using var deck = Deck.Create();

        ApplyResult result = s_engine.Apply(
            deck.Presentation,
            [new AddBoxOperation { Slide = deck.SlideRef, As = "box" }, new AddBoxOperation { Slide = deck.SlideRef, As = "box" }]);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        OpError error = Assert.ContainsSingle(result.Errors);
        Assert.AreEqual("PSA3810", error.Code);
        Assert.AreEqual("/ops/1/as", error.JsonPointer);
        Assert.AreEqual(1, deck.Slide.Shapes.Shapes.Count, "Only the title is left.");
    }

    // ------------------------------------------------------------------ schema stage before anything changes

    [TestMethod]
    public void Atomic_SchemaViolations_RejectTheBatchBeforeAnyOperationRuns()
    {
        using var deck = Deck.Create();
        long version = deck.Presentation.Version;

        ApplyResult result = s_engine.Apply(
            deck.Presentation,
            [
                new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" },
                new RenameShapeOperation { Target = deck.TitleRef, Name = string.Empty },
                new AddBoxOperation { Slide = deck.SlideRef, Name = "a name of more than twenty characters" },
            ]);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("0 renameShape Skipped|1 renameShape Failed|2 addBox Failed", Statuses(result));
        Assert.AreEqual("PSA3806 /ops/1/name|PSA3806 /ops/2/name", string.Join("|", result.Errors.Select(static e => e.Code + " " + e.JsonPointer)));
        Assert.AreEqual("Title", deck.Title.Name);
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    public void NonAtomic_SchemaViolation_FailsThatOperationOnly()
    {
        using var deck = Deck.Create();

        ApplyResult result = s_engine.Apply(
            deck.Presentation,
            [new RenameShapeOperation { Target = deck.TitleRef, Name = string.Empty }, new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }],
            new ApplyOptions(Atomic: false));

        Assert.AreEqual(ApplyStatus.Partial, result.Status);
        Assert.AreEqual("0 renameShape Failed|1 renameShape Applied", Statuses(result));
        Assert.AreEqual("T2", deck.Title.Name);
    }

    // ------------------------------------------------------------------ the version guard (section 6.4)

    [TestMethod]
    public void IfMatchVersion_Stale_IsPSA3801AndChangesNothing()
    {
        using var deck = Deck.Create();
        long version = deck.Presentation.Version;
        long stale = version - 1;

        ApplyResult result = s_engine.Apply(
            deck.Presentation,
            [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }],
            new ApplyOptions(IfMatchVersion: stale));

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("0 renameShape Skipped", Statuses(result));
        OpError error = Assert.ContainsSingle(result.Errors);
        Assert.AreEqual("PSA3801", error.Code);
        Assert.IsNull(error.OperationIndex);
        Assert.AreEqual("/ifMatchVersion", error.JsonPointer);
        CollectionAssert.AreEqual(new[] { stale.ToString(CultureInfo.InvariantCulture) }, error.Expected.ToArray());
        Assert.AreEqual(version.ToString(CultureInfo.InvariantCulture), error.Found);
        Assert.StartsWith("The batch was made against a version of the deck that is no longer current. ", error.Message, StringComparison.Ordinal);
        Assert.AreEqual("Read the deck again and rebuild the batch.", error.Hint);
        Assert.AreEqual("Title", deck.Title.Name);
        Assert.AreEqual(version, result.VersionAfter);
    }

    [TestMethod]
    public void IfMatchVersion_Current_Applies()
    {
        using var deck = Deck.Create();

        ApplyResult result = s_engine.Apply(
            deck.Presentation,
            [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }],
            new ApplyOptions(IfMatchVersion: deck.Presentation.Version));

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
    }

    // ------------------------------------------------------------------ internal errors (FR-AIX-139)

    [TestMethod]
    public void ApplierException_Atomic_IsPSA3809_WithACorrelationId_AndRollsTheBatchBack()
    {
        using var deck = Deck.Create();
        var dump = new ModelStateDump();
        string before = dump.Dump(deck.Presentation);
        long version = deck.Presentation.Version;

        ApplyResult result = s_engine.Apply(
            deck.Presentation,
            [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }, new ExplodeOperation { Target = deck.TitleRef, Id = "x" }]);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("0 renameShape RolledBack|1 explode Failed", Statuses(result));
        OpError error = Assert.ContainsSingle(result.Errors);
        Assert.AreEqual("PSA3809", error.Code);
        Assert.AreEqual(1, error.OperationIndex);
        Assert.AreEqual("x", error.OperationId);
        Assert.AreEqual("/ops/1", error.JsonPointer);
        Assert.IsNotNull(error.CorrelationId);
        Assert.MatchesRegex("^[0-9a-f]{32}$", error.CorrelationId);
        Assert.StartsWith(InternalErrorTemplate + " Operation 1 ('explode') failed with an unexpected error while it was applied.", error.Message, StringComparison.Ordinal);
        Assert.Contains("Correlation ID: " + error.CorrelationId + ".", error.Message);
        Assert.DoesNotContain(ExplodeOperation.SecretText, error.Message, "The exception message may quote document text.");
        Assert.AreEqual("Report the correlation ID.", error.Hint);
        Assert.IsInstanceOfType<InvalidOperationException>(error.Exception);
        Assert.AreEqual(ExplodeOperation.SecretText, error.Exception.Message);
        ModelStateDump.AssertSame(before, dump.Dump(deck.Presentation));
        Assert.AreEqual(version, result.VersionAfter);
    }

    [TestMethod]
    public void ApplierException_NonAtomic_RollsBackOnlyThatOperation()
    {
        using var deck = Deck.Create();

        ApplyResult result = s_engine.Apply(
            deck.Presentation,
            [
                new AddBoxOperation { Slide = deck.SlideRef, Name = "B1" },
                new ExplodeOperation { Target = deck.TitleRef },
                new RenameShapeOperation { Target = deck.TitleRef, Name = "T2", As = "t" },
            ],
            new ApplyOptions(Atomic: false));

        Assert.AreEqual(ApplyStatus.Partial, result.Status);
        Assert.AreEqual("0 addBox Applied|1 explode Failed|2 renameShape Applied", Statuses(result));
        OpError error = Assert.ContainsSingle(result.Errors);
        Assert.AreEqual("PSA3809", error.Code);
        Assert.Contains("only this operation was rolled back", error.Message);
        Assert.AreEqual("T2", deck.Title.Name, "The half-done rename of the failed operation is gone and the later rename stays.");
        Assert.AreEqual("B1", deck.ShapeNamed("B1").Name);
    }

    [TestMethod]
    public void ValidatorException_IsPSA3809()
    {
        using var deck = Deck.Create();

        ApplyResult result = s_engine.Apply(deck.Presentation, [new ExplodeOperation { Target = deck.TitleRef, InValidator = true }]);

        OpError error = Assert.ContainsSingle(result.Errors);
        Assert.AreEqual("PSA3809", error.Code);
        Assert.Contains("while it was validated", error.Message);
        Assert.IsInstanceOfType<InvalidOperationException>(error.Exception);
    }

    [TestMethod]
    public void CorrelationId_IsDeterministic_ForTheSameFailureOfTheSameDeck()
    {
        using var first = Deck.Create();
        using var second = Deck.Create();

        string? a = s_engine.Apply(first.Presentation, [new ExplodeOperation { Target = first.TitleRef }]).Errors[0].CorrelationId;
        string? b = s_engine.Apply(second.Presentation, [new ExplodeOperation { Target = second.TitleRef }]).Errors[0].CorrelationId;
        string? c = s_engine.Apply(second.Presentation, [new RenameShapeOperation { Target = second.TitleRef, Name = "T2" }, new ExplodeOperation { Target = second.TitleRef }]).Errors[0].CorrelationId;

        Assert.AreEqual(a, b);
        Assert.AreNotEqual(a, c);
    }

    [TestMethod]
    public void ReadOnlyOperationThatChangesTheDeck_IsPSA3809()
    {
        using var deck = Deck.Create();

        ApplyResult result = s_engine.Apply(deck.Presentation, [new PeekOperation { Target = deck.TitleRef, Touch = true }]);

        OpError error = Assert.ContainsSingle(result.Errors);
        Assert.AreEqual("PSA3809", error.Code);
        Assert.Contains("is declared read-only but changed the presentation", error.Message);
        Assert.AreEqual("Title", deck.Title.Name);
    }

    [TestMethod]
    public void ChangeThatCannotBeUndone_IsPSA3809_AndTheVersionIsNotSetBack()
    {
        using var deck = Deck.Create();
        long version = deck.Presentation.Version;

        ApplyResult result = s_engine.Apply(deck.Presentation, [new UntrackedOperation()], new ApplyOptions(DryRun: true));

        OpError error = Assert.ContainsSingle(result.Errors);
        Assert.AreEqual("PSA3809", error.Code);
        Assert.Contains("made a change of the presentation that cannot be undone", error.Message);
        Assert.Contains("Not every change could be undone", error.Message);
        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.IsGreaterThan(version, result.VersionAfter);
        Assert.AreEqual(deck.Presentation.Version, result.VersionAfter);
    }

    // ------------------------------------------------------------------ JSON requests

    [TestMethod]
    public void ApplyJson_ChecksTheSchemaAsTheRequestHasIt_WhileTypedOperationsShowTheirDefaults()
    {
        using var deck = Deck.Create();
        string json = "{\"ops\":[{\"op\":\"renameShape\",\"target\":\"" + deck.TitleRef + "\"}]}";

        ApplyResult fromJson = s_engine.ApplyJson(deck.Presentation, json);
        ApplyResult fromTyped = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef }]);

        Assert.AreEqual("PSA3805 /ops/0/name", string.Join("|", fromJson.Errors.Select(static e => e.Code + " " + e.JsonPointer)));
        Assert.AreEqual("PSA3806 /ops/0/name", string.Join("|", fromTyped.Errors.Select(static e => e.Code + " " + e.JsonPointer)));
    }

    [TestMethod]
    public void ApplyJson_ValidRequest_AppliesWithTheEnvelopeOptions()
    {
        using var deck = Deck.Create();
        string ops = "\"ops\":[{\"op\":\"renameShape\",\"target\":\"" + deck.TitleRef + "\",\"name\":\"T2\",\"id\":\"r\"}]";

        ApplyResult dry = s_engine.ApplyJson(deck.Presentation, "{\"dryRun\":true," + ops + "}");
        Assert.AreEqual("Title", deck.Title.Name);
        ApplyResult real = s_engine.ApplyJson(deck.Presentation, "{\"ifMatchVersion\":" + deck.Presentation.Version.ToString(CultureInfo.InvariantCulture) + "," + ops + "}");

        Assert.IsTrue(dry.IsDryRun);
        Assert.AreEqual(ApplyStatus.Applied, dry.Status);
        Assert.AreEqual(ApplyStatus.Applied, real.Status);
        Assert.AreEqual("r", real.Operations[0].Id);
        Assert.AreEqual("T2", deck.Title.Name);
    }

    [TestMethod]
    public void ApplyJson_WithAByteOrderMark_IsRead()
    {
        using var deck = Deck.Create();
        string json = "{\"ops\":[{\"op\":\"renameShape\",\"target\":\"" + deck.TitleRef + "\",\"name\":\"T2\"}]}";
        byte[] utf8 = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(json)];

        Assert.AreEqual(ApplyStatus.Applied, s_engine.ApplyJson(deck.Presentation, utf8).Status);
        Assert.AreEqual(ApplyStatus.Applied, s_engine.ApplyJson(deck.Presentation, "\uFEFF" + json.Replace("T2", "T3", StringComparison.Ordinal)).Status);
        Assert.AreEqual("T3", deck.Title.Name);
    }

    [TestMethod]
    public void ApplyJson_RequestThatCannotBeRead_IsRejectedWithTheReadersErrors()
    {
        using var deck = Deck.Create();
        long version = deck.Presentation.Version;

        ApplyResult unknown = s_engine.ApplyJson(deck.Presentation, """{"ops":[{"op":"renameShap"}]}""");
        ApplyResult tooMany = s_engine.ApplyJson(deck.Presentation, """{"ops":[{"op":"untracked"},{"op":"untracked"}]}""", new RequestLimits { MaxOperations = 1 });
        ApplyResult bytes = s_engine.ApplyJson(deck.Presentation, Encoding.UTF8.GetBytes("""{"ops":[}"""));

        Assert.AreEqual(ApplyStatus.Rejected, unknown.Status);
        Assert.IsEmpty(unknown.Operations);
        OpError error = Assert.ContainsSingle(unknown.Errors);
        Assert.AreEqual("PSA3807", error.Code);
        Assert.AreEqual(0, error.OperationIndex);
        Assert.AreEqual("/ops/0/op", error.JsonPointer);
        Assert.AreEqual("renameShape", error.Expected[0]);
        Assert.AreEqual("The closest known names are in `expected`.", error.Hint);
        Assert.AreEqual("PSA3808", Assert.ContainsSingle(tooMany.Errors).Code);
        Assert.AreEqual("PSA3805", Assert.ContainsSingle(bytes.Errors).Code);
        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual(version, unknown.VersionAfter);
    }

    // ------------------------------------------------------------------ the code registry (FR-AIX-141)

    [TestMethod]
    public void PsaCodes_EveryGenericCode_IsRegisteredWithNameTemplateHintAndLink()
    {
        (string Code, string Name)[] expected =
        [
            (PsaCodes.StaleRead, "StaleVersion"),
            (PsaCodes.GuardMismatch, "GuardMismatch"),
            (PsaCodes.UnknownTarget, "UnknownTarget"),
            (PsaCodes.WrongTargetKind, "WrongTargetKind"),
            (PsaCodes.SchemaViolation, "SchemaViolation"),
            (PsaCodes.ValueOutOfRange, "ValueOutOfRange"),
            (PsaCodes.UnknownOperation, "UnknownOperation"),
            (PsaCodes.RequestTooLarge, "RequestTooLarge"),
            (PsaCodes.InternalError, "InternalError"),
            (PsaCodes.InvalidAlias, "InvalidAlias"),
        ];

        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual("PSA38" + (i + 1).ToString("00", CultureInfo.InvariantCulture), expected[i].Code);
            CodeInfo info = PsaCodes.Get(expected[i].Code);
            Assert.AreEqual(expected[i].Name, info.Name);
            Assert.AreEqual(38, info.Chapter);
            Assert.IsFalse(string.IsNullOrEmpty(info.MessageTemplate));
            Assert.EndsWith("#" + expected[i].Code.ToLowerInvariant(), info.HelpUrl, StringComparison.Ordinal);
        }

        Assert.AreEqual(InternalErrorTemplate, PsaCodes.Get(PsaCodes.InternalError).MessageTemplate);
        Assert.AreEqual("Read the deck again and rebuild the batch.", PsaCodes.Get(PsaCodes.StaleRead).Remediation);
    }

    [TestMethod]
    public void PsaCodes_OtherCodes_AreNotOperationErrors()
    {
        Assert.IsFalse(PsaCodes.TryGet("PS0101", out _), "A diagnostic is not an operation error.");
        Assert.IsFalse(PsaCodes.TryGet("PSL3801", out _), "A lint rule is not an operation error.");
        Assert.IsFalse(PsaCodes.TryGet("PSA3899", out _), "Not registered.");
        Assert.IsFalse(PsaCodes.TryGet("nonsense", out _));
        Assert.IsFalse(PsaCodes.TryGet(null, out _));
        Assert.AreEqual("code", Assert.Throws<ArgumentException>(() => PsaCodes.Get("PSA3899")).ParamName);
        Assert.Throws<ArgumentNullException>(() => PsaCodes.Get(null!));
    }

    [TestMethod]
    public void PsaCodes_Format_FillsPlaceholdersSanitizedAndAppendsTheDetail()
    {
        Assert.AreEqual(InternalErrorTemplate + " More.", PsaCodes.Format(PsaCodes.InternalError, "More."));
        Assert.AreEqual(InternalErrorTemplate, PsaCodes.Format(PsaCodes.InternalError, null));
    }

    [TestMethod]
    public void OpError_ToString_HasTheCodeThePointerAndTheMessage()
    {
        using var deck = Deck.Create();

        ApplyResult result = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2", As = "$bad" }]);

        OpError error = Assert.ContainsSingle(result.Errors);
        Assert.AreEqual("PSA3810", error.Code);
        Assert.IsNotNull(error.Hint, "The alias error carries a hint of its own.");
        Assert.AreEqual("PSA3810 at /ops/0/as: " + error.Message, error.ToString());
    }

    // ------------------------------------------------------------------ the apply context

    [TestMethod]
    public void ApplyContext_ResolveTarget_ResolvesCheckedRefs_AndThrowsForOthers()
    {
        using var deck = Deck.Create();
        var context = new ApplyContext(deck.Presentation, 2);

        Assert.AreSame(deck.Title, context.ResolveTarget<Shape>(deck.TitleRef));
        Assert.AreSame(deck.Title, context.ResolveTarget<Shape>("slide#1/shape[name=\"Title\"]"));
        Assert.AreSame(deck.Slide, context.ResolveTarget<Slide>(deck.SlideRef));
        Assert.AreSame(RefResolver.Default, context.Resolver);
        Assert.AreEqual(0, context.Aliases.Count);
        Assert.Contains("which does not resolve to a Shape", Assert.Throws<InvalidOperationException>(() => context.ResolveTarget<Shape>(deck.MissingRef)).Message);
        Assert.Throws<InvalidOperationException>(() => context.ResolveTarget<Slide>(deck.TitleRef));
        Assert.Throws<InvalidOperationException>(() => context.ResolveTarget<Shape>("$box"));
        Assert.Throws<ArgumentNullException>(() => context.ResolveTarget<Shape>(null!));
    }

    // ------------------------------------------------------------------ arguments

    [TestMethod]
    public void Apply_BadArguments_AreRejected()
    {
        using var deck = Deck.Create();

        Assert.Throws<ArgumentNullException>(() => new OperationEngine(null!));
        Assert.Throws<ArgumentNullException>(() => s_engine.Apply(null!, []));
        Assert.Throws<ArgumentNullException>(() => s_engine.Apply(deck.Presentation, (IReadOnlyList<DeckOperation>)null!));
        Assert.Throws<ArgumentNullException>(() => s_engine.Apply(deck.Presentation, (ApplyRequest)null!));
        Assert.Throws<ArgumentNullException>(() => s_engine.ApplyJson(deck.Presentation, (string)null!));
        Assert.Throws<ArgumentException>(() => s_engine.Apply(deck.Presentation, [null!]));
        Assert.Throws<ArgumentException>(() => s_engine.Apply(deck.Presentation, [new UnregisteredOperation()]));
        Assert.AreSame(RefResolver.Default, s_engine.Resolver);
        Assert.AreSame(s_registry, s_engine.Registry);
    }

    [TestMethod]
    public void Apply_InsideAnOpenTransaction_IsRefused()
    {
        using var deck = Deck.Create();
        using var transaction = DeckTransaction.Begin(deck.Presentation);

        Assert.Throws<InvalidOperationException>(() => s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }]));
    }

    [TestMethod]
    public void Apply_DisposedPresentation_IsRefused()
    {
        var deck = Deck.Create();
        deck.Dispose();

        Assert.Throws<ObjectDisposedException>(() => s_engine.Apply(deck.Presentation, []));
        Assert.Throws<ObjectDisposedException>(() => s_engine.ApplyJson(deck.Presentation, """{"ops":[]}"""));
    }

    // ------------------------------------------------------------------ helpers

    private static DeckOperation[] Mixed(Deck deck)
    {
        return
        [
            new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" },
            new AddBoxOperation { Slide = deck.SlideRef, Name = "B1" },
            new RenameShapeOperation { Target = deck.MissingRef, Name = "x", Id = "c" },
            new RenameShapeOperation { Target = deck.TitleRef, Name = "T4" },
        ];
    }

    private static string Statuses(ApplyResult result)
    {
        return string.Join("|", result.Operations.Select(static o => o.ToString()));
    }

    private static string Codes(ApplyResult result)
    {
        return string.Join("|", result.Errors.Select(static e => e.Code));
    }

    private static string Refs(IReadOnlyList<ElementRef> refs)
    {
        return string.Join(",", refs.Select(static r => r.ToString()));
    }

    // Everything a dry run and a real run must agree on.
    private static string Describe(ApplyResult result)
    {
        var builder = new StringBuilder();
        _ = builder.Append(result.Status).Append(';').Append(result.VersionBefore).Append(';');
        foreach (OperationResult operation in result.Operations)
        {
            _ = builder.Append(operation).Append(" c=").Append(Refs(operation.Created)).Append(" u=").Append(Refs(operation.Changed))
                .Append(" d=").Append(Refs(operation.Deleted)).Append(';');
        }

        foreach (OpError error in result.Errors)
        {
            _ = builder.Append(error).Append(" t=").Append(error.Target).Append(" e=").Append(string.Join(",", error.Expected))
                .Append(" f=").Append(error.Found).Append(" h=").Append(error.Hint).Append(';');
        }

        return builder.ToString();
    }

    /// <summary>A presentation with one slide and a text shape named "Title".</summary>
    private sealed class Deck : IDisposable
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

        public static Deck Create()
        {
            Presentation presentation = NewPresentation();
            Slide slide = AddSlide(presentation);
            TextShape title = AddTextShape(slide, "Title");

            // The comment collection is created on first read, and removing a shape reads it (comment anchors), as the rollback of an added shape does;
            // create it now so that the dumps compare content.
            _ = slide.Comments;
            return new Deck(presentation, slide, title);
        }

        public Shape ShapeNamed(string name)
        {
            return Slide.Shapes.Shapes.Single(shape => shape.Name == name);
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }
    }
}

/// <summary>Adds a text shape to a slide.</summary>
internal sealed record AddBoxOperation() : DeckOperation("addBox")
{
    /// <summary>Gets the slide ref.</summary>
    public string Slide { get; init; } = string.Empty;

    /// <summary>Gets the name of the new shape, 1 to 20 characters.</summary>
    public string Name { get; init; } = "Box";
}

/// <summary>Renames a shape.</summary>
internal sealed record RenameShapeOperation() : DeckOperation("renameShape")
{
    /// <summary>Gets the shape ref.</summary>
    public string Target { get; init; } = string.Empty;

    /// <summary>Gets the new name, 1 to 20 characters.</summary>
    public string Name { get; init; } = string.Empty;
}

/// <summary>Deletes a shape.</summary>
internal sealed record DeleteShapeOperation() : DeckOperation("deleteShape")
{
    /// <summary>Gets the shape ref.</summary>
    public string Target { get; init; } = string.Empty;
}

/// <summary>Renames its target to "half done" and throws, in the applier or, with <see cref="InValidator"/>, in the validator.</summary>
internal sealed record ExplodeOperation() : DeckOperation("explode")
{
    /// <summary>The message of the exception, standing for document text that must not reach the model.</summary>
    public const string SecretText = "secret document text";

    /// <summary>Gets the shape ref.</summary>
    public string Target { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the validator throws instead of the applier.</summary>
    public bool InValidator { get; init; }
}

/// <summary>A read-only operation that, with <see cref="Touch"/>, wrongly renames its target.</summary>
internal sealed record PeekOperation() : DeckOperation("peek")
{
    /// <summary>Gets the shape ref.</summary>
    public string Target { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the applier changes the deck.</summary>
    public bool Touch { get; init; }
}

/// <summary>Makes a change of the presentation that the transaction cannot undo.</summary>
internal sealed record UntrackedOperation() : DeckOperation("untracked");

/// <summary>An operation that no module registers.</summary>
internal sealed record UnregisteredOperation() : DeckOperation("unregistered");

/// <summary>The fake module of the engine tests.</summary>
internal sealed class EngineTestModule : IOperationModule
{
    private const string Common = "\"op\": { \"type\": \"string\" }, \"id\": { \"type\": \"string\" }, \"as\": { \"type\": \"string\" }";
    private const string NameSchema = "\"name\": { \"type\": \"string\", \"minLength\": 1, \"maxLength\": 20 }";

    private static readonly OperationDescriptor[] s_operations =
    [
        new OperationDescriptor<AddBoxOperation>(
            "addBox",
            "Shapes",
            OperationFlags.None,
            EngineTestJsonContext.Default.AddBoxOperation,
            static () => Schema("\"slide\": { \"type\": \"string\" }, " + NameSchema, "slide"),
            static (operation, context) => context.TryResolveTarget(operation.Slide, "/slide", out Slide? _),
            static (operation, context) =>
            {
                Slide slide = context.ResolveTarget<Slide>(operation.Slide);
                var shape = new TextShape();
                slide.Shapes.Shapes.Add(shape);
                shape.Name = operation.Name;
                context.ReportCreated(ElementRef.Of(shape));
            }),
        new OperationDescriptor<RenameShapeOperation>(
            "renameShape",
            "Shapes",
            OperationFlags.Idempotent,
            EngineTestJsonContext.Default.RenameShapeOperation,
            static () => Schema("\"target\": { \"type\": \"string\" }, " + NameSchema, "target", "name"),
            static (operation, context) => context.TryResolveTarget(operation.Target, "/target", out Shape? _),
            static (operation, context) =>
            {
                Shape shape = context.ResolveTarget<Shape>(operation.Target);
                shape.Name = operation.Name;
                context.ReportChanged(ElementRef.Of(shape));
            }),
        new OperationDescriptor<DeleteShapeOperation>(
            "deleteShape",
            "Shapes",
            OperationFlags.Destructive,
            EngineTestJsonContext.Default.DeleteShapeOperation,
            static () => Schema("\"target\": { \"type\": \"string\" }", "target"),
            static (operation, context) => context.TryResolveTarget(operation.Target, "/target", out Shape? _),
            static (operation, context) =>
            {
                Shape shape = context.ResolveTarget<Shape>(operation.Target);
                var reference = ElementRef.Of(shape);
                _ = shape.Tree!.Shapes.Remove(shape);
                context.ReportDeleted(reference);
            }),
        new OperationDescriptor<ExplodeOperation>(
            "explode",
            "Shapes",
            OperationFlags.None,
            EngineTestJsonContext.Default.ExplodeOperation,
            static () => Schema("\"target\": { \"type\": \"string\" }, \"inValidator\": { \"type\": \"boolean\" }", "target"),
            static (operation, context) =>
            {
                if (operation.InValidator)
                {
                    throw new InvalidOperationException(ExplodeOperation.SecretText);
                }

                _ = context.TryResolveTarget(operation.Target, "/target", out Shape? _);
            },
            static (operation, context) =>
            {
                context.ResolveTarget<Shape>(operation.Target).Name = "half done";
                throw new InvalidOperationException(ExplodeOperation.SecretText);
            }),
        new OperationDescriptor<PeekOperation>(
            "peek",
            "Shapes",
            OperationFlags.ReadOnly,
            EngineTestJsonContext.Default.PeekOperation,
            static () => Schema("\"target\": { \"type\": \"string\" }, \"touch\": { \"type\": \"boolean\" }", "target"),
            static (operation, context) => context.TryResolveTarget(operation.Target, "/target", out Shape? _),
            static (operation, context) =>
            {
                if (operation.Touch)
                {
                    context.ResolveTarget<Shape>(operation.Target).Name = "touched";
                }
            }),
        new OperationDescriptor<UntrackedOperation>(
            "untracked",
            "Deck",
            OperationFlags.None,
            EngineTestJsonContext.Default.UntrackedOperation,
            static () => Schema(null),
            static (_, _) => { },
            static (_, context) => RecordUntracked(context)),
    ];

    public string Name => "PowerSharp.Tests.Engine";

    public IReadOnlyList<OperationDescriptor> Operations => s_operations;

    // A mutation that does not describe itself to the transaction journal, which records it as irreversible.
    private static void RecordUntracked(ApplyContext context)
    {
        _ = context.Presentation.VersionStamp.Record(ChangeKind.Property, context.Presentation, null);
    }

    private static JsonElement Schema(string? properties, params string[] required)
    {
        string requiredList = string.Concat(required.Select(static name => ", \"" + name + "\""));
        return JsonElement.Parse(
            "{ \"type\": \"object\", \"additionalProperties\": false, \"required\": [\"op\"" + requiredList + "], \"properties\": { " + Common
                + (properties is null ? string.Empty : ", " + properties) + " } }");
    }
}

/// <summary>The source-generated context of the engine test operations.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AddBoxOperation))]
[JsonSerializable(typeof(RenameShapeOperation))]
[JsonSerializable(typeof(DeleteShapeOperation))]
[JsonSerializable(typeof(ExplodeOperation))]
[JsonSerializable(typeof(PeekOperation))]
[JsonSerializable(typeof(UntrackedOperation))]
[JsonSerializable(typeof(UnregisteredOperation))]
internal sealed partial class EngineTestJsonContext : JsonSerializerContext;
