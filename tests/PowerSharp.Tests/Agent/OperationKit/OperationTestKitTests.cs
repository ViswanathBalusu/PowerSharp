// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.OperationKit;

/// <summary>
/// The operation test kit (T38.03.08, FR-AIX-142, TR-AIX-002) against the fake <see cref="LabelModule"/>: the four cases that every
/// operation needs (valid apply, each validation error, dry-run equality, rollback), each in a few lines, and the proof that the kit's
/// assertions fail when they should.
/// </summary>
/// <remarks>
/// The tests of the kit run here and not in a project of their own because building a deck takes internal members of the library (the
/// kit itself uses the public API only), and the library grants internals to <c>PowerSharp.Tests</c> alone. Expected refs are read from
/// the model, and expected codes, pointers, expected and found texts are written by hand from spec 38 and the tests of the engine, not
/// taken from the kit's own output.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-142")]
[Requirement("TR-AIX-002")]
public sealed class OperationTestKitTests
{
    private static readonly OperationTestKit s_kit = OperationTestKit.For(new LabelModule());

    // ------------------------------------------------------------------ the case: valid apply

    [TestMethod]
    public void ValidApply_CreateRenameAndAlias_ReportsRefsAndChangesTheModel()
    {
        using var deck = LabelDeck.Create();

        OperationOutcome outcome = s_kit.Apply(
            deck.Presentation,
            new AddLabelOperation { Slide = deck.SlideRef, Name = "Third", As = "third", Id = "a" },
            new RenameLabelOperation { Target = "$third", Name = "Renamed" },
            new RenameLabelOperation { Target = deck.FirstRef, Name = "Renamed first" });

        string thirdRef = deck.SlideRef + "/shape:" + Id(deck.LabelNamed("Renamed").Id);
        _ = outcome
            .Applied()
            .Statuses(OperationStatus.Applied, OperationStatus.Applied, OperationStatus.Applied)
            .Created(0, thirdRef)
            .Changed(0)
            .Changed(1, thirdRef)
            .Changed(2, deck.FirstRef)
            .Deleted(2)
            .Errors()
            .ModelChanged();
        Assert.AreEqual("a", outcome.Result.Operations[0].Id);
        Assert.AreEqual("Renamed first", deck.First.Name);
    }

    [TestMethod]
    public void ValidApply_DeleteReportsTheRefTheLabelHad()
    {
        using var deck = LabelDeck.Create();

        _ = s_kit.Apply(deck.Presentation, new DeleteLabelOperation { Target = deck.SecondRef })
            .Applied()
            .Deleted(0, deck.SecondRef)
            .ModelChanged();

        Assert.HasCount(1, deck.Slide.Shapes.Shapes);
    }

    [TestMethod]
    public void ValidApply_JsonRoute_AppliesTheRequestAsAnAgentSendsIt()
    {
        using var deck = LabelDeck.Create();
        string json = "{\"ops\":[{\"op\":\"renameLabel\",\"target\":\"" + deck.FirstRef + "\",\"name\":\"Json\",\"id\":\"r\"}]}";

        _ = s_kit.ApplyJson(deck.Presentation, json).Applied().Changed(0, deck.FirstRef).ModelChanged();

        Assert.AreEqual("Json", deck.First.Name);
    }

    [TestMethod]
    public void ValidApply_NonAtomic_FailedOperationIsRolledBackAlone()
    {
        using var deck = LabelDeck.Create();

        OperationOutcome outcome = s_kit.Apply(
            deck.Presentation,
            new ApplyOptions(Atomic: false),
            new RenameLabelOperation { Target = deck.FirstRef, Name = "One" },
            new BreakLabelOperation { Target = deck.SecondRef },
            new RenameLabelOperation { Target = deck.SecondRef, Name = "Two" });

        _ = outcome.Partial()
            .Statuses(OperationStatus.Applied, OperationStatus.Failed, OperationStatus.Applied)
            .Errors("PSA3809")
            .ModelChanged();
        Assert.AreEqual("One", deck.First.Name);
        Assert.AreEqual("Two", deck.Second.Name, "The rename of operation 2 stays, and the 'half done' name of the broken operation is gone.");
    }

    // ------------------------------------------------------------------ the case: each validation error

