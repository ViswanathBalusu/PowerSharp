// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Export.Svg;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>
/// The options of the Markdown export (spec 30 section 3.7, FR-WEB-230 to FR-WEB-255).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. <see cref="Validate"/> checks the values that cannot work
/// (a path that is not a relative export path, a slide number format that cannot be applied, an enumeration value that is not a
/// member) and names the property in the <see cref="ArgumentException"/>; <see cref="MarkdownExport"/> calls it before it writes anything.
/// </para>
/// <para>
/// <b>The profile for language models.</b> <see cref="MarkdownProfile.LlmFriendly"/> writes <see cref="MarkdownFlavor.Default"/> with LF and with refs whatever <see cref="Flavor"/>, <see cref="NewLine"/> and
/// <see cref="IncludeRefs"/> say, and its headings have the slide numbers instead of a line of <see cref="ShowSlideNumbers"/>. The other options stay in effect. The text up to the end of a slide does not
/// depend on the slides after it, as long as the title, the author and the language of the deck stay the same and the links of an <see cref="ImageSaving"/> callback depend on the picture only.
/// </para>
/// <para>
/// <b>The profile for the importer.</b> <see cref="MarkdownProfile.PowerSharpRoundTrip"/> writes what the Markdown importer of PowerSharp reads: the title, the size and the footer as front matter, the layout and
/// the notes of each slide as comments, code as fenced blocks with their language and formulas between two pairs of dollar signs. The importer takes one text, one table and one picture for each slide. Something
/// of a slide that it would lose or read in another way is reported as <c>PS3022</c> with the ref of the shape and the argument <c>construct</c>. How a slide looks (places, sizes, colors, animations) is no part
/// of the document and is not reported. A picture is a file, or a <c>data:</c> address where no file is saved. Of the options, <see cref="NewLine"/>, <see cref="FileName"/>, <see cref="ImagesFolder"/>,
/// <see cref="BaseUrl"/>, <see cref="IncludeHiddenSlides"/>, <see cref="Pages"/>, <see cref="IncludeNotes"/>, <see cref="ImageSaving"/>, <see cref="Rendering"/> and <see cref="Runtime"/> are used.
/// </para>
/// </remarks>
public sealed record MarkdownExportOptions
{
    /// <summary>Gets the Markdown dialect to write. The default is <see cref="MarkdownFlavor.Default"/>: CommonMark 0.31.2 with GFM tables and strikethrough.</summary>
    public MarkdownFlavor Flavor { get; init; } = MarkdownFlavor.Default;

    /// <summary>Gets the output profile. The default is <see cref="MarkdownProfile.Standard"/>.</summary>
    public MarkdownProfile Profile { get; init; } = MarkdownProfile.Standard;

    /// <summary>Gets what the document holds (FR-WEB-233 to FR-WEB-235). The default is <see cref="MarkdownExportType.Sequential"/>.</summary>
    public MarkdownExportType ExportType { get; init; } = MarkdownExportType.Sequential;

    /// <summary>Gets the path of the Markdown file in the output: a relative export path with forward slashes. The default is <c>presentation.md</c>.</summary>
    public string FileName { get; init; } = "presentation.md";

    /// <summary>Gets the folder of the pictures in the output, relative to the Markdown file. The default is <c>images</c>.</summary>
    public string ImagesFolder { get; init; } = "images";

    /// <summary>Gets the text that is put before the relative path of every image link. The default is the empty string.</summary>
    public string BaseUrl { get; init; } = string.Empty;

    /// <summary>Gets the line ending. The default is <see cref="MarkdownNewLine.Lf"/>.</summary>
    public MarkdownNewLine NewLine { get; init; } = MarkdownNewLine.Lf;

    /// <summary>Gets how runs of spaces are written (FR-WEB-246). The default is <see cref="RepeatedSpaceHandling.None"/>.</summary>
    public RepeatedSpaceHandling RepeatedSpaces { get; init; } = RepeatedSpaceHandling.None;

