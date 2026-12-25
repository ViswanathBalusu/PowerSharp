// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Formats.Conversion;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Transitions;

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>
/// Compares the models of two presentations, one of which came through another format, and looks for a loss for each difference. The suites of the lossless round trips through ODP and
/// PPT share it.
/// </summary>
internal sealed class PresentationComparison
{
    private readonly Dictionary<string, SortedSet<string>> _losses = new(StringComparer.Ordinal);
    private readonly string _rule;
    private readonly long _tolerance;
    private readonly IReadOnlyDictionary<string, string[]> _explains;
    private readonly string[] _replaced;
    private string _part = "(presentation)";

    /// <summary>Initializes a comparison.</summary>
    /// <param name="rule">The rule of the findings.</param>
    /// <param name="toleranceEmu">By how much a frame may move, which the lengths of the format in the middle say.</param>
    /// <param name="losses">The losses that the conversion reported and that may explain a difference; none for a round trip in which nothing may be lost.</param>
    /// <param name="explains">The losses that explain a difference of an aspect: a code, or a code with a feature.</param>
    /// <param name="replaced">The losses of an object that is written as something else: whatever is different about the element follows from it.</param>
    public PresentationComparison(string rule, long toleranceEmu, IReadOnlyList<ConversionLoss> losses, IReadOnlyDictionary<string, string[]> explains, string[] replaced)
    {
        _rule = rule;
        _tolerance = toleranceEmu;
        _explains = explains;
        _replaced = replaced;
        foreach (ConversionLoss loss in losses)
        {
            string key = loss.Target is { } target ? target.WithRange(null).ToString() : string.Empty;
            if (!_losses.TryGetValue(key, out SortedSet<string>? codes))
            {
                _losses.Add(key, codes = new SortedSet<string>(StringComparer.Ordinal));
            }

            _ = codes.Add(loss.Code);
            _ = codes.Add(loss.Code + ":" + loss.Feature);
        }
    }

    public List<RoundTripFinding> Failures { get; } = [];

    public List<RoundTripFinding> Accepted { get; } = [];

    public void Compare(Presentation source, Presentation result)
    {
        Check(null, "slide size", Show(source.SlideSize.Width.Emu, source.SlideSize.Height.Emu), Show(result.SlideSize.Width.Emu, result.SlideSize.Height.Emu));
        Check(null, "title", source.Properties.Core.Title ?? string.Empty, result.Properties.Core.Title ?? string.Empty);
        Check(null, "sections", Sections(source), Sections(result));
        Check(null, "masters", Count(source.Masters.Count), Count(result.Masters.Count));
        for (int i = 0; i < Math.Min(source.Masters.Count, result.Masters.Count); i++)
        {
            SlideMaster before = source.Masters[i];
            SlideMaster after = result.Masters[i];
            _part = "master " + Count(i + 1);
            Check(before, "name", before.Name ?? string.Empty, after.Name ?? string.Empty);
            ComparePage(before, after);
            CompareLayouts(source, before, after, "master " + Count(i + 1) + " layout ");
        }

        _part = "(presentation)";
        Check(null, "slides", Count(source.Slides.Count), Count(result.Slides.Count));
        for (int i = 0; i < Math.Min(source.Slides.Count, result.Slides.Count); i++)
        {
            Slide before = source.Slides[i];
            Slide after = result.Slides[i];
            _part = "slide " + Count(i + 1);
            Check(before, "hidden", before.Hidden.ToString(), after.Hidden.ToString());
            Check(before, "layout", LayoutOf(source, before), LayoutOf(result, after));
            Check(before, "notes", NotesOf(before), NotesOf(after));
            Check(before, "comments", Count(before.Comments.Count), Count(after.Comments.Count));
            Check(before, "transition", TransitionOf(before), TransitionOf(after));
            Check(before, "effects", EffectsOf(before), EffectsOf(after));
            ComparePage(before, after);
        }
    }

    // A layout that no slide has is left out, which the report says (FR-ODP-374). The others come back in their order.
    private void CompareLayouts(Presentation source, SlideMaster before, SlideMaster after, string part)
    {
        var left = new Queue<SlideLayout>(after.Layouts);
        foreach (SlideLayout layout in before.Layouts)
        {
            _part = part + layout.Name;
            if (left.TryPeek(out SlideLayout? other) && other.Name == layout.Name)
            {
                _ = left.Dequeue();
                Check(layout, "layout type", layout.LayoutType.ToString(), other.LayoutType.ToString());
                ComparePage(layout, other);
            }
            else
            {
                Report(layout, null, source.Slides.Any(slide => ReferenceEquals(slide.Layout, layout)) ? "layout" : "unused layout", layout.Name, null);
            }
        }

        foreach (SlideLayout extra in left)
        {
            _part = part + extra.Name;
            Report(before, null, "added layout", null, extra.Name);
        }
    }

    private void ComparePage(SlideBase before, SlideBase after)
    {
        CompareShapes(before, before.Shapes.Shapes, after.Shapes.Shapes, "/");
    }

