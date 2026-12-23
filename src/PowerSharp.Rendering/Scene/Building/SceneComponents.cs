// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The registration of everything that draws a part of a page. A task that implements a part adds its own file and sets one property in
/// <see cref="Default"/>; nothing else of the pipeline changes.
/// </summary>
/// <remarks>
/// A part that is <see langword="null"/> is not drawn yet: an element that needs it gets an outlined box (<see cref="MissingPartBox"/>), and
/// PS2405 is reported once per page and part.
/// </remarks>
internal sealed record SceneComponents
{
    private static readonly FillEmitter s_fill = new();

    /// <summary>Gets what sessions use.</summary>
    internal static SceneComponents Default { get; } = new()
    {
        Structure = StructureTagger.Instance,
        Links = new LinkRegionEmitter(),
        PageStructure = StructureTagger.Instance,
        Background = new BackgroundEmitter(),
        BackgroundEffects = new BackgroundEffects(),
        Filter = new HiddenShapeFilter(new MediaFrameRenderer.ShowFilter(new PlaceholderFilter())),
        FillEmitters = [s_fill],
        PictureFill = new PictureFillEmitter(),
        Fill = s_fill,
        Picture = new PictureEmitter(),
        SlideImage = new SlideImageEmitter(),
        Text = new TextBodyEmitter(),
        Line = new LineEmitter(),
        Effects = new EffectLayerEmitter(),
        Frames = new GraphicFrameDispatcher(),
        Table = new TableSceneBuilder(),
        Chart = new ChartFrameSceneBuilder(),
        SmartArt = new SmartArtSceneBuilder(),
        OleObject = ObjectFrameRenderer.Instance,
        Media = new MediaFrameRenderer(),
        Model3D = ObjectFrameRenderer.Instance,
        Zoom = new ZoomRenderer(),
        Ink = new InkRenderer(),
        LegacyDiagram = new LegacyDiagramRenderer(),
        Comments = new CommentsAreaEmitter(),
        CommentMarkers = new CommentMarkerEmitter(),
        Overlay = new OverlayStage(),
    };

    // Pages. Without a background emitter pages are white.
    internal IBackgroundEmitter? Background { get; init; }

    internal IShapeFilter? Filter { get; init; }

    internal IPageWrapper? PageStructure { get; init; }

    internal IBackgroundEffects? BackgroundEffects { get; init; }

    // Fills of backgrounds and shapes.
    internal IReadOnlyList<IFillEmitter> FillEmitters { get; init; } = [];

    internal IPictureFillEmitter? PictureFill { get; init; }

    internal IGroupTransformSource Transforms { get; init; } = SlideSpaceTransforms.Instance;

    /// <summary>Gets what draws the comments next to the slide, after its content.</summary>
    internal IPageStage? Comments { get; init; }

    internal IPageStage? CommentMarkers { get; init; }

    internal IPageStage? Overlay { get; init; }

    internal IPageStage? Metrics { get; init; }

    // Around every element.
    internal IElementWrapper? Structure { get; init; }

    internal IElementWrapper? Effects { get; init; }

    internal IElementPart? Links { get; init; }

    // Shapes, text boxes, connectors and pictures.
    internal IElementPart? Fill { get; init; }

    /// <summary>Gets what draws the slide in its placeholder on a notes page, between the fill and the line.</summary>
    internal IElementPart? SlideImage { get; init; }

    internal IElementPart? Text { get; init; }

    internal IElementPart? Line { get; init; }

    internal IElementPart? Picture { get; init; }

    // Graphic frames and content parts.
    /// <summary>Gets what draws graphic frames by the URI of their data; a part of one kind below replaces it for that kind.</summary>
    internal IElementPart? Frames { get; init; }

    internal IElementPart? Table { get; init; }

    internal IElementPart? Chart { get; init; }

    internal IElementPart? SmartArt { get; init; }

    internal IElementPart? OleObject { get; init; }

    internal IElementPart? Media { get; init; }

    internal IElementPart? Zoom { get; init; }

    internal IElementPart? Model3D { get; init; }

    internal IElementPart? Ink { get; init; }

    internal IElementPart? LegacyDiagram { get; init; }

    /// <summary>Gets what draws content of unknown kinds, for example a graphic frame with a foreign URI.</summary>
    internal IElementPart? Unknown { get; init; }

    /// <summary>Draws a fill with the first emitter that knows its kind; <see langword="false"/> when none does.</summary>
    internal bool TryFill(PageBuildState page, FillArea area)
    {
        foreach (IFillEmitter emitter in FillEmitters)
        {
            if (emitter.TryFill(page, area))
            {
                return true;
            }
        }

        return false;
    }
}
