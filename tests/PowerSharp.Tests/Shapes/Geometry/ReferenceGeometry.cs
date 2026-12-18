// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// A second, plain implementation of the evaluation of ECMA-376 Part 1 section 20.1.9 for the tests of the geometry evaluator: it
/// reads a definition from the attachment XML (<c>presetShapeDefinitions.xml</c> or <c>presetTextWarpDefinitions.xml</c>) by name
/// and computes the guides, sites, handles, text rectangle and the straight and Bézier segments of the paths with dictionaries,
/// <see cref="Math"/> and the formulas of spec 09 section 6.5, so that the compiled tables and the slot wiring of the evaluator are
/// checked against the source definitions. <c>arcTo</c> is not evaluated (<see cref="ArcCommands"/> counts it).
/// </summary>
internal sealed class ReferenceGeometry
{
    private const double PiOverUnit = Math.PI / 10_800_000.0;

    private static readonly Dictionary<string, Dictionary<string, XElement>> s_files = [];

    private readonly XElement _definition;

    private ReferenceGeometry(XElement definition)
    {
        _definition = definition;
    }

    /// <summary>Gets the path of the attachment with the preset shapes.</summary>
    internal const string Shapes = "presetShapeDefinitions.xml";

    /// <summary>Gets the path of the attachment with the preset text warps.</summary>
    internal const string Warps = "presetTextWarpDefinitions.xml";

    /// <summary>
    /// Finds a definition by its token, for example <c>roundRect</c> or <c>textArchUp</c>; <see langword="null"/> for the tokens the
    /// attachment does not define (<c>upArrow</c> and <c>textNoShape</c>, which tools/GeometryGen supplies).
    /// </summary>
    internal static ReferenceGeometry? Find(string file, string token)
    {
        lock (s_files)
        {
            if (!s_files.TryGetValue(file, out Dictionary<string, XElement>? definitions))
            {
                var document = XDocument.Load(RepositoryFiles.Path("eng/ecma376/part1-5th-2016/" + file));
                definitions = new Dictionary<string, XElement>(StringComparer.Ordinal);
                foreach (XElement element in document.Root!.Elements())
                {
                    // The attachment lists upDownArrow twice, identically; the first one is kept.
                    definitions.TryAdd(element.Name.LocalName, element);
                }
                s_files[file] = definitions;
            }

            return definitions.TryGetValue(token, out XElement? definition) ? new ReferenceGeometry(definition) : null;
        }
    }

    /// <summary>Takes a definition given as XML: an <c>a:custGeom</c>, which has the same children as a definition of the attachment.</summary>
    internal static ReferenceGeometry Of(XElement definition)
    {
        return new ReferenceGeometry(definition);
    }

    /// <summary>Evaluates the definition for a size, with declared adjust values that override the defaults by name.</summary>
    internal Evaluation Evaluate(double width, double height, IReadOnlyDictionary<string, double>? declared = null)
    {
        var values = new Dictionary<string, double>(StringComparer.Ordinal);
        Seed(values, width, height);
        var adjustNames = new List<string>();
        var defined = new List<string>();
        foreach (XElement gd in Children(Child(_definition, "avLst"), "gd"))
        {
            string name = (string)gd.Attribute("name")!;
            adjustNames.Add(name);
            defined.Add(name);
            double value = declared is not null && declared.TryGetValue(name, out double given)
                ? given
                : Formula((string)gd.Attribute("fmla")!, values);
            values[name] = value;
        }

        foreach (XElement gd in Children(Child(_definition, "gdLst"), "gd"))
        {
            defined.Add((string)gd.Attribute("name")!);
            values[(string)gd.Attribute("name")!] = Formula((string)gd.Attribute("fmla")!, values);
        }

        var evaluation = new Evaluation(values, adjustNames, defined);
        foreach (XElement cxn in Children(Child(_definition, "cxnLst"), "cxn"))
        {
            XElement pos = Child(cxn, "pos")!;
            double angle = Value((string)cxn.Attribute("ang")!, values);
            evaluation.Sites.Add((Value((string)pos.Attribute("x")!, values), Value((string)pos.Attribute("y")!, values), ToRadians(angle)));
        }

        foreach (XElement handle in Children(Child(_definition, "ahLst"), null))
        {
            bool polar = handle.Name.LocalName == "ahPolar";
            XElement pos = Child(handle, "pos")!;
            evaluation.Handles.Add(new ReferenceHandle(
                polar,
                Value((string)pos.Attribute("x")!, values),
                Value((string)pos.Attribute("y")!, values),
                Bind(handle, polar ? "R" : "X", values),
                Bind(handle, polar ? "Ang" : "Y", values)));
        }

        XElement? rect = Child(_definition, "rect");
        (double l, double t, double r, double b) = rect is null
            ? (0.0, 0.0, width, height)
            : (Value((string)rect.Attribute("l")!, values), Value((string)rect.Attribute("t")!, values), Value((string)rect.Attribute("r")!, values), Value((string)rect.Attribute("b")!, values));
        evaluation.TextRect = (Math.Min(l, r), Math.Min(t, b), Math.Max(l, r), Math.Max(t, b));

        foreach (XElement path in Children(Child(_definition, "pathLst"), "path"))
        {
            evaluation.Paths.Add(EvaluatePath(path, values, width, height, evaluation));
        }

        return evaluation;
    }

