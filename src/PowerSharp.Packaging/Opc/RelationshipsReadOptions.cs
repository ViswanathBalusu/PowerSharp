// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Packaging.Opc;

/// <summary>What <see cref="RelationshipsReader"/> knows about the package around a relationships part, so that it can check what it reads.</summary>
public sealed class RelationshipsReadOptions
{
    /// <summary>
    /// Gets the check that tells whether a part exists in the package. When it is set, an internal relationship whose target resolves to a part
    /// that does not exist is kept and reported with PS0633 (FR-PKG-154); when it is <see langword="null"/>, existence is not checked. The
    /// function is called once per internal relationship that resolves, and must not throw.
    /// </summary>
    public Func<PartName, bool>? PartExists { get; init; }

    /// <summary>
    /// Gets the relationship types that the format knows, spelled as the format spells them (FR-PKG-156). Types are compared case-sensitively;
    /// with <see cref="Lenient"/>, a type that matches one of these only when the case is ignored is accepted as that type. The default is
    /// <see langword="null"/>: no type is known and none is changed.
    /// </summary>
    public IReadOnlyCollection<string>? KnownTypes { get; init; }

    /// <summary>
    /// Gets a value indicating whether a type that matches a known type only case-insensitively is accepted: the relationship then carries the
    /// known type's spelling, so that consumers that compare case-sensitively find it, and PS0634 is reported. The default is
    /// <see langword="true"/>. When it is <see langword="false"/> the type is kept as written and nothing is reported.
    /// </summary>
    public bool Lenient { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether a Strict relationship type of the Office document vocabulary is read as its Transitional counterpart
    /// (FR-PKG-302): <see cref="Relationship.Type"/> then holds the Transitional type and <see cref="Relationship.OriginalType"/> the one that was
    /// written. The default is <see langword="false"/>: every type is kept as written, so that a relationships part that is read and written again
    /// keeps its text. Normalization comes before the known-type check, so <see cref="KnownTypes"/> holds Transitional spellings when it is set.
    /// </summary>
    public bool NormalizeStrictTypes { get; init; }

    /// <summary>
    /// Gets the number of bytes of the relationships part when the caller knows it (the uncompressed size of its ZIP entry), or <see langword="null"/>.
    /// The reader sizes its buffers to a part that is shorter than 4,096 bytes, which nearly every relationships part is; the value changes nothing
    /// that is read or reported. The default is <see langword="null"/>.
    /// </summary>
    public long? ContentLength { get; init; }
}
