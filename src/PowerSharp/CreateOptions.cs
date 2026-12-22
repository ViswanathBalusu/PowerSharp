// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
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
    /// Gets the diagnostics settings of the new presentation: the sink that receives the warnings of later edits, such as <c>PS0709</c> when a deleted shape retargets its comments
    /// (spec 07 FR-DOM-168, FR-DOM-263), with its severity filtering, caps and suppression. The default is <see cref="DiagnosticsOptions.Default"/>, which discards diagnostics.
    /// </summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;

    /// <summary>
    /// Gets how text is interpreted when the presentation itself does not say it, such as the language of text that declares none (spec 11 section 3.4, FR-TXT-140). The default is
    /// <see cref="TextOptions.Default"/>.
    /// </summary>
    public TextOptions Text { get; init; } = TextOptions.Default;

    /// <summary>
    /// Gets the stream of a PPTX, PPTM, POTX, POTM or flat XML file whose masters, layouts, theme and settings the new presentation takes instead of the default ones, or
    /// <see langword="null"/> (the default) (spec 07 FR-DOM-322). It is read from its current position to its end, is not disposed and may be closed after <c>Create</c>. Its document
    /// properties are not taken.
    /// </summary>
    public Stream? Template { get; init; }

    /// <summary>
    /// Gets a value that tells whether the new presentation also takes the slides of <see cref="Template"/>, with their sections and custom shows. The default is <see langword="false"/>.
    /// </summary>
    public bool KeepSlides { get; init; }

    /// <summary>
    /// Gets the texts that replace the English prompts of the default master and layouts, or <see langword="null"/> (the default) (spec 07 FR-DOM-323). They have no effect with a
    /// <see cref="Template"/>, which has prompts of its own.
    /// </summary>
    public PlaceholderPromptTexts? PromptTexts { get; init; }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="TimeProvider"/>, <see cref="Charts"/>, <see cref="History"/>, <see cref="Diagnostics"/>, <see cref="OperationLog"/> or <see cref="Text"/> is <see langword="null"/>, a composed options value is invalid, or
    /// <see cref="Template"/> cannot be read.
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

        RequireNotNull(Diagnostics, nameof(Diagnostics));
        try
        {
            Diagnostics.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Diagnostics), "Diagnostics is invalid: " + exception.Message);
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

        if (Template is { CanRead: false })
        {
            ThrowInvalid(nameof(Template), "Template must be a stream that can be read.");
        }

        if (PromptTexts is not null)
        {
            RequireNotNull(PromptTexts.MasterTextLevels, nameof(PromptTexts));
        }
    }
}
