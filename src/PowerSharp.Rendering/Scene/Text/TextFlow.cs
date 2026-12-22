// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Building;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The scopes around the paragraphs and runs of a text while its lines are drawn: structure elements (FR-SCN-404) outside, element markers
/// (FR-SCN-501) inside. They draw nothing and change nothing of the order in which the text is drawn.
/// </summary>
internal sealed class TextFlow : IDisposable
{
    private readonly ElementContext _element;
    private readonly DisplayListBuilder _builder;
    private readonly TextElementMarkers? _markers;
    private readonly TextStructureTagger? _tags;
    private readonly int _depth;
    private int _paragraph = -1;
    private int? _markerDepth;

    internal TextFlow(ElementContext element, SceneText text)
    {
        _element = element;
        _builder = element.Builder;
        _markers = TextElementMarkers.Of(text.Body, element.Page.Options);
        _tags = TextStructureTagger.Of(element, text);
        _depth = _builder.ScopeDepth;
    }

    private bool AwaitsLabel => _tags is { AwaitsLabel: true };

    /// <summary>Goes to the paragraph of a line.</summary>
    internal void Enter(int paragraph)
    {
        if (paragraph == _paragraph)
        {
            return;
        }

        CloseMarker();
        _paragraph = paragraph;
        _tags?.Enter(paragraph);
        if (!AwaitsLabel)
        {
            OpenMarker();
        }
    }

    /// <summary>Opens what is around the highlights of a line. Those of the first line of a list item are drawn before its label and are no part of the item.</summary>
    internal EmissionScope OpenHighlights()
    {
        var scope = EmissionScope.Open(_builder);
        if (AwaitsLabel)
        {
            _tags!.OpenHighlights();
            MarkParagraph();
        }

        return scope;
    }

    /// <summary>Opens what is around the bullet or the number of a paragraph.</summary>
    internal EmissionScope OpenLabel()
    {
        var scope = EmissionScope.Open(_builder);
        if (AwaitsLabel)
        {
            _tags!.OpenLabel();
            MarkParagraph();
        }

        return scope;
    }

    /// <summary>Starts the text of a line, after its label.</summary>
    internal void BeginText()
    {
        if (AwaitsLabel)
        {
            _tags!.OpenBody();
            OpenMarker();
        }
    }

    /// <summary>Draws glyphs in the marker of their run.</summary>
    internal void EmitGlyphs(PositionedGlyphRun run, in TextLineFrame line)
    {
        if (_markers is not { MarksRuns: true })
        {
            GlyphRunEmitter.Emit(run, line);
            return;
        }

        foreach ((PositionedGlyphRun piece, int unit) in _markers.Split(run))
        {
            using var scope = EmissionScope.OpenElement(_builder, _markers.GetRun(run.ParagraphIndex, unit));
            GlyphRunEmitter.Emit(piece, line);
        }
    }

    /// <summary>Draws an inline object in its marker.</summary>
    internal void EmitObject(PositionedInlineObject placed, in TextLineFrame line)
    {
        using var scope = EmissionScope.Open(_builder);
        if (_markers is { MarksRuns: true } && TextElementMarkers.GetEquation(_element.Page.TextInputs.ObjectSources[placed.ObjectId].Item) is { } reference)
        {
            _builder.BeginElement(reference);
        }

        InlineMathEmitter.Emit(placed, line);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _builder.CloseScopesTo(_depth);
    }

    private void OpenMarker()
    {
        if (_markers is not null)
        {
            _markerDepth = _builder.ScopeDepth;
            MarkParagraph();
        }
    }

    private void CloseMarker()
    {
        if (_markerDepth is { } depth)
        {
            _builder.CloseScopesTo(depth);
            _markerDepth = null;
        }
    }

    private void MarkParagraph()
    {
        if (_markers is not null)
        {
            _builder.BeginElement(_markers.GetParagraph(_paragraph));
        }
    }
}
