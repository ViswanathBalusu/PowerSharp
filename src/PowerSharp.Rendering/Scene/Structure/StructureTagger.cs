// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Puts the structure of a tagged page around its content (FR-SCN-403 to FR-SCN-407, FR-SCN-410, RR-SCN-016): a <c>Sect</c> around the page and an
/// element or an artifact around the commands of each shape of the page, inside the marker of the shape and outside the layer of its effects.
/// </summary>
/// <remarks>
/// The scopes are closed by the caller. A group with a description is one figure and its children are artifacts in it; any other group has no element,
/// and its children have theirs. A text of several paragraphs has no element around it either: <see cref="TextStructureTagger"/> opens one for each.
/// </remarks>
internal sealed class StructureTagger : IElementWrapper, IPageWrapper
{
    internal static StructureTagger Instance { get; } = new();

    /// <inheritdoc/>
    public void Open(PageBuildState page)
    {
        if (page.Options.Structure == StructureMode.Tagged)
        {
            var tag = new StructureTag(StructureRole.Sect, title: StructureContext.PageTitle(page.Request));
            page.Builder.BeginTag(page.Builder.AddTag(tag));
        }
    }

    /// <inheritdoc/>
    public void Open(ElementContext element)
    {
        if (element.Page.Options.Structure != StructureMode.Tagged || StructureContext.IsInArtifact(element.Shape, element.Page))
        {
            return;
        }

        DisplayListBuilder builder = element.Builder;
        if (StructureContext.IsInFigure(element.Shape))
        {
            // Of nested groups the innermost shapes are the artifacts.
            if (element.Shape is not GroupShape)
            {
                builder.BeginArtifact(ArtifactKind.Layout);
            }

            return;
        }

        if (FigureTagger.GetArtifact(element.Shape) is { } artifact)
        {
            builder.BeginArtifact(artifact);
            return;
        }

        if (element.Shape is GroupShape && !FigureTagger.HasDescription(element.Shape))
        {
            return;
        }

        // The diagram makes its lists itself.
        if (element.Shape is SmartArtFrame && element.Page.Options.SmartArtTagging == SmartArtTagging.StructuredList && element.SmartArt.Count > 0)
        {
            element.Structure = ElementStructure.Blocks;
            return;
        }

        element.Structure = ElementStructure.Whole;
        if (element.Shape is Table)
        {
            element.Structure = ElementStructure.Blocks;
            builder.BeginTag(builder.AddTag(FigureTagger.GetTag(element, StructureRole.Table)));
        }
        else if (element.TextBody is not { } body || !PlaceholderFilter.HasContent(body))
        {
            builder.BeginTag(builder.AddTag(FigureTagger.GetTag(element)));
        }
        else if (!TextStructureTagger.HasVisibleText(body))
        {
            OpenBlankText(element);
        }
        else if (TextStructureTagger.GetWholeTag(element, body) is { } tag)
        {
            builder.BeginTag(builder.AddTag(tag));
        }
        else
        {
            element.Structure = ElementStructure.Blocks;
        }
    }

    // A text box of spaces shows nothing to describe.
    private static void OpenBlankText(ElementContext element)
    {
        if (element.Shape.Kind == ShapeKind.TextBox && !FigureTagger.HasDescription(element.Shape))
        {
            element.Structure = ElementStructure.None;
            element.Builder.BeginArtifact(ArtifactKind.Layout);
        }
        else
        {
            element.Builder.BeginTag(element.Builder.AddTag(FigureTagger.GetTag(element)));
        }
    }
}
