// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>
/// Tests of the font scheme and its collections: the Latin, East Asian and complex-script fonts with their hints kept as written,
/// empty typefaces, the ordered per-script list keyed case-insensitively by ISO 15924 code, the pseudo-scripts <c>Viet</c> and
/// <c>Uigh</c>, invalid codes kept with <c>PS0808</c>, limits and independent copies (T08.01.02, FR-THM-040, FR-THM-041, FR-THM-042,
/// INV-THM-2).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-040")]
[Requirement("FR-THM-041")]
[Requirement("FR-THM-042")]
public sealed class FontSchemeTests
{
    private const string Ns = "urn:test:theme";

    // ---- The scheme and its two collections ----

    [TestMethod]
    public void NewScheme_HasMajorAndMinorWithLatinAndEmptyEastAsianAndComplexScript()
    {
        var scheme = new FontScheme();

        Assert.AreEqual(string.Empty, scheme.Name);
        Assert.IsNull(scheme.Parent);
        foreach (ThemeFontCollection collection in new[] { scheme.Major, scheme.Minor })
        {
            Assert.AreSame(scheme, collection.Parent);
            Assert.AreEqual("Arial", collection.Latin.Typeface);
            Assert.AreEqual(string.Empty, collection.EastAsian.Typeface);
            Assert.AreEqual(string.Empty, collection.ComplexScript.Typeface);
            Assert.IsTrue(collection.EastAsian.IsEmpty);
            Assert.IsFalse(collection.Latin.IsEmpty);
            Assert.IsEmpty(collection.Scripts);
        }

        Assert.AreNotSame(scheme.Major, scheme.Minor);
    }

    [TestMethod]
    public void Name_IsKeptAsGivenAndRejectsNull()
    {
        var scheme = new FontScheme { Name = "  Mixed Case " };

        Assert.AreEqual("  Mixed Case ", scheme.Name);
        Assert.ThrowsExactly<ArgumentNullException>(() => scheme.Name = null!);
        scheme.Name = string.Empty;
        Assert.AreEqual(string.Empty, scheme.Name);
    }

    [TestMethod]
    public void MajorAndMinor_AreIndependent()
    {
        var scheme = new FontScheme();

        scheme.Major.Latin = new ThemeFont("Headline");
        scheme.Minor.EastAsian = new ThemeFont("Body EA");

        Assert.AreEqual("Headline", scheme.Major.Latin.Typeface);
        Assert.AreEqual("Arial", scheme.Minor.Latin.Typeface);
        Assert.AreEqual(string.Empty, scheme.Major.EastAsian.Typeface);
        Assert.AreEqual("Body EA", scheme.Minor.EastAsian.Typeface);
    }

    // ---- ThemeFont values ----

    [TestMethod]
    public void ThemeFont_KeepsTheHintsAsWritten()
    {
        ThemeFontCollection collection = new FontScheme().Major;
        // A lower-case PANOSE, a bare hint pair and the charset -122 (GB2312) of a file as its unsigned byte 134.
        var latin = new ThemeFont("Face A", "020b0604020202020204", 34, 0);
        var eastAsian = new ThemeFont("Face B", "not hex at all", null, 134);
        var complex = new ThemeFont("Face C", "0", 255, null);

        collection.Latin = latin;
        collection.EastAsian = eastAsian;
        collection.ComplexScript = complex;

        Assert.AreEqual(latin, collection.Latin);
        Assert.AreEqual("020b0604020202020204", collection.Latin.Panose);
        Assert.AreEqual((byte)34, collection.Latin.PitchFamily);
        Assert.AreEqual((byte)0, collection.Latin.Charset);
        Assert.AreEqual("not hex at all", collection.EastAsian.Panose);
        Assert.IsNull(collection.EastAsian.PitchFamily);
        Assert.AreEqual((byte)134, collection.EastAsian.Charset);
        Assert.AreEqual((byte)255, collection.ComplexScript.PitchFamily);
        Assert.IsNull(collection.ComplexScript.Charset);
    }

    [TestMethod]
    public void ThemeFont_HasValueEqualityOverAllFourFields()
    {
        var a = new ThemeFont("Face", "020B0604020202020204", 34, 0);

        Assert.AreEqual(a, new ThemeFont("Face", "020B0604020202020204", 34, 0));
        Assert.AreNotEqual(a, a with { Typeface = "Other" });
        Assert.AreNotEqual(a, a with { Panose = "020B0604020202020205" });
        Assert.AreNotEqual(a, a with { PitchFamily = 18 });
        Assert.AreNotEqual(a, a with { Charset = 1 });
        Assert.AreEqual(new ThemeFont(string.Empty), ThemeFont.Empty);
    }

