// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// Shape guide formulas (ECMA-376 Part 1, 20.1.9.11; T09.17.04, TR-SHP-011, FR-SHP-101, FR-SHP-118 to FR-SHP-121, FR-SHP-139, FR-SHP-303): the public <see cref="GuideFormula.TryParse"/> and the evaluation of what it parsed.
/// </summary>
/// <remarks>
/// <para>
/// <b>Input.</b> The input is a list of guides, one to a line. A line is a formula alone (<c>*/ w 1 2</c>, which names the guide <c>g</c> and its position), or a name and a formula (<c>x1 */ w adj 100000</c>); a line that
/// starts with <c>@</c> is an adjust value (<c>@adj val 25000</c>, in the list <c>a:avLst</c> that sees the built-in guides only), any other line a guide of <c>a:gdLst</c> (which sees the built-ins, the adjust values and the guides
/// before it). A line that does not parse is rejected. The target puts the adjust values and the guides in custom geometry with one path that visits every guide (<c>moveTo</c> and <c>lnTo</c> at the guide's value on both axes),
/// which is also how a guide is observed.
/// </para>
/// <para>
/// <b>What is judged.</b> A formula that parses writes a canonical form that parses to an equal formula and is its own canonical form; the text it was read from is kept verbatim; a line that does not
/// parse makes <see cref="GuideFormula.Parse(string, string?)"/> throw <see cref="FormatException"/>. The geometry is evaluated at three sizes through <see cref="GeometryEvaluator"/> under the limits of the run, twice:
/// the values are the same both times, a guide whose formula refers to a name that is neither built in nor defined before it (itself, a later guide, an adjust value from an adjust value) evaluates to 0 where its name is unique,
/// PS0907 is reported if and only if there is such a guide (or the geometry has more formulas than <c>MaxGeometryGuides</c>, which makes it empty), a path with a value that is not finite is dropped with PS0910 and any
/// other path keeps exactly the values of the guides it names (FR-SHP-139).
/// </para>
/// </remarks>
internal sealed class GuideFormulaTarget : IFuzzTarget
{
    private const int MaxLines = 100_000;

