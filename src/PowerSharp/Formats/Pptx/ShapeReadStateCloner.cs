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
    private readonly PptxSourcePackage? _source;
    private readonly Presentation? _importedFrom;
    private readonly Presentation? _importTarget;
    private readonly Func<ShapeHome, ShapeHome>? _importedHome;
    private ShapeHome? _home;
    private ShapeHome? _cloneHome;
    private TextBodyReadResult? _readText;
    private TextBodyReadResult? _clonedText;
    private Shape? _shape;
    private Shape? _shapeClone;

    /// <summary>Initializes the listener of a presentation.</summary>
    /// <param name="source">The package the presentation was read from, or <see langword="null"/> for one that was made in memory and got shapes of a loaded one.</param>
    public ShapeReadStateCloner(PptxSourcePackage? source)
    {
        _source = source;
    }

    /// <summary>Initializes the copier of one import from another presentation (FR-SHP-254).</summary>
    /// <param name="importedFrom">The presentation of the originals.</param>
    /// <param name="importTarget">The presentation that receives the clones.</param>
    /// <param name="importedHome">Gives the place in the target presentation that holds the state for a place in the source presentation.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public ShapeReadStateCloner(Presentation importedFrom, Presentation importTarget, Func<ShapeHome, ShapeHome> importedHome)
    {
        ArgumentNullException.ThrowIfNull(importedFrom);
        ArgumentNullException.ThrowIfNull(importTarget);
        ArgumentNullException.ThrowIfNull(importedHome);
        _importedFrom = importedFrom;
        _importTarget = importTarget;
        _importedHome = importedHome;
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

        if (source is not null && _source is not null && _source.Pages.TryGetValue(source, out SourcePage? page) && page.Readers.Blips.GetRelationship(relationshipId) is not null)
        {
            return relationshipId;
        }

        if (source is not null && PageShapeReaders.FindPageHome(source.HomePresentation, source)?.Readers.Blips.GetRelationship(relationshipId) is not null)
        {
            return relationshipId;
        }

        // Any other page that happens to use the identifier would lead to a part that the content does not mean.
        foreach (Shape shape in source?.Shapes.Descendants() ?? [])
        {
            if (PageShapeReaders.FindHome(source!.HomePresentation, shape) is { } home && home.Readers.Blips.GetRelationship(relationshipId) is not null)
            {
                return relationshipId;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public void OnCompleted()
    {
        (_home, _cloneHome, _shape, _shapeClone, _readText, _clonedText) = (null, null, null, null, null, null);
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
                StartShape(from, to);
                return;
            case (SlideBase from, SlideBase to):
                // The preserved content of the page keeps the identifiers of the part that it was read from.
                if (PageShapeReaders.FindPageHome(from.HomePresentation, from) is { } pageHome)
                {
                    from.HomePresentation.CopiedPages.AddOrUpdate(to, pageHome);
                }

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

    private void StartShape(Shape source, Shape clone)
    {
        // The copy of a page gets its shapes before it is attached. It stays in the presentation of the original; only an import has another target.
        Presentation target = _importTarget ?? clone.Presentation ?? source.Presentation ?? throw new InvalidOperationException("The clone of a shape has to be in a presentation.");
        _home = PageShapeReaders.FindHome(_importedFrom ?? target, source);
        _cloneHome = _home is null || _importedHome is null ? _home : _importedHome(_home);
        if (_home is null)
        {
            return;
        }

        _home.Readers.CopyToClone(source, clone, _home.Layout, _cloneHome!.Readers);
        if (_cloneHome.Imported is not null)
        {
            target.ImportedShapes.AddOrUpdate(clone, _cloneHome);
        }
    }

    private void StartText(TextBody source, TextBody clone)
    {
        if (source.Parent is TableCell or PowerSharp.Charts.ChartElement)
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
            _cloneHome!.Readers.SetTextDetails(_shapeClone!, _clonedText);
        }
    }
}
