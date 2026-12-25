// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Animation;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Web.Html5;

/// <summary>The properties that a page can animate (FR-WEB-164).</summary>
internal enum TrackProperty
{
    Visibility,
    Opacity,
    Transform,
    ClipPath,
    ShapeFill,
    Stroke,
    TextFill,
}

/// <summary>Turns the states of the engine into values of CSS and samples into tracks (T30.15.03, FR-WEB-163 to FR-WEB-165, RR-WEB-002).</summary>
/// <param name="page">The size of the slide in points.</param>
internal sealed class TrackSampler(SizeF page)
{
    /// <summary>The number of properties.</summary>
    public const int PropertyCount = (int)TrackProperty.TextFill + 1;

    /// <summary>The time between two samples in milliseconds: 60 Hz.</summary>
    public const double Interval = 1000 / 60.0;

    // Spec 30 section 6.14, in points: a pixel is three quarters of one. The front of a clip path is soft in the engine, over a seventh of the target.
    private const double PositionTolerance = 0.375;
    private const double ClipTolerance = 0.75;
    private const double AngleTolerance = 0.5;
    private const double ShareTolerance = 0.01;
    private const double ColorTolerance = 2.5;

    private static readonly TrackValue s_visible = new("visible");
    private static readonly TrackValue s_hidden = new("hidden");
    private static readonly TrackValue s_noClip = new("none");
    private static readonly TrackValue s_declared = new(string.Empty);

    /// <summary>What a part looks like that nothing changed.</summary>
    public static IReadOnlyList<TrackValue> Declared { get; } = [s_visible, new("opacity", 1), new("transform", 0, 0, 0, 1, 1), s_noClip, s_declared, s_declared, s_declared];

    /// <summary>Gets the look of a hidden part.</summary>
    public static TrackValue Hidden => s_hidden;

    /// <summary>Gets the values of a layer.</summary>
    /// <param name="state">The state of its part.</param>
    /// <param name="layer">The layer.</param>
    /// <returns>The values by property, and whether the state has something that a page cannot show.</returns>
    public (TrackValue[] Values, bool FellBack) GetValues(AnimatedState state, SlideLayer layer)
    {
        var values = new TrackValue[PropertyCount];
        bool isVisible = state.IsVisible;
        bool fellBack = state.OtherAttributes.Count > 0;
        if (state is TargetAnimationState { Elements: { Count: > 0 } elements } target)
        {
            // The parts of a chart or diagram are one picture here.
            isVisible &= target.Background is { IsVisible: true } || elements.Any(static element => element.IsVisible);
            fellBack |= elements.Any(static element => !element.IsStatic);
        }

        double opacity = Math.Clamp(state.Opacity, 0, 1);
        TrackValue? clip = null;
        if (state.Filter is { Progress: < 1 } filter)
        {
            clip = layer.Box is { Width: > 0, Height: > 0 } ? ClipShapes.Of(filter, layer.Box) : null;
            if (clip is null)
            {
                opacity *= Math.Clamp(filter.Progress, 0, 1);
                fellBack |= filter.Kind != FilterKind.Fade;
            }
        }

        values[(int)TrackProperty.Visibility] = isVisible ? s_visible : s_hidden;
        values[(int)TrackProperty.Opacity] = new TrackValue("opacity", opacity);
        values[(int)TrackProperty.Transform] = new TrackValue("transform", state.Offset.X * page.Width, state.Offset.Y * page.Height, state.Rotation.Degrees, state.ScaleX, state.ScaleY);
        values[(int)TrackProperty.ClipPath] = clip ?? s_noClip;
        AnimatedColors? colors = state.Colors;
        values[(int)TrackProperty.ShapeFill] = ToColor(colors?.Dim ?? colors?.Fill);
        values[(int)TrackProperty.Stroke] = ToColor(colors?.Dim ?? colors?.Line);
        values[(int)TrackProperty.TextFill] = ToColor(colors?.Dim ?? colors?.Text);
        return (values, fellBack);
    }

