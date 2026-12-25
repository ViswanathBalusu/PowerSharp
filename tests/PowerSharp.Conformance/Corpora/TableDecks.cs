// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Conformance.Corpora;

/// <summary>The corpus of the table chapter (T13.15.01, TR-TBL-001, TR-TBL-006) and the decks that hold what no file of the store does.</summary>
internal static class TableDecks
{
    private static readonly string[] s_anchors = ["t", "ctr", "b", "just", "dist"];
    private static readonly string[] s_directions = ["horz", "vert", "vert270", "wordArtVert", "eaVert", "mongolianVert", "wordArtVertRtl"];
    private static readonly string[] s_overflows = ["clip", "overflow"];

    private const string Red = "<a:solidFill><a:srgbClr val=\"C00000\"/></a:solidFill>";
    private const string Light = "<a:lightRig rig=\"threePt\" dir=\"t\"/>";
    private const string Body = "<a:txBody><a:bodyPr/><a:lstStyle/><a:p/></a:txBody>";
    private const string UnknownList = "<a:extLst><a:ext uri=\"{0A1B2C3D-0000-4000-8000-000000000001}\"><x:note xmlns:x=\"urn:powersharp:test\" value=\"1\"/></a:ext></a:extLst>";
    private const string Glow = "<a:effectLst><a:glow rad=\"63500\"><a:srgbClr val=\"C00000\"/></a:glow></a:effectLst>";
    private const string Styles = "/ppt/tableStyles.xml";

    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private static readonly string[] s_edges = ["lnL", "lnR", "lnT", "lnB", "lnTlToBr", "lnBlToTr"];

    // Fills, line details, effects and colors are of chapter 10, text of 11.
    private static readonly HashSet<string> s_stops = new(
        [
            "a:extLst", "a:solidFill", "a:gradFill", "a:blipFill", "a:pattFill", "a:noFill", "a:grpFill", "a:effectLst", "a:effectDag", "a:scrgbClr", "a:srgbClr", "a:hslClr", "a:sysClr", "a:schemeClr", "a:prstClr", "a:txBody", "a:custDash",
            "a:prstDash", "a:headEnd", "a:tailEnd", "a:round", "a:miter", "a:ln", "a:latin", "a:ea", "a:cs", "a:font", "a:rot",
        ],
        StringComparer.Ordinal);

    /// <summary>Gets the corpus.</summary>
    public static FeatureCorpus Corpus { get; } = new FeatureCorpus
    {
        Area = "tables",
        Generator = "tests/PowerSharp.Conformance/Corpora/TableDecks.cs",
        SchemaCases = static () => SchemaCases.Walk(["a:tbl CT_Table", "a:tblStyleLst CT_TableStyleList"], s_stops),
        Cases = [.. Cases()],
        Scan = Scan,
    }
        .With("tables-cells", Cells)
        .With("tables-damaged-continuation-without-origin", static () => Damaged(Row(Cell(" hMerge=\"1\"") + Cell()) + Row(Cell() + Cell(" vMerge=\"1\""))), "PS1302")
        .With("tables-damaged-long-row", static () => Damaged(Row(Cell() + Cell() + Cell()) + Row(Cell() + Cell())), "PS1301")
        .With("tables-damaged-overlap", static () => Damaged(Row(Cell() + Cell(" rowSpan=\"2\"")) + Row(Cell(" gridSpan=\"2\"") + Cell(" hMerge=\"1\" vMerge=\"1\""))), "PS1302")
        .With("tables-damaged-short-row", static () => Damaged(Row(Cell()) + Row(Cell() + Cell())), "PS1301")
        .With("tables-damaged-span-too-tall", static () => Damaged(Row(Cell() + Cell()) + Row(Cell(" rowSpan=\"3\"") + Cell())), "PS1301")
        .With("tables-damaged-span-too-wide", static () => Damaged(Row(Cell() + Cell(" gridSpan=\"4\"")) + Row(Cell() + Cell())), "PS1301")
        .With("tables-damaged-unmarked-cells", static () => Damaged(Row(Cell(" gridSpan=\"2\" rowSpan=\"2\"") + Cell()) + Row(Cell() + Cell())), "PS1302")
        .With("tables-merges", Merges)
        .With("tables-styles", CustomStyles);

