// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>
/// The shapes of a .ppt file, read by the drawing readers of S22.08 to S22.11 without the rest of the load pipeline, and a description of a shape
/// that is the same for two models that look the same: what a value that is not declared means is written out.
/// </summary>
internal sealed class PptDeck : IPptShapeSink, IDisposable
{
    private readonly OperationScope _scope;

    private PptDeck(OperationScope scope, Presentation presentation, CollectingDiagnosticsSink sink)
    {
        _scope = scope;
        Presentation = presentation;
        Sink = sink;
    }

    public Presentation Presentation { get; }

    public CollectingDiagnosticsSink Sink { get; }

    public List<PptShapeContext> Contexts { get; } = [];

    public List<DrawingResult> Drawings { get; } = [];

    public ConversionReport Report { get; private set; } = null!;

    public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value).Distinct()];

    public static PptDeck Load(byte[] file)
    {
        OperationScope scope = SyntheticPpt.Scope(out CollectingDiagnosticsSink sink);
        var deck = new PptDeck(scope, Presentation.Create(), sink);
        var ppt = PptReader.Open(new MemoryStream(file, false), null, new PptLoadOptions(), scope);
        Assert.IsTrue(SlideListReader.TryRead(ppt.Store, scope.Diagnostics, out SlideLists? lists));
        Assert.AreEqual(PersistLookupStatus.Found, ppt.Store.TryGet(ppt.Directory.CurrentEdit.DocPersistIdRef, PersistObjectRecordKind.Document, out PersistObject document));
        var builder = new PptLoadReportBuilder(DocumentFormat.Ppt, true);
        var group = DrawingGroup.Read(
            ppt,
            document.Reader,
            DrawingReader.Find(document.Reader, document.Record, RecordType.DrawingGroup),
            deck.Presentation,
            scope.Diagnostics,
            builder);
        var reader = new DrawingReader(group);
        while (deck.Presentation.Slides.Count > 0)
        {
            deck.Presentation.Slides.RemoveAt(0);
        }

        foreach (SlideListEntry entry in lists!.Slides)
        {
            Assert.AreEqual(PersistLookupStatus.Found, ppt.Store.TryGet(entry.PersistIdRef, PersistObjectRecordKind.Slide, out PersistObject record));
            Slide slide = deck.Presentation.Slides.Add(deck.Presentation.Masters[0].Layouts[0]);
            foreach (Shape shape in slide.Shapes.Shapes.ToArray())
            {
                _ = slide.Shapes.Shapes.Remove(shape);
            }

            deck.Drawings.Add(reader.Read(record.Reader, record.Record, slide, deck));
        }

        deck.Report = builder.Build();
        return deck;
    }

    public void OnShape(in PptShapeContext context)
    {
        Contexts.Add(context);
    }

    public void Dispose()
    {
        _scope.Dispose();
    }

    /// <summary>Compares the shapes of two presentations.</summary>
    /// <param name="actual">The shapes that were read from a .ppt file.</param>
    /// <param name="expected">The shapes of the .pptx file that PowerPoint made of it.</param>
    /// <param name="count">The number of shapes that were compared.</param>
    /// <param name="filter">Chooses the shapes to compare; the shapes of a slide are then paired by name, and one that PowerPoint left out is passed over.</param>
    /// <returns>What differs, one line each.</returns>
    public static List<string> Compare(Presentation actual, Presentation expected, out int count, Func<Shape, bool>? filter = null)
    {
        var differences = new List<string>();
        count = 0;
        Assert.AreEqual(expected.Slides.Count, actual.Slides.Count);
        for (int i = 0; i < expected.Slides.Count; i++)
        {
            Shape[] left = [.. actual.Slides[i].Shapes.Descendants()];
            Shape[] right = [.. expected.Slides[i].Shapes.Descendants()];
            if (filter is not null)
            {
                right = [.. right.Where(filter)];
                left = [.. right.Select(shape => left.Single(other => other.Name == shape.Name))];
            }

            if (left.Length != right.Length)
            {
                differences.Add(string.Create(CultureInfo.InvariantCulture, $"slide {i + 1}: {left.Length} shapes instead of {right.Length}"));
            }

            for (int j = 0; j < Math.Min(left.Length, right.Length); j++)
            {
                count++;
                Dictionary<string, string> ours = Describe(left[j], actual);
                Dictionary<string, string> theirs = Describe(right[j], expected);
                foreach (string key in ours.Keys.Union(theirs.Keys))
                {
                    string a = ours.GetValueOrDefault(key, "-");
                    string b = theirs.GetValueOrDefault(key, "-");

                    // PowerPoint rounds the points of outlines to units of 1/21600 of the shape.
                    if (!IsNear(a, b, key.StartsWith("path", StringComparison.Ordinal) || key is "sites" or "text rect" ? 300 : 1))
                    {
                        differences.Add(string.Create(CultureInfo.InvariantCulture, $"slide {i + 1} '{right[j].Name}' {key}: {a} instead of {b}"));
                    }
                }
            }
        }

        return differences;
    }

    /// <summary>Tells whether the team rewrote the property table of a shape after PowerPoint saved the file: its name is S and a number.</summary>
    public static bool IsRewritten(Shape shape)
    {
        return Regex.IsMatch(shape.Name, @"^S\d+$");
    }

    /// <summary>Describes a shape.</summary>
    public static Dictionary<string, string> Describe(Shape shape, Presentation presentation)
    {
        var text = new Dictionary<string, string>
        {
            ["kind"] = shape.Kind.ToString(),
            ["name"] = shape.Name,
            ["alt"] = shape.AltText ?? string.Empty,
            ["hidden"] = shape.IsHidden.ToString(),
        };
        if (shape is GroupShape group)
        {
            text["frame"] = group.DeclaredGroupTransform is { } g ? $"{Of(g.Offset)} {Of(g.Extent)} {Of(g.ChildOffset)} {Of(g.ChildExtent)} r{g.Rotation?.Units ?? 0} {g.FlipHorizontal ?? false} {g.FlipVertical ?? false}" : "none";
        }
        else
        {
            text["frame"] = shape.DeclaredTransform is { } f ? $"{Of(f.Offset)} {Of(f.Extent)} r{f.Rotation?.Units ?? 0} {f.FlipHorizontal ?? false} {f.FlipVertical ?? false}" : "none";
        }

        (ShapeGeometry? geometry, ShapeFormat? format) = shape switch
        {
            AutoShape auto => (auto.Geometry, auto.Format),
            Connector connector => (connector.Geometry, connector.Format),
            PictureFrame picture => (picture.Geometry, picture.Format),
            _ => (null, null),
        };
        if (geometry is not null)
        {
            Describe(geometry, shape.DeclaredTransform?.Extent ?? default, text);
        }

        if (format is not null)
        {
            Describe(format, presentation, text);
        }

        switch (shape)
        {
            case AutoShape auto:
                text["background"] = auto.UseBackgroundFill.ToString();
                if (auto.TextBody is { } body)
                {
                    Describe(body, presentation, text);
                }

                break;
            case Connector connector:
                text["ends"] = $"{NameOf(connector, connector.Start)}.{connector.Start?.SiteIndex} {NameOf(connector, connector.End)}.{connector.End?.SiteIndex}";
                break;
            case PictureFrame picture:
                text["picture"] = Of(picture.Fill, presentation);
                break;
            default:
                break;
        }

        return text;
    }

    private static void Describe(TextBody body, Presentation presentation, Dictionary<string, string> text)
    {
        TextBodyProperties p = body.Properties;
        text["body"] = $"{p.Wrap ?? TextWrapping.Square} {p.Anchor ?? TextAnchor.Top} {p.AnchorCenter ?? false} {p.VerticalType ?? VerticalTextKind.Horizontal} r{p.Rotation?.Units ?? 0} "
            + $"{p.InsetLeft?.Emu ?? 91440},{p.InsetTop?.Emu ?? 45720},{p.InsetRight?.Emu ?? 91440},{p.InsetBottom?.Emu ?? 45720} {p.Autofit?.GetType().Name ?? "None"} {p.FromWordArt ?? false}";
        if (p.Warp is not { } warp)
        {
            return;
        }

        text["warp"] = warp.Preset + " " + string.Join(' ', warp.Adjustments.Select(static guide => guide.Name + guide.Formula));
        text["paragraphs"] = body.Paragraphs.Count.ToString(CultureInfo.InvariantCulture);
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            foreach (Run run in paragraph.Items.OfType<Run>())
            {
                RunProperties r = run.Properties;
                string key = "run " + text.Count.ToString(CultureInfo.InvariantCulture);
                text[key] = $"{paragraph.Properties.Alignment ?? TextAlignment.Left} '{run.Text}' {r.Size?.Emu} b{r.Bold ?? false} i{r.Italic ?? false} spc{r.Spacing?.Emu ?? 0} kern{r.KerningMinSize?.Emu} norm{r.NormalizeHeight ?? false} {r.Latin?.Typeface}"
                    + $" {Of(r.Fill, presentation)} {Of(r.Outline, presentation)} {Of(r.Effects)}";
            }
        }
    }

    private static void Describe(ShapeFormat format, Presentation presentation, Dictionary<string, string> text)
    {
        text["fill"] = Of(format.Fill, presentation);
        text["line"] = Of(format.Line, presentation);
        text["effects"] = Of(format.Effects);
        text["scene"] = format.Scene3D is { } s ? $"{s.Camera?.Preset} {Of(s.Camera?.Rotation)} {s.LightRig?.Rig} {s.LightRig?.Direction}" : "none";
        text["3d"] = format.Shape3D is { } d
            ? $"z{d.Z?.Emu ?? 0} e{d.ExtrusionHeight?.Emu ?? 0} {d.Material} {Of(d.Top)} {Of(d.Bottom)} {d.ExtrusionColor} {d.ContourColor}"
            : "none";
    }

    private static void Describe(ShapeGeometry geometry, Size2D extent, Dictionary<string, string> text)
    {
        if (geometry is PresetGeometry preset)
        {
            // The PPTX file of PowerPoint states the defaults too; ours has only what differs. Both are compared by value.
            text["geometry"] = preset.Preset + " " + string.Join(' ', PresetGeometry.Create(preset.Preset).DescribeAdjustments().Select(a => a.Name + "=" + preset.GetAdjustment(a.Name).ToString(CultureInfo.InvariantCulture)));
            return;
        }

        EvaluatedGeometry evaluated = GeometryEvaluator.Evaluate(geometry, extent.Width, extent.Height);
        text["geometry"] = "custom";
        foreach (EvaluatedPath path in evaluated.Paths)
        {
            // Outlines that are drawn the same way count as one path.
            string key = $"path {path.Fill} {path.Stroke}";
            text[key] = text.GetValueOrDefault(key) + " " + string.Join(' ', path.Segments.Select(static s => string.Create(CultureInfo.InvariantCulture, $"{s.Kind} {s.X1:F0} {s.Y1:F0} {s.X2:F0} {s.Y2:F0} {s.X3:F0} {s.Y3:F0}")));
        }

        text["sites"] = string.Join(' ', evaluated.ConnectionSites.Select(static s => string.Create(CultureInfo.InvariantCulture, $"{s.X:F0} {s.Y:F0} {s.Direction:F0}")));
        EvaluatedRect rect = evaluated.TextRect;
        text["text rect"] = string.Create(CultureInfo.InvariantCulture, $"{rect.Left:F0} {rect.Top:F0} {rect.Right:F0} {rect.Bottom:F0}");
    }

    private static string? NameOf(Connector connector, ConnectionEnd? end)
    {
        return end is { } glued ? connector.Tree?.FindById(glued.ShapeId)?.Name : null;
    }

    private static string Of(Point2D? point)
    {
        return point is { } p ? $"{p.X.Emu},{p.Y.Emu}" : "-";
    }

    private static string Of(Size2D? size)
    {
        return size is { } s ? $"{s.Width.Emu}x{s.Height.Emu}" : "-";
    }

    private static string Of(Rotation3D? rotation)
    {
        return rotation is { } r ? $"{r.Latitude.Units}/{r.Longitude.Units}/{r.Revolution.Units}" : "0/0/0";
    }

    private static string Of(Bevel3D? bevel)
    {
        return bevel is { } b ? $"{b.Width?.Emu}x{b.Height?.Emu}{b.Preset}" : "flat";
    }

    private static string Of(LineProperties? line, Presentation presentation)
    {
        if (line is null || line.Fill is NoFill)
        {
            return "none";
        }

        return $"{line.Width?.Emu ?? 9525} {line.Cap ?? LineCap.Flat} {line.Compound ?? CompoundLine.Single} {(line.Dash is PresetDash dash ? dash.Value : PresetLineDash.Solid)} "
            + $"{line.Join switch { MiterJoin miter => $"miter{miter.Limit?.Units}", BevelJoin => "bevel", _ => "round" }} {Of(line.Head)}/{Of(line.Tail)} {Of(line.Fill, presentation)}";
    }

    private static string Of(LineEnd? end)
    {
        return end is null || end.Type == LineEndType.None ? "no" : $"{end.Type}{end.Width ?? LineEndSize.Medium}{end.Length ?? LineEndSize.Medium}";
    }

    private static string Of(EffectProperties? effects)
    {
        return effects is EffectList { OuterShadow: { } s }
            ? $"shadow {s.Color} b{s.BlurRadius.Emu} d{s.Distance.Emu} a{s.Direction.Units} {s.ScaleX.Units}/{s.ScaleY.Units} {s.SkewX.Units}/{s.SkewY.Units} {s.Alignment} {s.RotateWithShape}"
            : "none";
    }

    private static string Of(Fill? fill, Presentation presentation)
    {
        return fill switch
        {
            SolidFill solid => $"solid {solid.Color}",
            GradientFill gradient => $"gradient {string.Join(',', gradient.Stops.Select(static s => $"{s.Position.Units}:{s.Color}"))} "
                + gradient.Shading switch
                {
                    LinearShading linear => $"lin {linear.Angle.Units} {linear.Scaled ?? false}",
                    PathShading path => $"{path.Kind} {Of(path.FocusRect)}",
                    _ => "?",
                } + $" {gradient.RotateWithShape ?? true}",
            PatternFill pattern => $"pattern {pattern.Pattern} {pattern.Foreground} {pattern.Background}",
            PictureFill picture => $"picture {Of(picture.Blip.Image, presentation)} link:{picture.Blip.Link} crop:{Of(picture.SourceRect)} "
                + $"{(picture.Mode is TileMode tile ? $"{tile.OffsetX.Emu},{tile.OffsetY.Emu} {tile.ScaleX.Units}/{tile.ScaleY.Units} {tile.Alignment}" : "stretch")} [{string.Join(';', picture.Blip.Effects.Select(static e => e is LuminanceEffect l ? $"lum {l.Brightness.Units}/{l.Contrast.Units}" : e.ToString()))}]",
            _ => "none",
        };
    }

    private static string Of(RelativeRect? rect)
    {
        return rect is { } r ? $"{r.Left.Units}/{r.Top.Units}/{r.Right.Units}/{r.Bottom.Units}" : "0/0/0/0";
    }

    private static string Of(ImageReference? image, Presentation presentation)
    {
        return image is { } reference && !reference.IsDefault ? presentation.Blobs.Get(reference.Id).Length.ToString(CultureInfo.InvariantCulture) : "no image";
    }

    // Whole numbers may differ by 1, because both sides round.
    private static bool IsNear(string a, string b, long tolerance)
    {
        if (a == b)
        {
            return true;
        }

        string[] left = Regex.Split(a, @"(-?\d+)");
        string[] right = Regex.Split(b, @"(-?\d+)");
        return left.Length == right.Length && left.Zip(right).All(pair => pair.First == pair.Second
            || (long.TryParse(pair.First, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long x)
                && long.TryParse(pair.Second, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long y)
                && Math.Abs(x - y) <= tolerance));
    }
}
