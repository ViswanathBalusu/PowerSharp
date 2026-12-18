// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// Compiles the handles, connection sites, text rectangle and paths of <see cref="CustomGeometry"/> into the
/// <see cref="GeometryBody"/> form of the preset tables, so that custom geometry evaluates with the same code as presets
/// (spec 09 FR-SHP-161).
/// </summary>
/// <remarks>
/// <para>
/// <b>Names</b> resolve in the final scope of the guides (<see cref="GuideProgram.TryGetSlot"/>, FR-SHP-119). A name that is
/// neither built in nor defined compiles as the literal 0, so that the rest of the geometry stays usable, and becomes an issue
/// that every evaluation reports as <c>PS0907</c>; each name is one issue, at the first place that uses it. A handle is bound to
/// the last adjust value of the name it gives; another name is an issue and leaves the coordinate unbound.
/// </para>
/// <para>
/// <b>Missing parts.</b> The model can hold <see langword="null"/> paths, commands and handles when it was not validated. A
/// missing path has no segments and a missing handle is unbound at the origin, so that the others keep their index; a missing
/// command is left out. Each is an issue.
/// </para>
/// <para>
/// <b>Caching.</b> The body is kept for as long as the geometry lives, as the program of its guides is; geometry is immutable, so
/// a kept body stays right. Compiling is linear in the size of the geometry and not recursive (FR-SHP-308).
/// </para>
/// </remarks>
internal static class CustomGeometryCompiler
{
    private static readonly ConditionalWeakTable<CustomGeometry, GeometryBody> s_bodies = new();

