// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Color;

/// <summary>Finds the output intent that says what the CMYK of a document is (ISO 32000-2 section 14.11.5, spec 31 FR-IMP-140).</summary>
internal static class OutputIntent
{
    // More are not looked at; every profile is decoded and parsed.
    private const int MaxIntents = 8;
    private const int CmykComponents = 4;

    /// <summary>Finds the profile.</summary>
    /// <param name="document">The document.</param>
    /// <returns>A space of four components from the first output intent with a usable CMYK profile, or <see langword="null"/>.</returns>
    public static PdfColorSpace? FindCmyk(PdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        PdfObjectStore store = document.Store;
        if (store.Resolve(document.Open.Catalog.Get("OutputIntents"u8)) is not PdfArray intents)
        {
            return null;
        }

        for (int i = 0; i < Math.Min(intents.Count, MaxIntents); i++)
        {
            if (store.Resolve(intents[i]) is PdfDictionary intent && store.Resolve(intent.Get("DestOutputProfile"u8)) is PdfStream profile
                && store.Resolve(profile.Dictionary.Get("N"u8)).AsInteger() is null or CmykComponents
                && IccBasedSpace.FromProfile(document.Streams.Decode(profile).Data.Span, CmykComponents) is { } space)
            {
                return space;
            }
        }

        return null;
    }
}
