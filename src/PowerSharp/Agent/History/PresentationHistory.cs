// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.AgentInterface.History;

/// <summary>
/// The undo and redo history of one presentation (spec 38 section 6.5, FR-AIX-040), available as <c>Presentation.History</c> when the
/// presentation was created or loaded with <c>EnableHistory</c>.
/// </summary>
/// <remarks>
/// <para>
/// This type is the holder that belongs to the presentation for its whole life: it carries the <see cref="Options"/> that were in effect when
/// history was enabled, and the change sets, undo, redo and checkpoints that later work in section 6.5 adds to it. History is in memory
/// only (D-128) and is bounded by <see cref="MaxBytes"/>.
/// </para>
/// </remarks>
public sealed class PresentationHistory
{
    internal PresentationHistory(Presentation presentation, HistoryOptions options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        Presentation = presentation;
        Options = options;
    }

    /// <summary>Gets the settings the history was enabled with.</summary>
    public HistoryOptions Options { get; }

    /// <summary>Gets the most memory that the change sets of the history may hold, in bytes: <see cref="HistoryOptions.MaxBytes"/> of <see cref="Options"/>.</summary>
    public long MaxBytes => Options.MaxBytes;

    /// <summary>Gets the presentation that the history belongs to.</summary>
    internal Presentation Presentation { get; }
}
