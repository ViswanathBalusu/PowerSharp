// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Tests.Shading;

/// <summary>
/// Reads, in place of a viewer, what the content stream of one shading fill paints, by the rules of ISO 32000-2 sections 8.7.4.5.3 (axial),
/// 8.7.4.5.4 (radial), 7.10.3 (type 2), 7.10.4 (type 3 with <c>/Domain</c>, <c>/Bounds</c> and <c>/Encode</c>; the later sub-domain at a
/// shared bound) and 11.6.5.2 (a luminosity soft mask set after the <c>cm</c>, read in that space within its group <c>/BBox</c>, on a black
/// backdrop). Everything is parsed from the written text with regular expressions; nothing of the writer is used.
/// </summary>
internal sealed partial class ShadingFillReader
{
    private readonly WrittenObjects _objects;
    private readonly double[] _cm = [1, 0, 0, 1, 0, 0];
    private readonly Shading _color;
    private readonly Shading? _alpha;
    private readonly double[]? _maskBox;

    /// <summary>Reads a content stream of the form <c>q path W n [cm] [/GSn gs] /Shn sh Q</c>.</summary>
    /// <param name="content">The content stream.</param>
    /// <param name="objects">The objects that were written.</param>
    /// <param name="resources">The resources of the content stream.</param>
    public ShadingFillReader(string content, WrittenObjects objects, PdfResourceScope resources)
    {
        _objects = objects;
        Match cm = Cm().Match(content);
        if (cm.Success)
        {
            for (int i = 0; i < 6; i++)
            {
                _cm[i] = double.Parse(cm.Groups[i + 1].Value, CultureInfo.InvariantCulture);
            }
        }

        string shadingName = ShOperator().Match(content).Groups[1].Value;
        _color = ReadShading(objects, Find(objects, resources, PdfResourceKind.Shading, shadingName));
        // The soft mask is the ExtGState applied after the clip, the last gs before sh.
        Match gs = GsOperator().Matches(content).LastOrDefault() ?? Match.Empty;
        if (gs.Success && content.IndexOf(gs.Value, StringComparison.Ordinal) > content.IndexOf("\nn\n", StringComparison.Ordinal))
        {
            string state = objects[Find(objects, resources, PdfResourceKind.ExtGState, gs.Groups[1].Value)];
            int mask = WrittenObjects.ReferenceAfter(state, "SMask")!.Value;
            int group = WrittenObjects.ReferenceAfter(objects[mask], "G")!.Value;
            string groupBody = objects[group];
            MaskGroup = groupBody;
            MaskDictionary = objects[mask];
            _maskBox = Numbers(BBox().Match(groupBody).Groups[1].Value);
            Match inner = GroupShading().Match(groupBody);
            _alpha = ReadShading(objects, int.Parse(inner.Groups[2].Value, CultureInfo.InvariantCulture));
            Assert.Contains("/" + inner.Groups[1].Value + " sh", groupBody, "The group paints the shading that it names.");
        }
    }

    /// <summary>Gets the body of the soft-mask group, or null without a mask.</summary>
    public string? MaskGroup { get; }

    /// <summary>Gets the body of the soft-mask dictionary, or null without a mask.</summary>
    public string? MaskDictionary { get; }

    /// <summary>Gets the color shading.</summary>
    public Shading Color => _color;

    /// <summary>Gets the alpha shading of the mask, or null.</summary>
    public Shading? Alpha => _alpha;

    /// <summary>Gets the color (three components) and the alpha at a point of the content space; null where nothing is painted.</summary>
    /// <param name="x">The x coordinate.</param>
    /// <param name="y">The y coordinate.</param>
    /// <returns>R, G, B and the alpha of the mask (1 without a mask).</returns>
    public double[]? ColorAt(double x, double y)
    {
        double a = _cm[0], b = _cm[1], c = _cm[2], d = _cm[3];
        double determinant = (a * d) - (b * c);
        double px = x - _cm[4];
        double py = y - _cm[5];
        double sx = ((px * d) - (py * c)) / determinant;
        double sy = ((py * a) - (px * b)) / determinant;
        double[]? color = _color.ValueAt(this, sx, sy);
        if (color is null)
        {
            return null;
        }

        double alpha = 1;
        if (_alpha is not null)
        {
            bool inBox = sx >= _maskBox![0] && sx <= _maskBox[2] && sy >= _maskBox[1] && sy <= _maskBox[3];
            double[]? gray = inBox ? _alpha.ValueAt(this, sx, sy) : null;
            alpha = gray is null ? 0 : gray[0];
        }

        return [color[0], color[1], color[2], alpha];
    }

