// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>One path of <see cref="SetCustomGeometryOperation"/>.</summary>
public sealed record CustomPathJson
{
    /// <summary>Gets the width of the coordinate space of the path; with 0 or none the coordinates are EMU of the shape.</summary>
    public long? Width { get; init; }

    /// <summary>Gets the height of the coordinate space of the path.</summary>
    public long? Height { get; init; }

    /// <summary>Gets the <c>ST_PathFillMode</c> token; <c>norm</c> by default.</summary>
    public string? Fill { get; init; }

    /// <summary>Gets a value indicating whether the path is stroked; <see langword="true"/> by default.</summary>
    public bool? Stroke { get; init; }

    /// <summary>Gets the commands, each an array such as <c>["L", 100, 0]</c>.</summary>
    public required IReadOnlyList<JsonElement> Commands { get; init; }
}

/// <summary>The text rectangle of custom geometry, in EMU of the shape.</summary>
public sealed record TextRectJson
{
    /// <summary>Gets the left edge.</summary>
    public required long L { get; init; }

    /// <summary>Gets the top edge.</summary>
    public required long T { get; init; }

    /// <summary>Gets the right edge.</summary>
    public required long R { get; init; }

    /// <summary>Gets the bottom edge.</summary>
    public required long B { get; init; }
}

/// <summary>A connection site of custom geometry: its position in EMU of the shape and the direction a connector leaves it in.</summary>
public sealed record ConnectionSiteJson
{
    /// <summary>Gets the horizontal position.</summary>
    public required long X { get; init; }

    /// <summary>Gets the vertical position.</summary>
    public required long Y { get; init; }

    /// <summary>Gets the direction in degrees, clockwise from the positive x axis.</summary>
    [JsonPropertyName("angle")]
    public double Degrees { get; init; }
}

/// <summary>Replaces the geometry of a shape with custom paths (spec 09 section 12.3, FR-SHP-421).</summary>
public sealed record SetCustomGeometryOperation() : DeckOperation("setCustomGeometry")
{
    /// <summary>Gets the ref of the shape.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the paths; give these or <see cref="SvgPath"/>.</summary>
    public IReadOnlyList<CustomPathJson>? Paths { get; init; }

    /// <summary>Gets the SVG path data, scaled from <see cref="ViewBox"/> to the shape.</summary>
    public string? SvgPath { get; init; }

    /// <summary>Gets the view box of <see cref="SvgPath"/>: minimum x, minimum y, width and height.</summary>
    public IReadOnlyList<double>? ViewBox { get; init; }

    /// <summary>Gets the text rectangle.</summary>
    public TextRectJson? TextRect { get; init; }

    /// <summary>Gets the connection sites.</summary>
    public IReadOnlyList<ConnectionSiteJson>? ConnectionSites { get; init; }

