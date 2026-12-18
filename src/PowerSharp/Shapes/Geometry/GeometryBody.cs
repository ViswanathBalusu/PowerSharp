// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// The compiled handles, connection sites, text rectangle and paths of one geometry definition (ECMA-376 Part 1 section 20.1.9:
/// <c>ahLst</c>, <c>cxnLst</c>, <c>rect</c> and <c>pathLst</c>), with every value resolved to a slot of the definition's
/// <see cref="GuideProgram"/> or a literal, so that evaluating them reads slots and does no name lookup.
/// </summary>
/// <remarks>
/// The bodies of the preset shapes are read from the compiled tables (tools/GeometryGen <c>DefinitionCodec</c>, the part after
/// <see cref="GuideProgram.BodyOffset"/>) on first use and kept for the life of the process; the body of custom geometry is
/// compiled by <see cref="CustomGeometryCompiler"/> and kept with the geometry. A body is immutable and safe to share between
/// threads (NFR-SHP-008).
/// </remarks>
internal sealed class GeometryBody
{
    private static readonly GeometryBody?[] s_presets = new GeometryBody?[PresetShapeTokens.Count];
    private static readonly GeometryBody?[] s_warps = new GeometryBody?[PresetTextWarpTokens.Count];

    private GeometryBody(CompiledHandle[] handles, CompiledSite[] sites, GuideOperand[]? textRect, CompiledPath[] paths, BodyIssue[]? issues = null)
    {
        Issues = issues ?? [];
        Handles = handles;
        Sites = sites;
        TextRect = textRect;
        Paths = paths;
    }

    /// <summary>Gets the adjust handles (<c>ahLst</c>), in order.</summary>
    internal CompiledHandle[] Handles { get; }

    /// <summary>Gets the connection sites (<c>cxnLst</c>), in order.</summary>
    internal CompiledSite[] Sites { get; }

    /// <summary>Gets the text rectangle (<c>rect</c>: l, t, r, b), or <see langword="null"/> when the definition has none.</summary>
    internal GuideOperand[]? TextRect { get; }

    /// <summary>Gets the paths (<c>pathLst</c>), in order.</summary>
    internal CompiledPath[] Paths { get; }

    /// <summary>Gets the invalid references found when custom geometry was compiled, in the order found; empty for the preset tables.</summary>
    internal BodyIssue[] Issues { get; }

    /// <summary>Gets the body of a preset shape; <see cref="PresetShape.Unknown"/> is that of <c>rect</c> (FR-SHP-087).</summary>
    /// <param name="preset">The preset shape.</param>
    /// <returns>The body, read on first use and shared.</returns>
    internal static GeometryBody ForPreset(PresetShape preset)
    {
        int index = (uint)preset < PresetShapeTokens.Count ? (int)preset : (int)PresetShape.Rectangle;
        GeometryBody? body = Volatile.Read(ref s_presets[index]);
        if (body is null)
        {
            var program = GuideProgram.ForPreset((PresetShape)index);
            body = Read(PresetShapeTable.GetDefinition((PresetShape)index), program.BodyOffset, program.AdjustCount);
            body = Interlocked.CompareExchange(ref s_presets[index], body, null) ?? body;
        }

        return body;
    }

    /// <summary>
    /// Gets the body of a preset text warp (<c>presetTextWarpDefinitions.xml</c>): the handles and the paths of its envelope;
    /// <see cref="PresetTextWarp.Unknown"/> is that of <c>textNoShape</c>, which has none (FR-SHP-153).
    /// </summary>
    /// <param name="warp">The preset text warp.</param>
    /// <returns>The body, read on first use and shared.</returns>
    internal static GeometryBody ForTextWarp(PresetTextWarp warp)
    {
        int index = (uint)warp < PresetTextWarpTokens.Count ? (int)warp : (int)PresetTextWarp.NoShape;
        GeometryBody? body = Volatile.Read(ref s_warps[index]);
        if (body is null)
        {
            var program = GuideProgram.ForTextWarp((PresetTextWarp)index);
            body = Read(PresetTextWarpTable.GetDefinition((PresetTextWarp)index), program.BodyOffset, program.AdjustCount);
            body = Interlocked.CompareExchange(ref s_warps[index], body, null) ?? body;
        }

        return body;
    }

