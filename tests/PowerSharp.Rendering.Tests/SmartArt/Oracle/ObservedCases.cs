// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.SmartArt.Algorithms;
using PowerSharp.Rendering.SmartArt.TextFit;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.SmartArt;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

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
        Format(diagram.Diagram, test.GetProperty("nodes").EnumerateArray());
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
        IReadOnlyList<OutputShape> shapes = diagram.Run(size[0], size[1], SharedFonts.Provider);
        OracleReport report = LayoutOracle.Compare(expected, LayoutOracle.Read(shapes), size.Max() * LayoutUnits.EmuPerMillimeter);
        JsonElement[] texts = [.. test.GetProperty("shapes").EnumerateArray()];
        for (int i = 0; i < Math.Min(texts.Length, shapes.Count); i++)
        {
            CompareText(report, FormattableString.Invariant($"text {i + 1}"), texts[i], shapes[i]);
        }

        return report;
    }

    // The place of the text and what its parameters give, where the observation says it.
    private static void CompareText(OracleReport report, string name, JsonElement expected, OutputShape shape)
    {
        if (!expected.TryGetProperty("textBox", out JsonElement box) || !expected.TryGetProperty("paragraphs", out JsonElement paragraphs) || paragraphs.GetArrayLength() == 0)
        {
            return;
        }

        ShownTextFrame? frame = shape.TextFrame;
        if (frame is null)
        {
            report.Add(name, "place", "a text", "none");
            return;
        }

        double[] places = [.. box.EnumerateArray().Select(static value => value.GetDouble())];
        report.CheckBounds(name, "left", places[0], frame.Bounds.X.Emu);
        report.CheckBounds(name, "top", places[1], frame.Bounds.Y.Emu);
        report.CheckBounds(name, "width", places[2], frame.Bounds.Width.Emu);
        report.CheckBounds(name, "height", places[3], frame.Bounds.Height.Emu);
        Check("rotation", ((expected.TryGetProperty("textRotation", out JsonElement turn) ? turn.GetDouble() : 0) + 360) % 360, (frame.Rotation.Degrees + 360) % 360);
        TextMargins margins = frame.Margins;
        Check("body", expected.GetProperty("body").GetString()!.Trim(), FormattableString.Invariant(
            $"vert={(frame.IsVertical ? "vert" : "horz")} lIns={Emu(margins.Left)} tIns={Emu(margins.Top)} rIns={Emu(margins.Right)} bIns={Emu(margins.Bottom)} anchor={Token(frame.Anchor)} anchorCtr={(frame.CentersAnchor ? 1 : 0)}"));
        bool hasBullets = shape.Text.Any(static paragraph => paragraph.HasBullet);
        Check("paragraphs", string.Join(" | ", paragraphs.EnumerateArray().Select(static paragraph => paragraph.GetProperty("text").GetString() + ": " + paragraph.GetProperty("properties").GetString()!.Trim())),
            string.Join(" | ", shape.Text.Select(paragraph => Describe(shape, paragraph, hasBullets))));

        void Check(string what, object one, object other)
        {
            if (!one.Equals(other))
            {
                report.Add(name, what, one, other);
            }
        }

        static long Emu(double points)
        {
            return (long)Math.Round(points * 12700);
        }

        static string Token(TextAnchor anchor)
        {
            return anchor switch { TextAnchor.Top => "t", TextAnchor.Center => "ctr", _ => "b" };
        }
    }

    // As the drawing part says it.
    private static string Describe(OutputShape shape, ShownParagraph paragraph, bool hasBullets)
    {
        LayoutParagraphStyle style = TextAlgorithm.GetStyle(shape.Item, paragraph, hasBullets, (float)(paragraph.HasBullet ? shape.Block.SecondaryPt : shape.Block.PrimaryPt));
        string alignment = style.Alignment switch { LayoutAlignment.Left => "l", LayoutAlignment.Right => "r", _ => "ctr" };
        return FormattableString.Invariant(
            $"{string.Concat(paragraph.Source.Inlines.OfType<LayoutInline.Text>().Select(static run => run.Value))}: marL={Emu(style.MarginLeftPt)} lvl={style.Level} indent={Emu(style.IndentPt)} algn={alignment}{(style.RightToLeft ? " rtl=1" : string.Empty)} lnSpc(spcPct val={Percent(style.LineSpacing)}) spcBef(spcPct val=0) spcAft(spcPct val={Percent(style.SpaceAfter)}) {(paragraph.HasBullet ? "buChar char=\u2022" : "buNone")}");

        static long Emu(double points)
        {
            return (long)Math.Round(points * 12700);
        }

        static long Percent(LayoutSpacing spacing)
        {
            return (long)Math.Round(spacing.Value * 100_000);
        }
    }

    // What a node says beside its text; the order is that of the document.
    private static void Format(SmartArtDiagram diagram, IEnumerable<JsonElement> nodes)
    {
        IReadOnlyList<SmartArtNode> all = diagram.GetAllNodes();
        int index = 0;
        foreach (JsonElement node in nodes)
        {
            Apply(node);
        }

        void Apply(JsonElement node)
        {
            SmartArtNode target = all[index++];
            if (node.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            if (node.TryGetProperty("rightToLeft", out JsonElement direction) && direction.GetBoolean())
            {
                foreach (Paragraph paragraph in target.Text.Paragraphs)
                {
                    paragraph.Properties.RightToLeft = true;
                }
            }

            if (node.TryGetProperty("nodes", out JsonElement children))
            {
                foreach (JsonElement child in children.EnumerateArray())
                {
                    Apply(child);
                }
            }
        }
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
