// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Export.Web.Fonts;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Html5;
using PowerSharp.Export.Web.Semantic;
using PowerSharp.Export.Web.Visual;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>A slide of an export.</summary>
/// <param name="Slide">The slide.</param>
/// <param name="PageIndex">Its place among the exported slides, from 0.</param>
/// <param name="Position">Its 1-based place in the deck, which its anchor and its file are named after: it is unique whatever number the deck starts with.</param>
/// <param name="Title">Its title on one line, or <c>Slide N</c>.</param>
/// <param name="Reference">Its ref.</param>
internal sealed record SlideEntry(Slide Slide, int PageIndex, int Position, string Title, string Reference)
{
    /// <summary>Gets the ID of its section.</summary>
    public string Anchor { get; } = FormattableString.Invariant($"slide-{Position}");
}

/// <summary>An exported slide with its scene.</summary>
/// <param name="Entry">The slide.</param>
/// <param name="Scene">Its scene, which the picture and the text of the slide come from.</param>
internal readonly record struct RenderedSlide(SlideEntry Entry, ScenePage Scene);

/// <summary>What the parts of one HTML export share: the slides, the page writer of the SVG export with its render session, resources, fonts, links and the content security policy.</summary>
internal sealed class HtmlExportSession : IDisposable
{
    /// <summary>The path from which the pages refer to files: they are all in the same folder.</summary>
    public const string PagePath = "index.html";

    private readonly long _version;
    private readonly IReadOnlyList<PageRef> _pages;
    private readonly CountingOutput? _output;
    private readonly List<string> _files = [];
    private readonly HashSet<string> _styles = new(StringComparer.Ordinal);
    private long _bytes;
    private (ScenePage Scene, SlidePictures Pictures)? _drawn;

    public HtmlExportSession(Presentation presentation, HtmlExportOptions options, IExportOutput? output, string? fileName, CancellationToken ct)
    {
        Presentation = presentation;
        Options = options;
        _version = presentation.Version;
        _output = output is null ? null : new CountingOutput(this, output);
        Registry = new WebResourceRegistry(_output, HtmlDocumentHeader.ProductVersion, options.ResourceUrl);
        Csp = new ContentSecurityPolicyBuilder();
        Policy = new ResourcePolicyEvaluator(options, Registry, Csp, () => Reporter!);
        var hook = new FontHookInvoker(this);
        Svg = SvgDocumentWriter.Start(presentation, SvgSlideWriter.GetOptions(options), SlidePageLayout.Default, fontsByName: hook.IsNamed);
        try
        {
            Reporter = Svg.Reporter;
            Fonts = new PageFontCollector(this, hook);
            _pages = Svg.Scene.GetPages(options.Pages);
            if (_pages.Count == 0)
            {
                WebExportException.Throw(Reporter, DiagnosticDescriptors.SelectionProducesNoPages4, "The presentation has no slide to export.");
            }

            Slides = [.. _pages.Select((page, index) => CreateEntry(presentation.Slides[page.Index], index))];
            HasSections = Slides.All(static slide => slide.Slide.Section is not null);
            CoreProperties core = presentation.Properties.Core;
            Language = HtmlDocumentHeader.ResolveLanguage(options.Language, SemanticTextWriter.FindLanguage(core.Language, Slides));
            Title = FirstText(core.Title, fileName, "Presentation");
            Description = FirstText(core.Subject, core.Description);
            Links = new PageLinks(this, _pages);
            Pictures = new WebPictureWriter(this);
            Hooks = new HtmlHookInvoker(this);
            SlideWriter = new SlideContainerWriter(this);
            ct.ThrowIfCancellationRequested();
        }
        catch
        {
            Svg.Dispose();
            throw;
        }
    }

    public Presentation Presentation { get; }

    public HtmlExportOptions Options { get; }

    public SvgDocumentWriter Svg { get; }

    public DiagnosticsReporter Reporter { get; }

    // What the page of the HTML5 export adds to the slides; null for a page without a player.
    public Html5Show? Player { get; set; }

    public WebResourceRegistry Registry { get; }

    public ContentSecurityPolicyBuilder Csp { get; }

    public ResourcePolicyEvaluator Policy { get; }

    public WebPictureWriter Pictures { get; }

    public HtmlHookInvoker Hooks { get; }

    public int TrustedHtmlFragments { get; set; }

    public PageFontCollector Fonts { get; }

    public PageLinks Links { get; }

    public SlideContainerWriter SlideWriter { get; }

    public IReadOnlyList<SlideEntry> Slides { get; }

    // FR-WEB-024: with deck sections the slide titles are one level lower.
    public bool HasSections { get; }

    public string Language { get; }

    public string Title { get; }

    public string Description { get; }

