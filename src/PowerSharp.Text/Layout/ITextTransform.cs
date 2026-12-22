// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Text.Layout;

/// <summary>
/// Changes the text that is laid out without changing the presentation, for example to longer pseudo-localized text that shows which boxes
/// overflow (FR-LYT-210). All results of the layout still refer to the text of the presentation.
/// </summary>
/// <remarks>The same text must always give the same result, because identical input gives identical layouts.</remarks>
public interface ITextTransform
{
    /// <summary>Transforms the text of one run or field, before capitals are applied.</summary>
    /// <param name="text">The text.</param>
    /// <param name="language">The BCP 47 tag of its language.</param>
    /// <returns>The text to lay out and where each of its characters comes from.</returns>
    TransformedText Transform(string text, string language);
}

/// <summary>The result of an <see cref="ITextTransform"/>.</summary>
public sealed class TransformedText
{
    private readonly int[] _sourceOffsets;

    /// <summary>Initializes a result.</summary>
    /// <param name="text">The text to lay out.</param>
    /// <param name="sourceOffsets">
    /// For each UTF-16 code unit of <paramref name="text"/> the index of the code unit of the original text that it stands for. The offsets
    /// never decrease. A character that is added has the offset of a neighbour.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">There are not as many offsets as code units, or an offset is negative or less than the one before it.</exception>
    public TransformedText(string text, IReadOnlyList<int> sourceOffsets)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(sourceOffsets);
        if (sourceOffsets.Count != text.Length)
        {
            throw new ArgumentException("There must be one source offset for each UTF-16 code unit of the text.", nameof(sourceOffsets));
        }

        int previous = 0;
        _sourceOffsets = new int[text.Length];
        for (int i = 0; i < _sourceOffsets.Length; i++)
        {
            int offset = sourceOffsets[i];
            if (offset < previous)
            {
                throw new ArgumentException("The source offsets must not be negative or decrease.", nameof(sourceOffsets));
            }

            _sourceOffsets[i] = offset;
            previous = offset;
        }

        Text = text;
    }

    /// <summary>Gets the text to lay out.</summary>
    public string Text { get; }

    /// <summary>Gets for each UTF-16 code unit of <see cref="Text"/> the index of the code unit of the original text that it stands for.</summary>
    public IReadOnlyList<int> SourceOffsets => _sourceOffsets;

    /// <summary>Creates the offset map; offsets after the end of the original text become those of its last character.</summary>
    internal OffsetMap CreateMap(int sourceLength)
    {
        int[] sources = new int[_sourceOffsets.Length + 1];
        for (int i = 0; i < _sourceOffsets.Length; i++)
        {
            sources[i] = Math.Min(_sourceOffsets[i], Math.Max(0, sourceLength - 1));
        }

        sources[^1] = sourceLength;
        return new OffsetMap(sources);
    }

    /// <summary>Joins the map of a change that was applied to the transformed text with the map of the transform.</summary>
    internal static OffsetMap Join(OffsetMap transform, OffsetMap? change)
    {
        if (change is null)
        {
            return transform;
        }

        int[] sources = new int[change.Length + 1];
        for (int i = 0; i < sources.Length; i++)
        {
            sources[i] = transform[change[i]];
        }

        return new OffsetMap(sources);
    }
}
