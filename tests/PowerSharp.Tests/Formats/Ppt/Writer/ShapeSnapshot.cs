// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>What a shape looks like, as text: the values in effect, with the precision that the binary format has.</summary>
internal static class ShapeSnapshot
{
    private const ShapeLockFlags NewLocks = ShapeLockFlags.ChangeArrowheads | ShapeLockFlags.ChangeShapeType;

    /// <summary>Describes a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="theme">The theme of its page.</param>
    /// <param name="outlines">Whether presets are described by their outline too.</param>
    /// <returns>The lines of the description.</returns>
    /// <remarks>The locks of the arrowheads and of the shape type have no bit in the format, and the automatic black and white mode is the one of a shape without any.</remarks>
    internal static string Take(Shape shape, EffectiveTheme theme, bool outlines = false)
    {
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        var lines = new List<string>
        {
            FormattableString.Invariant($"{shape.Kind} '{shape.Name}' '{shape.AltText}' hidden={shape.IsHidden} locks={shape.Locks & ~NewLocks} bw={(shape.BlackWhiteMode is BlackWhiteMode.Automatic ? null : shape.BlackWhiteMode)}"),
            FormattableString.Invariant($"frame {Unit(frame.X)} {Unit(frame.Y)} {Unit(frame.Width)} {Unit(frame.Height)} r={frame.Rotation.Units / 60000.0:F2} h={frame.FlipHorizontal} v={frame.FlipVertical}"),
        };
        if (shape is GroupShape group)
        {
            lines.AddRange(group.Shapes.Select(child => Take(child, theme, outlines)));
            return string.Join('\n', lines);
        }

        ShapeGeometry? geometry = shape switch
        {
            AutoShape auto => auto.GetEffectiveGeometry().Value,
            Connector connector => connector.GetEffectiveGeometry().Value,
            PictureFrame picture => picture.GetEffectiveGeometry().Value,
            _ => null,
        };
        if (geometry is not null)
        {
            lines.Add(Describe(geometry, frame, outlines));
        }

        EffectiveShapeFormat format = shape.GetEffectiveFormat();
        lines.Add("fill " + Describe(format.Fill.Value, theme));
        EffectiveLine line = format.Line;
        if (line.IsVisible)
        {
            lines.Add(FormattableString.Invariant($"line {Describe(line.Fill.Value, theme)} w={line.Width.Value.Emu} {line.Cap.Value} {line.Compound.Value} {line.Dash.Value} {line.Join.Value}"));
            lines.Add(FormattableString.Invariant($"ends {End(line.Head.Value)} {End(line.Tail.Value)}"));
        }

        // The format has the preset shadows of PowerPoint 97 as ordinary ones; the model has the front one of two shadows.
        var effects = format.Effects.Value as EffectList;
        if ((effects?.OuterShadow ?? (effects?.PresetShadow is { } preset ? PresetShadowTable.Expand(preset)[^1] : null)) is { } shadow)
        {
            lines.Add(FormattableString.Invariant(
                $"shadow {Color(shadow.Color, theme)} d={shadow.Distance.Emu / 12700.0:F0} a={shadow.Direction.Units / 60000.0:F0} b={shadow.BlurRadius.Emu / 12700.0:F0} s={shadow.ScaleX.Units / 1000} {shadow.ScaleY.Units / 1000} k={shadow.SkewX.Units / 60000.0:F0} {shadow.SkewY.Units / 60000.0:F0}"));
        }

        if (shape is Connector { Start: var start, End: var end })
        {
            lines.Add(FormattableString.Invariant($"connects {start?.SiteIndex} {end?.SiteIndex}"));
        }

        if (shape is PictureFrame { Fill.SourceRect: { } crop })
        {
            lines.Add(FormattableString.Invariant($"crop {crop.Left.Units / 100} {crop.Top.Units / 100} {crop.Right.Units / 100} {crop.Bottom.Units / 100}"));
        }

        if ((shape as ITextBodyOwner)?.TextBody is { } body && body.Paragraphs.Any(static paragraph => paragraph.Items.Count > 0))
        {
            EffectiveTextBodyProperties text = body.GetEffective();
            lines.Add(FormattableString.Invariant(
                $"text {text.InsetLeft.Emu} {text.InsetTop.Emu} {text.InsetRight.Emu} {text.InsetBottom.Emu} {text.Wrap} {text.Anchor} {text.AnchorCenter} {text.VerticalType} r={text.Rotation.Units} fit={text.Autofit is Autofit.Shape} warp={(text.Warp?.Preset is TextWarpPreset.NoShape ? null : text.Warp?.Preset)}"));
            lines.Add(string.Join('|', body.Paragraphs.Select(static paragraph => string.Concat(paragraph.Items.OfType<Run>().Select(static run => run.Text)))));
        }

        return string.Join('\n', lines);
    }

