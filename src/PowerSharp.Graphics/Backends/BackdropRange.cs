// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// A run of commands of a page that lies under a raster island and is drawn into it first, so that a layer with a blend mode is
/// composited against what is under it (spec 03 section 5.2, FR-DLS-076).
/// </summary>
/// <remarks>
/// A range is one whole unit: a single drawing command, or a scope from its opening to its closing command. Its commands are drawn
/// inside the scopes that are open around it, which are the scopes whose opening command is <see cref="ParentCommand"/> and
/// its own parents; they are also open around the layer that the range is the backdrop of, so the renderer enters them once.
/// </remarks>
/// <param name="FirstCommand">The index of the first command of the unit in the commands of the page.</param>
/// <param name="CommandCount">The number of commands of the unit: 1 for a single command, otherwise the scope including its two ends.</param>
/// <param name="ParentCommand">The index of the opening command of the innermost scope that holds the unit, or -1 when the page itself does.</param>
public readonly record struct BackdropRange(int FirstCommand, int CommandCount, int ParentCommand)
{
    /// <summary>Gets the index of the last command of the unit: the closing command of a scope, or the command itself.</summary>
    public int LastCommand => FirstCommand + CommandCount - 1;

    /// <summary>Formats the commands and the parent with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>3..7 in 1</c> or <c>0 in page</c>.</returns>
    public override string ToString()
    {
        string range = CommandCount > 1
            ? string.Create(CultureInfo.InvariantCulture, $"{FirstCommand}..{LastCommand}")
            : FirstCommand.ToString(CultureInfo.InvariantCulture);
        return string.Create(CultureInfo.InvariantCulture, $"{range} in {(ParentCommand < 0 ? "page" : ParentCommand.ToString(CultureInfo.InvariantCulture))}");
    }
}
