// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Charts;
using PowerSharp.Conformance.Pdf;
using PowerSharp.Export.Pdf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Charts;

/// <summary>
/// Charts nobody has described, exported as PDF/UA-1 until the export writes PDF/UA-2 (T17.31.04, TR-CHR-040): the figure has a generated description, and the table of its data follows it. The structure is read with
/// code of its own; veraPDF checks the files where it is installed.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-CHR-040")]
public sealed partial class ChartPdfUaTests
{
    public static IEnumerable<ChartType> Types => [ChartType.ClusteredColumn, ChartType.LineWithMarkers, ChartType.Pie, ChartType.ScatterWithMarkers, ChartType.StackedArea, ChartType.ClusteredColumn3D, ChartType.Waterfall];

    [TestMethod]
    [DynamicData(nameof(Types))]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Table_FollowsTheFigure(ChartType type)
    {
        (byte[] file, string alt) = Export(type);
        Dictionary<int, string> objects = ReadObjects(file);

        string figure = objects.Values.Single(static body => TypeOf(body) == "Figure");
        string parent = objects[int.Parse(ParentPattern().Match(figure).Groups[1].Value, CultureInfo.InvariantCulture)];
        string[] kids = [.. ReferencePattern().Matches(KidsPattern().Match(parent).Groups[1].Value).Select(match => TypeOf(objects[int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)]))];

        Assert.AreEqual("Table", kids[Array.IndexOf(kids, "Figure") + 1], string.Join(' ', kids));
        Assert.Contains("/Alt", figure);
        Assert.IsGreaterThan(20, alt.Length);
        Assert.IsTrue(objects.Values.Any(static body => TypeOf(body) == "TH" && body.Contains("/Scope/Row", StringComparison.Ordinal)));
        Assert.IsTrue(objects.Values.Any(static body => TypeOf(body) == "TH" && body.Contains("/Scope/Column", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DynamicData(nameof(Types))]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Chart_PassesVeraPdf(ChartType type)
    {
        if (!VeraPdf.IsAvailable)
        {
            Assert.Inconclusive("Set " + VeraPdf.CommandVariable + " to the veraPDF command to validate.");
        }

        IReadOnlyList<string> failed = VeraPdf.Validate(Export(type).File, "ua1", "chart-" + type);

        Assert.AreEqual(0, failed.Count, string.Join("; ", failed));
    }

    private static (byte[] File, string Alt) Export(ChartType type)
    {
        using Presentation deck = PdfUaTests.RichDeck();
        Chart chart = deck.Slides[0].Shapes.Shapes.AddChart(type, new Rect2D(Length.FromPoints(300), Length.FromPoints(180), Length.FromPoints(400), Length.FromPoints(250))).Chart;
        foreach (Shape shape in deck.Slides[0].Shapes.Shapes.Where(static shape => shape is not ChartFrame && shape.AltText is { Length: > 0 }).ToArray())
        {
            // The chart is the only figure.
            shape.IsDecorative = true;
        }

        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output, new PdfExportOptions { Compliance = PdfCompliance.PdfUa1, Metadata = new PdfMetadataOptions { Title = "Charts", Language = "en-US" } });
        return (output.ToArray(), chart.CreateSummary().AltText);
    }

    /// <summary>Reads the objects of a file: those that stand in it, and those in its object streams.</summary>
    private static Dictionary<int, string> ReadObjects(byte[] file)
    {
        var objects = new Dictionary<int, string>();
        string text = Encoding.Latin1.GetString(file);
        foreach (Match match in ObjectPattern().Matches(text))
        {
            string body = match.Groups[2].Value;
            objects[int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)] = body;
            int start = body.IndexOf("stream", StringComparison.Ordinal);
            if (start < 0 || !body[..start].Contains("/ObjStm", StringComparison.Ordinal))
            {
                continue;
            }

            int data = match.Groups[2].Index + start + "stream".Length;
            data += text[data] == '\r' ? 2 : 1;
            using var inflated = new ZLibStream(new MemoryStream(file, data, file.Length - data), CompressionMode.Decompress);
            using var reader = new StreamReader(inflated, Encoding.Latin1);
            string packed = reader.ReadToEnd();
            int first = int.Parse(FirstPattern().Match(body).Groups[1].Value, CultureInfo.InvariantCulture);
            int[] index = [.. packed[..first].Split((char[])[' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(static number => int.Parse(number, CultureInfo.InvariantCulture))];
            for (int i = 0; i < index.Length; i += 2)
            {
                int end = i + 3 < index.Length ? first + index[i + 3] : packed.Length;
                objects[index[i]] = packed[(first + index[i + 1])..end];
            }
        }

        return objects;
    }

    private static string TypeOf(string body)
    {
        return body.Contains("/Type/StructElem", StringComparison.Ordinal) ? TypePattern().Match(body).Groups[1].Value : string.Empty;
    }

    [GeneratedRegex(@"(\d+) 0 obj\s*(.*?)endobj", RegexOptions.Singleline)]
    private static partial Regex ObjectPattern();

    [GeneratedRegex(@"/First (\d+)")]
    private static partial Regex FirstPattern();

    [GeneratedRegex(@"/S/(\w+)")]
    private static partial Regex TypePattern();

    [GeneratedRegex(@"/P (\d+) 0 R")]
    private static partial Regex ParentPattern();

    [GeneratedRegex(@"/K\s*\[(.*?)\]", RegexOptions.Singleline)]
    private static partial Regex KidsPattern();

    [GeneratedRegex(@"(\d+) 0 R")]
    private static partial Regex ReferencePattern();
}