    private static IEnumerable<string> Cases()
    {
        foreach (string merge in new[] { "across", "down", "block", "whole-row", "whole-column", "whole-table", "adjacent" })
        {
            yield return "merge:" + merge;
        }

        foreach (string damage in new[] { "long-row", "short-row", "span-too-wide", "span-too-tall", "unmarked-cells", "continuation-without-origin", "overlap" })
        {
            yield return "damage:" + damage;
        }

        foreach (string token in new[] { "a16:colId@val", "a16:rowId@val", "style:custom", "style:inline", "style:none", "extension:unknown" })
        {
            yield return token;
        }

        foreach (string owner in new[] { "a:tblPr", "a:gridCol", "a:tr", "a:tc", "a:tcPr", "a:cell3D", "a:tblStyle" })
        {
            yield return owner + "/a:extLst";
        }

        foreach (string fill in new[] { "noFill", "solidFill", "gradFill", "blipFill", "pattFill", "grpFill" })
        {
            yield return "a:tcPr/a:" + fill;
        }

        foreach (string owner in new[] { "a:tblPr", "a:tblBg/a:fill", "a:tcStyle/a:fill" })
        {
            if (owner == "a:tblPr")
            {
                yield return owner + "/a:solidFill";
                yield return owner + "/a:effectLst";
            }
            else
            {
                yield return owner;
            }
        }

        yield return "a:tblBg/a:fillRef";
        yield return "a:tblBg/a:effect";
        yield return "a:tblBg/a:effectRef";
        yield return "a:tcStyle/a:fillRef";
        yield return "a:tcStyle/a:cell3D";
        foreach (string edge in new[] { "left", "right", "top", "bottom", "insideH", "insideV", "tl2br", "tr2bl" })
        {
            yield return "a:" + edge + "/a:ln";
            yield return "a:" + edge + "/a:lnRef";
        }

        yield return "a:tcTxStyle/a:font";
        yield return "a:tcTxStyle/a:fontRef";
    }

    private static void Scan(string part, XElement root, HashSet<string> tokens)
    {
        if (root.Name.LocalName == "tblStyleLst" && root.HasElements)
        {
            tokens.Add("style:custom");
        }

        foreach (XElement table in root.Descendants(s_a + "tbl"))
        {
            XElement? properties = table.Element(s_a + "tblPr");
            if (properties?.Element(s_a + "tableStyle") is not null)
            {
                tokens.Add("style:inline");
            }
            else if (properties?.Element(s_a + "tableStyleId") is null)
            {
                tokens.Add("style:none");
            }

            if (table.Descendants(s_a + "ext").Any(static extension => extension.Elements().Any(static child => child.Name.NamespaceName == "urn:powersharp:test")))
            {
                tokens.Add("extension:unknown");
            }

            ScanGrid(table, tokens);
        }
    }

    // The rules of spec 13 section 6.1, on the markup alone.
    private static void ScanGrid(XElement table, HashSet<string> tokens)
    {
        int columns = table.Element(s_a + "tblGrid")!.Elements(s_a + "gridCol").Count();
        XElement[][] rows = [.. table.Elements(s_a + "tr").Select(static row => row.Elements(s_a + "tc").ToArray())];
        var owners = new Dictionary<(int Row, int Column), (int Row, int Column)>();
        var origins = new List<(int Row, int Column, int Height, int Width)>();
        for (int row = 0; row < rows.Length; row++)
        {
            if (rows[row].Length != columns)
            {
                tokens.Add(rows[row].Length > columns ? "damage:long-row" : "damage:short-row");
            }

            for (int column = 0; column < Math.Min(columns, rows[row].Length); column++)
            {
                XElement cell = rows[row][column];
                int width = Number(cell, "gridSpan");
                int height = Number(cell, "rowSpan");
                if (IsMerged(cell) || (width == 1 && height == 1))
                {
                    continue;
                }

                if (column + width > columns)
                {
                    tokens.Add("damage:span-too-wide");
                }

                if (row + height > rows.Length)
                {
                    tokens.Add("damage:span-too-tall");
                }

                width = Math.Min(width, columns - column);
                height = Math.Min(height, rows.Length - row);
                origins.Add((row, column, height, width));
                tokens.Add("merge:" + (width == 1 ? "down" : height == 1 ? "across" : "block"));
                if (width == columns)
                {
                    tokens.Add("merge:" + (height == rows.Length ? "whole-table" : "whole-row"));
                }
                else if (height == rows.Length)
                {
                    tokens.Add("merge:whole-column");
                }

                for (int r = row; r < row + height; r++)
                {
                    for (int c = column; c < column + width; c++)
                    {
                        if (!owners.TryAdd((r, c), (row, column)))
                        {
                            tokens.Add("damage:overlap");
                        }

                        if ((r, c) != (row, column) && c < rows[r].Length && !IsMerged(rows[r][c]))
                        {
                            tokens.Add("damage:unmarked-cells");
                        }
                    }
                }
            }
        }

        for (int row = 0; row < rows.Length; row++)
        {
            for (int column = 0; column < Math.Min(columns, rows[row].Length); column++)
            {
                if (IsMerged(rows[row][column]) && !owners.ContainsKey((row, column)))
                {
                    tokens.Add("damage:continuation-without-origin");
                }
            }
        }

        if (origins.Any(first => origins.Any(second => second.Row == first.Row && second.Column == first.Column + first.Width)))
        {
            tokens.Add("merge:adjacent");
        }
    }