    // Shapes are compared in their order. When the number differs, the names find the ones that belong together.
    private void CompareShapes(ModelNode owner, ShapeCollection before, ShapeCollection after, string path)
    {
        var left = new List<Shape>(after);
        foreach (Shape shape in before)
        {
            int place = before.Count == after.Count ? 0 : left.FindIndex(other => other.Name == shape.Name);
            string own = path + shape.Name + "[" + Count(shape.ZIndex + 1) + "]";
            if (place < 0 || left.Count == 0)
            {
                Report(shape, own, "shape", shape.Kind + " " + shape.Name, null);
                continue;
            }

            Shape other = left[place];
            left.RemoveAt(place);
            CompareShape(shape, other, own);
        }

        foreach (Shape extra in left)
        {
            Report(owner, path + extra.Name, "added shape", null, extra.Kind + " " + extra.Name);
        }
    }

    private void CompareShape(Shape before, Shape after, string path)
    {
        Check(before, "kind", before.Kind.ToString(), after.Kind.ToString(), path);
        Check(before, "name", before.Name, after.Name, path);
        Check(before, "alt text", before.AltText ?? string.Empty, after.AltText ?? string.Empty, path);
        Check(before, "hidden", before.IsHidden.ToString(), after.IsHidden.ToString(), path);
        Check(before, "placeholder", before.Placeholder?.Type.ToString() ?? string.Empty, after.Placeholder?.Type.ToString() ?? string.Empty, path);
        Check(before, "click action", ActionOf(before.ClickAction), ActionOf(after.ClickAction), path);
        CompareFrame(before, after, path);
        Check(before, "geometry", GeometryOf(before), GeometryOf(after), path);
        Check(before, "text", TextOf(before), TextOf(after), path);
        Check(before, "fill", FillOf(before), FillOf(after), path);
        switch (before, after)
        {
            case (GroupShape group, GroupShape other):
                CompareShapes(before, group.Shapes, other.Shapes, path + "/");
                break;
            case (Table table, Table other):
                Check(before, "table size", Count(table.Rows.Count) + "x" + Count(table.Columns.Count), Count(other.Rows.Count) + "x" + Count(other.Columns.Count), path);
                long[] grid = GridOf(table);
                long[] otherGrid = GridOf(other);

                // A row without a height is as high as its text; the least height that is read is one point.
                if (grid.Length == otherGrid.Length && grid.Zip(otherGrid).Any(pair => Math.Abs(pair.First - pair.Second) > (pair.First == 0 ? Length.EmuPerPoint : _tolerance)))
                {
                    Report(before, path, "table grid", Show(grid), Show(otherGrid));
                }

                Check(before, "table text", TextOf(table), TextOf(other), path);
                break;
            case (ChartFrame chart, ChartFrame other):
                Check(before, "chart", ChartOf(chart.Chart), ChartOf(other.Chart), path);
                break;
            case (PictureFrame picture, PictureFrame other):
                Check(before, "image", picture.Image is null ? "none" : "image", other.Image is null ? "none" : "image", path);
                break;
        }
    }

    private void CompareFrame(Shape before, Shape after, string path)
    {
        ShapeFrame? left = before.GetEffectiveFrame().Value;
        ShapeFrame? right = after.GetEffectiveFrame().Value;
        if (left is not { } a || right is not { } b)
        {
            Check(before, "frame", left is null ? "none" : "frame", right is null ? "none" : "frame", path);
            return;
        }

        // The size of a table is that of its columns and rows, whatever its frame says.
        bool isClose = Close(a.X.Emu, b.X.Emu) && Close(a.Y.Emu, b.Y.Emu) && (before is Table || (Close(a.Width.Emu, b.Width.Emu) && Close(a.Height.Emu, b.Height.Emu)));
        if (!isClose)
        {
            Report(before, path, "frame", Show(a.X.Emu, a.Y.Emu, a.Width.Emu, a.Height.Emu), Show(b.X.Emu, b.Y.Emu, b.Width.Emu, b.Height.Emu));
        }

        double turn = Math.Abs(a.Rotation.Degrees - b.Rotation.Degrees) % 360;
        if (Math.Min(turn, 360 - turn) > 0.02 || a.FlipHorizontal != b.FlipHorizontal || a.FlipVertical != b.FlipVertical)
        {
            Report(before, path, "rotation", Turn(a), Turn(b));
        }

        bool Close(long x, long y)
        {
            return Math.Abs(x - y) <= _tolerance;
        }

        static string Turn(ShapeFrame frame)
        {
            return frame.Rotation.Degrees.ToString("0.##", CultureInfo.InvariantCulture) + (frame.FlipHorizontal ? " H" : string.Empty) + (frame.FlipVertical ? " V" : string.Empty);
        }
    }

    private void Check(ModelNode? owner, string aspect, string before, string after, string? path = null)
    {
        if (!string.Equals(before, after, StringComparison.Ordinal))
        {
            Report(owner, path, aspect, before, after);
        }
    }

