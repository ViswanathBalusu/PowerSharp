// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Copies what the readers of a loaded presentation keep beside the model to the clones of its shapes (spec 09 section 6.15, FR-SHP-253), so that a clone is written with everything its original was read with.
/// </summary>
/// <remarks>
/// <b>Where it is kept.</b> The entries of a clone go into the readers of the page that the original was read from, whatever page the clone is on. A moved shape keeps its entries there too. The write looks the page up
/// (<see cref="PageShapeReaders.FindHome"/>), and gives the relationships that the preserved content names to the part that is written (<see cref="Shapes.CarriedShape.MapRelationship"/>). So the identifiers in the model stay those of
/// the page that was read, nothing has to be taken back when a clone or a move is undone, and a page that is not in the package yet needs no relationships before it is saved.
/// </remarks>
internal sealed class ShapeReadStateCloner : IShapeCloneListener
{
    private readonly PptxSourcePackage _source;
    private SourcePage? _home;
    private TextBodyReadResult? _readText;
    private TextBodyReadResult? _clonedText;
    private Shape? _shape;
    private Shape? _shapeClone;

    /// <summary>Initializes the listener of a loaded presentation.</summary>
    /// <param name="source">The package the presentation was read from.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    public ShapeReadStateCloner(PptxSourcePackage source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The identifier stays as it is, because the write translates it; the answer only tells that the relationship is known. The source page is asked first, and then the pages that its shapes were read from,
    /// because a shape that was moved or cloned keeps the identifiers of that page.
    /// </remarks>
    public string? MapRelationship(SlideBase? source, SlideBase? target, string relationshipId)
    {
        ArgumentNullException.ThrowIfNull(relationshipId);
        if (source is not null && ReferenceEquals(source, target))
        {
            return null;
        }

        if (source is not null && _source.Pages.TryGetValue(source, out SourcePage? page) && page.Readers.Blips.GetRelationship(relationshipId) is not null)
        {
            return relationshipId;
        }

        // Any other page that happens to use the identifier would lead to a part that the content does not mean.
        foreach (Shape shape in source?.Shapes.Descendants() ?? [])
        {
            if (PageShapeReaders.FindHome(_source, shape) is { } home && home.Readers.Blips.GetRelationship(relationshipId) is not null)
            {
                return relationshipId;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public void OnCompleted()
    {
        (_home, _shape, _shapeClone, _readText, _clonedText) = (null, null, null, null, null);
    }

    /// <inheritdoc/>
    public void OnNodeCloned(ModelNode source, ModelNode clone)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(clone);
        TextValueForms.CopyOriginals(source, clone);
        ListStyleMapper.CopyReadState(source, clone);
        switch (source, clone)
        {
            case (Shape from, Shape to):
                (_shape, _shapeClone, _readText, _clonedText) = (from, to, null, null);
                _home = PageShapeReaders.FindHome(_source, from);
                _home?.Readers.CopyToClone(from, to, _home.Layout);
                return;
            case (TextBody from, TextBody to):
                StartText(from, to);
                return;
            case (Paragraph from, Paragraph to):
                TextPreservation.CopyBindings(from, to);
                break;
            default:
                break;
        }

        if (_readText is { } read)
        {
            _clonedText!.CopyNode(read, source, clone);
        }
    }

    private void StartText(TextBody source, TextBody clone)
    {
        if (source.Parent is TableCell)
        {
            _readText = CellTextBodyMapping.GetDetails(source);
            _clonedText = _readText is null ? null : TextBodyReadResult.Create();
            if (_clonedText is not null)
            {
                CellTextBodyMapping.SetDetails(clone, _clonedText);
            }

            return;
        }

        _readText = _shape is { } shape ? _home?.Readers.GetTextDetails(shape) : null;
        _clonedText = _readText is null ? null : TextBodyReadResult.Create();
        if (_clonedText is not null)
        {
            _home!.Readers.SetTextDetails(_shapeClone!, _clonedText);
        }
    }
}