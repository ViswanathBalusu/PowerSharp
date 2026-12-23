// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Content;

/// <summary>
/// The states that <c>q</c> saved (ISO 32000-2 section 8.4.2, spec 31 FR-IMP-122). Each content stream has a part of the stack of its own, so a form can neither
/// restore the states of the content that paints it nor leave its own behind.
/// </summary>
internal sealed class GraphicsStateStack
{
    private readonly LimitGuard _guard;
    private readonly ImportLimit _limit;
    private readonly Stack<GraphicsState> _saved = new();
    private int _floor;

    /// <summary>Initializes a stack with the initial state.</summary>
    /// <param name="guard">The guard of the import.</param>
    /// <param name="limits">The limits of the import.</param>
    /// <param name="start">The state to start with, which is copied, or <see langword="null"/> for the initial one.</param>
    public GraphicsStateStack(LimitGuard guard, PdfImportLimits limits, GraphicsState? start = null)
    {
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(limits);
        _guard = guard;
        _limit = limits[PdfLimitKind.MaxGraphicsStateDepth];
        Current = start?.Clone() ?? new GraphicsState();
    }

    /// <summary>Gets the state that operators change.</summary>
    public GraphicsState Current { get; private set; }

    /// <summary>Gets the number of saved states.</summary>
    public int Depth => _saved.Count;

    /// <summary>Saves the state, <c>q</c>.</summary>
    /// <returns><see langword="false"/> when <see cref="PdfImportLimits.MaxGraphicsStateDepth"/> is reached (PS3119); the page ends there.</returns>
    public bool TrySave()
    {
        if (_guard.Check(_limit, (long)_saved.Count + 1) == LimitDecision.Clamp)
        {
            return false;
        }

        _saved.Push(Current.Clone());
        return true;
    }

    /// <summary>Restores the state that was saved last, <c>Q</c>. One that has nothing to restore in its content stream is ignored (PS3104).</summary>
    public void Restore()
    {
        if (_saved.Count > _floor)
        {
            Current = _saved.Pop();
        }
        else
        {
            _guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        }
    }

    /// <summary>Begins the content stream of a form: saves the state, whatever the limit is, because the depth of forms has its own.</summary>
    /// <returns>A mark for <see cref="Leave"/>.</returns>
    public int Enter()
    {
        int mark = _floor;
        _saved.Push(Current.Clone());
        _floor = _saved.Count;
        return mark;
    }

    /// <summary>Ends the content stream of a form and restores the state from before it.</summary>
    /// <param name="mark">The result of <see cref="Enter"/>.</param>
    public void Leave(int mark)
    {
        CloseOpen();
        _floor = mark;
        Current = _saved.Pop();
    }

    /// <summary>Restores the states that the content stream saved and did not restore (PS3104).</summary>
    public void CloseOpen()
    {
        if (_saved.Count > _floor)
        {
            _guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered, null, _saved.Count - _floor);
            while (_saved.Count > _floor)
            {
                Current = _saved.Pop();
            }
        }
    }
}
