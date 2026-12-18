// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Testing.Tests.Fonts;

/// <summary>
/// Tests of the provider of the bundled test font set (T36.28.03, FR-TST-023): it is an <see cref="IFontProvider"/> that serves the
/// families of the set and the fonts that a document embeds, and no font of the machine. The expected families and scripts come from
/// the description of the set (<c>corpus/fonts/test-font-set.json</c>), not from the provider. The tests need the font files of the
/// corpus cache and are inconclusive, with the fetch command, when they are missing. The test machines have system fonts, so a family
/// such as Arial that resolves nowhere proves that they are not read.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-023")]
public sealed class TestFontsTests
{
    // Code points that no font of the set maps, and that a system font covers on every host that has fonts: Tamil A, Ethiopic HA.
    private static readonly int[] s_codePointsOutsideTheSet = [0x0B85, 0x1200];

    private static string[] SetFamilies => [.. TestFontFiles.Fonts.Select(static f => f.Family).Order(StringComparer.Ordinal)];

    // ---- Lookup by family ----

    [TestMethod]
    public void Provider_IsAnIFontProvider_AndTheSameInstanceEveryTime()
    {
        IFontProvider provider = TestFonts.Provider;

        Assert.IsInstanceOfType<FontProvider>(provider);
        Assert.AreSame(provider, TestFonts.Provider);
    }

    [TestMethod]
    public void Provider_ListsTheFamiliesOfTheSet_AndNothingElse()
    {
        IReadOnlyList<FontFamilyInfo> families = TestFonts.Provider.GetFamilies();

        CollectionAssert.AreEqual(SetFamilies, families.Select(static f => f.Name).ToArray());
        foreach (FontFamilyInfo family in families)
        {
            Assert.AreEqual(1, family.FaceCount, family.Name);
        }
    }

    [TestMethod]
    public void Resolve_EveryFamilyOfTheSet_GivesItsFace()
    {
        IFontProvider provider = TestFonts.Provider;

        foreach (TestFontFile font in TestFontFiles.Fonts)
        {
            FontResolution resolution = provider.Resolve(new FontRequest(font.Family));

            Assert.IsTrue(resolution.IsResolved, font.Family);
            Assert.AreEqual(font.Family, resolution.Face!.FamilyName, font.Family);
            Assert.AreEqual(font.Style, resolution.Face.SubfamilyName, font.Family);
            Assert.IsFalse(resolution.SyntheticBold, font.Family);
            Assert.IsFalse(resolution.SyntheticItalic, font.Family);
        }
    }

    [TestMethod]
    public void Resolve_IgnoresTheCaseOfTheFamily_AndFollowsTheStyleRequest()
    {
        FontResolution lower = TestFonts.Provider.Resolve(new FontRequest("noto sans thai"));
        FontResolution bold = TestFonts.Provider.Resolve(new FontRequest("Noto Sans Thai", Bold: true, Italic: true));

        Assert.AreEqual("Noto Sans Thai", lower.Face!.FamilyName);
        Assert.AreEqual("Noto Sans Thai", bold.Face!.FamilyName);
        Assert.IsTrue(bold.SyntheticBold);
        Assert.IsTrue(bold.SyntheticItalic);
    }

    [TestMethod]
    public void Resolve_FacesAreOpenedOnce_AndSharedByEveryCaller()
    {
        FontFace first = TestFonts.Provider.Resolve(new FontRequest("Noto Sans")).Face!;
        FontFace second = TestFonts.Provider.Resolve(new FontRequest("Noto Sans")).Face!;

        Assert.AreSame(first, second);
    }

    // ---- A missing family falls back within the set only ----

    [TestMethod]
    public void Resolve_FamilyOfTheMachineButNotOfTheSet_IsNotFound()
    {
        foreach (string family in new[] { "Arial", "Calibri", "Segoe UI", "Times New Roman", "Helvetica", "DejaVu Sans", "Menlo" })
        {
            FontResolution resolution = TestFonts.Provider.Resolve(new FontRequest(family));

            Assert.IsFalse(resolution.IsResolved, family);
            Assert.IsNull(resolution.Face, family);
        }
    }