    /// <summary>Creates a body from parts that are already compiled.</summary>
    /// <param name="handles">The handles.</param>
    /// <param name="sites">The connection sites.</param>
    /// <param name="textRect">The text rectangle (four operands), or <see langword="null"/>.</param>
    /// <param name="paths">The paths.</param>
    /// <param name="issues">The invalid references that were compiled as 0, or <see langword="null"/> for none.</param>
    /// <returns>The body.</returns>
    internal static GeometryBody Create(CompiledHandle[] handles, CompiledSite[] sites, GuideOperand[]? textRect, CompiledPath[] paths, BodyIssue[]? issues = null)
    {
        ArgumentNullException.ThrowIfNull(handles);
        ArgumentNullException.ThrowIfNull(sites);
        ArgumentNullException.ThrowIfNull(paths);
        if (textRect is { Length: not 4 })
        {
            throw new ArgumentException("A text rectangle has four operands.", nameof(textRect));
        }

        return new GeometryBody(handles, sites, textRect, paths, issues);
    }

    // The format of tools/GeometryGen DefinitionCodec, version 1, from the handles on. The tables are generated and tested, so a
    // malformed definition is a build defect.
    private static GeometryBody Read(ReadOnlySpan<byte> definition, int offset, int adjustCount)
    {
        if (definition.IsEmpty)
        {
            return new GeometryBody([], [], null, []);
        }

        var reader = new GuideProgram.TableReader(definition, offset);
        var handles = new CompiledHandle[reader.ReadCount()];
        for (int i = 0; i < handles.Length; i++)
        {
            bool polar = reader.ReadByte() == 1;
            int mask = reader.ReadByte();
            int reference1 = (mask & 1) != 0 ? reader.ReadCount() : -1;
            GuideOperand? minimum1 = (mask & 2) != 0 ? reader.ReadOperand(adjustCount) : null;
            GuideOperand? maximum1 = (mask & 4) != 0 ? reader.ReadOperand(adjustCount) : null;
            int reference2 = (mask & 8) != 0 ? reader.ReadCount() : -1;
            GuideOperand? minimum2 = (mask & 16) != 0 ? reader.ReadOperand(adjustCount) : null;
            GuideOperand? maximum2 = (mask & 32) != 0 ? reader.ReadOperand(adjustCount) : null;
            GuideOperand x = reader.ReadOperand(adjustCount);
            GuideOperand y = reader.ReadOperand(adjustCount);
            handles[i] = new CompiledHandle(polar, reference1, minimum1, maximum1, reference2, minimum2, maximum2, x, y);
        }

        var sites = new CompiledSite[reader.ReadCount()];
        for (int i = 0; i < sites.Length; i++)
        {
            GuideOperand angle = reader.ReadOperand(adjustCount);
            GuideOperand x = reader.ReadOperand(adjustCount);
            GuideOperand y = reader.ReadOperand(adjustCount);
            sites[i] = new CompiledSite(angle, x, y);
        }

        GuideOperand[]? textRect = null;
        if (reader.ReadByte() == 1)
        {
            textRect = [reader.ReadOperand(adjustCount), reader.ReadOperand(adjustCount), reader.ReadOperand(adjustCount), reader.ReadOperand(adjustCount)];
        }

        var paths = new CompiledPath[reader.ReadCount()];
        for (int i = 0; i < paths.Length; i++)
        {
            long width = ReadCoordinate(ref reader);
            long height = ReadCoordinate(ref reader);
            int flags = reader.ReadByte();
            int count = reader.ReadCount();
            var commands = new PathCommandKind[count];
            var values = new List<GuideOperand>(count * 2);
            for (int j = 0; j < count; j++)
            {
                int kind = reader.ReadByte();
                if (kind > (int)PathCommandKind.Close)
                {
                    throw new InvalidOperationException("A compiled geometry definition has a path command out of range.");
                }

                commands[j] = (PathCommandKind)kind;
                for (int k = CompiledPath.OperandCountOf(commands[j]); k > 0; k--)
                {
                    values.Add(reader.ReadOperand(adjustCount));
                }
            }

            int fill = flags & 7;
            if (fill > (int)PathFillMode.DarkenLess)
            {
                throw new InvalidOperationException("A compiled geometry definition has a fill mode out of range.");
            }

            paths[i] = new CompiledPath(width, height, (PathFillMode)fill, (flags & 8) != 0, (flags & 16) != 0, commands, [.. values]);
        }

        if (!reader.AtEnd)
        {
            throw new InvalidOperationException("Bytes follow a compiled geometry definition.");
        }

        return new GeometryBody(handles, sites, textRect, paths);
    }

    private static long ReadCoordinate(ref GuideProgram.TableReader reader)
    {
        ulong value = reader.ReadNumber();
        return value <= long.MaxValue ? (long)value : throw new InvalidOperationException("A compiled geometry definition has a path size out of range.");
    }
}

/// <summary>What is wrong with a part of custom geometry other than its formulas (reported as <c>PS0907</c>).</summary>
internal enum BodyIssueKind
{
    /// <summary>A value refers to a name that is neither built in nor defined; it is 0.</summary>
    UnknownGuide,

