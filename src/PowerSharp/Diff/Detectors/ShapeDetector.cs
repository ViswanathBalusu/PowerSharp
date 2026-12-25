// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Diffing;

/// <summary>Compares geometry, bounds, rotation, fill, line, effects, alt text, hyperlinks and the image of two matched shapes.</summary>
internal sealed class ShapeDetector : IChangeDetector<Shape>
{
    public void Detect(Shape before, Shape after, DiffOptions options, ICollection<DiffChange> changes)
    {
        var sink = new ChangeSink(changes, DiffElementKind.Shape, ElementRef.Of(before), ElementRef.Of(after));

        ShapeGeometry? was = (before as AutoShape)?.Geometry;
        ShapeGeometry? now = (after as AutoShape)?.Geometry;
        sink.Add(!Equals(was, now), "geometry", Describe(was), Describe(now));

        DeclaredTransform? from = before.Transform;
        DeclaredTransform? to = after.Transform;
        sink.Number("bounds.x", from?.Offset?.X.Emu, to?.Offset?.X.Emu);
        sink.Number("bounds.y", from?.Offset?.Y.Emu, to?.Offset?.Y.Emu);
        sink.Number("bounds.width", from?.Extent?.Width.Emu, to?.Extent?.Width.Emu);
        sink.Number("bounds.height", from?.Extent?.Height.Emu, to?.Extent?.Height.Emu);
        sink.Add(from?.Rotation != to?.Rotation, "rotation", from?.Rotation?.ToString(), to?.Rotation?.ToString());
        sink.Flag("flipHorizontal", from?.FlipHorizontal == true, to?.FlipHorizontal == true);
        sink.Flag("flipVertical", from?.FlipVertical == true, to?.FlipVertical == true);

        if (options.IncludeFormatting)
        {
            (Fill? Fill, LineProperties? Line, EffectProperties? Effects) old = FormatOf(before);
            (Fill? Fill, LineProperties? Line, EffectProperties? Effects) young = FormatOf(after);
            sink.Add(!Equals(old.Fill, young.Fill), "fill", Describe(old.Fill), Describe(young.Fill));
            sink.Add(!Equals(old.Line, young.Line), "line", Describe(old.Line), Describe(young.Line));
            sink.Add(!Equals(old.Effects, young.Effects), "effects", Describe(old.Effects), Describe(young.Effects));
        }

        sink.Content("altText", before.AltText, after.AltText, options);
        sink.Content("altTextTitle", before.AltTextTitle, after.AltTextTitle, options);
        sink.Add(!Equals(before.ClickAction, after.ClickAction), "hyperlink.click", Describe(before.ClickAction), Describe(after.ClickAction));
        sink.Add(!Equals(before.HoverAction, after.HoverAction), "hyperlink.hover", Describe(before.HoverAction), Describe(after.HoverAction));

        if ((options.Scopes & DiffScopes.Media) != 0)
        {
            sink.Text("image", (before as PictureFrame)?.Image?.Id.ToString(), (after as PictureFrame)?.Image?.Id.ToString());
        }
    }

    private static (Fill? Fill, LineProperties? Line, EffectProperties? Effects) FormatOf(Shape shape)
    {
        return FormatQuery.FormatOf(shape) switch
        {
            ShapeFormat format => (format.Fill, format.Line, format.Effects),
            GroupFormat group => (group.Fill, null, group.Effects),
            _ => (null, null, null),
        };
    }

    private static string? Describe(ShapeGeometry? geometry)
    {
        return geometry switch
        {
            null => null,
            PresetGeometry preset => preset.Preset.ToString() + string.Concat(preset.Adjustments.Select(static guide => " " + guide.Name + "=" + guide.Formula)),
            _ => "custom",
        };
    }

    internal static string? Describe(Hyperlink? link)
    {
        return link is null
            ? null
            : link.ActionType.ToString() + (link.Url is { } url ? " " + url : string.Empty)
                + (link.TargetSlide is { } slide ? " " + ElementRef.Of(slide) : string.Empty) + (link.Tooltip is { } tip ? " \"" + tip + "\"" : string.Empty);
    }

    internal static string? Describe(Fill? fill)
    {
        return fill switch
        {
            null => null,
            NoFill => "none",
            GroupFill => "group",
            SolidFill solid => "solid " + solid.Color,
            GradientFill gradient => "gradient " + string.Join(", ", gradient.Stops.Select(static stop => stop.Position.ToString() + " " + stop.Color)),
            PatternFill pattern => "pattern " + pattern.Pattern + " " + pattern.Foreground + " " + pattern.Background,
            _ => "picture",
        };
    }

    internal static string? Describe(LineProperties? line)
    {
        return line is null
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"width={line.Width?.Emu} fill={Describe(line.Fill)} cap={line.Cap} compound={line.Compound}");
    }

    internal static string? Describe(EffectProperties? effects)
    {
        if (effects is not EffectList list)
        {
            return effects is null ? null : "effect graph";
        }

        object?[] present = [list.Blur, list.FillOverlay, list.Glow, list.InnerShadow, list.OuterShadow, list.PresetShadow, list.Reflection, list.SoftEdge];
        return string.Join(", ", present.Where(static effect => effect is not null).Select(static effect => effect!.GetType().Name));
    }
}
