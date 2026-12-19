// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// SVG path data of the custom geometry import (spec 09, FR-SHP-165, FR-SHP-306, TR-SHP-011): <see cref="SvgPathParser"/>, whose
/// <c>TryParse</c> rejects bad data and data over the limits of 1 MiB and 100,000 commands through its result.
/// </summary>
internal sealed class SvgPathTarget : IFuzzTarget
{
    public string Name => "svg-path";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "M10 10 L20 20 z",
        "M 10,10 h 5 v 5 H 0 V 0 Z",
        "m0 0 c1 2 3 4 5 6 s1 2 3 4 q1 1 2 2 t3 3",
        "M0 0a1,1 0 01.5.5",
        "M1e3-2.5.5.5 1 2 3 4",
        "M 0 0 L",
        "L 1 2",
        "M 1 2 3",
        "M0 0 L 1,,2",
        "M 0 0 A 5 5 0 2 1 1 1");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "M", "m", "L", "l", "H", "h", "V", "v", "C", "c", "S", "s", "Q", "q", "T", "t", "A", "a", "Z", "z", " ", ",", "-", "+", ".", "e", "E", "0",
        "1", "01", "1e3", "-1.5", ".5", "1e", "1e999",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        string text = TextInput.Decode(input);
        if (!SvgPathParser.TryParse(text, out SvgPath? path, out SvgPathError error))
        {
            return new FuzzRunResult(0, error.IsLimitExceeded ? TextInput.LimitExceeded : TextInput.SyntaxErrorAt(error.Offset));
        }

        var digest = new StringBuilder();
        foreach (SvgPathCommand command in path.Commands)
        {
            digest.Append(CultureInfo.InvariantCulture, $"{command.Kind}@{command.Offset}:{command.X1:R},{command.Y1:R},{command.X2:R},{command.Y2:R},{command.X:R},{command.Y:R},{command.LargeArc},{command.Sweep};");
        }

        return new FuzzRunResult(path.Commands.Count, TextInput.Ok, digest.ToString());
    }
}
