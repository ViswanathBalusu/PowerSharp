// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.History;

namespace PowerSharp;

// The operation log of the presentation (spec 40 EN-14, FR-ENH-260, T40.30.01): opt-in through CreateOptions.EnableOperationLog and
// LoadOptions.EnableOperationLog; the operations engine reports each batch it applied to the recorder.
public sealed partial class Presentation
{
    private OperationLogRecorder? _operationLog;

    /// <summary>
    /// Gets the entries of the operation log, the oldest first: one for each batch of operations that the operations engine applied to the
    /// presentation since the log was turned on, with its time, actor, versions and operations (spec 40 FR-ENH-260). The log is on when the
    /// presentation was created with <see cref="CreateOptions.EnableOperationLog"/> or loaded with <see cref="LoadOptions.EnableOperationLog"/>;
    /// otherwise the list is empty. The list is live: it follows the log as batches are applied. When the log is removed (<see cref="PowerSharp.Sanitization.SanitizeCategory.OperationLog"/>
    /// or a redaction), a new one begins: get the list again, the old one stays as it was. The numbers of the entries go on, so that the gap can be seen.
    /// </summary>
    public IReadOnlyList<OperationLogEntry> OperationLog => _operationLog?.Entries ?? [];

    /// <summary>Gets the recorder of the operation log, or <see langword="null"/> when the log is off.</summary>
    internal OperationLogRecorder? OperationLogRecorder => _operationLog;

    /// <summary>Turns the operation log on. A log that is already on is replaced by an empty one.</summary>
    /// <param name="options">The settings of the log.</param>
    /// <param name="clock">The clock of the timestamps.</param>
    /// <returns>The recorder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="clock"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid.</exception>
    internal OperationLogRecorder EnableOperationLog(OperationLogOptions options, TimeProvider clock)
    {
        var recorder = new OperationLogRecorder(options, clock);
        _operationLog = recorder;
        return recorder;
    }

    /// <summary>Tells whether the presentation has an operation log: entries in memory or a part of the source package that a save would keep.</summary>
    internal bool HasOperationLog => OperationLog.Count > 0 || EmbeddedOperationLogPart.Find(this).Count > 0;

    /// <summary>
    /// Removes the operation log (FR-ENH-263): the part of the source package and the entries in memory. The recording goes on in an empty log, and a transaction can take the removal back.
    /// The operations engine does not record the batch that did it, because its operations and its actor would bring back what was removed.
    /// </summary>
    internal void RemoveOperationLog()
    {
        RemovePreservedParts([.. EmbeddedOperationLogPart.Find(this).Select(static part => part.Name)]);
        if (_operationLog is not { Entries.Count: > 0 } recorder)
        {
            return;
        }

        using var mutation = MutationScope.Begin(_versionStamp);
        if (_versionStamp.Journal is { } journal)
        {
            journal.OnFieldChanging(this, ref _operationLog);
            _versionStamp.MarkJournaled();
        }

        _operationLog = recorder.Restart();
        _versionStamp.Record(ChangeKind.Property, this, null);
    }
}
