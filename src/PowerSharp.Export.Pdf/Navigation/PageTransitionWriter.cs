// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Pdf.Navigation;

/// <summary>What the <c>/Trans</c> dictionary of a page says (spec 27 section 6.15, FR-PDF-264; ISO 32000-2 Table 164).</summary>
/// <param name="Style">The <c>/S</c> name.</param>
/// <param name="Duration">The <c>/D</c> value in seconds, 0 to leave it out.</param>
/// <param name="Dimension">The <c>/Dm</c> name, <c>H</c> or <c>V</c>, or <see langword="null"/>.</param>
/// <param name="Motion">The <c>/M</c> name, <c>I</c> or <c>O</c>, or <see langword="null"/>.</param>
/// <param name="Angle">The <c>/Di</c> value in degrees, counterclockwise from left to right, or <see langword="null"/>.</param>
/// <param name="Scale">The <c>/SS</c> value of a fly transition, or <see langword="null"/>.</param>
internal readonly record struct PdfPageTransition(string Style, double Duration = 0, string? Dimension = null, string? Motion = null, int? Angle = null, int? Scale = null);

/// <summary>Maps the transitions of slides to the transitions of PDF pages (spec 27 section 6.15).</summary>
internal static class PageTransitionWriter
{
    /// <summary>Finds the transition of the page of a slide.</summary>
    /// <param name="transition">The effective transition of the slide.</param>
    /// <returns>The dictionary of the page, or <see langword="null"/> when the slide declares no transition.</returns>
    public static PdfPageTransition? Map(EffectiveTransition transition)
    {
        if (transition.Source == SourceLevel.BuiltInDefault)
        {
            return null;
        }

        double seconds = transition.Duration.TotalSeconds;
        TransitionOptions options = transition.Options;
        return transition.Kind switch
        {
            TransitionKind.Fade => new("Fade", seconds),
            TransitionKind.Dissolve => new("Dissolve", seconds),
            TransitionKind.Push => new("Push", seconds, Angle: AngleOf(options)),
            TransitionKind.Cover => new("Cover", seconds, Angle: AngleOf(options)),
            TransitionKind.Pull => new("Uncover", seconds, Angle: AngleOf(options)),
            TransitionKind.Wipe => new("Wipe", seconds, Angle: AngleOf(options)),
            TransitionKind.Split => options is SplitOptions split
                ? new("Split", seconds, Dimension: DimensionOf(split.Orientation), Motion: MotionOf(split.Direction))
                : new PdfPageTransition("Split", seconds, Dimension: "H", Motion: "O"),
            TransitionKind.Blinds or TransitionKind.RandomBar => new("Blinds", seconds, Dimension: options is OrientationOptions bars ? DimensionOf(bars.Orientation) : "H"),
            TransitionKind.Zoom or TransitionKind.Box => new("Box", seconds, Motion: options is InOutOptions box ? MotionOf(box.Direction) : "I"),
            TransitionKind.Flythrough => new("Fly", seconds, Motion: options is FlyThroughOptions fly ? MotionOf(fly.Direction) : "I", Angle: 0, Scale: 1),
            TransitionKind.Glitter => new("Glitter", seconds, Angle: options is GlitterOptions glitter ? AngleOf(glitter.Direction) : 0),
            TransitionKind.Cut or TransitionKind.None => new("R", seconds),
            _ => new("Fade", seconds),
        };
    }

    /// <summary>Writes the dictionary as an object.</summary>
    /// <param name="objects">The object layer; no object is open.</param>
    /// <param name="transition">The transition.</param>
    /// <returns>The object number.</returns>
    public static int Write(PdfObjectWriter objects, in PdfPageTransition transition)
    {
        int number = objects.AllocateObjectNumber();
        PdfValueWriter values = objects.BeginObject(number);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Trans"u8);
        values.WriteName("S"u8);
        values.WriteName(Name(transition.Style));
        if (transition.Duration > 0)
        {
            values.WriteName("D"u8);
            values.WriteReal(transition.Duration);
        }

        if (transition.Dimension is { } dimension)
        {
            values.WriteName("Dm"u8);
            values.WriteName(Name(dimension));
        }

        if (transition.Motion is { } motion)
        {
            values.WriteName("M"u8);
            values.WriteName(Name(motion));
        }

        if (transition.Angle is { } angle)
        {
            values.WriteName("Di"u8);
            values.WriteInteger(angle);
        }

        if (transition.Scale is { } scale)
        {
            values.WriteName("SS"u8);
            values.WriteInteger(scale);
        }

        values.EndDictionary();
        objects.EndObject();
        return number;
    }

    private static byte[] Name(string name)
    {
        return System.Text.Encoding.ASCII.GetBytes(name);
    }

    private static string DimensionOf(TransitionOrientation orientation)
    {
        return orientation == TransitionOrientation.Vertical ? "V" : "H";
    }

    private static string MotionOf(InOutDirection direction)
    {
        return direction == InOutDirection.In ? "I" : "O";
    }

    // The direction of a slide transition is the one in which the slide moves. A diagonal one takes its horizontal part, because these
    // styles of PDF move along an axis only.
    private static int AngleOf(TransitionOptions options)
    {
        return options switch
        {
            SideDirectionOptions side => AngleOf(side.Direction),
            EightDirectionOptions eight => eight.Direction switch
            {
                EightDirection.Right or EightDirection.RightUp or EightDirection.RightDown => 0,
                EightDirection.Up => 90,
                EightDirection.Down => 270,
                _ => 180,
            },
            _ => 180,
        };
    }

    private static int AngleOf(SideDirection direction)
    {
        return direction switch
        {
            SideDirection.Right => 0,
            SideDirection.Up => 90,
            SideDirection.Down => 270,
            _ => 180,
        };
    }
}
