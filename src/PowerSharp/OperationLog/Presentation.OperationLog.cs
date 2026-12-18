// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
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
    /// otherwise the list is empty. The list is live: it follows the log as batches are applied.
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
}
