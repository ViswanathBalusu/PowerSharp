// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp.Shapes.Geometry;

// Validation of custom geometry (spec 09 FR-SHP-162): the checks the builder and the editing methods run before they hand out a
// value. Reading a file does not validate; it models what the file holds and reports problems when it evaluates (PS0907).
public sealed partial record CustomGeometry
{
    // ST_PositiveCoordinate: the largest extent of a path coordinate space (spec 09 section 2).
    private const long MaxPathExtent = 27_273_042_316_900;

    /// <summary>
    /// Checks that the geometry can be written and drawn (FR-SHP-162): a path has no missing command, a command that draws has a
    /// current point (the path starts with <c>moveTo</c>), a path size is not negative, no literal is beyond what the file format
    /// holds (<see cref="GeometryValue.MaxLiteralMagnitude"/>, 27,273,042,316,900 for a path size), a name is a valid
    /// guide name and a path fill mode is a member of <see cref="PathFillMode"/>. Guide references are not resolved here; the
    /// evaluator reports an unknown guide (PS0907).
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The geometry is not valid; the message names the first problem found, with the zero-based path and command index for a
    /// path problem (<c>Path 1, command 3 (lnTo): ...</c>).
    /// </exception>
    public void Validate()
    {
        string? problem = FindProblem();
        if (problem is not null)
        {
            throw new ArgumentException(problem);
        }
    }

    /// <summary>Checks the geometry as <see cref="Validate"/> does, without throwing.</summary>
    /// <param name="problem">The first problem found, or <see langword="null"/> when the geometry is valid.</param>
    /// <returns><see langword="true"/> when the geometry is valid.</returns>
    public bool TryValidate([NotNullWhen(false)] out string? problem)
    {
        problem = FindProblem();
        return problem is null;
    }

    /// <summary>Finds the first problem of the geometry.</summary>
    /// <returns>The message, or <see langword="null"/> when the geometry is valid.</returns>
    internal string? FindProblem()
    {
        string? problem = FindGuideListProblem(_adjustValues, "Adjust value") ?? FindGuideListProblem(_guides, "Guide");
        for (int i = 0; problem is null && i < _handles.Count; i++)
        {
            problem = FindHandleProblem(_handles[i], i);
        }

        for (int i = 0; problem is null && i < _connectionSites.Count; i++)
        {
            ConnectionSite site = _connectionSites[i];
            string where = string.Create(CultureInfo.InvariantCulture, $"Connection site {i}");
            problem = FindValueProblem(site.Angle, where + " angle") ?? FindPointProblem(site.Position, where + " position");
        }

        if (problem is null && TextRect is { } rect)
        {
            problem = FindValueProblem(rect.Left, "Text rectangle left")
                ?? FindValueProblem(rect.Top, "Text rectangle top")
                ?? FindValueProblem(rect.Right, "Text rectangle right")
                ?? FindValueProblem(rect.Bottom, "Text rectangle bottom");
        }

        for (int i = 0; problem is null && i < _paths.Count; i++)
        {
            problem = FindPathProblem(_paths[i], i);
        }

        return problem;
    }

    /// <summary>Finds the first problem of one path.</summary>
    /// <param name="path">The path, or <see langword="null"/> for a missing one.</param>
    /// <param name="index">The zero-based index of the path in the geometry.</param>
    /// <returns>The message, naming the path and the command, or <see langword="null"/> when the path is valid.</returns>
    internal static string? FindPathProblem(GeometryPath? path, int index)
    {
        if (path is null)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Path {index} is missing.");
        }

