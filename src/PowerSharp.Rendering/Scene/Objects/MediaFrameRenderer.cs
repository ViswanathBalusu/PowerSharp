// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Pictures;
using PowerSharp.Media;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

// Video posters, audio icons and camera feeds (spec 15 RR-MED-001 to 003). Playback controls are never drawn.
internal sealed class MediaFrameRenderer : IElementPart
{
    public void Emit(ElementContext element)
    {
        switch (element.Shape)
        {
            case CameraFeedFrame:
                ObjectFrameRenderer.Instance.Emit(element);
                break;
            case AudioFrame audio when audio.Fill.Blip is { Image: null, Link: null }:
                AudioIcon.Emit(element);
                break;
            case VideoFrame when MediaFrameSelector.Select(element) is { } frame:
                element.Picture = frame;
                element.Page.Components.Picture?.Emit(element);
                break;
            case VideoFrame video when video.Fill.Blip is { Image: null, Link: null }:
                ObjectPlaceholders.Video(element);
                break;
            case PictureFrame:
                element.Page.Components.Picture?.Emit(element);
                break;
            default:
                break;
        }
    }

    // Media that are hidden while they do not play are left out only of what shows the deck as a slide show does.
    internal sealed class ShowFilter(IShapeFilter? next) : IShapeFilter
    {
        public bool IsDrawn(Shape shape, PageBuildState page)
        {
            return !(page.Options.SlideShowSemantics && shape is MediaFrame { Playback.HideWhenNotPlaying: true }) && next?.IsDrawn(shape, page) != false;
        }
    }
}