    /// <summary>Evaluates a function object at a value of its input.</summary>
    /// <param name="function">The object number.</param>
    /// <param name="x">The input.</param>
    /// <returns>The outputs.</returns>
    public double[] Evaluate(int function, double x)
    {
        string body = _objects[function];
        double[] domain = Numbers(DomainEntry().Match(body).Groups[1].Value);
        x = Math.Clamp(x, domain[0], domain[1]);
        if (body.Contains("/FunctionType 2", StringComparison.Ordinal))
        {
            double[] c0 = Numbers(C0().Match(body).Groups[1].Value);
            double[] c1 = Numbers(C1().Match(body).Groups[1].Value);
            return [.. c0.Select((value, i) => value + (x * (c1[i] - value)))];
        }

        Assert.Contains("/FunctionType 3", body);
        List<int> functions = WrittenObjects.ReferencesAfter(body, "Functions");
        double[] bounds = Numbers(BoundsEntry().Match(body).Groups[1].Value);
        double[] encode = Numbers(EncodeEntry().Match(body).Groups[1].Value);
        Assert.HasCount(functions.Count - 1, bounds);
        Assert.HasCount(functions.Count * 2, encode);

        // The sub-domain is the first whose upper bound lies above x; at a shared bound the later one wins.
        int index = 0;
        while (index < bounds.Length && bounds[index] <= x)
        {
            index++;
        }

        double low = index == 0 ? domain[0] : bounds[index - 1];
        double high = index == bounds.Length ? domain[1] : bounds[index];
        double e0 = encode[2 * index], e1 = encode[(2 * index) + 1];
        double encoded = high > low ? e0 + ((x - low) / (high - low) * (e1 - e0)) : e0;
        return Evaluate(functions[index], encoded);
    }