    /// <summary>Makes a track of samples.</summary>
    /// <param name="property">The property.</param>
    /// <param name="layer">The layer.</param>
    /// <param name="times">The times from 0 to 1.</param>
    /// <param name="values">The values.</param>
    /// <returns>The track.</returns>
    public static TimelineTrack ToTrack(TrackProperty property, SlideLayer layer, IReadOnlyList<double> times, IReadOnlyList<TrackValue> values)
    {
        bool isFull = property == TrackProperty.Transform && values.Any(static value => !IsMove(value));
        bool isDiscrete = property == TrackProperty.Visibility;
        IReadOnlyList<int> kept = isDiscrete
            ? [.. Enumerable.Range(0, values.Count).Where(i => i == 0 || !values[i].Equals(values[i - 1]))]
            : KeyframeReducer.Reduce(times, values, GetTolerances(property));
        var frames = new List<TimelineKeyframe>();
        foreach (int index in kept)
        {
            frames.Add(new TimelineKeyframe(TimelineDocument.Round(times[index], 5), Format(property, values[index], layer, isFull), isDiscrete || values.Count == 1 ? "step-end" : "linear"));
        }

        // A value that stays needs no second keyframe.
        if (frames.Count == 2 && frames[0].V == frames[1].V)
        {
            frames.RemoveAt(1);
        }

        return new TimelineTrack(GetName(property), frames, GetColorPart(property));
    }

    /// <summary>Gets the CSS text of a value.</summary>
    public static string Format(TrackProperty property, TrackValue value, SlideLayer layer, bool isFull = false)
    {
        double[] numbers = value.Numbers;
        switch (property)
        {
            case TrackProperty.Opacity:
                return Text(numbers[0], 4);
            case TrackProperty.Transform:
                if (!isFull && IsMove(value))
                {
                    return $"translate({Text(numbers[0])}px, {Text(numbers[1])}px)";
                }

                double x = TimelineDocument.Round(layer.CenterX, 2);
                double y = TimelineDocument.Round(layer.CenterY, 2);
                return $"translate({Text(x + numbers[0])}px, {Text(y + numbers[1])}px) rotate({Text(numbers[2])}deg) scale({Text(numbers[3], 4)}, {Text(numbers[4], 4)}) translate({Text(-x)}px, {Text(-y)}px)";
            case TrackProperty.ClipPath when numbers.Length > 0:
                return FormatPath(value);
            case TrackProperty.ShapeFill or TrackProperty.Stroke or TrackProperty.TextFill when numbers.Length > 0:
                return numbers[3] >= 255
                    ? string.Create(CultureInfo.InvariantCulture, $"#{(int)numbers[0]:x2}{(int)numbers[1]:x2}{(int)numbers[2]:x2}")
                    : $"rgba({Text(numbers[0])}, {Text(numbers[1])}, {Text(numbers[2])}, {Text(numbers[3] / 255, 3)})";
            default:
                return value.Form;
        }
    }

    /// <summary>Gets the name of a property in the page.</summary>
    public static string GetName(TrackProperty property)
    {
        return property switch
        {
            TrackProperty.Visibility => "visibility",
            TrackProperty.Opacity => "opacity",
            TrackProperty.Transform => "transform",
            TrackProperty.ClipPath => "clipPath",
            TrackProperty.Stroke => "stroke",
            _ => "fill",
        };
    }

    /// <summary>Gets what a color belongs to.</summary>
    public static string? GetColorPart(TrackProperty property)
    {
        return property switch
        {
            TrackProperty.ShapeFill or TrackProperty.Stroke => "shape",
            TrackProperty.TextFill => "text",
            _ => null,
        };
    }

    private static double[] GetTolerances(TrackProperty property)
    {
        return property switch
        {
            TrackProperty.Transform => [PositionTolerance, PositionTolerance, AngleTolerance, ShareTolerance],
            TrackProperty.ClipPath => [ClipTolerance],
            TrackProperty.Opacity => [ShareTolerance],
            _ => [ColorTolerance],
        };
    }

    private static bool IsMove(TrackValue value)
    {
        return value.Numbers[2] == 0 && value.Numbers[3] == 1 && value.Numbers[4] == 1;
    }

    private static TrackValue ToColor(Rgba32? color)
    {
        return color is { } value ? new TrackValue("color", value.R, value.G, value.B, value.A) : s_declared;
    }

    // In the space of the slide, whatever the box of the layer is.
    private static string FormatPath(TrackValue value)
    {
        var path = new StringBuilder("path(\"");
        int at = 0;
        foreach (string count in value.Form["path ".Length..].Split(' '))
        {
            int points = int.Parse(count, CultureInfo.InvariantCulture);
            for (int i = 0; i < points; i++, at += 2)
            {
                _ = path.Append(i == 0 ? 'M' : 'L').Append(Text(value.Numbers[at], 1)).Append(' ').Append(Text(value.Numbers[at + 1], 1));
            }

            _ = path.Append('Z');
        }

        return path.Append("\") view-box").ToString();
    }

    private static string Text(double value, int decimals = 2)
    {
        return TimelineDocument.Round(value, decimals).ToString(CultureInfo.InvariantCulture);
    }
}
