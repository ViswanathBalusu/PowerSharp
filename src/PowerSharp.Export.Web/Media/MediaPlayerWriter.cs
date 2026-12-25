// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Visual;
using PowerSharp.Media;

namespace PowerSharp.Export.Web.Media;

/// <summary>
/// Writes the players of a slide over the frames of its media (T30.07.01, FR-WEB-090, FR-WEB-095, SR-WEB-007). Nothing plays before the reader asks for it, whatever
/// the deck says.
/// </summary>
internal sealed class MediaPlayerWriter
{
    private readonly HtmlExportSession _session;
    private readonly CaptionTrackWriter _captions;

    /// <summary>Creates the writer of an export.</summary>
    /// <param name="session">The export.</param>
    public MediaPlayerWriter(HtmlExportSession session)
    {
        _session = session;
        _captions = new CaptionTrackWriter(session);
    }

    /// <summary>Writes the players.</summary>
    /// <param name="writer">The writer, inside the positioned container.</param>
    /// <param name="slide">The slide.</param>
    /// <param name="items">Its media.</param>
    /// <param name="ct">Cancels the writing of files.</param>
    public void Write(HtmlWriter writer, RenderedSlide slide, IReadOnlyList<MediaItem> items, CancellationToken ct)
    {
        foreach (MediaItem item in items.Where(static item => item.Source is not null))
        {
            bool isVideo = item.Frame.MediaKind == MediaKind.Video;
            _ = writer.StartElement(isVideo ? "video" : "audio").Attribute("class", isVideo ? "ps-player" : "ps-player ps-audio");
            _session.WriteStyleAttribute(writer, isVideo ? LinkOverlayWriter.GetPosition(ToOverlay(item, string.Empty)) : GetSoundPosition(item));
            _ = writer.BooleanAttribute("controls").Attribute("preload", "metadata").Attribute("aria-label", item.Name).Attribute("data-ref", item.Reference);
            if (item.Frame.Playback.Loop)
            {
                _ = writer.BooleanAttribute("loop");
            }

            if (item.Frame.Playback.Volume.Muted)
            {
                _ = writer.BooleanAttribute("muted");
            }

            if (isVideo)
            {
                _ = writer.BooleanAttribute("playsinline");
                WritePoster(writer, slide, item, ct);
            }

            _ = writer.StartElement("source");
            ResourcePolicyEvaluator.WriteUrl(writer, "src", item.Source!);
            if (item.MediaType is not null)
            {
                _ = writer.Attribute("type", item.MediaType);
            }

            _ = writer.EndElement();
            if (item.Frame is VideoFrame video)
            {
                _captions.Write(writer, video, item.Reference, ct);
            }

            _ = writer.EndElement().NewLine();
        }
    }

    /// <summary>Gets the areas over the posters that link to their media.</summary>
    public static IEnumerable<LinkOverlay> GetLinks(IReadOnlyList<MediaItem> items)
    {
        return items.Where(static item => item.Link is not null).Select(static item => ToOverlay(item, item.Link!));
    }

    // The library has a picture for videos without a poster; their first frame says more.
    private void WritePoster(HtmlWriter writer, RenderedSlide slide, MediaItem item, CancellationToken ct)
    {
        if (!item.Frame.RendersPlaceholder
            && _session.Pictures.Get(slide, item.Frame, item.Reference, WebResourceKind.Poster, ct) is { } poster
            && _session.Policy.Resolve(poster.Resource, embed: false, HtmlExportSession.PagePath, CspDirective.Image, ct) is { } url)
        {
            ResourcePolicyEvaluator.WriteUrl(writer, "poster", url);
        }
    }

    private static LinkOverlay ToOverlay(MediaItem item, string href)
    {
        (double left, double top, double width, double height) = item.Region;
        return new LinkOverlay(left, top, width, height, href, item.Name, null, ContinuesPrevious: false) { Shape = item.Reference };
    }

    // The icon of a sound has no room for controls. The style sheet makes them small ones at the icon, which grow to the right where the slide has room.
    private static string GetSoundPosition(MediaItem item)
    {
        return string.Create(CultureInfo.InvariantCulture, $"--ps-left:{item.Region.Left * 100:0.###}%;--ps-top:{item.Region.Top * 100:0.###}%");
    }
}
