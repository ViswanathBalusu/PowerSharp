// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Tables;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.Lint.Tables;

/// <summary>PSL1301, PSL1302, PSL1305, PSL1306 and PSL1308 with their suggestions (spec 13 section 12.5, FR-TBL-440).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-440")]
public sealed class CoreTableRulesTests
{
    private static readonly string[] s_rules = ["PSL1301", "PSL1302", "PSL1305", "PSL1306", "PSL1308"];

    private static LintFinding[] Findings(Presentation deck, LintOptions? options = null)
    {
        return [.. new DeckLinter().Lint(deck, options).Findings.Where(static finding => s_rules.Contains(finding.RuleId))];
    }

    // The one finding of the rule; its suggestion clears it and brings no other finding.
    private static LintFinding FixClears(Presentation deck, string rule, string target)
    {
        LintFinding finding = Findings(deck).Single();
        Assert.AreEqual(rule, finding.RuleId);
        Assert.AreEqual(target, finding.Ref.ToString());
        ApplyResult result = deck.Apply([.. finding.SuggestedOps], ApplyOptions.Default);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.IsEmpty(Findings(deck));
        return finding;
    }

    private static (Presentation Deck, Table Table) Make(int rows, int columns, Action<Table>? change = null)
    {
        Presentation deck = NewPresentation();
        Table table = TableEditFixtures.Add(deck, rows, columns);
        table.Style = new BuiltInTableStyleReference(BuiltInTableStyle.MediumStyle2Accent1);
        table.Options = table.Options with { FirstRow = true };
        change?.Invoke(table);
        return (deck, table);
    }

    private static void Clear(IEnumerable<TableCell> cells)
    {
        foreach (TableCell cell in cells)
        {
            cell.TextBody!.SetText(string.Empty);
        }
    }

    [TestMethod]
    public void AGoodTable_HasNoFinding()
    {
        (Presentation deck, _) = Make(3, 3);
        Assert.IsEmpty(Findings(deck));
        deck.Dispose();
    }

    [TestMethod]
    public void EmptyTable_IsReportedOnce_AndDeleted()
    {
        (Presentation deck, Table table) = Make(2, 2, static t => Clear(t.Rows.SelectMany(static row => row.Cells)));

        _ = FixClears(deck, "PSL1301", ElementRef.Of(table).ToString());

        Assert.IsEmpty(deck.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<Table>());
        deck.Dispose();
    }

    [TestMethod]
    [DataRow(1, 2)]
    [DataRow(2, 1)]
    public void MergedHeaderCell_IsSplit(int rows, int columns)
    {
        (Presentation deck, Table table) = Make(3, 3, t => t.MergeCells(new TableRange(0, 1, rows, columns), new MergeOptions { Text = MergeTextMode.KeepOrigin }));

        _ = FixClears(deck, "PSL1302", ElementRef.Of(table[0, 1]).ToString());

        Assert.AreEqual("3x3", $"{table.Rows.Count}x{table.Columns.Count}");
        deck.Dispose();
    }

    [TestMethod]
    public void MergesOfTheBody_AndOfATableWithoutHeader_AreFine()
    {
        (Presentation deck, Table table) = Make(3, 3, static t => t.MergeCells(new TableRange(1, 0, 2, 1)));
        Assert.IsEmpty(Findings(deck));
        _ = table.MergeCells(new TableRange(0, 1, 1, 2));
        Assert.HasCount(1, Findings(deck));
        table.Options = table.Options with { FirstRow = false };
        Assert.IsEmpty(Findings(deck));
        deck.Dispose();
    }

    [TestMethod]
    public void UnknownStyle_IsReplaced()
    {
        (Presentation deck, Table table) = Make(2, 2, static t => t.Style = new TableStyleIdReference(new Guid("11111111-2222-3333-4444-555555555555")));

        LintFinding finding = FixClears(deck, "PSL1305", ElementRef.Of(table).ToString());

        StringAssert.Contains(finding.Message, "11111111-2222-3333-4444-555555555555", StringComparison.Ordinal);
        table.Style = new TableStyleIdReference(deck.TableStyles.AddCustom("Ours").StyleId);
        Assert.IsEmpty(Findings(deck));
        deck.Dispose();
    }

    [TestMethod]
    public void EmptyHeaderRow_GetsNoHeader()
    {
        (Presentation deck, Table table) = Make(2, 2, static t => Clear(t.Rows[0].Cells));

        _ = FixClears(deck, "PSL1306", ElementRef.Of(table).ToString());

        Assert.IsFalse(table.Options.FirstRow);
        deck.Dispose();
    }

    [TestMethod]
    public void MoreThanAHundredCells_AreReportedWithoutAFix_AndTheLimitCanChange()
    {
        (Presentation deck, _) = Make(10, 10);
        Assert.IsEmpty(Findings(deck));
        deck.Dispose();

        (deck, Table table) = Make(11, 10);
        LintFinding finding = Findings(deck).Single();
        Assert.AreEqual("PSL1308", finding.RuleId);
        Assert.IsEmpty(finding.SuggestedOps);
        Clear(table.Rows[10].Cells);
        Assert.IsEmpty(Findings(deck));
        deck.Dispose();
    }
}
