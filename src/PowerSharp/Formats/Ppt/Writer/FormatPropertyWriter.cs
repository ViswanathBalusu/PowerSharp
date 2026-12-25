// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Writer.Losses;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>The settings of a line that the format has.</summary>
/// <param name="IsVisible">Whether the line is drawn.</param>
/// <param name="Fill">What it is drawn with.</param>
/// <param name="Width">Its width.</param>
/// <param name="Cap">Its ends.</param>
/// <param name="Compound">Its strokes.</param>
/// <param name="Dash">Its dashes.</param>
/// <param name="Join">Its corners, or <see langword="null"/> for the default of the shape type.</param>
/// <param name="Head">The arrowhead at its start.</param>
/// <param name="Tail">The arrowhead at its end.</param>
internal readonly record struct WrittenLine(
    bool IsVisible, Fill Fill, Length Width, LineCap Cap, CompoundLine Compound, LineDash Dash, LineJoin? Join, LineEnd Head, LineEnd Tail)
{
    private static readonly LineEnd s_noEnd = new(LineEndType.None);

    /// <summary>Gives the line of a shape.</summary>
    /// <param name="line">The effective line.</param>
    /// <returns>The settings.</returns>
    internal static WrittenLine From(EffectiveLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return new WrittenLine(
            line.IsVisible, line.Fill.Value, line.Width.Value, line.Cap.Value, line.Compound.Value, line.Dash.Value, line.Join.Value, line.Head.Value, line.Tail.Value);
    }

    /// <summary>Gives the outline of characters.</summary>
    /// <param name="line">The outline, or <see langword="null"/> for none.</param>
    /// <returns>The settings.</returns>
    internal static WrittenLine From(LineProperties? line)
    {
        return new WrittenLine(
            line?.Fill is not null and not NoFill,
            line?.Fill ?? Fill.None,
            line?.Width ?? new Length(DrawingDefaults.LineWidth),
            line?.Cap ?? LineCap.Flat,
            line?.Compound ?? CompoundLine.Single,
            line?.Dash ?? LineDash.Solid,
            line?.Join,
            line?.Head ?? s_noEnd,
            line?.Tail ?? s_noEnd);
    }
}

/// <summary>
/// Turns fills, lines, shadows and picture settings into the properties of a shape: the inverse of <see cref="FillMapper"/>, <see cref="LineMapper"/>, <see cref="ShadowMapper"/> and
/// <c>BlipPropertiesMapper</c> (spec 22, sections 6.3 and 6.5, FR-PPT-323, FR-PPT-355, FR-PPT-356).
/// </summary>
/// <remarks>
/// <see cref="FormattingLossRules"/> and <see cref="EffectLossRules"/> say what a file loses; this class only writes the nearest that the format has. The order for a gradient is the one of
/// section 6.3: opacities that no straight line from the first to the last stop gives become the one of the first stop, too many stops are resampled, and a circle becomes a rectangle
/// around the same center.
/// </remarks>
/// <param name="stage">Gives the indexes of pictures.</param>
/// <param name="theme">The theme of the page, which colors that the format has no reference for are resolved with.</param>
internal sealed class FormatPropertyWriter(PptContentStage stage, EffectiveTheme theme)
{
    private const int FixedOne = 0x1_0000;
    private const uint SchemeFlag = 0x0800_0000;
    private const int ShadeColorSize = 8;

    // Opacities are rounded to whole units of 1/100,000 in the model.
    private const double OpacityTolerance = 2;

    // One unit of the ratios of the model, twice.
    private const double PositionTolerance = 0.00002;

    private const uint UrlLink = 0x0A;
    private const uint FileLink = 0x09;

    /// <summary>Gives the <c>OfficeArtCOLORREF</c> of a color and its opacity.</summary>
    /// <param name="color">The color.</param>
    /// <returns>A color of the scheme when the file has the same reference, else the RGB value; the opacity is a 16.16 fraction.</returns>
    internal (uint Color, int Opacity) ToColor(ColorSpec color)
    {
        ArgumentNullException.ThrowIfNull(color);
        ColorF resolved = theme.Resolve(color);
        int opacity = (int)Math.Round(Math.Clamp((double)resolved.A, 0, 1) * FixedOne, MidpointRounding.AwayFromZero);
        bool isPlain = true;
        foreach (ColorTransform transform in color.Transforms)
        {
            isPlain &= transform.Kind == ColorTransformKind.Alpha;
        }

        if (isPlain && color.Kind == ColorKind.Scheme && ColorSchemeMap.TryGetIndex(color.Scheme, out int index))
        {
            return (SchemeFlag | (uint)index, opacity);
        }

        var rgb = Quantization.ToRgb24(resolved);
        return (rgb.R | ((uint)rgb.G << 8) | ((uint)rgb.B << 16), opacity);
    }

