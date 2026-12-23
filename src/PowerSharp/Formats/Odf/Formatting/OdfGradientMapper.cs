// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Odf.Formatting;

/// <summary>Maps <c>draw:gradient</c> and <c>draw:opacity</c> to gradient fills (FR-ODP-161 to FR-ODP-164, spec 23 section 6.6).</summary>
/// <remarks>
/// <para>
/// <b>Directions.</b> They are the ones that LibreOffice 26.8 draws: a linear gradient of 0 degrees has its start color at the top, and the angle turns it
/// counterclockwise, so that the angle of the model is 90 degrees minus that of ODF. An axial gradient has its start color on the axis and its end color on
/// both sides. The other styles have their start color outside and their end color at the center. The border is always filled with the outer color.
/// </para>
/// <para>
/// <b>Approximations</b> are reported with PS2314: steps, ellipses and squares in a box that is not square, turned ellipses, squares and rectangles, and an
/// opacity gradient that runs along another line than the colors.
/// </para>
/// </remarks>
internal sealed class OdfGradientMapper
{
    // Steps finer than the 256 levels of a color channel cannot be seen.
    private const int MaxSteps = 256;

    // The standard has fixed steps from three on.
    private const int MinSteps = 3;

    private const int Whole = Ratio.UnitsPerWhole;

    // Fills never change, so the elements that name one gradient share its fill, however many stops it has.
    private readonly Dictionary<Key, Mapped> _mapped = [];

    private readonly record struct Key(OdfStyleResource? Gradient, OdfStyleResource? OpacityGradient, Rgb24 Color, Ratio? Opacity, int Steps);

    private readonly record struct Mapped(GradientFill Fill, Form Form, bool IsApproximated);

    // A value at a position from 0 to 100,000: the three channels of a color, or an opacity in A.
    private readonly record struct Mark(int Position, double A, double B, double C);

    /// <summary>Maps the gradient of a fill, or a color with an opacity gradient.</summary>
    /// <param name="properties">The properties of the element.</param>
    /// <param name="gradient">The <c>draw:gradient</c>, or <see langword="null"/> for one color.</param>
    /// <param name="color">The color when there is no gradient.</param>
    /// <param name="opacityGradient">The <c>draw:opacity</c>, or <see langword="null"/>.</param>
    /// <param name="opacity">The constant opacity, used without an opacity gradient, or <see langword="null"/>.</param>
    /// <param name="size">The size of the box, or <see langword="null"/> when it is not known.</param>
    /// <returns>The fill.</returns>
    /// <exception cref="ArgumentException">Neither a gradient nor an opacity gradient is given.</exception>
    public GradientFill Map(OdfPropertyReader properties, OdfStyleResource? gradient, Rgb24 color, OdfStyleResource? opacityGradient, Ratio? opacity, Size2D? size)
    {
        ArgumentNullException.ThrowIfNull(properties);
        if ((gradient ?? opacityGradient) is not { } leading)
        {
            throw new ArgumentException("A gradient or an opacity gradient is needed.", nameof(gradient));
        }

        OdfReadContext document = properties.Document;
        int steps = 0;
        if (gradient is not null && !OdfNumber.TryReadInt32(properties.Get(OdfNamespace.Draw, "gradient-step-count"), document.Scope, "draw:gradient-step-count", properties.Location, out steps))
        {
            steps = 0;
        }

        // Zero steps are as many as the device can show.
        steps = steps <= 0 ? 0 : Math.Clamp(steps, MinSteps, MaxSteps);
        var key = new Key(gradient, opacityGradient, gradient is null ? color : default, opacityGradient is null ? opacity : null, steps);
        if (!_mapped.TryGetValue(key, out Mapped mapped))
        {
            mapped = Create(key, leading, document);
            _mapped.Add(key, mapped);
        }

        if (mapped.IsApproximated || mapped.Form.IsApproximated(size))
        {
            document.Scope.Diagnostics.Report(DiagnosticDescriptors.GradientApproximatedOnLoad, properties.Location, deduplicationKey: "odf.gradient:" + leading.Name);
        }

        return mapped.Fill;
    }