        if (path.Width < 0 || path.Height < 0)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"Path {index} has a negative extent (width {path.Width}, height {path.Height}); a path size is zero or more.");
        }

        if (path.Width > MaxPathExtent || path.Height > MaxPathExtent)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"Path {index} has an extent beyond {MaxPathExtent} (width {path.Width}, height {path.Height}).");
        }

        if ((uint)path.Fill > (uint)PathFillMode.DarkenLess)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Path {index} has a fill mode that is not a member of PathFillMode ({(int)path.Fill}).");
        }

        bool hasCurrentPoint = false;
        for (int i = 0; i < path.Commands.Count; i++)
        {
            string? problem = FindCommandProblem(path.Commands[i], index, i, ref hasCurrentPoint);
            if (problem is not null)
            {
                return problem;
            }
        }

        return null;
    }

    private static string? FindCommandProblem(PathCommand? command, int pathIndex, int index, ref bool hasCurrentPoint)
    {
        if (command is null)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Path {pathIndex}, command {index}: the command is missing.");
        }

        string name = CommandName(command);
        string where = string.Create(CultureInfo.InvariantCulture, $"Path {pathIndex}, command {index} ({name})");
        if (command is not MoveToCommand && !hasCurrentPoint)
        {
            return command is CloseCommand
                ? where + ": there is no open figure to close; a path starts with moveTo."
                : where + ": the command has no start point because no moveTo precedes it; a path starts with moveTo.";
        }

        string? problem = command switch
        {
            MoveToCommand move => FindPointProblem(move.Point, where + " point"),
            LineToCommand line => FindPointProblem(line.Point, where + " point"),
            ArcToCommand arc => FindValueProblem(arc.WidthRadius, where + " wR")
                ?? FindValueProblem(arc.HeightRadius, where + " hR")
                ?? FindValueProblem(arc.StartAngle, where + " stAng")
                ?? FindValueProblem(arc.SwingAngle, where + " swAng"),
            QuadraticBezierToCommand quad => FindPointProblem(quad.Control, where + " control point")
                ?? FindPointProblem(quad.End, where + " end point"),
            CubicBezierToCommand cubic => FindPointProblem(cubic.Control1, where + " first control point")
                ?? FindPointProblem(cubic.Control2, where + " second control point")
                ?? FindPointProblem(cubic.End, where + " end point"),
            _ => null,
        };

        if (command is MoveToCommand)
        {
            hasCurrentPoint = true;
        }

        return problem;
    }

    private static string CommandName(PathCommand command)
    {
        return command switch
        {
            MoveToCommand => "moveTo",
            LineToCommand => "lnTo",
            ArcToCommand => "arcTo",
            QuadraticBezierToCommand => "quadBezTo",
            CubicBezierToCommand => "cubicBezTo",
            _ => "close",
        };
    }

    private static string? FindGuideListProblem(ReadOnlyCollection<GeometryGuide> guides, string kind)
    {
        for (int i = 0; i < guides.Count; i++)
        {
            string? problem = FindGuideProblem(guides[i], kind, i);
            if (problem is not null)
            {
                return problem;
            }
        }

        return null;
    }

    /// <summary>Finds the first problem of one guide or adjust value.</summary>
    /// <param name="guide">The guide.</param>
    /// <param name="kind">What the guide is called in a message ("Guide" or "Adjust value").</param>
    /// <param name="index">The zero-based index of the guide in its list.</param>
    /// <returns>The message, or <see langword="null"/> when the guide is valid.</returns>
    internal static string? FindGuideProblem(GeometryGuide guide, string kind, int index)
    {
        string where = string.Create(CultureInfo.InvariantCulture, $"{kind} {index} ('{Clip(guide.Name)}')");
        string? problem = FindNameProblem(guide.Name, where + " name");
        if (problem is not null)
        {
            return problem;
        }

        GuideFormula formula = guide.Formula;
        return FindValueProblem(formula.A, where + " operand 1")
            ?? (formula.B is { } b ? FindValueProblem(b, where + " operand 2") : null)
            ?? (formula.C is { } c ? FindValueProblem(c, where + " operand 3") : null);
    }

    private static string? FindHandleProblem(AdjustHandle? handle, int index)
    {
        string where = string.Create(CultureInfo.InvariantCulture, $"Handle {index}");
        switch (handle)
        {
            case null:
                return where + " is missing.";
            case XYHandle xy:
                return FindPointProblem(xy.Position, where + " position")
                    ?? FindNameProblem(xy.GuideX, where + " gdRefX")
                    ?? FindOptionalProblem(xy.MinX, where + " minX")
                    ?? FindOptionalProblem(xy.MaxX, where + " maxX")
                    ?? FindNameProblem(xy.GuideY, where + " gdRefY")
                    ?? FindOptionalProblem(xy.MinY, where + " minY")
                    ?? FindOptionalProblem(xy.MaxY, where + " maxY");
            case PolarHandle polar:
                return FindPointProblem(polar.Position, where + " position")
                    ?? FindNameProblem(polar.GuideRadius, where + " gdRefR")
                    ?? FindOptionalProblem(polar.MinRadius, where + " minR")
                    ?? FindOptionalProblem(polar.MaxRadius, where + " maxR")
                    ?? FindNameProblem(polar.GuideAngle, where + " gdRefAng")
                    ?? FindOptionalProblem(polar.MinAngle, where + " minAng")
                    ?? FindOptionalProblem(polar.MaxAngle, where + " maxAng");
            default:
                return null;
        }
    }

    private static string? FindOptionalProblem(GeometryValue? value, string what)
    {
        return value is { } present ? FindValueProblem(present, what) : null;
    }

    private static string? FindPointProblem(GeometryPoint point, string what)
    {
        return FindValueProblem(point.X, what + " x") ?? FindValueProblem(point.Y, what + " y");
    }

    // A literal the file format cannot hold: formula text and the preset tables stop at 2^40 in magnitude.
    private static string? FindValueProblem(GeometryValue value, string what)
    {
        if (value.IsLiteral && value.Literal is > GeometryValue.MaxLiteralMagnitude or < -GeometryValue.MaxLiteralMagnitude)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"{what} has the literal {value.Literal}, which is beyond +/-{GeometryValue.MaxLiteralMagnitude} (2^40); the file format cannot hold it.");
        }

        return null;
    }

    private static string? FindNameProblem(string? name, string what)
    {
        if (name is null)
        {
            return null;
        }

        if (name.Length == 0)
        {
            return what + " is empty; a guide name has one or more printable ASCII characters.";
        }

        foreach (char c in name)
        {
            if (c is < '!' or > '~')
            {
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"{what} '{Clip(name)}' has a character other than printable ASCII (U+{(int)c:X4}).");
            }
        }

        return null;
    }

    private static string Clip(string text)
    {
        return text.Length <= 40 ? text : text[..40] + "...";
    }
}
