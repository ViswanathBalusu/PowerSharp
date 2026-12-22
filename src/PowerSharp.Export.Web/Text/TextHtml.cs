// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Export.Web.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;
using PowerSharp.RichText;

namespace PowerSharp.Export.Web;

/// <summary>Writes one text of a slide as HTML, for editors and the clipboard (spec 30 sections 3.4 and 4.10).</summary>
#pragma warning disable RS0026 // spec 30 section 3.4: both overloads take optional options
public static class TextHtml
{
    /// <summary>Writes all paragraphs as an HTML fragment.</summary>
    /// <param name="text">The text.</param>
    /// <param name="options">The options, or <see langword="null"/>.</param>
    /// <returns>One <c>p</c> per paragraph, or list items in lists, with one <c>span</c> per run.</returns>
    public static string ToHtml(this TextBody text, TextToHtmlOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Write(text, 0, text.Paragraphs.Count, options ?? new TextToHtmlOptions());
    }

    /// <summary>Writes a range of paragraphs as an HTML fragment.</summary>
    /// <param name="text">The text.</param>
    /// <param name="firstParagraph">The index of the first paragraph.</param>
    /// <param name="paragraphCount">The number of paragraphs.</param>
    /// <param name="options">The options, or <see langword="null"/>.</param>
    /// <returns>The fragment of these paragraphs.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is not inside the text (FR-WEB-139).</exception>
    public static string ToHtml(this TextBody text, int firstParagraph, int paragraphCount, TextToHtmlOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(firstParagraph);
        ArgumentOutOfRangeException.ThrowIfNegative(paragraphCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(firstParagraph, text.Paragraphs.Count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(paragraphCount, text.Paragraphs.Count - firstParagraph);
        return Write(text, firstParagraph, paragraphCount, options ?? new TextToHtmlOptions());
    }

    /// <summary>Writes all paragraphs as bytes in the encoding of the options, or as a clipboard fragment (FR-WEB-137, FR-WEB-138).</summary>
    /// <param name="text">The text.</param>
    /// <param name="options">The options, or <see langword="null"/>.</param>
    /// <returns>The encoded fragment.</returns>
    public static byte[] ToHtmlBytes(this TextBody text, TextToHtmlOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        TextToHtmlOptions effective = options ?? new TextToHtmlOptions();
        DiagnosticsReporter reporter = effective.CreateReporter();
        string fragment = Write(text, 0, text.Paragraphs.Count, effective);
        return ClipboardHtmlWriter.Encode(fragment, effective, reporter);
    }

    private static string Write(TextBody text, int first, int count, TextToHtmlOptions options)
    {
        options.Validate();
        return new TextHtmlConverter(text, options).Write(first, count);
    }
}
#pragma warning restore RS0026

/// <summary>The options of <see cref="TextHtml"/>.</summary>
public sealed record TextToHtmlOptions
{
    /// <summary>Gets which declarations are written (FR-WEB-131).</summary>
    public TextInheritanceScope Inheritance { get; init; } = TextInheritanceScope.All;

    /// <summary>Gets a value indicating whether <see cref="TextHtml.ToHtmlBytes"/> writes a clipboard (CF_HTML) document.</summary>
    public bool ClipboardFragmentHeader { get; init; }

    /// <summary>Gets the name of the encoding of <see cref="TextHtml.ToHtmlBytes"/>.</summary>
    public string Encoding { get; init; } = "utf-8";

    /// <summary>Gets what decides where pictures go.</summary>
    public HtmlResourcePolicy? ResourcePolicy { get; init; }

    /// <summary>Gets where linked pictures are written. Without it pictures are data URIs.</summary>
    public IExportOutput? Resources { get; init; }

    /// <summary>Gets a value indicating whether formulas are MathML Core; else they are linear text.</summary>
    public bool MathAsMathML { get; init; } = true;

    /// <summary>Gets what receives diagnostics, such as a dropped link.</summary>
    public IDiagnosticsSink? Diagnostics { get; init; }

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">An option has a value that cannot be used.</exception>
    public void Validate()
    {
        WebOptionsValidation.RequireDefined(Inheritance, nameof(Inheritance));
        WebOptionsValidation.RequireNotNull(Encoding, nameof(Encoding));
        try
        {
            _ = ClipboardHtmlWriter.GetEncoding(Encoding);
        }
        catch (NotSupportedException exception)
        {
            throw new ArgumentException("The runtime has no encoding of this name.", nameof(Encoding), exception);
        }
    }

    internal DiagnosticsReporter CreateReporter()
    {
        return new DiagnosticsReporter(Diagnostics ?? DiagnosticsSinks.Null);
    }
}

/// <summary>Which declarations of a text are written (FR-WEB-131).</summary>
public enum TextInheritanceScope
{
    /// <summary>The effective values, with everything that the text inherits.</summary>
    All = 0,

    /// <summary>Only what the runs, the paragraphs, the list style and the properties of the text declare.</summary>
    TextBody = 1,

    /// <summary>Only what the runs and the paragraphs declare.</summary>
    ParagraphOnly = 2,
}
