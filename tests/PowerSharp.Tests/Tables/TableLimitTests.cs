// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>The limits of the size of a table (FR-TBL-300).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-300")]
public sealed class TableLimitTests
{
    [TestMethod]
    public void Defaults_AreThoseOfTheSpecification()
    {
        ResourceLimits limits = new();

        Assert.AreEqual(10_000, limits.MaxTableRows);
        Assert.AreEqual(1_000, limits.MaxTableColumns);
        Assert.AreEqual(100_000, limits.MaxTableCells);
    }

    [TestMethod]
    [DataRow(10_000, 1, false, "MaxTableRows")]
    [DataRow(1_000, 2, true, "MaxTableColumns")]
    public void Edits_BeyondALimit_Throw(int rows, int columns, bool insertColumn, string limit)
    {
        using Presentation presentation = NewPresentation();
        Table table = insertColumn ? Add(presentation, columns, rows) : Add(presentation, rows, columns);

        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(() =>
        {
            if (insertColumn)
            {
                _ = table.InsertColumns(0, 1);
            }
            else
            {
                _ = table.InsertRows(0, 1);
            }
        });

        StringAssert.Contains(error.Message, limit, StringComparison.Ordinal);
    }
}