    private static Mapped Create(Key key, OdfStyleResource leading, OdfReadContext document)
    {
        var form = Form.Read(leading, document);
        bool approximated = false;
        List<Mark> colors = [new Mark(0, key.Color.R, key.Color.G, key.Color.B)];
        if (key.Gradient is { } gradient)
        {
            colors = ReadColors(gradient, document);
            if (key.Steps > 0)
            {
                colors = Band(colors, key.Steps);
                approximated = true;
            }

            colors = form.Place(colors);
        }

        List<Mark> alphas;
        if (key.OpacityGradient is not { } opacityGradient)
        {
            alphas = [new Mark(0, key.Opacity is { } constant ? OdfColor.OpacityToAlpha(constant).Units : Whole, 0, 0)];
        }
        else
        {
            Form other = key.Gradient is null ? form : Form.Read(opacityGradient, document);
            alphas = other.Place(ReadOpacities(opacityGradient, document));
            if (form.IsOpposite(other))
            {
                alphas = Reverse(alphas);
            }
            else
            {
                approximated |= !form.IsAlong(other);
            }
        }

        return new Mapped(new GradientFill(Combine(colors, alphas), form.Shading, null, TileFlip.None, true), form, approximated);
    }
    private static List<Mark> ReadColors(OdfStyleResource gradient, OdfReadContext document)
    {
        OdfStyleElement element = gradient.Element;
        var marks = new List<Mark>();
        foreach (OdfStyleElement stop in Stops(element, "gradient-stop", document))
        {
            string? text = stop.GetAttribute(OdfNamespace.Loext, "color-value") ?? stop.GetAttribute(OdfNamespace.Svg, "stop-color");
            if (TryReadOffset(stop, marks, document, gradient.Location, out int position) && OdfColor.TryRead(text, document.Scope, "loext:color-value", gradient.Location, out Rgb24 color))
            {
                marks.Add(new Mark(position, color.R, color.G, color.B));
            }
        }

        if (marks.Count < 2)
        {
            marks.Clear();
            _ = OdfColor.TryRead(element.GetAttribute(OdfNamespace.Draw, "start-color"), document.Scope, "draw:start-color", gradient.Location, out Rgb24 start);
            _ = OdfColor.TryRead(element.GetAttribute(OdfNamespace.Draw, "end-color"), document.Scope, "draw:end-color", gradient.Location, out Rgb24 end);
            marks.Add(new Mark(0, start.R, start.G, start.B));
            marks.Add(new Mark(Whole, end.R, end.G, end.B));
        }

        Ratio first = ReadPercent(element, "start-intensity", Ratio.One, gradient, document);
        Ratio last = ReadPercent(element, "end-intensity", Ratio.One, gradient, document);
        if (first != Ratio.One || last != Ratio.One)
        {
            for (int i = 0; i < marks.Count; i++)
            {
                Mark mark = marks[i];
                var intensity = new Ratio((int)Math.Round(first.Units + (((double)last.Units - first.Units) * mark.Position / Whole), MidpointRounding.AwayFromZero));
                Rgb24 scaled = OdfColor.ApplyIntensity(new Rgb24((byte)mark.A, (byte)mark.B, (byte)mark.C), intensity);
                marks[i] = new Mark(mark.Position, scaled.R, scaled.G, scaled.B);
            }
        }

        return marks;
    }

    private static List<Mark> ReadOpacities(OdfStyleResource gradient, OdfReadContext document)
    {
        var marks = new List<Mark>();
        foreach (OdfStyleElement stop in Stops(gradient.Element, "opacity-stop", document))
        {
            if (TryReadOffset(stop, marks, document, gradient.Location, out int position)
                && TryReadFraction(stop.GetAttribute(OdfNamespace.Svg, "stop-opacity"), document, "svg:stop-opacity", gradient.Location, out int opacity))
            {
                marks.Add(new Mark(position, opacity, 0, 0));
            }
        }

        if (marks.Count < 2)
        {
            marks.Clear();
            marks.Add(new Mark(0, OdfColor.OpacityToAlpha(ReadPercent(gradient.Element, "start", Ratio.One, gradient, document)).Units, 0, 0));
            marks.Add(new Mark(Whole, OdfColor.OpacityToAlpha(ReadPercent(gradient.Element, "end", Ratio.One, gradient, document)).Units, 0, 0));
        }

        return marks;
    }

    // The stops of an extension, at most as many as a gradient is drawn with; the rest would only cost memory for every shape that names the gradient.
    private static IEnumerable<OdfStyleElement> Stops(OdfStyleElement element, string localName, OdfReadContext document)
    {
        if (!document.Options.ReadExtensions)
        {
            yield break;
        }

        int count = 0;
        foreach (OdfStyleElement child in element.Children)
        {
            if (!child.Is(OdfNamespace.Loext, localName))
            {
                continue;
            }

            if (++count > document.Scope.Limits.MaxGradientStops)
            {
                document.Scope.Diagnostics.Report(DiagnosticDescriptors.GradientApproximatedOnLoad, null, deduplicationKey: "odf.gradient.stops");
                yield break;
            }

            yield return child;
        }
    }