    /// <summary>Gets a value indicating whether blank lines are collapsed and empty paragraphs dropped (FR-WEB-247). The default is <see langword="false"/>.</summary>
    public bool RemoveEmptyLines { get; init; }

    /// <summary>
    /// Gets a value indicating whether hidden slides are written, with <c> (hidden)</c> appended to their heading (FR-WEB-244). The default is
    /// <see langword="false"/>: a hidden slide is left out.
    /// </summary>
    public bool IncludeHiddenSlides { get; init; }

    /// <summary>Gets the slides to write, in the order of the selection. A hidden slide is written when this or <see cref="IncludeHiddenSlides"/> includes hidden slides.</summary>
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;

    /// <summary>Gets a value indicating whether the notes of a slide are written after its content (FR-WEB-242). The default is <see langword="true"/>.</summary>
    public bool IncludeNotes { get; init; } = true;

    /// <summary>Gets a value indicating whether the comments of a slide are written (FR-WEB-243). The default is <see langword="false"/>.</summary>
    public bool IncludeComments { get; init; }

    /// <summary>Gets a value indicating whether a line with the slide number follows each slide heading (FR-WEB-245). The default is <see langword="false"/>.</summary>
    public bool ShowSlideNumbers { get; init; }

    /// <summary>
    /// Gets the format of the slide number line: <c>{0}</c> is the number and <c>{1}</c> the count, each at most once, with <c>{{</c> and
    /// <c>}}</c> for the braces themselves. The default is <c>Slide {0}</c>. The <see cref="MarkdownProfile.LlmFriendly"/> profile writes
    /// no count.
    /// </summary>
    public string SlideNumberFormat { get; init; } = "Slide {0}";

    /// <summary>
    /// Gets a value indicating whether HTML comments with the refs of slides and shapes are written, such as <c>&lt;!-- ref: slide:256/shape:4 --&gt;</c> before what the shape says. The default is <see langword="false"/>;
    /// the <see cref="MarkdownProfile.LlmFriendly"/> profile forces it. A flavor without inline HTML has no comments, so nothing is written there (<c>PS3022</c>).
    /// </summary>
    public bool IncludeRefs { get; init; }

    /// <summary>
    /// Gets the callback that decides the link of each raster and SVG picture (FR-WEB-249), or <see langword="null"/> (the default) to save
    /// every picture under <see cref="ImagesFolder"/>.
    /// </summary>
    public MarkdownImageSaving? ImageSaving { get; init; }

    /// <summary>Gets how <see cref="MarkdownExportType.Visual"/> draws each slide: a bitmap or SVG (FR-WEB-235).</summary>
    public SlideImageFormat VisualImages { get; init; } = SlideImageFormat.Bitmap();

    /// <summary>Gets the options of the drawing of slides, such as the fonts.</summary>
    public RenderOptions Rendering { get; init; } = new();

    /// <summary>Gets the settings that do not change the output: diagnostics, progress, parallelism, clock and limits.</summary>
    public ExportRuntimeOptions Runtime { get; init; } = new();

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">
    /// A value cannot work. <see cref="ArgumentException.ParamName"/> is the name of the property; the message states the rule and never
    /// repeats a path.
    /// </exception>
    public void Validate()
    {
        WebOptionsValidation.RequireDefined(Flavor, nameof(Flavor));
        WebOptionsValidation.RequireDefined(Profile, nameof(Profile));
        WebOptionsValidation.RequireDefined(ExportType, nameof(ExportType));
        WebOptionsValidation.RequireDefined(NewLine, nameof(NewLine));
        WebOptionsValidation.RequireDefined(RepeatedSpaces, nameof(RepeatedSpaces));
        WebOptionsValidation.RequireRelativePath(FileName, nameof(FileName));
        WebOptionsValidation.RequireRelativePath(ImagesFolder, nameof(ImagesFolder));
        WebOptionsValidation.RequireNotNull(Pages, nameof(Pages));
        WebOptionsValidation.RequireNotNull(VisualImages, nameof(VisualImages));
        WebOptionsValidation.RequireNotNull(Rendering, nameof(Rendering));
        WebOptionsValidation.RequireSlideNumberFormat(SlideNumberFormat, nameof(SlideNumberFormat));
        if (BaseUrl is null)
        {
            throw new ArgumentException("The base URL must not be null.", nameof(BaseUrl));
        }

        if (Runtime is null)
        {
            throw new ArgumentException("The runtime options must not be null.", nameof(Runtime));
        }
    }
}

