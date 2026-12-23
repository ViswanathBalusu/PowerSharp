// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws one part of an element, for example the fill of a shape or the cells of a table.</summary>
/// <remarks>
/// <para>
/// An implementation is registered in <see cref="SceneComponents"/>, keeps no state between calls (one instance serves all threads) and only
/// reads the model. It draws with <see cref="ElementContext.Builder"/> and draws nothing when the element has no such part.
/// </para>
/// <para>
/// The current transform is the space of the page (or of the group around the element). <see cref="ElementContext.Transform"/> maps the local
/// box of the element to it; the implementation opens that scope itself, because text follows other rules than geometry. Scopes that are still
/// open when the call returns or throws are closed by the caller.
/// </para>
/// </remarks>
internal interface IElementPart
{
    void Emit(ElementContext element);
}

/// <summary>Opens scopes around everything that an element draws: the layer of its effects, or its structure tag.</summary>
/// <remarks>The caller closes the scopes after the element. The rules of <see cref="IElementPart"/> apply.</remarks>
internal interface IElementWrapper
{
    /// <summary>Opens the scopes; an element that needs none opens none.</summary>
    void Open(ElementContext element);

    /// <summary>Opens scopes inside of those around the fill and the line of a shape, which are closed before its text is drawn.</summary>
    void OpenShape(ElementContext element)
    {
    }
}

/// <summary>Opens scopes around everything that a page draws, its background included: the structure element of the page.</summary>
/// <remarks>The caller closes the scopes after the page.</remarks>
internal interface IPageWrapper
{
    /// <summary>Opens the scopes; a page that needs none opens none.</summary>
    void Open(PageBuildState page);
}

/// <summary>Decides which shapes are drawn.</summary>
internal interface IShapeFilter
{
    /// <summary>Tells whether a shape is drawn. A group that is not drawn hides its children.</summary>
    bool IsDrawn(Shape shape, PageBuildState page);
}

/// <summary>Draws the background of a page.</summary>
internal interface IBackgroundEmitter
{
    /// <summary>Gets the opaque color of the whole page, or <see langword="null"/> when <see cref="Emit"/> draws the background.</summary>
    ColorF? GetPageColor(PageBuildRequest request);

    /// <summary>Draws a background that is not one opaque color, before any other content.</summary>
    void Emit(PageBuildState page);
}

/// <summary>A step that runs once after the content of a page: the overlay, or the end of the metrics.</summary>
internal interface IPageStage
{
    void Run(PageBuildState page);
}
