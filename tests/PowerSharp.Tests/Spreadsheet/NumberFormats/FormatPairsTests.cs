// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.NumberFormats;

/// <summary>
/// Tests of the pair-file loader and of the pair files under <c>corpus/charts/numfmt/</c> (T16.24.01, TR-CHM-013): the format,
/// the categories, the consistency of every pair with the parser. The formatter tests of S16.24 run the pairs themselves.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FormatPairsTests
{
    private const string Sample =
        "# a comment\n"
        + "\n"
        + FormatPairs.Header + "\n"
        + "# ?/?\tn:1.5\t1900\tInvariant\tChart\t1 1/2\tspec-16-6.13.6\n"
        + "0\t-5\t1904\tInvariant\tCell\t-5\tws.xlsx!B2\r\n"
        + "@\tt:a\\tb\t1900\tde-DE\tChart\tx\\\\y\\n\tsrc\n"
        + "0\tb:TRUE\t1900\tInvariant\tChart\tTRUE\tsrc\n"
        + "0\te:#N/A\t1900\tInvariant\tChart\t#N/A\tsrc\n"
        + "0\tn:1e3\t1900\tInvariant\tChart\t\tsrc\n";

    [TestMethod]
    [Requirement("TR-CHM-013")]
    public void Parse_Sample_ReadsEveryFieldAndEscape()
    {
        IReadOnlyList<FormatPair> pairs = FormatPairs.Parse(Sample, "sample", "sample.tsv");

        Assert.HasCount(6, pairs);
        FormatPair first = pairs[0];
        Assert.AreEqual("# ?/?", first.Code);
        Assert.AreEqual(new FormatPairValue(FormatPairValueKind.Number, 1.5), first.Value);
        Assert.AreEqual(DateSystem.Excel1900, first.DateSystem);
        Assert.AreEqual("Invariant", first.Culture);
        Assert.AreEqual("Chart", first.Mode);
        Assert.AreEqual("1 1/2", first.Expected);
        Assert.AreEqual("spec-16-6.13.6", first.Source);
        Assert.AreEqual("sample", first.Category);
        Assert.AreEqual(4, first.Line);

        Assert.AreEqual(DateSystem.Excel1904, pairs[1].DateSystem);
        Assert.AreEqual("Cell", pairs[1].Mode);
        Assert.AreEqual(-5d, pairs[1].Value.Number);
        Assert.AreEqual("ws.xlsx!B2", pairs[1].Source);

        Assert.AreEqual(FormatPairValueKind.Text, pairs[2].Value.Kind);
        Assert.AreEqual("a\tb", pairs[2].Value.Text);
        Assert.AreEqual("x\\y\n", pairs[2].Expected);
        Assert.AreEqual("de-DE", pairs[2].Culture);

        Assert.AreEqual(new FormatPairValue(FormatPairValueKind.Boolean, Boolean: true), pairs[3].Value);
        Assert.AreEqual(new FormatPairValue(FormatPairValueKind.Error, Text: "#N/A"), pairs[4].Value);
        Assert.AreEqual(1000d, pairs[5].Value.Number);
        Assert.IsEmpty(pairs[5].Expected);
    }

    [TestMethod]
    [Requirement("TR-CHM-013")]
    public void Escape_RoundTripsThroughTheLoader()
    {
        string text = "a\tb\nc\rd\\e f ";
        string line = "0\tt:" + FormatPairs.Escape(text) + "\t1900\tInvariant\tChart\t" + FormatPairs.Escape(text) + "\tsrc";

        IReadOnlyList<FormatPair> pairs = FormatPairs.Parse(FormatPairs.Header + "\n" + line, "x", "x.tsv");

        Assert.AreEqual(text, pairs[0].Value.Text);
        string shown = pairs[0].Expected;
        Assert.AreEqual(text, shown);
    }

    [TestMethod]
    [Requirement("TR-CHM-013")]
    [DataRow("0\tn:1\t1900\tInvariant\tChart\t1", "expected 7")]
    [DataRow("0\tn:1\t1900\tInvariant\tChart\t1\tsrc\textra", "expected 7")]
    [DataRow("0\tn:1\t1950\tInvariant\tChart\t1\tsrc", "date_system")]
    [DataRow("0\tn:1\t1900\tInvariant\tFast\t1\tsrc", "mode")]
    [DataRow("0\tn:1\t1900\t\tChart\t1\tsrc", "culture")]
    [DataRow("0\tn:1\t1900\tInvariant\tChart\t1\t", "source")]
    [DataRow("0\tn:abc\t1900\tInvariant\tChart\t1\tsrc", "value")]
    [DataRow("0\tn:NaN\t1900\tInvariant\tChart\t1\tsrc", "value")]
    [DataRow("0\tb:yes\t1900\tInvariant\tChart\t1\tsrc", "boolean")]
    [DataRow("0\tn:1\t1900\tInvariant\tChart\t1\\x\tsrc", "escape")]
    [DataRow("0\tn:1\t1900\tInvariant\tChart\t1\\\tsrc", "escape")]
    public void Parse_MalformedLine_ThrowsWithFileAndLine(string line, string reason)
    {
        FormatException error = Assert.Throws<FormatException>(() => FormatPairs.Parse("# c\n" + FormatPairs.Header + "\n" + line + "\n", "x", "bad.tsv"));

        StringAssert.StartsWith(error.Message, "bad.tsv:3:");
        StringAssert.Contains(error.Message, reason);
    }

    [TestMethod]
    [Requirement("TR-CHM-013")]
    public void Parse_WrongOrMissingHeader_Throws()
    {
        Assert.Throws<FormatException>(() => FormatPairs.Parse("code\tvalue\n0\tn:1\n", "x", "x.tsv"));
        Assert.Throws<FormatException>(() => FormatPairs.Parse("# only comments\n", "x", "x.tsv"));
        Assert.Throws<FormatException>(() => FormatPairs.Parse(string.Empty, "x", "x.tsv"));
    }

    // ---- The files of the repository ----

    [TestMethod]
    [Requirement("TR-CHM-013")]
    public void Files_CoverEveryCategoryOfTheSuite()
    {
        string[] required =
        [
            "numeric", "rounding", "sections", "conditions", "colors", "general-chart", "general-cell", "scientific",
            "fractions", "dates-1900", "dates-1904", "elapsed", "invalid", "text", "locale",
        ];
        IReadOnlyList<FormatPair> pairs = FormatPairs.LoadAll();

        foreach (string category in required)
        {
            Assert.IsGreaterThanOrEqualTo(8, pairs.Count(p => p.Category == category), "category " + category);
        }

        Assert.IsGreaterThanOrEqualTo(400, pairs.Count);
    }

    [TestMethod]
    [Requirement("TR-CHM-013")]
    public void Files_HaveNoDuplicateContexts()
    {
        foreach (IGrouping<string, FormatPair> file in FormatPairs.LoadAll().GroupBy(p => p.File))
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (FormatPair pair in file)
            {
                string key = string.Join(
                    '\u0001',
                    pair.Code,
                    pair.Value.Kind,
                    pair.Value.Number.ToString("R", CultureInfo.InvariantCulture),
                    pair.Value.Text,
                    pair.Value.Boolean,
                    pair.DateSystem,
                    pair.Culture,
                    pair.Mode);
                Assert.IsTrue(seen.Add(key), "duplicate pair " + pair.Name);
            }
        }
    }

    [TestMethod]
    [Requirement("TR-CHM-013")]
    public void Files_CodesParseAsTheirCategoryExpects()
    {
        foreach (FormatPair pair in FormatPairs.LoadAll())
        {
            var code = NumberFormatCode.Parse(pair.Code);
            if (pair.Category == "invalid")
            {
                Assert.IsNotEmpty(code.Errors, "an invalid-category code must be invalid: " + pair.Name);
                string general = pair.Value.Kind == FormatPairValueKind.Number ? pair.Value.Number.ToString("R", CultureInfo.InvariantCulture) : pair.Value.Text ?? string.Empty;
                string shown = pair.Expected;
                Assert.AreEqual(general, shown, pair.Name);
            }
            else
            {
                Assert.IsEmpty(code.Errors, pair.Name + " must be a valid code: " + string.Join(" | ", code.Errors));
            }
        }
    }

    [TestMethod]
    [Requirement("TR-CHM-013")]
    public void Files_ContextsMatchTheirCategory()
    {
        foreach (FormatPair pair in FormatPairs.LoadAll())
        {
            switch (pair.Category)
            {
                case "dates-1904":
                    Assert.AreEqual(DateSystem.Excel1904, pair.DateSystem, pair.Name);
                    break;
                case "general-cell":
                    Assert.AreEqual("Cell", pair.Mode, pair.Name);
                    Assert.IsTrue(NumberFormatCode.Parse(pair.Code).IsGeneral, pair.Name);
                    break;
                case "general-chart":
                    Assert.AreEqual("Chart", pair.Mode, pair.Name);
                    Assert.IsTrue(NumberFormatCode.Parse(pair.Code).IsGeneral, pair.Name);
                    break;
                case "scientific":
                    Assert.IsTrue(pair.Code.Contains('E', StringComparison.OrdinalIgnoreCase), pair.Name);
                    break;
                case "fractions":
                    Assert.IsTrue(pair.Code.Contains('/', StringComparison.Ordinal), pair.Name);
                    break;
                case "elapsed":
                    Assert.IsTrue(pair.Code.Contains('[', StringComparison.Ordinal), pair.Name);
                    break;
                case "dates-1900":
                    Assert.AreEqual(DateSystem.Excel1900, pair.DateSystem, pair.Name);
                    break;
                default:
                    break;
            }

            if (pair.Category is "dates-1900" or "dates-1904" or "elapsed")
            {
                Assert.IsTrue(NumberFormatCode.Parse(pair.Code).IsDateTime, pair.Name);
            }
        }
    }

    [TestMethod]
    [Requirement("TR-CHM-013")]
    public void Files_AreTextWithoutBomAndEndInANewline()
    {
        foreach (string path in System.IO.Directory.GetFiles(FormatPairs.Directory, "*.tsv"))
        {
            byte[] bytes = File.ReadAllBytes(path);
            Assert.IsGreaterThan(0, bytes.Length, path);
            Assert.IsFalse(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "BOM in " + path);
            Assert.AreEqual((byte)'\n', bytes[^1], path);
            Assert.IsFalse(Array.IndexOf(bytes, (byte)'\r') >= 0, "CR in " + path);
        }
    }
}
