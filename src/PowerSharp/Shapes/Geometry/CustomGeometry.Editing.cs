// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Shapes.Geometry;

// Editing of custom geometry by index (spec 09 FR-SHP-164): each method returns new geometry with the change applied and checks
// the part it changed, so the geometry the caller holds is never altered. Only the changed path or guide is checked: a damaged
// file that was read without validation can still be edited elsewhere.
public sealed partial record CustomGeometry
{
    /// <summary>Replaces the path at an index.</summary>
    /// <param name="index">The zero-based index of the path to replace.</param>
    /// <param name="path">The new path.</param>
    /// <returns>New geometry; this geometry is not changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not the index of a path.</exception>
    /// <exception cref="ArgumentException">The new path is not valid; the message names the path and the command by index.</exception>
    public CustomGeometry WithPath(int index, GeometryPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        CheckIndex(index, _paths.Count, nameof(index));
        CheckPath(path, index);
        List<GeometryPath> paths = [.. _paths];
        paths[index] = path;
        return this with { Paths = paths };
    }

    /// <summary>Inserts a path at an index, so that it is painted before the path that was there; an index equal to the number of paths adds it last.</summary>
    /// <param name="index">The zero-based index the new path has in the result, from 0 to <see cref="Paths"/>.Count.</param>
    /// <param name="path">The path to insert.</param>
    /// <returns>New geometry; this geometry is not changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or more than the number of paths.</exception>
    /// <exception cref="ArgumentException">The path is not valid; the message names the path and the command by index.</exception>
    public CustomGeometry WithInsertedPath(int index, GeometryPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        CheckIndex(index, _paths.Count + 1, nameof(index));
        CheckPath(path, index);
        List<GeometryPath> paths = [.. _paths];
        paths.Insert(index, path);
        return this with { Paths = paths };
    }

    /// <summary>Removes the path at an index; the paths after it move up by one.</summary>
    /// <param name="index">The zero-based index of the path to remove.</param>
    /// <returns>New geometry; this geometry is not changed.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not the index of a path.</exception>
    public CustomGeometry WithoutPath(int index)
    {
        CheckIndex(index, _paths.Count, nameof(index));
        List<GeometryPath> paths = [.. _paths];
        paths.RemoveAt(index);
        return this with { Paths = paths };
    }

    /// <summary>Replaces a command of a path.</summary>
    /// <param name="pathIndex">The zero-based index of the path.</param>
    /// <param name="commandIndex">The zero-based index of the command to replace.</param>
    /// <param name="command">The new command.</param>
    /// <returns>New geometry; this geometry is not changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="command"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An index is out of range.</exception>
    /// <exception cref="ArgumentException">The edited path is not valid; the message names the path and the command by index.</exception>
    public CustomGeometry WithCommand(int pathIndex, int commandIndex, PathCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        GeometryPath path = PathAt(pathIndex);
        CheckIndex(commandIndex, path.Commands.Count, nameof(commandIndex));
        List<PathCommand> commands = [.. path.Commands];
        commands[commandIndex] = command;
        return WithEditedPath(pathIndex, path, commands);
    }

    /// <summary>Inserts a command into a path; an index equal to the number of commands adds it last.</summary>
    /// <param name="pathIndex">The zero-based index of the path.</param>
    /// <param name="commandIndex">The zero-based index the new command has in the path, from 0 to the number of commands.</param>
    /// <param name="command">The command to insert.</param>
    /// <returns>New geometry; this geometry is not changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="command"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An index is out of range.</exception>
    /// <exception cref="ArgumentException">The edited path is not valid; the message names the path and the command by index.</exception>
    public CustomGeometry WithInsertedCommand(int pathIndex, int commandIndex, PathCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        GeometryPath path = PathAt(pathIndex);
        CheckIndex(commandIndex, path.Commands.Count + 1, nameof(commandIndex));
        List<PathCommand> commands = [.. path.Commands];
        commands.Insert(commandIndex, command);
        return WithEditedPath(pathIndex, path, commands);
    }

    /// <summary>
    /// Removes a command from a path. A path has to start with <c>moveTo</c> (<see cref="Validate"/>), so removing the first
    /// <c>moveTo</c> of a path that has a drawing command before the next <c>moveTo</c> is refused.
    /// </summary>
    /// <param name="pathIndex">The zero-based index of the path.</param>
    /// <param name="commandIndex">The zero-based index of the command to remove.</param>
    /// <returns>New geometry; this geometry is not changed.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An index is out of range.</exception>
    /// <exception cref="ArgumentException">The edited path is not valid; the message names the path and the command by index.</exception>
    public CustomGeometry WithoutCommand(int pathIndex, int commandIndex)
    {
        GeometryPath path = PathAt(pathIndex);
        CheckIndex(commandIndex, path.Commands.Count, nameof(commandIndex));
        List<PathCommand> commands = [.. path.Commands];
        commands.RemoveAt(commandIndex);
        return WithEditedPath(pathIndex, path, commands);
    }

    /// <summary>
    /// Sets a guide: the formula of the last guide of that name, or a new guide added after the others when there is none. Adjust
    /// values (<see cref="AdjustValues"/>) are not touched.
    /// </summary>
    /// <param name="name">The guide name: one or more printable ASCII characters.</param>
    /// <param name="formula">The formula.</param>
    /// <returns>New geometry; this geometry is not changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="formula"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The name or a literal of the formula is not valid.</exception>
    public CustomGeometry WithGuide(string name, GuideFormula formula)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(formula);
        List<GeometryGuide> guides = [.. _guides];
        int index = guides.FindLastIndex(guide => string.Equals(guide.Name, name, StringComparison.Ordinal));
        if (index < 0)
        {
            index = guides.Count;
            guides.Add(default);
        }

        var edited = new GeometryGuide(name, formula);
        string? problem = FindGuideProblem(edited, "Guide", index);
        if (problem is not null)
        {
            throw new ArgumentException(problem);
        }

        guides[index] = edited;
        return this with { Guides = guides };
    }

    private static void CheckIndex(int index, int count, string paramName)
    {
        if ((uint)index >= (uint)count)
        {
            throw new ArgumentOutOfRangeException(paramName, index, "The index is outside the list.");
        }
    }

    private static void CheckPath(GeometryPath path, int index)
    {
        string? problem = FindPathProblem(path, index);
        if (problem is not null)
        {
            throw new ArgumentException(problem);
        }
    }

    private GeometryPath PathAt(int pathIndex)
    {
        CheckIndex(pathIndex, _paths.Count, nameof(pathIndex));
        return _paths[pathIndex];
    }

    private CustomGeometry WithEditedPath(int pathIndex, GeometryPath path, List<PathCommand> commands)
    {
        GeometryPath edited = path with { Commands = commands };
        CheckPath(edited, pathIndex);
        List<GeometryPath> paths = [.. _paths];
        paths[pathIndex] = edited;
        return this with { Paths = paths };
    }
}
