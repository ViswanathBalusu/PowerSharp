// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.History;

namespace PowerSharp.AgentInterface;

/// <summary>
/// An explicit scope that makes everything done to the presentation while it is open one <see cref="ChangeSet"/> (spec 38 section 6.5,
/// FR-AIX-150). Begin it with <see cref="PresentationHistory.BeginChangeSet"/>; end it with <see cref="End"/> or by disposing it.
/// </summary>
/// <remarks>
/// <para>
/// Without a scope, history records each public mutating call as its own change set. A scope joins the mutating calls made inside it, and the
/// batches of operations applied inside it, into one step, so that one undo takes them back together. Scopes nest: an inner scope joins the
/// set of the outermost one, and the set is recorded when the last open scope ends. The scope changes nothing in the presentation and cannot
/// roll it back.
/// </para>
/// <para>
/// Like every mutation of a presentation, a scope is single-threaded (spec 01 section 8): begin it, use the presentation and end it on one thread.
/// </para>
/// </remarks>
public sealed class ChangeSetScope : IDisposable
{
    private readonly PresentationHistory _history;
    private bool _isOpen = true;

    internal ChangeSetScope(PresentationHistory history, string? label)
    {
        _history = history;
        Label = label;
    }

    /// <summary>Gets the label the scope was begun with, or <see langword="null"/>.</summary>
    public string? Label { get; }

    /// <summary>Gets a value indicating whether the scope is open: it has not been ended or disposed.</summary>
    public bool IsOpen => _isOpen;

    /// <summary>
    /// Ends the scope. When it is the last open scope and the presentation changed while scopes were open, the changes are recorded as one
    /// change set, labeled with the label of the outermost scope. Ending a scope that is ended already does nothing.
    /// </summary>
    /// <returns>
    /// The change set that was recorded, or <see langword="null"/> when this scope is nested inside another that is still open, when nothing changed,
    /// when the scope was ended already, or when history was turned off or replaced meanwhile. A set larger than <see cref="HistoryOptions.MaxBytes"/>
    /// is recorded and discarded at once; it is still returned.
    /// </returns>
    public ChangeSet? End()
    {
        if (!_isOpen)
        {
            return null;
        }

        _isOpen = false;
        return _history.EndScope();
    }

    /// <summary>Ends the scope like <see cref="End"/>.</summary>
    public void Dispose()
    {
        _ = End();
    }
}
