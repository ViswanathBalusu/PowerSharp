// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Raster.Reference;

/// <summary>
/// The effects of a layer in double precision, written from the formulas of spec 25 section 6.7 (T25.14.05, TR-RAS-005) and not from the backend: the Gaussian is the sum over its whole
/// kernel to 3σ, also where the backend takes box blurs, and distances are searched and not transformed. Around the page is a transparent margin, because a glow or a shadow that leaves
/// the page is blurred back into it.
/// </summary>
/// <remarks>
/// Lengths are page points and are multiplied by the scale of the page; the layer has no transform of its own. Pixels are premultiplied, from 0 to 1. Two places of section 6.7 are taken as
/// open question 12 of the chapter explains them: the negative scale of a reflection is its mirror, and an inner shadow is composited source-atop.
/// </remarks>
internal sealed class EffectReference
{
    /// <summary>The σ in pixels above which a backend may blur with three boxes (FR-RAS-231).</summary>
    public const double BoxesAbove = 8.0;

    private const int Red = 0;
    private const int Green = 1;
    private const int Blue = 2;
    private const int Alpha = 3;

    private readonly int _margin;
    private readonly int _width;
    private readonly int _height;
    private readonly double _scale;
    private readonly RectangleF _contentBounds;
    private readonly bool _usesBoxes;
    private double[][] _content;

    /// <summary>Starts with the content of a layer.</summary>
    /// <param name="content">The premultiplied pixels of the page with the content alone.</param>
    /// <param name="contentBounds">The bounds of the content in points, to which scales, skews and ramps refer.</param>
    /// <param name="scale">The pixels of a point.</param>
    /// <param name="margin">The pixels around the page that the effects are computed on too: what an effect reaches beyond the page and its blur brings back.</param>
    /// <param name="usesBoxes">Whether a blur with σ above <see cref="BoxesAbove"/> uses the three boxes that FR-RAS-231 allows there, instead of the exact kernel.</param>
    public EffectReference(RgbaImage content, RectangleF contentBounds, double scale, int margin = 0, bool usesBoxes = false)
    {
        ArgumentNullException.ThrowIfNull(content);
        _margin = margin;
        _width = content.Width + (2 * margin);
        _height = content.Height + (2 * margin);
        _scale = scale;
        _contentBounds = contentBounds.Offset((float)(margin / scale), (float)(margin / scale));
        _usesBoxes = usesBoxes;
        _content = Empty();
        for (int i = 0; i < content.Width * content.Height; i++)
        {
            for (int channel = Red; channel <= Alpha; channel++)
            {
                _content[channel][IndexOf(i, content.Width)] = content.Pixels[(i * 4) + channel] / 255.0;
            }
        }
    }

    /// <summary>Applies effects in the order of FR-RAS-230: soft edge, blur, inner shadow and fill overlay to the content, then reflection, outer shadow and glow beneath it.</summary>
    /// <param name="overlayPaint">The color of the paint of a fill overlay.</param>
    /// <param name="effects">The effects, in any order.</param>
    /// <returns>The premultiplied pixels of the page, rounded to 8 bits.</returns>
    public RgbaImage Apply(ColorF overlayPaint, params IReadOnlyList<Effect> effects)
    {
        ForEach<SoftEdgeEffect>(effects, SoftEdge);
        ForEach<BlurEffect>(effects, blur => _content = Gaussian(_content, blur.Radius * _scale / 2.0));
        ForEach<InnerShadowEffect>(effects, InnerShadow);
        ForEach<FillOverlayEffect>(effects, overlay => FillOverlay(overlayPaint, overlay.Blend));
        double[][] page = Empty();
        ForEach<ReflectionEffect>(effects, reflection => Over(page, Reflection(reflection)));
        ForEach<OuterShadowEffect>(effects, shadow => Over(page, OuterShadow(shadow)));
        ForEach<GlowEffect>(effects, glow => Over(page, Glow(glow)));
        Over(page, _content);
        return ToImage(page);
    }

