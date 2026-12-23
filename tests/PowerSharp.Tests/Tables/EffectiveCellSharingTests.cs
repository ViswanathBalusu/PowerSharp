// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;

namespace PowerSharp.Tests.Tables;

/// <summary>Unformatted cells share their effective format (FR-TBL-088); it is the one that each cell resolves for itself.</summary>
[TestClass]
public sealed class EffectiveCellSharingTests
{
    [TestMethod]
    [DataRow(BuiltInTableStyle.MediumStyle2Accent1)]
    [DataRow(BuiltInTableStyle.DarkStyle1)]
    [DataRow(BuiltInTableStyle.ThemedStyle1Accent1)]
    [DataRow(BuiltInTableStyle.LightStyle3Accent2)]
    public void SharedFormats_AreThoseThatEveryCellResolves(BuiltInTableStyle style)
    {
        using var presentation = Presentation.Create();
        Table shared = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddTable(6, 6, style);
        Table own = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddTable(6, 6, style);
        var options = new TableOptions { FirstRow = true, LastRow = true, FirstColumn = true, LastColumn = true, BandedRows = true, BandedColumns = true };
        shared.Options = options;
        own.Options = options;
        foreach (TableCell cell in own.Rows.SelectMany(static row => row.Cells))
        {
            // A declared value that equals the default keeps the cell out of the shared formats and changes nothing else.
            cell.Format.AnchorCenter = false;
        }

        for (int r = 0; r < 6; r++)
        {
            for (int c = 0; c < 6; c++)
            {
                Assert.AreEqual(Describe(own.GetEffectiveCellFormat(r, c)), Describe(shared.GetEffectiveCellFormat(r, c)), $"cell {r}, {c}");
            }
        }
    }

    private static string Describe(EffectiveCellFormat format)
    {
        return string.Join(
            '|',
            format.Fill.Value,
            format.BorderLeft.Value,
            format.BorderTop.Value,
            format.BorderRight.Value,
            format.BorderBottom.Value,
            format.BorderDiagonalDown.Value,
            format.BorderDiagonalUp.Value,
            format.Text.Bold.Value,
            format.Text.Color.Value,
            string.Join(',', format.Regions));
    }
}
