// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>Finds commands and paints of a page.</summary>
internal static class ScenePageCommands
{
    /// <summary>Gets the commands of one kind in drawing order.</summary>
    public static Command[] Commands(this ScenePage page, Opcode opcode)
    {
        return [.. page.DisplayList.Commands.ToArray().Where(command => command.Opcode == opcode)];
    }

    /// <summary>Gets the paints of one kind in the order in which they were added.</summary>
    public static TPaint[] Paints<TPaint>(this ScenePage page)
        where TPaint : Paint
    {
        return [.. page.DisplayList.Resources.Paints.AsSpan().ToArray().OfType<TPaint>()];
    }
}
