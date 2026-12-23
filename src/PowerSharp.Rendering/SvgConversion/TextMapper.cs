// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Text;

namespace PowerSharp.Rendering.SvgConversion;

/// <summary>A glyph run of the image as a text box that starts at its first baseline, or as outlines.</summary>
internal readonly struct TextMapper
{
    private readonly GlyphRun _run;
    private readonly Matrix3x2 _transform;
    private readonly double _scaleX;
    private readonly double _scaleY;
    private readonly double _left;
    private readonly double _baseline;
    private readonly double _width;

    internal TextMapper(GlyphRun run, Matrix3x2 transform, double x, double y, double scaleX, double scaleY)
    {
        (_run, _transform, _scaleX, _scaleY) = (run, transform, scaleX, scaleY);
        if (run.GlyphCount == 0)
        {
            return;
        }

        float left = float.MaxValue;
        float right = float.MinValue;
        for (int i = 0; i < run.GlyphCount; i++)
        {
            PointF origin = run.GetGlyphOrigin(i);
            float advance = run.Face.GetHorizontalAdvance(run.GetGlyphId(i));

            // Advances are in em units or in font units.
            advance = advance > 16 ? advance / run.Face.UnitsPerEm : advance;
            left = Math.Min(left, origin.X);
            right = Math.Max(right, origin.X + (advance * run.EmSize));
        }

        var start = Vector2.Transform(new Vector2(left, run.GetGlyphOrigin(0).Y), transform);
        _left = x + (start.X * scaleX);
        _baseline = y + (start.Y * scaleY);
        _width = (right - left) * transform.M11 * scaleX;
    }

    /// <summary>Gets a value that tells whether the text is not turned, mirrored or skewed, so that a text box can hold it.</summary>
    internal bool IsUpright => _transform.M12 == 0 && _transform.M21 == 0 && _transform.M11 > 0 && _transform.M22 > 0 && !_run.IsRightToLeft && _run.SourceText.Length > 0;

    /// <summary>Gets the box of the text on the slide, from the size of the letters.</summary>
    internal Rect2D Frame
    {
        get
        {
            double size = _run.EmSize * Math.Abs(_transform.M22) * _scaleY;
            (double ascent, double descent) = Metrics();
            return new Rect2D(
                new Length((long)Math.Round(_left)),
                new Length((long)Math.Round(_baseline - (ascent * size))),
                new Length((long)Math.Round(Math.Max(_width, 1))),
                new Length((long)Math.Round(Math.Max((ascent + descent) * size, 1))));
        }
    }

    internal void AddTextBox(ShapeCollection target, Fill fill)
    {
        Rect2D frame = Frame;

        // Room for a font that is a little wider where the deck is opened; the text does not wrap.
        frame = new Rect2D(frame.X, frame.Y, new Length((long)(frame.Width.Emu * 1.08) + Length.EmuPerPoint), frame.Height);
        AutoShape box = target.AddTextBox(frame);
        var zero = new Length(0);
        box.TextBody!.Properties.InsetLeft = zero;
        box.TextBody.Properties.InsetTop = zero;
        box.TextBody.Properties.InsetRight = zero;
        box.TextBody.Properties.InsetBottom = zero;
        box.TextBody.Properties.Wrap = TextWrapping.None;
        Paragraph paragraph = box.TextBody.Paragraphs.Count > 0 ? box.TextBody.Paragraphs[0] : box.TextBody.AddParagraph();
        Run run = paragraph.AppendRun(_run.SourceText);
        run.Properties.Size = new Length((long)Math.Round(_run.EmSize * _transform.M22 * _scaleY));
        run.Properties.Latin = new TextFont(_run.Face.Identity.Family);
        run.Properties.Bold = _run.Face.Identity.Weight >= 600 || _run.SyntheticStyle.IsBold;
        run.Properties.Italic = _run.Face.Identity.Style != FontFaceStyle.Normal || _run.SyntheticStyle.IsOblique;
        run.Properties.Fill = fill;
    }

    /// <summary>Gives the outlines of the glyphs in user units.</summary>
    internal Graphics.Paths.Path Outline()
    {
        var builder = new PathBuilder();
        for (int i = 0; i < _run.GlyphCount; i++)
        {
            PointF origin = _run.GetGlyphOrigin(i);
            float size = _run.EmSize;

            // Outlines are in em units with the y axis up.
            Vector2 At(Vector2 point)
            {
                return new Vector2(origin.X + (point.X * size), origin.Y - (point.Y * size));
            }

            foreach (Subpath subpath in _run.Face.GetOutline(_run.GetGlyphId(i)).EnumerateSubpaths())
            {
                int next = 0;
                foreach (PathVerb verb in subpath.Verbs)
                {
                    switch (verb)
                    {
                        case PathVerb.MoveTo:
                            _ = builder.MoveTo(At(subpath.Points[next++]));
                            break;
                        case PathVerb.LineTo:
                            _ = builder.LineTo(At(subpath.Points[next++]));
                            break;
                        case PathVerb.QuadTo:
                            _ = builder.QuadTo(At(subpath.Points[next]), At(subpath.Points[next + 1]));
                            next += 2;
                            break;
                        case PathVerb.CubicTo:
                            _ = builder.CubicTo(At(subpath.Points[next]), At(subpath.Points[next + 1]), At(subpath.Points[next + 2]));
                            next += 3;
                            break;
                        default:
                            _ = builder.Close();
                            break;
                    }
                }
            }
        }

        return builder.ToPath();
    }

    private (double Ascent, double Descent) Metrics()
    {
        double ascent = Math.Abs(_run.Face.Metrics.Ascender);
        double descent = Math.Abs(_run.Face.Metrics.Descender);
        if (ascent > 16)
        {
            (ascent, descent) = (ascent / _run.Face.UnitsPerEm, descent / _run.Face.UnitsPerEm);
        }

        return (ascent, descent);
    }
}