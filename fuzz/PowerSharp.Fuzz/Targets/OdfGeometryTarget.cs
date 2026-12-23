// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Geometry;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The enhanced geometry of ODF (spec 23 sections 6.4 and 6.5): <see cref="EnhancedPathParser"/>, <see cref="OdfFormulaParser"/> and the guides made from what they read.
/// </summary>
/// <remarks>
/// The first line of the input is a <c>draw:enhanced-path</c>, every other line an equation, named <c>f0</c>, <c>f1</c> and so on. A formula that is accepted has a finite value, and so has every
/// parameter of the path as a guide of the model.
/// </remarks>
internal sealed class OdfGeometryTarget : IFuzzTarget
{
    private const int MaxLines = 200;
    private const int MaxValues = 200;

    public string Name => "odf-geometry";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "M 0 ?f0 L ?f1 ?f0 ?f1 0 21600 10800 ?f1 21600 ?f1 ?f2 0 ?f2 Z N\n$1\n$0\n21600-$1\n21600-$0\n?f3*?f0/10800\n?f1+?f4",
        "U 10800 10800 10800 10800 0 360 Z B ?f0 ?f0 ?f1 ?f1 10800 ?f0 0 10800 Z N\n$0\n21600-$0",
        "M ?f0 0 X 0 ?f1 L 0 ?f2 Y ?f0 21600 C 0 0 1 1 2 2 Q 1 1 2 2 F S N\n$0*sin(45*(pi/180))\nif(hasstroke,?f0,-1)\nmax(min(right,?f1),sqrt(abs(atan2(1,2))))",
        "M left top L right bottom xstretch logwidth Z N\n?f1\n?f0\n1/0\ntan(pi/2)");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "M ", "L ", "C ", "Q ", "X ", "Y ", "T ", "U ", "A ", "B ", "W ", "V ", "Z", "N", "F", "S", "?f0", "?f1", "$0", "$1", "$2147483648", "\n", "(", ")", ",", "+", "-", "*", "/",
        "sin(", "cos(", "tan(", "atan(", "atan2(", "sqrt(", "abs(", "min(", "max(", "if(", "pi", "left", "right", "width", "logheight", "hasfill", "1e308", "1099511627777", ".5",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        string[] lines = [.. TextInput.Decode(input).Split('\n').Take(MaxLines)];
        EnhancedPath path = EnhancedPathParser.Parse(lines[0], new OdpLimits(), scope.Diagnostics);
        var equations = new List<(string Name, string? Formula)>();
        int read = 0;
        for (int i = 1; i < lines.Length; i++)
        {
            equations.Add(("f" + (i - 1).ToString(CultureInfo.InvariantCulture), lines[i]));
            read += OdfFormulaParser.TryParse(lines[i], out _) ? 1 : 0;
        }

        var space = new OdfGeometrySpace(new OdfViewBox(0, 0, 21600, 21600), Length.FromCentimeters(5), Length.FromCentimeters(3), 10800, 10800, true, false);
        var formulas = new OdfFormulaToGuides([5400, 10800.5], equations, space, scope.Diagnostics, null);
        var digest = new StringBuilder();
        foreach (EnhancedPathCommand command in path.Commands)
        {
            _ = digest.Append(command.Command);
        }

        foreach (OdfExpression parameter in path.Parameters.Take(MaxValues))
        {
            double value = formulas.Evaluate(parameter);
            if (!double.IsFinite(value))
            {
                throw new InvalidOperationException("A parameter of the path has no finite value.");
            }

            _ = digest.Append(' ').Append(value.ToString("R", CultureInfo.InvariantCulture)).Append(formulas.ToValue(parameter));
        }

        foreach (GeometryGuide guide in formulas.Guides)
        {
            _ = digest.Append(guide.Name).Append(guide.Formula);
        }

        return new FuzzRunResult(path.Commands.Count + read, path.IsComplete ? TextInput.Ok : TextInput.SyntaxError, ZipFuzz.HashOf(digest.ToString()));
    }
}