    public bool HasChanged => Presentation.Version != _version;

    public void ThrowIfChanged()
    {
        if (HasChanged)
        {
            WebExportException.Throw(Reporter, DiagnosticDescriptors.PresentationChangedDuringExport2, "The export was abandoned.");
        }
    }

    public IEnumerable<RenderedSlide> BuildSlides(CancellationToken ct)
    {
        int done = 0;

        // A hook may read the model on this thread, which is safe beside builds; one that changes it ends the export.
        foreach (ScenePage page in Svg.Scene.Build(_pages, Options.Runtime.MaxDegreeOfParallelism, ct))
        {
            ct.ThrowIfCancellationRequested();
            ThrowIfChanged();
            yield return new RenderedSlide(Slides[done], page);
            done++;
            Options.Runtime.Progress?.Report(new ExportProgress(done, Slides.Count, ExportProgress.WritePhase));
        }
    }

    /// <summary>Gets what the shapes of a slide draw; the parts of a slide ask one after the other.</summary>
    public SlidePictures GetPictures(RenderedSlide slide)
    {
        if (_drawn is not { } drawn || !ReferenceEquals(drawn.Scene, slide.Scene))
        {
            _drawn = drawn = (slide.Scene, new SlidePictures(slide.Scene.DisplayList));
        }

        return drawn.Pictures;
    }

    public void WriteFile(string path, Action<HtmlWriter> write, CancellationToken ct)
    {
        using var page = new MemoryStream();
        using (var writer = new HtmlWriter(page))
        {
            write(writer);
        }

        ct.ThrowIfCancellationRequested();
        WriteFile(path, "text/html", page.GetBuffer().AsSpan(0, (int)page.Length));
    }

    public void WriteFile(string path, string contentType, ReadOnlySpan<byte> content)
    {
        ThrowIfChanged();
        using Stream file = _output!.CreateFile(path, contentType);
        file.Write(content);
    }

    public void Count(long bytes)
    {
        _bytes += bytes;
    }

    // A style attribute, which the policy allows by its hash.
    public void WriteStyleAttribute(HtmlWriter writer, string value)
    {
        _ = writer.Attribute("style", value);
        _ = Csp.AddStyleAttribute(value);
    }

    // What an SVG picture or an equation inside the page needs from the policy. The markup is that of our own writers, so it is well-formed.
    public void AllowStyles(string markup)
    {
        using var text = new StringReader(markup);
        using var reader = XmlReader.Create(text, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            bool isStyle = reader.LocalName == "style";
            while (reader.MoveToNextAttribute())
            {
                if (reader.Name == "style")
                {
                    if (_styles.Add(reader.Value))
                    {
                        _ = Csp.AddStyleAttribute(reader.Value);
                    }
                }
                else if (reader.LocalName == "href" && reader.Value.StartsWith("data:", StringComparison.Ordinal))
                {
                    Csp.Allow(CspDirective.Image, CspSource.Data);
                }
            }

            _ = reader.MoveToElement();
            if (isStyle && !reader.IsEmptyElement && reader.Read() && reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
            {
                _ = Csp.AddInlineStyle(reader.Value);
            }
        }
    }

    public WebExportResult Complete()
    {
        ExportSummary summary = Svg.Summarize(Slides.Count, _bytes) with { Format = Player is null ? "html" : "html5" };
        return new WebExportResult(summary, _files.AsReadOnly(), Csp.Build()) { TrustedHtmlFragments = TrustedHtmlFragments };
    }

    public void Dispose()
    {
        Svg.Dispose();
    }

    internal static string OneLine(string? text)
    {
        return string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static SlideEntry CreateEntry(Slide slide, int index)
    {
        string title = OneLine(slide.GetTitle());
        return new SlideEntry(slide, index, slide.Index + 1, title.Length == 0 ? FormattableString.Invariant($"Slide {slide.Number}") : title, ElementRef.Of(slide).ToString());
    }

    private static string FirstText(params ReadOnlySpan<string?> values)
    {
        foreach (string? value in values)
        {
            string text = OneLine(value);
            if (text.Length != 0)
            {
                return text;
            }
        }

        return string.Empty;
    }

    // Notes the files and their sizes.
    private sealed class CountingOutput(HtmlExportSession session, IExportOutput inner) : IExportOutput
    {
        public Stream CreateFile(string relativePath, string contentType)
        {
            Stream file = inner.CreateFile(relativePath, contentType);
            session._files.Add(relativePath);
            return new CountedFile(session, file);
        }

        public bool Exists(string relativePath)
        {
            return inner.Exists(relativePath);
        }
    }

    private sealed class CountedFile(HtmlExportSession session, Stream inner) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
            inner.Flush();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            inner.Write(buffer);
            session.Count(buffer.Length);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
