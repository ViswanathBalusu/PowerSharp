// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.Effective.TableStyleFixtures;

namespace PowerSharp.Tests.Tables.Effective;

/// <summary>The text level of the table style (FR-TBL-085, spec 13 section 6.5).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-085")]
public sealed class TableTextStyleProviderTests
{
    [TestMethod]
    public void HeaderRowOfMediumStyle2_IsBoldAndWhiteInTheMinorFont()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 2, 2, new TableOptions { FirstRow = true });

        // The text styles that PowerPoint writes for Medium Style 2: dk1 minor font, and a bold lt1 header.
        var black = ColorSpec.FromPreset(PresetColor.Black);
        var font = new ReferencedTableFontStyle(TableFontIndex.Minor, black);
        style[TableRegion.WholeTable] = Part(text: new TableCellTextStyle(null, null, font, ColorSpec.FromScheme(SchemeColor.Dark1)));
        style[TableRegion.FirstRow] = Part(text: new TableCellTextStyle(OnOffStyle.On, OnOffStyle.Default, font, ColorSpec.FromScheme(SchemeColor.Light1)));

        EffectiveTableTextStyle header = table.GetEffectiveCellFormat(0, 1).Text;
        EffectiveTableTextStyle body = table.GetEffectiveCellFormat(1, 1).Text;

        Assert.AreEqual(true, header.Bold.Value);
        Assert.IsNull(header.Italic.Value);
        Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Light1), header.Color.Value);
        Assert.AreEqual("+mn-lt", header.Latin.Value!.Typeface);
        Assert.AreEqual("+mn-ea", header.EastAsian.Value!.Typeface);
        Assert.AreEqual("+mn-cs", header.ComplexScript.Value!.Typeface);
        Assert.AreSame(style, header.Color.SourceNode);
        Assert.IsNull(body.Bold.Value);
        Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Dark1), body.Color.Value);
    }

    [TestMethod]
    public void FontReferenceColor_ExplicitTypeface_AndNoContribution()
    {
        using Presentation presentation = NewPresentation();
        (Table table, TableStyle style) = TableStyleFixtures.Add(presentation, 1, 1);
        Assert.IsNull(table.GetEffectiveCellFormat(0, 0).Text.Color.Value);

        var typefaces = new TypefaceTableFontStyle(new TextFont("Arial"), null, null);
        style[TableRegion.WholeTable] = Part(text: new TableCellTextStyle(OnOffStyle.Off, OnOffStyle.On, new ReferencedTableFontStyle(TableFontIndex.None, Color(9)), null));
        EffectiveTableTextStyle referenced = table.GetEffectiveCellFormat(0, 0).Text;
        style[TableRegion.WholeTable] = Part(text: new TableCellTextStyle(null, null, typefaces, null));
        EffectiveTableTextStyle explicitFont = table.GetEffectiveCellFormat(0, 0).Text;

        Assert.AreEqual(false, referenced.Bold.Value);
        Assert.AreEqual(true, referenced.Italic.Value);
        Assert.AreEqual(Color(9), referenced.Color.Value);
        Assert.IsNull(referenced.Latin.Value);
        Assert.AreEqual("Arial", explicitFont.Latin.Value!.Typeface);
        Assert.IsNull(explicitFont.EastAsian.Value);
        Assert.AreEqual(TableRegion.WholeTable, explicitFont.Latin.SourceRegion);
    }
}