    /// <inheritdoc />
    public string Name => "guide-formula";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "*/ -5400000 3cd4 +7",
        "val -1",
        "val 1099511627776",
        "+- w h adj1",
        "?: x1 x2 x3",
        "pin 0 adj 50000",
        "at2 w h",
        "@adj val 25000\nx1 */ ss adj 100000\ny1 +- vc 0 x1\nang at2 x1 y1\nsx cos x1 ang\nsy sin y1 ang",
        "@adj val 50000\nmax1 max w h\nx2 pin 0 adj max1\nq mod w h x2\nr sqrt q\ns tan r 5400000\nt cat2 r s q\nu sat2 r s q\nv ?: t u s\nz abs v",
        "g1 +- g2 0 0\ng2 +- g1 0 0\ng3 */ g3 1 nowhere\n@a1 val 5\n@a2 +- a1 0 0",
        "x */ 1099511627776 1099511627776 1\ny */ x x x\nz */ y y y\nw */ z z z",
        "a +/ 1 1 0\nb */ 5 5 0\nc sqrt -1\nd at2 0 0\ne mod 0 0 0\nf ?: 0 a b");

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "*/", "+-", "+/", "?:", "abs", "at2", "cat2", "cos", "max", "min", "mod", "pin", "sat2", "sin", "sqrt", "tan", "val", " ", "\n", "\r\n", "@", "w", "h", "wd2", "hd2", "ss", "ls", "hc", "vc", "l", "t", "r", "b", "cd4",
        "3cd4", "cd2", "adj", "adj1", "x1", "y1", "g1", "-", "+", "0", "1099511627776", "-1099511627776", "1099511627777", "2147483648", "21600000",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        string text = TextInput.Decode(input);
        List<GeometryGuide> adjustValues = [];
        List<GeometryGuide> guides = [];
        var digest = new StringBuilder();
        int lineNumber = 0;
        foreach (string rawLine in text.Split('\n').Take(MaxLines))
        {
            lineNumber++;
            string line = rawLine.EndsWith('\r') ? rawLine[..^1] : rawLine;
            bool isAdjust = line.StartsWith('@');
            string content = isAdjust ? line[1..] : line;
            if (!TryParseLine(content, lineNumber, isAdjust, out string name, out GuideFormula? formula))
            {
                continue;
            }

            JudgeFormula(formula);
            _ = digest.Append(isAdjust ? '@' : ' ').Append(name).Append(' ').Append(formula).Append('\n');
            (isAdjust ? adjustValues : guides).Add(new GeometryGuide(name, formula));
        }

        if (adjustValues.Count + guides.Count == 0)
        {
            return new FuzzRunResult(0, TextInput.SyntaxError);
        }

        CustomGeometry geometry = Build(adjustValues, guides, out string[] pathNames);
        bool anyInvalid = HasInvalidReference(adjustValues, guides, out HashSet<string> invalid);
        bool overLimit = adjustValues.Count + guides.Count > scope.Limits.MaxGeometryGuides;
        string[] names = [.. adjustValues.Select(static g => g.Name), .. guides.Select(static g => g.Name)];
        foreach (FuzzSize size in GeometryFuzz.Sizes)
        {
            FuzzEvaluation evaluation = GeometryFuzz.Evaluate(geometry, size, scope);
            string values = GeometryFuzz.Digest(evaluation, names);
            if (!string.Equals(values, GeometryFuzz.Digest(GeometryFuzz.Evaluate(geometry, size, scope), names), StringComparison.Ordinal))
            {
                throw new GuideInvariantException(ZipFuzz.Invariant($"Evaluating the same guides twice at {size.Width} x {size.Height} gives different values. The first evaluation:\n{values}"));
            }

            JudgeEvaluation(evaluation, adjustValues, guides, pathNames, anyInvalid, invalid, overLimit);
            _ = digest.Append(values).Append('\n');
        }

        return new FuzzRunResult(adjustValues.Count + guides.Count, TextInput.Ok, ZipFuzz.HashOf(digest.ToString()));
    }

    // A line is a formula, or a name and a formula; a formula alone gets the name of its position, which no guide of a seed or a built-in guide has.
    private static bool TryParseLine(string content, int lineNumber, bool isAdjust, out string name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out GuideFormula? formula)
    {
        if (GuideFormula.TryParse(content, out formula))
        {
            name = string.Create(CultureInfo.InvariantCulture, $"{(isAdjust ? "av" : "gd")}{lineNumber}");
            return true;
        }

        int space = content.IndexOf(' ', StringComparison.Ordinal);
        if (space > 0 && GuideFormula.TryParse(content[(space + 1)..], out formula))
        {
            name = content[..space];
            return true;
        }

        name = string.Empty;
        JudgeRejected(content);
        return false;
    }

    // What the parser promises of a formula it accepted.
    private static void JudgeFormula(GuideFormula formula)
    {
        string canonical = formula.ToString();
        if (!GuideFormula.TryParse(canonical, out GuideFormula? again) || !formula.Equals(again) || !string.Equals(canonical, again.ToString(), StringComparison.Ordinal))
        {
            throw new GuideInvariantException(ZipFuzz.Invariant($"The canonical form '{ShapeTreeFuzz.Escape(canonical)}' of a formula does not parse to the same formula."));
        }

        string? original = formula.OriginalText;
        if (original is null || !GuideFormula.TryParse(original, out GuideFormula? reparsed) || !formula.Equals(reparsed) || !string.Equals(formula.Text, original, StringComparison.Ordinal))
        {
            throw new GuideInvariantException(ZipFuzz.Invariant($"A parsed formula does not keep the text it was parsed from: '{ShapeTreeFuzz.Escape(canonical)}'."));
        }
    }

    // The two forms of the parser's answer agree: Parse throws FormatException where TryParse says no.
    private static void JudgeRejected(string content)
    {
        try
        {
            _ = GuideFormula.Parse(content, "g");
        }
        catch (FormatException)
        {
            return;
        }

        throw new GuideInvariantException(ZipFuzz.Invariant($"GuideFormula.Parse accepts '{ShapeTreeFuzz.Escape(content)}', which TryParse rejects."));
    }

    // The geometry: the adjust values and the guides, and one path that goes through every guide whose name a path can refer to.
    private static CustomGeometry Build(List<GeometryGuide> adjustValues, List<GeometryGuide> guides, out string[] pathNames)
    {
        List<string> names = [];
        List<PathCommand> commands = [];
        foreach (GeometryGuide guide in adjustValues.Concat(guides))
        {
            if (!GeometryValue.TryParseOperand(guide.Name, out GeometryValue value, out _) || value.GuideName is null)
            {
                continue;
            }

            GeometryPoint point = new(value, value);
            commands.Add(names.Count == 0 ? new MoveToCommand(point) : new LineToCommand(point));
            names.Add(guide.Name);
        }

        pathNames = [.. names];
        return new CustomGeometry([.. adjustValues], [.. guides], [], [], null, commands.Count == 0 ? [] : [new GeometryPath(0, 0, PathFillMode.Normal, true, true, commands)]);
    }

    // Finds the formulas that name a guide that is not in their scope: the built-in guides, and for a guide of gdLst the adjust values and the guides before it (FR-SHP-118, FR-SHP-120). Returns the
    // names of the invalid guides that no other definition shares.
    private static bool HasInvalidReference(List<GeometryGuide> adjustValues, List<GeometryGuide> guides, out HashSet<string> invalidUnique)
    {
        invalidUnique = new HashSet<string>(StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (GeometryGuide guide in adjustValues.Concat(guides))
        {
            counts[guide.Name] = counts.GetValueOrDefault(guide.Name) + 1;
        }

        var adjustNames = new HashSet<string>(adjustValues.Select(static g => g.Name), StringComparer.Ordinal);
        var earlier = new HashSet<string>(StringComparer.Ordinal);
        bool any = false;
        foreach (GeometryGuide guide in adjustValues)
        {
            if (!ReferencesOnlyKnown(guide.Formula, name => BuiltInGuides.TryFind(name, out _)))
            {
                any = true;
                if (counts[guide.Name] == 1)
                {
                    _ = invalidUnique.Add(guide.Name);
                }
            }
        }

        foreach (GeometryGuide guide in guides)
        {
            if (!ReferencesOnlyKnown(guide.Formula, name => BuiltInGuides.TryFind(name, out _) || adjustNames.Contains(name) || earlier.Contains(name)))
            {
                any = true;
                if (counts[guide.Name] == 1)
                {
                    _ = invalidUnique.Add(guide.Name);
                }
            }

            _ = earlier.Add(guide.Name);
        }

        return any;
    }

    private static bool ReferencesOnlyKnown(GuideFormula formula, Func<string, bool> isKnown)
    {
        int count = formula.OperandCount;
        for (int i = 0; i < count; i++)
        {
            GeometryValue operand = i == 0 ? formula.A : i == 1 ? formula.B.GetValueOrDefault() : formula.C.GetValueOrDefault();
            if (operand.GuideName is { } name && !isKnown(name))
            {
                return false;
            }
        }

        return true;
    }

    // What an evaluation promises (see the remarks of the type).
    private static void JudgeEvaluation(FuzzEvaluation evaluation, List<GeometryGuide> adjustValues, List<GeometryGuide> guides, string[] pathNames, bool anyInvalid, HashSet<string> invalid, bool overLimit)
    {
        EvaluatedGeometry geometry = evaluation.Geometry;
        string where = ZipFuzz.Invariant($"at {evaluation.Width} x {evaluation.Height}");
        if (overLimit)
        {
            if (geometry.Paths.Count != 0 || !evaluation.Raised(GeometryFuzz.InvalidGeometry))
            {
                throw new GuideInvariantException($"Geometry with more formulas than the limit does not evaluate to empty geometry with PS0907 {where} (FR-SHP-303).");
            }

            return;
        }

        if (evaluation.Raised(GeometryFuzz.InvalidGeometry) != anyInvalid)
        {
            throw new GuideInvariantException(ZipFuzz.Invariant($"PS0907 is {(anyInvalid ? "not reported" : "reported")} {where}, though {(anyInvalid ? "a guide refers" : "no guide refers")} to a name out of scope (FR-SHP-120)."));
        }

        foreach (string name in invalid)
        {
            if (geometry.GetGuide(name) != 0.0)
            {
                throw new GuideInvariantException(ZipFuzz.Invariant($"The guide '{ShapeTreeFuzz.Escape(name)}' refers to a name out of scope and evaluates to {geometry.GetGuide(name)}, not 0 {where} (FR-SHP-120)."));
            }
        }

        if (pathNames.Length == 0)
        {
            return;
        }

        bool finite = true;
        foreach (string name in pathNames)
        {
            finite &= double.IsFinite(geometry.GetGuide(name));
        }

        if (!GeometryFuzz.PathsAreFinite(geometry) || evaluation.Raised(GeometryFuzz.NonFinite) == finite)
        {
            throw new GuideInvariantException(ZipFuzz.Invariant($"A path through guides that are {(finite ? "all" : "not all")} finite is {(finite ? "reported as dropped" : "not reported as dropped")} {where} (FR-SHP-139)."));
        }

        if (finite)
        {
            if (geometry.Paths.Count != 1 || geometry.Paths[0].Segments.Count != pathNames.Length)
            {
                throw new GuideInvariantException($"The path through the guides has the wrong number of segments {where}.");
            }

            for (int i = 0; i < pathNames.Length; i++)
            {
                EvaluatedSegment segment = geometry.Paths[0].Segments[i];
                double expected = geometry.GetGuide(pathNames[i]);
                if (segment.X1 != expected || segment.Y1 != expected)
                {
                    throw new GuideInvariantException(ZipFuzz.Invariant($"Segment {i} of the path is at ({segment.X1}, {segment.Y1}), not at the value {expected} of the guide '{ShapeTreeFuzz.Escape(pathNames[i])}' {where} (FR-SHP-119)."));
                }
            }
        }
        else if (geometry.Paths.Count != 0)
        {
            throw new GuideInvariantException($"A path through a guide that is not finite was not dropped {where} (FR-SHP-139).");
        }
    }

    private sealed class GuideInvariantException : InvalidOperationException
    {
        public GuideInvariantException(string message)
            : base(message)
        {
        }
    }
}
