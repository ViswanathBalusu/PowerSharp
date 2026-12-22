// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Svg.Effects;

/// <summary>
/// Builds the filter of an effect stack (spec 29 section 6.5, FR-SVG-044, FR-SVG-046): the content filters in the composition order of <see cref="EffectCompositionPlan"/>, then the shadow and
/// the glow beneath the content. The kernels are those of the raster backend: a blur of radius ρ has σ = ρ / 2; a glow grows the shape by 0.46 of its radius and blurs it with a sixth; a soft edge
/// shrinks it by 0.885 of its radius and blurs it with a third.
/// </summary>
/// <remarks>
/// <c>feMorphology</c> grows by a rectangle where the raster backend grows by a disc. Four rectangles inscribed in the disc, merged for a glow and intersected for a soft edge, keep the corners of a
/// shape round.
/// </remarks>
internal static class SvgFilterBuilder
{
    /// <summary>The dilation of a glow, as a fraction of its radius.</summary>
    public const double GlowDilation = 0.46;

    /// <summary>The standard deviation of a glow, as a fraction of its radius.</summary>
    public const double GlowDeviation = 1d / 6d;

    /// <summary>The erosion of a soft edge, as a fraction of its radius.</summary>
    public const double SoftEdgeErosion = 0.885;

    /// <summary>The standard deviation of a soft edge, as a fraction of its radius.</summary>
    public const double SoftEdgeDeviation = 1d / 3d;

    private const string Graphic = "SourceGraphic";
    private const string Alpha = "SourceAlpha";

    // The half sides of the rectangles whose union stands for a disc of radius 1: they touch it on the axes and at the corners of a regular polygon.
    private static readonly (double X, double Y)[] s_disc = [(1d, 0.199), (0.847, 0.566), (0.566, 0.847), (0.199, 1d)];

    /// <summary>Gets how far the effects of a stack reach beyond the content, on the page: three standard deviations of a blur, the offset of a shadow and the reach of a glow.</summary>
    /// <param name="effects">The effects.</param>
    /// <returns>The reach in points; an inner shadow and a soft edge count because their filters read beyond the content.</returns>
    public static double Reach(EffectStack effects)
    {
        ArgumentNullException.ThrowIfNull(effects);
        double reach = 0d;
        double blurred = 0d;
        foreach (Effect effect in effects)
        {
            switch (effect)
            {
                case BlurEffect blur:
                    blurred = Math.Max(blurred, 1.5 * blur.Radius);
                    break;
                case OuterShadowEffect shadow:
                    reach = Math.Max(reach, Math.Abs((double)shadow.Distance) + (1.5 * shadow.BlurRadius));
                    break;
                case InnerShadowEffect shadow:
                    reach = Math.Max(reach, Math.Abs((double)shadow.Distance) + (1.5 * shadow.BlurRadius));
                    break;
                case SoftEdgeEffect edge:
                    reach = Math.Max(reach, (SoftEdgeErosion + (3d * SoftEdgeDeviation)) * edge.Radius);
                    break;
                case GlowEffect glow:
                    reach = Math.Max(reach, (GlowDilation + (3d * GlowDeviation)) * glow.Radius);
                    break;
                default:
                    break;
            }
        }

        return reach + blurred;
    }

