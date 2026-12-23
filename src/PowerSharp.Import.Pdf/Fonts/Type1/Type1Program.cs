// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Pdf.Fonts.Type1;

/// <summary>What the PDF import needs of a Type 1 font program (T31.11.05, FR-IMP-187). The charstrings stay encrypted until they are run.</summary>
internal sealed class Type1Program
{
    /// <summary>Gets <c>/FontName</c>, or <see langword="null"/>.</summary>
    public string? FontName { get; init; }

    /// <summary>Gets <c>/FontMatrix</c>, which maps character space to an em of 1; the default is a thousandth.</summary>
    public required IReadOnlyList<double> FontMatrix { get; init; }

    /// <summary>Gets the built-in encoding.</summary>
    public required SimpleEncoding Encoding { get; init; }

    /// <summary>Gets <c>/lenIV</c>: the number of random bytes before each charstring; negative when they are not encrypted.</summary>
    public int RandomBytes { get; init; }

    /// <summary>Gets the weights of the master designs of a multiple master instance; empty for other fonts.</summary>
    public IReadOnlyList<double> WeightVector { get; init; } = [];

    /// <summary>Gets the glyph names in the order of the file, without repetitions.</summary>
    public required IReadOnlyList<string> GlyphNames { get; init; }

    /// <summary>Gets the encrypted charstrings by glyph name.</summary>
    public required IReadOnlyDictionary<string, ReadOnlyMemory<byte>> Charstrings { get; init; }

    /// <summary>Gets the encrypted subroutines by number.</summary>
    public required IReadOnlyDictionary<int, ReadOnlyMemory<byte>> Subroutines { get; init; }

    /// <summary>Gets a value that tells whether the program ends early or has entries that cannot be read.</summary>
    public bool IsDamaged { get; init; }
}
