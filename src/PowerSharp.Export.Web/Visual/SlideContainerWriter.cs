// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Media;
using PowerSharp.Export.Web.Notes;
using PowerSharp.Export.Web.Semantic;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Export.Web.Visual;

/// <summary>Writes the section of a slide: its title, its picture in a container of the proportions of the slide with its links and players, its text, its notes and its comments (T30.04.03, FR-WEB-053, SR-WEB-001).</summary>
internal sealed class SlideContainerWriter
{
    private const int MaxAlternateText = 1000;

    private readonly HtmlExportSession _session;
    private readonly SvgSlideWriter _svg;
    private readonly BitmapSlideWriter? _bitmap;
    private readonly SemanticLayerBuilder _semantic;
    private readonly MediaResourcePolicy _media;
    private readonly MediaPlayerWriter _players;
    private readonly NotesWriter _notes;
    private readonly CommentsWriter _comments;

    /// <summary>Creates the writer of an export.</summary>
    /// <param name="session">The export.</param>
    public SlideContainerWriter(HtmlExportSession session)
    {
        _session = session;
        _svg = new SvgSlideWriter(session);
        _bitmap = session.Options.SlideImages is SlideImageFormat.BitmapImage bitmap ? new BitmapSlideWriter(session, bitmap) : null;
        _semantic = new SemanticLayerBuilder(session);
        _media = new MediaResourcePolicy(session);
        _players = new MediaPlayerWriter(session);
        _notes = new NotesWriter(session);
        _comments = new CommentsWriter(session);
    }

    /// <summary>Gets the size of a slide in CSS pixels.</summary>
    public static (int Width, int Height) GetPixelSize(ScenePage page)
    {
        return (Pixels(page.DisplayList.PageSize.Width), Pixels(page.DisplayList.PageSize.Height));
    }

    /// <summary>Writes the section.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="slide">The slide.</param>
    /// <param name="level">The level of its heading.</param>
    /// <param name="showCount">The number of slides when the section is a part of a slide show, or <see langword="null"/>.</param>
    /// <param name="ct">Cancels the export.</param>
    public void Write(HtmlWriter writer, RenderedSlide slide, int level, int? showCount, CancellationToken ct)
    {
        SlideEntry entry = slide.Entry;
        SemanticPage content = _semantic.Collect(slide);
        IReadOnlyList<MediaItem> media = _media.GetItems(slide, ct);
        IReadOnlyList<CommentEntry> comments = _comments.Collect(entry);
        string titleId = entry.Anchor + "-title";
        _ = writer.StartElement("section").Attribute("id", entry.Anchor).Attribute("class", "ps-slide").Attribute("data-ref", entry.Reference);
        _ = showCount is { } count
            ? writer.Attribute("role", "group")
                .Attribute("aria-roledescription", "slide")
                .Attribute("aria-label", string.Create(CultureInfo.InvariantCulture, $"{entry.PageIndex + 1} of {count}: {entry.Title}"))
            : writer.Attribute("aria-labelledby", titleId);
        _ = writer.NewLine();
        _session.Hooks.StartSlide(writer, entry);
        _semantic.WriteShapeHook(writer, entry, content.Title, isStart: true);
        _ = writer.StartElement(level == 3 ? "h3" : "h2").Attribute("id", titleId);
        if (!_session.Options.ShowSlideTitles)
        {
            _ = writer.Attribute("class", "ps-hidden");
        }

        _semantic.WriteTitle(writer, slide, content);
        _ = writer.EndElement().NewLine();
        _semantic.WriteShapeHook(writer, entry, content.Title, isStart: false);
        HtmlSidePlacement notesPlace = NotesWriter.HasNotes(entry.Slide) ? _session.Options.Notes.Notes : HtmlSidePlacement.None;
        HtmlSidePlacement commentsPlace = comments.Count > 0 ? _session.Options.Notes.Comments : HtmlSidePlacement.None;
        bool hasAside = notesPlace == HtmlSidePlacement.Aside || commentsPlace == HtmlSidePlacement.Aside;
        if (hasAside)
        {
            _ = writer.StartElement("div").Attribute("class", "ps-beside").NewLine().StartElement("div").NewLine();
        }

        WritePicture(writer, slide, content, media, comments, ct);
        _semantic.Write(writer, slide, content, media, ct);
        WritePanels(HtmlSidePlacement.Below);
        if (hasAside)
        {
            _ = writer.EndElement().NewLine().StartElement("div").NewLine();
            WritePanels(HtmlSidePlacement.Aside);
            _ = writer.EndElement().EndElement().NewLine();
        }

        _session.Hooks.EndSlide(writer, entry);
        _ = writer.EndElement().NewLine();

        void WritePanels(HtmlSidePlacement place)
        {
            if (notesPlace == place)
            {
                _notes.Write(writer, entry);
            }

            if (commentsPlace == place)
            {
                _comments.Write(writer, entry, comments);
            }
        }
    }

    private void WritePicture(HtmlWriter writer, RenderedSlide slide, SemanticPage content, IReadOnlyList<MediaItem> media, IReadOnlyList<CommentEntry> comments, CancellationToken ct)
    {
        (int width, int height) = GetPixelSize(slide.Scene);
        _ = writer.StartElement("div").Attribute("class", "ps-slide-box");
        _session.WriteStyleAttribute(
            writer,
            _session.Options.Responsive
                ? string.Create(CultureInfo.InvariantCulture, $"aspect-ratio:{width}/{height}")
                : string.Create(CultureInfo.InvariantCulture, $"width:{width}px;height:{height}px;max-width:none"));
        bool isDescribed = _session.Options.SemanticLayer != HtmlSemanticLayer.None;
        _ = writer.StartElement("div").Attribute("class", "ps-visual");
        if (isDescribed)
        {
            _ = writer.Attribute("aria-hidden", "true");
        }

        string alternateText = isDescribed ? string.Empty : GetAlternateText(slide, content);
        if (_bitmap is not null)
        {
            _bitmap.Write(writer, slide, alternateText, HtmlExportSession.PagePath, ct);
        }
        else
        {
            _svg.Write(writer, slide, alternateText, HtmlExportSession.PagePath, ct);
        }

        _ = writer.EndElement();
        LinkOverlayWriter.Write(writer, _session, [.. _session.Links.GetOverlays(slide), .. MediaPlayerWriter.GetLinks(media)], FocusOrderPolicy.GetDescribedShapes(content, isDescribed));
        _players.Write(writer, slide, media, ct);
        _session.Player?.WriteTriggers(writer, slide);
        _comments.WriteMarkers(writer, slide.Entry, comments);
        _ = writer.EndElement().NewLine();
    }

    // FR-WEB-025: the title and the text, at most 1,000 characters.
    private string GetAlternateText(RenderedSlide slide, SemanticPage content)
    {
        string text = _semantic.GetText(content);
        string all = text.Length == 0 ? slide.Entry.Title : slide.Entry.Title + ". " + text;
        if (all.Length <= MaxAlternateText)
        {
            return all;
        }

        int end = MaxAlternateText - 1;
        return string.Concat(all.AsSpan(0, char.IsHighSurrogate(all[end - 1]) ? end - 1 : end), "\u2026");
    }

    private static int Pixels(float points)
    {
        return Math.Max(1, (int)Math.Round(points * 96d / 72d, MidpointRounding.AwayFromZero));
    }
}