    /// <summary>Defines the filter of a layer.</summary>
    /// <param name="definitions">The definitions of the document.</param>
    /// <param name="decimals">The number of fractional digits of coordinates.</param>
    /// <param name="effects">The effects, which <see cref="SvgEffectRouter"/> routed to a filter.</param>
    /// <param name="content">The bounds of the content in the space of the layer.</param>
    /// <param name="toPage">The matrix from that space to the page: a rotation, a mirror image, a scale and a move at most.</param>
    /// <param name="paint">Gives the paint of an overlay.</param>
    /// <returns>The ID of the filter, or <see langword="null"/> when the effects change nothing.</returns>
    public static string? Define(SvgDefinitions definitions, int decimals, EffectStack effects, RectangleF content, Matrix3x2 toPage, Func<PaintId, Paint> paint)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(effects);
        ArgumentNullException.ThrowIfNull(paint);
        double scale = Math.Sqrt(((double)toPage.M11 * toPage.M11) + ((double)toPage.M12 * toPage.M12));
        double reach = Reach(effects) / scale;
        var buffer = new SvgPageBuffer(decimals);
        _ = buffer.StartElement("filter")
            .Attribute("filterUnits", "userSpaceOnUse")
            .Attribute("primitiveUnits", "userSpaceOnUse")
            .Attribute("x", content.X - reach)
            .Attribute("y", content.Y - reach)
            .Attribute("width", content.Width + (2d * reach))
            .Attribute("height", content.Height + (2d * reach))
            .Attribute("color-interpolation-filters", "sRGB");
        var graph = new Graph(buffer, toPage, scale, paint);
        foreach (EffectPass pass in EffectCompositionPlan.Create(effects))
        {
            graph.Add(pass.Effect);
        }

