// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Tables.Effective;

/// <summary>Region classification (FR-TBL-080, FR-TBL-089): all 128 flag combinations on a 5 by 5 table, against band lists written out by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-080")]
[Requirement("FR-TBL-089")]
public sealed class RegionClassifierTests
{
    [TestMethod]
    public void AllFlagCombinations_On5By5()
    {
        for (int bits = 0; bits < 128; bits++)
        {
            var options = new TableOptions((bits & 1) != 0, (bits & 2) != 0, (bits & 4) != 0, (bits & 8) != 0, (bits & 16) != 0, (bits & 32) != 0, (bits & 64) != 0);
            (int[] rowOdd, int[] rowEven) = Bands(options.FirstRow, options.LastRow);
            (int[] columnOdd, int[] columnEven) = Bands(options.FirstColumn, options.LastColumn);
            for (int r = 0; r < 5; r++)
            {
                for (int c = 0; c < 5; c++)
                {
                    var expected = new List<TableRegion> { TableRegion.WholeTable };
                    if (options.BandedColumns && columnOdd.Contains(c))
                    {
                        expected.Add(TableRegion.Band1Vertical);
                    }

                    if (options.BandedColumns && columnEven.Contains(c))
                    {
                        expected.Add(TableRegion.Band2Vertical);
                    }

                    if (options.BandedRows && rowOdd.Contains(r))
                    {
                        expected.Add(TableRegion.Band1Horizontal);
                    }

                    if (options.BandedRows && rowEven.Contains(r))
                    {
                        expected.Add(TableRegion.Band2Horizontal);
                    }

                    bool top = options.FirstRow && r == 0;
                    bool bottom = options.LastRow && r == 4;
                    bool left = options.FirstColumn && c == 0;
                    bool right = options.LastColumn && c == 4;
                    (bool Applies, TableRegion Region)[] rest =
                    [
                        (right, TableRegion.LastColumn), (left, TableRegion.FirstColumn), (bottom, TableRegion.LastRow), (top, TableRegion.FirstRow),
                        (bottom && right, TableRegion.SouthEastCell), (bottom && left, TableRegion.SouthWestCell),
                        (top && right, TableRegion.NorthEastCell), (top && left, TableRegion.NorthWestCell),
                    ];
                    expected.AddRange(rest.Where(static item => item.Applies).Select(static item => item.Region));

                    CollectionAssert.AreEqual(expected, RegionClassifier.Classify(r, c, 5, 5, options).ToArray(), $"bits {bits}, cell {r},{c}");
                }
            }
        }
    }

    [TestMethod]
    public void MergedCells_ShareTheRegionsOfTheArea()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 3, 3);
        table.Options = new TableOptions(true, true, false, false, false, false, true);
        Merge(table, 0, 0, 2, 2);

        CollectionAssert.AreEqual(RegionClassifier.Classify(table, 0, 0).ToArray(), RegionClassifier.Classify(table, 1, 1).ToArray());
        CollectionAssert.Contains(RegionClassifier.Classify(table, 1, 1).ToArray(), TableRegion.NorthWestCell);
        CollectionAssert.AreEqual(new[] { TableRegion.WholeTable }, RegionClassifier.Classify(table, 2, 2).ToArray());
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RegionClassifier.Classify(table, 3, 0));
    }

    // As PowerPoint 16.0 applies them to merge areas.
    [TestMethod]
    public void MergeArea_HasEveryFirstAndLastRegionItReaches_AndTheBandsOfItsOrigin()
    {
        var options = new TableOptions(true, true, true, true, true, true, false);

        // From (1, 1) to the last row and column of a 5 by 5 table: the last row, the last column and their corner, the bands of (1, 1).
        CollectionAssert.AreEqual(
            new[]
            {
                TableRegion.WholeTable, TableRegion.Band1Vertical, TableRegion.Band1Horizontal, TableRegion.LastColumn, TableRegion.LastRow,
                TableRegion.SouthEastCell,
            },
            RegionClassifier.Classify(new TableRange(1, 1, 4, 4), 5, 5, options).ToArray());

        // From the first row to the last column only: no band for a header origin, the north east corner.
        CollectionAssert.AreEqual(
            new[] { TableRegion.WholeTable, TableRegion.LastColumn, TableRegion.FirstRow, TableRegion.NorthEastCell },
            RegionClassifier.Classify(new TableRange(0, 2, 1, 3), 5, 5, options with { BandedColumns = false }).ToArray());

        // An area that starts in the second band keeps it, although it covers a first band too.
        CollectionAssert.Contains(RegionClassifier.Classify(new TableRange(2, 2, 2, 1), 5, 5, options).ToArray(), TableRegion.Band2Horizontal);
        CollectionAssert.DoesNotContain(RegionClassifier.Classify(new TableRange(2, 2, 2, 1), 5, 5, options).ToArray(), TableRegion.Band1Horizontal);
    }

    // The positions of the odd and even bands of five rows or columns, listed by hand for the four header and total combinations.
    private static (int[] Odd, int[] Even) Bands(bool first, bool last)
    {
        return (first, last) switch
        {
            (false, false) => ([0, 2, 4], [1, 3]),
            (false, true) => ([0, 2], [1, 3]),
            (true, false) => ([1, 3], [2, 4]),
            _ => ([1, 3], [2]),
        };
    }
}