    /// <summary>Gets the numbers of an array text such as <c>0 1 2</c>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The numbers.</returns>
    public static double[] Numbers(string text)
    {
        return [.. text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static s => double.Parse(s, CultureInfo.InvariantCulture))];
    }

    private static int Find(WrittenObjects objects, PdfResourceScope resources, PdfResourceKind kind, string name)
    {
        foreach (int number in objects.Order)
        {
            if (resources.TryGetName(kind, number, out string? found) && found == name)
            {
                return number;
            }
        }

        Assert.Fail("No object is named " + name);
        return 0;
    }

    private static Shading ReadShading(WrittenObjects objects, int number)
    {
        string body = objects[number];
        Assert.Contains("/Extend[true true]", body);
        return new Shading(
            int.Parse(ShadingType().Match(body).Groups[1].Value, CultureInfo.InvariantCulture),
            ColorSpace().Match(body).Groups[1].Value,
            Numbers(CoordsEntry().Match(body).Groups[1].Value),
            Numbers(DomainEntry().Match(body).Groups[1].Value),
            int.Parse(FunctionReference().Match(body).Groups[1].Value, CultureInfo.InvariantCulture),
            body);
    }

    /// <summary>A shading dictionary as read: its type, color space, coordinates, domain and function, extended at both ends.</summary>
    internal sealed record Shading(int Type, string ColorSpace, double[] Coords, double[] Domain, int Function, string Body)
    {
        /// <summary>Gets the value of the shading at a point of its space, or null where it paints nothing.</summary>
        public double[]? ValueAt(ShadingFillReader reader, double x, double y)
        {
            double? s = Type == 2 ? Axial(x, y) : Radial(x, y);
            if (s is null)
            {
                return null;
            }

            double t = Domain[0] + (Math.Clamp(s.Value, 0.0, 1.0) * (Domain[1] - Domain[0]));
            return reader.Evaluate(Function, t);
        }

        private double? Axial(double x, double y)
        {
            double[] p = Coords;
            double dx = p[2] - p[0];
            double dy = p[3] - p[1];
            return (((x - p[0]) * dx) + ((y - p[1]) * dy)) / ((dx * dx) + (dy * dy));
        }

        // The largest s with r(s) >= 0 whose circle passes through the point: |p - c(s)|^2 = r(s)^2 is quadratic in s.
        private double? Radial(double x, double y)
        {
            double[] p = Coords;
            return LargestRoot(p[0], p[1], p[2], p[3], p[4], p[5], x, y);
        }
    }

    /// <summary>The largest s with r(s) &gt;= 0 whose circle passes through a point, for the circles (x0, y0, r0) at 0 and (x1, y1, r1) at 1.</summary>
    public static double? LargestRoot(double x0, double y0, double r0, double x1, double y1, double r1, double x, double y)
    {
        double dcx = x1 - x0, dcy = y1 - y0, dr = r1 - r0;
        double qx = x - x0, qy = y - y0;
        double qa = (dcx * dcx) + (dcy * dcy) - (dr * dr);
        double qb = -2 * ((qx * dcx) + (qy * dcy) + (r0 * dr));
        double qc = (qx * qx) + (qy * qy) - (r0 * r0);
        List<double> roots = [];
        double scale = (dcx * dcx) + (dcy * dcy) + (dr * dr);
        if (Math.Abs(qa) <= 1e-12 * scale)
        {
            if (qb != 0)
            {
                roots.Add(-qc / qb);
            }
        }
        else
        {
            double discriminant = (qb * qb) - (4 * qa * qc);
            if (discriminant >= 0)
            {
                roots.Add((-qb + Math.Sqrt(discriminant)) / (2 * qa));
                roots.Add((-qb - Math.Sqrt(discriminant)) / (2 * qa));
            }
        }

        double? best = null;
        foreach (double s in roots)
        {
            if (r0 + (s * dr) >= -1e-9 && (best is null || s > best))
            {
                best = s;
            }
        }

        return best;
    }

    [GeneratedRegex(@"^(\S+) (\S+) (\S+) (\S+) (\S+) (\S+) cm$", RegexOptions.Multiline)]
    private static partial Regex Cm();

    [GeneratedRegex(@"^/(\S+) sh$", RegexOptions.Multiline)]
    private static partial Regex ShOperator();

    [GeneratedRegex(@"^/(\S+) gs$", RegexOptions.Multiline)]
    private static partial Regex GsOperator();

    [GeneratedRegex(@"/ShadingType (\d)")]
    private static partial Regex ShadingType();

    [GeneratedRegex(@"/ColorSpace/(\w+)")]
    private static partial Regex ColorSpace();

    [GeneratedRegex(@"/Coords\[([^\]]*)\]")]
    private static partial Regex CoordsEntry();

    [GeneratedRegex(@"/Domain\[([^\]]*)\]")]
    private static partial Regex DomainEntry();

    [GeneratedRegex(@"/Function (\d+) 0 R")]
    private static partial Regex FunctionReference();

    [GeneratedRegex(@"/C0\[([^\]]*)\]")]
    private static partial Regex C0();

    [GeneratedRegex(@"/C1\[([^\]]*)\]")]
    private static partial Regex C1();

    [GeneratedRegex(@"/Bounds\[([^\]]*)\]")]
    private static partial Regex BoundsEntry();

    [GeneratedRegex(@"/Encode\[([^\]]*)\]")]
    private static partial Regex EncodeEntry();

    [GeneratedRegex(@"/BBox\[([^\]]*)\]")]
    private static partial Regex BBox();

    [GeneratedRegex(@"/Shading<</(\w+) (\d+) 0 R>>")]
    private static partial Regex GroupShading();
}
