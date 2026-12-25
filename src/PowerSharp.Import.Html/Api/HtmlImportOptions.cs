// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Resources;
using PowerSharp.RichText;

namespace PowerSharp.Import.Html;

/// <summary>Where the paragraphs of an import go in a text body (FR-IMP-380).</summary>
public enum HtmlInsertMode
{
    /// <summary>After the last paragraph. The only paragraph of a text body is replaced when it is empty.</summary>
    Append = 0,

    /// <summary>In place of all paragraphs.</summary>
    Replace = 1,

    /// <summary>Before the paragraph that <see cref="HtmlImportOptions.InsertAtParagraph"/> names.</summary>
    InsertAt = 2,
}

/// <summary>What becomes of the images of a document (FR-IMP-368, FR-IMP-386).</summary>
public enum HtmlImagePolicy
{
    /// <summary>They are left out, which PS3136 reports.</summary>
    Ignore = 0,

    /// <summary>Their alternative text stands in the text.</summary>
    AltText = 1,

    /// <summary>They become pictures on slides. A text body has no place for pictures and gets the alternative text.</summary>
    Pictures = 2,
}

/// <summary>How the content of an HTML document is read and formatted (spec 31 section 3.6).</summary>
/// <remarks>A document is untrusted: no script runs, no address is opened, and pictures come only from <c>data:</c> URLs and from <see cref="Resources"/>.</remarks>
public sealed record HtmlImportOptions
{
    /// <summary>Gets the default options.</summary>
    public static HtmlImportOptions Default { get; } = new();

    /// <summary>Gets where the paragraphs go. An import of slides does not use it.</summary>
    public HtmlInsertMode Insert { get; init; } = HtmlInsertMode.Append;

    /// <summary>Gets the index for <see cref="HtmlInsertMode.InsertAt"/>, from 0 to the number of paragraphs.</summary>
    public int InsertAtParagraph { get; init; }

    /// <summary>Gets the absolute address that relative addresses start from, or <see langword="null"/> for that of the <c>base</c> element of the document (FR-IMP-402).</summary>
    public Uri? BaseUri { get; init; }

    /// <summary>Gets what loads the images of a document, or <see langword="null"/> to have only those in <c>data:</c> URLs (FR-IMP-400).</summary>
    public IResourceResolver? Resources { get; init; }

    /// <summary>Gets what becomes of images.</summary>
    public HtmlImagePolicy Images { get; init; } = HtmlImagePolicy.Ignore;

    /// <summary>
    /// Gets a value that tells whether the text looks like that of the target: only what the document formats itself, headings, inline elements and lists is written. Otherwise the
    /// paragraphs declare everything that a browser would show (FR-IMP-369).
    /// </summary>
    public bool InheritTargetFormatting { get; init; } = true;

    /// <summary>Gets the font size that relative sizes start from, or <see langword="null"/> for the one that text has where it is inserted (FR-IMP-370).</summary>
    public Length? BaseFontSize { get; init; }

    /// <summary>Gets a value that tells whether the rules of <c>style</c> elements apply. <c>style</c> attributes always do.</summary>
    public bool ApplyStyleElements { get; init; } = true;

    /// <summary>
    /// Gets what chooses a font from the families of a <c>font-family</c> value, in their order and with the generic names, or <see langword="null"/> to take the first one that names a font.
    /// The function gives <see langword="null"/> to leave the choice to the import.
    /// </summary>
    public Func<IReadOnlyList<string>, string?>? ChooseFontFamily { get; init; }

    /// <summary>Gets the schemes that links may have. <c>javascript</c> and other schemes that run something are refused even when the list has them.</summary>
    public IReadOnlyList<string> AllowedUrlSchemes { get; init; } = ["http", "https", "mailto"];

    /// <summary>Gets the label of the encoding of a stream that names none, or <see langword="null"/> for UTF-8.</summary>
    public string? FallbackEncoding { get; init; }

    /// <summary>Gets the limits for the document.</summary>
    public HtmlImportLimits Limits { get; init; } = HtmlImportLimits.Default;

    /// <summary>Gets where the diagnostics go.</summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;

    /// <summary>Gets what is told how far an import of slides is, or <see langword="null"/> (FR-IMP-003).</summary>
    public IProgress<ProgressInfo>? Progress { get; init; }

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">A value cannot be used.</exception>
    internal void Validate()
    {
        Require(Enum.IsDefined(Insert), nameof(Insert), "is no HtmlInsertMode");
        Require(Enum.IsDefined(Images), nameof(Images), "is no HtmlImagePolicy");
        Require(BaseUri is null or { IsAbsoluteUri: true }, nameof(BaseUri), "is not an absolute address");
        Require(BaseFontSize is null || (BaseFontSize.Value >= Length.FromPoints(1) && BaseFontSize.Value <= Length.FromPoints(4000)), nameof(BaseFontSize), "is not from 1 pt to 4000 pt");
        Require(AllowedUrlSchemes is not null, nameof(AllowedUrlSchemes), "is null");
        foreach (string scheme in AllowedUrlSchemes!)
        {
            Require(scheme is not null && LinkMapper.SchemeOf(scheme + ":") is not null, nameof(AllowedUrlSchemes), "has an entry that is no name of a scheme");
        }

        Require(Limits is not null, nameof(Limits), "is null");
        Require(Diagnostics is not null, nameof(Diagnostics), "is null");
        Diagnostics!.Validate();
    }

    private static void Require(bool isValid, string property, string problem)
    {
        if (!isValid)
        {
            throw Invalid(property + " " + problem + ".", nameof(HtmlImportOptions));
        }
    }

    // The options are the argument of the caller, not of the method that checks them.
    internal static ArgumentException Invalid(string message, string paramName)
    {
        return new ArgumentException(message, paramName);
    }
}

/// <summary>What an import into a text body made.</summary>
/// <param name="Paragraphs">The new paragraphs in their order.</param>
/// <param name="Report">The report, with one unit.</param>
public sealed record HtmlImportResult(IReadOnlyList<Paragraph> Paragraphs, ImportReport Report);