    [TestMethod]
    public void ThemeFont_WithEmptyTypeface_IsAllowedAndKeepsItsHints()
    {
        ThemeFontCollection collection = new FontScheme().Minor;

        collection.EastAsian = new ThemeFont(string.Empty, "02020603050405020304", 18, 128);

        Assert.AreEqual(string.Empty, collection.EastAsian.Typeface);
        Assert.IsTrue(collection.EastAsian.IsEmpty);
        Assert.AreEqual("02020603050405020304", collection.EastAsian.Panose);
        Assert.AreEqual((byte)128, collection.EastAsian.Charset);
    }

    [TestMethod]
    public void ThemeFont_WithNullTypeface_IsStoredAsEmpty()
    {
        ThemeFontCollection collection = new FontScheme().Minor;

        collection.ComplexScript = default;
        collection.Latin = new ThemeFont(null!, "00", 1, 2);

        Assert.AreEqual(string.Empty, collection.ComplexScript.Typeface);
        Assert.AreEqual(string.Empty, collection.Latin.Typeface);
        Assert.AreEqual("00", collection.Latin.Panose);
        Assert.IsTrue(default(ThemeFont).IsEmpty);
    }

    // ---- Script fonts: set, replace, remove, order ----

    [TestMethod]
    public void SetScriptFont_AppendsInOrderAndKeepsTheFileSpelling()
    {
        ThemeFontCollection fonts = new FontScheme().Major;

        fonts.SetScriptFont("Jpan", "Gothic");
        fonts.SetScriptFont("Hang", "Batang");
        fonts.SetScriptFont("Arab", "Naskh");

        Assert.HasCount(3, fonts.Scripts);
        Assert.AreEqual(new ScriptFont("Jpan", "Gothic"), fonts.Scripts[0]);
        Assert.AreEqual(new ScriptFont("Hang", "Batang"), fonts.Scripts[1]);
        Assert.AreEqual(new ScriptFont("Arab", "Naskh"), fonts.Scripts[2]);
    }

    [TestMethod]
    public void SetScriptFont_ForAnExistingCode_ReplacesInPlaceIgnoringCaseAndKeepsTheFirstSpelling()
    {
        ThemeFontCollection fonts = new FontScheme().Major;
        fonts.SetScriptFont("Jpan", "Gothic");
        fonts.SetScriptFont("Hang", "Batang");
        fonts.SetScriptFont("Arab", "Naskh");

        fonts.SetScriptFont("hang", "Dotum");
        fonts.SetScriptFont("JPAN", "Mincho");

        Assert.HasCount(3, fonts.Scripts);
        Assert.AreEqual(new ScriptFont("Jpan", "Mincho"), fonts.Scripts[0]);
        Assert.AreEqual(new ScriptFont("Hang", "Dotum"), fonts.Scripts[1]);
        Assert.AreEqual(new ScriptFont("Arab", "Naskh"), fonts.Scripts[2]);
    }

    [TestMethod]
    public void GetScriptFont_IgnoresCaseAndAnswersNullForAMissingScript()
    {
        ThemeFontCollection fonts = new FontScheme().Minor;
        fonts.SetScriptFont("Hans", "Song");

        Assert.AreEqual("Song", fonts.GetScriptFont("Hans"));
        Assert.AreEqual("Song", fonts.GetScriptFont("hans"));
        Assert.AreEqual("Song", fonts.GetScriptFont("HANS"));
        Assert.IsNull(fonts.GetScriptFont("Hant"));
        Assert.IsNull(fonts.GetScriptFont(string.Empty));
    }

    [TestMethod]
    public void SetScriptFont_WithAnEmptyTypeface_KeepsTheEntryAndAnswersAnEmptyString()
    {
        ThemeFontCollection fonts = new FontScheme().Minor;

        fonts.SetScriptFont("Thai", string.Empty);

        Assert.HasCount(1, fonts.Scripts);
        Assert.AreEqual(string.Empty, fonts.GetScriptFont("Thai"));
        Assert.IsNotNull(fonts.GetScriptFont("thai"));
    }