    internal sealed class Evaluation
    {
        internal Evaluation(Dictionary<string, double> values, List<string> adjustNames, List<string> defined)
        {
            Values = values;
            AdjustNames = adjustNames;
            Defined = defined;
        }

        /// <summary>Gets the names the definition defines (adjust values and guides), in order.</summary>
        internal List<string> Defined { get; }

        internal Dictionary<string, double> Values { get; }

        internal List<string> AdjustNames { get; }

        internal List<(double X, double Y, double Direction)> Sites { get; } = [];

        internal List<ReferenceHandle> Handles { get; } = [];

        internal (double Left, double Top, double Right, double Bottom) TextRect { get; set; }

        internal List<ReferencePath> Paths { get; } = [];

        internal int ArcCommands { get; set; }
    }

    internal sealed record ReferenceHandle(bool Polar, double X, double Y, ReferenceBinding First, ReferenceBinding Second);

    internal readonly record struct ReferenceBinding(string? Guide, double? Minimum, double? Maximum);

    /// <summary>A path: its commands as (kind, coordinates), with <c>arcTo</c> as kind "arc" and no coordinates.</summary>
    internal sealed record ReferencePath(bool HasArc, List<(string Kind, double[] Points)> Commands);

    private static ReferenceBinding Bind(XElement handle, string axis, Dictionary<string, double> values)
    {
        string? guide = (string?)handle.Attribute("gdRef" + axis);
        string? min = (string?)handle.Attribute("min" + axis);
        string? max = (string?)handle.Attribute("max" + axis);
        return new ReferenceBinding(guide, min is null ? null : Value(min, values), max is null ? null : Value(max, values));
    }

    private static ReferencePath EvaluatePath(XElement path, Dictionary<string, double> values, double width, double height, Evaluation evaluation)
    {
        double w = (double?)path.Attribute("w") ?? 0.0;
        double h = (double?)path.Attribute("h") ?? 0.0;
        double sx = w > 0 ? width / w : 1.0;
        double sy = h > 0 ? height / h : 1.0;
        var commands = new List<(string, double[])>();
        bool hasArc = false;
        foreach (XElement command in path.Elements())
        {
            string kind = command.Name.LocalName;
            if (kind == "arcTo")
            {
                hasArc = true;
                evaluation.ArcCommands++;
                commands.Add(("arc", []));
                continue;
            }

            double[] points = [.. command.Elements().Where(static e => e.Name.LocalName == "pt").SelectMany(e => new[]
            {
                Value((string)e.Attribute("x")!, values) * sx,
                Value((string)e.Attribute("y")!, values) * sy,
            })];
            commands.Add((kind, points));
        }

        return new ReferencePath(hasArc, commands);
    }

    private static XElement? Child(XElement? parent, string name)
    {
        return parent?.Elements().FirstOrDefault(e => e.Name.LocalName == name);
    }

