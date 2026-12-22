// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Export.Web.Html;
using PowerSharp.Media;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Web.Media;

/// <summary>A sound or video of a slide as a page shows it.</summary>
/// <param name="Frame">The frame.</param>
/// <param name="Reference">Its ref.</param>
/// <param name="Name">Its accessible name.</param>
/// <param name="Source">The address that a player loads, or <see langword="null"/> when there is no player.</param>
/// <param name="MediaType">The media type for the player, or <see langword="null"/> when the browser has to find out.</param>
/// <param name="Link">The address that the poster links to, or <see langword="null"/>.</param>
internal sealed record MediaItem(MediaFrame Frame, string Reference, string Name, string? Source, string? MediaType, string? Link)
{
    /// <summary>Gets the bounds of the frame as fractions of the slide.</summary>
    public (double Left, double Top, double Width, double Height) Region { get; init; }
}

/// <summary>
/// Decides what a page does with the media of a slide (T30.07.02, FR-WEB-091, FR-WEB-092, FR-WEB-094, FR-WEB-096). Media of the file are files beside the page or
/// data URLs. Media elsewhere are never loaded unless the resource policy asks for it: the poster links to them, as it does for the videos of web sites.
/// </summary>
internal sealed class MediaResourcePolicy
{
    private readonly HtmlExportSession _session;

    /// <summary>Creates the policy of an export.</summary>
    /// <param name="session">The export.</param>
    public MediaResourcePolicy(HtmlExportSession session)
    {
        _session = session;
    }

    /// <summary>Gets the media of a slide that a page plays or links to.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="ct">Cancels the writing of files.</param>
    /// <returns>The media in drawing order.</returns>
    public IReadOnlyList<MediaItem> GetItems(RenderedSlide slide, CancellationToken ct)
    {
        var items = new List<MediaItem>();
        if (_session.Options.Media.Mode == HtmlMediaMode.Omit)
        {
            return items;
        }

        SlidePictures drawn = _session.GetPictures(slide);
        foreach (MediaFrame frame in slide.Entry.Slide.Shapes.Descendants().OfType<MediaFrame>())
        {
            if (ElementRef.TryOf(frame, out ElementRef? reference) && drawn.IsOnPage(reference.ToString()) && GetRegion(frame) is { } region
                && Create(frame, reference, ct) is { } item)
            {
                items.Add(item with { Region = region });
            }
        }

        return items;
    }

