// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Reflection;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Export.Web.Html;

/// <summary>
/// The start of every HTML page of the web exporters (spec 30 FR-WEB-008, FR-WEB-010, FR-WEB-002): the document type, the page language, the character
/// set, the viewport and the generator, and the choice of the page language and of the <c>lang</c> of the elements whose language differs.
/// </summary>
/// <remarks>
/// <para>
/// <b>The header.</b> <see cref="Write"/> writes, each on its own line, <c>&lt;!DOCTYPE html&gt;</c>, <c>&lt;html lang="..."&gt;</c>, <c>&lt;head&gt;</c>,
/// <c>&lt;meta charset="utf-8"&gt;</c>, <c>&lt;meta name="viewport" content="width=device-width, initial-scale=1"&gt;</c> and
/// <c>&lt;meta name="generator" content="PowerSharp &lt;version&gt;"&gt;</c>, and leaves <c>html</c> and <c>head</c> open for the title, the
/// stylesheets and the rest of the page (spec 30 section 6.1). The charset comes first in <c>head</c>, as HTML requires of it (within the first 1024
/// bytes). The meta elements are written with <c>name</c> before <c>content</c>, as FR-WEB-008 spells them, and not in the writer's general order of
/// attributes. The text is UTF-8 without a byte order mark when the writer writes to a stream, and it never holds a date, a time or anything that
/// depends on the culture, so the same inputs give the same bytes.
/// </para>
/// <para>
/// <b>The content security policy is not in the page.</b> The hashes of the inline blocks are known only after the page is written, and pages are written in
/// one pass (spec 30 section 6.1); the policy string goes into the export result, for the server to send as a header (IR-WEB-005).
/// </para>
/// <para>
/// <b>The language.</b> <see cref="ResolveLanguage"/> takes the <c>Language</c> option, else the default language of the deck, and else <c>en</c>
/// (a language is always written, because assistive technology and the validators need one; the choice is a default of the exporter and not of the
/// deck). A tag that is not well-formed BCP 47 (RFC 5646) is not used. <see cref="ElementLanguage"/> gives the <c>lang</c> of an element: the language
/// of its content when that differs from the page language (without regard to case), else nothing.
/// </para>
/// </remarks>
internal static class HtmlDocumentHeader
{
    /// <summary>The language of a page when neither the options nor the deck have a well-formed one.</summary>
    public const string FallbackLanguage = "en";

    /// <summary>The content of the viewport meta element (FR-WEB-008).</summary>
    public const string ViewportContent = "width=device-width, initial-scale=1";

    private const string Product = "PowerSharp";

    private static readonly Lazy<string> s_version = new(ReadVersion);

    /// <summary>Gets the version of this library as it goes into the generator meta element: the informational version without the build metadata after <c>+</c>, or <c>0.0.0</c> when there is none.</summary>
    public static string ProductVersion => s_version.Value;

    /// <summary>Makes the content of the generator meta element: <c>PowerSharp</c>, a space and the version.</summary>
    /// <param name="version">The version, or <see langword="null"/> or empty for <see cref="ProductVersion"/>.</param>
    /// <returns>The content text.</returns>
    public static string GeneratorContent(string? version = null)
    {
        return Product + " " + (string.IsNullOrEmpty(version) ? ProductVersion : version);
    }

    /// <summary>Chooses the language of a page (FR-WEB-010): the option, else the default language of the deck, else <see cref="FallbackLanguage"/>.</summary>
    /// <param name="optionLanguage">The <c>Language</c> option; <see langword="null"/> or empty for the language of the deck.</param>
    /// <param name="deckLanguage">The default language of the deck, or <see langword="null"/>.</param>
    /// <returns>A well-formed BCP 47 language tag.</returns>
    public static string ResolveLanguage(string? optionLanguage, string? deckLanguage)
    {
        if (!string.IsNullOrEmpty(optionLanguage) && LanguageTag.IsWellFormed(optionLanguage))
        {
            return optionLanguage;
        }

        if (!string.IsNullOrEmpty(deckLanguage) && LanguageTag.IsWellFormed(deckLanguage))
        {
            return deckLanguage;
        }

        return FallbackLanguage;
    }

    /// <summary>Gives the <c>lang</c> attribute of an element whose content has a language of its own (FR-WEB-010).</summary>
    /// <param name="contentLanguage">The language of the content, or <see langword="null"/> when it is that of the page.</param>
    /// <param name="pageLanguage">The language of the page.</param>
    /// <returns>The tag to write, or <see langword="null"/> when the element inherits the page language: the content has no well-formed language, or it is the page language (compared without regard to case).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pageLanguage"/> is <see langword="null"/>.</exception>
    public static string? ElementLanguage(string? contentLanguage, string pageLanguage)
    {
        ArgumentNullException.ThrowIfNull(pageLanguage);
        if (string.IsNullOrEmpty(contentLanguage) || !LanguageTag.IsWellFormed(contentLanguage))
        {
            return null;
        }

        return string.Equals(contentLanguage, pageLanguage, StringComparison.OrdinalIgnoreCase) ? null : contentLanguage;
    }

    /// <summary>
    /// Writes the document type, <c>html</c> with its <c>lang</c>, <c>head</c> and the three meta elements, and leaves <c>html</c> and <c>head</c> open.
    /// </summary>
    /// <param name="writer">The writer; nothing may have been written to it.</param>
    /// <param name="language">The language of the page, a well-formed BCP 47 tag (see <see cref="ResolveLanguage"/>).</param>
    /// <param name="version">The version for the generator meta element, or <see langword="null"/> for <see cref="ProductVersion"/>.</param>
    /// <returns>The writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="language"/> is not a well-formed BCP 47 language tag.</exception>
    /// <exception cref="InvalidOperationException">An element is already open on the writer.</exception>
    public static HtmlWriter Write(HtmlWriter writer, string language, string? version = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (!LanguageTag.IsWellFormed(language))
        {
            throw new ArgumentException("The page language is not a well-formed BCP 47 language tag.", nameof(language));
        }

        if (writer.OpenElementCount != 0)
        {
            throw new InvalidOperationException("The page header can only be written at the start of a page.");
        }

        _ = writer.WriteDoctype();
        _ = writer.StartElement("html").Attribute("lang", language).NewLine();
        _ = writer.StartElement("head").NewLine();
        _ = writer.Raw("<meta charset=\"utf-8\">\n");
        _ = writer.Raw("<meta name=\"viewport\" content=\"" + HtmlEscaper.EscapeAttribute(ViewportContent) + "\">\n");
        _ = writer.Raw("<meta name=\"generator\" content=\"" + HtmlEscaper.EscapeAttribute(GeneratorContent(version)) + "\">\n");
        return writer;
    }

    private static string ReadVersion()
    {
        string? version = typeof(HtmlDocumentHeader).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrEmpty(version))
        {
            return "0.0.0";
        }

        int metadata = version.IndexOf('+', StringComparison.Ordinal);
        string withoutMetadata = metadata >= 0 ? version[..metadata] : version;
        return withoutMetadata.Length == 0 ? "0.0.0" : withoutMetadata;
    }
}
