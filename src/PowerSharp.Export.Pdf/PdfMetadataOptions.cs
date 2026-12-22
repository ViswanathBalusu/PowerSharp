// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Export.Pdf.Metadata;

namespace PowerSharp.Export.Pdf;

/// <summary>The document information of a PDF export (spec 27 section 3.4).</summary>
/// <remarks>A value that is <see langword="null"/> comes from the presentation; an empty text writes nothing for that entry.</remarks>
public sealed record PdfMetadataOptions
{
    /// <summary>Gets the title, or <see langword="null"/> for the title of the presentation.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the author, or <see langword="null"/> for the author of the presentation.</summary>
    public string? Author { get; init; }

    /// <summary>Gets the subject, or <see langword="null"/> for the subject of the presentation.</summary>
    public string? Subject { get; init; }

    /// <summary>Gets the keywords, or <see langword="null"/> for the keywords of the presentation.</summary>
    public string? Keywords { get; init; }

    /// <summary>Gets the application that made the presentation, or <see langword="null"/> for the one that the presentation names.</summary>
    public string? Creator { get; init; }

    /// <summary>Gets the software that made the PDF, or <see langword="null"/> for PowerSharp and its version.</summary>
    public string? Producer { get; init; }

    /// <summary>Gets when the document was created, or <see langword="null"/> for the date of the presentation. The current time is never used.</summary>
    public DateTimeOffset? Created { get; init; }

    /// <summary>Gets when the document was changed last, or <see langword="null"/> for the date of the presentation. The current time is never used.</summary>
    public DateTimeOffset? Modified { get; init; }

    /// <summary>Gets the language of the document as a BCP 47 tag, or <see langword="null"/> for the language of the text of the presentation.</summary>
    public string? Language { get; init; }

    /// <summary>Gets a value that tells whether the information is also written as XMP. The default is <see langword="true"/>.</summary>
    public bool WriteXmp { get; init; } = true;

    /// <summary>Gets a value that tells whether custom document properties are written. The default is <see langword="false"/>.</summary>
    public bool IncludeCustomProperties { get; init; }

    /// <summary>Gets the identifier of the document, or <see langword="null"/> to derive one from the presentation.</summary>
    public Guid? DocumentId { get; init; }

    internal void Validate()
    {
        if (!string.IsNullOrWhiteSpace(Language) && !LanguageResolver.IsWellFormed(Language.Trim()))
        {
            throw new ArgumentException("The value is not a well-formed BCP 47 language tag.", nameof(Language));
        }
    }
}
