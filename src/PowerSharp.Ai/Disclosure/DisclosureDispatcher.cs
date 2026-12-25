// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Disclosure;
using PowerSharp.Formats;

namespace PowerSharp.Ai;

/// <summary>
/// Makes the changes of a feature and tells the hook of them in one transaction (spec 39 FR-AIS-207, T39.15.02): either the presentation has the changes and their marks, or
/// neither. Every feature that changes a presentation goes through it.
/// </summary>
internal static class DisclosureDispatcher
{
    /// <summary>Makes the changes and reports them.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="feature">The name of the feature.</param>
    /// <param name="reportedModelId">The model ID of the response, or <see langword="null"/>.</param>
    /// <param name="options">The options of the run.</param>
    /// <param name="apply">Makes the changes and lists them.</param>
    /// <returns>The records for the result of the feature; none when nothing changed, and the hook is then not called.</returns>
    internal static IReadOnlyList<AiChangeRecord> Run(Presentation presentation, string feature, string? reportedModelId, AiFeatureOptions options, Func<Presentation, IEnumerable<AiChange>> apply)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(apply);
        return ImportTransaction.Run(presentation, _ => Tell(presentation, feature, reportedModelId, options, apply(presentation)));
    }

    /// <summary>Reports changes that were just made, in the transaction that is open.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="feature">The name of the feature.</param>
    /// <param name="reportedModelId">The model ID of the response, or <see langword="null"/>.</param>
    /// <param name="options">The options of the run.</param>
    /// <param name="changes">The changes.</param>
    /// <returns>The records.</returns>
    internal static IReadOnlyList<AiChangeRecord> Tell(Presentation presentation, string feature, string? reportedModelId, AiFeatureOptions options, IEnumerable<AiChange> changes)
    {
        AiChangeSet set = AiChangeRecords.CreateSet(feature, reportedModelId, options, changes);
        if (set.Changes.Count == 0)
        {
            return [];
        }

        if (!options.DryRun)
        {
            options.Disclosure?.OnChanged(presentation, set);
        }

        return AiChangeRecords.ToRecords(set);
    }
}
