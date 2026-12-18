// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.AgentInterface.History;

/// <summary>
/// The settings of the undo and redo history of a presentation (spec 38 section 6.5, FR-AIX-040, FR-AIX-152). History is opt-in:
/// <see cref="CreateOptions.EnableHistory"/> and <see cref="LoadOptions.EnableHistory"/> turn it on, and the <c>History</c> member of
/// those options carries these settings.
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. History lives in memory only and is not saved with the document
/// (spec 38 open question 2, D-128). When the change sets that it holds need more than <see cref="MaxBytes"/>, the oldest are discarded.
/// </para>
/// </remarks>
public sealed record HistoryOptions : OptionsBase
{
    /// <summary>The default of <see cref="MaxBytes"/>: 64 MiB.</summary>
    public const long DefaultMaxBytes = 64L * 1024 * 1024;

    /// <summary>Gets the options of history that sets nothing: <see cref="MaxBytes"/> is <see cref="DefaultMaxBytes"/>.</summary>
    public static HistoryOptions Default { get; } = new();

    /// <summary>
    /// Gets the most memory that the change sets of the history may hold, in bytes (FR-AIX-152). The default is <see cref="DefaultMaxBytes"/>.
    /// When recording a change set takes the history above it, the oldest change sets are discarded with a diagnostic until it fits again.
    /// The value must be at least 1.
    /// </summary>
    public long MaxBytes { get; init; } = DefaultMaxBytes;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><see cref="MaxBytes"/> is less than 1.</exception>
    public override void Validate()
    {
        RequireAtLeast(MaxBytes, 1, nameof(MaxBytes));
    }
}
