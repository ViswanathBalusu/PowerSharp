// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using ImageEffect = PowerSharp.Graphics.Images.Effects.ImageEffect;

namespace PowerSharp.Rendering.Scene;

/// <summary>Changes the colors of a page that is drawn without colors, by the shape that is drawn and by what a color is used for (FR-SCN-340 to FR-SCN-345).</summary>
/// <remarks>What belongs to no shape, such as the lines of a handout, is gray.</remarks>
internal sealed class ColorModeFilter(OutputColorMode output) : DisplayListColorFilter
{
    private State _state = new(BlackWhiteMode.Gray, IsTextGray: false, Role: null);
    private Rgba32? _text;

    internal override bool DrawsEffects => GetTone(PaintRole.Effect) != ColorTone.White;

    /// <summary>Gets how pictures of the current shape change.</summary>
    internal ColorTone PictureTone => GetTone(PaintRole.Picture);

    /// <summary>Gets a value indicating whether all areas are white, whatever their color.</summary>
    internal bool FillsWhite => GetTone(PaintRole.Fill) == ColorTone.White;

    /// <summary>Gets a value indicating whether a white area of the current shape needs an outline to be seen: where lines are drawn in one color for all.</summary>
    internal bool OutlinesWhite => _state.Mode != BlackWhiteMode.Black && BlackWhiteColorMapper.GetTone(_state.Mode, output, PaintRole.Line) is ColorTone.Black or ColorTone.MediumGray;

    /// <summary>Gets the filter of a page, or <see langword="null"/> for a page in color.</summary>
    internal static ColorModeFilter? Of(DisplayListBuilder builder)
    {
        return builder.ColorFilter as ColorModeFilter;
    }

    internal override ColorF Map(ColorF color, PaintRole role)
    {
        if (_text is { } text && GetRole(role) == PaintRole.Text)
        {
            // A color without an alpha of its own keeps the declared one (RR-ANI-005).
            ColorF changed = ColorFExtensions.FromRgba8(text);
            color = new ColorF(changed.R, changed.G, changed.B, text.A == byte.MaxValue ? color.A : changed.A);
        }

        return BlackWhiteColorMapper.Map(color, GetTone(role));
    }

    internal override ImageEffect? GetImageEffect(PaintRole role)
    {
        return BlackWhiteImageEffects.Get(GetTone(role));
    }

    /// <summary>Gets the color of a page whose background has a color.</summary>
    internal static ColorF MapBackground(ColorF color, BlackWhiteMode? mode, OutputColorMode output)
    {
        return BlackWhiteColorMapper.Map(color, BlackWhiteColorMapper.GetTone(GetBackgroundMode(mode), output, PaintRole.Fill));
    }

    /// <summary>Draws what follows for a shape, until the scope ends.</summary>
    internal static ColorModeScope OpenShape(ElementContext element)
    {
        return Of(element.Builder) is { } filter ? filter.Open(filter.GetState(element)) : default;
    }

    /// <summary>Draws what follows for the background of a page, until the scope ends.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="mode">The declared mode; the schema reads none as white, and PowerPoint leaves such backgrounds out.</param>
    internal static ColorModeScope OpenBackground(DisplayListBuilder builder, BlackWhiteMode? mode)
    {
        return Of(builder) is { } filter ? filter.Open(new State(GetBackgroundMode(mode), IsTextGray: false, Role: null)) : default;
    }

    /// <summary>Draws all text in one color until the scope ends, whatever its own colors are.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="color">The color, or <see langword="null"/> for no change.</param>
    internal static TextColorScope OpenText(DisplayListBuilder builder, Rgba32? color)
    {
        if (color is null || Of(builder) is not { } filter)
        {
            return default;
        }

        var scope = new TextColorScope(filter, filter._text);
        filter._text = color;
        return scope;
    }

