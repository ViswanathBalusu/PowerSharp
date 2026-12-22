// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>The text of merged cells (FR-TBL-024). The expected paragraphs are those that PowerPoint 16.0 build 20625 wrote for the same cells.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-024")]
public sealed class MergeTextTests
{
    [TestMethod]
    [DataRow("E||", "|F|", "E||||F|", DisplayName = "empty paragraphs inside and after the text stay")]
    [DataRow("H", "I|J", "H|I|J", DisplayName = "paragraphs follow those of the origin")]
    [DataRow("", "|L", "|L", DisplayName = "an origin without text is replaced")]
    [DataRow("K", "", "K", DisplayName = "a cell without text adds nothing")]
    [DataRow(" ", "G", " |G", DisplayName = "a space is text")]
    [DataRow("", "", "", DisplayName = "no text at all")]
    public void Merge_Concatenates(string first, string second, string expected)
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 1, 2);
        Set(table[0, 0], first);
        Set(table[0, 1], second);

        _ = table.MergeCells(new TableRange(0, 0, 1, 2));

        Assert.AreEqual(expected, string.Join('|', table[0, 0].TextBody!.Paragraphs.Select(static p => string.Concat(p.Runs.Select(static r => r.Text)))));
        Assert.AreEqual("", CellText(table[0, 1]));
        Assert.HasCount(1, table[0, 1].TextBody!.Paragraphs);
    }

    [TestMethod]
    public void Merge_RowByRow_KeepsFormatting_AndResetsContinuations()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 2, 2);
        Paragraph moved = table[1, 0].TextBody!.Paragraphs[0];
        moved.Properties.Alignment = TextAlignment.Right;
        moved.EndProperties.Size = Length.FromPoints(9);

        _ = table.MergeCells(new TableRange(0, 0, 2, 2));

        Assert.AreEqual("0,0|0,1|1,0|1,1", CellText(table[0, 0]));
        Assert.AreEqual(TextAlignment.Right, table[0, 0].TextBody!.Paragraphs[2].Properties.Alignment);
        Paragraph rest = table[1, 0].TextBody!.Paragraphs.Single();
        Assert.IsNull(rest.Properties.Alignment);
        Assert.AreEqual(Length.FromPoints(9), rest.EndProperties.Size);
    }

    [TestMethod]
    public void Merge_KeepOrigin_DropsTheOtherText()
    {
        using Presentation presentation = NewPresentation();
        Table table = Add(presentation, 1, 3);

        AssertOneStep(presentation, table, () => table.MergeCells(new TableRange(0, 0, 1, 3), new MergeOptions { Text = MergeTextMode.KeepOrigin }));

        Assert.AreEqual("0,0", CellText(table[0, 0]));
        Assert.AreEqual("", CellText(table[0, 2]));
    }

    private static void Set(TableCell cell, string paragraphs)
    {
        TextBody body = cell.EnsureTextBody();
        string[] lines = paragraphs.Split('|');
        for (int i = 0; i < lines.Length; i++)
        {
            Paragraph paragraph = new();
            if (lines[i].Length > 0)
            {
                _ = paragraph.AppendRun(lines[i]);
            }

            _ = body.InsertParagraph(i, paragraph);
        }

        body.RemoveParagraphAt(lines.Length);
    }
}