    private static long Unit(Length value)
    {
        return (long)Math.Round(value.Emu / Length.EmuPerMasterUnit);
    }

    private static string End(LineEnd end)
    {
        return end.Type == LineEndType.None ? "none" : FormattableString.Invariant($"{end.Type}/{end.Width ?? LineEndSize.Medium}/{end.Length ?? LineEndSize.Medium}");
    }

    private static string Describe(ShapeGeometry geometry, ShapeFrame frame, bool outlines)
    {
        if (geometry is PresetGeometry preset && !outlines)
        {
            IEnumerable<string> values = preset.DescribeAdjustments(frame.Width, frame.Height).Select(info => (preset.GetAdjustment(info.Name) / 100.0).ToString("F0", CultureInfo.InvariantCulture));
            return preset.Preset + " " + string.Join(',', values);
        }

        // The outline in units of a thousandth of the frame.
        EvaluatedGeometry outline = GeometryEvaluator.Evaluate(geometry, frame.Width, frame.Height);
        double x = Math.Max(frame.Width.Emu, 1) / 500.0;
        double y = Math.Max(frame.Height.Emu, 1) / 500.0;
        return "custom " + string.Join(' ', outline.Paths.Select(path => path.Fill == PathFillMode.None ? "open" : "filled")) + " " + string.Join(
            ' ',
            outline.Paths.SelectMany(static path => path.Segments).Select(segment => FormattableString.Invariant(
                $"{segment.Kind}({segment.X1 / x:F0},{segment.Y1 / y:F0},{segment.X2 / x:F0},{segment.Y2 / y:F0},{segment.X3 / x:F0},{segment.Y3 / y:F0})"))).Replace("-0", "0", StringComparison.Ordinal);
    }

    private static string Describe(Fill fill, EffectiveTheme theme)
    {
        return fill switch
        {
            SolidFill solid => Color(solid.Color, theme),
            GradientFill gradient => Describe(gradient, theme),
            // PowerPoint 2007 has six patterns more than the format; one of them has the cells of another.
            PatternFill { Pattern: { } preset } when preset != PresetPattern.Cross && !PatternMaskTable.Patterns.Contains(preset) => "picture tiled image/png",
            PatternFill pattern => (pattern.Pattern == PresetPattern.Cross ? PresetPattern.LargeGrid : pattern.Pattern) + " " + Color(pattern.Foreground!, theme) + " " + Color(pattern.Background!, theme),
            PictureFill picture => "picture " + (picture.Mode is TileMode ? "tiled" : "stretched") + " " + picture.Blip.Image?.ContentType,
            _ => fill.GetType().Name,
        };
    }

    private static string Describe(GradientFill gradient, EffectiveTheme theme)
    {
        // The same colors can go the other way.
        if (gradient.Shading is LinearShading { Angle: var angle } && angle >= Angle.FromDegrees(180))
        {
            gradient = Fill.LinearGradient(angle - Angle.FromDegrees(180), [.. gradient.Stops.Reverse().Select(static stop => new GradientStop(Ratio.One - stop.Position, stop.Color))]);
        }

        string shading = gradient.Shading switch
        {
            LinearShading linear => FormattableString.Invariant($"linear {linear.Angle.Units / 60000.0:F0}"),
            PathShading path => FormattableString.Invariant($"{path.Kind} {path.FocusRect?.Left.Units / 1000} {path.FocusRect?.Top.Units / 1000} {path.FocusRect?.Right.Units / 1000}"),
            _ => "none",
        };
        return shading + " " + string.Join(' ', gradient.Stops.OrderBy(static stop => stop.Position).Select(stop => FormattableString.Invariant($"{stop.Position.Units / 1000.0:F0}:{Color(stop.Color, theme)}")));
    }

    private static string Color(ColorSpec color, EffectiveTheme theme)
    {
        ColorF value = theme.Resolve(color);
        return Quantization.ToRgb24(value) + FormattableString.Invariant($"/{value.A * 100:F0}");
    }
}
