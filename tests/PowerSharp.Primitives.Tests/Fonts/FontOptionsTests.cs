// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.ObjectModel;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Fonts;

/// <summary>
/// Tests of the font option records <see cref="FontSources"/>, <see cref="FontOptions"/>, <see cref="FontSubstitutionRule"/> and
/// <see cref="FontFallbackRule"/> (T12.02.01, FR-LYT-040, FR-LYT-401, IR-LYT-005): defaults, validation on construction and in
/// <c>with</c> copies, immutable list copies and value equality.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontOptionsTests
{
    private static void AssertSequence<T>(IReadOnlyList<T> actual, params T[] expected)
    {
        Assert.AreEqual(expected.Length, actual.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], actual[i]);
        }
    }

    // FontSources

    [TestMethod]
    [Requirement("FR-LYT-040")]
    public void FontSources_Defaults_UseSystemAndDocumentFontsAndNothingElse()
    {
        FontSources sources = new();

        Assert.AreEqual(0, sources.Folders.Count);
        Assert.AreEqual(0, sources.Files.Count);
        Assert.AreEqual(0, sources.MemoryFonts.Count);
        Assert.IsTrue(sources.IncludeSystemFonts);
        Assert.IsTrue(sources.IncludeDocumentFonts);
        Assert.IsFalse(sources.PreferInstalledOverDocument);
        Assert.IsNull(sources.IndexCacheDirectory);
    }

    [TestMethod]
    [Requirement("FR-LYT-040")]
    public void FontSources_CombinesEverySourceKind()
    {
        byte[] memory = [1, 2, 3, 4];
        FontSources sources = new()
        {
            Folders = ["fonts", "more"],
            Files = ["a.ttf"],
            MemoryFonts = [memory],
            IncludeSystemFonts = false,
            IncludeDocumentFonts = false,
            PreferInstalledOverDocument = true,
            IndexCacheDirectory = "cache",
        };

        AssertSequence(sources.Folders, "fonts", "more");
        AssertSequence(sources.Files, "a.ttf");
        Assert.AreEqual(1, sources.MemoryFonts.Count);
        Assert.IsTrue(sources.MemoryFonts[0].Span.SequenceEqual(memory));
        Assert.IsFalse(sources.IncludeSystemFonts);
        Assert.IsFalse(sources.IncludeDocumentFonts);
        Assert.IsTrue(sources.PreferInstalledOverDocument);
        Assert.AreEqual("cache", sources.IndexCacheDirectory);
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontSources_ListsAreImmutableCopies()
    {
        List<string> folders = ["one"];
        FontSources sources = new() { Folders = folders };

        folders.Add("two");

        Assert.AreEqual(1, sources.Folders.Count);
        Assert.IsNotInstanceOfType<List<string>>(sources.Folders);
        Assert.IsInstanceOfType<ReadOnlyCollection<string>>(sources.Folders);
        Assert.Throws<NotSupportedException>(() => ((IList<string>)sources.Folders).Add("three"));
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontSources_With_CopiesAndLeavesTheOriginalUnchanged()
    {
        FontSources original = new() { Folders = ["a"], IncludeSystemFonts = true };

        FontSources copy = original with { IncludeSystemFonts = false, Files = ["b.otf"] };

        Assert.IsTrue(original.IncludeSystemFonts);
        Assert.AreEqual(0, original.Files.Count);
        Assert.IsFalse(copy.IncludeSystemFonts);
        AssertSequence(copy.Folders, "a");
        AssertSequence(copy.Files, "b.otf");
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontSources_Equality_ComparesListsAndMemoryFontsByContent()
    {
        FontSources left = new() { Folders = ["a", "b"], MemoryFonts = [new byte[] { 1, 2, 3 }], IndexCacheDirectory = "c" };
        FontSources same = new() { Folders = ["a", "b"], MemoryFonts = [new byte[] { 1, 2, 3 }], IndexCacheDirectory = "c" };
        FontSources otherOrder = left with { Folders = ["b", "a"] };
        FontSources otherBytes = left with { MemoryFonts = [new byte[] { 1, 2, 4 }] };

        Assert.AreEqual(left, same);
        Assert.AreEqual(left.GetHashCode(), same.GetHashCode());
        Assert.AreNotEqual(left, otherOrder);
        Assert.AreNotEqual(left, otherBytes);
        Assert.AreNotEqual(left, left with { PreferInstalledOverDocument = true });
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontSources_InvalidValues_ThrowNamingTheProperty()
    {
        Assert.AreEqual("Folders", Assert.Throws<ArgumentNullException>(() => new FontSources { Folders = null! }).ParamName);
        Assert.AreEqual("Folders", Assert.Throws<ArgumentNullException>(() => new FontSources { Folders = [null!] }).ParamName);
        Assert.AreEqual("Folders", Assert.Throws<ArgumentException>(() => new FontSources { Folders = [""] }).ParamName);
        Assert.AreEqual("Files", Assert.Throws<ArgumentException>(() => new FontSources { Files = ["ok.ttf", "  "] }).ParamName);
        Assert.AreEqual("Files", Assert.Throws<ArgumentException>(() => new FontSources { Files = ["a\0b.ttf"] }).ParamName);
        Assert.AreEqual("MemoryFonts", Assert.Throws<ArgumentNullException>(() => new FontSources { MemoryFonts = null! }).ParamName);
        Assert.AreEqual("MemoryFonts", Assert.Throws<ArgumentException>(() => new FontSources { MemoryFonts = [ReadOnlyMemory<byte>.Empty] }).ParamName);
        Assert.AreEqual("IndexCacheDirectory", Assert.Throws<ArgumentException>(() => new FontSources { IndexCacheDirectory = " " }).ParamName);
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontSources_With_InvalidValue_Throws()
    {
        FontSources valid = new();

        Assert.AreEqual("Folders", Assert.Throws<ArgumentException>(() => valid with { Folders = [""] }).ParamName);
    }

    // FontSubstitutionRule

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void FontSubstitutionRule_DefaultConditionIsWhenMissing()
    {
        FontSubstitutionRule rule = new("Arial", "Liberation Sans");

        Assert.AreEqual("Arial", rule.SourceFamily);
        Assert.AreEqual("Liberation Sans", rule.TargetFamily);
        Assert.AreEqual(FontSubstitutionCondition.WhenMissing, rule.Condition);
        Assert.AreEqual(0, (int)FontSubstitutionCondition.WhenMissing);
        Assert.AreEqual(1, (int)FontSubstitutionCondition.Always);
    }

    [TestMethod]
    [Requirement("FR-LYT-065")]
    public void FontSubstitutionRule_Deconstructs()
    {
        (string source, string target, FontSubstitutionCondition condition) = new FontSubstitutionRule("A", "B", FontSubstitutionCondition.Always);

        Assert.AreEqual("A", source);
        Assert.AreEqual("B", target);
        Assert.AreEqual(FontSubstitutionCondition.Always, condition);
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontSubstitutionRule_InvalidConstruction_ThrowsNamingTheParameter()
    {
        Assert.AreEqual("SourceFamily", Assert.Throws<ArgumentNullException>(() => new FontSubstitutionRule(null!, "B")).ParamName);
        Assert.AreEqual("SourceFamily", Assert.Throws<ArgumentException>(() => new FontSubstitutionRule("", "B")).ParamName);
        Assert.AreEqual("SourceFamily", Assert.Throws<ArgumentException>(() => new FontSubstitutionRule("  \t", "B")).ParamName);
        Assert.AreEqual("TargetFamily", Assert.Throws<ArgumentNullException>(() => new FontSubstitutionRule("A", null!)).ParamName);
        Assert.AreEqual("TargetFamily", Assert.Throws<ArgumentException>(() => new FontSubstitutionRule("A", " ")).ParamName);
        Assert.AreEqual("TargetFamily", Assert.Throws<ArgumentException>(() => new FontSubstitutionRule("A", "B\nC")).ParamName);
        Assert.AreEqual("Condition", Assert.Throws<ArgumentOutOfRangeException>(() => new FontSubstitutionRule("A", "B", (FontSubstitutionCondition)2)).ParamName);
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontSubstitutionRule_With_CopiesAndValidates()
    {
        FontSubstitutionRule original = new("A", "B");

        FontSubstitutionRule copy = original with { TargetFamily = "C", Condition = FontSubstitutionCondition.Always };

        Assert.AreEqual("B", original.TargetFamily);
        Assert.AreEqual(FontSubstitutionCondition.WhenMissing, original.Condition);
        Assert.AreEqual(new FontSubstitutionRule("A", "C", FontSubstitutionCondition.Always), copy);
        Assert.AreEqual("SourceFamily", Assert.Throws<ArgumentException>(() => original with { SourceFamily = "" }).ParamName);
        Assert.AreEqual("Condition", Assert.Throws<ArgumentOutOfRangeException>(() => original with { Condition = (FontSubstitutionCondition)(-1) }).ParamName);
    }

    // FontFallbackRule

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void FontFallbackRule_HoldsRangeAndFamiliesInOrder()
    {
        FontFallbackRule rule = new(0x4E00, 0x9FFF, ["Noto Sans CJK SC", "SimSun"]);

        Assert.AreEqual(0x4E00, rule.FirstCodePoint);
        Assert.AreEqual(0x9FFF, rule.LastCodePoint);
        AssertSequence(rule.Families, "Noto Sans CJK SC", "SimSun");
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void FontFallbackRule_AcceptsTheLimitsOfTheCodePointSpaceAndASingleCodePoint()
    {
        Assert.AreEqual(0x10FFFF, new FontFallbackRule(0, 0x10FFFF, ["A"]).LastCodePoint);
        Assert.AreEqual(0x41, new FontFallbackRule(0x41, 0x41, ["A"]).FirstCodePoint);
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontFallbackRule_InvalidConstruction_ThrowsNamingTheParameter()
    {
        Assert.AreEqual("FirstCodePoint", Assert.Throws<ArgumentOutOfRangeException>(() => new FontFallbackRule(-1, 5, ["A"])).ParamName);
        Assert.AreEqual("FirstCodePoint", Assert.Throws<ArgumentOutOfRangeException>(() => new FontFallbackRule(0x110000, 0x110000, ["A"])).ParamName);
        Assert.AreEqual("LastCodePoint", Assert.Throws<ArgumentOutOfRangeException>(() => new FontFallbackRule(0, 0x110000, ["A"])).ParamName);
        Assert.AreEqual("LastCodePoint", Assert.Throws<ArgumentException>(() => new FontFallbackRule(10, 9, ["A"])).ParamName);
        Assert.AreEqual("Families", Assert.Throws<ArgumentNullException>(() => new FontFallbackRule(1, 2, null!)).ParamName);
        Assert.AreEqual("Families", Assert.Throws<ArgumentException>(() => new FontFallbackRule(1, 2, [])).ParamName);
        Assert.AreEqual("Families", Assert.Throws<ArgumentException>(() => new FontFallbackRule(1, 2, ["A", " "])).ParamName);
        Assert.AreEqual("Families", Assert.Throws<ArgumentNullException>(() => new FontFallbackRule(1, 2, [null!])).ParamName);
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontFallbackRule_FamiliesAreAnImmutableCopy()
    {
        List<string> families = ["A"];
        FontFallbackRule rule = new(1, 2, families);

        families.Add("B");

        Assert.AreEqual(1, rule.Families.Count);
        Assert.Throws<NotSupportedException>(() => ((IList<string>)rule.Families).Add("C"));
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontFallbackRule_With_CopiesAndValidatesEachProperty()
    {
        FontFallbackRule original = new(0x100, 0x1FF, ["A"]);

        FontFallbackRule copy = original with { Families = ["B", "C"] };

        AssertSequence(original.Families, "A");
        AssertSequence(copy.Families, "B", "C");
        Assert.AreEqual("FirstCodePoint", Assert.Throws<ArgumentOutOfRangeException>(() => original with { FirstCodePoint = -5 }).ParamName);
        Assert.AreEqual("Families", Assert.Throws<ArgumentException>(() => original with { Families = [] }).ParamName);
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontFallbackRule_With_ReversedRange_IsReportedByValidate()
    {
        FontFallbackRule original = new(0x100, 0x1FF, ["A"]);

        FontFallbackRule moved = original with { FirstCodePoint = 0x200, LastCodePoint = 0x2FF };
        FontFallbackRule reversed = original with { FirstCodePoint = 0x300 };

        moved.Validate();
        Assert.AreEqual("LastCodePoint", Assert.Throws<ArgumentException>(reversed.Validate).ParamName);
        Assert.AreEqual("FallbackRules", Assert.Throws<ArgumentException>(new FontOptions { FallbackRules = [reversed] }.Validate).ParamName);
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontFallbackRule_Equality_ComparesFamiliesByContent()
    {
        FontFallbackRule left = new(1, 5, ["A", "B"]);

        Assert.AreEqual(left, new FontFallbackRule(1, 5, ["A", "B"]));
        Assert.AreEqual(left.GetHashCode(), new FontFallbackRule(1, 5, ["A", "B"]).GetHashCode());
        Assert.AreNotEqual(left, new FontFallbackRule(1, 5, ["B", "A"]));
        Assert.AreNotEqual(left, new FontFallbackRule(1, 6, ["A", "B"]));
    }

    // FontOptions

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontOptions_Defaults_MatchTheSpecTable()
    {
        FontOptions options = new();

        Assert.AreEqual("Calibri", options.DefaultRegularFont);
        Assert.AreEqual("Yu Gothic", options.DefaultEastAsianFont);
        Assert.AreEqual("Segoe UI Symbol", options.DefaultSymbolFont);
        Assert.AreEqual("Hans", options.DefaultHanScript);
        Assert.IsTrue(options.UseBuiltInSubstitutions);
        Assert.IsTrue(options.UseBuiltInFallbacks);
        Assert.AreEqual(0, options.SubstitutionRules.Count);
        Assert.AreEqual(0, options.FallbackRules.Count);
        Assert.AreEqual(0, options.MathFallbackFonts.Count);
        Assert.AreEqual(new FontSources(), options.Sources);
        options.Validate();
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontOptions_Default_IsTheSameValidInstanceAndEqualToNew()
    {
        FontOptions first = FontOptions.Default;
        Assert.AreSame(first, FontOptions.Default);
        Assert.AreEqual(new FontOptions(), FontOptions.Default);
        FontOptions.Default.Validate();
    }

    [TestMethod]
    [Requirement("IR-LYT-005")]
    public void FontTypes_AreDeclaredInPrimitivesAndTheirOwnNamespace()
    {
        foreach (Type type in new[] { typeof(FontOptions), typeof(FontSources), typeof(FontSubstitutionRule), typeof(FontFallbackRule), typeof(FontSubstitutionCondition) })
        {
            Assert.AreEqual("PowerSharp.Primitives.Fonts", type.Namespace, type.Name);
            Assert.AreEqual("PowerSharp.Primitives", type.Assembly.GetName().Name, type.Name);
            Assert.IsTrue(type.IsPublic, type.Name);
        }

        foreach (Type type in new[] { typeof(FontOptions), typeof(FontSources), typeof(FontSubstitutionRule), typeof(FontFallbackRule) })
        {
            Assert.IsTrue(type.IsSealed, type.Name);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontOptions_With_CopiesAndLeavesTheOriginalUnchanged()
    {
        FontSubstitutionRule substitution = new("Arial", "Liberation Sans", FontSubstitutionCondition.Always);
        FontFallbackRule fallback = new(0x0370, 0x03FF, ["DejaVu Sans"]);
        FontOptions original = new();

        FontOptions copy = original with
        {
            Sources = new FontSources { Folders = ["fonts"], IncludeSystemFonts = false },
            SubstitutionRules = [substitution],
            FallbackRules = [fallback],
            UseBuiltInSubstitutions = false,
            UseBuiltInFallbacks = false,
            DefaultRegularFont = "Arial",
            DefaultEastAsianFont = "SimSun",
            DefaultSymbolFont = "Symbol",
            DefaultHanScript = "Hant",
            MathFallbackFonts = ["STIX Two Math"],
        };

        Assert.AreEqual(new FontOptions(), original);
        Assert.IsFalse(copy.Sources.IncludeSystemFonts);
        AssertSequence(copy.SubstitutionRules, substitution);
        AssertSequence(copy.FallbackRules, fallback);
        Assert.IsFalse(copy.UseBuiltInSubstitutions);
        Assert.IsFalse(copy.UseBuiltInFallbacks);
        Assert.AreEqual("Arial", copy.DefaultRegularFont);
        Assert.AreEqual("SimSun", copy.DefaultEastAsianFont);
        Assert.AreEqual("Symbol", copy.DefaultSymbolFont);
        Assert.AreEqual("Hant", copy.DefaultHanScript);
        AssertSequence(copy.MathFallbackFonts, "STIX Two Math");
        Assert.AreNotEqual(original, copy);
        copy.Validate();
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontOptions_ListsAreImmutableCopies()
    {
        List<FontSubstitutionRule> rules = [new FontSubstitutionRule("A", "B")];
        FontOptions options = new() { SubstitutionRules = rules };

        rules.Add(new FontSubstitutionRule("C", "D"));

        Assert.AreEqual(1, options.SubstitutionRules.Count);
        Assert.Throws<NotSupportedException>(() => ((IList<FontSubstitutionRule>)options.SubstitutionRules).Add(new FontSubstitutionRule("E", "F")));
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontOptions_Equality_ComparesRulesByContent()
    {
        FontOptions left = new() { SubstitutionRules = [new FontSubstitutionRule("A", "B")], FallbackRules = [new FontFallbackRule(1, 2, ["X"])] };
        FontOptions same = new() { SubstitutionRules = [new FontSubstitutionRule("A", "B")], FallbackRules = [new FontFallbackRule(1, 2, ["X"])] };

        Assert.AreEqual(left, same);
        Assert.AreEqual(left.GetHashCode(), same.GetHashCode());
        Assert.AreNotEqual(left, left with { SubstitutionRules = [] });
        Assert.AreNotEqual(left, left with { Sources = new FontSources { IncludeSystemFonts = false } });
        Assert.AreNotEqual(left, left with { DefaultHanScript = "Hant" });
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontOptions_InvalidValues_ThrowNamingTheProperty()
    {
        Assert.AreEqual("Sources", Assert.Throws<ArgumentNullException>(() => new FontOptions { Sources = null! }).ParamName);
        Assert.AreEqual("SubstitutionRules", Assert.Throws<ArgumentNullException>(() => new FontOptions { SubstitutionRules = null! }).ParamName);
        Assert.AreEqual("SubstitutionRules", Assert.Throws<ArgumentException>(() => new FontOptions { SubstitutionRules = [null!] }).ParamName);
        Assert.AreEqual("FallbackRules", Assert.Throws<ArgumentNullException>(() => new FontOptions { FallbackRules = null! }).ParamName);
        Assert.AreEqual("FallbackRules", Assert.Throws<ArgumentException>(() => new FontOptions { FallbackRules = [null!] }).ParamName);
        Assert.AreEqual("DefaultRegularFont", Assert.Throws<ArgumentNullException>(() => new FontOptions { DefaultRegularFont = null! }).ParamName);
        Assert.AreEqual("DefaultRegularFont", Assert.Throws<ArgumentException>(() => new FontOptions { DefaultRegularFont = "" }).ParamName);
        Assert.AreEqual("DefaultEastAsianFont", Assert.Throws<ArgumentException>(() => new FontOptions { DefaultEastAsianFont = "   " }).ParamName);
        Assert.AreEqual("DefaultSymbolFont", Assert.Throws<ArgumentException>(() => new FontOptions { DefaultSymbolFont = "\t" }).ParamName);
        Assert.AreEqual("MathFallbackFonts", Assert.Throws<ArgumentException>(() => new FontOptions { MathFallbackFonts = ["STIX", ""] }).ParamName);
        Assert.AreEqual("MathFallbackFonts", Assert.Throws<ArgumentNullException>(() => new FontOptions { MathFallbackFonts = null! }).ParamName);
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    [DataRow("")]
    [DataRow("Han")]
    [DataRow("Hanss")]
    [DataRow("H4ns")]
    [DataRow("Hänß")]
    public void FontOptions_InvalidHanScript_Throws(string script)
    {
        Assert.AreEqual("DefaultHanScript", Assert.Throws<ArgumentException>(() => new FontOptions { DefaultHanScript = script }).ParamName);
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void FontOptions_NullHanScript_Throws()
    {
        Assert.AreEqual("DefaultHanScript", Assert.Throws<ArgumentNullException>(() => new FontOptions { DefaultHanScript = null! }).ParamName);
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    [DataRow("Hans")]
    [DataRow("Hant")]
    [DataRow("Jpan")]
    public void FontOptions_ScriptCodes_AreAccepted(string script)
    {
        Assert.AreEqual(script, new FontOptions { DefaultHanScript = script }.DefaultHanScript);
    }
}
