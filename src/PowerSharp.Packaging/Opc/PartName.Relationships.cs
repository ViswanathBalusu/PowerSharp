// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Packaging.Opc;

// The names of relationships parts (ECMA-376-2:2021 clause 9.3.4 and FR-PKG-107): the relationships of the part <folder>/<file> are stored in
// the part <folder>/_rels/<file>.rels, and the relationships of the package in /_rels/.rels.
public readonly partial record struct PartName
{
    // The folder segment, with its separating slash, that holds relationships parts, and the suffix of their file names.
    private const string RelationshipsFolder = "/_rels";

    private const string RelationshipsSuffix = ".rels";

    /// <summary>
    /// The name of the part that holds the relationships of the package itself: <c>/_rels/.rels</c> (FR-PKG-107). It is a relationships part
    /// (<see cref="IsRelationshipsPart"/>) whose source is the package, not a part, so <see cref="GetSourcePartName"/> returns
    /// <see langword="null"/> for it.
    /// </summary>
    public static readonly PartName PackageRelationships = new("/_rels/.rels");

    /// <summary>
    /// Gets a value indicating whether the name is the name of a relationships part: its last segment ends with <c>.rels</c> (ASCII letters in
    /// any case), the segment before it is <c>_rels</c>, and either the text before <c>.rels</c> is not empty and does not end with a dot, or
    /// the name is <c>/_rels/.rels</c>. A part under a <c>_rels</c> folder that does not fit (<c>/_rels/a.xml</c>, <c>/a/_rels/.rels</c>,
    /// <c>/_rels/sub/a.rels</c>) is an ordinary part (FR-PKG-107). The check does not allocate.
    /// </summary>
    public bool IsRelationshipsPart => TryLocateRelationshipsPart(out _, out _, out _);

    /// <summary>
    /// Gets the name of the part that holds the relationships of this part: <c>&lt;folder&gt;/_rels/&lt;file&gt;.rels</c>, so
    /// <c>/ppt/slides/slide1.xml</c> gives <c>/ppt/slides/_rels/slide1.xml.rels</c> (FR-PKG-107). The formula applies to every part,
    /// including a relationships part (its relationships part is then <c>/a/_rels/_rels/b.xml.rels.rels</c>; callers that follow the standard
    /// ignore such a part, PS0635).
    /// </summary>
    /// <returns>The relationships part name.</returns>
    /// <exception cref="InvalidOperationException">The value is <c>default</c>, or the result would be longer than 1,024 characters (use <see cref="TryGetRelationshipsPartName(out PartName)"/> to test).</exception>
    public PartName GetRelationshipsPartName()
    {
        if (TryGetRelationshipsPartName(out PartName name))
        {
            return name;
        }

        throw new InvalidOperationException(_value is null
            ? "The default value is not a part name and has no relationships part."
            : "The relationships part name would be longer than 1,024 characters.");
    }

    /// <summary>
    /// Computes the name of the part that holds the relationships of this part (<see cref="GetRelationshipsPartName"/>) without throwing:
    /// a name close to the limit of 1,024 characters (FR-PKG-110) has no valid relationships part name, because the folder and the suffix add
    /// 11 characters.
    /// </summary>
    /// <param name="name">The relationships part name, or <c>default</c> when there is none.</param>
    /// <returns><see langword="true"/> when the name was computed; <see langword="false"/> for <c>default</c> and for a name that is too long to extend.</returns>
    public bool TryGetRelationshipsPartName(out PartName name)
    {
        string value = Value;
        int total = value.Length + RelationshipsFolder.Length + RelationshipsSuffix.Length;
        if (value.Length == 0 || total > MaxLength)
        {
            name = default;
            return false;
        }

        // The slash that starts the last segment; the value starts with a slash, so there is one.
        int fileSlash = value.LastIndexOf('/');
        name = new PartName(string.Create(total, (Text: value, FileSlash: fileSlash), static (span, state) =>
        {
            state.Text.AsSpan(0, state.FileSlash).CopyTo(span);
            RelationshipsFolder.CopyTo(span[state.FileSlash..]);
            state.Text.AsSpan(state.FileSlash).CopyTo(span[(state.FileSlash + RelationshipsFolder.Length)..]);
            RelationshipsSuffix.CopyTo(span[^RelationshipsSuffix.Length..]);
        }));
        return true;
    }

    /// <summary>
    /// Gets the name of the part that a relationships part belongs to: <c>/ppt/slides/_rels/slide1.xml.rels</c> gives
    /// <c>/ppt/slides/slide1.xml</c> (FR-PKG-107). The case of the letters is kept as written. The source of <c>/_rels/.rels</c> is the
    /// package, which is not a part.
    /// </summary>
    /// <returns>The source part name, or <see langword="null"/> when the name is not a relationships part (<see cref="IsRelationshipsPart"/> is <see langword="false"/>) or is the relationships part of the package.</returns>
    public PartName? GetSourcePartName()
    {
        if (!TryLocateRelationshipsPart(out int folderLength, out int fileStart, out int fileLength) || fileLength == 0)
        {
            return null;
        }

        // The source file name is part of a valid segment that does not end with a dot, and the folder is part of a valid name, so the result
        // is a valid name in canonical form.
        return new PartName(string.Create(folderLength + 1 + fileLength, (Text: Value, FolderLength: folderLength, FileStart: fileStart, FileLength: fileLength), static (span, state) =>
        {
            state.Text.AsSpan(0, state.FolderLength).CopyTo(span);
            span[state.FolderLength] = '/';
            state.Text.AsSpan(state.FileStart, state.FileLength).CopyTo(span[(state.FolderLength + 1)..]);
        }));
    }

    // Finds the parts of a relationships part name. `folderLength` is the length of the folder of the source part (0 for the root, without the
    // trailing slash), `fileStart` the index of the file name of the relationships part, and `fileLength` the length of its text before ".rels",
    // which is the file name of the source part and is 0 for the package relationships part.
    private bool TryLocateRelationshipsPart(out int folderLength, out int fileStart, out int fileLength)
    {
        folderLength = 0;
        fileStart = 0;
        fileLength = 0;
        ReadOnlySpan<char> value = Value;

        // Zero for default; one for a name in the root folder, which has no folder segment before the file.
        int start = value.LastIndexOf('/') + 1;
        if (start < 2)
        {
            return false;
        }

        ReadOnlySpan<char> file = value[start..];
        if (file.Length < RelationshipsSuffix.Length || !file[^RelationshipsSuffix.Length..].Equals(RelationshipsSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // The text before the slash of the file name ends with the segment that has to be "_rels"; the canonical form is ASCII only.
        ReadOnlySpan<char> folder = value[..(start - 1)];
        int segmentSlash = folder.LastIndexOf('/');
        if (!folder[(segmentSlash + 1)..].Equals(RelationshipsFolder.AsSpan(1), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        int length = file.Length - RelationshipsSuffix.Length;
        if (length == 0)
        {
            // ".rels" alone is the file name of the package relationships part, and only in the root "_rels" folder.
            if (segmentSlash != 0)
            {
                return false;
            }
        }
        else if (file[length - 1] == '.')
        {
            // The source file name would end with a dot, which no part name does.
            return false;
        }

        folderLength = segmentSlash;
        fileStart = start;
        fileLength = length;
        return true;
    }
}
