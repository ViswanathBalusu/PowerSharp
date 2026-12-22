// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Tags;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Puts the structure of a tagged page around its content (FR-SCN-403, FR-SCN-410, RR-SCN-016): a <c>Sect</c> around the page and one
/// element around the commands of each shape of the page, inside the marker of the shape and outside the layer of its effects.
/// </summary>
/// <remarks>A group has no element of its own; its children have theirs. The scopes are closed by the caller.</remarks>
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
        if (element.Page.Options.Structure != StructureMode.Tagged || element.Shape is GroupShape
            || StructureContext.IsInherited(element.Shape, element.Page))
        {
            return;
        }

        // Text is a paragraph and everything else a figure. The finer roles replace this choice (T24.15.04, T24.15.05).
        StructureTag tag = element.TextBody is { } body && PlaceholderFilter.HasContent(body)
            ? new StructureTag(StructureRole.P)
            : new StructureTag(StructureRole.Figure, alternateText: element.Shape.AltText, title: element.Shape.AltTextTitle);
        element.Builder.BeginTag(element.Builder.AddTag(tag));
    }
}