    /// <summary>Gets a value indicating whether an edit points lock is ignored.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class SetCustomGeometryOperations
{
    private static readonly (string Token, PathFillMode Mode)[] s_fills =
    [
        ("norm", PathFillMode.Normal), ("none", PathFillMode.None), ("lighten", PathFillMode.Lighten), ("lightenLess", PathFillMode.LightenLess),
        ("darken", PathFillMode.Darken), ("darkenLess", PathFillMode.DarkenLess),
    ];

    public static void Validate(SetCustomGeometryOperation operation, ValidationContext context)
    {
        if ((operation.Paths is null) == (operation.SvgPath is null))
        {
            context.Report(PsaCodes.SchemaViolation, "/paths", "setCustomGeometry needs paths or svgPath, not both.", null, ["paths", "svgPath"], operation.Paths is null ? "neither" : "both", "Give exactly one of paths and svgPath.");
        }

        Shape? shape = null;
        if (context.TryResolveTarget(operation.Target, "/target", out Shape? resolved))
        {
            shape = resolved;
            if (!SetGeometryOperations.HasGeometry(shape))
            {
                SetGeometryOperations.ReportKind(context, shape, ElementRef.Of(shape).ToString());
                return;
            }

            _ = ShapeTargets.CheckLock(context, shape, ShapeLockFlags.EditPoints, "editPoints", operation.OverrideLocks, "/target");
        }

        if (!context.HasErrors && shape is not null)
        {
            _ = Build(operation, shape, context);
        }
    }

    public static void Apply(SetCustomGeometryOperation operation, ApplyContext context)
    {
        Shape shape = context.ResolveTarget<Shape>(operation.Target);
        CustomGeometry geometry = Build(operation, shape, null)!;
        if (geometry.Equals(shape.CurrentGeometry))
        {
            return;
        }

        var connectors = ConnectorChanges.Capture(context, [shape.Tree!], [shape]);
        shape.DeclaredGeometry = geometry;
        context.ReportChanged(ElementRef.Of(shape));
        connectors.Report(context);
    }

    // The geometry, or null after reporting what is wrong; without a context the operation has been validated.
    private static CustomGeometry? Build(SetCustomGeometryOperation operation, Shape shape, ValidationContext? context)
    {
        var sites = new List<ConnectionSite>();
        IReadOnlyList<ConnectionSiteJson> given = operation.ConnectionSites ?? [];
        ResourceLimits limits = ResourceLimits.Server;
        if (given.Count > limits.MaxGeometryConnectionSites)
        {
            context!.Report(PsaCodes.ValueOutOfRange, "/connectionSites", "There are more connection sites than the limit.", null, ["fewer sites"], given.Count.ToString(CultureInfo.InvariantCulture), "Give fewer connection sites.");
            return null;
        }

        foreach (ConnectionSiteJson site in given)
        {
            if (!InRange(site.X) || !InRange(site.Y) || !(Math.Abs(site.Degrees) <= 36_000.0))
            {
                Invalid(context, "/connectionSites", 0, null, "a connection site is outside the coordinate or angle range");
                return null;
            }

            sites.Add(new ConnectionSite(GeometryValue.Of(Units(site.Degrees)), Point(site.X, site.Y)));
        }

        GeometryTextRect? textRect = null;
        if (operation.TextRect is { } rect)
        {
            if (!InRange(rect.L) || !InRange(rect.T) || !InRange(rect.R) || !InRange(rect.B))
            {
                Invalid(context, "/textRect", 0, null, "the text rectangle is outside the coordinate range");
                return null;
            }

            textRect = new GeometryTextRect(GeometryValue.Of(rect.L), GeometryValue.Of(rect.T), GeometryValue.Of(rect.R), GeometryValue.Of(rect.B));
        }

        if (operation.SvgPath is { } svg)
        {
            return FromSvg(operation, shape, svg, sites, textRect, context);
        }

        IReadOnlyList<CustomPathJson> paths = operation.Paths!;
        if (paths.Count == 0 || paths.Count > limits.MaxGeometryPaths)
        {
            Invalid(context, "/paths", 0, null, paths.Count == 0 ? "there is no path" : "there are more paths than the limit");
            return null;
        }

        var built = new List<GeometryPath>(paths.Count);
        long total = 0;
        for (int i = 0; i < paths.Count; i++)
        {
            CustomPathJson path = paths[i];
            string pointer = "/paths/" + Number(i);
            total += path.Commands.Count;
            if (path.Commands.Count == 0 || total > limits.MaxGeometryPathCommands)
            {
                Invalid(context, pointer + "/commands", i, null, path.Commands.Count == 0 ? "the path has no command" : "there are more commands than the limit");
                return null;
            }

            long width = path.Width ?? 0;
            long height = path.Height ?? 0;
            if (width < 0 || width > Length.MaxCoordinate.Emu || height < 0 || height > Length.MaxCoordinate.Emu)
            {
                Invalid(context, pointer, i, null, "the path size is outside 0 to " + Number(Length.MaxCoordinate.Emu));
                return null;
            }

            PathFillMode fill = PathFillMode.Normal;
            if (path.Fill is { } token)
            {
                int index = Array.FindIndex(s_fills, entry => string.Equals(entry.Token, token, StringComparison.Ordinal));
                if (index < 0)
                {
                    Invalid(context, pointer + "/fill", i, null, "fill is one of norm, none, lighten, lightenLess, darken and darkenLess");
                    return null;
                }

                fill = s_fills[index].Mode;
            }

            var commands = new List<PathCommand>(path.Commands.Count);
            for (int k = 0; k < path.Commands.Count; k++)
            {
                if (Command(path.Commands[k], k == 0, out string? problem) is not { } command)
                {
                    Invalid(context, pointer + "/commands/" + Number(k), i, k, problem!);
                    return null;
                }

                commands.Add(command);
            }

            built.Add(new GeometryPath(width, height, fill, path.Stroke ?? true, extrusionOk: true, commands));
        }

        return new CustomGeometry([], [], [], sites, textRect, built);
    }

    private static CustomGeometry? FromSvg(
        SetCustomGeometryOperation operation,
        Shape shape,
        string svg,
        List<ConnectionSite> sites,
        GeometryTextRect? textRect,
        ValidationContext? context)
    {
        SvgViewBox? viewBox = null;
        if (operation.ViewBox is { } box)
        {
            if (box.Count != 4 || !double.IsFinite(box[0]) || !double.IsFinite(box[1]) || !double.IsFinite(box[2]) || !double.IsFinite(box[3]) || box[2] <= 0 || box[3] <= 0)
            {
                context!.Report(PsaCodes.ValueOutOfRange, "/viewBox", "viewBox is [minX, minY, width, height] with a width and height above zero.", null, ["[minX, minY, width, height]"], null, "Give four numbers, the last two above zero.");
                return null;
            }

            viewBox = new SvgViewBox(box[0], box[1], box[2], box[3]);
        }

        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        try
        {
            var imported = CustomGeometry.FromSvgPathData(svg, new SvgImportOptions
            {
                ViewBox = viewBox,
                Width = frame.Width.Emu > 0 ? frame.Width : null,
                Height = frame.Height.Emu > 0 ? frame.Height : null,
            });
            return imported with { ConnectionSites = sites, TextRect = textRect ?? imported.TextRect };
        }
        catch (SvgPathException exception)
        {
            _ = ShapeOperationErrors.Report(context!, "/svgPath", ShapeOperationErrors.SvgPathError(exception.Offset, exception.IsLimitExceeded ? "shorter path data" : exception.Expected));
            return null;
        }
        catch (ArgumentException)
        {
            // A shape without a size takes the size of the view box, which may be more than the geometry holds.
            context!.Report(PsaCodes.ValueOutOfRange, "/viewBox", "viewBox is too large for a shape that has no size.", null, ["a smaller viewBox"], null, "Give the shape a size or a smaller viewBox.");
            return null;
        }
    }

    private static PathCommand? Command(JsonElement element, bool first, out string? problem)
    {
        problem = "a command is an array that starts with M, L, A, Q, C or Z";
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() is 0 or > 7 || element[0].ValueKind != JsonValueKind.String)
        {
            return null;
        }

        string? name = element[0].GetString();
        int count = name switch { "M" or "L" => 2, "A" or "Q" => 4, "C" => 6, "Z" => 0, _ => -1 };
        if (count < 0)
        {
            return null;
        }

        if (element.GetArrayLength() != count + 1)
        {
            problem = name + " takes " + Number(count) + " numbers";
            return null;
        }

        if (first && name != "M")
        {
            problem = "a path must start with M";
            return null;
        }

        Span<long> values = stackalloc long[6];
        for (int i = 0; i < count; i++)
        {
            bool angle = name == "A" && i >= 2;
            JsonElement item = element[i + 1];
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetDouble(out double number)
                || !(Math.Abs(number) <= (angle ? 36_000.0 : GeometryValue.MaxLiteralMagnitude)))
            {
                problem = "value " + Number(i + 1) + " of " + name + " is not a number in range";
                return null;
            }

            values[i] = angle ? Units(number) : (long)Math.Round(number, MidpointRounding.AwayFromZero);
        }