    /// <summary>Gets the body of custom geometry, compiled once.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <param name="program">The program of its adjust values and guides (<see cref="GuideProgram.ForCustom"/>).</param>
    /// <returns>The body, with an issue for each invalid reference.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="geometry"/> or <paramref name="program"/> is <see langword="null"/>.</exception>
    internal static GeometryBody Compile(CustomGeometry geometry, GuideProgram program)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(program);
        return s_bodies.GetOrAdd(geometry, static (key, guides) => new Compilation(guides).Run(key), program);
    }

    /// <summary>Counts the commands of all paths.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <returns>The number of commands.</returns>
    internal static long CountCommands(CustomGeometry geometry)
    {
        long count = 0;
        IReadOnlyList<GeometryPath?> paths = geometry.Paths;
        for (int i = 0; i < paths.Count; i++)
        {
            count += paths[i]?.Commands.Count ?? 0;
        }

        return count;
    }

    private sealed class Compilation
    {
        private readonly GuideProgram _program;
        private readonly List<BodyIssue> _issues = [];
        private readonly HashSet<string> _unknown = new(StringComparer.Ordinal);
        private Dictionary<string, int>? _adjustValues;

        // The place of the values being compiled; its text is built only for an issue.
        private string _element = string.Empty;
        private int _index;
        private int _command = -1;

        public Compilation(GuideProgram program)
        {
            _program = program;
        }

        public GeometryBody Run(CustomGeometry geometry)
        {
            IReadOnlyList<AdjustHandle?> handles = geometry.Handles;
            var compiledHandles = new CompiledHandle[handles.Count];
            for (int i = 0; i < compiledHandles.Length; i++)
            {
                At("handle", i);
                compiledHandles[i] = CompileHandle(handles[i]);
            }

            var sites = new CompiledSite[geometry.ConnectionSites.Count];
            for (int i = 0; i < sites.Length; i++)
            {
                At("connection site", i);
                ConnectionSite site = geometry.ConnectionSites[i];
                sites[i] = new CompiledSite(Resolve(site.Angle), Resolve(site.Position.X), Resolve(site.Position.Y));
            }

            At("text rectangle", -1);
            GuideOperand[]? textRect = geometry.TextRect is { } rect
                ? [Resolve(rect.Left), Resolve(rect.Top), Resolve(rect.Right), Resolve(rect.Bottom)]
                : null;

            IReadOnlyList<GeometryPath?> paths = geometry.Paths;
            var compiledPaths = new CompiledPath[paths.Count];
            for (int i = 0; i < compiledPaths.Length; i++)
            {
                At("path", i);
                compiledPaths[i] = CompilePath(paths[i]);
            }

            return GeometryBody.Create(compiledHandles, sites, textRect, compiledPaths, [.. _issues]);
        }

        private CompiledPath CompilePath(GeometryPath? path)
        {
            if (path is null)
            {
                AddIssue(BodyIssueKind.Missing, "path");
                return new CompiledPath(0, 0, PathFillMode.None, false, false, [], []);
            }

            IReadOnlyList<PathCommand?> commands = path.Commands;
            var kinds = new List<PathCommandKind>(commands.Count);
            var operands = new List<GuideOperand>(commands.Count * 2);
            for (int i = 0; i < commands.Count; i++)
            {
                _command = i;
                switch (commands[i])
                {
                    case MoveToCommand move:
                        kinds.Add(PathCommandKind.MoveTo);
                        AddPoint(operands, move.Point);
                        break;
                    case LineToCommand line:
                        kinds.Add(PathCommandKind.LineTo);
                        AddPoint(operands, line.Point);
                        break;
                    case ArcToCommand arc:
                        kinds.Add(PathCommandKind.ArcTo);
                        operands.Add(Resolve(arc.WidthRadius));
                        operands.Add(Resolve(arc.HeightRadius));
                        operands.Add(Resolve(arc.StartAngle));
                        operands.Add(Resolve(arc.SwingAngle));
                        break;
                    case QuadraticBezierToCommand quad:
                        kinds.Add(PathCommandKind.QuadraticBezierTo);
                        AddPoint(operands, quad.Control);
                        AddPoint(operands, quad.End);
                        break;
                    case CubicBezierToCommand cubic:
                        kinds.Add(PathCommandKind.CubicBezierTo);
                        AddPoint(operands, cubic.Control1);
                        AddPoint(operands, cubic.Control2);
                        AddPoint(operands, cubic.End);
                        break;
                    case CloseCommand:
                        kinds.Add(PathCommandKind.Close);
                        break;
                    default:
                        AddIssue(BodyIssueKind.Missing, "command");
                        break;
                }
            }

            return new CompiledPath(path.Width, path.Height, path.Fill, path.Stroke, path.ExtrusionOk, [.. kinds], [.. operands]);
        }

        private CompiledHandle CompileHandle(AdjustHandle? handle)
        {
            switch (handle)
            {
                case XYHandle xy:
                    return new CompiledHandle(
                        false,
                        Bind(xy.GuideX),
                        ResolveOptional(xy.MinX),
                        ResolveOptional(xy.MaxX),
                        Bind(xy.GuideY),
                        ResolveOptional(xy.MinY),
                        ResolveOptional(xy.MaxY),
                        Resolve(xy.Position.X),
                        Resolve(xy.Position.Y));
                case PolarHandle polar:
                    return new CompiledHandle(
                        true,
                        Bind(polar.GuideRadius),
                        ResolveOptional(polar.MinRadius),
                        ResolveOptional(polar.MaxRadius),
                        Bind(polar.GuideAngle),
                        ResolveOptional(polar.MinAngle),
                        ResolveOptional(polar.MaxAngle),
                        Resolve(polar.Position.X),
                        Resolve(polar.Position.Y));
                default:
                    AddIssue(BodyIssueKind.Missing, "handle");
                    return new CompiledHandle(false, -1, null, null, -1, null, null, GuideOperand.Of(0), GuideOperand.Of(0));
            }
        }

        private void AddPoint(List<GuideOperand> operands, GeometryPoint point)
        {
            operands.Add(Resolve(point.X));
            operands.Add(Resolve(point.Y));
        }

        private GuideOperand? ResolveOptional(GeometryValue? value)
        {
            return value is { } present ? Resolve(present) : null;
        }

        private GuideOperand Resolve(GeometryValue value)
        {
            if (value.GuideName is not { } name)
            {
                return GuideOperand.Of(value.Literal);
            }

            if (_program.TryGetSlot(name, out int slot))
            {
                return GuideOperand.At(slot);
            }

            if (_unknown.Add(name))
            {
                AddIssue(BodyIssueKind.UnknownGuide, name);
            }

            return GuideOperand.Of(0);
        }

        // The position of the last adjust value of a name, the one that a declared value overrides, or -1.
        private int Bind(string? name)
        {
            if (name is null)
            {
                return -1;
            }

            if (_adjustValues is null)
            {
                _adjustValues = new Dictionary<string, int>(_program.AdjustCount, StringComparer.Ordinal);
                for (int i = 0; i < _program.AdjustCount; i++)
                {
                    _adjustValues[_program.GetName(i)] = i;
                }
            }

            if (_adjustValues.TryGetValue(name, out int index))
            {
                return index;
            }

            AddIssue(BodyIssueKind.NotAnAdjustValue, name);
            return -1;
        }

        private void At(string element, int index)
        {
            _element = element;
            _index = index;
            _command = -1;
        }

        private void AddIssue(BodyIssueKind kind, string reference)
        {
            string place = _index < 0 ? _element
                : _command < 0 ? string.Create(CultureInfo.InvariantCulture, $"{_element} {_index}")
                : string.Create(CultureInfo.InvariantCulture, $"{_element} {_index}, command {_command}");
            _issues.Add(new BodyIssue(kind, place, reference));
        }
    }
}
