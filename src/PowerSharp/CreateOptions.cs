// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Spreadsheet;

namespace PowerSharp;

/// <summary>
/// Options of <c>Presentation.Create</c> (spec 07 section 4.17).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. Shared settings are composed from the
/// options types of <c>PowerSharp.Primitives</c> and are validated by <see cref="Validate"/>.
/// </para>
/// </remarks>
public sealed record CreateOptions : OptionsBase
{
    /// <summary>
    /// Gets the clock of the new presentation: <c>Create</c> takes the creation timestamp and the identifier
    /// seed from it (spec 07 FR-DOM-188). Tests pass a fixed provider. The default is
    /// <see cref="System.TimeProvider.System"/>.
    /// </summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets the seed of the deterministic identifiers of the new presentation: section, comment and field GUIDs and
    /// page creation IDs (spec 07 section 6.10, FR-DOM-006, FR-DOM-150). When <see langword="null"/> (the default) the
    /// seed is derived from the UTC ticks of <see cref="TimeProvider"/>, so a fixed provider gives a fixed seed. Pass a
    /// value to reproduce the identifiers of an earlier run.
    /// </summary>
    public Guid? IdSeed { get; init; }

    /// <summary>
    /// Gets the options of the workbooks behind the charts of the new presentation: whether a missing workbook is rebuilt from the chart caches, the culture of number formatting,
    /// when formulas recalculate and the limits of a workbook (spec 16 section 3.19, IR-CHM-005). The default is <see cref="ChartWorkbookOptions.Default"/>.
    /// </summary>
    public ChartWorkbookOptions Charts { get; init; } = ChartWorkbookOptions.Default;

    /// <summary>
    /// Gets a value that tells whether the new presentation records the batches applied to it as reversible change sets for
    /// <c>Undo</c>, <c>Redo</c> and checkpoints (spec 38 section 6.5, FR-AIX-040). The default is <see langword="false"/>.
    /// </summary>
    public bool EnableHistory { get; init; }

    /// <summary>
    /// Gets the settings of the history, in effect when <see cref="EnableHistory"/> is <see langword="true"/>: the most memory its change
    /// sets may hold (spec 38 section 6.5, FR-AIX-152). The default is <see cref="HistoryOptions.Default"/>. It is validated even when
    /// history is off.
    /// </summary>
    public HistoryOptions History { get; init; } = HistoryOptions.Default;

    /// <summary>
    /// Gets a value that tells whether the new presentation records each batch of operations that the operations engine applies to it in an
    /// operation log, <c>Presentation.OperationLog</c> (spec 40 FR-ENH-260). The default is <see langword="false"/>. Timestamps come from
    /// <see cref="TimeProvider"/>.
    /// </summary>
    public bool EnableOperationLog { get; init; }

    /// <summary>
    /// Gets the settings of the operation log, in effect when <see cref="EnableOperationLog"/> is <see langword="true"/>: the actor that an
    /// entry records when the caller gave none (spec 40 FR-ENH-260). The default is <see cref="OperationLogOptions.Default"/>. It is validated
    /// even when the log is off.
    /// </summary>
    public OperationLogOptions OperationLog { get; init; } = OperationLogOptions.Default;

    /// <summary>
    /// Gets how text is interpreted when the presentation itself does not say it, such as the language of text that declares none (spec 11 section 3.4, FR-TXT-140). The default is
    /// <see cref="TextOptions.Default"/>.
    /// </summary>
    public TextOptions Text { get; init; } = TextOptions.Default;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="TimeProvider"/>, <see cref="Charts"/>, <see cref="History"/>, <see cref="OperationLog"/> or <see cref="Text"/> is <see langword="null"/>, or a composed options value is invalid.
    /// </exception>
    public override void Validate()
    {
        RequireNotNull(TimeProvider, nameof(TimeProvider));
        RequireNotNull(Charts, nameof(Charts));
        RequireNotNull(History, nameof(History));
        try
        {
            History.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(History), "History is invalid: " + exception.Message);
        }

        RequireNotNull(Text, nameof(Text));
        try
        {
            Text.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Text), "Text is invalid: " + exception.Message);
        }

        RequireNotNull(OperationLog, nameof(OperationLog));
        try
        {
            OperationLog.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(OperationLog), "OperationLog is invalid: " + exception.Message);
        }
    }
}