    private static void ForEach<T>(IReadOnlyList<Effect> effects, Action<T> apply)
        where T : Effect
    {
        foreach (Effect effect in effects)
        {
            if (effect is T match)
            {
                apply(match);
            }
        }
    }

    // A layer has 8 bits for each channel (FR-RAS-020): the alpha of what a soft edge or a blur left at less than half a step is 0.
    private static bool IsContent(double alpha)
    {
        return alpha * 255.0 >= 0.5;
    }

    // M = 1 where the nearest pixel without content is farther than 0.885 r + 0.5; C <- C x G(r / 3)(M).
    private void SoftEdge(SoftEdgeEffect effect)
    {
        double radius = effect.Radius * _scale;
        double[] alpha = _content[Alpha];
        int[] empty = CountRows(static a => !IsContent(a));
        double[] mask = Gaussian(Where((x, y) => IsContent(alpha[(y * _width) + x]) && !HasWithin(x, y, (0.885 * radius) + 0.5, isClosed: true, empty, outside: true)), radius / 3.0);
        foreach (double[] plane in _content)
        {
            for (int i = 0; i < plane.Length; i++)
            {
                plane[i] *= mask[i];
            }
        }
    }

    // D = 1 where the nearest pixel with content is nearer than 0.46 r; S = color x G(r / 6)(D).
    private double[][] Glow(GlowEffect effect)
    {
        double radius = effect.Radius * _scale;
        int[] content = CountRows(IsContent);
        return Colorize(Gaussian(Where((x, y) => HasWithin(x, y, 0.46 * radius, isClosed: false, content, outside: false)), radius / 6.0), effect.Color);
    }

    // S = color x transform(G(blur / 2)(A)).
    private double[][] OuterShadow(OuterShadowEffect effect)
    {
        double[] blurred = Gaussian(_content[Alpha], effect.BlurRadius * _scale / 2.0);
        Func<double, double, (double X, double Y)> back = MapBack(effect.Alignment, effect.ScaleX, effect.ScaleY, effect.SkewX, effect.SkewY, effect.Distance, effect.Direction);
        return Colorize(Resample(blurred, back, outside: 0.0), effect.Color);
    }

    // S = color x G(blur / 2)(shift(1 - A)), source-atop.
    private void InnerShadow(InnerShadowEffect effect)
    {
        double offsetX = effect.Distance * _scale * Math.Cos(effect.Direction);
        double offsetY = effect.Distance * _scale * Math.Sin(effect.Direction);
        double[] alpha = _content[Alpha];
        double[] shifted = Resample(alpha, (x, y) => (x - offsetX, y - offsetY), outside: 0.0);
        // The complement of the blurred alpha is the blurred complement, and nothing beyond the page has to be known for it.
        double[] blurred = Gaussian(shifted, effect.BlurRadius * _scale / 2.0);
        for (int i = 0; i < alpha.Length; i++)
        {
            double shadow = (1.0 - blurred[i]) * effect.Color.A;
            for (int channel = Red; channel <= Blue; channel++)
            {
                _content[channel][i] = (shadow * Component(effect.Color, channel) * alpha[i]) + (_content[channel][i] * (1.0 - shadow));
            }
        }
    }

    // W3C Compositing and Blending: the paint is the source, the content the backdrop, and the operator is source-atop.
    private void FillOverlay(ColorF paint, BlendMode mode)
    {
        double source = paint.A;
        double[] alpha = _content[Alpha];
        for (int i = 0; i < alpha.Length; i++)
        {
            if (alpha[i] == 0.0)
            {
                continue;
            }

            for (int channel = Red; channel <= Blue; channel++)
            {
                double color = Component(paint, channel);
                double backdrop = _content[channel][i] / alpha[i];
                double blended = mode switch
                {
                    BlendMode.Normal => color,
                    BlendMode.Multiply => color * backdrop,
                    BlendMode.Screen => color + backdrop - (color * backdrop),
                    _ => throw new ArgumentOutOfRangeException(nameof(mode)),
                };
                double mixed = ((1.0 - alpha[i]) * color) + (alpha[i] * blended);
                _content[channel][i] = (source * alpha[i] * mixed) + ((1.0 - source) * _content[channel][i]);
            }
        }
    }

