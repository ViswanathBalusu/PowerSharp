// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Tables;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.Tables.TableOps;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Agent.Operations.Tables;

/// <summary>The operation <c>addTable</c> (spec 13 section 12.3, FR-TBL-410).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-410")]
public sealed class AddTableOperationTests
{
    private static CellValueJson V(string text)
    {
        return new CellValueJson { Text = text };
    }

    private static (Presentation Deck, string Slide) Empty()
    {
        var deck = Presentation.Create();
        Touch(deck, null);
        return (deck, Ref(deck.Slides.Add(deck.Masters[0].Layouts[0])));
    }

    private static Table Add(Presentation deck, AddTableOperation operation)
    {
        PowerSharp.Agent.TestKit.OperationOutcome outcome = Kit.Apply(deck, operation).Applied();
        Table table = deck.Slides[0].Shapes.Shapes.OfType<Table>().Last();
        Assert.AreEqual(Ref(table), outcome.Result.Operations[0].Created.Single().ToString());
        AssertInvariants(table);
        return table;
    }

    [TestMethod]
    public void HeadersAndData_FillTheTable()
    {
        (Presentation deck, string slide) = Empty();

        Table table = Add(deck, new AddTableOperation
        {
            Parent = slide,
            Headers = [V("Region"), V("Sales")],
            Data = [[V("North"), V("120")], [V("South"), null, new CellValueJson { Format = new CellFormatSpecJson { AnchorCenter = true } }]],
            Style = "light style 2 - accent 1",
            Name = "Sales",
            AltText = "Sales by region",
        });

        Assert.AreEqual("3x3", $"{table.Rows.Count}x{table.Columns.Count}");
        Assert.AreEqual("Region|Sales||North|120||South||", string.Join('|', table.Rows.SelectMany(static row => row.Cells).Select(CellText)));
        Assert.IsTrue(table[2, 2].Format.AnchorCenter);
        Assert.AreEqual(new BuiltInTableStyleReference(BuiltInTableStyle.LightStyle2Accent1), table.Style);
        Assert.IsTrue(table.Options is { FirstRow: true, BandedRows: true, LastRow: false });
        Assert.AreEqual("Sales", table.Name);
        Assert.AreEqual("Sales by region", table.AltText);
        deck.Dispose();
    }

    [TestMethod]
    public void Counts_BoundsAndWidths()
    {
        (Presentation deck, string slide) = Empty();

        Table table = Add(deck, new AddTableOperation
        {
            Parent = slide,
            Rows = 2,
            Columns = 2,
            Bounds = new TableBoundsJson { X = LengthJson.FromEmu(100), Y = LengthJson.FromEmu(200), Width = LengthJson.FromEmu(4_000_000) },
            ColumnWidths = [LengthJson.FromPercent(Ratio.FromPercent(25)), LengthJson.FromPercent(Ratio.FromPercent(75))],
            Style = "none",
            Options = new TableOptionsJson { FirstRow = false, RightToLeft = true },
        });

        CollectionAssert.AreEqual(new long[] { 1_000_000, 3_000_000 }, table.Columns.Select(static column => column.Width.Emu).ToArray());
        CollectionAssert.AreEqual(new long[] { 370_840, 370_840 }, table.Rows.Select(static row => row.Height.Emu).ToArray());
        Assert.AreEqual("100,200", $"{table.Transform!.Offset!.Value.X.Emu},{table.Transform.Offset.Value.Y.Emu}");
        Assert.IsInstanceOfType<NoTableStyle>(table.Style);
        Assert.IsTrue(table.Options is { FirstRow: false, BandedRows: true, RightToLeft: true });
        deck.Dispose();
    }

    [TestMethod]
    public void DataWithoutHeaders_HasNoHeaderRow()
    {
        (Presentation deck, string slide) = Empty();

        Assert.IsFalse(Add(deck, new AddTableOperation { Parent = slide, Data = [[V("a")]] }).Options.FirstRow);
        deck.Dispose();
    }

    [TestMethod]
    public void OneUndoStep_AndDryRunIsTheRealRun()
    {
        (Presentation dry, string slide) = Empty();
        (Presentation deck, _) = Empty();
        var operation = new AddTableOperation { Parent = slide, Headers = [V("a")], Data = [[V("b")]] };
        _ = Kit.DryRunEqualsRealRun(dry, deck, ApplyOptions.Default, operation);
        dry.Dispose();
        deck.Dispose();

        (deck, slide) = Empty();
        _ = deck.EnableHistory(PowerSharp.AgentInterface.History.HistoryOptions.Default);
        int before = deck.Slides[0].Shapes.Shapes.Count;
        _ = Add(deck, operation);
        Assert.IsNotNull(deck.History!.Undo());
        Assert.HasCount(before, deck.Slides[0].Shapes.Shapes);
        Assert.IsNotNull(deck.History.Redo());
        Assert.AreEqual("a", CellText(deck.Slides[0].Shapes.Shapes.OfType<Table>().Single()[0, 0]));
        deck.Dispose();
    }

    [TestMethod]
    public void Json_AliasOfTheNewTable_WorksInTheSameBatch()
    {
        (Presentation deck, string slide) = Empty();

        _ = Kit.ApplyJson(deck, "{ \"ops\": [ { \"op\": \"addTable\", \"as\": \"t\", \"parent\": \"" + slide + """
            ", "headers": [ "A", "B" ], "data": [ [ "1", { "text": "2", "format": { "fill": "accent2" } } ] ] },
              { "op": "setTableStyle", "target": "$t", "style": "Dark Style 1" } ] }
            """).Applied();

        Table table = deck.Slides[0].Shapes.Shapes.OfType<Table>().Single();
        Assert.IsInstanceOfType<SolidFill>(table[1, 1].Format.Fill);
        Assert.AreEqual(new BuiltInTableStyleReference(BuiltInTableStyle.DarkStyle1), table.Style);
        deck.Dispose();
    }

    [TestMethod]
    public void Wrong_IsReported()
    {
        (Presentation deck, string slide) = Empty();
        var data = new AddTableOperation { Parent = slide, Data = [[V("a"), V("b")]] };

        _ = Fails(deck, new AddTableOperation { Parent = slide }, "PSA3805");
        _ = Fails(deck, data with { Rows = 1, Columns = 2 }, "PSA3805");
        _ = Fails(deck, new AddTableOperation { Parent = slide, Rows = 2 }, "PSA3805");
        _ = Fails(deck, new AddTableOperation { Parent = slide, Rows = 0, Columns = 1 }, "PSA3806");
        _ = Fails(deck, new AddTableOperation { Parent = slide, Data = [[]] }, "PSA3806");
        _ = Fails(deck, new AddTableOperation { Parent = slide, Rows = 1_000_000, Columns = 1_000 }, "PSA1309");
        _ = Fails(deck, data with { ColumnWidths = [LengthJson.FromEmu(100)] }, "PSA3806");
        _ = Fails(deck, data with { ColumnWidths = [LengthJson.FromEmu(100), LengthJson.FromEmu(0)] }, "PSA1310");
        _ = Fails(deck, data with { Fit = TableFitMode.Columns }, "PSA1311");
        OpError unknown = Fails(deck, data with { Style = "Medium Style 2 - Acent 1" }, "PSA1305");
        CollectionAssert.Contains(unknown.Expected.ToArray(), "Medium Style 2 - Accent 1");
        _ = Fails(deck, data with { Style = Guid.NewGuid().ToString("B") }, "PSA1305");
        deck.Dispose();
    }
}