    /// <summary>Writes the fill of a shape or a background.</summary>
    /// <param name="target">The properties.</param>
    /// <param name="fill">The fill.</param>
    internal void WriteFill(OfficeArtPropertyWriter target, Fill fill)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(fill);
        bool isFilled = true;
        bool? rotates = null;
        switch (fill)
        {
            case SolidFill solid:
                WriteColor(target, solid.Color, PropertyIds.FillColor, PropertyIds.FillOpacity);
                break;
            case GradientFill { Stops.Count: > 0 } gradient:
                WriteGradient(target, gradient);
                rotates = gradient.RotateWithShape;
                break;
            case PatternFill pattern:
                WritePattern(target, pattern);
                break;
            case PictureFill picture:
                isFilled = WritePicture(target, picture);
                rotates = picture.RotateWithShape;
                break;
            default:
                isFilled = false;
                break;
        }

        SetFilled(target, isFilled);
        if (isFilled && rotates == true)
        {
            target.SetBoolean(PropertyIds.FillBooleans, 5, true);
        }
    }

    /// <summary>Writes that a shape shows the background of its slide.</summary>
    /// <param name="target">The properties.</param>
    internal static void WriteBackgroundFill(OfficeArtPropertyWriter target)
    {
        ArgumentNullException.ThrowIfNull(target);
        target.Set(PropertyIds.FillType, 9u);
        SetFilled(target, true);
    }

    /// <summary>Writes the line of a shape.</summary>
    /// <param name="target">The properties.</param>
    /// <param name="line">The line.</param>
    /// <param name="shapeType">The shape type, which decides what a join is when the file has none.</param>
    internal void WriteLine(OfficeArtPropertyWriter target, in WrittenLine line, ushort shapeType)
    {
        ArgumentNullException.ThrowIfNull(target);
        Fill fill = line.Fill;
        ColorSpec? color = fill switch
        {
            SolidFill solid => solid.Color,
            GradientFill { Stops: { Count: > 0 } stops } => stops[0].Color,
            PatternFill pattern => pattern.Foreground ?? ColorSpec.FromSrgb(0, 0, 0),
            _ => null,
        };
        target.SetBoolean(PropertyIds.LineBooleans, 3, line.IsVisible && color is not null);
        if (!line.IsVisible || color is null)
        {
            return;
        }

        WriteColor(target, color, PropertyIds.LineColor, PropertyIds.LineOpacity);
        if (fill is PatternFill { Pattern: { } preset } dotted && stage.AddPattern(preset) is var index and not 0)
        {
            target.Set(PropertyIds.LineType, 1u);
            target.SetBlip(PropertyIds.LineFillBlip, index);
            target.Set(PropertyIds.LineBackColor, ToColor(dotted.Background ?? ColorSpec.FromSrgb(255, 255, 255)).Color);
        }

        target.Set(PropertyIds.LineWidth, (int)Math.Clamp(line.Width.Emu, 0, LineProperties.MaxWidth.Emu), DrawingDefaults.LineWidth);
        target.Set(PropertyIds.LineStyle, LineMapper.FromCompound(line.Compound), 0);
        target.Set(PropertyIds.LineDashing, ToDash(line.Dash), 0);
        if (line.Join is { } join && join != DrawingDefaults.GetJoin(shapeType))
        {
            WriteJoin(target, join);
        }

        target.Set(PropertyIds.LineEndCapStyle, LineMapper.FromCap(line.Cap), LineMapper.FromCap(LineCap.Flat));
        WriteEnd(target, line.Head, PropertyIds.LineStartArrowhead, PropertyIds.LineStartArrowWidth, PropertyIds.LineStartArrowLength);
        WriteEnd(target, line.Tail, PropertyIds.LineEndArrowhead, PropertyIds.LineEndArrowWidth, PropertyIds.LineEndArrowLength);
    }

    /// <summary>Writes the shadow of a shape: an outer shadow as it is, and a preset shadow at its place. The format has no other effect.</summary>
    /// <param name="target">The properties.</param>
    /// <param name="effects">The effects.</param>
    /// <returns>Whether the shape has a shadow in the file.</returns>
    internal bool WriteShadow(OfficeArtPropertyWriter target, EffectProperties effects)
    {
        ArgumentNullException.ThrowIfNull(target);
        var list = effects as EffectList;
        OuterShadow? shadow = list?.OuterShadow;
        OuterShadow? second = null;
        if (shadow is null && list?.PresetShadow is { } preset)
        {
            // The rear one of two shadows comes first.
            IReadOnlyList<OuterShadow> layers = PresetShadowTable.Expand(preset);
            shadow = layers.Count > 0 ? layers[^1] : null;
            second = layers.Count > 1 ? layers[0] : null;
        }

        if (shadow is null)
        {
            return false;
        }

        double scaleX = shadow.ScaleX.Units / (double)Ratio.UnitsPerWhole;
        double scaleY = shadow.ScaleY.Units / (double)Ratio.UnitsPerWhole;
        int xToX = ToFixed(scaleX);
        int yToY = ToFixed(scaleY);
        int yToX = ToFixed(DeterministicMath.Tan(shadow.SkewX.Radians) * Math.Abs(scaleX));
        int xToY = ToFixed(DeterministicMath.Tan(shadow.SkewY.Radians) * Math.Abs(scaleY));
        bool isPlain = xToX == FixedOne && yToY == FixedOne && yToX == 0 && xToY == 0;
        int type = shadow.RotateWithShape ? 3 : isPlain ? 0 : 2;
        if (second is not null)
        {
            // Two shadows on the same side are a double shadow, on two sides an embossed shape.
            type = second.Direction == shadow.Direction ? 1 : 5;
            (double secondSin, double secondCos) = DeterministicMath.SinCos(second.Direction.Radians);
            target.Set(PropertyIds.ShadowHighlight, ToColor(second.Color).Color);
            target.Set(PropertyIds.ShadowSecondOffsetX, ToInt32(second.Distance.Emu * secondCos), 0);
            target.Set(PropertyIds.ShadowSecondOffsetY, ToInt32(second.Distance.Emu * secondSin), 0);
        }

        target.Set(PropertyIds.ShadowType, type, 0);
        WriteColor(target, shadow.Color, PropertyIds.ShadowColor, PropertyIds.ShadowOpacity);
        (double sin, double cos) = DeterministicMath.SinCos(shadow.Direction.Radians);
        target.Set(PropertyIds.ShadowOffsetX, ToInt32(shadow.Distance.Emu * cos), 25400);
        target.Set(PropertyIds.ShadowOffsetY, ToInt32(shadow.Distance.Emu * sin), 25400);
        target.Set(PropertyIds.ShadowScaleXToX, xToX, FixedOne);
        target.Set(PropertyIds.ShadowScaleYToX, yToX, 0);
        target.Set(PropertyIds.ShadowScaleXToY, xToY, 0);
        target.Set(PropertyIds.ShadowScaleYToY, yToY, FixedOne);
        (int originX, int originY) = ToOrigin(shadow.Alignment);
        target.Set(PropertyIds.ShadowOriginX, originX, 0);
        target.Set(PropertyIds.ShadowOriginY, originY, 0);
        target.Set(PropertyIds.ShadowSoftness, ToInt32(shadow.BlurRadius.Emu), 0);
        target.SetBoolean(PropertyIds.ShadowBooleans, 1, true);
        return true;
    }

    /// <summary>Writes the picture of a picture frame with its crop and effects.</summary>
    /// <param name="target">The properties.</param>
    /// <param name="fill">The picture.</param>
    /// <returns>Whether the file has the picture or a link to it.</returns>
    internal bool WritePictureFrame(OfficeArtPropertyWriter target, PictureFill fill)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(fill);
        bool any = WriteReference(target, fill.Blip, PropertyIds.Picture, PropertyIds.PictureName, PropertyIds.PictureFlags);
        if (fill.SourceRect is { } crop)
        {
            target.Set(PropertyIds.CropFromTop, ToFixed(crop.Top), 0);
            target.Set(PropertyIds.CropFromBottom, ToFixed(crop.Bottom), 0);
            target.Set(PropertyIds.CropFromLeft, ToFixed(crop.Left), 0);
            target.Set(PropertyIds.CropFromRight, ToFixed(crop.Right), 0);
        }

        foreach (ImageEffect effect in fill.Blip.Effects)
        {
            switch (effect)
            {
                case ColorChangeEffect change when theme.Resolve(change.To).A == 0:
                    target.Set(PropertyIds.PictureTransparent, ToColor(change.From).Color);
                    break;
                case LuminanceEffect luminance:
                    target.Set(
                        PropertyIds.PictureBrightness,
                        ToInt32(Math.Clamp(luminance.Brightness.Units / (double)Ratio.UnitsPerWhole, -1, 1) * 0x8000),
                        0);
                    target.Set(PropertyIds.PictureContrast, ContrastCurve.FromModel(luminance.Contrast), FixedOne);
                    break;
                case GrayscaleEffect:
                    target.SetBoolean(PropertyIds.BlipBooleans, 2, true);
                    break;
                case BiLevelEffect:
                    target.SetBoolean(PropertyIds.BlipBooleans, 1, true);
                    break;
                default:
                    break;
            }
        }

        return any;
    }

    private static void SetFilled(OfficeArtPropertyWriter target, bool isFilled)
    {
        target.SetBoolean(PropertyIds.FillBooleans, 4, isFilled);
    }

    private static int ToFixed(double value)
    {
        return ToInt32(value * FixedOne);
    }

    private static int ToFixed(Ratio value)
    {
        return ToFixed(value.Units / (double)Ratio.UnitsPerWhole);
    }

    private static int ToInt32(double value)
    {
        return double.IsNaN(value) ? 0 : (int)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), int.MinValue, int.MaxValue);
    }

    private static (int X, int Y) ToOrigin(RectAlignment alignment)
    {
        const int Half = FixedOne / 2;
        return alignment switch
        {
            RectAlignment.TopLeft => (-Half, -Half),
            RectAlignment.Top => (0, -Half),
            RectAlignment.TopRight => (Half, -Half),
            RectAlignment.Left => (-Half, 0),
            RectAlignment.Right => (Half, 0),
            RectAlignment.BottomLeft => (-Half, Half),
            RectAlignment.Bottom => (0, Half),
            RectAlignment.BottomRight => (Half, Half),
            _ => (0, 0),
        };
    }

    private static void WriteJoin(OfficeArtPropertyWriter target, LineJoin join)
    {
        switch (join)
        {
            case BevelJoin:
                target.Set(PropertyIds.LineJoinStyle, 0u);
                break;
            case MiterJoin miter:
                target.Set(PropertyIds.LineMiterLimit, miter.Limit is { } limit ? Math.Max(ToFixed(limit), 0) : 8 * FixedOne, 8 * FixedOne);
                target.Set(PropertyIds.LineJoinStyle, 1u);
                break;
            default:
                target.Set(PropertyIds.LineJoinStyle, 2u);
                break;
        }
    }

    private static void WriteEnd(OfficeArtPropertyWriter target, LineEnd end, ushort type, ushort width, ushort length)
    {
        if (end.Type == LineEndType.None)
        {
            return;
        }

        target.Set(type, LineMapper.FromEnd(end.Type));
        target.Set(width, LineMapper.FromSize(end.Width ?? LineEndSize.Medium), 1);
        target.Set(length, LineMapper.FromSize(end.Length ?? LineEndSize.Medium), 1);
    }

    private static int ToDash(LineDash dash)
    {
        if (dash is PresetDash preset)
        {
            return LineMapper.FromDash(preset.Value);
        }

        if (dash is not CustomDash { Stops: { Count: > 0 } stops })
        {
            return 0;
        }

        var pattern = new PptDashStopFacts[stops.Count];
        for (int i = 0; i < pattern.Length; i++)
        {
            pattern[i] = new PptDashStopFacts(stops[i].Dash.Units / (double)Ratio.UnitsPerWhole, stops[i].Space.Units / (double)Ratio.UnitsPerWhole);
        }

        return LineMapper.FromDash(FormattingLossRules.NearestPresetDash(pattern) switch
        {
            "dot" => PresetLineDash.Dot,
            "dash" => PresetLineDash.Dash,
            "lgDash" => PresetLineDash.LargeDash,
            "dashDot" => PresetLineDash.DashDot,
            "lgDashDot" => PresetLineDash.LargeDashDot,
            "lgDashDotDot" => PresetLineDash.LargeDashDotDot,
            "sysDash" => PresetLineDash.SystemDash,
            "sysDot" => PresetLineDash.SystemDot,
            "sysDashDot" => PresetLineDash.SystemDashDot,
            "sysDashDotDot" => PresetLineDash.SystemDashDotDot,
            _ => PresetLineDash.Solid,
        });
    }

    private void WriteColor(OfficeArtPropertyWriter target, ColorSpec color, ushort property, ushort opacityProperty)
    {
        (uint value, int opacity) = ToColor(color);
        target.Set(property, value);
        target.Set(opacityProperty, opacity, FixedOne);
    }

    private void WritePattern(OfficeArtPropertyWriter target, PatternFill pattern)
    {
        ColorSpec foreground = pattern.Foreground ?? ColorSpec.FromSrgb(0, 0, 0);
        WriteColor(target, foreground, PropertyIds.FillColor, PropertyIds.FillOpacity);
        if (pattern.Pattern is { } preset && stage.AddPattern(preset) is var index and not 0)
        {
            target.Set(PropertyIds.FillType, 1u);
            target.SetBlip(PropertyIds.FillBlip, index);
            WriteColor(target, pattern.Background ?? ColorSpec.FromSrgb(255, 255, 255), PropertyIds.FillBackColor, PropertyIds.FillBackOpacity);
        }
    }

    private bool WritePicture(OfficeArtPropertyWriter target, PictureFill picture)
    {
        if (!WriteReference(target, picture.Blip, PropertyIds.FillBlip, PropertyIds.FillBlipName, PropertyIds.FillBlipFlags))
        {
            return false;
        }

        target.Set(PropertyIds.FillType, picture.Mode is TileMode ? 2u : 3u);
        foreach (ImageEffect effect in picture.Blip.Effects)
        {
            if (effect is AlphaModulateFixedEffect alpha)
            {
                target.Set(PropertyIds.FillOpacity, Math.Clamp(ToFixed(alpha.Amount), 0, FixedOne), FixedOne);
            }
        }

        return true;
    }

    private bool WriteReference(OfficeArtPropertyWriter target, Blip blip, ushort property, ushort name, ushort flags)
    {
        uint index = stage.AddPicture(blip);
        if (index != 0)
        {
            target.SetBlip(property, index);
        }

        if (blip.Link is { OriginalString: { Length: > 0 } link })
        {
            target.SetString(name, link);
            target.Set(flags, blip.Link.IsAbsoluteUri && !blip.Link.IsFile ? UrlLink : FileLink);
            return true;
        }

        return index != 0;
    }

    private void WriteGradient(OfficeArtPropertyWriter target, GradientFill gradient)
    {
        List<Shade> shades = GetShades(gradient.Stops);
        uint type;
        if (gradient.Shading is PathShading path)
        {
            RelativeRect focus = path.FocusRect ?? default;
            type = path.Kind == PathShadeKind.Shape ? 6u : 5u;
            target.Set(PropertyIds.FillToLeft, ToFixed(focus.Left), 0);
            target.Set(PropertyIds.FillToTop, ToFixed(focus.Top), 0);
            target.Set(PropertyIds.FillToRight, FixedOne - ToFixed(focus.Right), 0);
            target.Set(PropertyIds.FillToBottom, FixedOne - ToFixed(focus.Bottom), 0);
        }
        else
        {
            // PowerPoint keeps the angle within a quarter turn to either side and turns the colors instead.
            var linear = gradient.Shading as LinearShading;
            double angle = (((linear?.Angle.Degrees ?? 0) % 360) + 540) % 360 - 180;
            if (angle is > 90 or < -90)
            {
                angle += angle > 0 ? -180 : 180;
                shades.Reverse();
                for (int i = 0; i < shades.Count; i++)
                {
                    shades[i] = shades[i] with { Position = 1 - shades[i].Position };
                }
            }

            type = linear?.Scaled == true ? 7u : 4u;
            target.Set(PropertyIds.FillAngle, ToFixed(90 - angle), 0);
        }

        target.Set(PropertyIds.FillType, type);
        (double Start, double End)? opacities = GetOpacities(shades);
        int focusPercent = 100;
        if (opacities is null && GetHalf(shades) is { } half && GetOpacities(half) is { } halfOpacities)
        {
            // The colors run to the middle and back, and the opacity with them.
            shades = half;
            opacities = halfOpacities;
            focusPercent = 50;
        }

        // At a focus of 100 the colors run once, from the first to the last.
        target.Set(PropertyIds.FillFocus, focusPercent);
        Shade first = shades[0];
        Shade last = shades[^1];
        target.Set(PropertyIds.FillColor, first.Color);
        target.Set(PropertyIds.FillBackColor, last.Color);
        (double start, double end) = opacities ?? (first.Opacity, first.Opacity);
        target.Set(PropertyIds.FillOpacity, ToInt32(start), FixedOne);
        target.Set(PropertyIds.FillBackOpacity, ToInt32(end), FixedOne);
        if (shades.Count == 2 && first.Position == 0 && last.Position == 1)
        {
            return;
        }

        byte[] colors = new byte[shades.Count * ShadeColorSize];
        for (int i = 0; i < shades.Count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(colors.AsSpan(i * ShadeColorSize), shades[i].Color);
            BinaryPrimitives.WriteInt32LittleEndian(colors.AsSpan((i * ShadeColorSize) + sizeof(uint)), ToFixed(shades[i].Position));
        }

        target.SetArray(PropertyIds.FillShadeColors, ShadeColorSize, colors);
    }

    // The first half of colors that are the same in both directions, stretched to the whole.
    private static List<Shade>? GetHalf(List<Shade> shades)
    {
        int middle = shades.Count / 2;
        if (shades.Count % 2 == 0 || Math.Abs(shades[middle].Position - 0.5) > PositionTolerance)
        {
            return null;
        }

        var half = new List<Shade>(middle + 1);
        for (int i = 0; i <= middle; i++)
        {
            Shade shade = shades[i];
            Shade other = shades[^(i + 1)];
            if (shade.Color != other.Color || shade.Opacity != other.Opacity || Math.Abs(shade.Position + other.Position - 1) > PositionTolerance)
            {
                return null;
            }

            half.Add(shade with { Position = Math.Min(shade.Position * 2, 1) });
        }

        return half;
    }

    // The opacity runs straight from the start to the end of the gradient. There is none when that does not give the opacity of each stop; then the first one
    // counts for all.
    private static (double Start, double End)? GetOpacities(List<Shade> shades)
    {
        Shade first = shades[0];
        Shade last = shades[^1];
        double run = last.Position - first.Position;
        double slope = run <= 0 ? 0 : (last.Opacity - first.Opacity) / run;
        double start = first.Opacity - (slope * first.Position);
        double end = start + slope;
        bool isStraight = start is > -OpacityTolerance and < FixedOne + OpacityTolerance && end is > -OpacityTolerance and < FixedOne + OpacityTolerance;
        foreach (Shade shade in shades)
        {
            isStraight &= Math.Abs(start + (slope * shade.Position) - shade.Opacity) <= OpacityTolerance;
        }

        return isStraight ? (Math.Clamp(start, 0, FixedOne), Math.Clamp(end, 0, FixedOne)) : null;
    }

    private List<Shade> GetShades(IReadOnlyList<GradientStop> stops)
    {
        var shades = new List<Shade>(Math.Min(stops.Count, FormattingLossRules.DefaultMaxShadeStops) + 1);
        var order = new List<GradientStop>(stops);
        for (int i = 1; i < order.Count; i++)
        {
            if (order[i].Position < order[i - 1].Position)
            {
                order = [.. System.Linq.Enumerable.OrderBy(order, static stop => stop.Position.Units)];
                break;
            }
        }

        int count = Math.Min(order.Count, FormattingLossRules.DefaultMaxShadeStops);
        for (int i = 0; i < count; i++)
        {
            // Stops that are left out lie evenly between those that stay; the first and the last stay.
            GradientStop stop = order[count == order.Count ? i : (int)((long)i * (order.Count - 1) / (count - 1))];
            (uint color, int opacity) = ToColor(stop.Color);
            shades.Add(new Shade(Math.Clamp(stop.Position.Units / (double)Ratio.UnitsPerWhole, 0, 1), color, opacity));
        }

        if (shades.Count == 1)
        {
            shades[0] = shades[0] with { Position = 0 };
            shades.Add(shades[0] with { Position = 1 });
        }

        return shades;
    }

    private readonly record struct Shade(double Position, uint Color, int Opacity);
}
