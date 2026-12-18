// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.History;

/// <summary>
/// Tests of the memory bound of the history (T38.06.05, FR-AIX-152): when the change sets take more than <see cref="HistoryOptions.MaxBytes"/>,
/// the oldest are discarded until the rest fit, and the <c>PS3801</c> diagnostic says how many went.
/// </summary>
/// <remarks>
/// <para>
/// The sizes are those of the formula of <see cref="ChangeSet.SizeBytes"/>, worked out by hand: a set takes 96 bytes, and 22 plus 2 bytes for
/// each character of its label when it has one, so the sets of the budget rule take 96, 120 ("x") and 122 ("ab") bytes. Renaming a shape that is
/// called "Title" takes 216 bytes, and one that is called "Name01" takes 218 (<see cref="ChangeSetTests"/>).
/// </para>
/// <para>
/// The deck is built before history is turned on, so that the setup is not part of the history, as when a loaded deck is edited.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-152")]
public sealed class HistoryBudgetTests
{
    private static readonly OperationEngine s_engine = new(new OperationRegistryBuilder().Add(new EngineTestModule()).Build());

    // ---- The rule ----

    [TestMethod]
    [DataRow(338L, 0, 338L)]
    [DataRow(1_000L, 0, 338L)]
    [DataRow(337L, 1, 242L)]
    [DataRow(242L, 1, 242L)]
    [DataRow(241L, 2, 122L)]
    [DataRow(122L, 2, 122L)]
    [DataRow(121L, 3, 0L)]
    [DataRow(1L, 3, 0L)]
    public void CountEvictions_DiscardsTheOldestSets_UntilTheRestFit(long maxBytes, int expectedCount, long expectedRemaining)
    {
        using Presentation presentation = NewPresentation();
        IReadOnlyList<ChangeSet> sets = [NewSet(presentation, null), NewSet(presentation, "x"), NewSet(presentation, "ab")];
        Assert.AreEqual(338L, sets.Sum(static set => set.SizeBytes), "96 + 120 + 122.");

        int count = HistoryBudget.CountEvictions(sets, 338, maxBytes, out long remaining);

        Assert.AreEqual(expectedCount, count);
        Assert.AreEqual(expectedRemaining, remaining);
    }

    [TestMethod]
    public void CountEvictions_OfNoSets_IsZero()
    {
        int count = HistoryBudget.CountEvictions([], 0, 1, out long remaining);

        Assert.AreEqual(0, count);
        Assert.AreEqual(0L, remaining);
    }

    // ---- Eviction and its diagnostic ----

    [TestMethod]
    public void Exceeding_MaxBytes_DiscardsTheOldestSet_AndReportsIt()
    {
        // Renames of 216, 218, 218, 218 and 218 bytes; 4 of them take 870 and the bound of 654 holds the three newest.
        using var deck = Deck.Create(maxBytes: 654);
        CollectingDiagnosticsSink sink = deck.CollectDiagnostics();

        for (int i = 1; i <= 3; i++)
        {
            deck.Rename(i);
        }

        Assert.IsEmpty(sink.Diagnostics, "652 bytes fit the bound of 654.");

        deck.Rename(4);

        Diagnostic first = Assert.ContainsSingle(sink.Diagnostics);
        Assert.AreEqual("PS3801", first.Code.ToString());
        Assert.AreEqual(DiagnosticSeverity.Warning, first.Severity);
        Assert.AreEqual(
            "1 of the oldest change sets, up to change set 1, were discarded because the history exceeded HistoryOptions.MaxBytes of 654 bytes; they can no longer be undone.",
            first.Message);
        var arguments = first.Arguments.ToDictionary(static pair => pair.Key, static pair => pair.Value);
        Assert.HasCount(3, arguments);
        Assert.AreEqual("1", arguments["count"]);
        Assert.AreEqual("1", arguments["lastId"]);
        Assert.AreEqual("654", arguments["maxBytes"]);

        deck.Rename(5);

        Assert.HasCount(2, sink.Diagnostics, "Each discarding is reported, also when it discards as many sets as the one before.");
        Assert.AreEqual(
            "1 of the oldest change sets, up to change set 2, were discarded because the history exceeded HistoryOptions.MaxBytes of 654 bytes; they can no longer be undone.",
            sink.Diagnostics[1].Message);
        CollectionAssert.AreEqual(new long[] { 3, 4, 5 }, deck.History.ChangeSets.Select(static set => set.Id).ToArray());
        Assert.AreEqual(654L, deck.History.UsedBytes);
        Assert.AreEqual(2L, deck.History.EvictedCount);
    }

