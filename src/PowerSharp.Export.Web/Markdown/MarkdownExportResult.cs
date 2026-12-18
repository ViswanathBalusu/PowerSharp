// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>The result of <see cref="MarkdownExport.SaveAsMarkdown"/> (spec 30 section 3.7, FR-WEB-230, FR-WEB-231).</summary>
/// <param name="Summary">The fields every exporter reports: the format name <c>markdown</c>, the number of slides written, the bytes of the Markdown file and the diagnostics.</param>
/// <param name="Files">The paths of the files written to the output, in the order they were created: the Markdown file first, then the pictures.</param>
/// <param name="FeaturesUsed">The feature set of the flavor that the document was written for.</param>
public sealed record MarkdownExportResult(ExportSummary Summary, IReadOnlyList<string> Files, MarkdownFeatureSet FeaturesUsed);

/// <summary>
/// The Markdown constructs a flavor allows (spec 30 section 6.11): a construct is enabled only where the flavor documents it without
/// opt-in extensions; otherwise its fallback applies (HTML when the flavor allows inline HTML, plain text when it does not).
/// </summary>
/// <param name="Tables">Whether the flavor has pipe tables.</param>
/// <param name="Strikethrough">Whether the flavor has <c>~~</c> strikethrough.</param>
/// <param name="InlineHtml">Whether the flavor passes inline HTML through.</param>
/// <param name="HardBreaks">How a hard line break is written.</param>
/// <param name="Math">How formulas are written.</param>
/// <param name="Superscript">How superscripts are written.</param>
/// <param name="FencedCode">Whether the flavor has fenced code blocks.</param>
/// <param name="ImageSize">How the size of a picture is written.</param>
public sealed record MarkdownFeatureSet(
    bool Tables,
    bool Strikethrough,
    bool InlineHtml,
    HardBreakStyle HardBreaks,
    MathSyntax Math,
    SuperscriptSyntax Superscript,
    bool FencedCode,
    ImageSizeSyntax ImageSize)
{
    /// <summary>Gets the feature set of <see cref="MarkdownFlavor.Default"/>: CommonMark 0.31.2 with GFM tables and strikethrough (spec 30 section 6.11).</summary>
    internal static MarkdownFeatureSet DefaultSet { get; } = new(
        Tables: true,
        Strikethrough: true,
        InlineHtml: true,
        HardBreaks: HardBreakStyle.Backslash,
        Math: MathSyntax.None,
        Superscript: SuperscriptSyntax.Html,
        FencedCode: true,
        ImageSize: ImageSizeSyntax.Html);
}

/// <summary>How a hard line break inside a paragraph is written.</summary>
public enum HardBreakStyle
{
    /// <summary>Two spaces at the end of the line.</summary>
    TrailingSpaces = 0,

    /// <summary>A backslash at the end of the line.</summary>
    Backslash,

    /// <summary>A <c>&lt;br&gt;</c> tag.</summary>
    HtmlBreak,
}

/// <summary>How formulas are written.</summary>
public enum MathSyntax
{
    /// <summary>The flavor has no math; a formula is written as linear text in a code span.</summary>
    None = 0,

    /// <summary><c>$…$</c> and <c>$$…$$</c>.</summary>
    Dollar,

    /// <summary><c>$$…$$</c> only.</summary>
    DoubleDollar,

    /// <summary><c>\(…\)</c> and <c>\[…\]</c>.</summary>
    BackslashParen,

    /// <summary>GitLab: <c>$`…`$</c> and a fenced <c>math</c> block.</summary>
    DollarBacktick,
}

/// <summary>How superscripts are written.</summary>
public enum SuperscriptSyntax
{
    /// <summary>The flavor has no superscript; the text is written as it is.</summary>
    None = 0,

    /// <summary><c>^…^</c>.</summary>
    Caret,

    /// <summary>A <c>&lt;sup&gt;</c> element.</summary>
    Html,
}

/// <summary>How the size of a picture is written (FR-WEB-241).</summary>
public enum ImageSizeSyntax
{
    /// <summary>The size is not written.</summary>
    None = 0,

    /// <summary>An <c>&lt;img width height&gt;</c> element.</summary>
    Html,

    /// <summary>Pandoc attributes: <c>{width=…}</c>.</summary>
    Pandoc,

    /// <summary>kramdown attributes: <c>{: width="…"}</c>.</summary>
    Kramdown,
}

/// <summary>
/// Decides the link of a picture (spec 30 section 3.7, FR-WEB-249): return the link to use and no file is written, or
/// <see langword="null"/> to have the picture saved under the images folder.
/// </summary>
/// <param name="image">The picture.</param>
/// <returns>A link whose scheme is allowed, or <see langword="null"/>.</returns>
public delegate string? MarkdownImageSaving(MarkdownImageContext image);

/// <summary>A picture offered to <see cref="MarkdownImageSaving"/> (spec 30 section 3.7).</summary>
public sealed class MarkdownImageContext
{
    internal MarkdownImageContext(ElementRef source, string mediaType, bool isSvg, ReadOnlyMemory<byte> data, string suggestedPath, string altText)
    {
        Source = source;
        MediaType = mediaType;
        IsSvg = isSvg;
        Data = data;
        SuggestedPath = suggestedPath;
        AltText = altText;
    }

    /// <summary>Gets the ref of the picture shape.</summary>
    public ElementRef Source { get; }

    /// <summary>Gets the media type of <see cref="Data"/>, for example <c>image/png</c>.</summary>
    public string MediaType { get; }

    /// <summary>Gets a value indicating whether the picture is SVG.</summary>
    public bool IsSvg { get; }

    /// <summary>Gets the bytes of the image.</summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>Gets the path that the image would be saved to: <c>&lt;ImagesFolder&gt;/&lt;sha256-12&gt;.&lt;ext&gt;</c>.</summary>
    public string SuggestedPath { get; }

    /// <summary>Gets the alternate text of the picture: its alternate text, else its name.</summary>
    public string AltText { get; }
}
