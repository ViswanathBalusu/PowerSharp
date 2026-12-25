// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Tables;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Rendering.Tests.Tables;

[TestClass]
[TestProperty("Requirement", "FR-TBL-133")]
public sealed class TableFitServiceTests
{
    [TestMethod]
    public void A_save_with_the_service_writes_grown_rows_and_the_frame()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 100], [20, 60], frameWidth: 150);
        TableTestDeck.Write(table[0, 0], "a");
        TableTestDeck.Write(table[1, 0], "a");
        long version = deck.Presentation.Version;

        (Presentation saved, RecordingDiagnosticsSink sink) = Save(deck, RenderingLayoutServices.Create(deck.Fonts));

        using (saved)
        {
            Table read = saved.Slides[0].Shapes.Shapes.OfType<Table>().Single();
            CollectionAssert.AreEqual(new double[] { 31.2, 60 }, TableTestDeck.Points(read.Rows.Select(static row => row.Height)));
            CollectionAssert.AreEqual(new double[] { 200, 91.2 }, TableTestDeck.Points([read.Transform!.Extent!.Value.Width, read.Transform.Extent.Value.Height]));
            Assert.AreEqual(version, deck.Presentation.Version);
            Assert.DoesNotContain("PS1306", sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()));
        }
    }

    [TestMethod]
    public void A_save_without_the_service_keeps_the_heights_and_reports_once()
    {
        using var deck = new TableTestDeck();
        TableTestDeck.Write(deck.Add([100], [20])[0, 0], "a");
        TableTestDeck.Write(deck.Add([100], [25])[0, 0], "a");

        (Presentation saved, RecordingDiagnosticsSink sink) = Save(deck, LayoutServices.None);

        using (saved)
        {
            CollectionAssert.AreEqual(new double[] { 20, 25 }, TableTestDeck.Points(saved.Slides[0].Shapes.Shapes.OfType<Table>().Select(static table => table.Rows[0].Height)));
            Assert.AreEqual(1, sink.Diagnostics.Count(static diagnostic => diagnostic.Code.ToString() == "PS1306"));
        }
    }

    [TestMethod]
    public void A_table_that_was_not_edited_stays_as_it_was_read()
    {
        using var deck = new TableTestDeck();
        TableTestDeck.Write(deck.Add([100], [20])[0, 0], "a");
        (Presentation saved, _) = Save(deck, LayoutServices.None);
        using (saved)
        {
            ITableFitService service = RenderingLayoutServices.Create(deck.Fonts).TableFit!;
            Table table = saved.Slides[0].Shapes.Shapes.OfType<Table>().Single();

            Assert.AreEqual(new TableFitReport(0, 0), service.Apply(saved, AutofitRecompute.Dirty, CancellationToken.None));
            Assert.AreEqual(20, table.Rows[0].Height.ToPoints());

            table[0, 0].Format.MarginTop = Length.FromPoints(10);
            Assert.AreEqual(new TableFitReport(1, 1), service.Apply(saved, AutofitRecompute.Dirty, CancellationToken.None));
            Assert.AreEqual(new TableFitReport(0, 0), service.Apply(saved, AutofitRecompute.Dirty, CancellationToken.None));
            Assert.AreEqual(new TableFitReport(1, 0), service.Apply(saved, AutofitRecompute.Always, CancellationToken.None));
        }
    }

    [TestMethod]
    public void The_sizes_are_not_a_step_of_history()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100], [20]);
        TableTestDeck.Write(table[0, 0], "a");
        long version = deck.Presentation.Version;

        _ = RenderingLayoutServices.Create(deck.Fonts).TableFit!.Apply(deck.Presentation, AutofitRecompute.Dirty, CancellationToken.None);

        Assert.AreEqual(31.2, table.Rows[0].Height.ToPoints(), 0.01);
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-TBL-302")]
    public void The_service_honours_cancellation()
    {
        using var deck = new TableTestDeck();
        _ = deck.Add([100], [20]);

        Assert.ThrowsExactly<OperationCanceledException>(
            () => RenderingLayoutServices.Create(deck.Fonts).TableFit!.Apply(deck.Presentation, AutofitRecompute.Dirty, new CancellationToken(true)));
    }

    private static (Presentation Saved, RecordingDiagnosticsSink Sink) Save(TableTestDeck deck, LayoutServices services)
    {
        var sink = new RecordingDiagnosticsSink();
        using var stream = new MemoryStream();
        deck.Presentation.Save(stream, DocumentFormat.Pptx, new SaveOptions { Layout = services, Diagnostics = new DiagnosticsOptions { Sink = sink } });
        stream.Position = 0;
        return (Presentation.Load(stream), sink);
    }
}
