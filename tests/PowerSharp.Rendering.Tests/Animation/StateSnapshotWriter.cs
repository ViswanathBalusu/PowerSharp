// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Animation;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>
/// Writes the state of a slide as text (T20.28.02): a line for each shape, and one below it for each of its parts, with only what differs from the static slide. Numbers have six decimals, so that a text is the same wherever
/// the state is.
/// </summary>
internal static class StateSnapshotWriter
{
    public static string Write(SlideAnimationState state)
    {
        var text = new StringBuilder();
        Write(text, state);
        return text.ToString();
    }

    /// <summary>Appends a hash of every bit of a state: the numbers are not rounded.</summary>
    public static void Append(IncrementalHash hash, SlideAnimationState state)
    {
        var text = new StringBuilder();
        Write(text, state, "R");
        hash.AppendData(Encoding.UTF8.GetBytes(text.ToString()));
    }

    public static void Write(StringBuilder text, SlideAnimationState state, string format = "0.######")
    {
        _ = text.Append(CultureInfo.InvariantCulture, $"step {state.Position.Step} at {Number(state.Position.Offset.TotalSeconds, format)}\n");
        foreach ((uint id, TargetAnimationState shape) in state.Shapes.OrderBy(static entry => entry.Key))
        {
            Append(text, "  shape " + id.ToString(CultureInfo.InvariantCulture), shape, format);
            if (shape.Background is { } background)
            {
                Append(text, "    background", background, format);
            }

            foreach (TextRangeState range in shape.TextRanges)
            {
                Append(text, string.Create(CultureInfo.InvariantCulture, $"    text {range.Start}+{range.Length}"), range, format);
            }

            foreach (ElementAnimationState element in shape.Elements)
            {
                Append(text, "    " + element.Target, element, format);
            }
        }
    }

    private static void Append(StringBuilder text, string name, AnimatedState state, string format)
    {
        _ = text.Append(name).Append(state.IsVisible ? " visible" : " hidden");
        if (state.Offset != default)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $" offset ({Number(state.Offset.X, format)}, {Number(state.Offset.Y, format)})");
        }

        if (state.ScaleX != 1 || state.ScaleY != 1)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $" scale ({Number(state.ScaleX, format)}, {Number(state.ScaleY, format)}){(state.ZoomContents is { } zoom ? zoom ? " with contents" : " without contents" : string.Empty)}");
        }

        if (state.Rotation.Degrees != 0)
        {
            _ = text.Append(" rotation ").Append(Number(state.Rotation.Degrees, format));
        }

        if (state.Opacity != 1)
        {
            _ = text.Append(" opacity ").Append(Number(state.Opacity, format));
        }

        if (state.Filter is { } filter)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $" filter {filter.Kind}{(filter.Parameter is { } parameter ? " " + parameter : string.Empty)}{(filter.Spokes is { } spokes ? " " + spokes.ToString(CultureInfo.InvariantCulture) : string.Empty)} {(filter.IsOut ? "out" : "in")} {Number(filter.Progress, format)}");
        }

        if (state.Colors is { } colors)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $" fill {colors.Fill?.ToString() ?? "-"} line {colors.Line?.ToString() ?? "-"} text {colors.Text?.ToString() ?? "-"} dim {colors.Dim?.ToString() ?? "-"}");
        }

        foreach ((string attribute, AnimatedValue value) in state.OtherAttributes.OrderBy(static entry => entry.Key, StringComparer.Ordinal))
        {
            _ = text.Append(CultureInfo.InvariantCulture, $" {attribute}={value.Text ?? value.Color?.ToString() ?? Number(value.Number ?? 0, format)}");
        }

        _ = text.Append('\n');
    }

    private static string Number(double value, string format)
    {
        string text = value.ToString(format, CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }
}
