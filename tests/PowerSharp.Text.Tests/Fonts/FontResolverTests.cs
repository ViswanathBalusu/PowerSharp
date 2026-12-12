// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// Font substitution, defaults and reports (T12.02.07, FR-LYT-065, FR-LYT-066, FR-LYT-073, FR-LYT-074, chapter 12 sections 6.4.1 and
/// 6.6): caller rules in order, the built-in table, the slot defaults, the synthesized style, what is recorded as
/// <see cref="FontSubstitutionInfo"/> and the cache per request and provider version. The expected results are worked out by hand from
/// the steps of the chapter; the fonts are small ones that the tests build byte by byte, named as the test states.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontResolverTests
{
    private const ushort Regular = 0x40;
    private const ushort Bold = 0x20;

    private static readonly int[] s_advances = [300, 520, 610, 700];
    private static readonly (int X, int Y)[][] s_contours =
    [
        [],
        [(0, 0), (250, 700), (500, 0)],
        [(0, 0), (0, 100), (100, 100), (100, 0)],
        [(50, 0), (50, 200), (150, 200), (150, 0)],
    ];

    // ------------------------------------------------------------------ the family is installed

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void Resolve_AnInstalledFamily_IsUsedAsItIs_WithoutASubstitution()
    {
        using FontProvider provider = ProviderOf(null, Font("Fixture Sans"));
        var resolver = new FontResolver();

        ResolvedTypeface result = resolver.Resolve(provider, new FontRequest("fixture sans", Slot: FontSlot.Latin));

        Assert.IsTrue(result.IsResolved);
        Assert.AreEqual("Fixture Sans", result.Face!.FamilyName);
        Assert.IsFalse(result.SyntheticBold || result.SyntheticItalic);
        Assert.IsEmpty(result.Substitutions);
    }

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void Resolve_NullProvider_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new FontResolver().Resolve(null!, new FontRequest("A")));
    }

    // ------------------------------------------------------------------ Always rules

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void Always_ARuleOverridesAnInstalledFont()
    {
        FontOptions options = Options([new FontSubstitutionRule("Arial", "Fixture Sans", FontSubstitutionCondition.Always)]);
        using FontProvider provider = ProviderOf(options, Font("Arial"), Font("Fixture Sans"));

        ResolvedTypeface result = new FontResolver().Resolve(provider, new FontRequest("Arial"));

        Assert.AreEqual("Fixture Sans", result.Face!.FamilyName);
        Assert.AreEqual("Arial>Fixture Sans:RuleAlways", Describe(result));
    }

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void Always_TheSourceMatchesIgnoringCaseAndSpaces_AndTheFirstMatchingRuleApplies()
    {
        FontOptions options = Options(
        [
            new FontSubstitutionRule("Other", "Nowhere", FontSubstitutionCondition.Always),
            new FontSubstitutionRule("  ARIAL ", "First", FontSubstitutionCondition.Always),
            new FontSubstitutionRule("Arial", "Second", FontSubstitutionCondition.Always),
        ]);
        using FontProvider provider = ProviderOf(options, Font("Arial"), Font("First"), Font("Second"));

        ResolvedTypeface result = new FontResolver().Resolve(provider, new FontRequest(" arial "));

        Assert.AreEqual("First", result.Face!.FamilyName);
        Assert.AreEqual("arial>First:RuleAlways", Describe(result));
    }

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void Always_ARuleAppliesOnce_ItsTargetIsNotRewrittenAgain()
    {
        FontOptions options = Options(
        [
            new FontSubstitutionRule("A", "B", FontSubstitutionCondition.Always),
            new FontSubstitutionRule("B", "C", FontSubstitutionCondition.Always),
        ]);
        using FontProvider provider = ProviderOf(options, Font("A"), Font("B"), Font("C"));

        Assert.AreEqual("B", new FontResolver().Resolve(provider, new FontRequest("A")).Face!.FamilyName);
    }

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void Always_WhenTheTargetIsMissing_TheStepsForAMissingFamilyFollowForTheTarget()
    {
        // Calibri is rewritten to Cambria, which is missing: the built-in table gives Caladea.
        FontOptions options = Options([new FontSubstitutionRule("Calibri", "Cambria", FontSubstitutionCondition.Always)]);
        using FontProvider provider = ProviderOf(options, Font("Calibri"), Font("Caladea"));

        ResolvedTypeface result = new FontResolver().Resolve(provider, new FontRequest("Calibri"));

        Assert.AreEqual("Calibri>Caladea:BuiltIn", Describe(result));
    }

    // ------------------------------------------------------------------ WhenMissing rules

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void WhenMissing_ARuleDoesNotApplyToAnInstalledFont()
    {
        FontOptions options = Options([new FontSubstitutionRule("Arial", "Fixture Sans")]);
        using FontProvider provider = ProviderOf(options, Font("Arial"), Font("Fixture Sans"));

        ResolvedTypeface result = new FontResolver().Resolve(provider, new FontRequest("Arial"));

        Assert.AreEqual("Arial", result.Face!.FamilyName);
        Assert.IsEmpty(result.Substitutions);
    }

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void WhenMissing_TheRulesAreTriedInOrder_AndTheFirstWithAnInstalledTargetWins()
    {
        FontOptions options = Options(
        [
            new FontSubstitutionRule("Brand Font", "Not Installed"),
            new FontSubstitutionRule("Other Font", "Fixture Sans"),
            new FontSubstitutionRule("brand font", "Second Choice"),
            new FontSubstitutionRule("Brand Font", "Third Choice"),
        ]);
        using FontProvider provider = ProviderOf(options, Font("Second Choice"), Font("Third Choice"), Font("Fixture Sans"));

        ResolvedTypeface result = new FontResolver().Resolve(provider, new FontRequest("Brand Font"));

        Assert.AreEqual("Brand Font>Second Choice:RuleWhenMissing", Describe(result));
    }

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void WhenMissing_CallerRulesComeBeforeTheBuiltInTable()
    {
        // Calibri is missing; Carlito (built-in) and Fixture Sans (rule) are installed: the rule wins.
        FontOptions options = Options([new FontSubstitutionRule("Calibri", "Fixture Sans")]);
        using FontProvider provider = ProviderOf(options, Font("Carlito"), Font("Fixture Sans"));

        Assert.AreEqual("Calibri>Fixture Sans:RuleWhenMissing", Describe(new FontResolver().Resolve(provider, new FontRequest("Calibri"))));
    }

    // ------------------------------------------------------------------ the built-in table

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void BuiltIn_CalibriBecomesCarlito_WhenOnlyCarlitoIsInstalled()
    {
        using FontProvider provider = ProviderOf(null, Font("Carlito"));

        ResolvedTypeface result = new FontResolver().Resolve(provider, new FontRequest("Calibri"));

        Assert.AreEqual("Carlito", result.Face!.FamilyName);
        Assert.AreEqual("Calibri>Carlito:BuiltIn", Describe(result));
        FontSubstitutionInfo info = Assert.ContainsSingle(result.Substitutions);
        Assert.AreEqual(FontSlot.Latin, info.Slot);
        Assert.AreEqual(result.Face.Id, info.UsedFace);
    }

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void BuiltIn_TheSubstitutesOfARowAreTriedInTheOrderOfTheTable()
    {
        // Arial: Liberation Sans, Arimo, Helvetica. With Arimo and Helvetica installed the earlier one wins.
        using FontProvider both = ProviderOf(null, Font("Helvetica"), Font("Arimo"));
        Assert.AreEqual("Arial>Arimo:BuiltIn", Describe(new FontResolver().Resolve(both, new FontRequest("Arial"))));

        using FontProvider only = ProviderOf(null, Font("Helvetica"));
        Assert.AreEqual("Arial>Helvetica:BuiltIn", Describe(new FontResolver().Resolve(only, new FontRequest("Arial"))));

        using FontProvider first = ProviderOf(null, Font("Helvetica"), Font("Arimo"), Font("Liberation Sans"));
        Assert.AreEqual("arial>Liberation Sans:BuiltIn", Describe(new FontResolver().Resolve(first, new FontRequest("arial"))));
    }

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void BuiltIn_TheTableIsSkippedWhenTheOptionsSwitchItOff()
    {
        FontOptions options = Options([]) with { UseBuiltInSubstitutions = false, DefaultRegularFont = "Regular Default" };
        using FontProvider provider = ProviderOf(options, Font("Carlito"), Font("Regular Default"));

        ResolvedTypeface result = new FontResolver().Resolve(provider, new FontRequest("Calibri"));

        Assert.AreEqual("Calibri>Regular Default:Default", Describe(result), "Carlito is installed but the table is off.");
    }

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void BuiltIn_TheTableHasTheRowsOfChapter12Section66()
    {
        (string Requested, string[] Substitutes)[] rows =
        [
            ("Calibri", ["Carlito"]),
            ("Calibri Light", ["Carlito"]),
            ("Cambria", ["Caladea"]),
            ("Arial", ["Liberation Sans", "Arimo", "Helvetica"]),
            ("Arial Narrow", ["Liberation Sans Narrow"]),
            ("Helvetica", ["Liberation Sans", "Arimo", "Arial"]),
            ("Times New Roman", ["Liberation Serif", "Tinos", "Times"]),
            ("Times", ["Liberation Serif", "Tinos", "Times New Roman"]),
            ("Courier New", ["Liberation Mono", "Cousine", "Courier"]),
            ("Courier", ["Liberation Mono", "Cousine", "Courier New"]),
            ("Georgia", ["Gelasio"]),
            ("Segoe UI", ["Selawik"]),
        ];
        foreach ((string requested, string[] substitutes) in rows)
        {
            CollectionAssert.AreEqual(substitutes, BuiltInSubstitutions.GetSubstitutes(requested).ToArray(), requested);
            CollectionAssert.AreEqual(substitutes, BuiltInSubstitutions.GetSubstitutes("  " + requested.ToUpperInvariant() + " ").ToArray(), requested + " in capitals");
            Assert.IsFalse(BuiltInSubstitutions.RemapsCharacters(requested), requested);
        }

        Assert.IsEmpty(BuiltInSubstitutions.GetSubstitutes("Fixture Sans"));
    }

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void BuiltIn_TheSymbolFonts_HaveNoFamilySubstituteButRemapCharacters()
    {
        foreach (string family in new[] { "Symbol", "Wingdings", "Wingdings 2", "Wingdings 3", "Webdings", "wingdings" })
        {
            Assert.IsEmpty(BuiltInSubstitutions.GetSubstitutes(family), family);
            Assert.IsTrue(BuiltInSubstitutions.RemapsCharacters(family), family);
        }

        Assert.IsFalse(BuiltInSubstitutions.RemapsCharacters("Wingdings 4"));
        Assert.ThrowsExactly<ArgumentNullException>(() => BuiltInSubstitutions.GetSubstitutes(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => BuiltInSubstitutions.RemapsCharacters(null!));
    }

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void BuiltIn_AMissingSymbolFont_ResolvesToTheSymbolDefault()
    {
        // Wingdings is missing and has no family substitute; the characters are remapped later (FR-LYT-072), the face is the slot default.
        FontOptions options = Options([]) with { DefaultSymbolFont = "Symbol Default" };
        using FontProvider provider = ProviderOf(options, Font("Symbol Default"));

        ResolvedTypeface result = new FontResolver().Resolve(provider, new FontRequest("Wingdings", Slot: FontSlot.Symbol));

        Assert.AreEqual("Wingdings>Symbol Default:Default", Describe(result));
    }

    // ------------------------------------------------------------------ defaults

    [TestMethod]
    [Requirement("FR-LYT-066")]
    public void Default_ATypefaceThatTheRunDoesNotName_IsTheDefaultFontOfItsSlot()
    {
        FontOptions options = Options([]) with { DefaultRegularFont = "Regular Default", DefaultEastAsianFont = "East Asian Default", DefaultSymbolFont = "Symbol Default" };
        using FontProvider provider = ProviderOf(options, Font("Regular Default"), Font("East Asian Default"), Font("Symbol Default"));
        var resolver = new FontResolver();

        foreach ((FontSlot slot, string expected) in new[]
        {
            (FontSlot.Latin, "Regular Default"),
            (FontSlot.ComplexScript, "Regular Default"),
            (FontSlot.EastAsian, "East Asian Default"),
            (FontSlot.Symbol, "Symbol Default"),
        })
        {
            ResolvedTypeface result = resolver.Resolve(provider, new FontRequest(string.Empty, Slot: slot));
            Assert.AreEqual(expected, result.Face!.FamilyName, slot.ToString());
            Assert.AreEqual($">{expected}:Default", Describe(result), slot.ToString());
            Assert.AreEqual(slot, Assert.ContainsSingle(result.Substitutions).Slot);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-066")]
    public void Default_AWhitespaceTypeface_IsEmptyToo()
    {
        using FontProvider provider = ProviderOf(Options([]) with { DefaultRegularFont = "Regular Default" }, Font("Regular Default"));

        Assert.AreEqual(">Regular Default:Default", Describe(new FontResolver().Resolve(provider, new FontRequest("   "))));
        Assert.AreEqual(">Regular Default:Default", Describe(new FontResolver().Resolve(provider, default(FontRequest))));
    }

    [TestMethod]
    [Requirement("FR-LYT-066")]
    public void Default_WhenEverySubstitutionFails_TheDefaultOfTheSlotIsUsed()
    {
        FontOptions options = Options([new FontSubstitutionRule("Brand Font", "Not Installed")]) with { DefaultEastAsianFont = "East Asian Default" };
        using FontProvider provider = ProviderOf(options, Font("Regular Default"), Font("East Asian Default"));

        ResolvedTypeface result = new FontResolver().Resolve(provider, new FontRequest("Brand Font", Slot: FontSlot.EastAsian));

        Assert.AreEqual("Brand Font>East Asian Default:Default", Describe(result));
    }

    [TestMethod]
    [Requirement("FR-LYT-066")]
    public void Default_TheDefaultFontIsSubstitutedLikeAnyOtherFamily()
    {
        // The default (Calibri) is not installed, Carlito is: a run without a typeface and an unknown family both get Carlito.
        using FontProvider provider = ProviderOf(null, Font("Carlito"));
        var resolver = new FontResolver();

        Assert.AreEqual(">Carlito:Default", Describe(resolver.Resolve(provider, new FontRequest(string.Empty))));
        Assert.AreEqual("Unknown Face>Carlito:Default", Describe(resolver.Resolve(provider, new FontRequest("Unknown Face"))));
    }

    [TestMethod]
    [Requirement("FR-LYT-066")]
    public void Default_AnAlwaysRuleOnTheDefaultFont_IsApplied()
    {
        FontOptions options = Options([new FontSubstitutionRule("Calibri", "Fixture Sans", FontSubstitutionCondition.Always)]);
        using FontProvider provider = ProviderOf(options, Font("Calibri"), Font("Fixture Sans"));

        Assert.AreEqual(">Fixture Sans:RuleAlways", Describe(new FontResolver().Resolve(provider, new FontRequest(string.Empty))));
    }

    [TestMethod]
    [Requirement("FR-LYT-066")]
    public void Default_WhenTheDefaultIsMissingToo_NoFaceIsFound_AndTheReasonIsMissing()
    {
        using FontProvider provider = ProviderOf(null, Font("Fixture Sans"));

        ResolvedTypeface result = new FontResolver().Resolve(provider, new FontRequest("Brand Font"));

        Assert.IsFalse(result.IsResolved);
        Assert.IsNull(result.Face);
        Assert.IsFalse(result.SyntheticBold || result.SyntheticItalic);
        FontSubstitutionInfo info = Assert.ContainsSingle(result.Substitutions);
        Assert.AreEqual(new FontSubstitutionInfo("Brand Font", FontSlot.Latin, string.Empty, null, SubstitutionReason.Missing), info);
        Assert.AreEqual("Brand Font>:Missing", Describe(result));
    }

    [TestMethod]
    [Requirement("FR-LYT-066")]
    public void Default_ARequestForTheDefaultFontItself_IsNotLookedUpTwice()
    {
        var provider = new FakeProvider([]);

        ResolvedTypeface result = new FontResolver().Resolve(provider, new FontRequest("Calibri"));

        Assert.IsFalse(result.IsResolved);
        // The font itself, then Carlito of the built-in table; the default is the same family and is not asked for again.
        string[] expectedRequests = ["Calibri", "Carlito"];
        CollectionAssert.AreEqual(expectedRequests, provider.Requests);
    }

    // ------------------------------------------------------------------ synthesized styles

    [TestMethod]
    [Requirement("FR-LYT-073")]
    public void SyntheticStyle_AFaceWithoutBoldOrItalic_IsReportedWithTheFlags()
    {
        using FontProvider provider = ProviderOf(null, Font("Fixture Sans"));

        ResolvedTypeface bold = new FontResolver().Resolve(provider, new FontRequest("Fixture Sans", Bold: true));
        ResolvedTypeface italic = new FontResolver().Resolve(provider, new FontRequest("Fixture Sans", Italic: true));
        ResolvedTypeface both = new FontResolver().Resolve(provider, new FontRequest("Fixture Sans", Bold: true, Italic: true));
        ResolvedTypeface plain = new FontResolver().Resolve(provider, new FontRequest("Fixture Sans"));

        Assert.IsTrue(bold.SyntheticBold);
        Assert.IsFalse(bold.SyntheticItalic);
        Assert.IsFalse(italic.SyntheticBold);
        Assert.IsTrue(italic.SyntheticItalic);
        Assert.IsTrue(both.SyntheticBold && both.SyntheticItalic);
        Assert.AreEqual("Fixture Sans>Fixture Sans:SyntheticStyle", Describe(both));
        Assert.AreEqual(both.Face!.Id, Assert.ContainsSingle(both.Substitutions).UsedFace);
        Assert.IsEmpty(plain.Substitutions);
    }

    [TestMethod]
    [Requirement("FR-LYT-073")]
    public void SyntheticStyle_AFaceThatHasTheStyle_NeedsNoSynthesis()
    {
        using FontProvider provider = ProviderOf(null, Font("Fixture Sans"), Font("Fixture Sans", "Bold", weight: 700, selection: Bold, macStyle: 1));

        ResolvedTypeface result = new FontResolver().Resolve(provider, new FontRequest("Fixture Sans", Bold: true));

        Assert.AreEqual("Bold", result.Face!.SubfamilyName);
        Assert.IsFalse(result.SyntheticBold);
        Assert.IsEmpty(result.Substitutions);
    }

    [TestMethod]
    [Requirement("FR-LYT-073")]
    public void SyntheticStyle_AfterASubstitution_IsASecondEntry()
    {
        using FontProvider provider = ProviderOf(null, Font("Carlito"));

        ResolvedTypeface result = new FontResolver().Resolve(provider, new FontRequest("Calibri", Bold: true));

        Assert.AreEqual("Calibri>Carlito:BuiltIn|Calibri>Carlito:SyntheticStyle", Describe(result));
        Assert.IsTrue(result.SyntheticBold);
    }

    // ------------------------------------------------------------------ the vertical prefix

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void Vertical_TheAtSignStaysOnTheFamilyThatReplacesTheTypeface()
    {
        FontOptions options = Options(
        [
            new FontSubstitutionRule("Gothic", "Gothic Always", FontSubstitutionCondition.Always),
            new FontSubstitutionRule("Mincho", "Mincho Substitute"),
        ]);
        var provider = new FakeProvider(["@Mincho Substitute", "@Gothic Always", "@Carlito"]);
        var resolver = new FontResolver(options);

        // The report names the family without the at sign (the face has it as its family name) and the typeface as the run wrote it.
        Assert.AreEqual("@Gothic>Gothic Always:RuleAlways", Describe(resolver.Resolve(provider, new FontRequest("@Gothic"))));
        Assert.AreEqual("@Mincho>Mincho Substitute:RuleWhenMissing", Describe(resolver.Resolve(provider, new FontRequest("@Mincho"))));
        Assert.AreEqual("@ Calibri>Carlito:BuiltIn", Describe(resolver.Resolve(provider, new FontRequest(" @ Calibri "))));
        string[] expectedRequests = ["@Gothic Always", "@Mincho", "@Mincho Substitute", "@Calibri", "@Carlito"];
        CollectionAssert.AreEqual(expectedRequests, provider.Requests);
    }

    // ------------------------------------------------------------------ the cache

    [TestMethod]
    [Requirement("FR-LYT-074")]
    public void Cache_AnEqualRequest_GetsTheSameResultWithoutAskingTheProviderAgain()
    {
        var provider = new FakeProvider(["Carlito"]);
        var resolver = new FontResolver();
        var request = new FontRequest("Calibri", Bold: true, Slot: FontSlot.Latin, Script: UnicodeScript.Latin, Language: "en-US");

        ResolvedTypeface first = resolver.Resolve(provider, request);
        int asked = provider.Requests.Count;
        ResolvedTypeface second = resolver.Resolve(provider, request);

        Assert.AreSame(first, second);
        Assert.AreEqual(asked, provider.Requests.Count, "The second answer comes from the cache.");
        Assert.AreEqual(1, resolver.CachedCount);
    }

    [TestMethod]
    [Requirement("FR-LYT-074")]
    public void Cache_EachPartOfTheKey_MakesAnotherEntry()
    {
        var provider = new FakeProvider(["Carlito"]);
        var resolver = new FontResolver();
        FontRequest[] requests =
        [
            new("Calibri"),
            new("calibri"),
            new("Calibri", Bold: true),
            new("Calibri", Italic: true),
            new("Calibri", Slot: FontSlot.EastAsian),
            new("Calibri", Script: UnicodeScript.Latin),
            new("Calibri", Language: "en"),
            new("Calibri", Language: "de"),
        ];

        foreach (FontRequest request in requests)
        {
            _ = resolver.Resolve(provider, request);
        }

        Assert.AreEqual(requests.Length, resolver.CachedCount);
    }

    [TestMethod]
    [Requirement("FR-LYT-074")]
    public void Cache_AChangedProviderVersion_InvalidatesTheResults()
    {
        var provider = new FakeProvider(["Carlito"]);
        var resolver = new FontResolver();
        var request = new FontRequest("Calibri");

        ResolvedTypeface before = resolver.Resolve(provider, request);
        Assert.AreEqual("Calibri>Carlito:BuiltIn", Describe(before));

        // The provider gains the family itself: its version changes, so the old answer is not used.
        provider.Add("Calibri");
        provider.Version++;
        ResolvedTypeface after = resolver.Resolve(provider, request);

        Assert.AreNotSame(before, after);
        Assert.AreEqual("Calibri", after.Face!.FamilyName);
        Assert.IsEmpty(after.Substitutions);
        // The version that was left is still answered from the cache when a provider goes back to it.
        provider.Version--;
        Assert.AreSame(before, resolver.Resolve(provider, request));
    }

    [TestMethod]
    [Requirement("FR-LYT-074")]
    public void Cache_ADocumentFontProvider_HasItsOwnResults_AndTheBaseKeepsItsOwn()
    {
        using FontProvider baseProvider = ProviderOf(null, Font("Carlito"));
        FontFace calibri = Assert.ContainsSingle(FontFace.Load(Font("Calibri")));
        FontProvider withDocumentFont = baseProvider.WithDocumentFonts([calibri]);
        var resolver = new FontResolver();
        var request = new FontRequest("Calibri");

        ResolvedTypeface onBase = resolver.Resolve(baseProvider, request);
        ResolvedTypeface onDocument = resolver.Resolve(withDocumentFont, request);

        Assert.AreEqual("Calibri>Carlito:BuiltIn", Describe(onBase));
        Assert.AreEqual("Calibri", onDocument.Face!.FamilyName);
        Assert.IsEmpty(onDocument.Substitutions);
        Assert.AreNotEqual(baseProvider.Version, withDocumentFont.Version);
        Assert.AreSame(onBase, resolver.Resolve(baseProvider, request));
        Assert.AreSame(onDocument, resolver.Resolve(withDocumentFont, request));
        Assert.AreEqual(2, resolver.CachedCount);
    }

    [TestMethod]
    [Requirement("FR-LYT-074")]
    public void Cache_IsBounded_AndCanBeCleared()
    {
        var provider = new FakeProvider(["Carlito"]);
        var resolver = new FontResolver();

        for (int i = 0; i <= FontResolver.MaxCachedResults; i++)
        {
            _ = resolver.Resolve(provider, new FontRequest("Family " + i.ToString(CultureInfo.InvariantCulture)));
        }

        Assert.IsLessThanOrEqualTo(FontResolver.MaxCachedResults, resolver.CachedCount);
        Assert.IsGreaterThan(0, resolver.CachedCount);
        resolver.ClearCache();
        Assert.AreEqual(0, resolver.CachedCount);
    }

    [TestMethod]
    [Requirement("FR-LYT-074")]
    public void Cache_ManyThreadsGetTheSameResult()
    {
        using FontProvider provider = ProviderOf(null, Font("Carlito"));
        var resolver = new FontResolver();
        var results = new ResolvedTypeface[32];

        Parallel.For(0, results.Length, i => results[i] = resolver.Resolve(provider, new FontRequest("Calibri")));

        Assert.AreEqual(1, resolver.CachedCount);
        Assert.IsTrue(results.All(r => ReferenceEquals(r, results[0])));
        Assert.AreEqual("Calibri>Carlito:BuiltIn", Describe(results[0]));
    }

    // ------------------------------------------------------------------ options of other providers, reports

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void Options_AProviderThatIsNotAFontProvider_UsesTheOptionsOfTheResolver()
    {
        var options = new FontOptions { SubstitutionRules = [new FontSubstitutionRule("Brand Font", "Substitute")], UseBuiltInSubstitutions = false };
        var provider = new FakeProvider(["Substitute", "Carlito"]);

        Assert.AreEqual("Brand Font>Substitute:RuleWhenMissing", Describe(new FontResolver(options).Resolve(provider, new FontRequest("Brand Font"))));
        // Without the options the rule is not known and the built-in table applies.
        Assert.AreEqual("Calibri>Carlito:BuiltIn", Describe(new FontResolver().Resolve(provider, new FontRequest("Calibri"))));
        Assert.IsFalse(new FontResolver(options).Resolve(provider, new FontRequest("Calibri")).Face is { FamilyName: "Carlito" });
    }

    [TestMethod]
    [Requirement("FR-LYT-073")]
    public void Report_EverySubstitutionIsReportedOncePerCachedResult()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        using FontProvider provider = ProviderOf(null, Font("Carlito"), Font("Fixture Sans"));
        var resolver = new FontResolver(reporter: reporter);

        _ = resolver.Resolve(provider, new FontRequest("Fixture Sans"));
        _ = resolver.Resolve(provider, new FontRequest("Calibri"));
        _ = resolver.Resolve(provider, new FontRequest("Calibri"));
        _ = resolver.Resolve(provider, new FontRequest("Fixture Sans", Bold: true));
        _ = resolver.Resolve(provider, new FontRequest("Nothing Like It", Slot: FontSlot.EastAsian));

        // Calibri (PS1203, once), the synthesized bold (PS1207) and the default for the unknown family (PS1203, East Asian default is
        // missing here, so no face: the Missing entry is reported as PS1203 as well).
        Assert.AreEqual(2 + 1, SfntTestFonts.Of(sink, "PS1203").Count + SfntTestFonts.Of(sink, "PS1207").Count);
        Assert.AreEqual(1, SfntTestFonts.Of(sink, "PS1207").Count);
        Assert.AreEqual(2, SfntTestFonts.Of(sink, "PS1203").Count);
        Diagnostic builtIn = SfntTestFonts.Of(sink, "PS1203").First(d => d.Arguments.Any(a => a.Value == "BuiltIn"));
        Assert.IsTrue(builtIn.Arguments.Any(a => a.Value == "Calibri"));
        Assert.IsTrue(builtIn.Arguments.Any(a => a.Value == "Carlito"));
    }

    // ------------------------------------------------------------------ helpers

    private static FontOptions Options(IReadOnlyList<FontSubstitutionRule> rules)
    {
        return new FontOptions { Sources = new FontSources { IncludeSystemFonts = false }, SubstitutionRules = rules };
    }

    private static FontProvider ProviderOf(FontOptions? options, params byte[][] fonts)
    {
        FontOptions effective = options ?? new FontOptions();
        effective = effective with
        {
            Sources = effective.Sources with { MemoryFonts = [.. fonts.Select(static f => (ReadOnlyMemory<byte>)f)], IncludeSystemFonts = false },
        };
        return FontProvider.Create(effective);
    }

    /// <summary>Writes the substitutions as "requested>used:Reason", joined by '|'.</summary>
    private static string Describe(ResolvedTypeface result)
    {
        return string.Join("|", result.Substitutions.Select(static s => $"{s.RequestedTypeface}>{s.UsedFamily}:{s.Reason}"));
    }

    private static byte[] Font(string family, string subfamily = "Regular", int weight = 400, ushort selection = Regular, ushort macStyle = 0)
    {
        (byte[] glyf, byte[] loca) = GlyfTestData.Tables([.. s_contours.Select(static c => c.Length == 0 ? [] : GlyfTestData.Simple(GlyfTestData.On(c)))]);
        FontTableWriter hmtx = new();
        foreach (int advance in s_advances)
        {
            hmtx.U16(advance).S16(0);
        }

        var segments = new List<TableBytes.Segment> { new(65, 67, 1 - 65), new(0xFFFF, 0xFFFF, 1) };
        byte[] cmap = TableBytes.Cmap((3, 1, TableBytes.CmapFormat4([.. segments])));
        List<(int Platform, int Encoding, int Language, int NameId, string Value)> names =
        [
            (3, 1, 0x409, 1, family),
            (3, 1, 0x409, 2, subfamily),
            (3, 1, 0x409, 4, family + " " + subfamily),
            (3, 1, 0x409, 6, family.Replace(" ", string.Empty, StringComparison.Ordinal) + "-" + subfamily.Replace(" ", string.Empty, StringComparison.Ordinal)),
        ];
        return SfntTestFonts.Font(
            SfntTestFonts.TrueType,
            [
                ("head", TableBytes.Head(unitsPerEm: 1000, macStyle: macStyle, indexToLocFormat: 1, xMin: 0, yMin: 0, xMax: 500, yMax: 700)),
                ("hhea", TableBytes.Hhea(ascender: 800, descender: -200, lineGap: 0, numberOfMetrics: 4)),
                ("maxp", TableBytes.Maxp10(4)),
                ("hmtx", hmtx.ToArray()),
                ("cmap", cmap),
                ("loca", loca),
                ("glyf", glyf),
                ("OS/2", TableBytes.Os2(4, weight: weight, width: 5, selection: selection)),
                ("post", TableBytes.PostHeader(0x00030000).ToArray()),
                ("name", NameTable(names)),
            ]);
    }

    private static byte[] NameTable(List<(int Platform, int Encoding, int Language, int NameId, string Value)> records)
    {
        var values = new List<byte[]>();
        foreach ((_, _, _, _, string value) in records)
        {
            values.Add(Encoding.BigEndianUnicode.GetBytes(value));
        }

        FontTableWriter writer = new FontTableWriter().U16(0).U16(records.Count).U16(6 + (12 * records.Count));
        int offset = 0;
        for (int i = 0; i < records.Count; i++)
        {
            (int platform, int encoding, int language, int nameId, _) = records[i];
            writer.U16(platform).U16(encoding).U16(language).U16(nameId).U16(values[i].Length).U16(offset);
            offset += values[i].Length;
        }

        foreach (byte[] value in values)
        {
            writer.Bytes(value);
        }

        return writer.ToArray();
    }

    /// <summary>A provider with a version that the test changes, which records the families that it is asked for.</summary>
    private sealed class FakeProvider : IFontProvider
    {
        private readonly Dictionary<string, FontFace> _faces = new(StringComparer.OrdinalIgnoreCase);

        public FakeProvider(IEnumerable<string> families)
        {
            foreach (string family in families)
            {
                Add(family);
            }
        }

        public long Version { get; set; } = 1;

        public List<string> Requests { get; } = [];

        public void Add(string family)
        {
            // A face named like the family without a vertical prefix; the key keeps the prefix as the test wrote it.
            string name = family.TrimStart('@');
            _faces[family] = Assert.ContainsSingle(FontFace.Load(Font(name)));
        }

        public FontResolution Resolve(in FontRequest request)
        {
            Requests.Add(request.Family);
            return new FontResolution(_faces.GetValueOrDefault(request.Family), request);
        }

        public FontFace? FindFallback(in FallbackRequest request)
        {
            return null;
        }

        public IReadOnlyList<FontFamilyInfo> GetFamilies()
        {
            return [];
        }
    }
}
