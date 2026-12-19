// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// SVG path data of the custom geometry import (spec 09, FR-SHP-165, FR-SHP-306, TR-SHP-011): <see cref="SvgPathParser"/>, whose
/// <c>TryParse</c> rejects bad data and data over the limits of 1 MiB and 100,000 commands through its result, and the conversion of data it accepts to\n/// custom geometry (<see cref="SvgToCustomGeometry"/>: arcs to cubics, scaling from a view box), with and without a view box, which refuses a coordinate beyond\n/// the geometry with an <see cref="SvgPathException"/>.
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

    private static readonly SvgImportOptions s_stretched = new()
    {
        ViewBox = new SvgViewBox(-50, -50, 100, 100),
        Width = Length.FromPoints(288),
        Height = Length.FromPoints(144),
    };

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

        try
        {
            AppendGeometryDigest(digest, SvgToCustomGeometry.Convert(path, SvgImportOptions.Default, text, null));
            AppendGeometryDigest(digest, SvgToCustomGeometry.Convert(path, s_stretched, text, null));
        }
        catch (SvgPathException exception)
        {
            // A coordinate beyond what the geometry holds after scaling, or an arc that overflows: refused with its offset.
            return new FuzzRunResult(path.Commands.Count, string.Concat("out-of-range@", Engine.Bucket(exception.Offset).ToString(CultureInfo.InvariantCulture)));
        }

        return new FuzzRunResult(path.Commands.Count, TextInput.Ok, digest.ToString());
    }

    // The path size and a hash of every literal of the commands, so that two runs that differ in any coordinate differ in the digest.
    private static void AppendGeometryDigest(StringBuilder digest, CustomGeometry geometry)
    {
        long hash = 17;
        int commands = 0;
        foreach (GeometryPath geometryPath in geometry.Paths)
        {
            hash = unchecked((hash * 31) + geometryPath.Width);
            hash = unchecked((hash * 31) + geometryPath.Height);
            foreach (PathCommand command in geometryPath.Commands)
            {
                commands++;
                hash = unchecked((hash * 31) + command.GetType().Name.Length);
                foreach (GeometryPoint point in PointsOf(command))
                {
                    hash = unchecked((hash * 31) + point.X.Literal);
                    hash = unchecked((hash * 31) + point.Y.Literal);
                }
            }
        }

        digest.Append(CultureInfo.InvariantCulture, $"|{commands}:{hash}");
    }

    private static IEnumerable<GeometryPoint> PointsOf(PathCommand command)
    {
        return command switch
        {
            MoveToCommand move => [move.Point],
            LineToCommand line => [line.Point],
            QuadraticBezierToCommand quad => [quad.Control, quad.End],
            CubicBezierToCommand cubic => [cubic.Control1, cubic.Control2, cubic.End],
            _ => [],
        };
    }
}
