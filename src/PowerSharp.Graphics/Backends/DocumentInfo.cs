// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// What a backend is told about a document before its first page (<see cref="IDisplayListBackend.BeginDocument"/>, T03.08.01): the
/// metadata it may write, a hint for sizing, and whether it should build a structure tree.
/// </summary>
/// <remarks>
/// The value is immutable and compares by value; strings compare ordinally. <see cref="Default"/> carries no metadata, no page-count
/// hint and no wish for a structure tree.
/// </remarks>
public sealed record DocumentInfo
{
    /// <summary>Creates the description of a document.</summary>
    /// <param name="title">The document title, or <see langword="null"/> when there is none.</param>
    /// <param name="author">The document author, or <see langword="null"/> when there is none.</param>
    /// <param name="language">The BCP 47 language tag of the document, or <see langword="null"/> when it is unknown.</param>
    /// <param name="pageCountHint">The number of pages the caller expects to render, or <see langword="null"/> when it does not know; the hint only sizes buffers and tables.</param>
    /// <param name="structureTreeWanted">Whether the backend should build a logical structure tree from the structure tags (PDF/UA, tagged HTML).</param>
    /// <exception cref="ArgumentException"><paramref name="language"/> is not a well-formed BCP 47 tag.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageCountHint"/> is negative.</exception>
    public DocumentInfo(string? title = null, string? author = null, string? language = null, int? pageCountHint = null, bool structureTreeWanted = false)
    {
        if (language is not null && !LanguageTag.IsWellFormed(language))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"'{language}' is not a well-formed BCP 47 language tag; pass null when the language is unknown."),
                nameof(language));
        }

        if (pageCountHint is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pageCountHint), pageCountHint, "The page-count hint must not be negative; pass null when it is unknown.");
        }

        Title = title;
        Author = author;
        Language = language;
        PageCountHint = pageCountHint;
        StructureTreeWanted = structureTreeWanted;
    }

    /// <summary>Gets a description without metadata, without a page-count hint and without a structure tree.</summary>
    public static DocumentInfo Default { get; } = new DocumentInfo();

    /// <summary>Gets the document title, or <see langword="null"/> when there is none.</summary>
    public string? Title { get; }

    /// <summary>Gets the document author, or <see langword="null"/> when there is none.</summary>
    public string? Author { get; }

    /// <summary>Gets the BCP 47 language tag of the document as given, or <see langword="null"/> when it is unknown.</summary>
    public string? Language { get; }

    /// <summary>Gets the number of pages the caller expects to render, or <see langword="null"/> when it does not know.</summary>
    public int? PageCountHint { get; }

    /// <summary>Gets a value that tells whether the backend should build a logical structure tree from the structure tags.</summary>
    public bool StructureTreeWanted { get; }

    /// <summary>Tells whether two descriptions have the same title, author, language, page-count hint and structure-tree wish.</summary>
    /// <param name="other">The description to compare with.</param>
    /// <returns><see langword="true"/> when every field is equal; strings compare ordinally.</returns>
    public bool Equals(DocumentInfo? other)
    {
        return other is not null
            && (ReferenceEquals(this, other)
                || (string.Equals(Title, other.Title, StringComparison.Ordinal)
                    && string.Equals(Author, other.Author, StringComparison.Ordinal)
                    && string.Equals(Language, other.Language, StringComparison.Ordinal)
                    && PageCountHint == other.PageCountHint
                    && StructureTreeWanted == other.StructureTreeWanted));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(
            Title is null ? 0 : StringComparer.Ordinal.GetHashCode(Title),
            Author is null ? 0 : StringComparer.Ordinal.GetHashCode(Author),
            Language is null ? 0 : StringComparer.Ordinal.GetHashCode(Language),
            PageCountHint,
            StructureTreeWanted);
    }

    /// <summary>Formats the description with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>DocumentInfo "Q3 review" by "A. Author" lang=en-US pages=12 structure</c>; absent fields are left out.</returns>
    public override string ToString()
    {
        string title = Title is null ? string.Empty : " \"" + Title + "\"";
        string author = Author is null ? string.Empty : " by \"" + Author + "\"";
        string language = Language is null ? string.Empty : " lang=" + Language;
        string pages = PageCountHint is { } count ? string.Create(CultureInfo.InvariantCulture, $" pages={count}") : string.Empty;
        string structure = StructureTreeWanted ? " structure" : string.Empty;
        return "DocumentInfo" + title + author + language + pages + structure;
    }
}