    [TestMethod]
    public void ValidationError_PSA3803_TargetDoesNotExist()
    {
        using var deck = LabelDeck.Create();

        _ = s_kit.Validate(deck.Presentation, new RenameLabelOperation { Target = deck.MissingRef, Name = "x", Id = "r" })
            .Rejected()
            .Statuses(OperationStatus.Failed)
            .Errors("PSA3803")
            .Error("PSA3803")
            .Operation(0)
            .OperationId("r")
            .At("/ops/0/target")
            .Target(deck.MissingRef)
            .Expected()
            .Found(null)
            .MessageContains("The nearest existing ancestor is '" + deck.SlideRef + "'.")
            .HasHint();
    }

    [TestMethod]
    public void ValidationError_PSA3804_TargetIsOfAnotherKind()
    {
        using var deck = LabelDeck.Create();

        _ = s_kit.Validate(deck.Presentation, new RenameLabelOperation { Target = deck.SlideRef, Name = "x" })
            .Rejected()
            .Error("PSA3804")
            .At("/ops/0/target")
            .Target(deck.SlideRef)
            .Expected("Shape")
            .Found("Slide")
            .HasHint();
    }

    [TestMethod]
    public void ValidationError_PSA3806_IndexOutOfRange_PointsAtTheMember()
    {
        using var deck = LabelDeck.Create();

        _ = s_kit.Validate(deck.Presentation, new MoveLabelOperation { Target = deck.FirstRef, Index = 5 })
            .Rejected()
            .Error("PSA3806")
            .At("/ops/0/index")
            .Expected("0..1")
            .Found("5")
            .HasHint();
    }

    [TestMethod]
    public void ValidationError_PSA3806_SchemaBoundOfATypedOperation()
    {
        using var deck = LabelDeck.Create();
        string tooLong = new('x', 21);

        _ = s_kit.Validate(deck.Presentation, new AddLabelOperation { Slide = deck.SlideRef, Name = tooLong })
            .Rejected()
            .Error("PSA3806")
            .At("/ops/0/name")
            .Expected("1..20")
            .Found("21");
    }

    [TestMethod]
    public void ValidationError_PSA3810_UnknownAlias()
    {
        using var deck = LabelDeck.Create();

        _ = s_kit.Validate(
                deck.Presentation,
                new AddLabelOperation { Slide = deck.SlideRef, Name = "Third", As = "third" },
                new RenameLabelOperation { Target = "$thrid", Name = "x" })
            .Rejected()
            .Statuses(OperationStatus.RolledBack, OperationStatus.Failed)
            .Error("PSA3810")
            .Operation(1)
            .At("/ops/1/target")
            .ExpectedIncludes("third")
            .HasHint();
    }

    [TestMethod]
    public void ValidationError_PSA3805_UnknownAndMissingMembersOfAJsonRequest()
    {
        using var deck = LabelDeck.Create();
        string unknown = "{\"ops\":[{\"op\":\"renameLabel\",\"target\":\"" + deck.FirstRef + "\",\"name\":\"x\",\"colour\":\"red\"}]}";
        string missing = "{\"ops\":[{\"op\":\"renameLabel\",\"target\":\"" + deck.FirstRef + "\"}]}";

        _ = s_kit.ApplyJson(deck.Presentation, unknown).Rejected().ModelUnchanged().Error("PSA3805").At("/ops/0/colour").HasHint();
        _ = s_kit.ApplyJson(deck.Presentation, missing).Rejected().ModelUnchanged().Error("PSA3805").At("/ops/0/name").HasHint();
    }

    [TestMethod]
    public void ValidationError_PSA3807_UnknownOperationNameListsTheClosestNames()
    {
        using var deck = LabelDeck.Create();

        _ = s_kit.ApplyJson(deck.Presentation, "{\"ops\":[{\"op\":\"renameLabl\"}]}")
            .Rejected()
            .ModelUnchanged()
            .Error("PSA3807")
            .Operation(0)
            .At("/ops/0/op")
            .ExpectedIncludes("renameLabel")
            .Found("renameLabl");
    }

    [TestMethod]
    public void ValidationError_PSA3801_StaleVersion()
    {
        using var deck = LabelDeck.Create();
        long stale = deck.Presentation.Version - 1;
        string current = deck.Presentation.Version.ToString(CultureInfo.InvariantCulture);

        _ = s_kit.Apply(deck.Presentation, new ApplyOptions(IfMatchVersion: stale), new RenameLabelOperation { Target = deck.FirstRef, Name = "x" })
            .Rejected()
            .Statuses(OperationStatus.Skipped)
            .ModelUnchanged()
            .Error("PSA3801")
            .Operation(null)
            .At("/ifMatchVersion")
            .Expected(stale.ToString(CultureInfo.InvariantCulture))
            .Found(current);
    }

