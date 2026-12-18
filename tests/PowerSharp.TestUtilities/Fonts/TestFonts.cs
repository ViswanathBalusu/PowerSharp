// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Testing.Fonts;

/// <summary>
/// The font provider of the tests (spec 36 FR-TST-023, chapter 12 section 3.3): an <see cref="IFontProvider"/> that serves only the
/// bundled test font set (<see cref="TestFontFiles"/>) and the fonts that a document under test embeds, and never a font of the
/// machine. Every rendering and layout test uses it, so that the same text is shaped, measured and drawn with the same faces on every
/// host.
/// </summary>
/// <example>
/// <code>
/// IFontProvider fonts = TestFonts.Provider;
/// FontResolution arabic = fonts.Resolve(new FontRequest("Noto Sans Arabic"));
///
/// // A document that embeds fonts: the embedded faces are layered over the bundled set.
/// IFontProvider forDocument = TestFonts.WithDocumentFonts(embeddedFaces);
/// </code>
/// </example>
/// <remarks>
/// <para>
/// The families of the set are <c>Noto Sans</c> (Latin, Greek and Cyrillic), <c>Noto Sans CJK SC</c>, <c>Noto Sans Arabic</c>,
/// <c>Noto Sans Hebrew</c>, <c>Noto Sans Devanagari</c>, <c>Noto Sans Thai</c> and <c>Noto Color Emoji</c>. A family that the set does
/// not have (Calibri, Arial) is not found by the provider, and a cluster that the faces of the set do not cover has no fallback face:
/// nothing is taken from the system fonts. The defaults of the font slots of <see cref="Options"/> name families of the set, so that
/// the resolution of a missing family ends at a face of the set (FR-LYT-066) and not at a family that the set lacks.
/// </para>
/// <para>
/// Reading <see cref="Provider"/> needs the font files: when they are not in the corpus cache the test is marked inconclusive with the
/// command that fetches them (see <see cref="TestFontFiles"/>), and a file with a wrong hash fails the test. The provider is created
/// once per test run and is shared; it is thread-safe and immutable, and it cannot be disposed through the interface that is returned.
/// Nothing here touches the network (FR-TST-005).
/// </para>
/// </remarks>
public static class TestFonts
{
    /// <summary>The family that the options use for the Latin and the complex-script slot.</summary>
    public const string DefaultRegularFamily = "Noto Sans";

    /// <summary>The family that the options use for the East Asian slot.</summary>
    public const string DefaultEastAsianFamily = "Noto Sans CJK SC";

    /// <summary>The family that the options use for the symbol slot.</summary>
    public const string DefaultSymbolFamily = "Noto Sans";

    private static readonly Lock s_gate = new();

    private static FontProvider? s_provider;

    /// <summary>
    /// Gets the shared provider of the bundled test font set: no system fonts, no font of a document, the default fonts of the slots
    /// in the set.
    /// </summary>
    /// <exception cref="AssertInconclusiveException">A font file is not in the corpus cache: fetch the corpus and run the test again.</exception>
    /// <exception cref="AssertFailedException">A cached font file has another size or SHA-256 than the manifest.</exception>
    public static IFontProvider Provider
    {
        get
        {
            lock (s_gate)
            {
                // A failure (inconclusive or failed) is not remembered: the next read tries again.
                return s_provider ??= CreateProvider();
            }
        }
    }

    /// <summary>
    /// Gets the font options of the provider: the bundled files as the only sources, without the system fonts, and the default fonts of
    /// the slots in the set (<see cref="DefaultRegularFamily"/>, <see cref="DefaultEastAsianFamily"/>, <see cref="DefaultSymbolFamily"/>).
    /// Tests pass them to the services that build their own provider, for example a layout engine under test.
    /// </summary>
    /// <exception cref="AssertInconclusiveException">A font file is not in the corpus cache: fetch the corpus and run the test again.</exception>
    /// <exception cref="AssertFailedException">A cached font file has another size or SHA-256 than the manifest.</exception>
    public static FontOptions Options => CreateOptions(TestFontFiles.Default);

    /// <summary>Gets the provider for a document that embeds fonts: the faces are layered over the bundled set (FR-LYT-049).</summary>
    /// <param name="faces">The faces that the document embeds, in the order of its font list.</param>
    /// <returns>
    /// A provider for the document; <see cref="Provider"/> itself when <paramref name="faces"/> is empty. The provider shares the faces
    /// that it opened with <see cref="Provider"/> and needs no disposal.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="faces"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="faces"/> has a <see langword="null"/> element.</exception>
    /// <exception cref="AssertInconclusiveException">A font file of the set is not in the corpus cache.</exception>
    /// <exception cref="AssertFailedException">A cached font file has another size or SHA-256 than the manifest.</exception>
    public static IFontProvider WithDocumentFonts(IReadOnlyList<FontFace> faces)
    {
        ArgumentNullException.ThrowIfNull(faces);
        _ = Provider;
        lock (s_gate)
        {
            return s_provider!.WithDocumentFonts(faces);
        }
    }

    /// <summary>
    /// Creates a provider of its own over the bundled set, for a test that reads the diagnostics of the font index, that disposes the
    /// provider or that must not share its caches.
    /// </summary>
    /// <param name="diagnostics">The sink for the diagnostics of indexing and of the faces that the provider opens; <see langword="null"/> discards them.</param>
    /// <returns>The provider, which the caller disposes.</returns>
    /// <exception cref="AssertInconclusiveException">A font file is not in the corpus cache: fetch the corpus and run the test again.</exception>
    /// <exception cref="AssertFailedException">A cached font file has another size or SHA-256 than the manifest.</exception>
    public static FontProvider CreateProvider(IDiagnosticsSink? diagnostics = null)
    {
        return FontProvider.Create(Options, diagnostics);
    }

    private static FontOptions CreateOptions(TestFontSet set)
    {
        return new FontOptions
        {
            Sources = new FontSources
            {
                // Paths is verified: a missing file marks the test inconclusive, a changed file fails it, so a wrong font is never indexed.
                Files = set.Paths,
                IncludeSystemFonts = false,
                IncludeDocumentFonts = true,
            },
            DefaultRegularFont = DefaultRegularFamily,
            DefaultEastAsianFont = DefaultEastAsianFamily,
            DefaultSymbolFont = DefaultSymbolFamily,
        };
    }
}
