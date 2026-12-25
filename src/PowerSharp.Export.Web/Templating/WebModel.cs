// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web.Assets;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Media;
using PowerSharp.Export.Web.Notes;
using PowerSharp.Export.Web.Semantic;
using PowerSharp.Export.Web.Visual;
using PowerSharp.Media;
using PowerSharp.Rendering.Export;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Web.Templating;

/// <summary>The options of <see cref="WebModel"/>.</summary>
public sealed record WebModelOptions
{
    /// <summary>Gets what decides the content: slides, layout, pictures of slides, semantic layer, notes, comments, fonts and media.</summary>
    public HtmlExportOptions Html { get; init; } = new();

    /// <summary>Gets a value indicating whether pictures, fonts and media are data URIs; else they are files of <see cref="Output"/> (FR-WEB-212).</summary>
    public bool EmbedImages { get; init; } = true;

    /// <summary>Gets a value indicating whether the model has the transitions of the slides (FR-WEB-212).</summary>
    public bool AnimateTransitions { get; init; }

    /// <summary>Gets a value indicating whether templates are told to animate shapes (FR-WEB-212).</summary>
    public bool AnimateShapes { get; init; }

    /// <summary>Gets the outputs that receive the files of the model.</summary>
    public WebOutput? Output { get; init; }

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">Files are to be linked and there is no output, or an option of <see cref="Html"/> cannot be used.</exception>
    public void Validate()
    {
        WebOptionsValidation.RequireNotNull(Html, nameof(Html));
        Html.Validate();
        if (!EmbedImages && Output is null)
        {
            throw new ArgumentException("Linked files need an output.", nameof(Output));
        }
    }
}

/// <summary>Builds the standard model of a presentation for templates (spec 30 section 6.10, FR-WEB-205).</summary>
public static class WebModel
{
    /// <summary>Builds the model.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options, or <see langword="null"/>.</param>
    /// <returns>An object with <c>deck</c>, <c>slides</c>, <c>fonts</c>, <c>assets</c> and <c>options</c>.</returns>
    public static WebValue FromPresentation(Presentation presentation, WebModelOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        WebModelOptions effective = options ?? new WebModelOptions();
        effective.Validate();
        return new WebModelBuilder(presentation, effective).Build(CancellationToken.None);
    }

    private sealed class WebModelBuilder(Presentation presentation, WebModelOptions options)
    {
        private readonly MemoryOutput _files = new();

        public WebValue Build(CancellationToken ct)
        {
            using var session = new HtmlExportSession(presentation, options.Html, options.EmbedImages ? null : _files, fileName: null, ct);
            var parts = new Parts(session);
            var slides = new List<WebValue>();
            foreach (RenderedSlide slide in session.BuildSlides(ct))
            {
                slides.Add(BuildSlide(session, parts, slide, ct));
            }

            (string rules, IReadOnlyList<(string Family, IReadOnlyList<(string Url, string Format)> Sources)> faces) = session.Fonts.GetFaces(HtmlExportSession.PagePath);
            session.Fonts.WriteFiles(ct);
            AddFiles();
            var fonts = faces.SelectMany(static face => face.Sources.Select(source => Map(
                ("family", WebValue.From(face.Family)),
                ("src", WebValue.From(source.Url)),
                ("format", WebValue.From(source.Format))))).ToList();
            return Map(
                ("deck", BuildDeck(session)),
                ("slides", WebValue.Array(slides)),
                ("fonts", WebValue.Array(fonts)),
                ("assets", Map(
                    ("css", Trusted(StylesheetProvider.GetStyles(session) + rules)),
                    ("js", options.Html.Layout == HtmlLayout.SlideShow ? Trusted(HtmlAssets.SlideShowScript) : WebValue.Null))),
                ("options", Map(
                    ("layout", WebValue.From(options.Html.Layout.ToString())),
                    ("semanticLayer", WebValue.From(options.Html.SemanticLayer.ToString())),
                    ("responsive", WebValue.From(options.Html.Responsive)),
                    ("embedImages", WebValue.From(options.EmbedImages)),
                    ("animateTransitions", WebValue.From(options.AnimateTransitions)),
                    ("animateShapes", WebValue.From(options.AnimateShapes)))));
        }

