// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.RichText.Effective;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.Effective.TableStyleFixtures;

namespace PowerSharp.Tests.Tables.Effective;

/// <summary>The hook of the run chain for the table style (FR-TBL-085, FR-TXT-137).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-085")]
public sealed class TableCellTextLevelTests
{
    [TestMethod]
    public void Cell_GivesTheLevelOfItsRegions_OrNone()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 2, 1, new TableOptions { FirstRow = true });
        style[TableRegion.FirstRow] = Part(text: new TableCellTextStyle(OnOffStyle.On, null, null, Color(7)));

        TableTextLevel header = ((ITableTextLevelProvider)table[0, 0]).GetTableTextLevel()!;

        Assert.AreEqual(true, header.Bold);
        Assert.IsNull(header.Italic);
        Assert.AreEqual(Color(7), header.Color);
        Assert.AreSame(style, header.Source);
        Assert.IsNull(((ITableTextLevelProvider)table[1, 0]).GetTableTextLevel());
    }

    // Table cells take the other style of the master, below the table style.
    [TestMethod]
    public void RunInAStyledCell_TakesBoldAndColorOfTheStyle_UnlessItDeclaresThem()
    {
        var deck = new TextDeck();
        var table = new Table([new Length(100_000)], [new Length(100_000), new Length(100_000)]);
        deck.Slide.Shapes.Shapes.Add(table);
        TableStyle style = deck.Presentation.TableStyles.AddCustom("Probe");
        table.Style = new TableStyleIdReference(style.StyleId);
        table.Options = new TableOptions { FirstRow = true };
        style[TableRegion.FirstRow] = Part(text: new TableCellTextStyle(OnOffStyle.On, null, null, Color(7)));
        Run styled = table[0, 0].EnsureTextBody().Paragraphs[0].AppendRun("head");
        Run declared = table[0, 0].TextBody!.Paragraphs[0].AppendRun("own");
        declared.Properties.Bold = false;
        TextDeck.SetFill(declared.Properties, TextDeck.Solid("090909"));
        Run body = table[1, 0].EnsureTextBody().Paragraphs[0].AppendRun("body");

        Assert.IsTrue(styled.GetEffective().Bold);
        Assert.AreEqual(Fill.Solid(Color(7)), styled.GetEffective().Fill);
        Assert.IsFalse(declared.GetEffective().Bold);
        Assert.AreEqual(Fill.Solid(Color(9)), declared.GetEffective().Fill);
        Assert.IsFalse(body.GetEffective().Bold);
    }
}