    // R = transform(G(blur / 2)(C x ramp)); the ramp runs over the extent of the mirrored bounds along the fade direction.
    private double[][] Reflection(ReflectionEffect effect)
    {
        Func<double, double, (double X, double Y)> forward = Map(effect.Alignment, effect.ScaleX, effect.ScaleY, effect.SkewX, effect.SkewY, effect.Distance, effect.Direction);
        double Along(double x, double y)
        {
            (double mx, double my) = forward(x, y);
            return (mx * Math.Cos(effect.FadeDirection)) + (my * Math.Sin(effect.FadeDirection));
        }

        double left = _contentBounds.Left * _scale;
        double top = _contentBounds.Top * _scale;
        double right = _contentBounds.Right * _scale;
        double bottom = _contentBounds.Bottom * _scale;
        double[] corners = [Along(left, top), Along(right, top), Along(left, bottom), Along(right, bottom)];
        Array.Sort(corners);
        double[][] faded = Empty();
        for (int y = 0; y < _height; y++)
        {
            for (int x = 0; x < _width; x++)
            {
                double position = (Along(x + 0.5, y + 0.5) - corners[0]) / (corners[3] - corners[0]);
                double ramp = Math.Clamp((position - effect.StartPosition) / (effect.EndPosition - effect.StartPosition), 0.0, 1.0);
                double opacity = effect.StartOpacity + ((effect.EndOpacity - effect.StartOpacity) * ramp);
                for (int channel = Red; channel <= Alpha; channel++)
                {
                    faded[channel][(y * _width) + x] = _content[channel][(y * _width) + x] * opacity;
                }
            }
        }

        double[][] blurred = Gaussian(faded, effect.BlurRadius * _scale / 2.0);
        Func<double, double, (double X, double Y)> back = MapBack(effect.Alignment, effect.ScaleX, effect.ScaleY, effect.SkewX, effect.SkewY, effect.Distance, effect.Direction);
        return Array.ConvertAll(blurred, plane => Resample(plane, back, outside: 0.0));
    }

    // Scale, then skew by tan(k) of the scaled offsets, both about the alignment point; then the distance along the direction.
    private Func<double, double, (double X, double Y)> Map(EffectAlignment alignment, double scaleX, double scaleY, double skewX, double skewY, double distance, double direction)
    {
        (double ax, double ay) = Anchor(alignment);
        double ox = distance * _scale * Math.Cos(direction);
        double oy = distance * _scale * Math.Sin(direction);
        return (x, y) =>
        {
            double dx = scaleX * (x - ax);
            double dy = scaleY * (y - ay);
            return (ax + dx + (Math.Tan(skewX) * dy) + ox, ay + dy + (Math.Tan(skewY) * dx) + oy);
        };
    }

    private Func<double, double, (double X, double Y)> MapBack(EffectAlignment alignment, double scaleX, double scaleY, double skewX, double skewY, double distance, double direction)
    {
        (double ax, double ay) = Anchor(alignment);
        double tanX = Math.Tan(skewX);
        double tanY = Math.Tan(skewY);
        double determinant = 1.0 - (tanX * tanY);
        double ox = distance * _scale * Math.Cos(direction);
        double oy = distance * _scale * Math.Sin(direction);
        return (x, y) =>
        {
            double u = x - ax - ox;
            double v = y - ay - oy;
            return (ax + ((u - (tanX * v)) / determinant / scaleX), ay + ((v - (tanY * u)) / determinant / scaleY));
        };
    }