        private WebValue BuildDeck(HtmlExportSession session)
        {
            var sections = new List<WebValue>();
            for (int i = 0; i < session.Slides.Count;)
            {
                Section? section = session.Slides[i].Slide.Section;
                var numbers = new List<WebValue>();
                for (; i < session.Slides.Count && ReferenceEquals(session.Slides[i].Slide.Section, section); i++)
                {
                    numbers.Add(WebValue.From((double)session.Slides[i].Slide.Number));
                }

                if (section is not null)
                {
                    sections.Add(Map(("name", WebValue.From(HtmlExportSession.OneLine(section.Name))), ("slides", WebValue.Array(numbers))));
                }
            }

            return Map(
                ("title", WebValue.From(session.Title)),
                ("language", WebValue.From(session.Language)),
                ("author", WebValue.From(presentation.Properties.Core.Creator)),
                ("slideCount", WebValue.From((double)session.Slides.Count)),
                ("sections", WebValue.Array(sections)));
        }

        private WebValue BuildSlide(HtmlExportSession session, Parts parts, RenderedSlide slide, CancellationToken ct)
        {
            SlideEntry entry = slide.Entry;
            SemanticPage content = parts.Semantic.Collect(slide);
            IReadOnlyList<MediaItem> media = parts.Media.GetItems(slide, ct);
            int before = _files.Files.Count;
            string picture = Render(writer =>
            {
                if (parts.Bitmap is not null)
                {
                    parts.Bitmap.Write(writer, slide, string.Empty, HtmlExportSession.PagePath, ct);
                }
                else
                {
                    parts.Svg.Write(writer, slide, string.Empty, HtmlExportSession.PagePath, ct);
                }
            });
            session.Fonts.CollectSlide();

            // The largest of the sizes of a bitmap is the picture of the slide.
            (string Path, string MediaType, MemoryStream Content)? image = parts.Bitmap is null
                ? null
                : _files.Files.Skip(before).Where(static file => file.MediaType.StartsWith("image/", StringComparison.Ordinal))
                    .OrderByDescending(static file => file.Content.ToArray().Length).Cast<(string, string, MemoryStream)?>().FirstOrDefault();
            string semantic = Render(writer => parts.Semantic.Write(writer, slide, content, media, ct));
            string notes = options.Html.Notes.Notes != HtmlSidePlacement.None && NotesWriter.HasNotes(entry.Slide)
                ? Render(writer => parts.Notes.Write(writer, entry))
                : string.Empty;
            var links = session.Links.GetOverlays(slide).Concat(MediaPlayerWriter.GetLinks(media)).Select(static link => Map(
                ("href", WebValue.From(link.Href)),
                ("left", WebValue.From(link.Left)),
                ("top", WebValue.From(link.Top)),
                ("width", WebValue.From(link.Width)),
                ("height", WebValue.From(link.Height)),
                ("label", WebValue.From(link.Name)))).ToList();
            var players = media.Where(static item => item.Source is not null).Select(item => BuildMedia(session, parts, slide, item, ct)).ToList();
            var comments = parts.Comments.Collect(entry).Select(static comment => BuildComment(comment.Comment, comment.Replies)).ToList();
            AddFiles();
            return Map(
                ("number", WebValue.From((double)entry.Slide.Number)),
                ("id", WebValue.From((double)entry.Slide.Id)),
                ("ref", WebValue.From(entry.Reference)),
                ("title", WebValue.From(entry.Title)),
                ("hidden", WebValue.From(entry.Slide.Hidden)),
                ("svg", Trusted(picture)),
                ("image", image is { } found && options.Output?.Files.FirstOrDefault(file => file.Path == found.Path) is { } file ? WebValue.Resource(file) : WebValue.Null),
                ("semantic", Trusted(semantic)),
                ("notes", Trusted(notes)),
                ("comments", WebValue.Array(comments)),
                ("media", WebValue.Array(players)),
                ("links", WebValue.Array(links)),
                ("transition", options.AnimateTransitions && entry.Slide.Transition is { } transition ? BuildTransition(transition) : WebValue.Null),
                ("timeline", WebValue.Null));
        }

        private static WebValue BuildComment(Comment comment, IReadOnlyList<Comment> replies)
        {
            return Map(
                ("author", WebValue.From(comment.Author.Name)),
                ("date", WebValue.From(comment.Created?.ToString("O", CultureInfo.InvariantCulture))),
                ("text", WebValue.From(comment.Text)),
                ("replies", WebValue.Array(replies.Select(static reply => BuildComment(reply, [])))));
        }

