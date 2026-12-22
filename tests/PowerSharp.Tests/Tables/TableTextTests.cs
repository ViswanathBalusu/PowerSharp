// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>Cell text helpers and bulk formatting (FR-TBL-047, FR-TBL-101, FR-TBL-108).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-047")]
[Requirement("FR-TBL-101")]
[Requirement("FR-TBL-108")]
public sealed class TableTextTests
{
    [TestMethod]
    public void SetText_KeepsTheFormattingOfTheFirstRunAndParagraph()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 1, 2);
        Paragraph paragraph = table[0, 0].TextBody!.Paragraphs[0];
        paragraph.Properties.Alignment = TextAlignment.Center;
        paragraph.Runs.First().Properties.Bold = true;
        _ = table[0, 0].TextBody!.AddParagraph("old");

        AssertOneStep(presentation, table, () => table.SetText(0, 0, "one\ntwo"));

        Assert.AreEqual("one|two", CellText(table[0, 0]));
        foreach (Paragraph written in table[0, 0].TextBody!.Paragraphs)
        {
            Assert.AreEqual(TextAlignment.Center, written.Properties.Alignment);
            Assert.AreEqual(true, written.Runs.Single().Properties.Bold);
        }

        table.SetText(0, 0, string.Empty);
        Assert.AreEqual(string.Empty, CellText(table[0, 0]));
        Assert.HasCount(1, table[0, 0].TextBody!.Paragraphs);
    }

    [TestMethod]
    public void SetText_OnACoveredCell_WritesTheOrigin()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 1, 2);
        Merge(table, 0, 0, 1, 2);

        table.SetText(0, 1, "wide");

        Assert.AreEqual("wide", CellText(table[0, 0]));
        Assert.AreEqual("0,1", CellText(table[0, 1]));
    }

    [TestMethod]
    public void ApplyTextFormat_SetsDeclaredMembersOnTheRangeOnly()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 2, 3);
        table[0, 1].TextBody!.Paragraphs[0].Runs.First().Properties.Italic = true;
        var run = new RunProperties { Size = Length.FromPoints(24), Bold = true };
        var paragraph = new ParagraphProperties { Alignment = TextAlignment.Right };
        var body = new TextBodyProperties { Anchor = TextAnchor.Center };

        AssertOneStep(presentation, table, () => table.ApplyTextFormat(new TableRange(0, 1, 2, 2), run, paragraph, body));

        foreach ((int r, int c) in new[] { (0, 1), (0, 2), (1, 1), (1, 2) })
        {
            TextBody text = table[r, c].TextBody!;
            Assert.AreEqual(true, text.Paragraphs[0].Runs.Single().Properties.Bold);
            Assert.AreEqual(Length.FromPoints(24), text.Paragraphs[0].EndProperties.Size);
            Assert.AreEqual(TextAlignment.Right, text.Paragraphs[0].Properties.Alignment);
            Assert.AreEqual(TextAnchor.Center, text.Properties.Anchor);
        }

        Assert.AreEqual(true, table[0, 1].TextBody!.Paragraphs[0].Runs.Single().Properties.Italic);
        Assert.IsNull(table[0, 0].TextBody!.Paragraphs[0].Runs.Single().Properties.Bold);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.ApplyTextFormat(new TableRange(1, 1, 2, 1), run));
    }

    [TestMethod]
    public void Transparency_IsAnAlphaTransformOnDeclaredFillColors()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 1, 3);
        var red = ColorSpec.FromSrgb(0xFF, 0x00, 0x00);
        table[0, 0].Format.Fill = Fill.Solid(red);
        table[0, 1].Format.Fill = Fill.None;
        table.Background = Fill.Solid(red);

        AssertOneStep(presentation, table, () => table.SetFillTransparency(new TableRange(0, 0, 1, 3), new Ratio(Ratio.UnitsPerWhole / 4)));

        Assert.AreEqual(Fill.Solid(red.WithAlpha(new Ratio(Ratio.UnitsPerWhole * 3 / 4))), table[0, 0].Format.Fill);
        Assert.AreEqual(Fill.None, table[0, 1].Format.Fill);
        Assert.IsNull(table[0, 2].Format.Fill);
        table.SetBackgroundTransparency(new Ratio(Ratio.UnitsPerWhole));
        Assert.AreEqual(Fill.Solid(red.WithAlpha(new Ratio(0))), table.Background);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.SetBackgroundTransparency(new Ratio(Ratio.UnitsPerWhole + 1)));
    }
}