    private static int Number(XElement cell, string name)
    {
        return int.Parse((string?)cell.Attribute(name) ?? "1", CultureInfo.InvariantCulture);
    }

    private static bool IsMerged(XElement cell)
    {
        return (string?)cell.Attribute("hMerge") is "1" or "true" || (string?)cell.Attribute("vMerge") is "1" or "true";
    }

    private static byte[] Cells()
    {
        const string Gradient = "<a:gradFill><a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"C00000\"/></a:gs><a:gs pos=\"100000\"><a:srgbClr val=\"0000C0\"/></a:gs></a:gsLst></a:gradFill>";
        const string Pattern = "<a:pattFill prst=\"pct25\"><a:fgClr><a:srgbClr val=\"C00000\"/></a:fgClr><a:bgClr><a:srgbClr val=\"0000C0\"/></a:bgClr></a:pattFill>";
        const string Picture = "<a:blipFill><a:blip r:embed=\"" + FixtureDeck.Picture + "\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>";
        var cells = new List<string> { "<a:tcPr/>", "<a:tcPr>" + Red + "<a:headers><a:header>first</a:header><a:header>second</a:header></a:headers></a:tcPr>" };
        cells.AddRange(s_anchors.Select(static anchor => "<a:tcPr marL=\"0\" marR=\"91440\" marT=\"12700\" marB=\"45720\" anchor=\"" + anchor + "\" anchorCtr=\"1\"/>"));
        cells.AddRange(s_directions.Select(static direction => "<a:tcPr vert=\"" + direction + "\"/>"));
        cells.AddRange(s_overflows.Select(static overflow => "<a:tcPr horzOverflow=\"" + overflow + "\"/>"));
        cells.AddRange(new[] { "<a:noFill/>", Red, Gradient, Picture, Pattern, "<a:grpFill/>" }.Select(static fill => "<a:tcPr>" + fill + "</a:tcPr>"));
        cells.AddRange(new[] { ("rnd", "sng", "ctr"), ("sq", "dbl", "in"), ("flat", "thickThin", "ctr"), ("rnd", "thinThick", "in"), ("sq", "tri", "ctr") }.Select(static line => "<a:tcPr>"
            + string.Concat(s_edges.Select(edge => "<a:" + edge + " w=\"38100\" cap=\"" + line.Item1 + "\" cmpd=\"" + line.Item2 + "\" algn=\"" + line.Item3 + "\">" + Red + "<a:prstDash val=\"dash\"/><a:round/><a:headEnd type=\"none\"/><a:tailEnd type=\"none\"/></a:" + edge + ">"))
            + "</a:tcPr>"));
        cells.AddRange(DrawingValues.Materials.Select(static material => "<a:tcPr><a:cell3D prstMaterial=\"" + material + "\"><a:bevel/></a:cell3D></a:tcPr>"));
        cells.AddRange(DrawingValues.Bevels.Select(static bevel => "<a:tcPr><a:cell3D><a:bevel w=\"63500\" h=\"25400\" prst=\"" + bevel + "\"/>" + Light + "</a:cell3D></a:tcPr>"));
        cells.AddRange(DrawingValues.LightRigs.Select(static rig => "<a:tcPr><a:cell3D><a:bevel/><a:lightRig rig=\"" + rig + "\" dir=\"t\"/></a:cell3D></a:tcPr>"));
        cells.AddRange(DrawingValues.LightDirections.Select(static direction => "<a:tcPr><a:cell3D><a:bevel/><a:lightRig rig=\"threePt\" dir=\"" + direction + "\"/>" + UnknownList + "</a:cell3D>" + Red + UnknownList + "</a:tcPr>"));
        while (cells.Count % 8 != 0)
        {
            cells.Add("<a:tcPr/>");
        }

        string rows = string.Concat(cells.Select(static (properties, i) => "<a:tc id=\"c" + FixtureDeck.Text(i) + "\">" + Body + properties + "</a:tc>").Chunk(8).Select(static row => Row(string.Concat(row))));
        var deck = new FixtureDeck();
        deck.Slide(Table(8, rows));
        return deck.Build();
    }

