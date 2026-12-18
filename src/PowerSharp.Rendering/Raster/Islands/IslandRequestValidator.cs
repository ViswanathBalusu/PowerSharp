// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Rendering.Raster.Execution;

namespace PowerSharp.Rendering.Raster.Islands;

/// <summary>
/// Checks that an <see cref="IslandRequest"/> describes something the island renderer can draw, before a pixel is allocated (spec 25
/// section 4.11, FR-RAS-260, FR-RAS-265, T25.06.01).
/// </summary>
/// <remarks>
/// <para>
/// A request is drawable when the display list it names passes <see cref="DisplayListValidator"/> (every scope balanced, every resource ID
/// valid, no sub-list cycle) and its commands are whole scopes: the first command of a page range may be the <c>PushLayer</c> of the layer
/// to rasterize, a transform or clip scope, or a drawing command, but no command of the range may close a scope that the range did not
/// open, and none may stay open at its end. A range that starts inside a scope, ends before the matching <c>PopLayer</c> or begins at a
/// closing command is refused with an <see cref="ArgumentException"/> that names the command and the opcode. A sub-list request is checked
/// as a command stream of its own, because a sub-list that no command of the page reaches is not read by the validation of the page.
/// </para>
/// <para>
/// The bounds and the resolution of a request were checked when it was created (finite, not empty, greater than 0); the request is
/// immutable, so they are not checked again.
/// </para>
/// </remarks>
internal static class IslandRequestValidator
{
    /// <summary>Checks a request.</summary>
    /// <param name="request">The request.</param>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The display list is invalid (<see cref="DisplayListValidator"/>), or the commands of the request are not whole scopes.
    /// <see cref="ArgumentException.ParamName"/> is <c>request</c> for the second case.
    /// </exception>
    internal static void Validate(IslandRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        DisplayList page = request.Page;
        if (request.SubListId is null)
        {
            DisplayListValidator.Validate(page);
        }
        else
        {
            // The sub-list is read as a stream of its own, with the resources of the page; this also covers a sub-list that the page never draws.
            DisplayListValidator.Validate(request.Commands, request.Payloads, page.Resources, nameof(request));
        }

        CheckWholeScopes(request);
    }

    private static void CheckWholeScopes(IslandRequest request)
    {
        ReadOnlySpan<Command> commands = request.Commands;
        int depth = 0;
        for (int i = 0; i < commands.Length; i++)
        {
            Opcode opcode = commands[i].Opcode;
            if (IslandScopePrefix.IsOpening(opcode))
            {
                depth++;
            }
            else if (IslandScopePrefix.IsClosing(opcode) && --depth < 0)
            {
                throw new ArgumentException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The island's commands close a scope that they did not open: command {request.FirstCommand + i} is a {opcode}, and the range starts at command {request.FirstCommand}. Name the opening command of a scope, for example the PushLayer of the layer, and the range up to its closing command."),
                    nameof(request));
            }
        }

        if (depth > 0)
        {
            throw new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The island's commands {request.FirstCommand}..{request.FirstCommand + commands.Length} leave {depth} scope(s) open: the range must reach the closing command of every scope that it opens, for example the PopLayer that matches the PushLayer."),
                nameof(request));
        }
    }
}
