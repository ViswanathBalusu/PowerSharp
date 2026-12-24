// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.AgentInterface;

/// <summary>The tool <c>exportOperationLog</c> and the operation <c>replayOperationLog</c> (T40.30.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-900")]
[Requirement("FR-ENH-905")]
[Requirement("FR-ENH-262")]
public sealed class OperationLogToolTests
{
    private static readonly Rect2D s_box = new(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(200), Length.FromPoints(50));

    [TestMethod]
    public void Export_GivesTheEntriesOfTheRange()
    {
        using Presentation deck = Load(Start());
        Record(deck);

        ExportOperationLogResult all = ExportOperationLogTool.Run(deck);
        ExportOperationLogResult middle = ExportOperationLogTool.Run(deck, deck.OperationLog[1].VersionBefore, deck.OperationLog[1].VersionAfter);
        ExportOperationLogResult none = ExportOperationLogTool.Run(deck, deck.Version);

        Assert.AreEqual(OperationLogJsonl.ToText(deck.OperationLog), all.Log);
        Assert.AreEqual(3, all.EntryCount);
        Assert.AreEqual(2L, Assert.ContainsSingle(OperationLogJsonl.Parse(middle.Log!)).Sequence);
        Assert.AreEqual((string.Empty, 0, (string?)null), (none.Log, none.EntryCount, none.ErrorCode));
    }

    [TestMethod]
    [DataRow(-1L, null, "/range/from")]
    [DataRow(null, -1L, "/range/to")]
    [DataRow(5L, 4L, "/range/to")]
    public void Export_ARangeThatIsNone_IsAnError(long? from, long? to, string place)
    {
        using Presentation deck = Load(Start());

        ExportOperationLogResult result = ExportOperationLogTool.Run(deck, from, to);

        Assert.AreEqual("PSA3805|" + place, result.ErrorCode + "|" + result.JsonPointer);
        Assert.IsNull(result.Log);
    }

    [TestMethod]
    public void Export_ADeckWithoutALog_IsAnErrorAndNotAnEmptyLog()
    {
        using var deck = Presentation.Create();

        ExportOperationLogResult result = ExportOperationLogTool.Run(deck);

        Assert.AreEqual("PSA3805", result.ErrorCode);
        Assert.IsNull(result.Log);
    }

    [TestMethod]
    public void Replay_OfAnExport_GivesTheSameDeckInOneVersion()
    {
        byte[] start = Start();
        using Presentation recorded = Load(start);
        Record(recorded);
        using Presentation deck = Load(start);
        long version = deck.Version;

        ApplyResult result = Replay(deck, ExportOperationLogTool.Run(recorded).Log!);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join(" | ", result.Errors));
        Assert.AreEqual("One A|Two B|Three C", Texts(deck));
        Assert.AreEqual((version, deck.Version), (result.VersionBefore, result.VersionAfter));
        Assert.HasCount(1, deck.OperationLog);
        Assert.HasCount(3, result.Operations[0].Changed);
        Assert.AreEqual("""{"entries":3,"applied":3,"conflicts":[]}""", result.Operations[0].Data!.Value.GetRawText());

