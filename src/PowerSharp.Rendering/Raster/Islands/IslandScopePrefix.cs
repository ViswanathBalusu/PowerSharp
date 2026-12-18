// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;

namespace PowerSharp.Rendering.Raster.Islands;

/// <summary>
/// The scopes of a page that are open around a command: the transforms, clips and element annotations that an island replays before its
/// own commands so that they draw under the same transform and clip as on the page (spec 25 section 4.11, FR-RAS-260, T25.06.01).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Collect"/> walks the commands before the first command of the island once, keeping every scope that is open, and keeps
/// those that carry state that the commands inside see: <c>PushTransform</c>, <c>PushClip</c>, <c>PushClipGlyphs</c> and
/// <c>BeginElement</c> (which only names the element of the diagnostics). A layer around the island is not part of it: the island is the
/// subtree of its own layer, and an enclosing layer would change what the subtree looks like on the page only by compositing it (opacity,
/// blend mode, effects and mask of the enclosing layer apply to the page, not to the island). Tags and artifacts draw nothing.
/// </para>
/// <para>
/// The indices live in an array rented from <see cref="ArrayPool{T}.Shared"/>, which <see cref="Dispose"/> returns. The page must be
/// balanced (<see cref="PowerSharp.Rendering.Raster.Execution.DisplayListValidator"/> checks it before), so a closing command always closes the innermost open scope.
/// </para>
/// </remarks>
internal readonly struct IslandScopePrefix : IDisposable
{
    private const int InitialCapacity = 16;

    private readonly int[]? _indices;
    private readonly int _count;

    private IslandScopePrefix(int[]? indices, int count)
    {
        _indices = indices;
        _count = count;
    }

    /// <summary>Gets the indices of the opening commands to replay, in drawing order.</summary>
    internal ReadOnlySpan<int> Indices => _indices is null ? default : _indices.AsSpan(0, _count);

    /// <summary>Finds the scopes of a page that are open before a command.</summary>
    /// <param name="page">The page, validated by the caller.</param>
    /// <param name="first">The index of the command; the scopes that are open before it are found. 0 gives no scopes.</param>
    /// <returns>The scopes to replay; dispose it when the replay is done.</returns>
    internal static IslandScopePrefix Collect(DisplayList page, int first)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (first <= 0)
        {
            return default;
        }

        ReadOnlySpan<Command> commands = page.Commands;
        int[] open = ArrayPool<int>.Shared.Rent(InitialCapacity);
        int depth = 0;
        try
        {
            for (int i = 0; i < first; i++)
            {
                Opcode opcode = commands[i].Opcode;
                if (IsOpening(opcode))
                {
                    if (depth == open.Length)
                    {
                        int[] larger = ArrayPool<int>.Shared.Rent(checked(open.Length * 2));
                        Array.Copy(open, larger, depth);
                        ArrayPool<int>.Shared.Return(open);
                        open = larger;
                    }

                    open[depth++] = i;
                }
                else if (IsClosing(opcode) && depth > 0)
                {
                    depth--;
                }
            }

            // Keep what carries state, in place: the survivors are in drawing order and never more than the scopes that are open.
            int kept = 0;
            for (int i = 0; i < depth; i++)
            {
                if (commands[open[i]].Opcode is Opcode.PushTransform or Opcode.PushClip or Opcode.PushClipGlyphs or Opcode.BeginElement)
                {
                    open[kept++] = open[i];
                }
            }

            return new IslandScopePrefix(open, kept);
        }
        catch
        {
            ArrayPool<int>.Shared.Return(open);
            throw;
        }
    }

    /// <summary>Tells whether an opcode opens a scope.</summary>
    /// <param name="opcode">The opcode.</param>
    /// <returns><see langword="true"/> for the seven opening opcodes.</returns>
    internal static bool IsOpening(Opcode opcode)
    {
        return opcode is Opcode.PushTransform or Opcode.PushClip or Opcode.PushClipGlyphs or Opcode.PushLayer
            or Opcode.BeginTag or Opcode.BeginArtifact or Opcode.BeginElement;
    }

    /// <summary>Tells whether an opcode closes a scope.</summary>
    /// <param name="opcode">The opcode.</param>
    /// <returns><see langword="true"/> for the six closing opcodes.</returns>
    internal static bool IsClosing(Opcode opcode)
    {
        return opcode is Opcode.PopTransform or Opcode.PopClip or Opcode.PopLayer
            or Opcode.EndTag or Opcode.EndArtifact or Opcode.EndElement;
    }

    /// <summary>Returns the array of the indices to the pool.</summary>
    public void Dispose()
    {
        if (_indices is not null)
        {
            ArrayPool<int>.Shared.Return(_indices);
        }
    }
}
