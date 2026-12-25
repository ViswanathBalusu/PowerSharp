// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.SvgConversion;

/// <summary>Where the text of an image is anchored, which decides how its text box grows when the text or its font changes.</summary>
internal enum TextLineAnchor
{
    Start,
    Middle,
    End,
}

/// <summary>
/// One line of the text of an image as one text box: glyph runs that follow each other on a baseline are runs of one paragraph, letter and word spacing
/// becomes character spacing, and raised or lowered runs become superscript and subscript (spec 14 section 6.10).
/// </summary>
internal sealed class TextMapper
{
    // Gaps between two letters, in font sizes, that character spacing bridges; what is farther apart is another line.
    private const double MostGap = 0.6;
    private const double MostOverlap = 0.25;

    private readonly List<Part> _parts = [];
    private readonly double _angle;
    private readonly double _baseline;

    private TextMapper(double angle, double baseline)
    {
        (_angle, _baseline) = (angle, baseline);
    }

    /// <summary>Gets the number of letters.</summary>
    internal int Letters => _parts.Count;

    /// <summary>Gets the direction of the line in radians, clockwise.</summary>
    internal double Angle => _angle;

    /// <summary>Adds a glyph run to the lines of a text: to the last one when it goes on there, else to new ones.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="run">The run.</param>
    /// <param name="toSlide">From the units of the run to EMU on the slide.</param>
    /// <param name="paint">The paint and the opacity that tell runs of different color apart.</param>
    /// <param name="fill">The fill of the letters.</param>
    /// <returns><see langword="false"/> when a text box cannot show the run: it is mirrored, skewed, stretched or runs from right to left.</returns>
    internal static bool TryAdd(List<TextMapper> lines, GlyphRun run, Matrix3x2 toSlide, (PaintId Paint, float Opacity) paint, Fill fill)
    {
        if (run.IsRightToLeft || run.Orientation != GlyphOrientation.Horizontal || run.SourceText.Length == 0 || run.Clusters.Length != run.GlyphCount
            || !TryGetTurn(toSlide, out double angle, out double scale))
        {
            return false;
        }

        double cos = DeterministicMath.Cos(angle);
        double sin = DeterministicMath.Sin(angle);
        double size = run.EmSize * scale;
        ReadOnlySpan<float> advances = run.Positions.Advances;
        TextMapper? line = lines.Count > 0 ? lines[^1] : null;
        for (int i = 0; i < run.GlyphCount;)
        {
            GlyphCluster cluster = run.GetCluster(i);
            var at = Vector2.Transform(run.GetGlyphOrigin(i), toSlide);
            double start = (at.X * cos) + (at.Y * sin);
            double across = (at.Y * cos) - (at.X * sin);
            double end = start;
            do
            {
                end += advances[i++] * scale;
            }
            while (i < run.GlyphCount && run.GetCluster(i) == cluster);

            if (cluster.Length == 0)
            {
                continue;
            }

            var part = new Part(run.SourceText.Substring(cluster.Start, cluster.Length), start, end, size, run.Face, run.SyntheticStyle, paint, fill);
            if (line is null || !line.TryAppend(part, angle, across))
            {
                line = new TextMapper(angle, across);
                line._parts.Add(part);
                lines.Add(line);
            }
        }

        return true;
    }