    [TestMethod]
    public void Exceeding_MaxBytes_WithSeveralSetsToDiscard_IsOneDiagnosticWithTheCount()
    {
        // The batch takes the first set; the scope joins five renames into one set larger than the bound, so both go at once.
        using var deck = Deck.Create(maxBytes: 600);
        CollectingDiagnosticsSink sink = deck.CollectDiagnostics();
        _ = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }]);
        Assert.IsEmpty(sink.Diagnostics);

        using (deck.History.BeginChangeSet())
        {
            for (int i = 0; i < 5; i++)
            {
                deck.Rename(i);
            }
        }

        Diagnostic only = Assert.ContainsSingle(sink.Diagnostics);
        Assert.AreEqual(
            "2 of the oldest change sets, up to change set 2, were discarded because the history exceeded HistoryOptions.MaxBytes of 600 bytes; they can no longer be undone.",
            only.Message);
        Assert.IsEmpty(deck.History.ChangeSets);
        Assert.AreEqual(2L, deck.History.EvictedCount);
    }

    [TestMethod]
    public void Exceeding_MaxBytes_WithASingleSetAboveTheBound_DiscardsItAtOnce_AndReportsIt()
    {
        using var deck = Deck.Create(maxBytes: 100);
        CollectingDiagnosticsSink sink = deck.CollectDiagnostics();

        deck.Rename(1);

        Diagnostic only = Assert.ContainsSingle(sink.Diagnostics);
        StringAssert.StartsWith(only.Message, "1 of the oldest change sets, up to change set 1,");
        Assert.IsEmpty(deck.History.ChangeSets);
        Assert.AreEqual(0L, deck.History.UsedBytes);
        Assert.AreEqual("Name01", deck.Title.Name, "Discarding history does not touch the presentation.");
    }

    [TestMethod]
    public void WithinMaxBytes_NothingIsDiscarded_AndNothingIsReported()
    {
        using var deck = Deck.Create(maxBytes: 652);
        CollectingDiagnosticsSink sink = deck.CollectDiagnostics();

        for (int i = 1; i <= 3; i++)
        {
            deck.Rename(i);
        }

        Assert.IsEmpty(sink.Diagnostics);
        Assert.HasCount(3, deck.History.ChangeSets);
        Assert.AreEqual(652L, deck.History.UsedBytes, "The sum of the sizes may be exactly the bound.");
        Assert.AreEqual(0L, deck.History.EvictedCount);
    }

    [TestMethod]
    public void Exceeding_MaxBytes_WithoutAReporter_StillDiscards()
    {
        using var deck = Deck.Create(maxBytes: 654);
        Assert.IsNull(deck.Presentation.EditDiagnostics);

        for (int i = 1; i <= 5; i++)
        {
            deck.Rename(i);
        }

        CollectionAssert.AreEqual(new long[] { 3, 4, 5 }, deck.History.ChangeSets.Select(static set => set.Id).ToArray());
        Assert.AreEqual(2L, deck.History.EvictedCount);
    }

    [TestMethod]
    public void Exceeding_MaxBytes_WithASinkThatTakesOnlyErrors_ReportsNothing()
    {
        using var deck = Deck.Create(maxBytes: 654);
        CollectingDiagnosticsSink sink = new();
        deck.Presentation.EditDiagnostics = new DiagnosticsReporter(sink, minimumSeverity: DiagnosticSeverity.Error);

        for (int i = 1; i <= 5; i++)
        {
            deck.Rename(i);
        }

        Assert.IsEmpty(sink.Diagnostics, "PS3801 is a warning.");
        Assert.AreEqual(2L, deck.History.EvictedCount);
    }

    // ---- Undone sets ----

    [TestMethod]
    public void UndoneSets_CountTowardTheBound_UntilANewSetEndsThem_WithoutDiscardingAnything()
    {
        using var deck = Deck.Create(maxBytes: 654);
        CollectingDiagnosticsSink sink = deck.CollectDiagnostics();
        for (int i = 1; i <= 3; i++)
        {
            deck.Rename(i);
        }

        _ = deck.History.Undo();
        _ = deck.History.Undo();

        Assert.AreEqual(652L, deck.History.UsedBytes, "Undone sets are still held, so that they can be redone.");

        deck.Rename(4);

        Assert.AreEqual(434L, deck.History.UsedBytes, "216 for the first rename and 218 for the new one; the two undone sets are gone.");
        Assert.AreEqual(0L, deck.History.EvictedCount);
        Assert.IsEmpty(sink.Diagnostics, "Ending the undone sets is not discarding for the bound.");
        CollectionAssert.AreEqual(new long[] { 1, 4 }, deck.History.ChangeSets.Select(static set => set.Id).ToArray());
    }

    private static ChangeSet NewSet(Presentation presentation, string? label)
    {
        return new ChangeSet(presentation, ChangeSetSource.Scope, label, 0, 1, [], isReversible: true);
    }

    /// <summary>A presentation with one slide and a text shape named "Title", and history turned on after the setup.</summary>
    private sealed class Deck : IDisposable
    {
        private Deck(Presentation presentation, Slide slide, TextShape title, PresentationHistory history)
        {
            Presentation = presentation;
            Slide = slide;
            Title = title;
            History = history;
        }

        public Presentation Presentation { get; }

        public Slide Slide { get; }

        public TextShape Title { get; }

        public PresentationHistory History { get; }

        public string SlideRef => "slide:" + Id(Slide.Id);

        public string TitleRef => SlideRef + "/shape:" + Id(Title.Id);

        public static Deck Create(long maxBytes = HistoryOptions.DefaultMaxBytes)
        {
            Presentation presentation = NewPresentation();
            Slide slide = AddSlide(presentation);
            TextShape title = AddTextShape(slide, "Title");

            // Removing a shape reads the comment collection, which is created on first read; create it before history starts.
            _ = slide.Comments;
            PresentationHistory history = presentation.EnableHistory(new HistoryOptions { MaxBytes = maxBytes });
            return new Deck(presentation, slide, title, history);
        }

        /// <summary>Renames the title to "Name" and the two-digit number: one change set.</summary>
        public void Rename(int number)
        {
            Title.Name = "Name" + number.ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>Routes the diagnostics of the edits of the presentation to a collecting sink.</summary>
        public CollectingDiagnosticsSink CollectDiagnostics()
        {
            CollectingDiagnosticsSink sink = new();
            Presentation.EditDiagnostics = new DiagnosticsReporter(sink);
            return sink;
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }
    }
}
