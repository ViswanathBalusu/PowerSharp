// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using PowerSharp.AgentInterface;

namespace PowerSharp.Disclosure;

/// <summary>What a model did to an element. The values never change, because they are written into files.</summary>
public enum AiChangeKind
{
    /// <summary>The model made the slide, the shape or its text.</summary>
    Generated = 0,

    /// <summary>The model changed a slide, a shape or a text that was there.</summary>
    Edited = 1,

    /// <summary>The model made the pixels of the picture. A text about a picture, such as its alternative text, is <see cref="Generated"/>.</summary>
    ImageGenerated = 2,

    /// <summary>The model changed the pixels of the picture.</summary>
    ImageEdited = 3,
}

/// <summary>One element that a model made or changed.</summary>
/// <param name="Ref">The slide, notes page or shape.</param>
/// <param name="Kind">What the model did to it.</param>
public sealed record AiChange(ElementRef Ref, AiChangeKind Kind);

/// <summary>What one run of a model changed in a presentation: which feature, which model, when, and which elements (spec 40 FR-ENH-163, spec 39 FR-AIS-207).</summary>
public sealed class AiChangeSet
{
    /// <summary>The most characters of a feature name and of a model ID.</summary>
    public const int MaxNameLength = 256;

    /// <summary>Creates a change set.</summary>
    /// <param name="feature">The name of the feature, such as <c>generateDeck</c>.</param>
    /// <param name="modelId">The ID of the model as the client reports it.</param>
    /// <param name="time">When the change was made; it is kept in UTC.</param>
    /// <param name="changes">The changed elements. The same change is kept once.</param>
    /// <exception cref="ArgumentException">A name is empty, longer than <see cref="MaxNameLength"/> or has control characters or unpaired surrogates, or a change is <see langword="null"/> or has an undefined kind.</exception>
    public AiChangeSet(string feature, string modelId, DateTimeOffset time, IEnumerable<AiChange> changes)
    {
        RequireName(feature, nameof(feature));
        RequireName(modelId, nameof(modelId));
        ArgumentNullException.ThrowIfNull(changes);
        AiChange[] items = [.. changes.Distinct()];
        if (Array.Exists(items, static item => item?.Ref is null || !Enum.IsDefined(item.Kind)))
        {
            throw new ArgumentException("A change needs a ref and a defined kind.", nameof(changes));
        }

        Feature = feature;
        ModelId = modelId;
        Time = time.ToUniversalTime();
        Changes = new ReadOnlyCollection<AiChange>(items);
    }

    /// <summary>Gets the name of the feature.</summary>
    public string Feature { get; }

    /// <summary>Gets the ID of the model.</summary>
    public string ModelId { get; }

    /// <summary>Gets when the change was made, in UTC.</summary>
    public DateTimeOffset Time { get; }

    /// <summary>Gets the changed elements.</summary>
    public IReadOnlyList<AiChange> Changes { get; }

    /// <summary>Tells whether a text can be a name: it goes into XML.</summary>
    /// <param name="name">The text.</param>
    /// <returns>The answer.</returns>
    internal static bool IsName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > MaxNameLength)
        {
            return false;
        }

        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (char.IsControl(c) || c is '\uFFFE' or '\uFFFF' || char.IsLowSurrogate(c) || (char.IsHighSurrogate(c) && (i + 1 == name.Length || !char.IsLowSurrogate(name[++i]))))
            {
                return false;
            }
        }

        return true;
    }

    private static void RequireName(string name, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(name, parameterName);
        if (!IsName(name))
        {
            throw new ArgumentException("The name must have 1 to 256 characters without control characters and unpaired surrogates.", parameterName);
        }
    }
}
