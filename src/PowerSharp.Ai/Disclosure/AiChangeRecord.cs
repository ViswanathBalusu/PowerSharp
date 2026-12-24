// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Disclosure;

namespace PowerSharp.Ai;

/// <summary>One change that a model-powered feature made (spec 39 FR-AIS-207, T39.15.01).</summary>
/// <param name="Ref">The changed element.</param>
/// <param name="Kind">What the model did to it.</param>
/// <param name="Feature">The name of the feature.</param>
/// <param name="ModelId">The ID of the model that answered, as its client reports it.</param>
/// <param name="Time">When the change was made, in UTC, by <see cref="AiFeatureOptions.TimeProvider"/>.</param>
public sealed record AiChangeRecord(ElementRef Ref, AiChangeKind Kind, string Feature, string ModelId, DateTimeOffset Time);

/// <summary>Makes the change set and the records of a run.</summary>
internal static class AiChangeRecords
{
    /// <summary>What stands for the ID when neither the client nor the caller names the model.</summary>
    internal const string UnknownModel = "unknown";

    /// <summary>Makes the change set of a run.</summary>
    /// <param name="feature">The name of the feature.</param>
    /// <param name="reportedModelId">The ID that the response reports, which goes before the one that was asked for.</param>
    /// <param name="options">The options of the run.</param>
    /// <param name="changes">The changes.</param>
    /// <returns>The change set.</returns>
    internal static AiChangeSet CreateSet(string feature, string? reportedModelId, AiFeatureOptions options, IEnumerable<AiChange> changes)
    {
        return CreateSet(feature, [reportedModelId, options.ModelId, options.ChatOptions?.ModelId], options.TimeProvider.GetUtcNow(), changes);
    }

    /// <summary>Makes a change set.</summary>
    /// <param name="feature">The name of the feature.</param>
    /// <param name="modelIds">What is known of the ID of the model, the best first. The first one that is a name counts.</param>
    /// <param name="time">When the change was made.</param>
    /// <param name="changes">The changes.</param>
    /// <returns>The change set.</returns>
    internal static AiChangeSet CreateSet(string feature, IEnumerable<string?> modelIds, DateTimeOffset time, IEnumerable<AiChange> changes)
    {
        return new AiChangeSet(feature, modelIds.Select(Clean).FirstOrDefault(static id => id is not null) ?? UnknownModel, time, changes);
    }

    /// <summary>Lists the records of a change set, one for each changed element and kind.</summary>
    /// <param name="set">The change set.</param>
    /// <returns>The records.</returns>
    internal static IReadOnlyList<AiChangeRecord> ToRecords(AiChangeSet set)
    {
        return [.. set.Changes.Select(change => new AiChangeRecord(change.Ref, change.Kind, set.Feature, set.ModelId, set.Time))];
    }

    // The ID comes from a service. It goes into files, so what no name can have is left out and it is cut at the longest name.
    private static string? Clean(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        var text = new StringBuilder();
        foreach (Rune rune in id.EnumerateRunes())
        {
            if (Rune.IsControl(rune) || rune == Rune.ReplacementChar || rune.Value is 0xFFFE or 0xFFFF)
            {
                continue;
            }

            if (text.Length + rune.Utf16SequenceLength > AiChangeSet.MaxNameLength)
            {
                break;
            }

            _ = text.Append(rune.ToString());
        }

        string clean = text.ToString().Trim();
        return clean.Length == 0 ? null : clean;
    }
}