    /// <summary>Lets paths and images stand for something else until the scope ends: arrowheads are lines, and underlines and bent glyphs are text.</summary>
    internal static ColorModeScope OpenRole(DisplayListBuilder builder, PaintRole role)
    {
        return Of(builder) is { } filter ? filter.Open(filter._state with { Role = role }) : default;
    }

    private static BlackWhiteMode GetBackgroundMode(BlackWhiteMode? mode)
    {
        return mode is { } declared and not BlackWhiteMode.Unknown ? declared : BlackWhiteMode.White;
    }

    private State GetState(ElementContext element)
    {
        // Measured: tables ignore the mode. Black-and-white tables have black lines and text on white. Charts without their colors would be empty, so they stay gray.
        if (element.Shape is Table)
        {
            return new State(output == OutputColorMode.BlackAndWhite ? BlackWhiteMode.BlackWhite : BlackWhiteMode.Gray, IsTextGray: false, Role: null);
        }

        BlackWhiteMode mode = BlackWhiteModeResolver.Resolve(element.Shape);
        if (element.Shape.Kind == ShapeKind.Chart && mode == BlackWhiteMode.Automatic)
        {
            mode = BlackWhiteMode.Gray;
        }

        // Measured: in grayscale the text of a shape with a fill stays readable on it, whatever the mode is.
        bool isTextGray = output == OutputColorMode.Grayscale && element.TextBody is not null && element.Format.Fill.Value is not NoFill;
        return new State(mode, isTextGray, Role: null);
    }

    private ColorTone GetTone(PaintRole role)
    {
        PaintRole used = GetRole(role);
        return used == PaintRole.Text && _state.IsTextGray ? ColorTone.Gray : BlackWhiteColorMapper.GetTone(_state.Mode, output, used);
    }

    private PaintRole GetRole(PaintRole role)
    {
        return (role, _state.Role) switch
        {
            (PaintRole.Effect, _) or (_, null) => role,
            (PaintRole.Picture, PaintRole.Line or PaintRole.Text) => role,
            (_, { } other) => other,
        };
    }

    private ColorModeScope Open(State state)
    {
        State before = _state;
        _state = state;
        return new ColorModeScope(this, before);
    }

    /// <summary>What is drawn.</summary>
    /// <param name="Mode">The mode of the shape.</param>
    /// <param name="IsTextGray">Whether its text is gray in every mode.</param>
    /// <param name="Role">What paths and images are used for, or <see langword="null"/> for what they are.</param>
    internal readonly record struct State(BlackWhiteMode Mode, bool IsTextGray, PaintRole? Role);

    /// <summary>Restores the color of the text.</summary>
    internal readonly struct TextColorScope(ColorModeFilter? filter, Rgba32? before) : IDisposable
    {
        public void Dispose()
        {
            if (filter is not null)
            {
                filter._text = before;
            }
        }
    }

    /// <summary>Restores a filter.</summary>
    internal readonly struct ColorModeScope(ColorModeFilter? filter, State before) : IDisposable
    {
        public void Dispose()
        {
            if (filter is not null)
            {
                filter._state = before;
            }
        }
    }
}

/// <summary>Changes all colors alike, for the content of vector pictures and color glyphs.</summary>
internal sealed class ToneFilter : DisplayListColorFilter
{
    private readonly ColorTone _tone;

    private ToneFilter(ColorTone tone)
    {
        _tone = tone;
    }

    internal override bool DrawsEffects => true;

    /// <summary>Gets a filter, or <see langword="null"/> when the colors stay.</summary>
    internal static ToneFilter? Of(ColorTone? tone)
    {
        return tone is { } changed and not ColorTone.Color ? new ToneFilter(changed) : null;
    }

    internal override ColorF Map(ColorF color, PaintRole role)
    {
        return BlackWhiteColorMapper.Map(color, _tone);
    }

    internal override ImageEffect? GetImageEffect(PaintRole role)
    {
        return BlackWhiteImageEffects.Get(_tone);
    }
}
