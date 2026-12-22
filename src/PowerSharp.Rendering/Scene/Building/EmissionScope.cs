// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using PowerSharp.Graphics.Building;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Guards the scopes of a builder: disposing it closes every scope that was opened since, also after an exception, so that an element cannot
/// change what its next sibling is drawn in (FR-SCN-512).
/// </summary>
internal readonly ref struct EmissionScope : IDisposable
{
    private readonly DisplayListBuilder _builder;
    private readonly int _depth;

    private EmissionScope(DisplayListBuilder builder, int depth)
    {
        _builder = builder;
        _depth = depth;
    }

    /// <summary>Guards the scopes that are opened from here on.</summary>
    internal static EmissionScope Open(DisplayListBuilder builder)
    {
        return new EmissionScope(builder, builder.ScopeDepth);
    }

    /// <summary>Opens the marker of an element and guards it with everything inside.</summary>
    internal static EmissionScope OpenElement(DisplayListBuilder builder, string elementRef)
    {
        var scope = new EmissionScope(builder, builder.ScopeDepth);
        builder.BeginElement(elementRef);
        return scope;
    }

    /// <summary>Checks, in debug builds, that code which ran without an exception closed what it opened.</summary>
    [Conditional("DEBUG")]
    internal void AssertBalanced()
    {
        Debug.Assert(_builder.ScopeDepth == _depth, "An element part left a scope open.");
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _builder.CloseScopesTo(_depth);
    }
}