/// <summary>The Markdown dialects of the export (spec 30 section 6.11); each has a feature set.</summary>
public enum MarkdownFlavor
{
    /// <summary>CommonMark 0.31.2 with GFM tables and strikethrough.</summary>
    Default = 0,

    /// <summary>CommonMark 0.31.2.</summary>
    CommonMark,

    /// <summary>GitHub Flavored Markdown.</summary>
    Github,

    /// <summary>GitLab Flavored Markdown.</summary>
    GitLab,

    /// <summary>Markdown 1.0.1 by John Gruber.</summary>
    Gruber,

    /// <summary>MultiMarkdown 6.</summary>
    MultiMarkdown,

    /// <summary>PHP Markdown Extra.</summary>
    MarkdownExtra,

    /// <summary>Pandoc Markdown.</summary>
    Pandoc,

    /// <summary>kramdown.</summary>
    Kramdown,

    /// <summary>Markua.</summary>
    Markua,

    /// <summary>Maruku.</summary>
    Maruku,

    /// <summary>python-markdown2 without extras.</summary>
    Markdown2,

    /// <summary>Remarkable.</summary>
    Remarkable,

    /// <summary>Showdown with its default options.</summary>
    Showdown,

    /// <summary>Ghost (markdown-it).</summary>
    Ghost,

    /// <summary>Haroopad.</summary>
    Haroopad,

    /// <summary>iA Writer.</summary>
    IaWriter,

    /// <summary>Redcarpet without extensions.</summary>
    Redcarpet,

    /// <summary>Scholarly Markdown.</summary>
    ScholarlyMarkdown,

    /// <summary>Taiga.</summary>
    Taiga,

    /// <summary>Trello.</summary>
    Trello,

    /// <summary>s9e TextFormatter (Litedown).</summary>
    S9ETextFormatter,

    /// <summary>XWiki Markdown 1.2.</summary>
    XWiki,

    /// <summary>Stack Overflow (CommonMark with tables).</summary>
    StackOverflow,
}

/// <summary>The output profiles of the Markdown export (spec 30 section 3.7).</summary>
public enum MarkdownProfile
{
    /// <summary>The document for people and renderers.</summary>
    Standard = 0,

    /// <summary>The prefix-stable document with refs for language models (FR-WEB-254, FR-WEB-255).</summary>
    LlmFriendly,

    /// <summary>The document that the Markdown importer of PowerSharp reads back to an equivalent deck (FR-ENH-065).</summary>
    PowerSharpRoundTrip,
}

/// <summary>What the Markdown document holds (FR-WEB-233 to FR-WEB-235).</summary>
public enum MarkdownExportType
{
    /// <summary>The text content plus the pictures, in reading order.</summary>
    Sequential = 0,

    /// <summary>The text content without pictures.</summary>
    TextOnly,

    /// <summary>One image per slide, followed by the text of the slide.</summary>
    Visual,
}

/// <summary>The line ending of the Markdown document (FR-WEB-248).</summary>
public enum MarkdownNewLine
{
    /// <summary>CR LF.</summary>
    CrLf = 0,

    /// <summary>LF.</summary>
    Lf,

    /// <summary>CR.</summary>
    Cr,
}

/// <summary>How runs of spaces are written (FR-WEB-246).</summary>
public enum RepeatedSpaceHandling
{
    /// <summary>A run is kept as it is.</summary>
    None = 0,

    /// <summary>Every second space of a run becomes a no-break space.</summary>
    AlternateToNbsp,

    /// <summary>All but the first space of a run become no-break spaces.</summary>
    AllButFirstToNbsp,
}