    // Offsets that run backward are moved up to the one before, as SVG does.
    private static bool TryReadOffset(OdfStyleElement stop, List<Mark> marks, OdfReadContext document, DiagnosticLocation? location, out int position)
    {
        if (!TryReadFraction(stop.GetAttribute(OdfNamespace.Svg, "offset"), document, "svg:offset", location, out position))
        {
            return false;
        }

        position = marks.Count == 0 ? position : Math.Max(position, marks[^1].Position);
        return true;
    }

    private static bool TryReadFraction(string? text, OdfReadContext document, string attribute, DiagnosticLocation? location, out int units)
    {
        units = 0;
        if (text is null)
        {
            return false;
        }

        if (OdfPercent.TryParse(text, out Ratio percent))
        {
            units = Math.Clamp(percent.Units, 0, Whole);
            return true;
        }

        if (!OdfNumber.TryReadDouble(text, document.Scope, attribute, location, out double number))
        {
            return false;
        }

        units = (int)Math.Round(Math.Clamp(number, 0, 1) * Whole, MidpointRounding.AwayFromZero);
        return true;
    }

    private static Ratio ReadPercent(OdfStyleElement element, string localName, Ratio missing, OdfStyleResource resource, OdfReadContext document)
    {
        return OdfPercent.TryRead(element.GetAttribute(OdfNamespace.Draw, localName), document.Scope, "draw:" + localName, resource.Location, out Ratio value) ? value : missing;
    }

    // n bands of one color each, from the first to the last color.
    private static List<Mark> Band(List<Mark> marks, int steps)
    {
        var bands = new List<Mark>(steps * 2);
        for (int i = 0; i < steps; i++)
        {
            Mark value = Sample(marks, (double)Whole * i / (steps - 1), after: true);
            value = new Mark(0, Math.Round(value.A, MidpointRounding.AwayFromZero), Math.Round(value.B, MidpointRounding.AwayFromZero), Math.Round(value.C, MidpointRounding.AwayFromZero));
            bands.Add(value with { Position = (int)((long)Whole * i / steps) });
            bands.Add(value with { Position = (int)((long)Whole * (i + 1) / steps) });
        }

        return bands;
    }

    // The value at a position. Where two marks share it the color jumps, and the side decides.
    private static Mark Sample(List<Mark> marks, double position, bool after)
    {
        if (after)
        {
            int i = marks.Count - 1;
            while (i >= 0 && marks[i].Position > position)
            {
                i--;
            }

            return i < 0 ? marks[0] : i == marks.Count - 1 ? marks[i] : Between(marks[i], marks[i + 1], position);
        }

        int j = 0;
        while (j < marks.Count && marks[j].Position < position)
        {
            j++;
        }

        return j == marks.Count ? marks[^1] : j == 0 ? marks[0] : Between(marks[j - 1], marks[j], position);
    }

    private static Mark Between(Mark from, Mark to, double position)
    {
        if (to.Position == from.Position)
        {
            return to;
        }

        double t = (position - from.Position) / (to.Position - from.Position);
        return new Mark((int)position, from.A + ((to.A - from.A) * t), from.B + ((to.B - from.B) * t), from.C + ((to.C - from.C) * t));
    }

    private static List<Mark> Reverse(List<Mark> marks)
    {
        var reversed = new List<Mark>(marks.Count);
        for (int i = marks.Count - 1; i >= 0; i--)
        {
            reversed.Add(marks[i] with { Position = Whole - marks[i].Position });
        }

        return reversed;
    }

    // The stops at the union of the positions of the colors and the opacities.
    private static GradientStop[] Combine(List<Mark> colors, List<Mark> alphas)
    {
        var positions = new SortedSet<int>();
        AddPositions(colors);
        AddPositions(alphas);

        var stops = new List<GradientStop>(positions.Count + 2);
        foreach (int position in positions)
        {
            GradientStop before = Stop(position, Sample(colors, position, after: false), Sample(alphas, position, after: false));
            GradientStop after = Stop(position, Sample(colors, position, after: true), Sample(alphas, position, after: true));
            stops.Add(before);
            if (after != before)
            {
                stops.Add(after);
            }
        }

        return [.. stops];

        // One mark is a value that is the same everywhere and needs no stop of its own.
        void AddPositions(List<Mark> marks)
        {
            if (marks.Count > 1)
            {
                foreach (Mark mark in marks)
                {
                    _ = positions.Add(mark.Position);
                }
            }
        }
    }

    private static GradientStop Stop(int position, Mark color, Mark alpha)
    {
        var rgb = new Rgb24(Channel(color.A), Channel(color.B), Channel(color.C));
        var opacity = new Ratio((int)Math.Round(alpha.A, MidpointRounding.AwayFromZero));
        return new GradientStop(new Ratio(position), OdfPropertyReader.Color(rgb, opacity));
    }