    [TestMethod]
    public void ValidationError_ErrorsOfSeveralOperationsAreListedInBatchOrder()
    {
        using var deck = LabelDeck.Create();

        _ = s_kit.Validate(
                deck.Presentation,
                new ApplyOptions(Atomic: false),
                new RenameLabelOperation { Target = deck.MissingRef, Name = "x" },
                new RenameLabelOperation { Target = deck.FirstRef, Name = "fine" },
                new MoveLabelOperation { Target = deck.SecondRef, Index = -1 })
            .Partial()
            .Statuses(OperationStatus.Failed, OperationStatus.Applied, OperationStatus.Failed)
            .Errors("PSA3803", "PSA3806")
            .ErrorAt(1)
            .Operation(2)
            .At("/ops/2/index")
            .Found("-1");
    }

    // ------------------------------------------------------------------ the case: dry-run equality

    [TestMethod]
    public void DryRunEquality_CreatingBatch_ReportsTheRefsTheRealRunReports()
    {
        using var reference = LabelDeck.Create();
        DryRunReport report = s_kit.DryRunEqualsRealRun(
            LabelDeck.CreatePresentation,
            new AddLabelOperation { Slide = reference.SlideRef, Name = "Third", As = "third" },
            new RenameLabelOperation { Target = "$third", Name = "Third renamed" },
            new DeleteLabelOperation { Target = reference.FirstRef });

        // The next shape ID of a deck made the same way is the one the dry run and the real run both handed out.
        string createdRef = report.RealRun.Operations[0].Created.Single().ToString();
        Assert.IsTrue(report.DryRun.IsDryRun);
        Assert.IsFalse(report.RealRun.IsDryRun);
        Assert.StartsWith(reference.SlideRef + "/shape:", createdRef, StringComparison.Ordinal);
        Assert.AreEqual(createdRef, report.DryRun.Operations[0].Created.Single().ToString());
        Assert.AreEqual(createdRef, report.RealRun.Operations[1].Changed.Single().ToString());
        Assert.AreEqual(reference.FirstRef, report.RealRun.Operations[2].Deleted.Single().ToString());
        Assert.AreEqual(report.DryRun.VersionBefore, report.DryRun.VersionAfter);
        Assert.IsGreaterThan(report.RealRun.VersionBefore, report.RealRun.VersionAfter);
    }

    [TestMethod]
    public void DryRunEquality_FailingBatch_ReportsTheSameErrors()
    {
        using var reference = LabelDeck.Create();

        DryRunReport report = s_kit.DryRunEqualsRealRun(
            LabelDeck.CreatePresentation,
            new RenameLabelOperation { Target = reference.FirstRef, Name = "fine" },
            new RenameLabelOperation { Target = reference.MissingRef, Name = "x" });

        Assert.AreEqual(ApplyStatus.Rejected, report.RealRun.Status);
        Assert.AreEqual("PSA3803", Assert.ContainsSingle(report.DryRun.Errors).Code);
    }

    [TestMethod]
    public void DryRunEquality_NonAtomic_ReportsTheSamePartialResult()
    {
        using var reference = LabelDeck.Create();

        DryRunReport report = s_kit.DryRunEqualsRealRun(
            LabelDeck.CreatePresentation,
            new ApplyOptions(Atomic: false),
            new RenameLabelOperation { Target = reference.FirstRef, Name = "fine" },
            new BreakLabelOperation { Target = reference.SecondRef });

        Assert.AreEqual(ApplyStatus.Partial, report.RealRun.Status);
        Assert.AreEqual(ApplyStatus.Partial, report.DryRun.Status);
    }

    [TestMethod]
    public void DryRunEquality_TwoDecksOfTheCaller_LeavesTheRealDeckForInspection()
    {
        using var dry = LabelDeck.Create();
        using var real = LabelDeck.Create();

        _ = s_kit.DryRunEqualsRealRun(dry.Presentation, real.Presentation, ApplyOptions.Default, new RenameLabelOperation { Target = dry.FirstRef, Name = "Seen" });

        Assert.AreEqual("First", dry.First.Name);
        Assert.AreEqual("Seen", real.First.Name);
    }