    /// <summary>Makes a line that an image draws along the text an underline or a strikethrough.</summary>
    /// <param name="bar">The rectangle in units of the text.</param>
    /// <param name="toSlide">From these units to EMU on the slide.</param>
    /// <param name="paint">The paint and the opacity of the rectangle.</param>
    /// <returns><see langword="false"/> when the rectangle is no such line.</returns>
    internal bool TryDecorate(RectangleF bar, Matrix3x2 toSlide, (PaintId Paint, float Opacity) paint)
    {
        if (!TryGetTurn(toSlide, out double angle, out double scale) || Math.Abs(angle - _angle) > 1e-4)
        {
            return false;
        }

        double cos = DeterministicMath.Cos(angle);
        double sin = DeterministicMath.Sin(angle);
        var from = Vector2.Transform(new Vector2(bar.Left, bar.Top + (bar.Height / 2)), toSlide);
        double left = (from.X * cos) + (from.Y * sin);
        double right = left + (bar.Width * scale);
        double below = (from.Y * cos) - (from.X * sin) - _baseline;
        int first = _parts.FindIndex(part => Math.Abs(part.Start - left) <= 0.05 * part.Size);
        int last = _parts.FindLastIndex(part => Math.Abs(part.End - right) <= 0.05 * part.Size);
        if (first < 0 || last < first || bar.Height * scale > 0.2 * _parts[first].Size)
        {
            return false;
        }

        double place = (below - _parts[first].Shift) / _parts[first].Size;
        bool under = place is > 0 and < 0.35;
        if (!under && place is not (> -0.5 and < -0.15))
        {
            return false;
        }

        for (int i = first; i <= last; i++)
        {
            if (_parts[i].Paint != paint)
            {
                return false;
            }
        }

        for (int i = first; i <= last; i++)
        {
            _parts[i].Underlined |= under;
            _parts[i].Struck |= !under;
        }

        return true;
    }

    /// <summary>Adds the text box, whose first baseline lies on that of the text.</summary>
    internal void AddTo(ShapeCollection target, TextLineAnchor anchor)
    {
        // The height of a line and the place of its baseline: spec 12 section 6.11.2.
        double largest = 0;
        double ascent = 0;
        double descent = 0;
        foreach (Part part in _parts)
        {
            var metrics = FaceLineMetrics.Get(part.Face as FontFace);
            double share = 1.2 * part.Size / (metrics.Ascent + metrics.Descent);
            largest = Math.Max(largest, part.Size);
            ascent = Math.Max(ascent, metrics.Ascent * share);
            descent = Math.Max(descent, metrics.Descent * share);
        }

        double height = 1.2 * largest;
        double top = _baseline - (height * ascent / (ascent + descent));

        // Room for a font that is a little wider where the deck is opened; the text does not wrap.
        double left = _parts[0].Start;
        double width = Math.Max(_parts[^1].End - left, 1);
        double room = (width * 0.08) + Length.EmuPerPoint;
        left -= anchor switch
        {
            TextLineAnchor.Middle => room / 2,
            TextLineAnchor.End => room,
            _ => 0,
        };
        width += room;

        // A turned box is turned about its middle.
        double along = left + (width / 2);
        double across = top + (height / 2);
        double cos = DeterministicMath.Cos(_angle);
        double sin = DeterministicMath.Sin(_angle);
        double x = (along * cos) - (across * sin) - (width / 2);
        double y = (along * sin) + (across * cos) - (height / 2);
        var frame = new Rect2D(Emu(x), Emu(y), Emu(Math.Max(width, 1)), Emu(Math.Max(height, 1)));
        AutoShape box = target.AddTextBox(frame);
        if (_angle != 0)
        {
            double degrees = ((_angle * 180 / Math.PI) + 360) % 360;
            box.Transform = new DeclaredTransform(new Point2D(frame.X, frame.Y), new Size2D(frame.Width, frame.Height), Primitives.Angle.FromDegrees(degrees), null, null);
        }

        TextBodyProperties body = box.TextBody!.Properties;
        var zero = new Length(0);
        (body.InsetLeft, body.InsetTop, body.InsetRight, body.InsetBottom) = (zero, zero, zero, zero);
        body.Wrap = TextWrapping.None;
        Paragraph paragraph = box.TextBody.Paragraphs.Count > 0 ? box.TextBody.Paragraphs[0] : box.TextBody.AddParagraph();
        if (anchor != TextLineAnchor.Start)
        {
            paragraph.Properties.Alignment = anchor == TextLineAnchor.Middle ? TextAlignment.Center : TextAlignment.Right;
        }

        WriteRuns(paragraph);
    }

    /// <summary>Tells whether a matrix only moves, turns and scales alike in both directions, and by how much.</summary>
    private static bool TryGetTurn(Matrix3x2 toSlide, out double angle, out double scale)
    {
        double across = Math.Sqrt(((double)toSlide.M11 * toSlide.M11) + ((double)toSlide.M12 * toSlide.M12));
        double down = Math.Sqrt(((double)toSlide.M21 * toSlide.M21) + ((double)toSlide.M22 * toSlide.M22));
        angle = DeterministicMath.Atan2(toSlide.M12, toSlide.M11);
        angle = Math.Abs(angle) < 1e-4 ? 0 : angle;
        scale = down;
        double skew = ((double)toSlide.M11 * toSlide.M21) + ((double)toSlide.M12 * toSlide.M22);
        return across > 0 && down > 0 && toSlide.GetDeterminant() > 0 && Math.Abs(across - down) <= 0.03 * down && Math.Abs(skew) <= 0.01 * across * down;
    }

