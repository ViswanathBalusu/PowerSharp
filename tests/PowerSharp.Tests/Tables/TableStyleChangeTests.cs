// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.History;
using PowerSharp.Formatting;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.Effective.TableStyleFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>A change of style keeps direct formatting, which can be cleared (FR-TBL-110, FR-TBL-111).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-110")]
[Requirement("FR-TBL-111")]
public sealed class TableStyleChangeTests
{
    [TestMethod]
    public void StyleChange_KeepsDirectFormatting_AndClearingIsOneStep()
    {
        using Presentation presentation = NewPresentation();
        Table table = TableEditFixtures.Add(presentation, 2, 2);
        table[0, 0].Format.Fill = Fill.Solid(Color(1));
        table[0, 0].Format.SetDeclaredBorder(CellEdge.Top, Line(2));
        table[1, 1].Format.Fill = Fill.Solid(Color(3));
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);

        table.Style = new BuiltInTableStyleReference(BuiltInTableStyle.DarkStyle1);
        Assert.AreEqual(Fill.Solid(Color(1)), table[0, 0].Format.Fill);

        table.ClearDirectFormatting(new TableRange(0, 0, 1, 2));
        Assert.IsNull(table[0, 0].Format.Fill);
        Assert.IsNull(table[0, 0].Format.BorderTop);
        Assert.AreEqual(Fill.Solid(Color(3)), table[1, 1].Format.Fill);

        Assert.IsNotNull(history.Undo());
        Assert.AreEqual(Fill.Solid(Color(1)), table[0, 0].Format.Fill);
        Assert.AreEqual(Line(2), table[0, 0].Format.BorderTop);
        Assert.IsNotNull(history.Undo());
        Assert.IsInstanceOfType<NoTableStyle>(table.Style);
    }

    [TestMethod]
    public void RangeOutsideTheGrid_Throws()
    {
        using Presentation presentation = NewPresentation();
        Table table = TableEditFixtures.Add(presentation, 2, 2);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.ClearDirectFormatting(new TableRange(1, 0, 2, 1)));
    }
}