    private static byte Channel(double value)
    {
        return (byte)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 0, 255);
    }

    private enum Style
    {
        Linear,
        Axial,
        Radial,
        Ellipsoid,
        Square,
        Rectangular,
    }

    // Where a gradient runs: its style, its angle, its center and its border.
    private readonly record struct Form(Style Style, Angle Angle, Ratio X, Ratio Y, Ratio Border)
    {
        private bool IsLine => Style is Style.Linear or Style.Axial;

        /// <summary>Gets the shading of the model.</summary>
        public GradientShading Shading => IsLine
            ? new LinearShading(new Angle((Angle.FullCircleUnits / 4) - Angle.Units).Normalize(), false)
            : new PathShading(
                Style is Style.Radial or Style.Ellipsoid ? PathShadeKind.Circle : PathShadeKind.Rectangle,
                new RelativeRect(X, Y, new Ratio(Whole - X.Units), new Ratio(Whole - Y.Units)));

        /// <summary>Reads the form of a resource.</summary>
        public static Form Read(OdfStyleResource resource, OdfReadContext document)
        {
            OdfStyleElement element = resource.Element;
            Style style = Style.Linear;
            switch (element.GetAttribute(OdfNamespace.Draw, "style")?.Trim())
            {
                case null or "linear":
                    break;
                case "axial":
                    style = Style.Axial;
                    break;
                case "radial":
                    style = Style.Radial;
                    break;
                case "ellipsoid":
                    style = Style.Ellipsoid;
                    break;
                case "square":
                    style = Style.Square;
                    break;
                case "rectangular":
                    style = Style.Rectangular;
                    break;
                default:
                    OdfValueSupport.ReportInvalid(document.Scope, "draw:style", resource.Location);
                    break;
            }

            // A circle has no angle; its attribute is not looked at, so that nothing is reported about it.
            Angle angle = style == Style.Radial
                ? Angle.Zero
                : ProducerAngleRules.Read(element.GetAttribute(OdfNamespace.Draw, "angle"), document, "draw:angle", resource.Location);
            var half = new Ratio(Whole / 2);
            return new Form(
                style,
                angle,
                Limit(ReadPercent(element, "cx", half, resource, document)),
                Limit(ReadPercent(element, "cy", half, resource, document)),
                Limit(ReadPercent(element, "border", Ratio.Zero, resource, document)));
        }

        /// <summary>Tells whether the shading of the model differs from what ODF draws in a box.</summary>
        public bool IsApproximated(Size2D? size)
        {
            bool isSquareBox = size is { } box && box.Width == box.Height;
            return Style switch
            {
                Style.Ellipsoid => !isSquareBox,
                Style.Square => !isSquareBox || !Angle.IsMultipleOfQuarter,
                Style.Rectangular => Angle.Units % (Angle.FullCircleUnits / 2) != 0,
                _ => false,
            };
        }

        /// <summary>Tells whether the positions of another form are those of this one.</summary>
        public bool IsAlong(Form other)
        {
            return IsLine
                ? other.IsLine && other.Angle == Angle
                : !other.IsLine && X == other.X && Y == other.Y && Angle == other.Angle && Shading == other.Shading;
        }

        /// <summary>Tells whether another line runs the other way.</summary>
        public bool IsOpposite(Form other)
        {
            return IsLine && other.IsLine && Math.Abs(other.Angle.Units - Angle.Units) == Angle.FullCircleUnits / 2;
        }

        /// <summary>Moves marks from the positions of ODF, from the start to the end color, to those of the model.</summary>
        public List<Mark> Place(List<Mark> marks)
        {
            int inner = Whole - Border.Units;
            var placed = new List<Mark>(marks.Count * 2);
            if (Style == Style.Linear)
            {
                foreach (Mark mark in marks)
                {
                    placed.Add(mark with { Position = Border.Units + Scale(mark.Position, inner) });
                }

                return placed;
            }

            // From the end color at the center outward, or for an axial gradient from the end color at one side to the axis.
            for (int i = marks.Count - 1; i >= 0; i--)
            {
                int distance = Scale(marks[i].Position, inner);
                placed.Add(marks[i] with { Position = Style == Style.Axial ? (Whole - distance) / 2 : inner - distance });
            }

            if (Style == Style.Axial)
            {
                foreach (Mark mark in marks)
                {
                    if (mark.Position > 0 || placed[^1] != mark with { Position = Whole / 2 })
                    {
                        placed.Add(mark with { Position = (Whole + Scale(mark.Position, inner)) / 2 });
                    }
                }
            }

            return placed;
        }

        private static Ratio Limit(Ratio value)
        {
            return new Ratio(Math.Clamp(value.Units, 0, Whole));
        }

        private static int Scale(int position, int range)
        {
            return (int)Math.Round((double)position * range / Whole, MidpointRounding.AwayFromZero);
        }
    }
}