    // Every shape of a merge, the options of a table, identifiers and an extension at each place that takes one.
    private static byte[] Merges()
    {
        const string Across = " hMerge=\"1\"";
        const string Down = " vMerge=\"1\"";
        const string Both = " hMerge=\"1\" vMerge=\"1\"";
        string adjacent = Row(Cell(" gridSpan=\"2\"") + Cell(Across) + Cell(" gridSpan=\"2\"") + Cell(Across));
        string block = Row(Cell(" gridSpan=\"2\" rowSpan=\"2\"") + Cell(Across + " rowSpan=\"2\"") + Cell(" rowSpan=\"2\"") + Cell()) + Row(Cell(" gridSpan=\"2\"" + Down) + Cell(Both) + Cell(Down) + Cell());
        string wholeRow = Row(Cell(" gridSpan=\"4\"") + Cell(Across) + Cell(Across) + Cell(Across));
        string wholeColumn = Row(Cell(" rowSpan=\"2\"") + Cell()) + Row(Cell(Down) + Cell());
        string wholeTable = Row(Cell(" gridSpan=\"2\" rowSpan=\"2\"") + Cell(Across)) + Row(Cell(Down) + Cell(Both));
        const string Identifier = "<a:extLst><a:ext uri=\"{9D8B030D-6E8A-4147-A177-3AD203B41FA5}\"><a16:colId xmlns:a16=\"http://schemas.microsoft.com/office/drawing/2014/main\" val=\"101\"/></a:ext></a:extLst>";
        const string RowIdentifier = "<a:extLst><a:ext uri=\"{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}\"><a16:rowId xmlns:a16=\"http://schemas.microsoft.com/office/drawing/2014/main\" val=\"4294967295\"/></a:ext></a:extLst>";
        string extended = "<a:tbl><a:tblPr rtl=\"1\" firstRow=\"1\" firstCol=\"1\" lastRow=\"1\" lastCol=\"1\" bandRow=\"1\" bandCol=\"1\">" + Red + Glow + "<a:tableStyleId>{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}</a:tableStyleId>" + UnknownList + "</a:tblPr>"
            + "<a:tblGrid><a:gridCol w=\"900000\">" + Identifier + "</a:gridCol></a:tblGrid><a:tr h=\"370840\"><a:tc>" + Body + "<a:tcPr/>" + UnknownList + "</a:tc>" + RowIdentifier + "</a:tr></a:tbl>";
        var deck = new FixtureDeck();
        deck.Slide(Table(4, adjacent + block + wholeRow));
        deck.Slide(Table(2, wholeColumn));
        deck.Slide(Table(2, wholeTable));
        deck.Slide(Frame(extended));
        return deck.Build();
    }