    /// <summary>A handle is bound to a name that is not an adjust value of the geometry; that coordinate is not bound.</summary>
    NotAnAdjustValue,

    /// <summary>A path, command or handle is <see langword="null"/>; nothing is drawn for it.</summary>
    Missing,
}

/// <summary>An invalid reference outside the formulas of custom geometry.</summary>
/// <param name="Kind">What is wrong.</param>
/// <param name="Place">Where it is, by zero-based index, for example <c>path 0, command 3</c>.</param>
/// <param name="Reference">The name referred to, or what is missing.</param>
internal readonly record struct BodyIssue(BodyIssueKind Kind, string Place, string Reference);

/// <summary>The kinds of path command, in the order in which the compiled tables number them (ECMA-376 Part 1 section 20.1.9).</summary>
internal enum PathCommandKind : byte
{
    /// <summary><c>moveTo</c>: x, y.</summary>
    MoveTo,

    /// <summary><c>lnTo</c>: x, y.</summary>
    LineTo,

    /// <summary><c>arcTo</c>: <c>wR</c>, <c>hR</c>, <c>stAng</c>, <c>swAng</c>.</summary>
    ArcTo,

    /// <summary><c>quadBezTo</c>: control x, y, end x, y.</summary>
    QuadraticBezierTo,

    /// <summary><c>cubicBezTo</c>: two control points and the end point, x, y each.</summary>
    CubicBezierTo,

    /// <summary><c>close</c>: no operands.</summary>
    Close,
}

/// <summary>
/// A compiled adjust handle (<c>ahXY</c> or <c>ahPolar</c>). Reference 1 with its limits is <c>gdRefX</c>, <c>minX</c>, <c>maxX</c>
/// (XY) or <c>gdRefR</c>, <c>minR</c>, <c>maxR</c> (polar); reference 2 is the y or angle set. A reference is the position of an
/// adjust value in <c>avLst</c>, or -1.
/// </summary>
internal sealed record CompiledHandle(
    bool Polar,
    int Reference1,
    GuideOperand? Minimum1,
    GuideOperand? Maximum1,
    int Reference2,
    GuideOperand? Minimum2,
    GuideOperand? Maximum2,
    GuideOperand X,
    GuideOperand Y);

/// <summary>A compiled connection site (<c>cxn</c>): its angle and position.</summary>
internal readonly record struct CompiledSite(GuideOperand Angle, GuideOperand X, GuideOperand Y);

/// <summary>
/// A compiled path (<c>path</c>): its coordinate space (<c>w</c>, <c>h</c>; 0 when absent), fill mode, flags, and the commands with
/// their operands in schema order, all commands' operands in one array.
/// </summary>
internal sealed class CompiledPath
{
    /// <summary>Initializes a compiled path.</summary>
    internal CompiledPath(long width, long height, PathFillMode fill, bool stroke, bool extrusionOk, PathCommandKind[] commands, GuideOperand[] operands)
    {
        Width = width;
        Height = height;
        Fill = fill;
        Stroke = stroke;
        ExtrusionOk = extrusionOk;
        Commands = commands;
        Operands = operands;
    }

    /// <summary>Gets the width of the path's coordinate space (<c>w</c>), or 0 for shape coordinates.</summary>
    internal long Width { get; }

    /// <summary>Gets the height of the path's coordinate space (<c>h</c>), or 0 for shape coordinates.</summary>
    internal long Height { get; }

    /// <summary>Gets the fill mode (<c>fill</c>).</summary>
    internal PathFillMode Fill { get; }

    /// <summary>Gets a value indicating whether the path is stroked (<c>stroke</c>).</summary>
    internal bool Stroke { get; }

    /// <summary>Gets a value indicating whether the path may be extruded (<c>extrusionOk</c>).</summary>
    internal bool ExtrusionOk { get; }

    /// <summary>Gets the commands, in order.</summary>
    internal PathCommandKind[] Commands { get; }

    /// <summary>Gets the operands of all commands, in command order (<see cref="OperandCountOf(PathCommandKind)"/> per command).</summary>
    internal GuideOperand[] Operands { get; }

    /// <summary>Gets the number of operands of a command.</summary>
    /// <param name="kind">The command.</param>
    /// <returns>2, 2, 4, 4, 6 or 0.</returns>
    internal static int OperandCountOf(PathCommandKind kind)
    {
        return kind switch
        {
            PathCommandKind.MoveTo or PathCommandKind.LineTo => 2,
            PathCommandKind.ArcTo or PathCommandKind.QuadraticBezierTo => 4,
            PathCommandKind.CubicBezierTo => 6,
            _ => 0,
        };
    }
}
