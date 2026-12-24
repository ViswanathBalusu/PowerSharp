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
        return ImportTransaction.Run<IReadOnlyList<AiChangeRecord>>(presentation, _ =>
        {
            AiChangeSet set = AiChangeRecords.CreateSet(feature, reportedModelId, options, apply(presentation));
            if (set.Changes.Count == 0)
            {
                return [];
            }

            options.Disclosure?.OnChanged(presentation, set);
            return AiChangeRecords.ToRecords(set);
        });
    }
}