    [TestMethod]
    public void RemoveScriptFont_RemovesTheEntryIgnoringCaseAndKeepsTheOrderOfTheOthers()
    {
        ThemeFontCollection fonts = new FontScheme().Major;
        fonts.SetScriptFont("Jpan", "A");
        fonts.SetScriptFont("Hang", "B");
        fonts.SetScriptFont("Arab", "C");
        fonts.SetScriptFont("Hebr", "D");

        Assert.IsTrue(fonts.RemoveScriptFont("hang"));
        Assert.IsFalse(fonts.RemoveScriptFont("Hang"));
        Assert.IsFalse(fonts.RemoveScriptFont("Deva"));

        Assert.HasCount(3, fonts.Scripts);
        Assert.AreEqual("Jpan", fonts.Scripts[0].Script);
        Assert.AreEqual("Arab", fonts.Scripts[1].Script);
        Assert.AreEqual("Hebr", fonts.Scripts[2].Script);
        Assert.IsNull(fonts.GetScriptFont("Hang"));
    }

    [TestMethod]
    public void ScriptFontMembers_RejectNull()
    {
        ThemeFontCollection fonts = new FontScheme().Major;

        Assert.ThrowsExactly<ArgumentNullException>(() => fonts.SetScriptFont(null!, "Face"));
        Assert.ThrowsExactly<ArgumentNullException>(() => fonts.SetScriptFont("Jpan", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => fonts.RemoveScriptFont(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => fonts.GetScriptFont(null!));
        Assert.IsEmpty(fonts.Scripts);
    }

    [TestMethod]
    public void Scripts_IsAReadOnlyView()
    {
        ThemeFontCollection fonts = new FontScheme().Major;
        IReadOnlyList<ScriptFont> view = fonts.Scripts;

        fonts.SetScriptFont("Jpan", "Gothic");

        // The view follows the collection and cannot be turned into a list that changes it.
        Assert.HasCount(1, view);
        Assert.IsFalse(view is List<ScriptFont>);
        Assert.IsTrue(view is IList<ScriptFont> { IsReadOnly: true });
    }

    // ---- Script codes ----

    [TestMethod]
    public void IsValidCode_AcceptsFourAsciiLettersIncludingTheOfficePseudoScripts()
    {
        foreach (string code in new[] { "Jpan", "jpan", "HANS", "Viet", "Uigh", "Latn" })
        {
            Assert.IsTrue(ScriptFont.IsValidCode(code), code);
            Assert.IsTrue(new ScriptFont(code, "F").HasValidCode, code);
        }

        // Three letters, five letters, digits, empty, white space, non-ASCII letters (full-width and accented) and null are not codes.
        foreach (string? code in new[] { "Jpa", "Japan", "215", "J2an", string.Empty, "    ", "ＪＰＡＮ", "Jpän", null })
        {
            Assert.IsFalse(ScriptFont.IsValidCode(code), code);
        }

        Assert.IsFalse(new ScriptFont("xx", "F").HasValidCode);
    }

    [TestMethod]
    public void VietAndUigh_AreAcceptedKeptAndNotReported()
    {
        using var presentation = Presentation.Create();
        var sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        var scheme = new FontScheme();
        scheme.AttachTo(presentation);
        ThemeFontCollection fonts = scheme.Major;

        fonts.SetScriptFont("Viet", "Times");
        fonts.SetScriptFont("Uigh", "Ebrima");

        Assert.AreEqual("Times", fonts.GetScriptFont("viet"));
        Assert.AreEqual("Ebrima", fonts.GetScriptFont("UIGH"));
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void SetScriptFont_WithAnInvalidCode_KeepsItAndReportsPS0808()
    {
        using var presentation = Presentation.Create();
        var sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        var scheme = new FontScheme();
        scheme.AttachTo(presentation);
        ThemeFontCollection fonts = scheme.Minor;

        fonts.SetScriptFont("Jpan", "Gothic");
        fonts.SetScriptFont("xx", "Short");
        fonts.SetScriptFont("Japanese", "Long");
        fonts.SetScriptFont(string.Empty, "Empty");

        Assert.HasCount(4, fonts.Scripts);
        Assert.AreEqual("xx", fonts.Scripts[1].Script);
        Assert.AreEqual("Japanese", fonts.Scripts[2].Script);
        Assert.AreEqual(string.Empty, fonts.Scripts[3].Script);
        Assert.AreEqual("Short", fonts.GetScriptFont("XX"));
        Assert.AreEqual("Empty", fonts.GetScriptFont(string.Empty));
        Assert.HasCount(3, sink.Diagnostics);
        foreach (Diagnostic diagnostic in sink.Diagnostics)
        {
            Assert.AreEqual("PS0808", diagnostic.Code.ToString());
            Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
        }
    }

    [TestMethod]
    public void SetScriptFont_WithAnInvalidCodeOnADetachedCollection_ReportsToNobodyAndStillKeepsIt()
    {
        ThemeFontCollection fonts = new FontScheme().Minor;

        fonts.SetScriptFont("zz", "Face");

        Assert.AreEqual("Face", fonts.GetScriptFont("zz"));
    }

    [TestMethod]
    public void AddLoadedScriptFont_KeepsDuplicatesInFileOrderAndReportsInvalidCodesOnce()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        ThemeFontCollection fonts = new FontScheme().Major;

        fonts.AddLoadedScriptFont("Jpan", "A", reporter);
        fonts.AddLoadedScriptFont("Hans", "B", reporter);
        fonts.AddLoadedScriptFont("jpan", "C", reporter);
        fonts.AddLoadedScriptFont("bad", "D", reporter);
        fonts.AddLoadedScriptFont("bad", "E", reporter);

        Assert.HasCount(5, fonts.Scripts);
        Assert.AreEqual(new ScriptFont("Jpan", "A"), fonts.Scripts[0]);
        Assert.AreEqual(new ScriptFont("jpan", "C"), fonts.Scripts[2]);
        Assert.AreEqual("A", fonts.GetScriptFont("JPAN"));
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("PS0808", sink.Diagnostics[0].Code.ToString());
    }

    [TestMethod]
    public void LoadedDuplicates_AreCleanedUpByTheNextSetOrRemoveOfThatScript()
    {
        ThemeFontCollection set = new FontScheme().Major;
        set.AddLoadedScriptFont("Jpan", "A", null);
        set.AddLoadedScriptFont("Hans", "B", null);
        set.AddLoadedScriptFont("jpan", "C", null);

        set.SetScriptFont("JPAN", "Z");

        Assert.HasCount(2, set.Scripts);
        Assert.AreEqual(new ScriptFont("Jpan", "Z"), set.Scripts[0]);
        Assert.AreEqual(new ScriptFont("Hans", "B"), set.Scripts[1]);

        ThemeFontCollection remove = new FontScheme().Minor;
        remove.AddLoadedScriptFont("Jpan", "A", null);
        remove.AddLoadedScriptFont("Hans", "B", null);
        remove.AddLoadedScriptFont("jpan", "C", null);

        Assert.IsTrue(remove.RemoveScriptFont("Jpan"));

        Assert.HasCount(1, remove.Scripts);
        Assert.AreEqual("Hans", remove.Scripts[0].Script);
        Assert.IsNull(remove.GetScriptFont("jpan"));
    }

    // ---- Mutations ----

    [TestMethod]
    public void EveryEffectiveChange_RecordsOneMutationAndNoOpsRecordNone()
    {
        using var presentation = Presentation.Create();
        FontScheme scheme = new();
        scheme.AttachTo(presentation);
        long version = presentation.Version;

        scheme.Name = "Fonts";
        Assert.AreEqual(++version, presentation.Version);
        scheme.Name = "Fonts";
        Assert.AreEqual(version, presentation.Version);

        scheme.Major.Latin = new ThemeFont("Face");
        Assert.AreEqual(++version, presentation.Version);
        scheme.Major.Latin = new ThemeFont("Face");
        Assert.AreEqual(version, presentation.Version);

        scheme.Minor.SetScriptFont("Jpan", "Gothic");
        Assert.AreEqual(++version, presentation.Version);
        scheme.Minor.SetScriptFont("jpan", "Gothic");
        Assert.AreEqual(version, presentation.Version);
        scheme.Minor.SetScriptFont("Jpan", "Mincho");
        Assert.AreEqual(++version, presentation.Version);

        Assert.IsTrue(scheme.Minor.RemoveScriptFont("Jpan"));
        Assert.AreEqual(++version, presentation.Version);
        Assert.IsFalse(scheme.Minor.RemoveScriptFont("Jpan"));
        Assert.AreEqual(version, presentation.Version);
    }

    // ---- Limits ----

    [TestMethod]
    public void SetScriptFont_BeyondTheLimit_ThrowsAndChangesNothing()
    {
        ThemeFontCollection fonts = new FontScheme().Major;
        fonts.MaxScriptFonts = 2;
        fonts.SetScriptFont("Jpan", "A");
        fonts.SetScriptFont("Hang", "B");

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => fonts.SetScriptFont("Arab", "C"));

        Assert.AreEqual(LimitIds.MaxScriptFontsPerCollection, exception.LimitId);
        Assert.HasCount(2, fonts.Scripts);

        // Replacing an existing entry does not need room.
        fonts.SetScriptFont("jpan", "D");
        Assert.AreEqual("D", fonts.GetScriptFont("Jpan"));
    }

    [TestMethod]
    public void TheDefaultLimit_Is512ScriptFontsPerCollection()
    {
        ThemeFontCollection fonts = new FontScheme().Major;
        for (int i = 0; i < 512; i++)
        {
            fonts.AddLoadedScriptFont("S" + i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture), "F", null);
        }

        Assert.HasCount(512, fonts.Scripts);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => fonts.AddLoadedScriptFont("Jpan", "F", null));
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => fonts.SetScriptFont("Jpan", "F"));
        Assert.HasCount(512, fonts.Scripts);
    }

    // ---- Clone ----

    [TestMethod]
    public void Clone_IsDetachedDeepAndIndependent()
    {
        var original = new FontScheme { Name = "Original" };
        original.Major.Latin = new ThemeFont("Head", "020B0604020202020204", 34, 0);
        original.Major.EastAsian = new ThemeFont("Head EA");
        original.Minor.ComplexScript = new ThemeFont("Body CS", null, 2, 178);
        original.Major.SetScriptFont("Jpan", "Gothic");
        original.Minor.SetScriptFont("Arab", "Naskh");
        original.Preserved.Add(Element("schemeExt"));
        original.Major.Preserved.Add(Element("majorExt"));

        FontScheme copy = original.Clone();

        Assert.IsNull(copy.Parent);
        Assert.AreNotSame(original, copy);
        Assert.AreNotSame(original.Major, copy.Major);
        Assert.AreNotSame(original.Minor, copy.Minor);
        Assert.AreSame(copy, copy.Major.Parent);
        Assert.AreEqual("Original", copy.Name);
        Assert.AreEqual(original.Major.Latin, copy.Major.Latin);
        Assert.AreEqual("Head EA", copy.Major.EastAsian.Typeface);
        Assert.AreEqual(new ThemeFont("Body CS", null, 2, 178), copy.Minor.ComplexScript);
        Assert.AreEqual("Gothic", copy.Major.GetScriptFont("Jpan"));
        Assert.AreEqual("Naskh", copy.Minor.GetScriptFont("Arab"));
        Assert.HasCount(1, copy.Preserved);
        Assert.AreEqual("schemeExt", copy.Preserved[0].LocalName);
        Assert.HasCount(1, copy.Major.Preserved);
        Assert.AreEqual("majorExt", copy.Major.Preserved[0].LocalName);

        copy.Name = "Copy";
        copy.Major.Latin = new ThemeFont("Changed");
        copy.Major.SetScriptFont("Jpan", "Mincho");
        copy.Major.SetScriptFont("Hang", "Batang");
        _ = copy.Minor.RemoveScriptFont("Arab");
        original.Minor.SetScriptFont("Thai", "Tahoma");

        Assert.AreEqual("Original", original.Name);
        Assert.AreEqual("Head", original.Major.Latin.Typeface);
        Assert.AreEqual("Gothic", original.Major.GetScriptFont("Jpan"));
        Assert.IsNull(original.Major.GetScriptFont("Hang"));
        Assert.AreEqual("Naskh", original.Minor.GetScriptFont("Arab"));
        Assert.IsNull(copy.Minor.GetScriptFont("Thai"));
    }

    [TestMethod]
    public void Clone_KeepsTheScriptOrderDuplicatesAndTheLimit()
    {
        var original = new FontScheme();
        original.Major.AddLoadedScriptFont("Jpan", "A", null);
        original.Major.AddLoadedScriptFont("Hang", "B", null);
        original.Major.AddLoadedScriptFont("jpan", "C", null);
        original.Major.MaxScriptFonts = 3;

        FontScheme copy = original.Clone();

        Assert.HasCount(3, copy.Major.Scripts);
        Assert.AreEqual("Jpan", copy.Major.Scripts[0].Script);
        Assert.AreEqual("Hang", copy.Major.Scripts[1].Script);
        Assert.AreEqual("jpan", copy.Major.Scripts[2].Script);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => copy.Major.SetScriptFont("Arab", "D"));
    }

    private static PreservedPayload Element(string name)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            Ns,
            name,
            "<x:" + name + " xmlns:x=\"" + Ns + "\"/>",
            "x");
    }
}
