// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.OperationLog;

/// <summary>Replay of an operation log (T40.30.03, FR-ENH-262).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-262")]
public sealed class ReplayTests
{
    private static readonly Rect2D s_box = new(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(200), Length.FromPoints(50));

    [TestMethod]
    public void Replay_OnTheRecordedDeck_GivesTheSameFile()
    {
        byte[] start = Start();
        using Presentation recorded = Load(start);
        Record(recorded);
        string log = OperationLogJsonl.ToText(recorded.OperationLog);

        using Presentation deck = Load(start);
        ReplayResult result = deck.Replay(OperationLogJsonl.Parse(log));

        Assert.IsTrue(result.Succeeded);
        Assert.HasCount(3, result.Applied);
        Assert.AreEqual(recorded.Version, deck.Version);
        Assert.AreEqual((recorded.OperationLog[0].VersionBefore, deck.Version), (result.VersionBefore, result.VersionAfter));
        CollectionAssert.AreEqual(Save(recorded), Save(deck));

        // The replay is recorded with the actors of the log.
        Assert.AreEqual("agent:a,agent:b,", string.Join(',', deck.OperationLog.Select(static entry => entry.Actor)));
        Assert.AreEqual(string.Join('\n', recorded.OperationLog.Select(static entry => entry.OperationsJson)), string.Join('\n', deck.OperationLog.Select(static entry => entry.OperationsJson)));
    }

    [TestMethod]
    public void Replay_AtAnotherVersion_FailsWithPsa4001AndChangesNothing()
    {
        byte[] start = Start();
        using Presentation recorded = Load(start);
        Record(recorded);
        using Presentation deck = Load(start);
        SetText(deck, 0, "Changed", null);
        long version = deck.Version;

        ReplayResult result = deck.Replay(recorded.OperationLog);

        Assert.IsFalse(result.Succeeded);
        OpError error = Assert.ContainsSingle(result.Conflicts[0].Errors);
        Assert.AreEqual("PSA4001", error.Code);
        Assert.AreEqual(recorded.OperationLog[0].VersionBefore.ToString(System.Globalization.CultureInfo.InvariantCulture), error.Expected.Single());
        Assert.AreEqual(version.ToString(System.Globalization.CultureInfo.InvariantCulture), error.Found);
        Assert.AreEqual(2, result.RemainingCount);
        Assert.IsEmpty(result.Applied);
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    public void Replay_ALogWithAMissingEntry_FailsBeforeItAppliesAnything()
    {
        byte[] start = Start();
        using Presentation recorded = Load(start);
        Record(recorded);
        using Presentation deck = Load(start);
        long version = deck.Version;

        ReplayResult result = deck.Replay(recorded.OperationLog.Where(static entry => entry.Sequence != 2));

        Assert.AreEqual(3L, result.Conflicts.Single().Entry.Sequence);
        Assert.AreEqual("/log/1", result.Conflicts[0].Errors[0].JsonPointer);
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    public void Replay_WithRebase_AppliesWhatTheGuardsAllow()
    {
        byte[] start = Start();
        using Presentation recorded = Load(start);
        Record(recorded);
        using Presentation deck = Load(start);
        SetText(deck, 1, "Mine", null);

        ReplayResult result = deck.Replay(recorded.OperationLog, new ReplayOptions { AllowRebase = true });

        Assert.AreEqual("1,3", string.Join(',', result.Applied.Select(static item => item.Entry.Sequence)));
        ReplayConflict conflict = Assert.ContainsSingle(result.Conflicts);
        Assert.AreEqual(2L, conflict.Entry.Sequence);
        Assert.AreEqual("PSA3802", conflict.Errors[0].Code);
        Assert.AreEqual(0, result.RemainingCount);
        Assert.AreEqual("One A|Mine|Three C", Texts(deck));
    }

    [TestMethod]
    [DataRow("[{\"op\":\"noSuchOperation\"}]")]
    [DataRow("[],\"options\":{\"dryRun\":true}")]
    [DataRow("{}")]
    [DataRow("")]
    public void Replay_AnEntryThatIsNoBatch_IsAConflict(string operations)
    {
        using Presentation deck = Load(Start());
        long version = deck.Version;
        var entry = new OperationLogEntry(1, default, null, version, version + 1, operations);

        ReplayResult result = deck.Replay([entry]);

        Assert.IsNotEmpty(result.Conflicts.Single().Errors);
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    [Requirement("FR-ENH-405")]
    public void Replay_APathInALog_IsNotOpened()
    {
        using Presentation deck = Load(Start());
        string slide = ElementRef.Of(deck.Slides[0]).ToString();
        var entry = new OperationLogEntry(1, default, null, deck.Version, deck.Version + 1, "[{\"op\":\"addPicture\",\"target\":\"" + slide + "\",\"source\":{\"path\":\"/etc/hosts\"}}]");

        Assert.IsFalse(deck.Replay([entry]).Succeeded);
        Assert.IsEmpty(deck.OperationLog);
    }

    [TestMethod]
    public void Replay_TheLogOfTheSameDeck_IsReadOnce()
    {
        using Presentation deck = Load(Start());
        SetText(deck, 0, "Again", null);

        ReplayResult result = deck.Replay(deck.OperationLog, new ReplayOptions { AllowRebase = true });

        Assert.AreEqual(1, result.Applied.Count + result.Conflicts.Count);
    }

    [TestMethod]
    public void Replay_Cancelled_Throws()
    {
        using Presentation recorded = Load(Start());
        Record(recorded);

        _ = Assert.Throws<OperationCanceledException>(() => recorded.Replay(recorded.OperationLog, new ReplayOptions { AllowRebase = true }, new CancellationToken(true)));
    }

    private static void Record(Presentation deck)
    {
        SetText(deck, 0, "One A", "agent:a");
        SetText(deck, 1, "Two B", "agent:b");
        SetText(deck, 2, "Three C", null);
    }

    // The guard is the text that the deck has now.
    private static void SetText(Presentation deck, int index, string text, string? actor)
    {
        var shape = (AutoShape)deck.Slides[0].Shapes.Shapes[index];
        ApplyResult result = deck.Apply(
            [new SetTextOperation { Target = ElementRef.Of(shape).ToString(), Text = text, ExpectText = shape.TextBody!.Paragraphs[0].Text }],
            new ApplyOptions { Actor = actor });
        Assert.IsTrue(result.Succeeded, string.Join(" | ", result.Errors));
    }

    private static string Texts(Presentation deck)
    {
        return string.Join('|', deck.Slides[0].Shapes.Shapes.Cast<AutoShape>().Select(static shape => shape.TextBody!.Paragraphs[0].Text));
    }

    private static byte[] Start()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        slide.Shapes.Shapes.Clear();
        foreach (string text in new[] { "One", "Two", "Three" })
        {
            _ = slide.Shapes.Shapes.AddTextBox(s_box, text);
        }

        return Save(presentation);
    }

    private static Presentation Load(byte[] file)
    {
        return Presentation.Load(new MemoryStream(file), new LoadOptions { EnableOperationLog = true });
    }

    private static byte[] Save(Presentation presentation)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }
}