    private static IEnumerable<XElement> Children(XElement? parent, string? name)
    {
        return parent is null ? [] : parent.Elements().Where(e => name is null || e.Name.LocalName == name);
    }

    private static double ToRadians(double units)
    {
        double turn = units % 21_600_000.0;
        if (turn < 0)
        {
            turn += 21_600_000.0;
        }

        return turn * PiOverUnit;
    }

    private static double Value(string text, Dictionary<string, double> values)
    {
        return long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long literal) ? literal : values[text];
    }

    private static double Formula(string formula, Dictionary<string, double> values)
    {
        string[] parts = formula.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        double x = parts.Length > 1 ? Value(parts[1], values) : 0.0;
        double y = parts.Length > 2 ? Value(parts[2], values) : 0.0;
        double z = parts.Length > 3 ? Value(parts[3], values) : 0.0;
        switch (parts[0])
        {
            case "*/": return z == 0 ? 0 : x * y / z;
            case "+-": return x + y - z;
            case "+/": return z == 0 ? 0 : (x + y) / z;
            case "?:": return x > 0 ? y : z;
            case "abs": return Math.Abs(x);
            case "at2": return x == 0 && y == 0 ? 0 : Math.Atan2(y, x) * 10_800_000.0 / Math.PI;
            case "cat2": return y == 0 && z == 0 ? x : x * Math.Cos(Math.Atan2(z, y));
            case "cos": return x * Math.Cos(y * Math.PI / 10_800_000.0);
            case "max": return Math.Max(x, y);
            case "min": return Math.Min(x, y);
            case "mod": return Math.Sqrt((x * x) + (y * y) + (z * z));
            case "pin": return y < x ? x : (y > z ? z : y);
            case "sat2": return y == 0 && z == 0 ? 0 : x * Math.Sin(Math.Atan2(z, y));
            case "sin": return x * Math.Sin(y * Math.PI / 10_800_000.0);
            case "sqrt": return x < 0 ? 0 : Math.Sqrt(x);
            case "tan":
                {
                    // At every odd quarter turn tan is infinite (0 by section 6.5); a double near it is not, so it is decided from the units.
                    double v = y % 5_400_000.0 == 0 ? 0 : x * Math.Tan(y * Math.PI / 10_800_000.0);
                    return double.IsFinite(v) ? v : 0;
                }

            case "val": return x;
            default: throw new InvalidOperationException("Unknown operator " + parts[0]);
        }
    }

    // The built-in guides of spec 09 section 6.6, with wd12 and hd10 the attachment uses.
    private static void Seed(Dictionary<string, double> v, double w, double h)
    {
        double ss = Math.Min(w, h);
        v["l"] = 0;
        v["t"] = 0;
        v["r"] = w;
        v["b"] = h;
        v["w"] = w;
        v["h"] = h;
        v["hc"] = w / 2;
        v["vc"] = h / 2;
        v["ls"] = Math.Max(w, h);
        v["ss"] = ss;
        foreach (int n in new[] { 2, 3, 4, 5, 6, 8, 10, 12, 32 })
        {
            v["wd" + n.ToString(CultureInfo.InvariantCulture)] = w / n;
        }

        foreach (int n in new[] { 2, 3, 4, 5, 6, 8, 10 })
        {
            v["hd" + n.ToString(CultureInfo.InvariantCulture)] = h / n;
        }

        foreach (int n in new[] { 2, 4, 6, 8, 16, 32 })
        {
            v["ssd" + n.ToString(CultureInfo.InvariantCulture)] = ss / n;
        }

        v["cd2"] = 10_800_000;
        v["cd3"] = 10_800_000; // an erratum of the attachment: the third site of curvedLeftArrow has the angle cd3, read as cd2
        v["cd4"] = 5_400_000;
        v["cd8"] = 2_700_000;
        v["3cd4"] = 16_200_000;
        v["3cd8"] = 8_100_000;
        v["5cd8"] = 13_500_000;
        v["7cd8"] = 18_900_000;
    }
}