    private static Length Emu(double value)
    {
        return new Length((long)Math.Round(value, MidpointRounding.ToEven));
    }

    // Whether the letter goes on where the line ends.
    private bool TryAppend(Part part, double angle, double across)
    {
        Part last = _parts[^1];
        double size = Math.Max(last.Size, part.Size);
        double gap = part.Start - last.End;
        double shift = across - _baseline;
        if (Math.Abs(angle - _angle) > 1e-4 || gap > MostGap * size || gap < -MostOverlap * size || Math.Abs(shift) > 0.6 * size)
        {
            return false;
        }

        last.Spacing = Math.Abs(gap) > 0.02 * last.Size ? gap : 0;
        part.Shift = Math.Abs(shift) > 0.03 * size ? shift : 0;

        // The space after the last letter does not show; as that of the letter before it needs no run of its own.
        part.Spacing = last.Spacing;
        _parts.Add(part);
        return true;
    }

    private void WriteRuns(Paragraph paragraph)
    {
        var text = new StringBuilder();
        for (int i = 0; i < _parts.Count; i++)
        {
            Part part = _parts[i];
            _ = text.Append(part.Text);
            if (i + 1 < _parts.Count && part.LooksLike(_parts[i + 1]))
            {
                continue;
            }

            Run run = paragraph.AppendRun(text.ToString());
            _ = text.Clear();
            RunProperties properties = run.Properties;

            // PowerPoint draws superscript and subscript at two thirds of their size.
            double size = part.Shift != 0 ? part.Size * 1.5 : part.Size;
            var font = new TextFont(part.Face.Identity.Family);
            properties.Size = Emu(size);
            (properties.Latin, properties.EastAsian, properties.ComplexScript) = (font, font, font);
            properties.Bold = part.Face.Identity.Weight >= 600 || part.Synthetic.IsBold;
            properties.Italic = part.Face.Identity.Style != FontFaceStyle.Normal || part.Synthetic.IsOblique;
            properties.Fill = part.Fill;
            if (part.Shift != 0)
            {
                properties.Baseline = new Ratio((int)Math.Round(Math.Clamp(-part.Shift / size, -1, 1) * Ratio.UnitsPerWhole));
            }

            if (part.Spacing != 0)
            {
                properties.Spacing = Emu(part.Spacing);
            }

            if (part.Underlined)
            {
                properties.Underline = TextUnderline.Single;
            }

            if (part.Struck)
            {
                properties.Strike = TextStrike.Single;
            }
        }
    }

    // A letter, or several that share a glyph. Start and End are along the line in EMU, Shift is below its baseline.
    private sealed class Part(string text, double start, double end, double size, IFontFaceRef face, SyntheticStyle synthetic, (PaintId Paint, float Opacity) paint, Fill fill)
    {
        internal string Text { get; } = text;

        internal double Start { get; } = start;

        internal double End { get; } = end;

        internal double Size { get; } = size;

        internal IFontFaceRef Face { get; } = face;

        internal SyntheticStyle Synthetic { get; } = synthetic;

        internal (PaintId Paint, float Opacity) Paint { get; } = paint;

        internal Fill Fill { get; } = fill;

        internal double Shift { get; set; }

        internal double Spacing { get; set; }

        internal bool Underlined { get; set; }

        internal bool Struck { get; set; }

        internal bool LooksLike(Part other)
        {
            return ReferenceEquals(Face, other.Face) && Synthetic == other.Synthetic && Paint == other.Paint && Math.Abs(Size - other.Size) < 0.005 * Size
                && Underlined == other.Underlined && Struck == other.Struck
                && Math.Abs(Shift - other.Shift) < 0.02 * Size && Math.Abs(Spacing - other.Spacing) < 0.02 * Size;
        }
    }
}
