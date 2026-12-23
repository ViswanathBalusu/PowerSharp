// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;

namespace PowerSharp.Import.Pdf.Conversion.Text;

/// <summary>
/// Finds the language of text (ISO 32000-2 section 14.9.2, spec 31 FR-IMP-107, T31.21.03). The nearest statement counts: that of a marked-content sequence, then those of
/// the structure element that the sequence belongs to and the elements around it, then those of sequences around the content of the element, then that of the document.
/// </summary>
/// <param name="language">The language of the document, or <see langword="null"/>.</param>
/// <param name="structure">The structure, or <see langword="null"/>.</param>
internal sealed class LanguageTags(string? language, StructureTree? structure)
{
    private readonly string? _document = LanguageTag.Check(language);

    /// <summary>Finds the language of a mark.</summary>
    /// <param name="scope">The marked-content sequence of the mark, or <see langword="null"/>.</param>
    /// <returns>A valid language tag, or <see langword="null"/> when the language is not known.</returns>
    public string? Find(MarkedContentScope? scope)
    {
        string? found = scope?.InnerLanguage ?? structure?.Find(scope)?.Language ?? scope?.Language ?? _document;
        return found == LanguageTag.Unknown ? null : found;
    }
}