    [TestMethod]
    public void DryRunEquality_OneDeck_ForOperationsThatCreateNothing()
    {
        using var deck = LabelDeck.Create();

        DryRunReport report = s_kit.DryRunThenRealRun(
            deck.Presentation,
            new RenameLabelOperation { Target = deck.FirstRef, Name = "Seen", As = "first" },
            new MoveLabelOperation { Target = "$first", Index = 1 },
            new BreakLabelOperation { Target = deck.SecondRef });

        // The failure of the third operation is the same in both runs, although the correlation ID depends on the version it happened at.
        Assert.AreEqual(ApplyStatus.Rejected, report.RealRun.Status);
        Assert.AreEqual("PSA3809", Assert.ContainsSingle(report.DryRun.Errors).Code);
        Assert.AreEqual("First", deck.First.Name);
    }

    // ------------------------------------------------------------------ the case: rollback

    [TestMethod]
    public void Rollback_LaterOperationFails_EarlierOnesAreUndone()
    {
        using var deck = LabelDeck.Create();

        _ = s_kit.RollsBack(
                deck.Presentation,
                new RenameLabelOperation { Target = deck.FirstRef, Name = "Renamed" },
                new RenameLabelOperation { Target = deck.MissingRef, Name = "x" },
                new RenameLabelOperation { Target = deck.SecondRef, Name = "Never run" })
            .Statuses(OperationStatus.RolledBack, OperationStatus.Failed, OperationStatus.Skipped)
            .Created(0)
            .Changed(0)
            .Error("PSA3803")
            .Operation(1)
            .At("/ops/1/target");

        Assert.AreEqual("First", deck.First.Name);
        Assert.AreEqual("Second", deck.Second.Name);
    }

    [TestMethod]
    public void Rollback_CreateMoveAndDelete_RestoreTheNodesAndTheirOrder()
    {
        using var deck = LabelDeck.Create();

        _ = s_kit.RollsBack(
                deck.Presentation,
                new AddLabelOperation { Slide = deck.SlideRef, Name = "Third" },
                new MoveLabelOperation { Target = deck.SecondRef, Index = 0 },
                new DeleteLabelOperation { Target = deck.FirstRef },
                new RenameLabelOperation { Target = deck.FirstRef, Name = "gone" })
            .Statuses(OperationStatus.RolledBack, OperationStatus.RolledBack, OperationStatus.RolledBack, OperationStatus.Failed)
            .Error("PSA3803")
            .At("/ops/3/target")
            .Target(deck.FirstRef);

        Assert.AreEqual("First,Second", string.Join(",", deck.Slide.Shapes.Shapes.Select(static shape => shape.Name)));
        Assert.AreSame(deck.First, deck.Slide.Shapes.Shapes[0]);
        Assert.AreSame(deck.First.Tree, deck.Slide.Shapes);
    }

    [TestMethod]
    public void Rollback_ApplierThrows_IsAnInternalErrorWithACorrelationIdAndTheModelIsRestored()
    {
        using var deck = LabelDeck.Create();

        OperationOutcome outcome = s_kit.RollsBack(
            deck.Presentation,
            new RenameLabelOperation { Target = deck.FirstRef, Name = "Renamed" },
            new BreakLabelOperation { Target = deck.SecondRef, Id = "b" });

        ErrorExpectation error = outcome.Statuses(OperationStatus.RolledBack, OperationStatus.Failed)
            .Error("PSA3809")
            .Operation(1)
            .OperationId("b")
            .At("/ops/1")
            .HasCorrelationId()
            .HasHint();
        Assert.IsInstanceOfType<InvalidOperationException>(error.Error.Exception);
        Assert.AreEqual("Second", deck.Second.Name, "The 'half done' name that the applier wrote before it failed is gone.");
        Assert.IsNull(DeckTransaction.GetOpen(deck.Presentation));
    }

    // ------------------------------------------------------------------ the kit's own assertions fail when they should

    [TestMethod]
    public void Assertions_AppliedFailsForARejectedBatch_AndTheMessageDescribesTheResult()
    {
        using var deck = LabelDeck.Create();
        OperationOutcome outcome = s_kit.Validate(deck.Presentation, new RenameLabelOperation { Target = deck.MissingRef, Name = "x" });

        AssertFailedException failure = Assert.Throws<AssertFailedException>(() => outcome.Applied());

        StringAssert.Contains(failure.Message, "expected the batch to be applied without errors");
        StringAssert.Contains(failure.Message, "PSA3803");
        StringAssert.Contains(failure.Message, "/ops/0/target");
    }