        if (name == "A" && (values[0] < 0 || values[1] < 0))
        {
            problem = "the radii of A are not negative";
            return null;
        }

        problem = null;
        return name switch
        {
            "M" => new MoveToCommand(Point(values[0], values[1])),
            "L" => new LineToCommand(Point(values[0], values[1])),
            "A" => new ArcToCommand(GeometryValue.Of(values[0]), GeometryValue.Of(values[1]), GeometryValue.Of(values[2]), GeometryValue.Of(values[3])),
            "Q" => new QuadraticBezierToCommand(Point(values[0], values[1]), Point(values[2], values[3])),
            "C" => new CubicBezierToCommand(Point(values[0], values[1]), Point(values[2], values[3]), Point(values[4], values[5])),
            _ => new CloseCommand(),
        };
    }

    private static void Invalid(ValidationContext? context, string pointer, int path, int? command, string reason)
    {
        _ = ShapeOperationErrors.Report(context!, pointer, ShapeOperationErrors.InvalidCustomGeometry(path, command, reason));
    }

    private static bool InRange(long value)
    {
        return value >= Length.MinCoordinate.Emu && value <= Length.MaxCoordinate.Emu;
    }

    private static GeometryPoint Point(long x, long y)
    {
        return new GeometryPoint(GeometryValue.Of(x), GeometryValue.Of(y));
    }

    // Degrees as the 60,000ths of the format.
    private static long Units(double degrees)
    {
        return (long)Math.Round(degrees * 60_000.0, MidpointRounding.AwayFromZero);
    }

    private static string Number(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
