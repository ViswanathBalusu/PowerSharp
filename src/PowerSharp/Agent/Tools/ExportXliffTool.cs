// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Localization;
using PowerSharp.Primitives.Values;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Tools;

/// <summary>What <see cref="ExportXliffTool"/> answers: an XLIFF document, or the error of the request.</summary>
public sealed class ExportXliffResult
{
    internal ExportXliffResult(string? xliff, string? errorCode, string? jsonPointer, string? errorMessage)
    {
        Xliff = xliff;
        ErrorCode = errorCode;
        JsonPointer = jsonPointer;
        ErrorMessage = errorMessage;
    }

    /// <summary>Gets the XLIFF 2.1 document, or <see langword="null"/> when the request is invalid.</summary>
    public string? Xliff { get; }

    /// <summary>Gets <c>PSA3805</c> when the request is invalid, else <see langword="null"/>.</summary>
    public string? ErrorCode { get; }

    /// <summary>Gets the JSON Pointer of the first error in the request, such as <c>/language</c>.</summary>
    public string? JsonPointer { get; }

    /// <summary>Gets what is wrong with the request.</summary>
    public string? ErrorMessage { get; }
}

/// <summary>
/// The read-only, idempotent tool <c>exportXliff</c> (spec 40 section 12, FR-ENH-140, FR-ENH-905): writes the text of a deck as an XLIFF 2.1 document that a translator
/// or a model fills with targets and <c>importXliff</c> reads back. A host resolves deck handles to presentations.
/// </summary>
public static class ExportXliffTool
{
    /// <summary>Exports a deck.</summary>
    /// <param name="presentation">The deck, which is not changed.</param>
    /// <param name="language">The BCP 47 tag of the language to translate to, such as <c>de-DE</c>, or <see langword="null"/> to leave it out.</param>
    /// <param name="granularity"><c>paragraph</c> (the default) or <c>shape</c>: what one unit holds.</param>
    /// <returns>The document, or the error of the request.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The deck has more units than the limit, or its inline codes nest too deep (PS0511).</exception>
    public static ExportXliffResult Run(Presentation presentation, string? language = null, string? granularity = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (language is not null && !LanguageTag.IsWellFormed(language))
        {
            return Error("/language", "'" + MessageText.Sanitize(language) + "' is not a well-formed BCP 47 language tag, such as de-DE.");
        }

        if (granularity is not (null or "paragraph" or "shape"))
        {
            return Error("/granularity", "'" + MessageText.Sanitize(granularity) + "' is not a granularity. The granularities are paragraph, shape.");
        }

        using var stream = new MemoryStream();
        presentation.ExportXliff(stream, new XliffOptions
        {
            TargetLanguage = language,
            Granularity = granularity == "shape" ? XliffGranularity.Shape : XliffGranularity.Paragraph,
        });
        return new ExportXliffResult(Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length), null, null, null);
    }

    private static ExportXliffResult Error(string pointer, string message)
    {
        return new ExportXliffResult(null, PsaCodes.SchemaViolation, pointer, PsaCodes.Format(PsaCodes.SchemaViolation, message));
    }
}