        private static WebValue BuildMedia(HtmlExportSession session, Parts parts, RenderedSlide slide, MediaItem item, CancellationToken ct)
        {
            string? poster = null;
            var captions = new List<WebValue>();
            if (item.Frame is VideoFrame video)
            {
                if (!video.RendersPlaceholder
                    && session.Pictures.Get(slide, video, item.Reference, WebResourceKind.Poster, ct) is { } picture)
                {
                    poster = session.Policy.Resolve(picture.Resource, embed: false, HtmlExportSession.PagePath, CspDirective.Image, ct);
                }

                captions.AddRange(parts.Captions.GetTracks(video, item.Reference, ct).Select(static track => Map(
                    ("label", WebValue.From(HtmlExportSession.OneLine(track.Track.Label))),
                    ("language", WebValue.From(track.Track.Language)),
                    ("src", WebValue.From(track.Url)))));
            }

            return Map(
                ("kind", WebValue.From(item.Frame.MediaKind == MediaKind.Video ? "video" : "audio")),
                ("src", WebValue.From(item.Source)),
                ("poster", WebValue.From(poster)),
                ("captions", WebValue.Array(captions)));
        }

        private static WebValue BuildTransition(SlideTransition transition)
        {
            return Map(
                ("type", WebValue.From(transition.Kind.ToString())),
                ("durationMs", transition.Duration is { } duration ? WebValue.From(duration.TotalMilliseconds) : WebValue.Null),
                ("advanceOnClick", WebValue.From(transition.AdvanceOnClick ?? true)),
                ("advanceAfterMs", transition.AdvanceAfter is { } after ? WebValue.From(after.TotalMilliseconds) : WebValue.Null));
        }

        // Hands the files that the writers made to the output, each once.
        private void AddFiles()
        {
            if (options.Output is not { } output)
            {
                return;
            }

            foreach ((string path, string mediaType, MemoryStream content) in _files.Files)
            {
                if (output.Contains(path))
                {
                    continue;
                }

                byte[] bytes = content.ToArray();
                _ = mediaType.StartsWith("image/", StringComparison.Ordinal) ? output.AddImage(path, bytes, mediaType)
                    : mediaType.StartsWith("font/", StringComparison.Ordinal) ? output.AddFont(path, bytes, mediaType)
                    : mediaType.StartsWith("text/", StringComparison.Ordinal) ? output.AddText(path, Encoding.UTF8.GetString(bytes), mediaType)
                    : output.AddMedia(path, bytes, mediaType);
            }
        }

        private static string Render(Action<HtmlWriter> write)
        {
            using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
            using (var writer = new HtmlWriter(output))
            {
                write(writer);
            }

            return output.ToString();
        }

        private static WebValue Trusted(string markup)
        {
            return WebValue.Trusted(new TrustedHtml(markup));
        }

        private static WebValue Map(params (string Name, WebValue Value)[] members)
        {
            return WebValue.Object(members.Select(static member => KeyValuePair.Create(member.Name, member.Value)));
        }
    }

    // The writers of the parts of a slide, one of each for an export.
    private sealed class Parts(HtmlExportSession session)
    {
        public SvgSlideWriter Svg { get; } = new(session);

        public BitmapSlideWriter? Bitmap { get; } = session.Options.SlideImages is SlideImageFormat.BitmapImage bitmap ? new BitmapSlideWriter(session, bitmap) : null;

        public SemanticLayerBuilder Semantic { get; } = new(session);

        public MediaResourcePolicy Media { get; } = new(session);

        public CaptionTrackWriter Captions { get; } = new(session);

        public NotesWriter Notes { get; } = new(session);

        public CommentsWriter Comments { get; } = new(session);
    }

    // Keeps the files of an export in memory until they are handed on.
    private sealed class MemoryOutput : IExportOutput
    {
        public List<(string Path, string MediaType, MemoryStream Content)> Files { get; } = [];

        public Stream CreateFile(string relativePath, string contentType)
        {
            var content = new MemoryStream();
            Files.Add((relativePath, contentType, content));
            return content;
        }

        public bool Exists(string relativePath)
        {
            return Files.Exists(file => string.Equals(file.Path, relativePath, StringComparison.Ordinal));
        }
    }
}