    private (double X, double Y) Anchor(EffectAlignment alignment)
    {
        double x = alignment is EffectAlignment.TopLeft or EffectAlignment.Left or EffectAlignment.BottomLeft ? 0.0
            : alignment is EffectAlignment.TopRight or EffectAlignment.Right or EffectAlignment.BottomRight ? 1.0 : 0.5;
        double y = alignment is EffectAlignment.TopLeft or EffectAlignment.Top or EffectAlignment.TopRight ? 0.0
            : alignment is EffectAlignment.BottomLeft or EffectAlignment.Bottom or EffectAlignment.BottomRight ? 1.0 : 0.5;
        return ((_contentBounds.Left + (x * _contentBounds.Width)) * _scale, (_contentBounds.Top + (y * _contentBounds.Height)) * _scale);
    }

    // Whether a counted pixel has its center within the distance of the center of (x, y): in every row the pixels that are near enough are one run around x.
    private bool HasWithin(int x, int y, double distance, bool isClosed, int[] counts, bool outside)
    {
        int reach = (int)Math.Ceiling(distance);
        for (int dy = -reach; dy <= reach; dy++)
        {
            int half = reach;
            while (half >= 0 && !IsNear(half, dy, distance, isClosed))
            {
                half--;
            }

            if (half < 0)
            {
                continue;
            }

            int py = y + dy;
            if (py < 0 || py >= _height || x - half < 0 || x + half >= _width)
            {
                if (outside)
                {
                    return true;
                }

                if (py < 0 || py >= _height)
                {
                    continue;
                }
            }

            int row = py * (_width + 1);
            if (counts[row + Math.Min(x + half, _width - 1) + 1] > counts[row + Math.Max(x - half, 0)])
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsNear(int dx, int dy, double distance, bool isClosed)
    {
        double squared = (dx * (double)dx) + (dy * (double)dy);
        return isClosed ? squared <= distance * distance : squared < distance * distance;
    }

    // For every row of the alpha, how many of its first pixels the test takes: from none of them to all of them.
    private int[] CountRows(Func<double, bool> test)
    {
        int[] counts = new int[(_width + 1) * _height];
        for (int y = 0; y < _height; y++)
        {
            for (int x = 0; x < _width; x++)
            {
                counts[(y * (_width + 1)) + x + 1] = counts[(y * (_width + 1)) + x] + (test(_content[Alpha][(y * _width) + x]) ? 1 : 0);
            }
        }

        return counts;
    }

    private double[] Where(Func<int, int, bool> test)
    {
        double[] plane = new double[_width * _height];
        for (int y = 0; y < _height; y++)
        {
            for (int x = 0; x < _width; x++)
            {
                plane[(y * _width) + x] = test(x, y) ? 1.0 : 0.0;
            }
        }

        return plane;
    }

    private double[][] Gaussian(double[][] planes, double sigma)
    {
        return Array.ConvertAll(planes, plane => Gaussian(plane, sigma));
    }

    private static double[] Exact(double sigma)
    {
        int reach = (int)Math.Ceiling(3.0 * sigma);
        return [.. Enumerable.Range(-reach, (2 * reach) + 1).Select(d => reach == 0 ? 1.0 : Math.Exp(-(d * (double)d) / (2.0 * sigma * sigma)))];
    }

    // The three boxes of feGaussianBlur in the W3C Filter Effects Module Level 1 as one kernel. For an even size the first two boxes lie half a pixel to either side and the third is a pixel wider.
    private static double[] Boxes(double sigma)
    {
        int size = (int)Math.Floor((sigma * 3.0 * Math.Sqrt(2.0 * Math.PI) / 4.0) + 0.5);
        double[] kernel = [1.0];
        foreach (int width in (int[])[size, size, size % 2 == 0 ? size + 1 : size])
        {
            double[] wider = new double[kernel.Length + width - 1];
            for (int i = 0; i < kernel.Length; i++)
            {
                for (int d = 0; d < width; d++)
                {
                    wider[i + d] += kernel[i];
                }
            }

            kernel = wider;
        }

        return kernel;
    }

    // The sum of exp(-d² / 2σ²) over all offsets to 3σ, normalized, along x and then along y.
    private double[] Gaussian(double[] plane, double sigma)
    {
        double[] weights = _usesBoxes && sigma > BoxesAbove ? Boxes(sigma) : Exact(sigma);
        int reach = weights.Length / 2;
        double sum = weights.Sum();
        double[] across = new double[plane.Length];
        double[] result = new double[plane.Length];
        for (int y = 0; y < _height; y++)
        {
            for (int x = 0; x < _width; x++)
            {
                double value = 0.0;
                for (int d = Math.Max(-reach, -x); d <= Math.Min(reach, _width - 1 - x); d++)
                {
                    value += weights[d + reach] * plane[(y * _width) + x + d];
                }

                across[(y * _width) + x] = value / sum;
            }
        }

        for (int y = 0; y < _height; y++)
        {
            for (int x = 0; x < _width; x++)
            {
                double value = 0.0;
                for (int d = Math.Max(-reach, -y); d <= Math.Min(reach, _height - 1 - y); d++)
                {
                    value += weights[d + reach] * across[((y + d) * _width) + x];
                }

                result[(y * _width) + x] = value / sum;
            }
        }

        return result;
    }

    // The bilinear value at the point that each pixel center comes from.
    private double[] Resample(double[] plane, Func<double, double, (double X, double Y)> back, double outside)
    {
        double[] result = new double[plane.Length];
        for (int y = 0; y < _height; y++)
        {
            for (int x = 0; x < _width; x++)
            {
                (double sx, double sy) = back(x + 0.5, y + 0.5);
                double left = Math.Floor(sx - 0.5);
                double top = Math.Floor(sy - 0.5);
                double fx = sx - 0.5 - left;
                double fy = sy - 0.5 - top;
                result[(y * _width) + x] = ((At(left, top) * (1.0 - fx)) + (At(left + 1.0, top) * fx)) * (1.0 - fy)
                    + (((At(left, top + 1.0) * (1.0 - fx)) + (At(left + 1.0, top + 1.0) * fx)) * fy);
            }
        }

        return result;

        double At(double px, double py)
        {
            return px < 0.0 || py < 0.0 || px >= _width || py >= _height ? outside : plane[((int)py * _width) + (int)px];
        }
    }

    private static double Component(ColorF color, int channel)
    {
        return channel switch
        {
            Red => color.R,
            Green => color.G,
            Blue => color.B,
            _ => color.A,
        };
    }

    private static double[][] Colorize(double[] coverage, ColorF color)
    {
        double[][] planes = [new double[coverage.Length], new double[coverage.Length], new double[coverage.Length], new double[coverage.Length]];
        for (int channel = Red; channel <= Alpha; channel++)
        {
            double component = channel == Alpha ? color.A : Component(color, channel) * color.A;
            for (int i = 0; i < coverage.Length; i++)
            {
                planes[channel][i] = coverage[i] * component;
            }
        }

        return planes;
    }

    private static void Over(double[][] page, double[][] layer)
    {
        for (int i = 0; i < page[Alpha].Length; i++)
        {
            double keep = 1.0 - layer[Alpha][i];
            for (int channel = Red; channel <= Alpha; channel++)
            {
                page[channel][i] = layer[channel][i] + (page[channel][i] * keep);
            }
        }
    }

    // The sample of a pixel of the page in a plane with the margin.
    private int IndexOf(int pixel, int pageWidth)
    {
        return (((pixel / pageWidth) + _margin) * _width) + (pixel % pageWidth) + _margin;
    }

    private double[][] Empty()
    {
        int length = _width * _height;
        return [new double[length], new double[length], new double[length], new double[length]];
    }

    private RgbaImage ToImage(double[][] page)
    {
        var image = new RgbaImage(_width - (2 * _margin), _height - (2 * _margin));
        for (int i = 0; i < image.Width * image.Height; i++)
        {
            for (int channel = Red; channel <= Alpha; channel++)
            {
                image.Pixels[(i * 4) + channel] = (byte)Math.Floor((Math.Clamp(page[channel][IndexOf(i, image.Width)], 0.0, 1.0) * 255.0) + 0.5);
            }
        }

        return image;
    }
}
