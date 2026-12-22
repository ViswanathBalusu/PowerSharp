// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Text;
using PowerSharp.SmartArt;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.SmartArt.Oracle;

/// <summary>
/// The observations of corpus/smartart/units and corpus/smartart/engine: small definitions of our own, with the shapes that PowerPoint 16.0 build 20625 made of
/// them. The engine has to make the same ones, within the tolerances of TR-SMA-005.
/// </summary>
internal static class ObservedCases
{
    /// <summary>Gets the names of the cases of a file, those that start with a prefix or all.</summary>
    public static IEnumerable<object[]> Names(string file, string prefix = "")
    {
        using JsonDocument document = Open(file);
        return [.. document.RootElement.GetProperty("cases").EnumerateArray().Select(static test => test.GetProperty("name").GetString()!)
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal)).Select(static name => new object[] { name })];
    }

    public static void Check(string file, string name)
    {
        OracleReport report = Compare(file, name);
        Assert.IsTrue(report.Passes, name + ": " + report);
    }

    public static OracleReport Compare(string file, string name)
    {
        using JsonDocument document = Open(file);
        JsonElement test = document.RootElement.GetProperty("cases").EnumerateArray().Single(test => test.GetProperty("name").GetString() == name);
        using var diagram = new TestDiagram(test.GetProperty("layout").GetString()!, [.. test.GetProperty("nodes").EnumerateArray().Select(Node)], "Calibri");
        if (test.TryGetProperty("custom", out JsonElement edits))
        {
            PresentationInstance[] items = [.. PresentationTreeBuilder.Build(diagram.Diagram.Data, diagram.Diagram.Definitions!.Layout!).Instances];
            foreach (JsonElement edit in edits.EnumerateArray())
            {
                PresentationInstance item = items.Where(item => item.LayoutNode.Name == edit.GetProperty("item").GetString()).ElementAt(edit.GetProperty("index").GetInt32());
                item.Existing!.PropertySet!.CustomPlacement = Placement(edit);
            }
        }

        OracleShape[] expected = [.. test.GetProperty("shapes").EnumerateArray().Select(Shape)];
        bool hasText = expected.Any(static shape => shape.FirstSize is not null || shape.BulletSize is not null);
        bool hasFont = SharedFonts.Provider.Resolve(new FontRequest("Calibri")).Face?.FamilyName == "Calibri";
        if (hasText && !hasFont)
        {
            Assert.Inconclusive("The observation holds for Calibri, which this computer does not have.");
        }

        double[] size = [.. test.GetProperty("size").EnumerateArray().Select(static value => value.GetDouble() / LayoutUnits.EmuPerMillimeter)];
        OracleShape[] actual = LayoutOracle.Read(diagram.Run(size[0], size[1], SharedFonts.Provider));
        return LayoutOracle.Compare(expected, actual, size.Max() * LayoutUnits.EmuPerMillimeter);
    }

    private static OracleShape Shape(JsonElement shape)
    {
        double[] box = [.. shape.GetProperty("box").EnumerateArray().Select(static value => value.GetDouble())];
        return new OracleShape(
            "observed", shape.GetProperty("geometry").GetString()!, box[0], box[1], box[2], box[3], Number(shape, "rotation") ?? 0, Number(shape, "font"), Number(shape, "bulletFont"))
        {
            Adjustments = shape.TryGetProperty("adjust", out JsonElement adjust) ? [.. adjust.EnumerateArray().Select(static value => value.GetDouble())] : null,
            Path = shape.TryGetProperty("path", out JsonElement path) ? path.GetString()![(path.GetString()!.IndexOf(':') + 1)..].Trim() : null,
            Ends = !shape.TryGetProperty("ends", out JsonElement ends) ? null
                : (ends.GetString()!.Contains("headEnd", StringComparison.Ordinal) ? "head" : string.Empty) + (ends.GetString()!.Contains("tailEnd", StringComparison.Ordinal) ? "tail" : string.Empty),
        };

        static double? Number(JsonElement shape, string name)
        {
            return shape.TryGetProperty(name, out JsonElement value) ? value.GetDouble() : null;
        }
    }

    private static PointCustomPlacement Placement(JsonElement edit)
    {
        return new PointCustomPlacement
        {
            Angle = Number("custAng"),
            FlipHorizontal = Number("custFlipHor") is { } horizontal ? horizontal == 1 : null,
            FlipVertical = Number("custFlipVert") is { } vertical ? vertical == 1 : null,
            SizeX = Number("custSzX"),
            SizeY = Number("custSzY"),
            ScaleX = Number("custScaleX"),
            ScaleY = Number("custScaleY"),
            LinearFactorX = Number("custLinFactX"),
            LinearFactorY = Number("custLinFactY"),
            NeighborFactorX = Number("custLinFactNeighborX"),
            NeighborFactorY = Number("custLinFactNeighborY"),
            RadialScale = Number("custRadScaleRad"),
            RadialIncrement = Number("custRadScaleInc"),
        };

        int? Number(string name)
        {
            return edit.TryGetProperty(name, out JsonElement value) ? int.Parse(value.GetString()!, System.Globalization.CultureInfo.InvariantCulture) : null;
        }
    }

    private static SmartArtNodeSpec Node(JsonElement node)
    {
        return node.ValueKind == JsonValueKind.String
            ? new SmartArtNodeSpec(node.GetString())
            : new SmartArtNodeSpec(
                node.GetProperty("text").GetString(),
                node.TryGetProperty("nodes", out JsonElement children) ? [.. children.EnumerateArray().Select(Node)] : null,
                node.TryGetProperty("assistant", out JsonElement assistant) && assistant.GetBoolean());
    }

    private static JsonDocument Open(string file)
    {
        return JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path("corpus/smartart/" + file + ".json")));
    }
}