        // What the replay logs is itself a log that replays.
        using Presentation again = Load(start);
        Assert.IsTrue(again.Replay(deck.OperationLog).Succeeded);
        Assert.AreEqual(Texts(deck), Texts(again));
    }

    [TestMethod]
    public void Replay_AtAnotherVersion_IsPsa4001AndChangesNothing()
    {
        byte[] start = Start();
        using Presentation recorded = Load(start);
        Record(recorded);
        using Presentation deck = Load(start);
        SetText(deck, 0, "Changed");
        long version = deck.Version;

        ApplyResult result = Replay(deck, ExportOperationLogTool.Run(recorded).Log!);

        OpError error = Assert.ContainsSingle(result.Errors);
        Assert.AreEqual("PSA4001|/ops/0/log/0", error.Code + "|" + error.JsonPointer);
        Assert.AreEqual(version.ToString(CultureInfo.InvariantCulture), error.Found);
        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual("Changed|Two|Three", Texts(deck));
    }

    [TestMethod]
    public void Replay_BehindAnotherOperation_NeedsARebase()
    {
        byte[] start = Start();
        using Presentation recorded = Load(start);
        Record(recorded);
        string log = ExportOperationLogTool.Run(recorded).Log!;
        using Presentation deck = Load(start);
        DeckOperation first = new SetTextOperation { Target = ElementRef.Of(deck.Slides[0].Shapes.Shapes[2]).ToString(), Text = "Mine" };

        ApplyResult refused = deck.Apply([first, new ReplayOperationLogOperation { Log = log }]);
        ApplyResult rebased = deck.Apply([first, new ReplayOperationLogOperation { Log = log, AllowRebase = true }]);

        Assert.AreEqual("PSA4001", refused.Errors.Single().Code);
        Assert.AreEqual(ApplyStatus.Applied, rebased.Status, string.Join(" | ", rebased.Errors));
        Assert.AreEqual("One A|Two B|Mine", Texts(deck));
        Assert.AreEqual("""{"entries":3,"applied":2,"conflicts":[3]}""", rebased.Operations[1].Data!.Value.GetRawText());
        OperationDiagnostic warning = Assert.ContainsSingle(rebased.Operations[1].Diagnostics);
        Assert.AreEqual("PSA3802", warning.Code);
        Assert.Contains("Entry 3 was not applied.", warning.Message);
    }

    [TestMethod]
    public void Replay_AnEntryThatFailsInTheMiddle_TakesTheOthersBack()
    {
        using Presentation deck = Load(Start());
        long version = deck.Version;
        string first = ElementRef.Of(deck.Slides[0].Shapes.Shapes[0]).ToString();
        string log = OperationLogJsonl.ToText(
        [
            new OperationLogEntry(1, default, null, version, version + 1, "[{\"op\":\"setText\",\"target\":\"" + first + "\",\"text\":\"Gone\"}]"),
            new OperationLogEntry(2, default, null, version + 1, version + 2, "[{\"op\":\"setText\",\"target\":\"" + first + "\",\"text\":\"x\",\"expectText\":\"One\"}]"),
        ]);

        ApplyResult result = Replay(deck, log);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("PSA3802", result.Errors[0].Code);
        Assert.StartsWith("/ops/0/log/1/", result.Errors[0].JsonPointer);
        Assert.AreEqual("One|Two|Three", Texts(deck));
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    public void Replay_DryRun_SaysWhatItWouldDoAndChangesNothing()
    {
        byte[] start = Start();
        using Presentation recorded = Load(start);
        Record(recorded);
        using Presentation deck = Load(start);
        long version = deck.Version;

        ApplyResult result = deck.Apply([new ReplayOperationLogOperation { Log = ExportOperationLogTool.Run(recorded).Log! }], new ApplyOptions(DryRun: true));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join(" | ", result.Errors));
        Assert.HasCount(3, result.Operations[0].Changed);
        Assert.AreEqual("One|Two|Three", Texts(deck));
        Assert.AreEqual(version, deck.Version);
        Assert.IsEmpty(deck.OperationLog);
    }

    [TestMethod]
    [DataRow("not json")]
    [DataRow("{}")]
    [DataRow("\n")]
    [DataRow("""{"sequence":1}""")]
    public void Replay_ATextThatIsNoLog_IsPsa3805(string log)
    {
        using Presentation deck = Load(Start());
        long version = deck.Version;

        OpError error = Assert.ContainsSingle(Replay(deck, log).Errors);

        Assert.AreEqual("PSA3805|/ops/0/log", error.Code + "|" + error.JsonPointer);
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    [Requirement("FR-ENH-405")]
    public void Replay_APathInALog_IsNotOpened()
    {
        using Presentation deck = Load(Start());
        string slide = ElementRef.Of(deck.Slides[0]).ToString();
        string log = OperationLogJsonl.ToText([new OperationLogEntry(1, default, null, deck.Version, deck.Version + 1, "[{\"op\":\"addPicture\",\"target\":\"" + slide + "\",\"source\":{\"path\":\"/etc/hosts\"}}]")]);

        ApplyResult result = Replay(deck, log);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("One|Two|Three", Texts(deck));
    }

    [TestMethod]
    public void Replay_IsDestructive_AndHasItsSchema()
    {
        Assert.IsTrue(OperationRegistry.Core.TryGetDescriptor("replayOperationLog", out OperationDescriptor? descriptor));
        Assert.AreEqual(OperationFlags.Destructive, descriptor.Flags);
        Assert.IsTrue(AgentSchemas.TryGetText("operations/replayOperationLog", out _));
    }

    private static ApplyResult Replay(Presentation deck, string log)
    {
        return deck.Apply([new ReplayOperationLogOperation { Log = log }]);
    }

    private static void Record(Presentation deck)
    {
        SetText(deck, 0, "One A");
        SetText(deck, 1, "Two B");
        SetText(deck, 2, "Three C");
    }

    // The guard is the text that the deck has now.
    private static void SetText(Presentation deck, int index, string text)
    {
        var shape = (AutoShape)deck.Slides[0].Shapes.Shapes[index];
        ApplyResult result = deck.Apply([new SetTextOperation { Target = ElementRef.Of(shape).ToString(), Text = text, ExpectText = shape.TextBody!.Paragraphs[0].Text }]);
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

        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    private static Presentation Load(byte[] file)
    {
        return Presentation.Load(new MemoryStream(file), new LoadOptions { EnableOperationLog = true });
    }
}