    [TestMethod]
    public void Assertions_RejectedAndPartialFailForAnAppliedBatch()
    {
        using var deck = LabelDeck.Create();
        OperationOutcome outcome = s_kit.Apply(deck.Presentation, new RenameLabelOperation { Target = deck.FirstRef, Name = "x" });

        _ = Assert.Throws<AssertFailedException>(() => outcome.Rejected());
        _ = Assert.Throws<AssertFailedException>(() => outcome.Partial());
        _ = Assert.Throws<AssertFailedException>(() => outcome.DryRun());
    }

    [TestMethod]
    public void Assertions_ErrorExpectationsFailForAnotherCodePointerTargetExpectedFoundOrHint()
    {
        using var deck = LabelDeck.Create();
        OperationOutcome outcome = s_kit.Validate(deck.Presentation, new MoveLabelOperation { Target = deck.FirstRef, Index = 5 });
        ErrorExpectation error = outcome.Error("PSA3806");

        _ = Assert.Throws<AssertFailedException>(() => outcome.Error("PSA3803"));
        _ = Assert.Throws<AssertFailedException>(() => outcome.ErrorAt(1));
        _ = Assert.Throws<AssertFailedException>(() => outcome.Errors("PSA3803"));
        _ = Assert.Throws<AssertFailedException>(() => error.At("/ops/0/target"));
        _ = Assert.Throws<AssertFailedException>(() => error.Operation(1));
        _ = Assert.Throws<AssertFailedException>(() => error.OperationId("x"));
        _ = Assert.Throws<AssertFailedException>(() => error.Target(deck.FirstRef + "x"));
        _ = Assert.Throws<AssertFailedException>(() => error.Expected("0..2"));
        _ = Assert.Throws<AssertFailedException>(() => error.Expected());
        _ = Assert.Throws<AssertFailedException>(() => error.ExpectedIncludes("0..2"));
        _ = Assert.Throws<AssertFailedException>(() => error.Found("6"));
        _ = Assert.Throws<AssertFailedException>(() => error.Found(null));
        _ = Assert.Throws<AssertFailedException>(() => error.Hint("no such hint"));
        _ = Assert.Throws<AssertFailedException>(() => error.MessageContains("no such text"));
        _ = Assert.Throws<AssertFailedException>(() => error.HasCorrelationId());
    }

    [TestMethod]
    public void Assertions_RefExpectationsFailForAnotherRefOrAMissingOperation()
    {
        using var deck = LabelDeck.Create();
        OperationOutcome outcome = s_kit.Apply(deck.Presentation, new RenameLabelOperation { Target = deck.FirstRef, Name = "x" });

        _ = Assert.Throws<AssertFailedException>(() => outcome.Changed(0, deck.SecondRef));
        _ = Assert.Throws<AssertFailedException>(() => outcome.Changed(0));
        _ = Assert.Throws<AssertFailedException>(() => outcome.Created(0, deck.FirstRef));
        _ = Assert.Throws<AssertFailedException>(() => outcome.Deleted(0, deck.FirstRef));
        _ = Assert.Throws<AssertFailedException>(() => outcome.Changed(1, deck.FirstRef));
        _ = Assert.Throws<AssertFailedException>(() => outcome.Statuses(OperationStatus.Failed));
        _ = Assert.Throws<AssertFailedException>(() => outcome.Errors("PSA3803"));
    }

    [TestMethod]
    public void Assertions_ModelUnchangedFailsWhenTheBatchChangedTheModel_AndModelChangedWhenItDidNot()
    {
        using var deck = LabelDeck.Create();
        OperationOutcome real = s_kit.Apply(deck.Presentation, new RenameLabelOperation { Target = deck.FirstRef, Name = "x" });
        OperationOutcome dry = s_kit.Validate(deck.Presentation, new RenameLabelOperation { Target = deck.FirstRef, Name = "y" });

        AssertFailedException failure = Assert.Throws<AssertFailedException>(() => real.ModelUnchanged());
        _ = Assert.Throws<AssertFailedException>(() => dry.ModelChanged());

        StringAssert.Contains(failure.Message, "The model changed although the batch must leave it as it was.");
        StringAssert.Contains(failure.Message, "\"x\"");
    }

    [TestMethod]
    public void Assertions_RollsBackFailsForABatchThatIsApplied()
    {
        using var deck = LabelDeck.Create();

        _ = Assert.Throws<AssertFailedException>(() => s_kit.RollsBack(deck.Presentation, new RenameLabelOperation { Target = deck.FirstRef, Name = "x" }));
    }

