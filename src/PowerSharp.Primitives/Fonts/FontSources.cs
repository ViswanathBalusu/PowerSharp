// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Primitives.Fonts;

/// <summary>
/// Where a font provider finds fonts: folders, files, fonts held in memory, the system fonts and the fonts embedded in a document
/// (spec 12 section 3.3, FR-LYT-040). The record is plain data: it parses nothing and touches no file, so
/// <c>LoadOptions.Fonts</c> needs no reference to <c>PowerSharp.Text</c> (IR-LYT-005).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable and validated on construction: every property checks its value when it is set, including in a
/// <c>with</c> expression, and the list properties hold immutable copies of the lists that were assigned. Two records are equal
/// when their settings are equal, comparing the lists element by element and the memory fonts by their bytes.
/// </para>
/// <para>
/// Whether a folder or file exists is not checked here; discovery skips what it cannot read and reports it (spec 12 section 6.2).
/// The bytes of <see cref="MemoryFonts"/> are not copied, so a caller must not change them while the record is in use.
/// </para>
/// </remarks>
public sealed record FontSources
{
    /// <summary>
    /// Gets the folders that are scanned recursively for <c>.ttf</c>, <c>.otf</c>, <c>.ttc</c>, <c>.otc</c>, <c>.woff</c> and
    /// <c>.woff2</c> files, in order. The default is empty. Entries must not be empty or white space.
    /// </summary>
    public IReadOnlyList<string> Folders
    {
        get;
        init => field = FontValidation.CopyPaths(value, nameof(Folders));
    } = FontValidation.EmptyStrings;

    /// <summary>
    /// Gets the individual font files, in order. The default is empty. Entries must not be empty or white space.
    /// </summary>
    public IReadOnlyList<string> Files
    {
        get;
        init => field = FontValidation.CopyPaths(value, nameof(Files));
    } = FontValidation.EmptyStrings;

    /// <summary>
    /// Gets fonts that the caller holds in memory (sfnt, collections, WOFF, WOFF2 or EOT data), in order. The default is empty.
    /// An entry must not be empty. The bytes are not copied and must not change while the record is in use.
    /// </summary>
    public IReadOnlyList<ReadOnlyMemory<byte>> MemoryFonts
    {
        get;
        init => field = FontValidation.CopyMemoryFonts(value, nameof(MemoryFonts));
    } = FontValidation.EmptyMemoryFonts;

    /// <summary>
    /// Gets a value that tells whether the fonts of the operating system are indexed. The default is <see langword="true"/>;
    /// <see langword="false"/> with explicit sources is the configuration for reproducible output on every platform (FR-LYT-051).
    /// </summary>
    public bool IncludeSystemFonts { get; init; } = true;

    /// <summary>
    /// Gets a value that tells whether the fonts embedded in the presentation (<c>p:embeddedFontLst</c>) are used. The default is
    /// <see langword="true"/>.
    /// </summary>
    public bool IncludeDocumentFonts { get; init; } = true;

    /// <summary>
    /// Gets a value that tells which font wins when an installed font and a document font have the same family (FR-LYT-049):
    /// <see langword="true"/> prefers the installed font, <see langword="false"/> (the default) the document font.
    /// </summary>
    public bool PreferInstalledOverDocument { get; init; }

    /// <summary>
    /// Gets the directory in which the font index is persisted between runs (FR-LYT-045), or <see langword="null"/> (the default)
    /// to keep the index in memory only. When set it must not be empty or white space. The cache never changes resolution results.
    /// </summary>
    /// <remarks>
    /// The directory is created when it is missing and gets one file for each set of sources. A font file is parsed again when its size, the time of its last write or its first
    /// 64 KiB changed. A damaged index, or one that another version of the library wrote, is ignored and written anew, and a directory that cannot be used leaves the index in memory.
    /// </remarks>
    public string? IndexCacheDirectory
    {
        get;
        init => field = value is null ? null : FontValidation.RequirePath(value, nameof(IndexCacheDirectory));
    }

    /// <inheritdoc/>
    public bool Equals(FontSources? other)
    {
        return other is not null
            && IncludeSystemFonts == other.IncludeSystemFonts
            && IncludeDocumentFonts == other.IncludeDocumentFonts
            && PreferInstalledOverDocument == other.PreferInstalledOverDocument
            && string.Equals(IndexCacheDirectory, other.IndexCacheDirectory, StringComparison.Ordinal)
            && FontValidation.ListEquals(Folders, other.Folders)
            && FontValidation.ListEquals(Files, other.Files)
            && FontValidation.MemoryFontsEqual(MemoryFonts, other.MemoryFonts);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        HashCode hash = default;
        hash.Add(IncludeSystemFonts);
        hash.Add(IncludeDocumentFonts);
        hash.Add(PreferInstalledOverDocument);
        hash.Add(IndexCacheDirectory, StringComparer.Ordinal);
        FontValidation.AddList(ref hash, Folders);
        FontValidation.AddList(ref hash, Files);
        FontValidation.AddMemoryFonts(ref hash, MemoryFonts);
        return hash.ToHashCode();
    }
}