    /// <summary>Adds the times between which trimmed media play (FR-WEB-095, W3C Media Fragments section 4.2.1).</summary>
    /// <param name="url">The address.</param>
    /// <param name="trim">What is left out at both ends.</param>
    /// <param name="duration">The duration, or <see langword="null"/> when it is not known; the end is then not cut.</param>
    /// <returns>For example <c>media/a.mp4#t=1.5,10</c>.</returns>
    public static string AddTimes(string url, MediaTrim trim, TimeSpan? duration)
    {
        ArgumentNullException.ThrowIfNull(url);
        TimeSpan start = trim.Start > TimeSpan.Zero ? trim.Start : TimeSpan.Zero;
        TimeSpan? end = trim.End > TimeSpan.Zero && duration - trim.End > start ? duration - trim.End : null;
        if ((start == TimeSpan.Zero && end is null) || url.Contains('#', StringComparison.Ordinal))
        {
            return url;
        }

        string times = "#t=" + start.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);
        return url + (end is null ? times : times + "," + end.Value.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture));
    }

    /// <summary>Gets the media type under which a page offers media: one that says what the content is, whatever a file claims.</summary>
    /// <returns>The media type and whether browsers play it.</returns>
    public static (string Name, bool IsPlayable) GetMediaType(string contentType)
    {
        ArgumentNullException.ThrowIfNull(contentType);
        return contentType.Trim().ToUpperInvariant() switch
        {
            "VIDEO/MP4" or "VIDEO/X-M4V" => ("video/mp4", true),
            "VIDEO/WEBM" => ("video/webm", true),
            "VIDEO/OGG" => ("video/ogg", true),
            "VIDEO/QUICKTIME" => ("video/quicktime", true),
            "AUDIO/MPEG" or "AUDIO/MP3" or "AUDIO/MPEG3" => ("audio/mpeg", true),
            "AUDIO/MP4" or "AUDIO/X-M4A" => ("audio/mp4", true),
            "AUDIO/OGG" => ("audio/ogg", true),
            "AUDIO/WAV" or "AUDIO/X-WAV" or "AUDIO/WAVE" or "AUDIO/VND.WAVE" => ("audio/wav", true),
            "AUDIO/WEBM" => ("audio/webm", true),
            "AUDIO/AAC" => ("audio/aac", true),
            "AUDIO/FLAC" or "AUDIO/X-FLAC" => ("audio/flac", true),
            "VIDEO/X-MS-WMV" or "VIDEO/X-MS-ASF" => ("video/x-ms-wmv", false),
            "AUDIO/X-MS-WMA" => ("audio/x-ms-wma", false),
            "VIDEO/AVI" or "VIDEO/X-MSVIDEO" or "VIDEO/MSVIDEO" => ("video/x-msvideo", false),
            "VIDEO/MPEG" or "VIDEO/MPG" => ("video/mpeg", false),
            "AUDIO/MIDI" or "AUDIO/MID" or "AUDIO/X-MIDI" => ("audio/midi", false),
            "AUDIO/AIFF" or "AUDIO/X-AIFF" => ("audio/aiff", false),
            _ => ("application/octet-stream", false),
        };
    }

    private MediaItem? Create(MediaFrame frame, ElementRef reference, CancellationToken ct)
    {
        return frame.Source switch
        {
            EmbeddedMedia embedded => CreateEmbedded(frame, reference, embedded.Asset, ct),
            EmbeddedWave wave => CreateEmbedded(frame, reference, wave.Asset, ct),
            LinkedMedia linked => CreateLinked(frame, reference, linked.Target.OriginalString),
            _ => null,
        };
    }

    private MediaItem? CreateEmbedded(MediaFrame frame, ElementRef reference, MediaAsset asset, CancellationToken ct)
    {
        HtmlMediaOptions options = _session.Options.Media;
        (string type, bool isPlayable) = GetMediaType(asset.ContentType);
        WebResource resource = _session.Registry.RegisterFile(KindOf(frame), type, asset.Data, asset.Length, asset.OpenRead, frame.Name, reference);
        if (options.Mode != HtmlMediaMode.Players || !isPlayable)
        {
            return ToLink(frame, reference, _session.Policy.ResolveLink(resource, HtmlExportSession.PagePath, ct));
        }

        bool embed = options.Files == HtmlResourceMode.Embed;
        if (embed && _session.Registry.CanLink && asset.Length > options.MaxEmbeddedBytes && _session.Policy.Decide(resource).Kind == HtmlResourceDecisionKind.Default)
        {
            _session.Reporter.Report(DiagnosticDescriptors.MediaTooLargeToEmbed, elementRef: reference.ToString());
            embed = false;
        }

        if (_session.Policy.Resolve(resource, embed, HtmlExportSession.PagePath, CspDirective.Media, ct, options.MaxEmbeddedBytes) is not { } url)
        {
            return null;
        }

        MediaTrim trim = frame.Trim;
        string source = trim == default ? url : AddTimes(url, trim, asset.Probe?.Duration);

        // Browsers that play these files say that they do not know the type.
        return new MediaItem(frame, reference.ToString(), GetName(frame), source, type == "video/quicktime" ? null : type, null);
    }

    private MediaItem? CreateLinked(MediaFrame frame, ElementRef reference, string target)
    {
        bool isFile = IsMediaFile(target);
        if (_session.Policy.HasPolicy)
        {
            WebResource resource = _session.Registry.RegisterExternal(KindOf(frame), target, frame.Name, reference);
            HtmlResourceDecision decision = _session.Policy.Decide(resource);
            if (decision.Kind == HtmlResourceDecisionKind.Ignore)
            {
                return null;
            }

            string? url = decision.Kind == HtmlResourceDecisionKind.Link ? decision.Url ?? (isFile ? target : null) : null;
            if (url is not null && _session.Options.Media.Mode == HtmlMediaMode.Players)
            {
                if (UrlPolicy.Filter(url, UrlUse.Resource, _session.Reporter, reference.ToString()) is not { } source)
                {
                    return null;
                }

                _session.Csp.AllowUrl(CspDirective.Media, source);
                return new MediaItem(frame, reference.ToString(), GetName(frame), AddTimes(source, frame.Trim, null), null, null);
            }

            target = decision.Url ?? target;
        }

        return ToLink(frame, reference, UrlPolicy.Filter(target, UrlUse.Link, _session.Reporter, reference.ToString()));
    }

    // The address of a web page that has a video is not the address of the video.
    private static bool IsMediaFile(string target)
    {
        int end = target.AsSpan().IndexOfAny('?', '#');
        string path = end < 0 ? target : target[..end];
        string[] extensions = [".mp4", ".m4v", ".webm", ".ogv", ".ogg", ".mov", ".mp3", ".m4a", ".wav", ".aac", ".flac", ".oga", ".opus", ".weba"];
        return extensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
    }

    private static MediaItem? ToLink(MediaFrame frame, ElementRef reference, string? link)
    {
        return link is null ? null : new MediaItem(frame, reference.ToString(), GetName(frame), null, null, link);
    }

    private static string GetName(MediaFrame frame)
    {
        return Semantic.SemanticFigureWriter.GetLabel(frame);
    }

    private static WebResourceKind KindOf(MediaFrame frame)
    {
        return frame.MediaKind == MediaKind.Video ? WebResourceKind.Video : WebResourceKind.Audio;
    }

    private (double Left, double Top, double Width, double Height)? GetRegion(MediaFrame frame)
    {
        SlideSize slide = _session.Presentation.SlideSize;
        Rect2D bounds = frame.GetSlideBounds();
        double left = Math.Clamp(bounds.X.ToPoints() / slide.Width.ToPoints(), 0d, 1d);
        double top = Math.Clamp(bounds.Y.ToPoints() / slide.Height.ToPoints(), 0d, 1d);
        double right = Math.Clamp((bounds.X + bounds.Width).ToPoints() / slide.Width.ToPoints(), 0d, 1d);
        double bottom = Math.Clamp((bounds.Y + bounds.Height).ToPoints() / slide.Height.ToPoints(), 0d, 1d);
        return right > left && bottom > top ? (left, top, right - left, bottom - top) : null;
    }
}