    // A style with every region and every form of its parts, once in the part of the table styles and once inside a table.
    private static byte[] CustomStyles()
    {
        const string StyleId = "{0A1B2C3D-0000-4000-8000-0000000000AA}";
        const string Reference = "<a:schemeClr val=\"accent1\"/>";
        string[] regions = ["wholeTbl", "band1H", "band2H", "band1V", "band2V", "lastCol", "firstCol", "lastRow", "seCell", "swCell", "firstRow", "neCell", "nwCell"];
        string[] edges = ["left", "right", "top", "bottom", "insideH", "insideV", "tl2br", "tr2bl"];
        string lines = "<a:tcBdr>" + string.Concat(edges.Select(static edge => "<a:" + edge + "><a:ln w=\"12700\" cmpd=\"sng\">" + Red + "</a:ln></a:" + edge + ">")) + "</a:tcBdr>";
        string references = "<a:tcBdr>" + string.Concat(edges.Select(static edge => "<a:" + edge + "><a:lnRef idx=\"1\">" + Reference + "</a:lnRef></a:" + edge + ">")) + "</a:tcBdr>";
        string[] texts =
        [
            "<a:tcTxStyle b=\"on\" i=\"on\"><a:font><a:latin typeface=\"Arial\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:font><a:schemeClr val=\"dk1\"/></a:tcTxStyle>",
            "<a:tcTxStyle b=\"off\" i=\"off\"><a:fontRef idx=\"major\">" + Reference + "</a:fontRef></a:tcTxStyle>",
            "<a:tcTxStyle b=\"def\" i=\"def\"><a:fontRef idx=\"minor\"/></a:tcTxStyle>",
            "<a:tcTxStyle><a:fontRef idx=\"none\"/><a:srgbClr val=\"102030\"/></a:tcTxStyle>",
        ];
        string[] cells =
        [
            "<a:tcStyle>" + lines + "<a:fill>" + Red + "</a:fill></a:tcStyle>",
            "<a:tcStyle>" + references + "<a:fillRef idx=\"1\">" + Reference + "</a:fillRef></a:tcStyle>",
            "<a:tcStyle><a:tcBdr/><a:cell3D prstMaterial=\"metal\"><a:bevel w=\"63500\" h=\"25400\"/>" + Light + "</a:cell3D></a:tcStyle>",
        ];
        string content = string.Concat(regions.Select((region, i) => "<a:" + region + ">" + texts[i % texts.Length] + cells[i % cells.Length] + "</a:" + region + ">"));
        string style = " styleId=\"" + StyleId + "\" styleName=\"Every region\"><a:tblBg><a:fill>" + Red + "</a:fill><a:effect>" + Glow + "</a:effect></a:tblBg>" + content + UnknownList;
        string second = "<a:tblStyle styleId=\"{0A1B2C3D-0000-4000-8000-0000000000AB}\" styleName=\"References\"><a:tblBg><a:fillRef idx=\"2\">" + Reference + "</a:fillRef><a:effectRef idx=\"1\">" + Reference + "</a:effectRef></a:tblBg></a:tblStyle>";
        var deck = new FixtureDeck();
        deck.Replace(Styles, "def=\"{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}\"/>", "def=\"" + StyleId + "\"><a:tblStyle" + style + "</a:tblStyle>" + second + "</a:tblStyleLst>");
        deck.Slide(Table(2, Row(Cell() + Cell()), "<a:tblPr firstRow=\"1\" bandRow=\"1\"><a:tableStyleId>" + StyleId + "</a:tableStyleId></a:tblPr>"));
        deck.Slide(Table(2, Row(Cell() + Cell()), "<a:tblPr firstRow=\"1\"><a:tableStyle" + style.Replace("0000AA}", "0000AC}", StringComparison.Ordinal) + "</a:tableStyle></a:tblPr>"));
        return deck.Build();
    }

    private static byte[] Damaged(string rows)
    {
        var deck = new FixtureDeck();
        deck.Slide(Table(2, rows));
        return deck.Build();
    }

    private static string Table(int columns, string rows, string properties = "<a:tblPr/>")
    {
        return Frame("<a:tbl>" + properties + "<a:tblGrid>" + string.Concat(Enumerable.Repeat("<a:gridCol w=\"900000\"/>", columns)) + "</a:tblGrid>" + rows + "</a:tbl>");
    }

    private static string Frame(string table)
    {
        return "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"2\" name=\"Table\"/><p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"100000\" y=\"100000\"/>"
            + "<a:ext cx=\"7200000\" cy=\"3000000\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\">" + table + "</a:graphicData></a:graphic></p:graphicFrame>";
    }

    private static string Row(string cells)
    {
        return "<a:tr h=\"370840\">" + cells + "</a:tr>";
    }

    private static string Cell(string attributes = "")
    {
        return "<a:tc" + attributes + ">" + Body + "<a:tcPr/></a:tc>";
    }
}
