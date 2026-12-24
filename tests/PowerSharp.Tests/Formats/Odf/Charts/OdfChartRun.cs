// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Charts;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Odf.Media;

namespace PowerSharp.Tests.Formats.Odf.Charts;

/// <summary>Reads a chart document that a test writes by hand, in the frame of a page.</summary>
internal sealed class OdfChartRun : IDisposable
{
    public const string ChartType = "application/vnd.oasis.opendocument.chart";
    private const string Folder = "Object 1/";

    private readonly OdfPackageRun _run;

    private OdfChartRun(string content, string frame)
    {
        _run = OdfPackageRun.Open(
            (Folder, [], ChartType),
            (Folder + "content.xml", Encoding.UTF8.GetBytes(content), "text/xml"),
            ("ObjectReplacements/Object 1", ImageFixturesPng, "image/png"));
        Shape = _run.Shape(OdfPackageRun.Frame("<draw:object xlink:href=\"./Object 1\"/>" + frame));
    }

    /// <summary>A PNG picture of one pixel.</summary>
    public static byte[] ImageFixturesPng { get; } = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    public Shape Shape { get; }

    public Chart Chart => ((ChartFrame)Shape).Chart;

    public OdfReadRun Read => _run.Read;

    /// <summary>Reads the children of <c>chart:chart</c>.</summary>
    /// <param name="chart">The attributes of the chart, for example its class.</param>
    /// <param name="children">The children.</param>
    /// <param name="styles">The automatic styles.</param>
    public static OdfChartRun Open(string chart, string children, string styles = "")
    {
        return new OdfChartRun(
            "<office:document-content " + OdfReadRun.Namespaces + " xmlns:chart=\"urn:oasis:names:tc:opendocument:xmlns:chart:1.0\" office:version=\"1.3\"><office:automatic-styles>" + styles
            + "</office:automatic-styles><office:body><office:chart><chart:chart svg:width=\"20cm\" svg:height=\"10cm\" " + chart + ">" + children + "</chart:chart></office:chart></office:body></office:document-content>",
            "<draw:image xlink:href=\"./ObjectReplacements/Object 1\"/>");
    }

    /// <summary>Reads a chart with a number of series of three points over the categories A, B and C.</summary>
    /// <param name="chartClass">The class, for example <c>bar</c>.</param>
    /// <param name="plot">The chart properties of the plot area.</param>
    /// <param name="series">Attributes and children of each series, separated by a bar.</param>
    /// <param name="axes">The axes, or <see langword="null"/> for a plain x and y axis.</param>
    /// <param name="styles">More automatic styles.</param>
    /// <param name="before">Elements in front of the plot area.</param>
    public static OdfChartRun Plot(string chartClass, string plot = "", string[]? series = null, string? axes = null, string styles = "", string before = "")
    {
        string[] given = series ?? ["|", "|"];
        var content = new StringBuilder(before + "<chart:plot-area chart:style-name=\"plot\">");
        _ = content.Append(axes ?? "<chart:axis chart:dimension=\"x\" chart:name=\"primary-x\"><chart:categories table:cell-range-address=\"local-table.$A$2:.$A$4\"/></chart:axis><chart:axis chart:dimension=\"y\" chart:name=\"primary-y\"/>");
        for (int i = 0; i < given.Length; i++)
        {
            string[] parts = given[i].Split('|');
            char column = (char)('B' + i);
            _ = content.Append("<chart:series chart:values-cell-range-address=\"local-table.$" + column + "$2:.$" + column + "$4\" chart:label-cell-address=\"local-table.$" + column + "$1\" " + parts[0] + ">" + parts[1] + "</chart:series>");
        }

        _ = content.Append("</chart:plot-area>").Append(Table(given.Length));
        return Open("chart:class=\"chart:" + chartClass + "\"", content.ToString(), Style("plot", plot) + styles);
    }

    /// <summary>The local table with the names S1, S2, the categories A, B, C and the values 1, 2, 3 of the first series, 11, 12, 13 of the second and so on.</summary>
    public static string Table(int columns)
    {
        var table = new StringBuilder("<table:table table:name=\"local-table\"><table:table-header-columns><table:table-column/></table:table-header-columns><table:table-columns><table:table-column table:number-columns-repeated=\"" + columns + "\"/></table:table-columns><table:table-header-rows><table:table-row><table:table-cell><text:p/></table:table-cell>");
        for (int column = 1; column <= columns; column++)
        {
            _ = table.Append("<table:table-cell office:value-type=\"string\"><text:p>S" + column + "</text:p></table:table-cell>");
        }

        _ = table.Append("</table:table-row></table:table-header-rows><table:table-rows>");
        for (int row = 1; row <= 3; row++)
        {
            _ = table.Append("<table:table-row><table:table-cell office:value-type=\"string\"><text:p>" + (char)('A' + row - 1) + "</text:p></table:table-cell>");
            for (int column = 0; column < columns; column++)
            {
                _ = table.Append("<table:table-cell office:value-type=\"float\" office:value=\"" + ((column * 10) + row) + "\"/>");
            }

            _ = table.Append("</table:table-row>");
        }

        return table + "</table:table-rows></table:table>";
    }

    public static string Style(string name, string chart, string graphic = "", string attributes = "", string children = "", string text = "")
    {
        return "<style:style style:name=\"" + name + "\" style:family=\"chart\" " + attributes + "><style:chart-properties " + chart + ">" + children + "</style:chart-properties>"
            + (graphic.Length > 0 ? "<style:graphic-properties " + graphic + "/>" : string.Empty) + (text.Length > 0 ? "<style:text-properties " + text + "/>" : string.Empty) + "</style:style>";
    }

    public static double?[] Numbers(ChartValues values)
    {
        return [.. Enumerable.Range(0, values.PointCount).Select(index => values[index] is { Kind: ChartValueKind.Number } value ? value.Number : (double?)null)];
    }

    public static string[] Texts(ChartValues values)
    {
        return [.. Enumerable.Range(0, values.PointCount).Select(index => values[index].ToString())];
    }

    public void Dispose()
    {
        _run.Dispose();
    }
}
