// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Building;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The markers around the segments of a line (FR-SCN-501, spec 24 section 6.20): one of the run, in it one of the word and in that one of the letter. Neighbors
/// share those that they have in common.
/// </summary>
internal sealed class TextUnitScope(DisplayListBuilder builder, TextElementMarkers? markers, int paragraph) : IDisposable
{
    private readonly int _outside = builder.ScopeDepth;
    private TextUnit? _unit;
    private int _inRun;
    private int _inWord;

    /// <summary>Goes to a unit.</summary>
    internal void Enter(TextUnit unit)
    {
        if (markers is null)
        {
            return;
        }

        if (_unit?.Item != unit.Item)
        {
            builder.CloseScopesTo(_outside);
            builder.BeginElement(markers.GetItem(paragraph, unit.Item));
            _inRun = builder.ScopeDepth;
            BeginWord(unit);
        }
        else if (!Equals(_unit.Word, unit.Word))
        {
            builder.CloseScopesTo(_inRun);
            BeginWord(unit);
        }
        else
        {
            builder.CloseScopesTo(_inWord);
        }

        if (unit.Letter is { } letter)
        {
            builder.BeginElement(markers.GetRange(paragraph, letter));
        }

        _unit = unit;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        builder.CloseScopesTo(_outside);
    }

    private void BeginWord(TextUnit unit)
    {
        if (markers is not null && unit.Word is { } word)
        {
            builder.BeginElement(markers.GetRange(paragraph, word));
        }

        _inWord = builder.ScopeDepth;
    }
}