        return graph.IsEmpty ? null : definitions.GetOrAdd(SvgDefinitionKind.Filter, buffer.EndElement());
    }

    private sealed class Graph(SvgPageBuffer buffer, Matrix3x2 toPage, double scale, Func<PaintId, Paint> paint)
    {
        // The results beneath the content, from the bottom.
        private readonly List<string> _layers = [];
        private string _content = Graphic;
        private int _results;

        public bool IsEmpty => _results == 0;

        // The filters of the display list read the alpha of the filtered content.
        private string ContentAlpha => _content == Graphic ? Alpha : _content;

        public void Add(Effect? effect)
        {
            switch (effect)
            {
                case SoftEdgeEffect edge when edge.Radius > 0f:
                    {
                        string mask = Blur(Morphology("erode", ContentAlpha, SoftEdgeErosion * edge.Radius / scale), SoftEdgeDeviation * edge.Radius / scale);
                        _content = Composite(_content, mask, "in");
                        break;
                    }

                case BlurEffect blur when blur.Radius > 0f:
                    _content = Blur(_content, 0.5 * blur.Radius / scale);
                    break;
                case InnerShadowEffect shadow when SvgPaintWriter.IsVisible(shadow.Color):
                    {
                        // What the content leaves open, moved and blurred, on top of the content.
                        _ = Start("feComponentTransfer").Attribute("in", ContentAlpha);
                        _ = buffer.StartElement("feFuncA").Attribute("type", "linear").Attribute("slope", -1).Attribute("intercept", 1).EndElement();
                        string open = Blur(Offset(End(), shadow.Distance, shadow.Direction), 0.5 * shadow.BlurRadius / scale);
                        _content = Composite(Composite(Flood(shadow.Color), open, "in"), _content, "atop");
                        break;
                    }

                case FillOverlayEffect overlay when paint(overlay.Paint) is SolidPaint solid && SvgPaintWriter.IsVisible(solid.Color):
                    _content = Overlay(solid.Color, overlay.Blend);
                    break;
                case OuterShadowEffect shadow when SvgPaintWriter.IsVisible(shadow.Color):
                    {
                        string alpha = Offset(Blur(ContentAlpha, 0.5 * shadow.BlurRadius / scale), shadow.Distance, shadow.Direction);
                        _layers.Add(Composite(Flood(shadow.Color), alpha, "in"));
                        break;
                    }

                case GlowEffect glow when glow.Radius > 0f && SvgPaintWriter.IsVisible(glow.Color):
                    {
                        string alpha = Blur(Morphology("dilate", ContentAlpha, GlowDilation * glow.Radius / scale), GlowDeviation * glow.Radius / scale);
                        _layers.Add(Composite(Flood(glow.Color), alpha, "in"));
                        break;
                    }

                case null when _layers.Count > 0:
                    _layers.Add(_content);
                    _content = Merge(_layers);
                    break;
                default:
                    break;
            }
        }

        // The color blended over opaque content, cut to the alpha of the content; a translucent color mixes the result with the content.
        private string Overlay(ColorF color, BlendMode blend)
        {
            string flood = Flood(color with { A = 1f });
            _ = Start("feBlend").Attribute("in", flood).Attribute("in2", _content).Attribute("mode", SvgLayerWriter.BlendKeyword(blend));
            string blended = Composite(End(), _content, "in");
            if (!(color.A < 1f))
            {
                return blended;
            }

            _ = Start("feComposite")
                .Attribute("in", blended)
                .Attribute("in2", _content)
                .Attribute("operator", "arithmetic")
                .Attribute("k2", Number(color.A))
                .Attribute("k3", Number(1d - color.A));
            return End();
        }

        private string Morphology(string operation, string input, double radius)
        {
            // Every pixel that is drawn at all counts as inside, so a translucent shape has the glow and the edge of an opaque one.
            _ = Start("feComponentTransfer").Attribute("in", input);
            _ = buffer.StartElement("feFuncA").Attribute("type", "linear").Attribute("slope", 255).EndElement();
            input = End();
            string result = string.Empty;
            var parts = new List<string>(s_disc.Length);
            foreach ((double x, double y) in s_disc)
            {
                _ = Start("feMorphology")
                    .Attribute("in", input)
                    .Attribute("operator", operation)
                    .Attribute("radius", Number(x * radius) + " " + Number(y * radius));
                string part = End();
                parts.Add(part);
                result = result.Length == 0 ? part : operation == "erode" ? Composite(result, part, "in") : part;
            }

            return operation == "erode" ? result : Merge(parts);
        }

        private string Blur(string input, double deviation)
        {
            string value = Number(deviation);
            if (value == "0")
            {
                return input;
            }

            _ = Start("feGaussianBlur").Attribute("in", input).Attribute("stdDeviation", value);
            return End();
        }

        // The offset is a vector of the page, seen from the space of the layer.
        private string Offset(string input, float distance, float direction)
        {
            var offset = new Vector2((float)(distance * Math.Cos(direction)), (float)(distance * Math.Sin(direction)));
            _ = Affine.TryInvert(toPage, out Matrix3x2 inverse);
            offset = Vector2.TransformNormal(offset, inverse);
            string x = Number(offset.X);
            string y = Number(offset.Y);
            if (x == "0" && y == "0")
            {
                return input;
            }

            _ = Start("feOffset").Attribute("in", input).Attribute("dx", x).Attribute("dy", y);
            return End();
        }

        private string Flood(ColorF color)
        {
            _ = Start("feFlood").Attribute("flood-color", SvgPaintWriter.FormatColor(color));
            string opacity = SvgPaintWriter.FormatOpacity(color);
            if (opacity != "1")
            {
                _ = buffer.Attribute("flood-opacity", opacity);
            }

            return End();
        }

        private string Composite(string input, string second, string operation)
        {
            _ = Start("feComposite").Attribute("in", input).Attribute("in2", second).Attribute("operator", operation);
            return End();
        }

        private string Merge(List<string> inputs)
        {
            _ = Start("feMerge");
            foreach (string input in inputs)
            {
                _ = buffer.StartElement("feMergeNode").Attribute("in", input).EndElement();
            }

            return End();
        }

        // Every primitive names its result, so that no implicit input is used.
        private SvgPageBuffer Start(string primitive)
        {
            _results++;
            return buffer.StartElement(primitive).Attribute("result", Name());
        }

        private string End()
        {
            _ = buffer.EndElement();
            return Name();
        }

        private string Name()
        {
            return "r" + _results.ToString(CultureInfo.InvariantCulture);
        }

        private static string Number(double value)
        {
            string text = SvgNumberFormat.Format(value, 4);
            return text == "-0" ? "0" : text;
        }
    }
}