    [TestMethod]
    public void Assertions_DryRunEqualityFailsWhenTheTwoRunsDiffer()
    {
        using var dry = LabelDeck.Create();
        using var real = LabelDeck.Create();
        _ = real.Slide.Shapes.Shapes.Remove(real.Second);

        // The dry run finds the second label, the real run on the changed deck does not.
        AssertFailedException failure = Assert.Throws<AssertFailedException>(
            () => s_kit.DryRunEqualsRealRun(dry.Presentation, real.Presentation, ApplyOptions.Default, new RenameLabelOperation { Target = dry.SecondRef, Name = "x" }));

        StringAssert.Contains(failure.Message, "The dry run did not report what the real run reports.");
        StringAssert.Contains(failure.Message, "PSA3803");
    }

    [TestMethod]
    public void Assertions_DryRunEqualityNeedsTwoDecks()
    {
        using var deck = LabelDeck.Create();

        _ = Assert.Throws<ArgumentException>(() => s_kit.DryRunEqualsRealRun(deck.Presentation, deck.Presentation, ApplyOptions.Default));
    }

    // ------------------------------------------------------------------ the snapshot

    [TestMethod]
    public void Snapshot_ACustomFunctionReplacesTheStateDump()
    {
        using var deck = LabelDeck.Create();
        int calls = 0;
        OperationTestKit kit = s_kit.WithSnapshot(
            presentation =>
            {
                calls++;
                return string.Join(",", presentation.Slides[0].Shapes.Shapes.Select(static shape => shape.Name));
            });

        _ = kit.Validate(deck.Presentation, new RenameLabelOperation { Target = deck.FirstRef, Name = "x" }).Applied().ModelUnchanged();
        OperationOutcome real = kit.Apply(deck.Presentation, new RenameLabelOperation { Target = deck.FirstRef, Name = "x" });

        Assert.IsGreaterThanOrEqualTo(4, calls, "Each batch takes one snapshot before and one on each check of the model.");
        _ = real.Applied().ModelChanged();
    }

    [TestMethod]
    public void Snapshot_ACustomFunctionThatReportsADifference_FailsTheCheck()
    {
        using var deck = LabelDeck.Create();
        int counter = 0;
        OperationTestKit kit = s_kit.WithSnapshot(_ => (counter++).ToString(CultureInfo.InvariantCulture));

        OperationOutcome outcome = kit.Apply(deck.Presentation, new ApplyOptions(DryRun: true), new RenameLabelOperation { Target = deck.FirstRef, Name = "x" });

        _ = Assert.Throws<AssertFailedException>(() => outcome.ModelUnchanged());
    }

    [TestMethod]
    public void StateDump_SeesEveryKindOfChange()
    {
        using var deck = LabelDeck.Create();
        var dump = new DeckStateDump();
        string before = dump.Dump(deck.Presentation);

        deck.First.Name = "Changed";
        string afterRename = dump.Dump(deck.Presentation);
        deck.Slide.Shapes.Shapes.Move(0, 1);
        string afterMove = dump.Dump(deck.Presentation);
        _ = deck.Slide.Shapes.Shapes.Remove(deck.Second);
        string afterRemove = dump.Dump(deck.Presentation);

        Assert.AreNotEqual(before, afterRename);
        Assert.AreNotEqual(afterRename, afterMove);
        Assert.AreNotEqual(afterMove, afterRemove);
        Assert.AreEqual(afterRemove, dump.Dump(deck.Presentation), "Dumping twice gives the same text.");
        _ = Assert.Throws<AssertFailedException>(() => DeckStateDump.AssertSame(before, afterRename));
        DeckStateDump.AssertSame(before, before);
    }

    // ------------------------------------------------------------------ the module itself

    [TestMethod]
    public void Module_RegistersEveryOperationOnceWithItsFlags()
    {
        OperationRegistry registry = s_kit.Engine.Registry;

        Assert.AreEqual(OperationFlags.Destructive, registry.GetDescriptor(new DeleteLabelOperation()).Flags);
        Assert.AreEqual(OperationFlags.Idempotent, registry.GetDescriptor(new RenameLabelOperation()).Flags);
        Assert.AreEqual(5, registry.Count);
        _ = Assert.Throws<ArgumentNullException>(() => OperationTestKit.For(null!));
        _ = Assert.Throws<ArgumentNullException>(() => new OperationTestKit(null!));
    }
}
