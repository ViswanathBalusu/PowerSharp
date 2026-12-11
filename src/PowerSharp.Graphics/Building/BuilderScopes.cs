// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Commands;

namespace PowerSharp.Graphics.Building;

/// <summary>
/// A scope that a <see cref="DisplayListBuilder"/> opened for a <c>using</c> statement and closes when it is disposed
/// (FR-DLS-012).
/// </summary>
/// <remarks>
/// <para>
/// Created by <see cref="DisplayListBuilder.Transform"/>, <see cref="DisplayListBuilder.Clip"/>,
/// <see cref="DisplayListBuilder.ClipGlyphs"/>, <see cref="DisplayListBuilder.Layer"/>, <see cref="DisplayListBuilder.Tag"/>,
/// <see cref="DisplayListBuilder.Artifact"/> and <see cref="DisplayListBuilder.Element"/>. Disposing records the matching closing
/// command. Disposing throws <see cref="InvalidOperationException"/> when a scope opened inside this one is still open, or when
/// the scope was already closed, so the mistake is reported where it happens. Nested <c>using</c> statements dispose in the
/// right order. The default value is a scope that does nothing.
/// </para>
/// <para>This is a <see langword="ref struct"/>: it cannot be stored in a field, captured by a lambda or used across an <see langword="await"/>.</para>
/// </remarks>
public readonly ref struct BuilderScope
{
    private readonly DisplayListBuilder? _builder;
    private readonly Opcode _opening;
    private readonly int _commandIndex;
    private readonly int _depth;

    internal BuilderScope(DisplayListBuilder builder, Opcode opening, int commandIndex, int depth)
    {
        _builder = builder;
        _opening = opening;
        _commandIndex = commandIndex;
        _depth = depth;
    }

    /// <summary>Records the command that closes the scope.</summary>
    /// <exception cref="InvalidOperationException">
    /// A scope opened inside this one is still open, or this scope was already closed.
    /// </exception>
    public void Dispose()
    {
        _builder?.CloseScope(_opening, _commandIndex, _depth);
    }
}
