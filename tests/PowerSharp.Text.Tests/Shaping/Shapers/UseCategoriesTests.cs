// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Unicode;
using PowerSharp.UnicodeGen;

namespace PowerSharp.Text.Tests.Shaping.Shapers;

/// <summary>
/// The character classes of the Universal Shaping Engine (T12.08.06, FR-LYT-175) against the generator, tools/UnicodeGen/UseCategoriesGen.cs,
/// run on the committed UCD and the committed data files of the Microsoft specification (eng/opentype/use/), and the generator's rules on
/// small inputs.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Slow)]
public sealed class UseCategoriesTests
{
    private static UcdDataSet? s_data;

    private static UcdDataSet Data => s_data ??= LoadCommittedUcd();

    [TestMethod]
    [Requirement("FR-LYT-175")]
    [Timeout(TestTimeouts.Slow)]
    public void GeneratedFile_IsWhatTheGeneratorWritesFromTheCommittedData()
    {
        string root = RepositoryRoot();

        GeneratedFile generated = UseCategoriesGenerator.Generate(Data, root);

        string committed = File.ReadAllText(Path.Combine(root, UseCategoriesGenerator.OutputPath.Replace('/', Path.DirectorySeparatorChar)), Encoding.UTF8);
        Assert.AreEqual(committed.ReplaceLineEndings("\n"), generated.Content.ReplaceLineEndings("\n"));
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    [Timeout(TestTimeouts.Slow)]
    public void EveryCodePoint_HasTheClassOfTheGeneratorOrOfTheUcdDerivation()
    {
        string root = RepositoryRoot();
        UseCategoryTable table = UseCategoriesGenerator.Build(
            Data,
            UseCategoriesGenerator.ParseOverrides(File.ReadAllText(Path.Combine(root, UseCategoriesGenerator.SyllabicPath), Encoding.UTF8), UseCategoriesGenerator.SyllabicPath),
            UseCategoriesGenerator.ParseOverrides(File.ReadAllText(Path.Combine(root, UseCategoriesGenerator.PositionalPath), Encoding.UTF8), UseCategoriesGenerator.PositionalPath),
            UseCategoriesGenerator.ParseScripts(File.ReadAllText(Path.Combine(root, UseCategoriesGenerator.ScriptsPath), Encoding.UTF8)),
            UseCategoriesGenerator.ParseInvalidClusters(File.ReadAllText(Path.Combine(root, UseCategoriesGenerator.InvalidClusterPath), Encoding.UTF8)));
        int mismatches = 0;
        var first = new StringBuilder();

        for (int codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            if (codePoint is >= 0xD800 and <= 0xDFFF)
            {
                continue;
            }

            string expected = table.Categories.TryGetValue(codePoint, out string? category)
                ? UnicodeTableGenerator.ToIdentifier(category)
                : UnicodeData.GetUseCategory(codePoint).ToString();
            string actual = UseCategories.Get(codePoint).ToString();
            if (expected != actual && mismatches++ < 10)
            {
                first.Append(System.Globalization.CultureInfo.InvariantCulture, $"U+{codePoint:X4} {expected} != {actual}; ");
            }
        }

        Assert.AreEqual(0, mismatches, first.ToString());
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    public void EveryClassOfTheUnicodeTables_MapsToTheClassOfTheSameName()
    {
        foreach (UcdUseCategory category in Enum.GetValues<UcdUseCategory>())
        {
            Assert.AreEqual(category.ToString(), UseCategories.FromUnicodeTables(category).ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    [DataRow("Vowel", "Left_And_Right", "Mc", "Vowel_Pre", DisplayName = "a pre-base part comes first")]
    [DataRow("Vowel_Mod", "Top_And_Right", "Mn", "Vowel_Mod_Above", DisplayName = "top before right")]
    [DataRow("Cons_Med", "Bottom_And_Right", "Mc", "Cons_Med_Below", DisplayName = "bottom before right")]
    [DataRow("Vowel", "Overstruck", "Mn", "Vowel_Below", DisplayName = "overstruck counts as bottom")]
    [DataRow("Vowel_Mod", "NA", "Mn", "Vowel_Mod_Above", DisplayName = "a non-spacing mark without a position is above")]
    [DataRow("Vowel_Mod", "NA", "Mc", "Vowel_Mod_Post", DisplayName = "a spacing mark without a position is post-base")]
    [DataRow("Cons_Mod", "Right", "Mc", "Cons_Mod_Above", DisplayName = "a consonant modifier has above and below only")]
    [DataRow("Cons_Final", "Left", "Mc", "Cons_Final_Post", DisplayName = "a final has no pre-base subclass")]
    [DataRow("Base", "Left", "Lo", "Base", DisplayName = "other classes do not change")]
    public void ResolvePosition_GivesAClassWithoutAPositionTheFirstCardinalPosition(string category, string positional, string generalCategory, string expected)
    {
        Assert.AreEqual(expected, UseCategoriesGenerator.ResolvePosition(category, positional, generalCategory));
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    public void DeriveCategory_GivesTheExtendedValuesTheirClasses()
    {
        Assert.AreEqual("Hieroglyph", UseCategoriesGenerator.DeriveCategory(0x13000, "Lo", "Egyp", "U", "Hieroglyph", "NA"));
        Assert.AreEqual("Hieroglyph_Segment_Begin", UseCategoriesGenerator.DeriveCategory(0x005B, "Ps", "Zyyy", "U", "Hieroglyph_Mark_Begin", "NA"));
        Assert.AreEqual("Cons_Final_Mod", UseCategoriesGenerator.DeriveCategory(0x1C36, "Mn", "Lepc", "U", "Consonant_Final_Modifier", "Top"));
        Assert.AreEqual("Reserved", UseCategoriesGenerator.DeriveCategory(0x0378, "Cn", "Zzzz", "U", "Consonant", "NA"));
        Assert.AreEqual("Variation_Selector", UseCategoriesGenerator.DeriveCategory(0xFE00, "Mn", "Zinh", "T", "Modifying_Letter", "NA"));
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    public void ParseOverrides_ReadsRangesAndValuesAndRejectsDamagedLines()
    {
        List<UseOverride> parsed = UseCategoriesGenerator.ParseOverrides("# header\n0F71 ; Nukta # comment\n13000..1342F ; Hieroglyph\n\n", "test");

        Assert.HasCount(2, parsed);
        Assert.AreEqual(new UseOverride(0x0F71, 0x0F71, "Nukta"), parsed[0]);
        Assert.AreEqual(new UseOverride(0x13000, 0x1342F, "Hieroglyph"), parsed[1]);
        Assert.ThrowsExactly<InvalidDataException>(() => UseCategoriesGenerator.ParseOverrides("0F71\n", "test"));
        Assert.ThrowsExactly<InvalidDataException>(() => UseCategoriesGenerator.ParseOverrides("0F72..0F71 ; Nukta\n", "test"));
        Assert.ThrowsExactly<InvalidDataException>(() => UseCategoriesGenerator.ParseOverrides("0F71 ; Nukta\n0F71 ; Bindu\n", "test"));
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    public void ParseInvalidClustersAndScripts_ReadTheirFormats()
    {
        List<int[]> sequences = UseCategoriesGenerator.ParseInvalidClusters("0905 093E; # comment\n0A85 0ABE 0AC5;\n");
        List<UseScript> scripts = UseCategoriesGenerator.ParseScripts("# name\ttag\nBalinese\tbali\nN'Ko\tnko\n");

        int[] first = [0x0905, 0x093E];
        int[] second = [0x0A85, 0x0ABE, 0x0AC5];
        CollectionAssert.AreEqual(first, sequences[0]);
        CollectionAssert.AreEqual(second, sequences[1]);
        Assert.AreEqual(new UseScript("N'Ko", "nko "), scripts[1]);
        Assert.ThrowsExactly<InvalidDataException>(() => UseCategoriesGenerator.ParseInvalidClusters("0905;\n"));
        Assert.ThrowsExactly<InvalidDataException>(() => UseCategoriesGenerator.ParseScripts("Balinese\tBALI\n"));
        Assert.ThrowsExactly<InvalidDataException>(() => UseCategoriesGenerator.ParseScripts("Balinese\tbali\nBalinese again\tbali\n"));
    }

    [TestMethod]
    [Requirement("FR-LYT-175")]
    public void CheckPinned_RejectsAFileThatIsNotThePinnedRelease()
    {
        Assert.ThrowsExactly<InvalidDataException>(() => UseCategoriesGenerator.CheckPinned(UseCategoriesGenerator.SyllabicPath, "0F71 ; Nukta\n"));
    }

    private static UcdDataSet LoadCommittedUcd()
    {
        string directory = Path.Combine(RepositoryRoot(), "eng", "unicode");
        var manifest = UcdManifest.Parse(File.ReadAllText(Path.Combine(directory, "versions.json"), Encoding.UTF8));
        return UcdDataSet.Load(Path.Combine(directory, manifest.Current), manifest.Find(manifest.Current)!);
    }

    private static string RepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
    }
}
