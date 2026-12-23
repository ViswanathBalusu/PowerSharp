// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Tables;

namespace PowerSharp.Tests.Formats.Odf.Tables;

/// <summary>Tests of table templates and the flags of tables (T23.09.03, FR-ODP-235, FR-ODP-236).</summary>
[TestClass]
public sealed class TableTemplateMapperTests
{
    // The parts of ODF 1.4 part 3 table:table-template that name a region, and what the model calls it.
    private static readonly (string Part, TableRegion Region)[] s_parts =
    [
        ("body", TableRegion.WholeTable),
        ("odd-rows", TableRegion.Band1Horizontal),
        ("even-rows", TableRegion.Band2Horizontal),
        ("odd-columns", TableRegion.Band1Vertical),
        ("even-columns", TableRegion.Band2Vertical),
        ("first-column", TableRegion.FirstColumn),
        ("last-column", TableRegion.LastColumn),
        ("first-row", TableRegion.FirstRow),
        ("last-row", TableRegion.LastRow),
    ];

    [TestMethod]
    public void Read_EveryPartOfATemplate_IsARegionOfTheStyle()
    {
        using var run = new OdfReadRun();

        _ = run.ReadShapes(string.Empty, string.Empty, Template("green"));

        TableStyle style = run.Presentation.TableStyles.Single(static s => s.Name == "green");
        for (int i = 0; i < s_parts.Length; i++)
        {
            var fill = (SolidFill)((DirectStyledFill)style[s_parts[i].Region]!.Cell!.Fill!).Fill;
            Assert.AreEqual(Color(i), fill.Color.Srgb, s_parts[i].Part);
        }

        Assert.IsTrue(style[TableRegion.FirstRow]!.Text!.Bold == OnOffStyle.On);
    }

    [TestMethod]
    [DataRow("use-first-row-styles")]
    [DataRow("use-last-row-styles")]
    [DataRow("use-first-column-styles")]
    [DataRow("use-last-column-styles")]
    [DataRow("use-banding-rows-styles")]
    [DataRow("use-banding-columns-styles")]
    public void Read_EveryFlag_IsAnOptionOfTheTable(string flag)
    {
        using var run = new OdfReadRun();

        TableOptions options = OdfTableRun.Read(run, OdfTableRun.Frame("<table:table-row>" + OdfTableRun.Cell("a") + "</table:table-row>", "table:" + flag + "=\"true\"")).Options;

        Assert.AreEqual(
            flag,
            string.Join(' ', new[]
            {
                (options.FirstRow, "use-first-row-styles"), (options.LastRow, "use-last-row-styles"), (options.FirstColumn, "use-first-column-styles"),
                (options.LastColumn, "use-last-column-styles"), (options.BandedRows, "use-banding-rows-styles"), (options.BandedColumns, "use-banding-columns-styles"),
            }.Where(static option => option.Item1).Select(static option => option.Item2)));
    }

    [TestMethod]
    public void Read_TwoTablesOfOneTemplate_ShareOneStyle()
    {
        using var run = new OdfReadRun();
        string table = OdfTableRun.Frame("<table:table-row>" + OdfTableRun.Cell("a", "table:style-name=\"t0\"") + "</table:table-row>", "table:template-name=\"green\" table:use-banding-rows-styles=\"true\"");
        int before = run.Presentation.TableStyles.Count;

        Slide slide = run.ReadShapes(table + table, string.Empty, Template("green") + Template("unused", styles: false));

        Assert.AreEqual(before + 2, run.Presentation.TableStyles.Count);
        Table[] tables = [.. slide.Shapes.Shapes.OfType<Table>()];
        Assert.HasCount(2, tables);
        Assert.IsTrue(tables.All(static t => TableStyleResolver.Resolve(t)?.Name == "green"));
    }

    [TestMethod]
    public void Read_CellsThatHaveTheStyleOfTheirPart_LeaveItToTheTableStyle()
    {
        using var run = new OdfReadRun();

        Table table = OdfTableRun.Read(
            run,
            OdfTableRun.Frame(
                "<table:table-row>" + OdfTableRun.Cell("a", "table:style-name=\"t7\"") + "</table:table-row><table:table-row>" + OdfTableRun.Cell("b", "table:style-name=\"own\"") + "</table:table-row>",
                "table:template-name=\"green\" table:use-first-row-styles=\"true\""),
            OdfTableRun.CellStyle("own", "<style:table-cell-properties fo:background-color=\"#abcdef\"/>"),
            Template("green"));

        Assert.IsNull(table[0, 0].Format.Fill);
        Assert.AreEqual(Color(7), ((SolidFill)table.GetEffectiveCellFormat(0, 0).Fill.Value).Color.Srgb);
        Assert.AreEqual(OdfTableRun.Rgb("ABCDEF"), ((SolidFill)table.GetEffectiveCellFormat(1, 0).Fill.Value).Color.Srgb);
    }

    [TestMethod]
    public void Read_ATemplateThatDoesNotExist_IsReported()
    {
        using var run = new OdfReadRun();

        Table table = OdfTableRun.Read(run, OdfTableRun.Frame("<table:table-row>" + OdfTableRun.Cell("a") + "</table:table-row>", "table:template-name=\"nowhere\""));

        Assert.AreEqual("a", OdfTableRun.Texts(table));
        Assert.HasCount(1, run.ShapeCodes);
    }

    private static Rgb24 Color(int part)
    {
        return OdfTableRun.Rgb("00" + (part + 1).ToString("D2", CultureInfo.InvariantCulture) + "80");
    }

    private static string Template(string name, bool styles = true)
    {
        string cells = string.Concat(s_parts.Select(static (_, i) => OdfTableRun.CellStyle(
            "t" + i.ToString(CultureInfo.InvariantCulture),
            "<style:table-cell-properties fo:background-color=\"#" + Color(i).ToHex() + "\"/>" + (i == 7 ? "<style:text-properties fo:font-weight=\"bold\"/>" : string.Empty))));
        string parts = string.Concat(s_parts.Select(static (part, i) => "<table:" + part.Part + " table:style-name=\"t" + i.ToString(CultureInfo.InvariantCulture) + "\"/>"));
        return (styles ? cells : string.Empty) + "<table:table-template table:name=\"" + name + "\">" + parts + "</table:table-template>";
    }
}
