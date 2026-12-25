// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Conformance.Determinism;

/// <summary>
/// The fonts of the subjects that lay out text: the bundled test font set when it is in the corpus cache, otherwise a font that is built here. The runners of GitHub have no corpus, and without a
/// font of its own the hashes of every export were left out of the comparison of the RIDs. Fonts of the machine are never used.
/// </summary>
internal static class DeterminismFonts
{
    private const string BuiltFamily = "Determinism Sans";

    private static readonly Lazy<FontOptions> s_built = new(static () => new FontOptions
    {
        Sources = new FontSources { MemoryFonts = [Build()], IncludeSystemFonts = false },
        DefaultRegularFont = BuiltFamily,
        DefaultEastAsianFont = BuiltFamily,
        DefaultSymbolFont = BuiltFamily,
    });

    /// <summary>Gets the name of the fonts, which the list of hashes has as well: two lists of different fonts cannot be compared.</summary>
    internal static string Name => TestFontFiles.IsFetched ? "bundled" : "built";

    internal static FontOptions Options => TestFontFiles.IsFetched ? TestFonts.Options : Built;

    internal static FontOptions Built => s_built.Value;

    // Squares of nine sizes for the letters of the scripts of the decks. The curves come from the shapes of the decks.
    private static byte[] Build()
    {
        (int First, int Last)[] ranges = [(0x20, 0x7E), (0xA0, 0x17F), (0x400, 0x45F), (0x5D0, 0x5EA), (0x60C, 0x652), (0x2010, 0x2026), (0x3040, 0x30FF), (0x4E00, 0x9FFF)];
        var writer = new TrueTypeFontWriter { Family = BuiltFamily, GlyphNames = [".notdef", .. Enumerable.Range(1, 9).Select(static glyph => "square" + glyph.ToString(CultureInfo.InvariantCulture))] };
        (int, int)[] map = [.. ranges.SelectMany(static range => Enumerable.Range(range.First, range.Last - range.First + 1)).Select(static code => (code, 1 + (code % 9)))];
        return writer.Map(3, 10, map).Write();
    }
}
