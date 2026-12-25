// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Unicode;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Tests.Unicode.LineBreaking;

namespace PowerSharp.Text.Tests.Shaping;

/// <summary>
/// ISO 15924 to OpenType script tags and BCP 47 to OpenType language system tags (T12.04.02, FR-LYT-144).
/// </summary>
/// <remarks>
/// The expected script codes come from <c>PropertyValueAliases.txt</c> of eng/unicode/17.0.0, read here; the expected script tags from
/// the OpenType script tag registry and the expected language system tags from the OpenType language system tag registry with the
/// ISO 639 relations of <c>eng/opentype</c>, looked up by hand and written as literals.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class OpenTypeTagMappingTests
{
    [TestMethod]
    [Requirement("FR-LYT-144")]
    public void ScriptTag_FromScript_IsTheIso15924CodeOfEveryUnicodeScript()
    {
        string path = Path.Combine(LineBreakConformanceTests.RepositoryRoot(), "eng", "unicode", "17.0.0", "PropertyValueAliases.txt");
        var codes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in File.ReadLines(path))
        {
            string[] fields = line.Split('#')[0].Split(';', StringSplitOptions.TrimEntries);
            if (fields.Length >= 3 && fields[0] == "sc")
            {
                codes[fields[2].Replace("_", string.Empty, StringComparison.Ordinal)] = fields[1];
            }
        }

        UnicodeScript[] scripts = Enum.GetValues<UnicodeScript>();
        Assert.HasCount(175, scripts);
        foreach (UnicodeScript script in scripts)
        {
            Assert.IsTrue(codes.TryGetValue(script.ToString(), out string? code), script.ToString());
            Assert.AreEqual(code, ScriptTag.FromScript(script).Code, script.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-144")]
    [DataRow("Latn", "latn")]
    [DataRow("Cyrl", "cyrl")]
    [DataRow("Arab", "arab")]
    [DataRow("Hebr", "hebr")]
    [DataRow("Deva", "dev2,deva")]
    [DataRow("Beng", "bng2,beng")]
    [DataRow("Gujr", "gjr2,gujr")]
    [DataRow("Guru", "gur2,guru")]
    [DataRow("Knda", "knd2,knda")]
    [DataRow("Mlym", "mlm2,mlym")]
    [DataRow("Orya", "ory2,orya")]
    [DataRow("Taml", "tml2,taml")]
    [DataRow("Telu", "tel2,telu")]
    [DataRow("Mymr", "mym2,mymr")]
    [DataRow("Hira", "kana")]
    [DataRow("Kana", "kana")]
    [DataRow("Laoo", "lao ")]
    [DataRow("Nkoo", "nko ")]
    [DataRow("Vaii", "vai ")]
    [DataRow("Yiii", "yi  ")]
    [DataRow("Hani", "hani")]
    [DataRow("Hans", "hani")]
    [DataRow("Hang", "hang")]
    [DataRow("Zmth", "math")]
    [DataRow("Zyyy", "")]
    [DataRow("Zinh", "")]
    [DataRow("Zzzz", "")]
    public void ScriptTag_MapsToOpenTypeScriptTags(string code, string expected)
    {
        IReadOnlyList<OpenTypeTag> tags = ScriptTag.Parse(code).GetOpenTypeTags();

        CollectionAssert.AreEqual(Split(expected), tags.Select(static t => t.ToString()).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-144")]
    public void ScriptTag_ParseAndEquality()
    {
        Assert.AreEqual(ScriptTag.Parse("Latn"), ScriptTag.Parse("lATN"));
        Assert.AreEqual("Latn", ScriptTag.Parse("LATN").Code);
        Assert.AreEqual("Latn", ScriptTag.FromScript(UnicodeScript.Latin).ToString());
        Assert.IsTrue(ScriptTag.Parse("Deva") == ScriptTag.FromScript(UnicodeScript.Devanagari));
        Assert.IsTrue(ScriptTag.Parse("Deva") != ScriptTag.Parse("Beng"));
        Assert.AreEqual(ScriptTag.Parse("Deva").GetHashCode(), ScriptTag.Parse("deva").GetHashCode());
        Assert.IsTrue(default(ScriptTag).IsUnspecified);
        Assert.IsNull(ScriptTag.Unspecified.Code);
        Assert.AreEqual(string.Empty, ScriptTag.Unspecified.ToString());
        Assert.IsEmpty(ScriptTag.Unspecified.GetOpenTypeTags());
        Assert.IsFalse(ScriptTag.TryParse("Lat", out ScriptTag none));
        Assert.IsTrue(none.IsUnspecified);
        Assert.IsFalse(ScriptTag.TryParse("La1n", out _));
        Assert.IsFalse(ScriptTag.TryParse(null, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => ScriptTag.Parse(null!));
        Assert.ThrowsExactly<ArgumentException>(() => ScriptTag.Parse("Latin"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ScriptTag.FromScript((UnicodeScript)175));
    }

    [TestMethod]
    [Requirement("FR-LYT-144")]
    [DataRow("tr", "TRK ")]
    [DataRow("tr-TR", "TRK ")]
    [DataRow("TR_tr", "TRK ")]
    [DataRow("sr", "SRB ")]
    [DataRow("sr-Latn-RS", "SRB ")]
    [DataRow("cnr", "SRB ")]
    [DataRow("de-DE", "DEU ")]
    [DataRow("en-US", "ENG ")]
    [DataRow("he", "IWR ")]
    [DataRow("iw", "IWR ")]
    [DataRow("ar-EG", "ARA ")]
    [DataRow("arb", "ARA ")]
    [DataRow("fa", "FAR ")]
    [DataRow("ms", "MLY ")]
    [DataRow("hi", "HIN ")]
    [DataRow("mr", "MAR ")]
    [DataRow("nb", "NOR ")]
    [DataRow("no", "NOR ")]
    [DataRow("nn", "NYN ")]
    [DataRow("ja", "JAN ")]
    [DataRow("ko", "KOR ,KOH ")]
    [DataRow("el", "ELL ")]
    [DataRow("el-GR", "ELL ")]
    [DataRow("el-polyton", "PGR ,ELL ")]
    [DataRow("el-GR-Polyton", "PGR ,ELL ")]
    [DataRow("el-x-polyton", "ELL ")]
    [DataRow("ka", "KAT ")]
    [DataRow("ka-Geok", "KGE ,KAT ")]
    [DataRow("zh", "ZHS ")]
    [DataRow("zh-CN", "ZHS ")]
    [DataRow("zh-Hans", "ZHS ")]
    [DataRow("zh-Hans-HK", "ZHS ")]
    [DataRow("zh-Hant", "ZHT ")]
    [DataRow("zh-TW", "ZHT ")]
    [DataRow("zh-HK", "ZHH ,ZHT ")]
    [DataRow("zh-Hant-HK", "ZHH ,ZHT ")]
    [DataRow("zh-MO", "ZHTM,ZHH ,ZHT ")]
    [DataRow("yue", "ZHH ,ZHT ")]
    [DataRow("zh-yue", "ZHH ,ZHT ")]
    [DataRow("cmn-Hant", "ZHT ")]
    [DataRow("de-x-tr", "DEU ")]
    [DataRow("x-private", "")]
    [DataRow("i-klingon", "")]
    [DataRow("123", "")]
    [DataRow("qqq", "")]
    public void LanguageSystemTag_FromLanguage_MapsThroughTheRegistry(string language, string expected)
    {
        var tag = LanguageSystemTag.FromLanguage(language);

        CollectionAssert.AreEqual(Split(expected), tag.GetOpenTypeTags().Select(static t => t.ToString()).ToArray());
        Assert.AreEqual(expected.Length == 0, tag.IsDefault);
        Assert.AreEqual(language, tag.Language);
    }

    [TestMethod]
    [Requirement("FR-LYT-144")]
    public void LanguageSystemTag_DefaultAndEquality()
    {
        Assert.IsTrue(LanguageSystemTag.FromLanguage(null).IsDefault);
        Assert.IsTrue(LanguageSystemTag.FromLanguage("  ").IsDefault);
        Assert.IsNull(LanguageSystemTag.Default.Language);
        Assert.AreEqual("dflt", LanguageSystemTag.Default.ToString());
        Assert.AreEqual(LanguageSystemTag.Default, LanguageSystemTag.FromOpenTypeTag(OpenTypeTag.Create("dflt")));
        Assert.AreEqual(LanguageSystemTag.FromLanguage("tr"), LanguageSystemTag.FromOpenTypeTag(OpenTypeTag.Create("TRK")));
        Assert.IsTrue(LanguageSystemTag.FromLanguage("tr") == LanguageSystemTag.FromLanguage("tr-CY"));
        Assert.IsTrue(LanguageSystemTag.FromLanguage("tr") != LanguageSystemTag.FromLanguage("de"));
        Assert.AreEqual(LanguageSystemTag.FromLanguage("he").GetHashCode(), LanguageSystemTag.FromLanguage("iw").GetHashCode());
        Assert.AreEqual(LanguageSystemTag.Default, LanguageSystemTag.FromLanguage("x-private"));
        Assert.AreEqual("TRK ", LanguageSystemTag.FromOpenTypeTag(OpenTypeTag.Create("TRK")).ToString());
        Assert.AreEqual("tr-TR", LanguageSystemTag.FromLanguage(" tr-TR ").Language);
    }

    [TestMethod]
    [Requirement("FR-LYT-144")]
    public void LanguageSystemTags_GeneratedTable_CoversTheRegistry()
    {
        // Every code a registry row lists finds the tag of that row through the binary search over the generated keys.
        string path = Path.Combine(LineBreakConformanceTests.RepositoryRoot(), "eng", "opentype", "language-tags.tsv");
        int rows = File.ReadLines(path).Count(static line => line.Length > 0 && line[0] != '#');
        Assert.AreEqual(LanguageSystemTags.RegisteredTagCount, rows);
        foreach (string line in File.ReadLines(path).Where(static line => line.Length > 0 && line[0] != '#'))
        {
            string[] fields = line.Split('\t');
            foreach (string code in fields[1].Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                uint tag = OpenTypeTag.Create(fields[0]).Value;
                Assert.IsTrue(LanguageSystemTags.Find(code).Contains(tag), code + " -> " + fields[0]);
            }
        }
    }

    private static string[] Split(string expected)
    {
        return expected.Length == 0 ? [] : expected.Split(',');
    }
}