    private void Report(ModelNode? owner, string? path, string aspect, string? before, string? after)
    {
        string? code = FindLoss(owner, aspect);
        (code is null ? Failures : Accepted).Add(new RoundTripFinding(_rule, _part, path, aspect, before, after, code));
    }

    // A loss of the element, of what holds it, or of the whole presentation.
    private string? FindLoss(ModelNode? owner, string aspect)
    {
        var codes = new SortedSet<string>(StringComparer.Ordinal);
        for (ModelNode? node = owner; node is not null; node = node.Parent)
        {
            if (ElementRef.TryOf(node, out ElementRef? target) && _losses.TryGetValue(target.WithRange(null).ToString(), out SortedSet<string>? found))
            {
                codes.UnionWith(found);
            }
        }

        if (_losses.TryGetValue(string.Empty, out SortedSet<string>? deck))
        {
            codes.UnionWith(deck);
        }

        string[] explaining = _explains.GetValueOrDefault(aspect, []);
        _ = codes.RemoveWhere(code => !explaining.Contains(code) && !_replaced.Contains(code));
        return codes.Count == 0 ? null : string.Join(' ', codes);
    }

    private static string Sections(Presentation presentation)
    {
        return string.Join("; ", presentation.Sections.Select(static section => section.Name + ": " + string.Join(',', section.Slides.Select(static slide => Count(slide.Index)))));
    }

    private static string LayoutOf(Presentation presentation, Slide slide)
    {
        if (slide.Layout is not { Master: { } master } layout)
        {
            return "none";
        }

        int place = 0;
        while (place < presentation.Masters.Count && !ReferenceEquals(presentation.Masters[place], master))
        {
            place++;
        }

        return Count(place + 1) + "/" + layout.Name;
    }

    private static string NotesOf(Slide slide)
    {
        return slide.Notes?.NotesText is { } body ? AgentText.GetText(body) : string.Empty;
    }

    private static string TransitionOf(Slide slide)
    {
        // No transition and a cut that is not through black look the same: the next slide is there.
        return slide.Transition is not { } transition ? string.Empty
            : transition is { Kind: TransitionKind.None } or { Kind: TransitionKind.Cut, Options: ThroughBlackOptions { ThroughBlack: false } } ? transition.AdvanceAfter.ToString() ?? string.Empty
            : transition.Kind + " " + transition.AdvanceAfter;
    }

    private static string EffectsOf(Slide slide)
    {
        return slide.Timing is { HasRoot: true } timing ? Count(timing.MainSequence.Effects.Count) : "0";
    }

    private static string ActionOf(Hyperlink? action)
    {
        return action is null ? string.Empty : action.ActionType + " " + action.Url + " " + (action.TargetSlide is { } slide ? Count(slide.Index) : string.Empty);
    }

    private static string GeometryOf(Shape shape)
    {
        ShapeGeometry? geometry = shape switch
        {
            AutoShape auto => auto.GetEffectiveGeometry().Value,
            Connector connector => connector.GetEffectiveGeometry().Value,
            _ => null,
        };
        return geometry switch
        {
            null => string.Empty,
            // The two are the same straight line.
            PresetGeometry { Preset: PresetShape.Line } => nameof(PresetShape.StraightConnector1),
            PresetGeometry preset => preset.Preset.ToString(),
            _ => "custom",
        };
    }

    private static string FillOf(Shape shape)
    {
        return shape is AutoShape ? shape.GetEffectiveFormat().Fill.Value?.GetType().Name ?? string.Empty : string.Empty;
    }

    private static string TextOf(Shape shape)
    {
        if (shape is not AutoShape { TextBody: { } body })
        {
            return string.Empty;
        }

        if (shape.Placeholder?.Type is PlaceholderType.DateTime or PlaceholderType.SlideNumber)
        {
            // The text that a field had when it was shown last is not content: every program computes it again.
            body = body.Clone();
            foreach (TextField field in body.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<TextField>())
            {
                field.CachedText = "(field)";
            }
        }

        return AgentText.GetText(body);
    }

    private static long[] GridOf(Table table)
    {
        return [.. table.Columns.Select(static column => column.Width.Emu), .. table.Rows.Select(static row => row.Height.Emu)];
    }

    private static string TextOf(Table table)
    {
        return string.Join('|', table.Rows.SelectMany(static row => row.Cells).Select(static cell => cell.TextBody is { } body ? AgentText.GetText(body) : string.Empty));
    }

    private static string ChartOf(Chart chart)
    {
        return chart.IsReadable
            ? chart.Type + " " + string.Join(';', chart.Series.Select(static series => series.GetEffectiveName() + "=" + Count(series.Values.PointCount)))
            : "unreadable";
    }

    private static string Count(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string Show(params long[] values)
    {
        return string.Join(' ', values.Select(static value => value.ToString(CultureInfo.InvariantCulture)));
    }
}