    [TestMethod]
    public void FindFallback_ClusterOfEveryScript_GivesAFaceOfTheFontThatDeclaresTheScript()
    {
        foreach (TestFontScript script in TestFontFiles.Scripts)
        {
            string[] declaring = [.. TestFontFiles.ForScript(script.Name).Select(static f => f.Family)];
            Assert.IsNotEmpty(declaring, script.Name);
            foreach (int codePoint in script.CodePoints)
            {
                FontFace? face = TestFonts.Provider.FindFallback(new FallbackRequest(char.ConvertFromUtf32(codePoint)));

                Assert.IsNotNull(face, script.Name + " U+" + codePoint.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
                Assert.Contains(face.FamilyName, declaring, script.Name + " U+" + codePoint.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
            }
        }
    }

    [TestMethod]
    public void FindFallback_ClusterOfSeveralCharacters_GivesTheFaceThatCoversAllOfThem()
    {
        // Thai letter with a vowel sign, and an emoji with a variation selector: one face each, from the font of the script.
        FontFace? thai = TestFonts.Provider.FindFallback(new FallbackRequest("\u0E01\u0E32"));
        FontFace? emoji = TestFonts.Provider.FindFallback(new FallbackRequest("\U0001F44D\uFE0F"));

        Assert.AreEqual("Noto Sans Thai", thai?.FamilyName);
        Assert.AreEqual("Noto Color Emoji", emoji?.FamilyName);
    }

    [TestMethod]
    public void FindFallback_CharacterNoFontOfTheSetMaps_IsNullEvenWhenTheMachineHasAFontForIt()
    {
        foreach (int codePoint in s_codePointsOutsideTheSet)
        {
            FontFace? face = TestFonts.Provider.FindFallback(new FallbackRequest(char.ConvertFromUtf32(codePoint)));

            Assert.IsNull(face, "U+" + codePoint.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void Options_HaveTheFilesOfTheSetOnly_AndDefaultFontsInTheSet()
    {
        FontOptions options = TestFonts.Options;

        Assert.IsFalse(options.Sources.IncludeSystemFonts);
        Assert.IsEmpty(options.Sources.Folders);
        Assert.IsEmpty(options.Sources.MemoryFonts);
        CollectionAssert.AreEqual(TestFontFiles.Paths.ToArray(), options.Sources.Files.ToArray());
        foreach (string defaultFont in new[] { options.DefaultRegularFont, options.DefaultEastAsianFont, options.DefaultSymbolFont })
        {
            Assert.Contains(defaultFont, SetFamilies, "the default font " + defaultFont + " is not a family of the set");
            Assert.IsTrue(TestFonts.Provider.Resolve(new FontRequest(defaultFont)).IsResolved, defaultFont);
        }
    }

    // ---- Fonts embedded in the file under test ----

    [TestMethod]
    public void WithDocumentFonts_EmbeddedFace_IsServedNextToTheSet_AndTheSharedProviderIsUnchanged()
    {
        FontFace embedded = LoadRenamed("Noto Sans Hebrew", "Test Sans Hebrew");
        IFontProvider shared = TestFonts.Provider;
        long version = shared.Version;

        IFontProvider forDocument = TestFonts.WithDocumentFonts([embedded]);

        Assert.AreNotSame(shared, forDocument);
        Assert.AreEqual("Test Sans Hebrew", embedded.FamilyName);
        FontResolution resolved = forDocument.Resolve(new FontRequest("Test Sans Hebrew"));
        Assert.AreSame(embedded, resolved.Face);
        Assert.AreEqual("Noto Sans Hebrew", forDocument.Resolve(new FontRequest("Noto Sans Hebrew")).Face!.FamilyName);
        Assert.AreEqual("Noto Sans Thai", forDocument.Resolve(new FontRequest("Noto Sans Thai")).Face!.FamilyName);
        string[] expected = [.. SetFamilies.Append("Test Sans Hebrew").Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(expected, forDocument.GetFamilies().Select(static f => f.Name).ToArray());

        Assert.IsFalse(shared.Resolve(new FontRequest("Test Sans Hebrew")).IsResolved);
        Assert.AreEqual(version, shared.Version);
        CollectionAssert.AreEqual(SetFamilies, shared.GetFamilies().Select(static f => f.Name).ToArray());
        Assert.AreNotEqual(shared.Version, forDocument.Version);
    }

    [TestMethod]
    public void WithDocumentFonts_StillServesNoSystemFonts()
    {
        IFontProvider forDocument = TestFonts.WithDocumentFonts([LoadRenamed("Noto Sans Thai", "Test Sans Thai")]);

        Assert.IsFalse(forDocument.Resolve(new FontRequest("Arial")).IsResolved);
        Assert.IsNull(forDocument.FindFallback(new FallbackRequest(char.ConvertFromUtf32(s_codePointsOutsideTheSet[0]))));
    }

    [TestMethod]
    public void WithDocumentFonts_NoFaces_IsTheSharedProvider()
    {
        Assert.AreSame(TestFonts.Provider, TestFonts.WithDocumentFonts([]));
    }

    [TestMethod]
    public void WithDocumentFonts_Null_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => TestFonts.WithDocumentFonts(null!));
    }

    // ---- A provider of its own ----

    [TestMethod]
    public void CreateProvider_GivesAnIndependentProviderOfTheSameSet_WithoutDiagnostics()
    {
        var sink = new RecordingDiagnosticsSink();

        using FontProvider own = TestFonts.CreateProvider(sink);

        Assert.AreNotSame(TestFonts.Provider, own);
        Assert.AreNotEqual(TestFonts.Provider.Version, own.Version);
        CollectionAssert.AreEqual(SetFamilies, own.GetFamilies().Select(static f => f.Name).ToArray());
        Assert.IsTrue(own.Resolve(new FontRequest("Noto Sans Arabic")).IsResolved);
        sink.AssertNone(DiagnosticSeverity.Info);
    }

    [TestMethod]
    public void CreateProvider_Disposed_LeavesTheSharedProviderWorking()
    {
        FontProvider own = TestFonts.CreateProvider();
        own.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => own.GetFamilies());
        Assert.IsTrue(TestFonts.Provider.Resolve(new FontRequest("Noto Sans")).IsResolved);
    }

    [TestMethod]
    public void Provider_ConcurrentUse_GivesTheSameFace()
    {
        var faces = new FontFace[64];

        // Read once on the test thread first: without the corpus this marks the test inconclusive, where an inconclusive result
        // raised inside Parallel.For would arrive wrapped in an AggregateException and count as a failure.
        IFontProvider provider = TestFonts.Provider;

        Parallel.For(0, faces.Length, i => faces[i] = provider.Resolve(new FontRequest(i % 2 == 0 ? "Noto Sans CJK SC" : "noto sans cjk sc")).Face!);

        foreach (FontFace face in faces)
        {
            Assert.AreSame(faces[0], face);
        }
    }

    /// <summary>
    /// Loads a font of the set under another family name: the bytes of the family name (in UTF-16BE and in ASCII, which are the two
    /// encodings of the name table) are replaced by a name of the same length, so that the face is one that the set does not have.
    /// </summary>
    private static FontFace LoadRenamed(string family, string renamed)
    {
        Assert.HasCount(family.Length, renamed);
        byte[] bytes = TestFontFiles.Get(family).ReadAllBytes();
        int replaced = Replace(bytes, Encoding.BigEndianUnicode.GetBytes(family), Encoding.BigEndianUnicode.GetBytes(renamed))
            + Replace(bytes, Encoding.ASCII.GetBytes(family), Encoding.ASCII.GetBytes(renamed));
        Assert.IsGreaterThan(0, replaced, "the family name is not in the name table of " + family);
        return FontFace.Load(bytes)[0];
    }

    private static int Replace(byte[] bytes, byte[] find, byte[] with)
    {
        int count = 0;
        int start = 0;
        while (start <= bytes.Length - find.Length)
        {
            int found = bytes.AsSpan(start).IndexOf(find);
            if (found < 0)
            {
                break;
            }

            with.CopyTo(bytes, start + found);
            start += found + find.Length;
            count++;
        }

        return count;
    }
}
