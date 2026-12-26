# 30. HTML, HTML5, Markdown, XAML, GIF and frame player

Status: Draft 0.1 · Area code: WEB · Epic: [E30](../backlog/E30-web-exports.md) · Depends on: [01](01-architecture.md), [03](03-display-list.md), [11](11-text-model.md), [12](12-fonts-text-layout.md), [15](15-media-ole-ink-zoom.md), [19](19-math.md), [20](20-animation-transitions.md), [24](24-scene-construction.md), [25](25-raster-backend.md), [27](27-pdf-export.md), [28](28-xps-export.md), [29](29-svg-emf-export.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope, all in `PowerSharp.Export.Web` unless noted:

- Static HTML export: document, slide-show and per-slide-file layouts; slides as inline or external SVG ([29](29-svg-emf-export.md)) or bitmaps ([25](25-raster-backend.md)); responsive layout; an accessible semantic text layer per slide (headings, lists, tables, links, alternate text, MathML Core for formulas); notes and comments as HTML text; font embedding (WOFF2, WOFF, EOT as P3) with exclusions; developer hooks and a safe HTML builder; resource link-or-embed decisions; video and audio players with captions; picture resolution control.
- Text-to-HTML conversion of text bodies and paragraph ranges, with inheritance limits, clipboard fragment headers and output encodings.
- HTML5 export: slides with transitions and shape animations driven by the timeline engine (S20.03) through a self-contained, keyboard- and screen-reader-accessible player script.
- The web templating pipeline, redesigned as PowerSharp extension points with a safe, logic-less template language, a typed model, outputs, storage and output sinks; the built-in HTML and HTML5 exports are implemented on it.
- Markdown export: all 24 inventoried flavors mapped to explicit feature sets on a CommonMark 0.31.2 and GFM base, export types, image saving callbacks, new-line types, repeated-space handling, slide numbers, comments, hidden slides, and an LLM-friendly prefix-stable profile.
- XAML export (P2): WPF XAML per slide reusing the XPS markup writer ([28](28-xps-export.md)).
- Animated GIF export.
- The frame generator (an `IAsyncEnumerable` of frames) and the per-slide animation player.
- HTML escaping, URL scheme filtering (the `SkipJavaScriptLinks` behaviour is always on), and content-security-policy friendliness.
- The `html`, `html5`, `markdown`, `xaml`, `gif` and `frames` parameters of the shared `exportPresentation` request ([27](27-pdf-export.md) §12), plus `convertTextToHtml` and `renderAnimationFrames`.

Out of scope:

- SWF (Flash) export: not produced; see [37](37-compat-out-of-scope.md) (FR-WEB-399).
- HTML import ([31](31-import.md)); Markdown-to-deck import and deck diffs (chapter 40).
- Video encoding (MP4, WebM): frames are produced, not encoded video ([00](00-overview.md) §3).
- Timeline evaluation semantics ([20](20-animation-transitions.md)); this chapter consumes the timeline engine.

## 2. Normative references

Latest-standards policy (ADR-0008): the newest editions below are normative.

- WHATWG HTML Living Standard: document structure, sections and headings, `main`, `nav`, `section`, `aside`, `figure`, `img` (`alt`), `picture`, `video`, `audio`, `track`, `a` (`rel`, `target`), `template`, `script` (`type="application/json"`), the HTML syntax and its escaping rules, and the `lang` attribute.
- W3C WAI-ARIA 1.2, WAI-ARIA Authoring Practices Guide (carousel pattern), WCAG 2.2 (level AA: 1.1.1, 1.3.1, 1.3.2, 1.4.3, 1.4.10 reflow, 1.4.11, 2.1.1 keyboard, 2.2.2 pause, 2.3.3 animation from interactions, 2.4.1 bypass blocks, 2.4.3 focus order, 2.4.6, 2.4.7, 2.4.11 focus not obscured, 2.5.8 target size, 3.1.1, 3.1.2, 4.1.2), CSS `prefers-reduced-motion` (Media Queries Level 5).
- W3C MathML Core (math in HTML); MathML 4 for conversion details ([19](19-math.md)).
- W3C CSS: Fonts Level 4 (`@font-face`), Transforms, Masking (`clip-path`), Animations, Web Animations Level 1 (keyframe effects driven by the player), Content Security Policy Level 3 (hash sources).
- W3C WOFF 2.0, WOFF 1.0; Embedded OpenType (EOT) W3C member submission (2008).
- W3C WebVTT (captions).
- CommonMark Spec 0.31.2; GitHub Flavored Markdown Spec (tables, strikethrough, autolinks, task lists); RFC 7763 (`text/markdown`) and RFC 7764 (Markdown variants).
- XAML: WPF XAML presentation namespace `http://schemas.microsoft.com/winfx/2006/xaml/presentation` and XAML language namespace `http://schemas.microsoft.com/winfx/2006/xaml`; [MS-XAML] (XAML object mapping).
- GIF89a specification (1990): logical screen descriptor, global and local color tables, graphic control extension, application extension (NETSCAPE2.0 looping), LZW image data.
- HTML Clipboard Format (CF_HTML) as documented by Microsoft (`Version`, `StartHTML`, `EndHTML`, `StartFragment`, `EndFragment`).
- RFC 3986 and RFC 3987 (URIs and IRIs), RFC 2397 (data URIs), RFC 8259 (JSON).

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Visual layer | What a slide looks like in the page: inline SVG, an external SVG, or a bitmap. |
| Semantic layer | Enhancement: per-slide HTML built from the model (title heading, paragraphs, lists, tables, image alternate text, links, MathML), read by assistive technology and search engines; visually hidden by default or shown as a transcript. |
| Resource | A file the page refers to: image, slide SVG, font, media, caption track, stylesheet, script. Each is embedded (data URI or inline) or linked (a file written through `IExportOutput`, [27](27-pdf-export.md) §3.3). |
| Trusted HTML | Markup produced by PowerSharp itself (slide SVG, the semantic layer) and typed as `TrustedHtml`; the only content the template engine writes unescaped. |
| Safe template | A template in the PowerSharp template language (section 6.9): placeholders, sections, conditionals and partials, contextual auto-escaping, no code. |
| Timeline data | JSON describing transitions, click groups and keyframe tracks per slide, produced from the timeline engine and played by the HTML5 player. |
| Flavor feature set | The Markdown constructs PowerSharp writes for a flavor (tables, strikethrough, inline HTML, hard breaks, math, superscript, image size), section 6.11. |
| Prefix-stable | Markdown output where unchanged leading slides produce byte-identical leading output, so prompt caches and diffs stay stable (LLM profile). |

### 3.2 Invariants

1. Every visual comes from display lists through the SVG or raster exporters; web exporters never draw from the model (AP4). The semantic layer and Markdown read the model, because they carry structure, not appearance.
2. Document content is never written unescaped: all writing goes through the context-aware `HtmlBuilder`, the template engine's auto-escaping or the Markdown escaper.
3. Output never contains `javascript:`, `vbscript:` or non-image `data:` URLs, inline event-handler attributes or third-party scripts; the only script is PowerSharp's own player (HTML5 and the slide-show layout), whose hash is reported for CSP.
4. Output is deterministic (C8): file names, IDs, resource order, JSON and markup are functions of content and options.
5. Accessible by default (Enhancement): default HTML output meets WCAG 2.2 AA for everything PowerSharp controls (structure, navigation, player); deck-content issues (contrast, alternate text) are reported by lint ([38](38-ai-agent-interface.md) PSL3810, PSL3823).
6. No network access: external URLs are written, never fetched.

### 3.3 HTML API sketch

```csharp
namespace PowerSharp.Export.Web;

public static class HtmlExport
{
    public static WebExportResult SaveAsHtml(this Presentation presentation, IExportOutput output, HtmlExportOptions? options = null, CancellationToken ct = default);
    public static WebExportResult SaveAsHtml(this Presentation presentation, Stream singleFile, HtmlExportOptions? options = null, CancellationToken ct = default); // everything embedded
    public static string ToHtml(this Slide slide, HtmlExportOptions? options = null);                                    // one slide fragment
}

public sealed record HtmlExportOptions
{
    public HtmlLayout Layout { get; init; } = HtmlLayout.Document;               // Document, SlideShow, SlidePerFile
    public SlideImageFormat SlideImages { get; init; } = SlideImageFormat.Svg();  // chapter 29
    public HtmlSlideEmbedding SlideEmbedding { get; init; } = HtmlSlideEmbedding.Inline; // Inline (inline SVG / data URI), External
    public HtmlSemanticLayer SemanticLayer { get; init; } = HtmlSemanticLayer.VisuallyHidden; // VisuallyHidden, Visible, None
    public bool Responsive { get; init; } = true;
    public bool ShowSlideTitles { get; init; } = true;
    public string? Css { get; init; }                                            // appended stylesheet; sanitized (section 6.5)
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;
    public HtmlNotesOptions Notes { get; init; } = new();                        // notes and comments as HTML text
    public HtmlFontOptions Fonts { get; init; } = new();
    public HtmlMediaOptions Media { get; init; } = new();
    public HtmlImageOptions Images { get; init; } = new();
    public HtmlResourcePolicy? ResourcePolicy { get; init; }                     // link/embed/ignore decisions
    public Func<WebResource, string, string>? ResourceUrl { get; init; }         // (resource, referring page path) → href
    public HtmlTemplateSet Templates { get; init; } = HtmlTemplateSet.Default;   // the markup of the pages (section 3.6)
    public HtmlHooks? Hooks { get; init; }                                       // developer hooks with a safe builder
    public bool OpenExternalLinksInNewTab { get; init; }                         // target=_blank rel="noopener noreferrer"
    public string Language { get; init; } = "";                                  // BCP 47; "" = deck language
    public RenderOptions Rendering { get; init; } = RenderOptions.Default;      // chapter 24: ink, ligatures
    public ExportRuntimeOptions Runtime { get; init; } = new();
    public void Validate();
}
public enum HtmlLayout { Document, SlideShow, SlidePerFile }
public enum HtmlSlideEmbedding { Inline, External }
public enum HtmlSemanticLayer { VisuallyHidden, Visible, None }

public sealed record HtmlNotesOptions(HtmlSidePlacement Notes = HtmlSidePlacement.None, HtmlSidePlacement Comments = HtmlSidePlacement.None,
    bool CommentsWithoutAuthor = true)
{
    public static HtmlNotesOptions FromPageLayout(PageLayoutOptions layout);     // FR-WEB-084
}
public enum HtmlSidePlacement { None, Below, Aside }

public sealed record HtmlFontOptions
{
    public HtmlFontEmbedding Embedding { get; init; } = HtmlFontEmbedding.Woff2;  // None, Woff2, Woff, Eot (P3), Link
    public IReadOnlyList<string> ExcludedFamilies { get; init; } = [];           // never embedded (system fonts)
    public bool Subset { get; init; } = true;
}
public enum HtmlFontEmbedding { None, Woff2, Woff, Eot, Link }

public sealed record HtmlMediaOptions
{
    public HtmlMediaMode Mode { get; init; } = HtmlMediaMode.Players;             // Players, Posters, Omit
    public HtmlResourceMode Files { get; init; } = HtmlResourceMode.Link;         // Link, Embed
    public long MaxEmbeddedBytes { get; init; } = 10 * 1024 * 1024;               // larger media are linked (PS3009)
    public string? BaseUri { get; init; }                                         // absolute base for media URLs
    public bool Captions { get; init; } = true;                                   // WebVTT tracks from captions (chapter 15)
}
public enum HtmlMediaMode { Players, Posters, Omit }
public enum HtmlResourceMode { Link, Embed }

public sealed record HtmlImageOptions(int JpegQuality = 90, float? SufficientResolution = 150f, bool DeleteCroppedAreas = true);

// Link-or-embed decision per resource (replaces controller interfaces).
public delegate HtmlResourceDecision HtmlResourcePolicy(WebResource resource);
public readonly record struct HtmlResourceDecision(HtmlResourceDecisionKind Kind, string? Url = null);
public enum HtmlResourceDecisionKind { Default, Link, Embed, Ignore }
public sealed record WebResource(int Id, WebResourceKind Kind, string MediaType, string SuggestedPath, string? SemanticName, BlobId? Content, ElementRef? Source);
public enum WebResourceKind { SlideSvg, SlideImage, Picture, Font, Video, Audio, CaptionTrack, Poster, Stylesheet, Script }

// Developer hooks with a context-escaping builder (replaces formatter, formatting-controller and generator types).
public sealed record HtmlHooks(
    Action<HtmlHookContext, IHtmlBuilder>? DocumentStart = null, Action<HtmlHookContext, IHtmlBuilder>? DocumentEnd = null,
    Action<HtmlHookContext, IHtmlBuilder>? SlideStart = null, Action<HtmlHookContext, IHtmlBuilder>? SlideEnd = null,
    Action<HtmlHookContext, IHtmlBuilder>? ShapeStart = null, Action<HtmlHookContext, IHtmlBuilder>? ShapeEnd = null,
    Func<HtmlFontContext, bool>? Font = null);                                     // return false to skip a font

public sealed class HtmlHookContext
{
    public Presentation Presentation { get; }
    public Slide? Slide { get; } public Shape? Shape { get; } public ElementRef? Ref { get; }
    public int SlideIndex { get; } public int PreviousSlideIndex { get; } public int NextSlideIndex { get; } // -1 when none
    public SizeF SlideImageSize { get; } public SvgUnit SlideImageUnit { get; } public string SlideImageUnitCode { get; } // "px", "pt", …
}
public sealed class HtmlFontContext { public string Family { get; } public FontStyleFlags Style { get; } public string MediaType { get; } public ReadOnlyMemory<byte> Data { get; } }

public interface IHtmlBuilder                                                    // all methods escape for their context
{
    IHtmlBuilder StartElement(string name);                                       // validated element name
    IHtmlBuilder Attribute(string name, string value);                            // validated name; value escaped; URL attributes scheme-checked
    IHtmlBuilder Text(string text);                                               // escaped text
    IHtmlBuilder EndElement();
    IHtmlBuilder TrustedHtml(string html);                                        // raw markup from the caller's own code, never from document content
}

public sealed record WebExportResult(ExportSummary Summary, IReadOnlyList<string> Files, string ContentSecurityPolicy)
{
    public int TrustedHtmlFragments { get; init; }                               // uses of IHtmlBuilder.TrustedHtml
}
```

### 3.4 Text-to-HTML API sketch

```csharp
public static class TextHtml
{
    public static string ToHtml(this TextBody text, TextToHtmlOptions? options = null);
    public static string ToHtml(this TextBody text, int firstParagraph, int paragraphCount, TextToHtmlOptions? options = null);
    public static byte[] ToHtmlBytes(this TextBody text, TextToHtmlOptions? options = null); // encoded, optional clipboard header
}
public sealed record TextToHtmlOptions
{
    public TextInheritanceScope Inheritance { get; init; } = TextInheritanceScope.All; // All, TextBody, ParagraphOnly
    public bool ClipboardFragmentHeader { get; init; }                                  // CF_HTML header (section 6.7)
    public string Encoding { get; init; } = "utf-8";                                    // any encoding name the runtime supports
    public HtmlResourcePolicy? ResourcePolicy { get; init; }                           // picture bullets and inline images
    public IExportOutput? Resources { get; init; }                                      // where linked resources go
    public bool MathAsMathML { get; init; } = true;                                     // MathML Core for formulas
    public IDiagnosticsSink? Diagnostics { get; init; }                                  // dropped links, PS3007, PS3008
}
public enum TextInheritanceScope { All, TextBody, ParagraphOnly }
```

### 3.5 HTML5 API sketch

```csharp
public static class Html5Export
{
    public static WebExportResult SaveAsHtml5(this Presentation presentation, IExportOutput output, Html5ExportOptions? options = null, CancellationToken ct = default);
    public static WebExportResult SaveAsHtml5(this Presentation presentation, Stream singleFile, Html5ExportOptions? options = null, CancellationToken ct = default);
}
public sealed record Html5ExportOptions
{
    public bool AnimateTransitions { get; init; } = true;
    public bool AnimateShapes { get; init; } = true;
    public HtmlResourceMode Resources { get; init; } = HtmlResourceMode.Embed;    // Embed = single self-contained file
    public Html5PlayerOptions Player { get; init; } = new();
    public HtmlSemanticLayer SemanticLayer { get; init; } = HtmlSemanticLayer.VisuallyHidden;
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;
    public HtmlNotesOptions Notes { get; init; } = new();                       // notes shown in a presenter panel (P2)
    public HtmlFontOptions Fonts { get; init; } = new();
    public HtmlMediaOptions Media { get; init; } = new();
    public HtmlImageOptions Images { get; init; } = new();
    public RenderOptions Rendering { get; init; } = RenderOptions.Default;
    public ExportRuntimeOptions Runtime { get; init; } = new();
}
public sealed record Html5PlayerOptions
{
    public bool Controls { get; init; } = true;                                  // previous, next, play/pause, full screen
    public bool Keyboard { get; init; } = true;
    public bool HashNavigation { get; init; } = true;                            // #slide=3&step=2
    public bool AutoPlay { get; init; }                                          // follow advance timings
    public bool Loop { get; init; }
    public bool RespectReducedMotion { get; init; } = true;
    public bool ExternalScript { get; init; }                                    // player.js file instead of inline (strict CSP)
}
```

### 3.6 Web templating pipeline sketch

```csharp
namespace PowerSharp.Export.Web.Templating;

public sealed class WebExportPipeline                         // replaces the document/input/output/storage design
{
    public WebExportPipeline(WebPipelineOptions? options = null);
    public WebTemplateSet Templates { get; }                  // named templates (input)
    public WebOutput Output { get; }                          // files to produce
    public WebStorage Global { get; }                         // values shared by all templates
    public ValueTask SaveAsync(IWebOutputSink sink, CancellationToken ct = default);
}
public sealed record WebPipelineOptions
{
    public IWebTemplateEngine Engine { get; init; } = SafeTemplateEngine.Instance;
    public bool EmbedImages { get; init; }
    public bool AnimateTransitions { get; init; } = true;
    public bool AnimateShapes { get; init; } = true;
    public WebTemplateLimits Limits { get; init; } = new();   // template size, output size, loop iterations, partial depth
}
public sealed class WebTemplateSet
{
    public void Add(string key, string templateText);                       // compiled immediately; errors carry line and column
    public void AddEmbedded(string key, WebTemplateSource source);           // built-in or caller-provided source, no file paths
    public bool Contains(string key);
}
public interface IWebTemplateEngine { IWebTemplate Compile(string key, string templateText); }
public interface IWebTemplate { void Render(WebTemplateContext context, TextWriter output); }

public sealed class WebTemplateContext                        // typed access via WebValue, no reflection
{
    public WebValue Model { get; }
    public WebOutput Output { get; }
    public WebStorage Local { get; }
    public WebStorage Global { get; }
    public WebTemplateContext WithModel(WebValue subModel);   // replaces the generic sub-model method
}
public abstract record WebValue                                // string, number, bool, array, object, trusted HTML, JSON, resource
{
    public static WebValue From(string? value); public static WebValue From(double value); public static WebValue From(bool value);
    public static WebValue Array(IEnumerable<WebValue> items); public static WebValue Object(IEnumerable<KeyValuePair<string, WebValue>> members);
    public static WebValue Trusted(TrustedHtml html); public static WebValue Json(ReadOnlyMemory<byte> utf8Json); public static WebValue Resource(WebOutputFile file);
}
public static class WebModel { public static WebValue FromPresentation(Presentation presentation, WebModelOptions? options = null); }
public sealed record WebModelOptions    // Html (HtmlExportOptions) decides the content; without Output everything is embedded
{ HtmlExportOptions Html; bool EmbedImages = true; bool AnimateTransitions; bool AnimateShapes; WebOutput? Output; }

public sealed class WebStorage
{
    public void Put(string key, WebValue value);
    public bool TryGet(string key, out WebValue value);
    public bool ContainsKey(string key);
}
public sealed class WebOutput
{
    public WebOutputFile AddTemplate(string path, string templateKey, WebValue model);
    public WebOutputFile AddImage(string path, ImageRef image);
    public WebOutputFile AddMedia(string path, MediaRef media);
    public WebOutputFile AddFont(string path, IFontFaceRef font, HtmlFontEmbedding format);
    public WebOutputFile AddText(string path, string text, string mediaType);
    public void BindResource(WebOutputFile file, object modelObject);       // associates a model object with its file
    public string? GetResourcePath(object modelObject);                     // path of the bound file, or null
}
public abstract class WebOutputFile
{
    public string Path { get; } public string MediaType { get; }
    public abstract ValueTask WriteAsync(Stream destination, CancellationToken ct);
}
public interface IWebOutputSink { ValueTask SaveAsync(WebOutputFile file, CancellationToken ct); } // e.g. over IExportOutput
public static class WebOutputSinks { public static IWebOutputSink To(IExportOutput output); }
```

The HTML export is made from templates of the same engine. `HtmlTemplateSet` has `Default`, `Keys`, `GetText(key)` and `With(key, text)`. Its keys are the pages `html-document`, `html-slideshow`, `html-index` and `html-slide`, and the partials `html-head`, `html-header`, `html-list`, `html-slides`, `html-controls`, `html-steps` and `html-foot`.

### 3.7 Markdown API sketch

```csharp
namespace PowerSharp.Export.Web;                    // not .Templating: only the pipeline types of section 3.6 are in the Templating namespace

public static class MarkdownExport
{
    public static MarkdownExportResult SaveAsMarkdown(this Presentation presentation, IExportOutput output, MarkdownExportOptions? options = null, CancellationToken ct = default);
    public static string ToMarkdown(this Presentation presentation, MarkdownExportOptions? options = null);   // images via callback or omitted
}
public sealed record MarkdownExportOptions
{
    public MarkdownFlavor Flavor { get; init; } = MarkdownFlavor.Default;          // 24 flavors; Default = CommonMark + GFM tables
    public MarkdownProfile Profile { get; init; } = MarkdownProfile.Standard;     // Standard, LlmFriendly (Enhancement)
    public MarkdownExportType ExportType { get; init; } = MarkdownExportType.Sequential; // Sequential, TextOnly, Visual
    public string FileName { get; init; } = "presentation.md";
    public string ImagesFolder { get; init; } = "images";                         // relative to the Markdown file
    public string BaseUrl { get; init; } = "";                                    // prefix for image links
    public MarkdownNewLine NewLine { get; init; } = MarkdownNewLine.Lf;           // CrLf, Lf, Cr
    public RepeatedSpaceHandling RepeatedSpaces { get; init; } = RepeatedSpaceHandling.None; // None, AlternateToNbsp, AllButFirstToNbsp
    public bool RemoveEmptyLines { get; init; }
    public bool IncludeHiddenSlides { get; init; }
    public bool IncludeNotes { get; init; } = true;
    public bool IncludeComments { get; init; }
    public bool ShowSlideNumbers { get; init; }
    public string SlideNumberFormat { get; init; } = "Slide {0}";                 // {0} = number, {1} = count (not in LlmFriendly)
    public bool IncludeRefs { get; init; }                                        // HTML comments with slide and shape refs (forced in LlmFriendly)
    public MarkdownImageSaving? ImageSaving { get; init; }                        // raster and SVG pictures
    public SlideImageFormat VisualImages { get; init; } = SlideImageFormat.Bitmap(); // for ExportType.Visual
    public RenderOptions Rendering { get; init; } = new();                        // fonts of the slide images
    public ExportRuntimeOptions Runtime { get; init; } = new();
}
public enum MarkdownFlavor
{
    Default, CommonMark, Github, GitLab, Gruber, MultiMarkdown, MarkdownExtra, Pandoc, Kramdown, Markua, Maruku, Markdown2,
    Remarkable, Showdown, Ghost, Haroopad, IaWriter, Redcarpet, ScholarlyMarkdown, Taiga, Trello, S9ETextFormatter, XWiki, StackOverflow,
}
public enum MarkdownProfile { Standard, LlmFriendly, PowerSharpRoundTrip }
public enum MarkdownExportType { Sequential, TextOnly, Visual }
public enum MarkdownNewLine { CrLf, Lf, Cr }
public enum RepeatedSpaceHandling { None, AlternateToNbsp, AllButFirstToNbsp }

public delegate string? MarkdownImageSaving(MarkdownImageContext image);         // return a link, or null to save by default
public sealed class MarkdownImageContext
{
    public ElementRef Source { get; } public string MediaType { get; } public bool IsSvg { get; }
    public ReadOnlyMemory<byte> Data { get; } public string SuggestedPath { get; } public string AltText { get; }
}
public sealed record MarkdownExportResult(ExportSummary Summary, IReadOnlyList<string> Files, MarkdownFeatureSet FeaturesUsed);
public sealed record MarkdownFeatureSet(bool Tables, bool Strikethrough, bool InlineHtml, HardBreakStyle HardBreaks, MathSyntax Math,
    SuperscriptSyntax Superscript, bool FencedCode, ImageSizeSyntax ImageSize);
public enum HardBreakStyle { TrailingSpaces, Backslash, HtmlBreak }
public enum MathSyntax { None, Dollar, DoubleDollar, BackslashParen, DollarBacktick }
public enum SuperscriptSyntax { None, Caret, Html }
public enum ImageSizeSyntax { None, Html, BraceAttributes, KramdownAttributes }
```

### 3.8 XAML, GIF and frame sketches

```csharp
namespace PowerSharp.Export.Web;                    // XAML and GIF export; the frame generator below is in PowerSharp.Rendering.Animation

public static class XamlExport                                                   // P2
{
    public static WebExportResult SaveAsXaml(this Presentation presentation, IExportOutput output, XamlExportOptions? options = null, CancellationToken ct = default);
}
public sealed record XamlExportOptions
{
    public bool IncludeHiddenSlides { get; init; }
    public XamlTextMode Text { get; init; } = XamlTextMode.Glyphs;
    public string FileNamePattern { get; init; } = "slide-{0}.xaml";
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;
    public RenderOptions Rendering { get; init; } = new();                       // fonts and diagnostics, as in the other exports
    public ExportRuntimeOptions Runtime { get; init; } = new();
}
public enum XamlTextMode { Glyphs, Outlines }

public static class GifExport
{
    public static GifExportResult SaveAsGif(this Presentation presentation, Stream output, GifExportOptions? options = null, CancellationToken ct = default);
}
public sealed record GifExportOptions
{
    public PixelSize? FrameSize { get; init; }                                   // null = slide size at 96 DPI, long edge capped at 1,280
    public bool IncludeHiddenSlides { get; init; }
    public int TransitionFramesPerSecond { get; init; } = 25;                     // 1..50
    public TimeSpan DefaultSlideDuration { get; init; } = TimeSpan.FromSeconds(1); // slides without an advance time
    public bool AnimateShapes { get; init; }                                     // include shape animations, not only transitions
    public TimeSpan ClickStepDuration { get; init; } = TimeSpan.FromSeconds(1);  // hold after each click-triggered step
    public int LoopCount { get; init; }                                          // 0 = forever
    public GifPalette Palette { get; init; } = GifPalette.PerFrame;              // Global, PerFrame
    public GifDither Dither { get; init; } = GifDither.FloydSteinberg;           // None, FloydSteinberg
    public bool OptimizeFrames { get; init; } = true;                            // changed-rectangle frames with transparency
    public RenderOptions Rendering { get; init; } = new();                       // fonts and diagnostics, as in the other exports
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;
    public ExportRuntimeOptions Runtime { get; init; } = new();
}
public enum GifPalette { Global, PerFrame }
public enum GifDither { None, FloydSteinberg }
public sealed record GifExportResult(ExportSummary Summary, int FrameCount, TimeSpan TotalDuration);

namespace PowerSharp.Rendering.Animation;   // next to the timeline engine of chapter 20 (SlideTimeline, PresentationTimeline, TransitionComposer)

// Rendered frames: chapter 20 enumerates timeline states (AnimationFrame); this layer turns them into images or display lists.
public static class FrameGenerator
{
    public static IAsyncEnumerable<RenderedFrame> GenerateAsync(Presentation presentation, FrameGenerationOptions? options = null, CancellationToken ct = default);
    public static IEnumerable<RenderedFrame> Generate(Presentation presentation, FrameGenerationOptions? options = null, CancellationToken ct = default);
    public static IReadOnlyList<SlideAnimationPlayer> CreatePlayers(Presentation presentation, FrameGenerationOptions? options = null);
}
public sealed record FrameGenerationOptions
{
    public double FramesPerSecond { get; init; } = 30;                           // 1..120, passed to FrameEnumerationOptions
    public PixelSize? FrameSize { get; init; }                                   // null = slide size at 96 DPI
    public bool IncludeTransitions { get; init; } = true;
    public bool AnimateShapes { get; init; } = true;                             // false = only transitions and holds
    public bool IncludeHiddenSlides { get; init; }
    public TimeSpan DefaultSlideDuration { get; init; } = TimeSpan.FromSeconds(2); // hold for slides without an advance time
    public TimeSpan ClickStepDuration { get; init; } = TimeSpan.FromSeconds(1);  // AdvancePolicy.ClickAfterDelay delay
    public bool ReducedMotion { get; init; }                                     // Enhancement: TimelineOptions.ReducedMotion (chapter 20)
    public FrameContent Content { get; init; } = FrameContent.Images;            // Images, DisplayLists
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;
    public int MaxFrames { get; init; } = 100_000;                               // at most LargestMaxFrames
    public const int LargestMaxFrames = 1_000_000;
    public RenderOptions Rendering { get; init; } = new();                       // fonts, diagnostics and visibility; page layout and animation state are not used
}
public enum FrameContent { Images, DisplayLists }
public enum FramePhase { Transition, Animation, Hold }

public sealed class RenderedFrame : IDisposable                                   // pooled pixels returned on Dispose
{
    public long Index { get; } public int SlideNumber { get; } public ElementRef Slide { get; }
    public TimeSpan Time { get; } public TimeSpan SlideTime { get; } public TimeSpan Duration { get; } public FramePhase Phase { get; }
    public AnimationFrame State { get; }                                         // the chapter 20 timeline frame (state, transition progress)
    public bool SameAsPrevious { get; }                                          // from the timeline frame; lets encoders merge frames
    public RasterImage? Image { get; } public DisplayList? DisplayList { get; }
}
public sealed class SlideAnimationPlayer : IDisposable                            // per-slide player over SlideTimeline; keeps a render session
{
    public Slide Slide { get; } public SlideTimeline Timeline { get; }
    public TimeSpan Duration { get; } public IReadOnlyList<TimeSpan> StepStarts { get; }
    public DisplayList GetDisplayList(TimeSpan time);
    public RasterImage RenderFrame(TimeSpan time, RasterOptions? options = null);
}
```

## 4. Functional requirements

### 4.1 Shared web export infrastructure

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-WEB-001 | `PowerSharp.Export.Web` MUST provide the HTML, text-to-HTML, HTML5, Markdown, XAML and GIF entry points of section 3, and `PowerSharp.Rendering` the frame generator, each with at most one options parameter and a `CancellationToken` where the operation is long-running. | P1 | M6 | A |
| IR-WEB-002 | Options MUST validate their ranges with an `ArgumentException` naming the property: JPEG quality 1–100, sufficient resolution 36–2400 or null, `MaxEmbeddedBytes` 0–2 GiB, GIF transition rate 1–50, frame rate 1–120, `MaxFrames` 1–1,000,000, file names as relative export paths, `SlideNumberFormat` with at most one `{0}` and one `{1}`, `Css` at most 1 MiB, languages as BCP 47 tags. | P1 | M6 | U |
| IR-WEB-003 | Every web exporter MUST implement `IPageExporter` (or the multi-file equivalent) and be reachable from `PowerSharp.Conversion` without reflection. | P1 | M6 | U |
| IR-WEB-004 | The only public interfaces MUST be the extension points `IHtmlBuilder`, `IWebTemplateEngine`, `IWebTemplate` and `IWebOutputSink`; all other public types MUST be sealed classes or records (ADR-0001). | P1 | M6 | A |
| IR-WEB-005 | `WebExportResult` MUST list the files written in write order and a content-security-policy string with hash sources for every inline script and style. | P1 | M6 | U |
| FR-WEB-001 | Web exports MUST NOT change the presentation; a version change during an export (for example from a hook) MUST fail with `PS3001`. | P1 | M6 | U |
| FR-WEB-002 | Identical inputs, options and fonts MUST produce byte-identical files and identical file lists, for any `MaxDegreeOfParallelism`. | P1 | M6 | U |
| FR-WEB-003 | Multi-file exports MUST write through `IExportOutput`; single-file overloads MUST embed every resource (data URIs, inline SVG, inline styles and scripts). | P1 | M6 | U |
| FR-WEB-004 | All document-derived output MUST be escaped for its context: HTML text (`&`, `<`, `>`), double-quoted attribute values (`&`, `"`, `<`, `>`), URLs (validated and percent-encoded), CSS strings, and JSON inside `<script>` (`<`, `>`, `&`, U+2028 and U+2029 as `\u` escapes). | P1 | M6 | U |
| FR-WEB-005 | URLs MUST be limited to `http`, `https`, `mailto`, `tel`, `ftp`, relative references and fragments, plus `data:image/*` and `data:font/*` for embedded resources; any other scheme (including `javascript:`, `vbscript:` and other `data:` types) MUST be dropped with `PS3002` (warning). This is the `SkipJavaScriptLinks` behaviour, always on. | P1 | M6 | U |
| FR-WEB-006 | With `OpenExternalLinksInNewTab`, absolute external links MUST carry `target="_blank"` and `rel="noopener noreferrer"`. | P2 | M6 | U |
| FR-WEB-007 | Output MUST NOT contain inline event-handler attributes or scripts other than PowerSharp's own player; the result's CSP string MUST be `default-src 'none'` plus the `img-src`, `media-src`, `font-src`, `style-src` and `script-src` sources the files need, with SHA-256 hashes for inline blocks. | P1 | M6 | U |
| FR-WEB-008 | HTML files MUST be UTF-8 without BOM and start with `<!DOCTYPE html>`, `<html lang>`, `<meta charset="utf-8">`, `<meta name="viewport" content="width=device-width, initial-scale=1">` and `<meta name="generator" content="PowerSharp <version>">`. | P1 | M6 | U |
| FR-WEB-009 | Markup MUST follow the HTML syntax: lowercase names, void elements without end tags, double-quoted attributes in a fixed order. | P1 | M6 | U |
| FR-WEB-010 | The page language MUST come from `Language` or the deck's default language, and elements whose content language differs MUST carry `lang`. | P1 | M6 | U |
| FR-WEB-011 | Page selection and hidden slides MUST follow [27](27-pdf-export.md) §4.2. | P1 | M6 | U |
| FR-WEB-012 | Exports MUST report progress per slide and honour cancellation between slides and inside image, font and media handling. | P1 | M6 | U |
| FR-WEB-013 | Resource paths MUST be deterministic: `slides/slide-<n>.svg` or `.png`, `images/<sha256-12>.<ext>`, `fonts/<family-hash>.<ext>`, `media/<sha256-12>.<ext>`, `captions/<sha256-12>.vtt`, `assets/powersharp-<version>.css` and `.js`. | P1 | M6 | U |
| FR-WEB-014 | Resources with the same content MUST be written once per export and shared by every page that uses them. | P1 | M6 | U |
| FR-WEB-015 | `ResourceUrl` MUST receive each resource and the referring page's path and return its `href`; the default MUST be the relative path from the referring page, percent-encoded per segment. | P1 | M6 | U |

### 4.2 Static HTML structure and accessibility

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-020 | The `Document` layout MUST write `index.html` with a skip link, a `<header>` holding the deck title as `<h1>`, a `<nav aria-label="Slides">` with a list of links to every slide, and a `<main>` with one `<section id="slide-<n>" aria-labelledby>` per slide containing its title heading, visual layer, semantic layer, notes and comments. | P1 | M6 | U |
| FR-WEB-021 | The `SlideShow` layout MUST show one slide at a time following the carousel pattern (container `role="region"` with `aria-roledescription="carousel"`; slides `role="group"`, `aria-roledescription="slide"`, `aria-label="<n> of <count>: <title>"`), with previous and next buttons, ArrowLeft, ArrowRight, PageUp, PageDown, Home and End keys, and a polite live region that announces the current slide; without script it MUST degrade to the `Document` layout. | P1 | M6 | U, V |
| FR-WEB-022 | The `SlidePerFile` layout MUST write `index.html` with the table of contents and `slide-<n>.html` files, each with a `<nav>` holding first, previous (`rel="prev"`), next (`rel="next"`) and index links. | P1 | M6 | U |
| FR-WEB-023 | Every page MUST begin with a skip link to `<main>` as its first focusable element (WCAG 2.4.1). | P1 | M6 | U |
| FR-WEB-024 | Headings MUST NOT skip levels: `<h1>` for the deck title, `<h2>` for slide titles, or `<h2>` for deck sections and `<h3>` for slide titles when the deck has sections; slide titles MUST be visible when `ShowSlideTitles` is true and visually hidden otherwise. | P1 | M6 | U |
| FR-WEB-025 | When a semantic layer is written, the visual layer MUST be hidden from assistive technology (`aria-hidden="true"` and `focusable="false"` on inline SVG, `alt=""` on images) so content is not read twice; with `SemanticLayer = None`, inline SVG MUST carry the accessibility markup of [29](29-svg-emf-export.md) and bitmap slides `alt` text built from the slide title and text (at most 1,000 characters). | P1 | M6 | U |
| FR-WEB-026 | Enhancement: the semantic layer MUST be built from the model in reading order: paragraphs as `<p>`; bulleted and numbered paragraphs as nested `<ul>`/`<ol>` (with `start` and `type` from numbering schemes); tables as `<table>` with `<caption>` (none for a table without a description or name), `<th scope>` for header rows and columns and `rowspan`/`colspan` for merges; pictures, charts, SmartArt and graphic frames as `<figure>` with `alt` text and `<figcaption>`; hyperlinks as filtered `<a href>`; formulas as MathML Core; decorative elements omitted. | P1 | M6 | U |
| FR-WEB-027 | Enhancement: charts MUST also appear in the semantic layer as a data table (categories, series, values): a row for each category and a column for each series; the points of scatter and bubble charts are rows of series, X, Y and size. Values have the number formats of the chart. The table has at most 100 rows and 20 series, and cells of at most 200 characters; its caption says what was left out. SmartArt MUST appear as nested lists of its node text. | P1 | M6 | U |
| FR-WEB-028 | `VisuallyHidden` MUST use a visually-hidden class (1 px box, `clip-path: inset(50%)`, `overflow: hidden`, `white-space: nowrap`) so the layer is read but not shown; `Visible` MUST show it below the slide as a transcript. | P1 | M6 | U |
| FR-WEB-029 | Every interactive element MUST be reachable by keyboard in DOM order, with a visible focus indicator of at least 2 px and 3:1 contrast that is not obscured (WCAG 2.4.7, 2.4.11); duplicate link tab stops inside hidden visual layers MUST carry `tabindex="-1"`. | P1 | M6 | U, V |
| FR-WEB-030 | Navigation buttons and controls MUST be at least 24 × 24 CSS px (WCAG 2.5.8) and have accessible names. | P1 | M6 | U |
| FR-WEB-031 | Responsive pages MUST reflow at 320 CSS px width without horizontal page scrolling, scaling slides to the width (WCAG 1.4.10). | P1 | M6 | V |
| FR-WEB-032 | Chrome PowerSharp draws (navigation, buttons, panels) MUST meet 4.5:1 text contrast and 3:1 non-text contrast in light and dark color schemes. | P1 | M6 | V |
| FR-WEB-033 | The default stylesheet MUST be team-authored, versioned and themeable through CSS custom properties, written inline in single-file exports and as `assets/powersharp-<version>.css` otherwise. | P1 | M6 | U |
| FR-WEB-034 | `Css` MUST be appended after the default stylesheet when it is safe. A stylesheet with `@import`, `url()`, another function that loads something, an escape, `</` or a legacy script construct MUST be left out as a whole with `PS3003` (warning) and never repaired, so pages never fetch remote resources. | P1 | M6 | U |
| FR-WEB-035 | `<title>` MUST be the deck title property, else the output file name, else `Presentation`; `<meta name="description">` MUST be the deck subject or description when present. | P2 | M6 | U |
| FR-WEB-036 | The default stylesheet MUST include a print style that puts one slide per page and hides navigation. | P2 | M6 | V |
| FR-WEB-037 | The `Document` and `SlidePerFile` layouts MUST work without script. | P1 | M6 | U |
| FR-WEB-038 | Exports of the accessibility fixture decks MUST have zero automated accessibility violations (axe-core, WCAG 2.2 A and AA rules) for everything except deck-content findings that lint reports. | P1 | M6 | C |

### 4.3 Slide visual layer

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-050 | SVG slides embedded inline MUST be written with `ToSvgString` and the ID prefix `s<n>-`, so IDs stay unique when many slides share a page. | P1 | M6 | U |
| FR-WEB-051 | External SVG slides MUST be written as self-contained files (data-URI images and fonts, because browsers do not load external resources for SVG used as an image) and referenced with `<img>` carrying `width` and `height`. | P1 | M6 | U |
| FR-WEB-052 | Bitmap slides MUST be PNG or JPEG at the chosen scale of the slide size at 96 DPI, with `width` and `height` attributes, and SHOULD add a 2× `srcset` candidate. | P1 | M6 | U |
| FR-WEB-053 | With `Responsive`, each slide container MUST use `aspect-ratio` equal to the slide size, `max-width: 100%`, and a visual layer scaled to the container width. | P1 | M6 | V |
| FR-WEB-054 | Hyperlinks on bitmap and external-SVG slides MUST be absolutely positioned `<a>` overlays covering the link regions in percentages of the slide, with accessible names from the link text or screen tip. | P1 | M6 | U, V |
| FR-WEB-055 | Inline SVG slides MUST share the page's font declarations (fonts embedded once per page, section 4.4) instead of embedding fonts per slide. | P1 | M6 | U |
| FR-WEB-056 | Static HTML MUST NOT animate; transitions and animations are HTML5 export only. | P1 | M6 | U |

### 4.4 Fonts in HTML

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-070 | With `Woff2` (default), fonts used by SVG text MUST be embedded once per page (single file) or once per export (multi-file) as subsets accumulated over all slides, in `@font-face` rules with `font-display: block`; in single-file pages the font `<style>` MUST be written at the end of `<body>` so pages stream without a second pass, inside an `<svg aria-hidden="true" display="none">`, because HTML allows no `<style>` element in the body itself. | P1 | M6 | U |
| FR-WEB-071 | `Woff` MUST embed WOFF 1.0; `Link` MUST write font files through the output and reference them; `Eot` (P3) MUST add an `embedded-opentype` source before the WOFF2 source. | P2 | M6 | U |
| FR-WEB-072 | `None` and families in `ExcludedFamilies` (case-insensitive) MUST NOT be embedded; their text uses the family names. | P1 | M6 | U |
| FR-WEB-073 | Fonts that may not be embedded (`fsType`) MUST NOT be embedded; their text follows the outline rule of [29](29-svg-emf-export.md) FR-SVG-066. | P1 | M6 | U |
| FR-WEB-074 | The `Font` hook MUST be called once per embedded face with its data; returning false MUST treat the face as excluded. | P2 | M6 | U |
| FR-WEB-075 | The visible transcript and HTML notes MUST use the theme font names with generic fallbacks and no embedded data. | P2 | M6 | U |

### 4.5 Notes and comments

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-080 | Notes with placement `Below` MUST follow the slide as `<aside aria-label="Speaker notes">` holding the notes as semantic HTML; `Aside` MUST place them in a side column on wide viewports and below on narrow ones; `None` MUST omit them. | P1 | M6 | U, V |
| FR-WEB-081 | Comments with placement `Below` or `Aside` MUST be a `<section aria-label="Comments">` with one `<article>` per comment (author, `<time datetime>`, text) and nested replies; `CommentsWithoutAuthor` MUST control whether comments without an author are included. | P1 | M6 | U |
| FR-WEB-082 | Comment anchors SHOULD be shown as numbered markers on the slide linking to their comment entries. | P2 | M6 | V |
| FR-WEB-083 | Notes and comment text MUST be converted with the text-to-HTML converter at `ParagraphOnly` inheritance, keeping list structure. | P1 | M6 | U |
| FR-WEB-084 | The notes and comments page-layout options of [24](24-scene-construction.md) MUST map to HTML placements (bottom → `Below`, right → `Aside`); notes truncation MUST NOT be applied, because HTML reflows. | P2 | M6 | U |

### 4.6 Media

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-090 | With `Players`, video frames MUST become `<video controls preload="metadata">` with `poster`, `<source src type>` and the frame's alternate text as accessible name, and audio frames `<audio controls preload="metadata">`, positioned over the frame region in slide percentages. | P1 | M6 | U, V |
| FR-WEB-091 | Media files MUST be linked as `media/<hash>.<ext>` by default; with `Embed` they MUST be data URIs up to `MaxEmbeddedBytes` and linked above it with `PS3009` (info); media that the deck links externally MUST keep their URL (scheme-filtered, never fetched) as a link of the poster, so that opening a page asks no foreign site; they MUST get a player with that URL only when `ResourcePolicy` returns `Link` for them (`Content` is null and `SuggestedPath` is the URL). Media in formats that browsers do not play MUST be a link too. | P1 | M6 | U |
| FR-WEB-092 | With `BaseUri`, media URLs MUST be the base joined with the relative path. | P2 | M6 | U |
| FR-WEB-093 | With `Captions`, caption tracks ([15](15-media-ole-ink-zoom.md)) MUST become `<track kind="captions" srclang label src>` WebVTT files. | P1 | M6 | U |
| FR-WEB-094 | `Posters` MUST show only the poster with a link to the media file; `Omit` MUST leave the poster in the visual layer and write no media element. | P2 | M6 | U |
| FR-WEB-095 | Static HTML MUST NOT autoplay media; trimmed media MUST use media-fragment URLs (`#t=start,end`); looping media MUST carry `loop`. | P1 | M6 | U |
| FR-WEB-096 | Online video references (for example a video-site URL) MUST become a link with the poster image, never an embedded third-party frame. | P1 | M6 | U |

### 4.7 Hooks and the safe HTML builder

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-100 | Hooks MUST be invoked once per event in document order, the document hooks once for each page: document start (after the skip link) and end (before `</body>`), slide start and end (inside the slide section, around its content), and shape start and end (around each shape's semantic-layer element). | P1 | M6 | U |
| FR-WEB-101 | `IHtmlBuilder` MUST validate element names (`^[a-z][a-z0-9-]*$`) and attribute names (`^[a-z][a-z0-9_.:-]*$`), MUST reject `on*` attributes and the elements `script`, `iframe`, `object`, `embed`, `base`, `form` and `meta` with `ArgumentException`, MUST escape text and attribute values, MUST scheme-check URL attributes (`href`, `src`, `srcset`, `poster`, `cite`, `action`, `formaction`, `data`) per FR-WEB-005, MUST check `style` values per FR-WEB-034, and MUST refuse `srcdoc`. The content security policy of the result MUST allow the styles, pictures and media that a hook writes with the builder. | P1 | M6 | U |
| FR-WEB-102 | Elements a hook leaves open MUST be closed automatically at the end of the hook with `PS3004` (warning); closing more elements than were opened MUST throw `InvalidOperationException`. | P1 | M6 | U |
| FR-WEB-103 | `TrustedHtml` MUST write its argument verbatim and count it in `WebExportResult.TrustedHtmlFragments`; PowerSharp MUST NOT pass document content to it, and its documentation MUST state that the caller is responsible for its safety. | P1 | M6 | U |
| FR-WEB-104 | The hook context MUST provide the slide index, previous and next indices (−1 at the ends), the slide image size in `SvgUnit` units and the unit code (`px`, `pt`, `in`, …). | P1 | M6 | U |
| FR-WEB-105 | An exception thrown by a hook MUST abort the export as `WebExportException` with `PS3005` and the current element ref. | P1 | M6 | U |

### 4.8 Resource link-or-embed decisions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-110 | When `ResourcePolicy` is set, every resource MUST pass through it: `Default` applies the exporter's default (embed in single-file exports, link otherwise); `Link` writes the file, or with a `Url` writes no file and uses that URL; `Embed` writes a data URI (or inline SVG, CSS or script); `Ignore` writes nothing and omits the referring element, with `PS3006` (info) once per resource kind. Pictures inside a slide visual are part of the visual and are not asked for. | P1 | M6 | U |
| FR-WEB-111 | Resource IDs MUST be sequential per export in first-use order; `SemanticName` MUST be the picture or shape name, font family or media name; `SuggestedPath` MUST follow FR-WEB-013. | P1 | M6 | U |
| FR-WEB-112 | URLs returned by the policy MUST be validated per FR-WEB-005. | P1 | M6 | U |
| FR-WEB-113 | A single-file export MUST fail with `PS3010` when a resource exceeds 64 MiB (media: `MaxEmbeddedBytes`) and the policy neither links it with a URL nor ignores it. | P1 | M6 | U |

### 4.9 Pictures

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-120 | Pictures in slide visuals and the semantic layer MUST follow `HtmlImageOptions`: downsampling to `SufficientResolution` (default 150 DPI for screens), JPEG re-encoding at `JpegQuality`, and removal of cropped areas by default. | P1 | M6 | U |
| FR-WEB-121 | Semantic-layer pictures MUST be `<img src alt width height decoding="async">` from the cropped, downsampled picture, with `loading="lazy"` for pictures after the first slide; decorative pictures MUST be omitted. | P1 | M6 | U |
| FR-WEB-122 | Raster pictures MUST be PNG (graphics, transparency) or JPEG (photographs, passed through when eligible); SVG pictures MUST be re-serialized through the SVG writer of [29](29-svg-emf-export.md), never copied. | P1 | M6 | U |

### 4.10 Text-to-HTML conversion

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-130 | `TextBody.ToHtml` MUST produce a fragment with one `<p>` per paragraph, or `<li>` elements inside nested `<ul>`/`<ol>` for bulleted and numbered paragraphs grouped by level, and one `<span>` per run whose `style` holds the run properties resolved within the inheritance scope. | P1 | M6 | U |
| FR-WEB-131 | `Inheritance = All` MUST use effective values over the full chain ([11](11-text-model.md): run, paragraph, list styles, placeholder chain, master text styles, theme); `TextBody` MUST use only values declared on runs, paragraphs, the text body's list style and body properties; `ParagraphOnly` MUST use only run and paragraph declarations. | P1 | M6 | U |
| FR-WEB-132 | Run properties MUST map: font (Latin, East Asian or complex-script font chosen by the run's script) → `font-family` with a generic fallback; size → `font-size` in pt; bold → `font-weight: 700`; italic → `font-style: italic`; underline kinds → `text-decoration-line: underline` with `text-decoration-style` (solid, double, dotted, dashed, wavy) and thickness for heavy kinds; strike single and double → `line-through` (double style for double); color → `color` (with alpha as `rgba`); highlight → `background-color`; baseline offset → `vertical-align: super` or `sub` with a percentage font size; all caps → `text-transform: uppercase`; small caps → `font-variant-caps: small-caps`; character spacing → `letter-spacing` in pt; language → `lang`; right-to-left → `dir="rtl"`; gradient fills → the first stop color. | P1 | M6 | U |
| FR-WEB-133 | Paragraph properties MUST map: alignment left, center, right, justify, distributed → `text-align` (distributed adds `text-align-last: justify`); left margin and first-line indent → `margin-left` and `text-indent`; spacing before and after → `margin-top` and `margin-bottom`; line spacing → `line-height` (percent or pt); direction → `dir`. | P1 | M6 | U |
| FR-WEB-134 | Character bullets MUST use `list-style-type` with a string value; bullets with their own color, size or font MUST be explicit `aria-hidden` spans in items with `list-style: none`; auto-numbering MUST map to `<ol type start>` or a CSS counter style (`decimal`, `lower-alpha`, `upper-alpha`, `lower-roman`, `upper-roman`, `cjk-ideographic`, …), with explicit spans for schemes CSS cannot express (for example `1)` and circled numbers); picture bullets MUST be images through the resource policy. | P1 | M6 | U |
| FR-WEB-135 | Hyperlinks MUST become filtered `<a href>` with the screen tip as `title`; line breaks MUST become `<br>`; tabs MUST be `white-space: pre` spans; fields MUST be their current text; empty paragraphs MUST be `<p><br></p>`. | P1 | M6 | U |
| FR-WEB-136 | Formulas MUST be MathML Core `<math>` from [19](19-math.md) when `MathAsMathML` is true, and their linear text otherwise. | P1 | M6 | U |
| FR-WEB-137 | With `ClipboardFragmentHeader`, the bytes MUST be a CF_HTML document: lines `Version:0.9`, `StartHTML:`, `EndHTML:`, `StartFragment:` and `EndFragment:` with 10-digit zero-padded byte offsets and CRLF endings, then `<html><body><!--StartFragment-->` fragment `<!--EndFragment--></body></html>`; the clipboard format MUST force UTF-8 with `PS3008` (info) when another encoding was requested. | P2 | M6 | U |
| FR-WEB-138 | `ToHtmlBytes` MUST encode with `Encoding` (any encoding the runtime provides, including code pages registered by the caller), writing unrepresentable characters as numeric character references. | P2 | M6 | U |
| FR-WEB-139 | The paragraph-range overload MUST reject ranges outside the text body with `ArgumentOutOfRangeException`. | P1 | M6 | U |

### 4.11 HTML5 animated export

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-160 | HTML5 export MUST write one page (a single file with `Resources = Embed`, else `index.html` with assets) containing every slide as a section, the player, its styles and the timeline data. A page that refers to no file has its policy in a `<meta http-equiv="Content-Security-Policy">` before everything that the policy is about, with `base-uri` and `form-action` of `none`; the policy of the other pages is in the result only, because `self` does not cover a page that is opened from a disk. | P1 | M6 | U |
| FR-WEB-161 | Each slide visual MUST be inline SVG split into layers: one group per animation target (shape, or paragraph, word or letter groups for text builds) with the name `a<slide>-<target>` in `data-layer`, in the place that the target has in the slide, so z-order is preserved; what is not animated stays as it is. The names are `a1-4` for a shape, `a1-4-bg` for a shape without its text and `a1-4-t0-7` for seven characters from the first on. An attribute and not an `id`, because one target can be several groups. The parts of a chart or diagram move as one picture. | P1 | M6 | V |
| FR-WEB-162 | Timeline data MUST be JSON in `<script type="application/json" id="ps-timeline">` following section 6.13, escaped per FR-WEB-004. | P1 | M6 | U |
| FR-WEB-163 | Keyframe tracks MUST come from the timeline engine (S20.03): `SlideTimeline.Evaluate` sampled at 60 Hz over each effect's active interval, with the target states (visibility, offsets, scale, rotation, opacity, colors, filter progress, text ranges) reduced to keyframes within the tolerances of section 6.14. | P1 | M6 | U |
| FR-WEB-164 | Animated properties MUST be limited to opacity, transform (translate, scale, rotate, skew), visibility, clip paths (wipes, splits, shapes), fill and stroke colors, blur and motion paths; effects needing anything else MUST fall back per section 6.14 with `PS3011` (info) listing them. | P1 | M6 | V |
| FR-WEB-165 | Text builds by paragraph, word or letter MUST animate the matching groups in order with their delays. | P1 | M6 | V |
| FR-WEB-166 | On-click, with-previous, after-previous and timed triggers MUST play as in the timeline; interactive sequences MUST be triggered by their shapes, each of which gets a `<button>` over it with the accessible name of the shape, which brings the role, the place in the focus order and Enter and Space. It is hidden in a page without script and stays where the shape is in the drawing. | P1 | M6 | U |
| FR-WEB-167 | Repeat counts, auto-reverse, rewind and after-effects (hide, dim to a color) MUST be honoured by the tracks. | P1 | M6 | V |
| FR-WEB-168 | The player MUST implement the transitions fade, push, wipe, split, reveal, cover, uncover, cut, zoom, shape (circle, diamond, plus), random bars, clock and dissolve with their directions and durations, matching `TransitionComposer` ([20](20-animation-transitions.md)); other transitions MUST play as fade with `PS3012` (info); transition sounds MUST be skipped with `PS3013` (info). | P1 | M6 | V |
| FR-WEB-169 | Slides MUST advance on click or key, and also after their advance time when `AutoPlay` is on. | P1 | M6 | U |
| FR-WEB-170 | With `Controls`, the player MUST show previous, next, play/pause, restart and full-screen buttons and a slide counter, each with an accessible name, at least 24 × 24 CSS px, and never hidden while focused. | P1 | M6 | U, V |
| FR-WEB-171 | With `Keyboard`, while focus is inside the player: ArrowRight, Space, PageDown, Enter and N MUST go to the next step; ArrowLeft, Backspace, PageUp and P to the previous step; Home and End to the first and last slide; a number followed by Enter to that slide; F toggles full screen and Escape leaves it. Space and Enter stay with a link or button that has the focus, and all keys with a sound or video. | P1 | M6 | U |
| FR-WEB-172 | A polite live region MUST announce `Slide <n> of <m>: <title>` on slide change and nothing on animation steps. | P1 | M6 | U |
| FR-WEB-173 | The semantic layer MUST expose each slide's full content from the start; keeping it in sync with entrance animations is P2. | P1 | M6 | U |
| FR-WEB-174 | With `RespectReducedMotion` and `prefers-reduced-motion: reduce`, transitions MUST become cuts and each animation step MUST jump to its end state, keeping step order (WCAG 2.3.3). | P1 | M6 | V |
| FR-WEB-175 | Animations and auto-advance MUST pause while the page is hidden and through the pause control (WCAG 2.2.2). | P1 | M6 | U |
| FR-WEB-176 | With `HashNavigation`, `#slide=<n>&step=<k>` MUST open that slide and step, and navigation MUST update the hash with `history.replaceState`. | P2 | M6 | U |
| FR-WEB-177 | Media play, pause and stop actions in the timeline MUST control the slide's `<video>` and `<audio>` elements, starting playback only after a user interaction as browsers require. | P2 | M6 | U |
| FR-WEB-178 | The player MUST be team-authored ES2020 with no dependencies, no `eval` or `Function` constructor and no network access, at most 40 KB minified, versioned and byte-stable; it MUST be inline (hash in the CSP) or `assets/powersharp-player-<version>.js` with `ExternalScript`. | P1 | M6 | U |
| FR-WEB-179 | Without script, the page MUST show every slide in its final state as a static document. Rules in a `<noscript>` give that state. | P1 | M6 | U |
| FR-WEB-180 | Slide hyperlinks MUST navigate the player; next, previous, first and last actions MUST step the player; end-show MUST go to the end of the last slide. | P1 | M6 | U |
| FR-WEB-181 | Slides MUST scale to the viewport with letterboxing and re-layout on resize. | P1 | M6 | V |
| FR-WEB-182 | A presenter panel showing the current slide's notes (toggled with S) SHOULD be available when notes are included. | P2 | M6 | U |
| FR-WEB-183 | Morph transitions SHOULD interpolate shapes matched by name (or the `!!` naming convention) and crossfade the rest; until implemented they MUST play as fade. | P2 | M6 | V |

### 4.12 Web templating pipeline

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-200 | `WebExportPipeline.SaveAsync` MUST render every registered output file through the engine, one file at a time in registration order, and hand each file to the sink once. | P1 | M6 | U |
| FR-WEB-201 | The built-in `SafeTemplateEngine` MUST implement exactly the language of section 6.9: `{{path}}` (escaped by context), `{{{path}}}` (only for trusted-HTML values; other values fail with `PS3014`), `{{#each}}` with `@index`, `@first` and `@last`, `{{#if}}`/`{{else}}`, `{{#with}}`, partials `{{> name}}`, comments, and the helpers `json`, `url`, `css` and `resource`. | P1 | M6 | U |
| FR-WEB-202 | Escaping context MUST be decided at compile time by tokenizing the template's HTML: text, quoted attribute, URL attribute, `<script>` (only `json` allowed), `<style>` (only `css` allowed); placeholders in comments, unquoted attributes, tag or attribute names MUST be compile errors. | P1 | M6 | U |
| FR-WEB-203 | Compile errors MUST be raised by `WebTemplateSet.Add` as `WebTemplateException` with `PS3015`, the template key, line, column and message. | P1 | M6 | U |
| FR-WEB-204 | Paths MUST resolve over `WebValue` objects with dot notation, `this` and `../`; a missing member MUST render as empty (or fail with `PS3014` in strict mode). | P1 | M6 | U |
| FR-WEB-205 | Models MUST be `WebValue` trees; the engine MUST NOT use reflection; `WebModel.FromPresentation` MUST build the standard model of section 6.10 with source-generated code. | P1 | M6 | U |
| FR-WEB-206 | `WebTemplateLimits` MUST cap template text (1 MiB), partial depth (16), output per file (256 MiB), loop iterations per render (10,000,000), section nesting (64, at most 256) and render steps (100,000,000), failing with `PS3016` when exceeded. Nesting and steps were added by T30.12.01 and T30.12.03 (open questions 10 and 12). | P1 | M6 | U |
| FR-WEB-207 | The built-in HTML and HTML5 exports MUST be template sets on this pipeline, and callers MUST be able to replace any built-in template by key. The HTML5 page has a template set of its own (`Html5TemplateSet`, set as `Html5ExportOptions.Templates`); the content security policy of the page does not allow scripts or styles that a template adds. | P1 | M6 | U |
| FR-WEB-208 | `WebOutput` MUST validate file paths with the rules of [27](27-pdf-export.md) FR-PDF-008, reject duplicate paths, and map model objects to files through `BindResource` and `GetResourcePath`, which templates reach with the `resource` helper. | P1 | M6 | U |
| FR-WEB-209 | Templates MUST be able to read `@global` and `@local` storage values; only code (hooks, engines, callers) can write storage. | P1 | M6 | U |
| FR-WEB-210 | `WebOutputSinks.To(IExportOutput)` MUST write each file through the export output; custom sinks MUST receive every file exactly once. | P1 | M6 | U |
| FR-WEB-211 | Custom `IWebTemplateEngine` implementations MUST be accepted by the typed API; templates supplied through agent requests MUST always use the safe engine. | P1 | M6 | U |
| FR-WEB-212 | `EmbedImages`, `AnimateTransitions` and `AnimateShapes` MUST control resource embedding and timeline data in the standard model. | P2 | M6 | U |

### 4.13 Markdown export

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-230 | Markdown export MUST write one UTF-8 file without BOM named `FileName` and pictures under `ImagesFolder` through the output; `ToMarkdown` MUST return the text, with pictures handled by `ImageSaving` or written as alternate text only. | P1 | M6 | U |
| FR-WEB-231 | Each flavor MUST use the feature set of section 6.11; `Default` MUST be CommonMark 0.31.2 with GFM tables and strikethrough; the result MUST report the feature set used. | P1 | M6 | U |
| FR-WEB-232 | The document MUST start with `# <deck title>` (title property, else the first slide's title); each slide MUST start with `## <slide title>` (fallback `## Slide <n>`), using ATX headings only. | P1 | M6 | U |
| FR-WEB-233 | `TextOnly` MUST write titles, body text, tables, notes and comments, with charts as data tables and SmartArt as nested lists, and no pictures. | P1 | M6 | U |
| FR-WEB-234 | `Sequential` MUST write the `TextOnly` content plus pictures as images, all in reading order. | P1 | M6 | U |
| FR-WEB-235 | `Visual` MUST write each slide as one image (`VisualImages`: bitmap or SVG) after its heading, followed by the slide's text. | P1 | M6 | U |
| FR-WEB-236 | Paragraphs MUST be separated by blank lines; line breaks inside paragraphs MUST use the flavor's hard-break style; bulleted and numbered paragraphs MUST be `-` and `1.` items nested by 4 spaces per level, with the numbering start kept. | P1 | M6 | U |
| FR-WEB-237 | Inline formatting MUST map bold → `**`, italic → `*`, both → `***`, strikethrough → `~~` (or `<del>` with inline HTML, else plain), underline → `<u>` with inline HTML (else plain), superscript and subscript per the feature set, monospace runs → code spans with the backtick-length rule, hyperlinks → `[text](url "title")` filtered per FR-WEB-005, bare URLs → autolinks. | P1 | M6 | U |
| FR-WEB-238 | Text MUST be escaped for the flavor: CommonMark backslash escapes for ASCII punctuation that would form syntax (including line-start `#`, `>`, `-`, `+`, `*` and ordered-list markers), the Gruber escape set for Gruber-based flavors, a backslash before every vertical bar inside table cells, and `<` and `&` as `&lt;` and `&amp;` where the flavor treats them as HTML. | P1 | M6 | U |
| FR-WEB-239 | Tables MUST be pipe tables with the first row as header and an alignment row from the header cells' alignment; merged cells MUST keep their content in the first cell with empty cells after (`PS3017` info once); cell line breaks MUST be `<br>` with inline HTML, else spaces; flavors without tables MUST use an HTML table when inline HTML is allowed and one line per row with cells separated by a spaced vertical bar otherwise. | P1 | M6 | U |
| FR-WEB-240 | Formulas MUST be written in the flavor's math syntax (`$…$` and `$$…$$`, `\(…\)` and `\[…\]`, or GitLab `` $`…`$ ``) with LaTeX from [19](19-math.md), or as linear text in a code span when the flavor has no math. | P2 | M6 | U |
| FR-WEB-241 | Picture sizes MUST use the flavor's image-size syntax (`<img width height>` with inline HTML, Pandoc `{width=…}`, Kramdown `{: width="…"}`) or be omitted. | P2 | M6 | U |
| FR-WEB-242 | With `IncludeNotes`, notes MUST follow the slide content as a blockquote starting with `> **Notes**`. | P1 | M6 | U |
| FR-WEB-243 | With `IncludeComments`, each comment MUST be a blockquote `> **<author>** (<YYYY-MM-DD>): <text>` with replies nested one level deeper. | P1 | M6 | U |
| FR-WEB-244 | Hidden slides MUST be included only with `IncludeHiddenSlides`, with ` (hidden)` appended to their heading. | P1 | M6 | U |
| FR-WEB-245 | With `ShowSlideNumbers`, an emphasized line formatted by `SlideNumberFormat` (`{0}` number, `{1}` count) MUST follow each slide heading. | P1 | M6 | U |
| FR-WEB-246 | `RepeatedSpaces` MUST transform each run of two or more spaces: `None` keeps it; `AlternateToNbsp` turns every second space into a no-break space; `AllButFirstToNbsp` turns all but the first into no-break spaces; no-break spaces MUST be written as `&nbsp;` where the flavor supports entities and as U+00A0 otherwise. | P1 | M6 | U |
| FR-WEB-247 | `RemoveEmptyLines` MUST collapse consecutive blank lines into one and drop empty paragraphs. Without it an empty paragraph is an empty block. | P1 | M6 | U |
| FR-WEB-248 | `NewLine` MUST apply CR LF, LF or CR to every line ending, including inside code blocks and tables; the default MUST be LF. | P1 | M6 | U |
| FR-WEB-249 | `ImageSaving` MUST be called for each raster and SVG picture with its context; a non-null result MUST be used as the link (scheme-checked) with no file written; null MUST write `<ImagesFolder>/<sha256-12>.<ext>` and link `BaseUrl` plus the percent-encoded relative path. | P1 | M6 | U |
| FR-WEB-250 | Image alternate text MUST be the picture's alternate text, else its name, with brackets escaped and line breaks folded to spaces. | P1 | M6 | U |
| FR-WEB-251 | Charts MUST be data tables (categories by series) preceded by the chart title in bold; SmartArt MUST be nested lists of node text; group shapes MUST write their children in reading order. | P1 | M6 | U |
| FR-WEB-252 | Subtitles MUST become `###` headings; other placeholder and text-box text MUST become paragraphs and lists in reading order. | P2 | M6 | U |
| FR-WEB-253 | Output MUST be deterministic and MUST strip trailing whitespace except intentional hard-break spaces. | P1 | M6 | U |
| FR-WEB-254 | Enhancement: the `LlmFriendly` profile MUST use the Default feature set, force `IncludeRefs`, LF line endings and content-hashed image names, write `## Slide <n>: <title>` headings each followed by `<!-- ref: slide:<id> -->`, put `<!-- ref: … -->` before each shape's content, write charts as data tables, and use no slide count, totals or trailing summaries. The header is a list with author and language; `ShowSlideNumbers` is ignored, because the heading has the number, and `ImageSaving` still works. | P1 | M6 | U |
| FR-WEB-255 | Enhancement: `LlmFriendly` output MUST be prefix-stable: when slides 1 to k and the deck title, author and language are unchanged, the output up to the end of slide k MUST be byte-identical whatever follows. A flavor without inline HTML leaves the refs out and reports `PS3022` once. | P1 | M6 | U |
| FR-WEB-256 | Enhancement: the `PowerSharpRoundTrip` profile MUST write what the Markdown importer reads (FR-ENH-065): title, size, footer and slide numbers as front matter, layout and notes as comments, code as fenced blocks with their language, and formulas between `$$`. Pictures are files, or `data:` addresses where no file is saved. What the importer would lose or read in another way MUST be reported as `PS3022` with the ref of the shape and the argument `construct`. | P2 | M6 | R |

### 4.14 XAML export (P2)

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-280 | XAML export MUST write `slide-<n>.xaml` per page through the output, each a WPF `Canvas` in the presentation namespace (with the `x:` namespace) sized in device-independent units with a points-to-DIP scale transform. The outer canvas has `ClipToBounds="True"`, because WPF does not clip a canvas; the canvas in it has the scale. | P2 | M6 | U |
| FR-WEB-281 | Markup MUST reuse the XPS markup writer of [28](28-xps-export.md) for canvases, paths, geometry, brushes, opacity masks, transforms, clips and raster islands, without XPS-only attributes; links MUST be omitted with `PS3018` (info), reported once for each page that has links. | P2 | M6 | U |
| FR-WEB-282 | `XamlTextMode.Glyphs` MUST write `Glyphs` elements with subset font files saved as `fonts/<GUID>.ttf` (not obfuscated; outlines for fonts that may not be embedded); `Outlines` MUST write glyph paths and no invisible text. A font for preview and print only is drawn as outlines too, because XPS allows it only obfuscated. | P2 | M6 | U |
| FR-WEB-283 | Images MUST be saved as files and referenced by relative `ImageSource` URIs with natural-size viewboxes. | P2 | M6 | U |
| FR-WEB-284 | `IncludeHiddenSlides` MUST control hidden slides, and the export output MUST replace the saver callback. | P2 | M6 | U |

### 4.15 Animated GIF

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-300 | GIF export MUST write GIF89a with the logical screen descriptor of the frame size, a global color table in `Global` palette mode, a NETSCAPE2.0 application extension with `LoopCount`, and per frame a graphic control extension, an image descriptor, a local color table in `PerFrame` mode and LZW data, then the trailer. | P1 | M6 | U |
| FR-WEB-301 | Frames MUST come from the frame generator: transition frames at `TransitionFramesPerSecond`, animation frames when `AnimateShapes`, a hold of `ClickStepDuration` after each click step, and a hold for the slide's advance time or `DefaultSlideDuration`. | P1 | M6 | U |
| FR-WEB-302 | Delays MUST be centiseconds from exact frame times with cumulative rounding (delay = round(100·t_next) − round(100·t)), so total duration error stays below 1 cs; no delay MUST be below 2 cs. A last frame that would be shorter takes the time from the frame before it; a time over 65,535 cs is split, and the next image is one transparent pixel. | P1 | M6 | U |
| FR-WEB-303 | A null `FrameSize` MUST be the slide size at 96 DPI scaled so the long edge is at most 1,280 px; an explicit size MUST fit the slide with letterboxing in the slide background color, or in white when the background is not one opaque color. Durations are 1 to 600,000 ms, because a frame needs a time. | P1 | M6 | U |
| FR-WEB-304 | Quantization to at most 256 colors (255 plus a transparent index when optimizing) MUST be deterministic, with optional deterministic Floyd–Steinberg dithering. A palette has at most 255 colors without optimization too, so that a file looks the same with and without it. | P1 | M6 | U |
| FR-WEB-305 | With `OptimizeFrames`, each frame after the first MUST encode only the bounding rectangle of changed pixels, with unchanged pixels as the transparent index and disposal "do not dispose"; a frame identical to its predecessor (including timeline frames marked `SameAsPrevious`) MUST be merged into the predecessor's delay. | P1 | M6 | U |
| FR-WEB-306 | `Global` palette mode MUST build one palette from the histograms of all frames; `PerFrame` MUST build a local table per frame. | P2 | M6 | U |
| FR-WEB-307 | GIF output MUST stay within `ResourceLimits.MaxExportBytes`, failing with `PS3019` otherwise. The file is streamed, so a failed export leaves a part of it in the stream. | P1 | M6 | U |
| FR-WEB-308 | LZW coding MUST come from the GIF encoder of [25](25-raster-backend.md), with clear codes when the 4,096-entry table fills, and MUST be deterministic. | P1 | M6 | U |

### 4.16 Frame generator and animation player

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-320 | `FrameGenerator.GenerateAsync` MUST render the frames of `PresentationTimeline.EnumerateFrames` ([20](20-animation-transitions.md)) in time order: for each selected slide, transition frames (when included and present), animation frames through every click step (advance policy `ClickAfterDelay` with `ClickStepDuration`) when `AnimateShapes`, then one hold frame that stands for the rest of the slide duration. The slide duration is that of its transition plus the longer of (a) its animations, with `ClickStepDuration` after the last click step, and (b) its advance time or `DefaultSlideDuration`; animations are never cut. A slide that is over before its first frame time has no frame, except the last one. | P1 | M6 | U |
| FR-WEB-321 | Frame times and indices MUST be those of the timeline frames (exact multiples of 1/`FramesPerSecond` without drift, chapter 20), and each rendered frame's `Duration` MUST be the next frame time minus its own. Indices keep counting frame times during a hold, so they are not consecutive. | P1 | M6 | U |
| FR-WEB-322 | `FrameContent.Images` MUST render each frame with the managed rasterizer at the frame size (slide size at 96 DPI by default) into pooled buffers returned on `Dispose`; `DisplayLists` MUST yield display lists only. Slides of another proportion than the frame are centered on black. | P1 | M6 | U |
| FR-WEB-323 | Frames MUST be produced lazily, keeping at most the current and the next frame in memory; disposing the enumerator or cancelling the token MUST stop generation. | P1 | M6 | B |
| FR-WEB-324 | Each rendered frame MUST report index, slide number and ref, phase, global time, slide-relative time, duration, the timeline frame and its `SameAsPrevious` flag. | P1 | M6 | U |
| FR-WEB-325 | When the computed frame count exceeds `MaxFrames`, generation MUST fail with `PS3020` before the first frame. | P1 | M6 | U |
| FR-WEB-326 | Transition frames MUST be rendered from `TransitionComposer.Compose` ([20](20-animation-transitions.md)) applied to the outgoing slide's final display list and the incoming slide's initial display list at the frame's transition progress. The transition of the first slide starts from black. | P1 | M6 | V |
| FR-WEB-327 | `SlideAnimationPlayer` MUST wrap the slide's `SlideTimeline`, report the slide duration and step start times, and make `GetDisplayList` and `RenderFrame` clamp times to [0, duration] and build the display list from the timeline state at that time. | P1 | M6 | U |
| FR-WEB-328 | `CreatePlayers` MUST return one player per selected slide. | P1 | M6 | U |
| FR-WEB-329 | `Generate` MUST yield the same frames as `GenerateAsync`, and identical inputs MUST yield identical frames. | P1 | M6 | U |
| FR-WEB-330 | The `frames` export format MUST write `frames/frame-<index:D6>.png` files and a `frames.json` manifest, `{ version: 1, framesPerSecond, width, height, frames: [ { index, file, slide, slideNumber, timeMs, durationMs, phase, sameAsPrevious } ], durationMs }`, with exact decimal milliseconds. The manifest is written last, so a folder without it is not complete. | P1 | M6 | U |
| FR-WEB-331 | Video frames MUST render their poster image in generated frames; no video decoding takes place. | P1 | M6 | U |

### 4.17 AI surface

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-340 | The `exportPresentation` envelope MUST accept the `html`, `html5`, `markdown`, `xaml`, `gif` and `frames` objects of section 12.1, covering every option except hooks, `TrustedHtml` and custom engines. | P1 | M6 | U |
| FR-WEB-341 | `html.templates` MUST accept up to 64 safe-engine template overrides by key (at most 256 KiB each), with compile errors returned as `PSA3001` carrying the template key, line and column. | P2 | M6 | U |
| FR-WEB-342 | `html.css` MUST be accepted and sanitized per FR-WEB-034; `html.shapeAttributes` MUST set validated classes and data attributes on semantic-layer elements by ref (`PSA3002` on violations). | P2 | M6 | U |
| FR-WEB-343 | Requests MUST NOT be able to supply hooks, trusted HTML, scripts or custom engines; such fields MUST fail with `PSA3004`. This is a documented exception to AI1, because they are code. | P1 | M6 | U |
| FR-WEB-344 | `convertTextToHtml` (read-only) MUST take a text-shape or paragraph-range ref and the text-to-HTML options and return the fragment in a `text` field with its encoding and byte length; a target without text MUST fail with `PSA3005`. | P1 | M6 | U |
| FR-WEB-345 | Enhancement: `renderAnimationFrames` (read-only) MUST render a slide at up to 16 times or click steps with the vision budget of [38](38-ai-agent-interface.md) §8, so agents can check builds and transitions visually; invalid times or steps MUST fail with `PSA3006`. | P2 | M6 | V |
| FR-WEB-346 | Markdown requests with `output: { kind: "inline" }` MUST return the Markdown in the result's `text` field when it is at most 1 MiB, so agents can read a deck in the `LlmFriendly` profile without files. | P1 | M6 | U |
| FR-WEB-347 | Preflight under `export:html`, `export:html5`, `export:markdown` and `export:gif` MUST run PSL3001–PSL3006 with PSL2703, PSL2704 and PSL2709 of [27](27-pdf-export.md). | P2 | M6 | U |
| FR-WEB-348 | `describeExportFormats` MUST list `html` and `html5` (`text/html`), `markdown` (`text/markdown` with the RFC 7764 variant of the flavor), `xaml` (`application/xaml+xml`), `gif` (`image/gif`) and `frames` (a ZIP file, so its `mediaType` is `application/zip`; its `mediaTypes` name `application/json` and `image/png` too). | P1 | M6 | U |

### 4.18 SWF

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-WEB-399 | SWF export MUST NOT be provided; a request for format `swf` MUST fail with `PSA2701` and a hint pointing to HTML5 export and [37](37-compat-out-of-scope.md). | P3 | M6 | U |

## 5. Serialization mapping

### 5.1 Model to semantic HTML

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-WEB-001 | A slide MUST map to `<section id="slide-<n>" aria-labelledby="slide-<n>-title">`; its title to `<h2 id="slide-<n>-title">` (or `<h3>` under deck sections); the deck title to `<h1>`; a deck section to `<section>` with `<h2>`. | P1 | M6 | U |
| SR-WEB-002 | Body paragraphs MUST map to `<p>`; bulleted paragraphs to `<ul><li>`; numbered paragraphs to `<ol type start><li>`; line breaks to `<br>`; runs with formatting to `<strong>` (bold), `<em>` (italic), `<s>` (strikethrough), `<u>` (underline), `<sup>`/`<sub>` (baseline offsets) and `<code>` (monospace) in the semantic layer. | P1 | M6 | U |
| SR-WEB-003 | Tables MUST map to `<table>` with `<caption>` (table name or alternate text), `<thead>` for header rows, `<tbody>`, `<tr>`, `<th scope="col">` and `<th scope="row">` for header cells, `<td>` for others, and `rowspan`/`colspan` for merged cells; cell text follows SR-WEB-002. | P1 | M6 | U |
| SR-WEB-004 | Figures that are one picture MUST map to `<figure><img src alt width height></figure>` with `<figcaption>` when the deck has caption text (in a hidden semantic layer, a picture that would be embedded as a data URI MUST be an element with `role="img"` instead, so that the page does not hold its bytes twice); drawings to a `<figure>` with an element that has `role="img"` and the alternate text; charts to a `<figure>` with the image and a data `<table>`; SmartArt to a `<figure>` with the image and nested `<ul>`; formulas to `<math>` (MathML Core). | P1 | M6 | U |
| SR-WEB-005 | Hyperlinks MUST map to `<a href title>`; slide jumps to `#slide-<n>` (single page) or `slide-<n>.html` (per-file layout). | P1 | M6 | U |
| SR-WEB-006 | Notes MUST map to `<aside aria-label="Speaker notes">`; comments to `<section aria-label="Comments">` with `<article>`, author in `<strong>`, date in `<time datetime="YYYY-MM-DDThh:mm:ssZ">`, replies nested. | P1 | M6 | U |
| SR-WEB-007 | Video frames MUST map to `<video controls preload="metadata" poster><source src type><track kind="captions" srclang label src></video>` and audio frames to `<audio controls preload="metadata"><source src type></audio>`. | P1 | M6 | U |
| SR-WEB-008 | Language changes MUST map to `lang` attributes; right-to-left paragraphs to `dir="rtl"`. | P1 | M6 | U |

### 5.2 Model to Markdown

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-WEB-020 | Headings MUST map to ATX `#` (deck), `##` (slide), `###` (subtitle); paragraphs to text blocks separated by one blank line; hard breaks to the feature set's style. | P1 | M6 | U |
| SR-WEB-021 | Lists MUST map to `- ` items and `N. ` items (start number kept), nested by 4 spaces per level, with a blank line before the list when the flavor requires it. | P1 | M6 | U |
| SR-WEB-022 | Tables MUST map to pipe tables (cells delimited by vertical bars, with an alignment row of `:---`, `:---:` or `---:` per column) or the fallbacks of FR-WEB-239. | P1 | M6 | U |
| SR-WEB-023 | Pictures MUST map to `![alt](link "title")` with the size syntax of the feature set; notes and comments to blockquotes; refs to HTML comments `<!-- ref: … -->`. | P1 | M6 | U |
| SR-WEB-024 | Inline formatting MUST map per FR-WEB-237 and formulas per FR-WEB-240. | P1 | M6 | U |

### 5.3 Timeline engine to timeline JSON

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-WEB-040 | Each slide MUST map to an entry `{ "id", "number", "advance": { "onClick", "afterMs" }, "transition": { "type", "durationMs", "direction", "variant", "seed" } or null, "initial": [ { "target", "property", "v", "on" } ], "steps": [...], "triggers": [...] }`. `number` is the position in the deck. `seed` (a decimal text, because it has 64 bits) is there for random bars and dissolve. `initial` is what differs from the drawing before the first step. The document also has `"player": { "keyboard", "hash", "autoPlay", "loop", "reducedMotion" }`. | P1 | M6 | U |
| SR-WEB-041 | Main-sequence click groups MUST map to `steps`, each `{ "effects": [...] }`; the first step is what runs without a click and is there even when it is empty. Interactive sequences MUST map to `triggers`, each `{ "target": "<element id>", "repeats", "effects": [...] }`; entries with the same target are its clicks in their order, and with `repeats` the first follows the last. | P1 | M6 | U |
| SR-WEB-042 | Each effect MUST map to `{ "target", "class" (entrance, exit, emphasis, path, media), "preset", "delayMs", "durationMs", "repeat", "autoReverse", "restart", "fill" (hold or remove), "after" (hide, dim color or none), "tracks": [...] }`. The tracks hold all passes of an effect with an end, its way back and what stays after it, so that `repeat`, `autoReverse`, `restart`, `fill` and `after` only tell what was made; `"repeat": null` is an effect without an end, whose tracks are one pass that the player repeats until a later step changes the same property. A change without a running effect (a target that hides at the next click) is an entry of no duration. Entries of class `media` have `"command"` (play, pause, stop, toggle, resume) and `"atMs"`. | P1 | M6 | U |
| SR-WEB-043 | Each track MUST map to `{ "property": "opacity", "transform", "visibility", "clipPath", "fill" or "stroke", "keyframes": [ { "t": 0..1, "v", "easing" } ], "on" }`, with times relative to the effect. `on` (`shape` or `text`) is there for colors. Motion paths are sampled into `transform`. An empty `v` is the look of the drawing. | P1 | M6 | U |

### 5.4 GIF blocks

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-WEB-060 | The file MUST be `GIF89a`, the logical screen descriptor MUST carry the frame size and the global color table flag and size (Global mode), and the NETSCAPE2.0 application extension MUST carry the loop count (0 = forever; a `LoopCount` of n plays is stored as n-1, and 1 writes no extension, [14](14-pictures-imaging.md) FR-IMG-301). | P1 | M6 | U |
| SR-WEB-061 | Each frame MUST be a graphic control extension (disposal 1 when optimized, else 0; transparent-color flag and index when used; delay in centiseconds) followed by an image descriptor (left, top, width, height of the encoded rectangle; local color table flag and size in PerFrame mode) and LZW data with a minimum code size equal to the color table's bit depth (at least 2). | P1 | M6 | U |

## 6. Behaviour and algorithms

### 6.1 Page assembly (HTML)

1. `<head>`: charset, viewport, generator, `<title>`, description, the default stylesheet, the sanitized custom stylesheet.
2. `<body>`: skip link; `DocumentStart` hook; `<header>` with the deck title; `<nav>` table of contents; `<main>` with slide sections in page order (each: `SlideStart` hook, title, visual layer, semantic layer with `ShapeStart`/`ShapeEnd` hooks, notes, comments, `SlideEnd` hook); `DocumentEnd` hook; the font `<style>` (fonts accumulated over all slides); the player script for `SlideShow` and HTML5.
3. Single-file pages stream in this order with no second pass; multi-file exports write resources as they are first used and fonts after the last slide.

### 6.2 Semantic layer construction

1. Walk the slide's shapes in reading order (the order scene construction uses for structure tags, [24](24-scene-construction.md)).
2. Title placeholders become the slide heading; subtitle placeholders a paragraph group after it; other text shapes become paragraphs and lists (section 6.3); tables, pictures, charts, SmartArt, formulas, media and groups map per section 5.1; groups recurse.
3. Decorative shapes, empty shapes, footers, slide numbers and date placeholders are skipped.
4. Every element carries `data-ref` with its `ElementRef`, so agents and scripts can map HTML back to the deck.

### 6.3 List nesting

Keep a stack of open lists (kind, numbering scheme, level). For each paragraph: a non-list paragraph closes all lists; a list paragraph at a deeper level opens a nested list inside the last item; at a shallower level closes lists down to that level; a change of kind or scheme at the same level closes the list and opens a new one; numbered lists carry `start` from the paragraph's start number.

### 6.4 Escaping contexts

| Context | Escaping |
|---|---|
| HTML text | `&` → `&amp;`, `<` → `&lt;`, `>` → `&gt;` |
| Double-quoted attribute | `&`, `"`, `<`, `>` as entities |
| URL attribute | validate scheme (FR-WEB-005), percent-encode outside the URI character set, then attribute-escape |
| CSS string or identifier | CSS escapes (`\` + hex + space) for non-alphanumerics |
| JSON in `<script type="application/json">` | standard JSON, plus `<`, `>`, `&`, U+2028, U+2029 as `\u` escapes |
| Markdown | per flavor (FR-WEB-238) |

### 6.5 CSS sanitizer

Custom CSS is checked and never rewritten: a repaired stylesheet is hard to prove safe and rarely does what its author meant. A stylesheet, or a `style` value of a hook, that holds one of these texts in any case is refused as a whole (`PS3003`): `@import`, `@namespace`, `url`, `src(`, `image(`, `image-set`, `expression`, `behavior`, `-moz-binding`, `</`, `<!--`, `-->` or a backslash, which could hide the others. Nothing is fetched.

### 6.6 Link overlays

For bitmap and external-SVG visuals, each `Link` region's bounds (page points) become `left`, `top`, `width` and `height` percentages of the slide size on an `<a>` inside the positioned slide container. Rotated regions use their bounding box. Overlays follow the visual layer in DOM order and carry the link's accessible name.

### 6.7 Clipboard fragment header

The header is written with fixed-width 10-digit offsets, so its length is known in advance: `StartHTML` = header length in bytes; `StartFragment` = `StartHTML` + length of `<html><body><!--StartFragment-->`; `EndFragment` = `StartFragment` + fragment length in UTF-8 bytes; `EndHTML` = `EndFragment` + length of `<!--EndFragment--></body></html>`. All header lines end with CR LF.

### 6.8 Fonts in pages

Font usage is collected from every slide's SVG text; one subset per face is built after the last slide and written once (single-file: data-URI `@font-face` at the end of `<body>`; multi-file: font files under `fonts/`, declared by a small `<style>` at the end of `<body>` of each page that lists the faces of that page only; the shared stylesheet is written before the first slide and so cannot name them). The files get their paths at first use and their content after the last slide. Inline SVG text references the page-level families, so slides do not embed fonts themselves.

The `Font` hook is asked when a face is first used, before any text is written with it, because the answer decides whether the text names the family; `HtmlFontContext.Data` is therefore the source font and not the subset. A font whose license forbids embedding is never offered to the hook.

### 6.9 Template language

The PowerSharp template language is logic-less. Grammar (EBNF):

```
template  = { text | tag } ;
tag       = "{{" ws ( value | raw-close | section | inverted | close | else | partial | comment | helper ) ws "}}"
          | "{{{" ws path ws "}}}" ;                          (* trusted HTML only *)
value     = path ;
section   = "#" ( "each" | "if" | "with" ) ws path ;
inverted  = "^" path ;                                         (* renders when falsy or empty *)
else      = "else" ;
close     = "/" ( "each" | "if" | "with" ) ;
partial   = ">" ws name ;
comment   = "!" { any-but-"}}" } ;
helper    = ( "json" | "url" | "css" | "resource" ) ws path ;
path      = "this" | "@index" | "@first" | "@last" | "@global." name | "@local." name | [ "../" ] name { "." name } ;
name      = letter { letter | digit | "_" | "-" } ;
```

- Contexts are decided at compile time by an HTML tokenizer over the template text: text, quoted attribute value, URL attribute value (`href`, `src`, `srcset`, `poster`, `action`, `cite`), `<script>` body (only `json` allowed), `<style>` body and `style` attributes (only `css` allowed). Placeholders anywhere else are compile errors (`PS3015`).
- Truthiness: false, null, empty string, empty array and 0 are falsy; everything else is truthy.
- `{{#each}}` iterates arrays; `{{#with}}` changes the current value; `{{> name}}` renders a partial with the current value (depth at most 16).
- `{{{path}}}` requires a `TrustedHtml` value (slide SVG or the semantic layer); any other value fails with `PS3014`.
- `resource` writes the relative URL of the file bound to a model object.

### 6.10 Standard web model

`WebModel.FromPresentation` produces: `deck` (`title`, `language`, `author`, `slideCount`, `sections[]` with `name` and `slides`), `slides[]` (`number`, `id`, `ref`, `title`, `hidden`, `svg` (trusted), `image` (resource), `semantic` (trusted), `notes` (trusted), `comments[]` (`author`, `date`, `text`, `replies[]`), `media[]` (`kind`, `src`, `poster`, `captions[]`), `links[]` (`href`, `left`, `top`, `width`, `height`, `label`), `transition`, `timeline` (JSON)), `fonts[]` (`family`, `src`, `format`), `assets` (`css`, `js`), `options` (layout and flags). Strings that come from the document are plain values and are escaped by context.

### 6.11 Markdown flavor feature sets

PowerSharp's conservative mapping: a construct is enabled only where the flavor documents it without opt-in extensions; otherwise the fallback applies (HTML when the flavor allows inline HTML, else plain text). E30 reviews the table against each flavor's documentation (open question 5).

| Flavor | Base | Tables | Strikethrough | Inline HTML | Hard break | Math | Superscript | Image size |
|---|---|---|---|---|---|---|---|---|
| Default | CommonMark 0.31.2 + GFM tables, strikethrough | yes | `~~` | yes | backslash | none | HTML | HTML |
| CommonMark | CommonMark 0.31.2 | HTML table | `<del>` | yes | backslash | none | HTML | HTML |
| Github | GFM | yes | `~~` | yes | backslash | `$…$`, `$$…$$` | HTML | HTML |
| GitLab | GitLab Flavored Markdown | yes | `~~` | yes | backslash | `` $`…`$ ``, fenced `math` | HTML | HTML |
| Gruber | Markdown 1.0.1 | HTML table | `<del>` | yes | trailing spaces | none | HTML | HTML |
| MultiMarkdown | MultiMarkdown 6 | yes | `<del>` | yes | trailing spaces | `\(…\)`, `\[…\]` | `^` | HTML |
| MarkdownExtra | PHP Markdown Extra | yes | `<del>` | yes | trailing spaces | none | HTML | HTML |
| Pandoc | Pandoc Markdown | yes | `~~` | yes | backslash | `$…$`, `$$…$$` | `^…^` | `{width=…}` |
| Kramdown | kramdown | yes | `<del>` | yes | trailing spaces | `$$…$$` | HTML | `{: width="…"}` |
| Markua | Markua | plain lines | plain | no | trailing spaces | none | none | none |
| Maruku | Maruku | yes | `<del>` | yes | trailing spaces | none | HTML | HTML |
| Markdown2 | python-markdown2 (no extras) | HTML table | `<del>` | yes | trailing spaces | none | HTML | HTML |
| Remarkable | Remarkable | yes | `~~` | yes | backslash | none | HTML | HTML |
| Showdown | Showdown (default options) | HTML table | `<del>` | yes | trailing spaces | none | HTML | HTML |
| Ghost | Ghost (markdown-it) | yes | `~~` | yes | backslash | none | HTML | HTML |
| Haroopad | Haroopad (GFM) | yes | `~~` | yes | trailing spaces | `$…$` | HTML | HTML |
| IaWriter | iA Writer | yes | `~~` | yes | trailing spaces | none | HTML | HTML |
| Redcarpet | Redcarpet (no extensions) | HTML table | `<del>` | yes | trailing spaces | none | HTML | HTML |
| ScholarlyMarkdown | Scholarly Markdown (Pandoc) | yes | `~~` | yes | backslash | `$…$`, `$$…$$` | `^…^` | `{width=…}` |
| Taiga | Taiga | plain lines | plain | no | trailing spaces | none | none | none |
| Trello | Trello | plain lines | `~~` | no | trailing spaces | none | none | none |
| S9ETextFormatter | s9e TextFormatter (Litedown) | plain lines | `~~` | no | trailing spaces | none | `^` | none |
| XWiki | XWiki Markdown 1.2 | yes | `~~` | yes | backslash | none | HTML | HTML |
| StackOverflow | Stack Overflow (CommonMark + tables) | yes | `~~` | allow-listed tags | trailing spaces | none | HTML | HTML |

### 6.12 Markdown writing rules

- Code spans use a backtick run one longer than the longest run inside, padded with a space when the content starts or ends with a backtick.
- Block constructs are preceded and followed by a blank line; list items that contain several paragraphs indent continuation paragraphs by 4 spaces.
- Prefix stability (`LlmFriendly`): the header contains only the deck title, author and language; every slide section is generated from that slide alone (refs, image names from content hashes, numbering from the slide's own position); nothing is written after the last slide.

### 6.13 Timeline JSON example

```json
{ "version": 1, "slides": [ { "id": 257, "number": 1, "advance": { "onClick": true, "afterMs": null },
  "transition": { "type": "push", "durationMs": 700, "direction": "left", "variant": null },
  "steps": [ { "effects": [ { "target": "a1-4", "class": "entrance", "preset": "fly", "delayMs": 0, "durationMs": 500,
      "repeat": 1, "autoReverse": false, "restart": "never", "fill": "hold", "after": null,
      "tracks": [ { "property": "transform", "keyframes": [ { "t": 0, "v": "translate(0px, 540px)", "easing": "cubic-bezier(0.2,0,0.2,1)" }, { "t": 1, "v": "translate(0px, 0px)", "easing": "linear" } ] },
                  { "property": "visibility", "keyframes": [ { "t": 0, "v": "visible", "easing": "step-end" } ] } ] } ] } ],
  "triggers": [] } ] }
```

### 6.14 HTML5 effect mapping and fallbacks

| Effect family ([20](20-animation-transitions.md)) | Properties | Fallback when unsupported |
|---|---|---|
| Appear, Disappear | visibility | — |
| Fade, Fade out | opacity | — |
| Fly, Float, Rise, Peek, Ascend, Descend | transform translate, opacity | fade |
| Wipe, Split, Box, Circle, Diamond, Plus, Wheel, Wedge, Blinds, Checkerboard, Strips | clipPath with a hard front where the front of the engine is half transparent | fade |
| Zoom, Grow, Swivel, Spin, Bounce | transform scale and rotate, opacity | fade |
| Grow/Shrink, Spin, Teeter, Pulse (emphasis) | transform | none (end state) |
| Color changes, Darken, Lighten, Transparency (emphasis) | fill, stroke, opacity | none (end state) |
| Motion paths | sampled transform | none (end position) |
| Media play, pause, stop | media control | ignored |
| Anything else (Random bars, Dissolve, Stretch filters, changes of the font) | — | entrance and exit: fade; emphasis: end state |

Keyframe reduction uses Ramer–Douglas–Peucker on sampled values with tolerances of 0.5 px for positions, 0.5° for rotations, 1% for opacity and scale.

### 6.15 GIF frame planning

1. Build the frame schedule from the frame generator (section 6.16) at `TransitionFramesPerSecond`.
2. Quantize each frame (PerFrame) or build one palette from all frames' histograms (Global); dither when selected.
3. With `OptimizeFrames`, diff each frame against the previous composited frame, encode the changed bounding rectangle with unchanged pixels transparent, and merge identical frames into the previous delay.
4. Write delays with cumulative rounding (FR-WEB-302).

### 6.16 Frame schedule

The schedule is chapter 20's: the frames of each slide are those of `SlideTimeline` with `AdvancePolicy.ClickAfterDelay` (delay `ClickStepDuration`), after its incoming transition, chained at the same times and indices as `PresentationTimeline.EnumerateFrames`, which itself has no place for a hold between slides. Frames are at exact multiples of 1/fps. This chapter adds the final hold until the advance-after time or `DefaultSlideDuration`, maps each timeline frame to a phase (transition progress present → Transition; animated targets → Animation; otherwise Hold), builds the display list from the timeline state through scene construction, and rasterizes it when `Content = Images`.

### 6.17 Transitions

Transition visuals have one definition: `TransitionComposer.Compose` of [20](20-animation-transitions.md) for frames, GIF and `renderAnimationFrames`. The HTML5 player re-implements the supported subset (FR-WEB-168) with CSS clips, transforms and opacity, and RR-WEB-003 checks that it matches the composer.

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-WEB-001 | Static HTML slides MUST meet the SVG or raster parity targets of their slide-image format ([29](29-svg-emf-export.md) RR-SVG-001) when the page is rendered in Chromium, Firefox and WebKit. | P1 | M6 | V |
| RR-WEB-002 | In HTML5 export, the rendered state of every animated layer at a sampled time MUST match the timeline engine's evaluation at that time within one frame at 60 Hz and the keyframe-reduction tolerances of section 6.14. | P1 | M6 | V |
| RR-WEB-003 | Each supported transition MUST look the same in the HTML5 player and in frames from `TransitionComposer` ([20](20-animation-transitions.md)) (SSIM ≥ 0.95 at progress 0.25, 0.5 and 0.75). | P1 | M6 | V |
| RR-WEB-004 | GIF frames decoded back MUST reach SSIM ≥ 0.95 against the frame generator's images (≥ 0.90 without dithering for gradient-heavy slides). | P1 | M6 | V |
| RR-WEB-005 | Frames from the frame generator MUST equal the managed rasterizer's rendering of `SlideAnimationPlayer.GetDisplayList` at the same time, bit for bit. | P1 | M6 | V |
| RR-WEB-006 | XAML pages loaded in WPF MUST match the XPS rendering of the same slide (SSIM ≥ 0.97). | P2 | M6 | V |

## 8. Errors, limits and security

| Code | Severity | Meaning |
|---|---|---|
| PS3001 | error | The presentation changed during export |
| PS3002 | warning | URL with a forbidden scheme dropped |
| PS3003 | warning | Custom CSS was dropped as a whole because it has a construct that can load a resource, run script or end the style element |
| PS3004 | warning | A hook left elements open; they were closed |
| PS3005 | error | A hook threw |
| PS3006 | info | A resource was ignored by the resource policy |
| PS3007 | info | The output encoding cannot represent some characters; references written |
| PS3008 | info | Clipboard format forced UTF-8 |
| PS3009 | info | Media too large to embed; linked |
| PS3010 | error | Resource too large for a single-file export |
| PS3011 | info | Animation effects fell back (list attached) |
| PS3012 | info | Transitions fell back to fade |
| PS3013 | info | Transition sounds skipped |
| PS3014 | error | Template render error (missing trusted value, strict-mode miss) |
| PS3015 | error | Template compile error (key, line, column) |
| PS3016 | error | Template limit exceeded |
| PS3017 | info | Merged table cells flattened in Markdown |
| PS3018 | info | Links omitted in XAML |
| PS3019 | error | GIF output exceeds `MaxExportBytes` |
| PS3020 | error | Frame count exceeds `MaxFrames` |
| PS3021 | error | The selection produces no pages |
| PS3022 | info | Markdown flavor cannot express a construct ({construct}); fallback used |

Limits: template limits (FR-WEB-206); `MaxEmbeddedBytes` for media and 64 MiB for other embedded resources (FR-WEB-113); `MaxFrames` (default 100,000); `ResourceLimits.MaxExportBytes` per file (default 256 MiB); inline Markdown results at most 1 MiB.

Security:

- Contextual escaping everywhere; no API writes document content unescaped (`TrustedHtml` is caller code only).
- URL scheme allow-list (FR-WEB-005); `rel="noopener noreferrer"` on new-tab links.
- No inline event handlers or third-party scripts; the player is static, versioned code with a CSP hash; timeline JSON is data, never evaluated.
- Custom CSS cannot fetch remote resources; templates cannot run code, use reflection or read files; agent-supplied templates always use the safe engine.
- Pages never autoplay sound; media start only after user interaction.
- All output paths go through `IExportOutput` validation.
- Source SVG pictures are re-serialized, never copied ([29](29-svg-emf-export.md) FR-SVG-056).

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-WEB-001 | Static HTML export of the 50-slide reference deck (inline SVG, WOFF2 fonts, semantic layer) MUST take under 2 s single-threaded after warm-up. | P1 | M6 | B |
| NFR-WEB-002 | HTML5 export of the same deck MUST take under 3 s, with timeline generation under 20 ms per slide. | P1 | M6 | B |
| NFR-WEB-003 | The HTML5 player MUST advance a step within 16 ms of input and animate a slide with 20 animated layers at 60 frames per second in Chromium on the reference laptop. | P2 | M6 | B |
| NFR-WEB-004 | Markdown export (`TextOnly`) of the reference deck MUST take under 200 ms. | P1 | M6 | B |
| NFR-WEB-005 | The frame generator MUST produce at least 30 frames per second at 1280 × 720 for a typical slide with the managed rasterizer, holding at most two frames in memory. | P1 | M6 | B |
| NFR-WEB-006 | Encoding 300 GIF frames at 960 × 540 MUST take under 10 s. | P2 | M6 | B |
| NFR-WEB-007 | `PowerSharp.Export.Web`, including the template engine, MUST be NativeAOT and trimming compatible with zero warnings. | P1 | M6 | C |
| NFR-WEB-008 | The template engine MUST render at least 50 MB of output per second for the built-in templates. | P2 | M6 | B |
| NFR-WEB-009 | A single-file HTML page MUST be at most 1.5 times the sum of its slide SVGs, fonts and images. | P2 | M6 | B |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-WEB-001 | Unit tests MUST cover every escaping context, the URL allow-list, the CSS sanitizer, builder validation, list nesting, CF_HTML offsets and resource naming. | P1 | M6 | U |
| TR-WEB-002 | Snapshot tests MUST compare HTML for each layout, semantic-layer mode and fixture deck with golden files. | P1 | M6 | U |
| TR-WEB-003 | Every HTML export of the corpus MUST validate with the Nu Html Checker (CI tool, pending owner approval) with zero errors. | P1 | M6 | C |
| TR-WEB-004 | Accessibility tests MUST run axe-core in Playwright (pending owner approval) with zero violations on the accessibility fixtures, and scripted keyboard tests MUST walk every slide of the `SlideShow` layout and the HTML5 player, checking focus order and live-region announcements. | P1 | M6 | C |
| TR-WEB-005 | Browser visual tests MUST render static HTML and HTML5 states in Chromium, Firefox and WebKit for RR-WEB-001. | P1 | M6 | V |
| TR-WEB-006 | HTML5 timing tests MUST drive the player with Playwright's virtual clock and compare computed styles of animated layers with the timeline engine at sampled times (RR-WEB-002), and transition frames with the compositor (RR-WEB-003). | P1 | M6 | V |
| TR-WEB-007 | Template tests MUST cover the grammar, every escaping context, an XSS payload corpus in model values, limits, error positions, and fuzzed templates and models. | P1 | M6 | U, F |
| TR-WEB-008 | Markdown tests MUST compare per-flavor goldens, parse CommonMark and GFM output with a reference implementation (cmark-gfm as a CI tool, pending owner approval) and check the expected structure, and property-test prefix stability with random decks and appended slides. | P1 | M6 | U |
| TR-WEB-009 | Text-to-HTML tests MUST cover the property mapping tables, inheritance scopes, clipboard offsets (re-parsed) and encodings. | P1 | M6 | U |
| TR-WEB-010 | GIF tests MUST decode output with the [14](14-pictures-imaging.md) GIF decoder and a browser, check total duration, loop count and that optimized frames composite to the unoptimized ones. | P1 | M6 | U |
| TR-WEB-011 | Frame-generator tests MUST cover frame times, phases, counts, determinism, cancellation and memory. | P1 | M6 | U |
| TR-WEB-012 | XAML tests MUST check well-formedness and load each page with WPF `XamlReader` on the Windows runner (pending owner approval). | P2 | M6 | C |
| TR-WEB-013 | Security tests MUST put an XSS corpus into deck text, alternate text, hyperlinks, notes, comments, names and template models and verify in all three browsers that no script runs and no CSP violation is reported. | P1 | M6 | U |
| TR-WEB-014 | AI-surface tests MUST cover each format object, `convertTextToHtml`, `renderAnimationFrames`, `PSA3001`–`PSA3006` and positive and negative fixtures for PSL3001–PSL3006. | P1 | M6 | U |
| TR-WEB-015 | Epic E30 MUST NOT close until TR-WEB-001 to TR-WEB-011, TR-WEB-013 and TR-WEB-014 pass and NFR-WEB-001, NFR-WEB-002, NFR-WEB-004, NFR-WEB-005 and NFR-WEB-007 are met. | P1 | M6 | C |

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| Export.HtmlOptions, Export.IHtmlOptions | `HtmlExportOptions` | IR-WEB-002, FR-WEB-020..122 | P1 | SlidesLayoutOptions → `Notes` (HTML text, [24](24-scene-construction.md) mapping); InkOptions and DisableFontLigatures → `Rendering`; ShowHiddenSlides → `Pages.IncludeHidden`; HtmlFormatter → `Layout`, `Css`, `ShowSlideTitles`, `Hooks`; SlideImageFormat → `SlideImages`; JpegQuality, PicturesCompression, DeletePicturesCroppedAreas → `Images`; SvgResponsiveLayout → `Responsive`; the link-embed constructor argument → `ResourcePolicy` |
| Export.Html5Options, Export.IHtml5Options | `Html5ExportOptions` | FR-WEB-160..183 | P1 | AnimateTransitions, AnimateShapes → same names; EmbedImages → `Resources = Embed`; OutputPath → the `IExportOutput` target; PicturesCompression → `Images`; DisableFontLigatures → `Rendering`; SlidesLayoutOptions → `Notes` |
| Export.HtmlFormatter, Export.IHtmlFormatter | `HtmlLayout` (`Document`, `SlideShow`) with `Css`, `ShowSlideTitles` and `Hooks` | FR-WEB-020..022, FR-WEB-034, FR-WEB-100 | P1 | Document and slide-show formatters → layouts; custom formatter → `Hooks` |
| Export.IHtmlFormattingController | `HtmlHooks` | FR-WEB-100..105 | P1 | Document, slide and shape start and end callbacks |
| Export.HtmlGenerator, Export.IHtmlGenerator | `IHtmlBuilder` with `HtmlHookContext` | FR-WEB-101..104 | P1 | AddHtml → `TrustedHtml`; AddText → `Text`; AddAttributeValue → `Attribute`; slide indices and image size in the context |
| Export.EmbedAllFontsHtmlController | `HtmlFontOptions` (`Embedding`, `ExcludedFamilies`) and the `Font` hook | FR-WEB-070..074 | P1 | The exclude list → `ExcludedFamilies`; WriteFont and WriteAllFonts → the `Font` hook |
| Export.EmbeddedWoffFontsHtmlController, Export.IEmbeddedWoffFontsHtmlController | `HtmlFontEmbedding.Woff` (WOFF2 is the default) | FR-WEB-070, FR-WEB-071 | P2 | |
| Export.EmbeddedEotFontsHtmlController, Export.IEmbeddedEotFontsHtmlController | `HtmlFontEmbedding.Eot` | FR-WEB-071 | P3 | Legacy browsers only |
| Export.ResponsiveHtmlController, Export.IResponsiveHtmlController | `HtmlExportOptions.Responsive` (default true) | FR-WEB-031, FR-WEB-053 | P1 | |
| Export.VideoPlayerHtmlController, Export.IVideoPlayerHtmlController, Export.VideoPlayerHtmlControllerFactory, Export.IVideoPlayerHtmlControllerFactory | `HtmlMediaOptions` (`Mode`, `Files`, `BaseUri`, `Captions`) | FR-WEB-090..096 | P1 | Path, file name and base URI arguments → the output target and `BaseUri` |
| Export.ILinkEmbedController | `HtmlResourcePolicy`, `ResourceUrl` and `IExportOutput` | FR-WEB-110..113, FR-WEB-015 | P1 | GetObjectStoringLocation → policy decision; GetUrl → `ResourceUrl`; SaveExternal → the export output |
| Export.LinkEmbedDecision | `HtmlResourceDecisionKind` | FR-WEB-110 | P1 | Link → `Link`; Embed → `Embed`; Ignore → `Ignore`; plus `Default` |
| Export.ITextToHtmlConversionOptions, Export.TextToHtmlConversionOptions | `TextToHtmlOptions` | FR-WEB-130..139 | P1 | AddClipboardFragmentHeader → `ClipboardFragmentHeader`; TextInheritanceLimit → `Inheritance`; LinkEmbedController → `ResourcePolicy`; EncodingName → `Encoding` |
| Export.TextInheritanceLimit | `TextInheritanceScope` | FR-WEB-131 | P1 | All → `All`; TextBox → `TextBody`; ParagraphOnly → `ParagraphOnly` |
| Export.MarkdownSaveOptions | `MarkdownExportOptions` | FR-WEB-230..255 | P1 | ExportType, Flavor, NewLineType, HandleRepeatedSpaces, RemoveEmptyLines, ShowComments, ShowHiddenSlides, ShowSlideNumber, SlideNumberFormat → same-purpose options; BasePath and ImagesSaveFolderName → `BaseUrl` and `ImagesFolder`; ImageSaving and SvgImageSaving events → `ImageSaving` |
| Export.MarkdownSaveOptions+MarkdownImageSavingHandler, Export.MarkdownSaveOptions+MarkdownSvgImageSavingHandler | `MarkdownImageSaving` delegate with `MarkdownImageContext` (`IsSvg`) | FR-WEB-249 | P1 | One callback for raster and SVG pictures; returning a link replaces the by-reference link argument |
| Export.MarkdownExportType | `MarkdownExportType` | FR-WEB-233..235 | P1 | Sequential, TextOnly, Visual |
| Export.Flavor | `MarkdownFlavor` | FR-WEB-231, FR-WEB-236..241 | P1 | All 24 values, each with a feature set (section 6.11) |
| Export.NewLineType | `MarkdownNewLine` | FR-WEB-248 | P1 | Windows → `CrLf`; Unix → `Lf`; Mac → `Cr` |
| Export.HandleRepeatedSpaces | `RepeatedSpaceHandling` | FR-WEB-246 | P1 | None → `None`; AlternateSpacesToNbsp → `AlternateToNbsp`; MultipleSpacesToNbsp → `AllButFirstToNbsp` |
| Export.GifOptions, Export.IGifOptions | `GifExportOptions` | FR-WEB-300..308 | P1 | FrameSize → `FrameSize`; ExportHiddenSlides → `IncludeHiddenSlides`; TransitionFps → `TransitionFramesPerSecond`; DefaultDelay → `DefaultSlideDuration` |
| Export.PresentationAnimationsGenerator | `FrameGenerator` with `FrameGenerationOptions` and `CreatePlayers` | FR-WEB-320..329 | P1 | Frame size, default delay and hidden-slide settings → options; the new-animation event → `CreatePlayers` |
| Export.PresentationPlayer | `FrameGenerator.GenerateAsync` (`IAsyncEnumerable<RenderedFrame>`) | FR-WEB-320..325 | P1 | Frame rate → `FramesPerSecond`; frame index → `RenderedFrame.Index`; timing from chapter 20's frame enumeration |
| Export.PresentationPlayer+FrameTickHandler, Export.FrameTickEventArgs | `RenderedFrame` items of the enumeration | FR-WEB-322..324 | P1 | Events replaced by async enumeration; GetFrame → `RenderedFrame.Image`; the player reference → the enumeration itself |
| Export.IPresentationAnimationPlayer | `SlideAnimationPlayer` (over chapter 20's `SlideTimeline`) | FR-WEB-327 | P1 | Duration → `Duration`; SetTimePosition and GetFrame → `GetDisplayList` and `RenderFrame` |
| Export.Web.WebDocument | `WebExportPipeline` | FR-WEB-200, FR-WEB-207 | P2 | Input, Output, Global and Save map to `Templates`, `Output`, `Global` and `SaveAsync` |
| Export.Web.WebDocumentOptions | `WebPipelineOptions` | FR-WEB-211, FR-WEB-212 | P2 | TemplateEngine → `Engine`; OutputSaver → the sink passed to `SaveAsync`; EmbedImages, AnimateTransitions, AnimateShapes → same names |
| Export.Web.Input | `WebTemplateSet` | FR-WEB-203 | P2 | Templates come from text or embedded sources, not file paths |
| Export.Web.Output | `WebOutput` | FR-WEB-208 | P2 | Add overloads, BindResource and GetResourcePath kept as typed methods |
| Export.Web.IOutputFile, Export.Web.OutputFile | `WebOutputFile` | FR-WEB-208, FR-WEB-210 | P2 | Abstract class with path and media type |
| Export.Web.IOutputSaver | `IWebOutputSink` and `WebOutputSinks.To(IExportOutput)` | FR-WEB-210 | P2 | |
| Export.Web.ITemplateEngine | `IWebTemplateEngine` with `SafeTemplateEngine` | FR-WEB-201, FR-WEB-202, FR-WEB-211 | P2 | Compile returns a template; models are `WebValue` trees, not `object` with a `Type` |
| Export.Web.Storage | `WebStorage` | FR-WEB-209 | P2 | Typed `WebValue` entries instead of generic object storage |
| Export.Web.TemplateContext`1 | `WebTemplateContext` | FR-WEB-204, FR-WEB-205 | P2 | Model, Output, Local, Global; the generic sub-model method → `WithModel` |
| Export.Xaml.XamlOptions, Export.Xaml.IXamlOptions | `XamlExportOptions` | FR-WEB-280..284 | P2 | ExportHiddenSlides → `IncludeHiddenSlides`; OutputSaver → the export output |
| Export.Xaml.IXamlOutputSaver | `IExportOutput` ([27](27-pdf-export.md) §3.3) | FR-WEB-284 | P2 | |

## 12. AI surface

Web exports add no `DeckView` fields and no `ElementRef` steps; HTML elements carry `data-ref` (section 6.2). They plug into `exportPresentation` ([27](27-pdf-export.md) §12.2) and add two read-only requests.

### 12.1 Format parameters

| Object | Fields (types and ranges) |
|---|---|
| `html` | `layout` (`document`, `slideShow`, `slidePerFile`); `slideImages` (`svg` or `{ bitmap: { scale: 0.1–10, format: "png" or "jpeg" } }`); `slideEmbedding` (`inline`, `external`); `semanticLayer` (`visuallyHidden`, `visible`, `none`); `responsive`, `showSlideTitles`, `openExternalLinksInNewTab` (boolean); `language` (BCP 47); `notes` and `comments` (`none`, `below`, `aside`); `commentsWithoutAuthor` (boolean); `fonts` (`{ embedding: "none", "woff2", "woff", "eot" or "link", excludedFamilies: string[] (at most 64), subset }`); `media` (`{ mode: "players", "posters" or "omit", files: "link" or "embed", maxEmbeddedBytes: 0–2147483648, baseUri, captions }`); `images` (`{ jpegQuality: 1–100, sufficientResolution: 36–2400 or null, deleteCroppedAreas }`); `css` (string, at most 1 MiB, sanitized); `templates` (object of up to 64 template strings, at most 256 KiB each); `shapeAttributes` (`{ ref, classes?, data? }`, at most 1,000) |
| `html5` | `comments`, `commentsWithoutAuthor`, `templates` (as `html`); `animateTransitions`, `animateShapes` (boolean); `resources` (`embed`, `link`); `player` (`{ controls, keyboard, hashNavigation, autoPlay, loop, respectReducedMotion, externalScript }`); `semanticLayer`, `notes`, `fonts`, `media`, `images` as for `html` |
| `markdown` | `flavor` (the 24 names in lower camel case); `profile` (`standard`, `llmFriendly`, `powerSharpRoundTrip`); `exportType` (`sequential`, `textOnly`, `visual`); `fileName`, `imagesFolder`, `baseUrl` (strings, validated paths); `newLine` (`crlf`, `lf`, `cr`); `repeatedSpaces` (`none`, `alternateToNbsp`, `allButFirstToNbsp`); `removeEmptyLines`, `includeHiddenSlides`, `includeNotes`, `includeComments`, `showSlideNumbers`, `includeRefs` (boolean); `slideNumberFormat` (at most 64 characters); `visualImages` (as `html.slideImages`) |
| `xaml` | `includeHiddenSlides` (boolean); `text` (`glyphs`, `outlines`); `fileNamePattern` |
| `gif` | `frameSize` (`{ width: 16–4096, height: 16–4096 }` or null); `includeHiddenSlides`, `animateShapes`, `optimizeFrames` (boolean); `transitionFramesPerSecond` (1–50); `defaultSlideDurationMs`, `clickStepDurationMs` (1–600000); `loopCount` (0–65535); `palette` (`global`, `perFrame`); `dither` (`none`, `floydSteinberg`) |
| `frames` | `framesPerSecond` (1–120); `reducedMotion` (boolean); `frameSize`; `includeTransitions`, `animateShapes`, `includeHiddenSlides` (boolean); `defaultSlideDurationMs`, `clickStepDurationMs`; `maxFrames` (1–1,000,000) |

Markdown also accepts `output: { kind: "inline" }` (FR-WEB-346).

How a request maps to the options:

- `includeHiddenSlides` of a format counts when the request has no `includeHidden`; `includeHidden` wins.
- `layout: slidePerFile`, `slideEmbedding: external`, `fonts.embedding: link`, `media.files: link`, `html5.resources: link` and `html5.player.externalScript` write files next to the page, so the target MUST end in `.zip` (`PSA2704`).
- `media.files` is refused for `html5` (`PSA3805`), because `resources` decides it.
- `markdown.fileName` names the file in a ZIP file; another target has its own name.
- `html.shapeAttributes` is not in the schema until an option exists (T30.25.02).
- Not in requests, because they are code or belong to the host: `Pages`, `Rendering`, `Runtime`, `ResourcePolicy`, `ResourceUrl`, `Hooks`, `ImageSaving`, and `Content` of the frames.

### 12.2 Read-only requests

| Request | Parameters | Result | Errors |
|---|---|---|---|
| `convertTextToHtml` | `target` (text-shape ref, `…/text`, or `…/text/para:<n>` with `count`); `inheritance` (`all`, `textBody`, `paragraphOnly`); `clipboardHeader` (boolean); `encoding` (string); `mathAsMathML` (boolean) | `{ text, encoding, byteLength }` | `PSA3005`, `PSA3803`, `PSA3804` |
| `renderAnimationFrames` | `slide` (slide ref); `times` (array of up to 16 milliseconds within the slide duration) or `steps` (array of up to 16 click-step indices: 0 is the slide before the first click, n the moment when the effects of click n have ended). `times` count from the start of the slide and include its transition; `vision` (the `VisionRenderOptions` budget of [38](38-ai-agent-interface.md) §8) | images (data content) with time, step and mark maps | `PSA3006`, `PSA3803` |

### 12.3 Operation errors

| Code | When | Hint |
|---|---|---|
| PSA3001 | A template override does not compile | Template key, line, column and message |
| PSA3002 | A `shapeAttributes` entry is invalid | The field and the rule |
| PSA3003 | Frame or GIF limits would be exceeded (count or size estimate) | Suggests a lower frame rate or smaller frame size |
| PSA3004 | The request supplies hooks, trusted HTML, scripts or a custom engine | These are typed-API only |
| PSA3005 | `convertTextToHtml` target has no text body | Nearest text-bearing ref |
| PSA3006 | `renderAnimationFrames` times or steps are out of range | The slide duration and step count |

### 12.4 Preflight lint

| Rule | Severity | Package | Checks | Threshold | Suggested fix |
|---|---|---|---|---|---|
| PSL3001 | info | rendering | Animation effects the HTML5 player will play as fallbacks | at least one; lists presets and refs | none; hint lists the fallback used |
| PSL3002 | info | core | Transitions not in the supported set will play as fade (HTML5); for GIF and frames only unknown transitions, because the renderer has all others | at least one | `setTransition` with a supported type on the listed slides |
| PSL3003 | warning | core | Media larger than `maxEmbeddedBytes` or linked from the web will be missing from an offline single-file page | any | none; hint suggests `media.files: "link"` with a folder target |
| PSL3004 | info | core | The Markdown flavor cannot express constructs the deck uses (tables, strikethrough, math, superscript) | per construct | none; hint suggests `flavor: "github"` |
| PSL3005 | warning | rendering | Estimated GIF size or frame count exceeds 25 MB or 3,000 frames | above threshold | none; hint suggests a smaller frame size or rate |
| PSL3006 | info | rendering | Text in fonts excluded from embedding or not embeddable will use browser fallback fonts or outlines | any | none |

## 13. Open questions

1. HTML5 animation targets need element markers at paragraph, word and letter granularity in the display list ([03](03-display-list.md), [24](24-scene-construction.md)), like the shape markers of [29](29-svg-emf-export.md) open question 1. Lead decides. Tracked as D-122.
2. CI tools: Nu Html Checker, cmark-gfm, Playwright browsers with axe-core, and WPF `XamlReader` on Windows. Owner decides. Tracked as D-075.
3. Default HTML layout: `Document` (works without script, best for search and accessibility) or `SlideShow`. Proposed: `Document`. API review decides.
4. EOT font embedding (P3) only matters for retired browsers; proposed: drop unless a user asks. Owner decides. Tracked as D-076.
5. The Markdown flavor table (section 6.11) is conservative; E30 verifies each flavor's documented syntax and may enable more constructs. E30 decides.
6. XAML dialect: WPF only (P2), or also WinUI 3 and Avalonia. Proposed: WPF only. Owner decides. Tracked as D-077.
7. The HTML5 player is JavaScript written by the team; its build needs a minifier. Proposed: a small in-house minifier written in C# (no Node.js toolchain). Owner decides. Tracked as D-078.
8. Default media handling in single-file exports: link (smaller pages) or embed (offline pages). Proposed: link, with PSL3003 warning. API review decides.
9. Page language fallback and URL details, found by T30.01.03 and T30.01.05. FR-WEB-010 does not say what `lang` a page gets when neither the option nor the deck has a well-formed language; the default is `en`, and an ill-formed deck language is skipped. `data:` passes only for resources (src, srcset, poster, data), never for hyperlinks; EOT fonts embedded as `data:application/vnd.ms-fontobject` would fail the `data:font/*` rule. A URL whose scheme part holds white space or controls, or whose scheme is entity-encoded, is dropped even when a browser would read it otherwise. The CSP string goes into the export result, not into the page, because hashes are known only after the single-pass write. Tracked as D-158.
10. Template grammar, found by T30.12.01. §6.9 lists `raw-close` without defining it (ignored), gives `{{^path}}` no closing tag (`{{/if}}` closes it), and leaves `ws` and `letter` undefined (space, tab, CR and LF; ASCII letters and digits). `{{else}}` is allowed once, directly inside `#if`. There is no way to write a literal `{{`. The spec sets no section nesting limit (default 64, at most 256), and FR-WEB-206's 1 MiB is read as UTF-8 bytes.
11. Template escaping contexts, found by T30.12.02. FR-WEB-202 allows only json in script but does not require a JSON script type; the analyzer requires application/json or application/ld+json. The chapter lists six URL attributes; xlink:href, formaction, imagesrcset, data, ping and legacy URL attributes are also treated as URLs, and a denied-attribute list and resource-only elements are added. §6.9 does not say how contexts carry across sections and partials. Open question 10 does not say what the css helper writes; url() inside a style value is not inspected, so T30.12.03 must quote or policy-check it. Static template markup is not sanitized, so S30.12's safety holds only for model values. PS3016 for the analysis budget is not listed in FR-WEB-206.
12. Template rendering, found by T30.12.03. WebValue is a sealed class, not the §3.6 abstract record, because IR-WEB-004 requires sealed public classes, and its text kind is named Text. WebValue.Resource waits for WebOutputFile (T30.13.02), and IWebTemplateEngine with its Instance is left to T30.13.01. The grammar cannot index arrays, since names start with a letter. Defaults chosen: empty trusted HTML is falsy, every JSON value and an empty object are truthy, arrays and objects render as nothing (failing in strict mode), and a missing partial is always PS3014. A step limit of 100,000,000 (PS3016) is added beyond FR-WEB-206, because nested partials that render nothing can otherwise run exponentially long. The css helper drops text such as "Note: x" that looks like a URL scheme.
13. Pipeline, found by T30.13.01. §3.6 declares an abstract WebOutputFile, which IR-WEB-004 forbids, so it is a sealed class with an internal constructor. FR-WEB-203 gives WebTemplateException no shape; it carries the code, template key, line and column, with 0 meaning not tied to a tag. WebPipelineOptions gains Strict and Runtime, and WebTemplateContext a CancellationToken. Media types of template files come from the path extension. FR-WEB-211's rule that agent-supplied templates use the safe engine must be enforced by the agent layer, and WebOutput with duplicate-path checks is left to T30.13.02.
14. Outputs, found by T30.13.02. ImageRef, MediaRef and HtmlFontEmbedding in the §3.6 signatures are defined nowhere, so WebOutput takes bytes or an IBlobSource with an explicit media type, and fonts are written as their program bytes until the T30.05 font tasks convert them. FR-WEB-210 gives only To(IExportOutput), which already covers directory, ZIP and memory, so no other sinks exist. A resource value in the json helper is its relative URL string. Duplicate paths throw ArgumentException. Text files are capped by MaxOutputBytes, but no limit for binary files is named; FR-WEB-206 and ResourceLimits.MaxExportBytes should be reconciled.
