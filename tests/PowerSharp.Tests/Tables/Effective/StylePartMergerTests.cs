// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Tables.Effective;

/// <summary>Each property comes from the highest region part that defines it (spec 13 section 6.3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-081")]
public sealed class StylePartMergerTests
{
    [TestMethod]
    public void EachProperty_ComesFromTheHighestPartThatDefinesIt()
    {
        using Presentation presentation = NewPresentation();
        TableStyle style = presentation.TableStyles.AddCustom("Merge");
        style[TableRegion.WholeTable] = Part(OnOffStyle.Off, OnOffStyle.On);
        style[TableRegion.FirstColumn] = Part(OnOffStyle.On, OnOffStyle.Default);
        style[TableRegion.FirstRow] = Part(OnOffStyle.Default, null);
        TableRegion[] regions = [TableRegion.WholeTable, TableRegion.FirstColumn, TableRegion.FirstRow];

        Assert.AreEqual((true, TableRegion.FirstColumn), StylePartMerger.FindFlag(style, regions, t => t.Bold));
        Assert.AreEqual((true, TableRegion.WholeTable), StylePartMerger.FindFlag(style, regions, t => t.Italic));
        Assert.IsNull(StylePartMerger.Find(style, regions, p => p.Cell));
        Assert.AreEqual(TableRegion.FirstRow, StylePartMerger.Find(style, regions, p => p.Text)!.Value.Region);
        Assert.IsNull(StylePartMerger.FindFlag(null, regions, t => t.Bold));
    }

    [TestMethod]
    public void Ranks_FollowTheOrderOfSection63()
    {
        TableRegion[] ordered =
        [
            TableRegion.WholeTable, TableRegion.Band1Vertical, TableRegion.Band1Horizontal, TableRegion.LastColumn, TableRegion.FirstColumn,
            TableRegion.LastRow, TableRegion.FirstRow, TableRegion.SouthEastCell, TableRegion.SouthWestCell, TableRegion.NorthEastCell, TableRegion.NorthWestCell,
        ];
        int[] ranks = [.. ordered.Select(StylePartMerger.Rank)];

        CollectionAssert.AreEqual(Enumerable.Range(1, 11).ToArray(), ranks);
        Assert.AreEqual(StylePartMerger.Rank(TableRegion.Band1Horizontal), StylePartMerger.Rank(TableRegion.Band2Horizontal));
    }

    private static TableStylePart Part(OnOffStyle? bold, OnOffStyle? italic)
    {
        return new TableStylePart(new TableCellTextStyle(bold, italic, null, null), null);
    }
}
