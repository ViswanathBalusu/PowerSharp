// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Enhancements;
using PowerSharp.Primitives;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Provenance.Embedding;

/// <summary>The settings for putting a manifest into a file or beside it (spec 40 FR-ENH-161, FR-ENH-162).</summary>
public sealed record ProvenanceEmbeddingOptions : OptionsBase
{
    /// <summary>Gets the options with their default values.</summary>
    public static ProvenanceEmbeddingOptions Default { get; } = new();

    /// <summary>Gets the clock for actions without a time. Pass a fixed one for the same claim in every run.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets the caller's time-stamp client, or <see langword="null"/> (the default) for none. Without it nothing opens a connection.
    /// </summary>
    public ITimestampClient? TimestampClient { get; init; }

    /// <summary>
    /// Gets the bytes to reserve for the manifest store, or <see langword="null"/> (the default) to measure them. The space that is left over is filled with zeros. Set it when a time-stamp token
    /// or the signature of a key vault is larger than usual.
    /// </summary>
    public int? ReservedSize { get; init; }

    /// <summary>
    /// Gets a manifest store that belongs to the file and does not lie inside it, such as a sidecar, or empty. Like a manifest inside the file it becomes an ingredient of the new one.
    /// </summary>
    public ReadOnlyMemory<byte> ParentManifest { get; init; }

    /// <summary>Gets the limits for the manifest that the file already has and for the new one: <see cref="EnhancementLimits.MaxManifestBytes"/>, the nesting depth and the box count.</summary>
    public EnhancementLimits Limits { get; init; } = new();

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(TimeProvider, nameof(TimeProvider));
        RequireNotNull(Limits, nameof(Limits));
        if (ReservedSize is { } size)
        {
            RequireAtLeast(size, 1, nameof(ReservedSize));
        }
    }
}
