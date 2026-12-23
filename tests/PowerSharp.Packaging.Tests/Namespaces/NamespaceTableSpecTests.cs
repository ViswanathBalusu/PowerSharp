// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Packaging.Tests.Namespaces;

/// <summary>
/// The namespace table of the code against the table of the specification (T06.08.05, FR-PKG-309): the table of spec 06 section 6.9 is parsed out of
/// the Markdown at test time and compared row by row with <see cref="OoxmlNamespaces.Table"/>, and every <c>docs/spec/*.md</c> chapter is scanned
/// for Strict and Transitional vocabulary URIs, each of which must be in the table and be paired only with its counterpart. The checks are plain
/// functions over text, so that fixture chapters (a URI missing from the table, a mismatched pair, a table that differs from the code) prove
/// that each of them fails.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-309")]
public sealed partial class NamespaceTableSpecTests
{
    private const string StrictHost = "http://purl.oclc.org/";
    private const string TransitionalHost = "http://schemas.openxmlformats.org/";
    private const string TransitionalRelationshipPrefix = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string StrictRelationshipPrefix = "http://purl.oclc.org/ooxml/officeDocument/relationships/";

    // The relationship types whose names differ in the two classes: the schemas spell them in dashed words in Transitional and in camel case in Strict.
    // The pattern row of the table says only <name>, so these two are not in the specification (reported as a gap of spec 06 section 6.9).
    private static readonly (string Strict, string Transitional)[] s_renamedRelationshipTypes =
    [
        ("extendedProperties", "extended-properties"),
        ("customProperties", "custom-properties"),
    ];

    // URIs of the vocabularies that are not in the table and are not namespaces that PowerSharp maps; each has a reason.
    private static readonly (string Prefix, string Reason)[] s_excluded =
    [
        ("http://schemas.openxmlformats.org/package/2006/", "OPC namespaces and relationship types are the same in both classes (spec 06 section 6.9)"),
        ("http://schemas.openxmlformats.org/markup-compatibility/2006", "the markup-compatibility namespace is the same in both classes"),
        ("http://schemas.openxmlformats.org/officedocument/2006/relationships/metadata/core-properties", "the lower-case early-producer variant of the OPC core-properties relationship type that readers accept (spec 06 section 6.6)"),
    ];

    // Transitional URIs that spec chapters name as values of a:graphicData@uri. They are identifiers of the content of a graphic frame, not
    // namespaces of the table; whether the Strict form of each is a different URI is not decided in spec 06 section 6.9 (reported as a gap).
    private static readonly string[] s_graphicDataUris =
    [
        "http://schemas.openxmlformats.org/drawingml/2006/table",
        "http://schemas.openxmlformats.org/drawingml/2006/compatibility",
        "http://schemas.openxmlformats.org/presentationml/2006/ole",

        // The Strict forms of the OLE one: PowerPoint writes the first and refuses the second (spec 06 open question 11).
        "http://purl.oclc.org/ooxml/officeDocument/oleObject",
        "http://purl.oclc.org/ooxml/presentationml/ole",
    ];

    // A URI in Markdown ends at white space, a backtick, a quote, a bracket, a bar, a comma, a semicolon or an ellipsis.
    [GeneratedRegex(@"http://(?:purl\.oclc\.org/ooxml|schemas\.openxmlformats\.org)/[^\s`'""()\[\]|,;…]*", RegexOptions.CultureInvariant)]
    private static partial Regex UriPattern();

    // ---- the real specification -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void SpecTable_EqualsTheTableOfTheCode_RowByRow()
    {
        string markdown = ReadChapter("06-packaging.md");

        List<string> problems = SpecNamespaceTable.Compare(SpecNamespaceTable.Parse(markdown), OoxmlNamespaces.Table);

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    [TestMethod]
    public void SpecTable_HasAtLeastTheRowsThatTheFormatChaptersNeed()
    {
        // SR-PPTX-004 (chapter 21): the PresentationML, DrawingML, relationships, math, variant-types and properties namespaces come from chapter 06's table.
        string chapter21 = ReadChapter("21-pptx-io.md");
        string row = chapter21.Split('\n').Single(static line => line.StartsWith("| SR-PPTX-004 ", StringComparison.Ordinal));
        var table = SpecNamespaceTable.Parse(ReadChapter("06-packaging.md"));
        (string Mention, string Vocabulary)[] needs =
        [
            ("PresentationML", "PresentationML"),
            ("DrawingML", "DrawingML main"),
            ("relationships", "Relationships (in markup)"),
            ("math", "Math"),
            ("variant-types", "docPropsVTypes"),
            ("properties", "Extended properties"),
            ("properties", "Custom properties"),
        ];

        foreach ((string mention, string vocabulary) in needs)
        {
            Assert.Contains(mention, row, $"SR-PPTX-004 mentions {mention}");
            Assert.IsTrue(table.Rows.Any(r => r.Vocabulary == vocabulary), $"the table has the row {vocabulary}");
        }

        Assert.IsTrue(table.Rows.All(static r => OoxmlNamespaces.IsStrictFamily(r.Strict)));
    }

    [TestMethod]
    public void SpecTable_RelationshipTypePatternRow_MatchesThePrefixesOfTheCode()
    {
        var table = SpecNamespaceTable.Parse(ReadChapter("06-packaging.md"));

        Assert.AreEqual(TransitionalRelationshipPrefix + "<name>", table.RelationshipTypePattern.Transitional);
        Assert.AreEqual(StrictRelationshipPrefix + "<name>", table.RelationshipTypePattern.Strict);
        Assert.AreEqual(OoxmlNamespaces.TransitionalRelationshipTypePrefix + "<name>", table.RelationshipTypePattern.Transitional);
        Assert.AreEqual(OoxmlNamespaces.StrictRelationshipTypePrefix + "<name>", table.RelationshipTypePattern.Strict);

        // The code maps a type by the pattern: the prefix is replaced and the name is kept (apart from the two renamed types).
        Assert.AreEqual(StrictRelationshipPrefix + "slide", OoxmlNamespaces.ToStrictRelationshipType(TransitionalRelationshipPrefix + "slide"));
        Assert.AreEqual(TransitionalRelationshipPrefix + "slide", OoxmlNamespaces.ToTransitionalRelationshipType(StrictRelationshipPrefix + "slide"));
        foreach ((string strict, string transitional) in s_renamedRelationshipTypes)
        {
            Assert.AreEqual(StrictRelationshipPrefix + strict, OoxmlNamespaces.ToStrictRelationshipType(TransitionalRelationshipPrefix + transitional));
            Assert.AreEqual(TransitionalRelationshipPrefix + transitional, OoxmlNamespaces.ToTransitionalRelationshipType(StrictRelationshipPrefix + strict));
        }
    }

    [TestMethod]
    public void EveryChapter_NamesOnlyUrisOfTheTable_PairedWithTheirCounterparts()
    {
        string folder = Path.Combine(Corpus.Default.RepositoryRoot, "docs", "spec");
        var table = SpecNamespaceTable.Parse(ReadChapter("06-packaging.md"));
        string[] chapters = [.. Directory.EnumerateFiles(folder, "*.md", SearchOption.TopDirectoryOnly).Order(StringComparer.Ordinal)];
        Assert.IsGreaterThanOrEqualTo(42, chapters.Length, "the chapters 00 to 41 and the README");

        List<string> problems = [];
        foreach (string chapter in chapters)
        {
            problems.AddRange(CheckChapter(Path.GetFileName(chapter), File.ReadAllText(chapter), table));
        }

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    [TestMethod]
    public void Chapter21_NamesItsStrictUrisThroughTheTable()
    {
        // SR-PPTX-004 and the relationship-type paragraph of chapter 21 hold the Strict form of the odr: types.
        string text = ReadChapter("21-pptx-io.md");
        var table = SpecNamespaceTable.Parse(ReadChapter("06-packaging.md"));

        Assert.Contains(StrictRelationshipPrefix + "x", text);
        Assert.IsEmpty(CheckChapter("21-pptx-io.md", text, table));
    }

    // ---- fixtures: each check fails when it should ---------------------------------------------------------------------------------------------

    [TestMethod]
    public void Fixture_AGoodChapter_PassesAndAllowsPatternsExcludedAndGraphicDataUris()
    {
        var table = SpecNamespaceTable.Parse(ReadChapter("06-packaging.md"));
        const string Chapter =
            "# Fixture\n\n" +
            "`p` = `http://schemas.openxmlformats.org/presentationml/2006/main` (Strict: `http://purl.oclc.org/ooxml/presentationml/main`).\n" +
            "Types `…/relationships/x` mean `http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide` (Strict `http://purl.oclc.org/ooxml/officeDocument/relationships/slide`).\n" +
            "The type `http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties` is `http://purl.oclc.org/ooxml/officeDocument/relationships/extendedProperties` in Strict.\n" +
            "Only a Strict one: `http://purl.oclc.org/ooxml/drawingml/chart`.\n" +
            "Only a Transitional one: http://schemas.openxmlformats.org/drawingml/2006/chartDrawing.\n" +
            "OPC: `http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail` and `http://schemas.openxmlformats.org/markup-compatibility/2006`.\n" +
            "A table: `graphicData@uri` = `http://schemas.openxmlformats.org/drawingml/2006/table`.\n" +
            "A Microsoft one is not a vocabulary of the table: `http://schemas.microsoft.com/office/powerpoint/2010/main`.\n" +
            "At the end of a sentence: see `http://purl.oclc.org/ooxml/officeDocument/math`.\n";

        Assert.IsEmpty(CheckChapter("fixture.md", Chapter, table));
    }

    [TestMethod]
    public void Fixture_AStrictUriThatIsNotInTheTable_Fails()
    {
        var table = SpecNamespaceTable.Parse(ReadChapter("06-packaging.md"));

        List<string> problems = CheckChapter("99-fixture.md", "Line one.\nThe Strict `http://purl.oclc.org/ooxml/drawingml/frobnicate` is new.\n", table);

        Assert.HasCount(1, problems);
        StringAssert.Contains(problems[0], "99-fixture.md:2");
        StringAssert.Contains(problems[0], "http://purl.oclc.org/ooxml/drawingml/frobnicate");
        StringAssert.Contains(problems[0], "not in the table");
    }

    [TestMethod]
    public void Fixture_ATransitionalUriThatIsNotInTheTable_Fails()
    {
        var table = SpecNamespaceTable.Parse(ReadChapter("06-packaging.md"));

        List<string> problems = CheckChapter("99-fixture.md", "The new `http://schemas.openxmlformats.org/drawingml/2006/frobnicate` namespace.\n", table);

        Assert.HasCount(1, problems);
        StringAssert.Contains(problems[0], "http://schemas.openxmlformats.org/drawingml/2006/frobnicate");
    }

    [TestMethod]
    public void Fixture_AMismatchedPair_Fails()
    {
        var table = SpecNamespaceTable.Parse(ReadChapter("06-packaging.md"));
        const string Chapter =
            "`p` = `http://schemas.openxmlformats.org/presentationml/2006/main` (Strict: `http://purl.oclc.org/ooxml/drawingml/main`).\n";

        List<string> problems = CheckChapter("99-fixture.md", Chapter, table);

        Assert.IsNotEmpty(problems);
        Assert.IsTrue(problems.All(static p => p.Contains("99-fixture.md:1", StringComparison.Ordinal)), string.Join(Environment.NewLine, problems));
        Assert.IsTrue(problems.Any(static p => p.Contains("counterpart", StringComparison.Ordinal)), string.Join(Environment.NewLine, problems));
    }

    [TestMethod]
    public void Fixture_AMismatchedRelationshipTypePair_Fails()
    {
        var table = SpecNamespaceTable.Parse(ReadChapter("06-packaging.md"));
        const string Chapter =
            "`http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide` is `http://purl.oclc.org/ooxml/officeDocument/relationships/theme` in Strict.\n";

        List<string> problems = CheckChapter("99-fixture.md", Chapter, table);

        Assert.IsNotEmpty(problems);
        Assert.IsTrue(problems.Any(static p => p.Contains("counterpart", StringComparison.Ordinal)), string.Join(Environment.NewLine, problems));
    }

    [TestMethod]
    public void Fixture_APairOfTheRenamedRelationshipTypesWithTheSameName_Fails()
    {
        var table = SpecNamespaceTable.Parse(ReadChapter("06-packaging.md"));
        const string Chapter =
            "`http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties` is `http://purl.oclc.org/ooxml/officeDocument/relationships/extended-properties` in Strict.\n";

        Assert.IsNotEmpty(CheckChapter("99-fixture.md", Chapter, table));
    }

    [TestMethod]
    public void Fixture_ATableThatDiffersFromTheCode_Fails()
    {
        string real = ReadChapter("06-packaging.md");
        string wrongStrict = real.Replace("`http://purl.oclc.org/ooxml/drawingml/chart`", "`http://purl.oclc.org/ooxml/drawingml/charts`", StringComparison.Ordinal);
        string missingRow = string.Join('\n', real.Split('\n').Where(static line => !line.StartsWith("| DrawingML picture |", StringComparison.Ordinal)));
        string swapped = real.Replace(
            "| DrawingML chart | `http://schemas.openxmlformats.org/drawingml/2006/chart` | `http://purl.oclc.org/ooxml/drawingml/chart` |",
            "| DrawingML chart | `http://schemas.openxmlformats.org/drawingml/2006/chartDrawing` | `http://purl.oclc.org/ooxml/drawingml/chart` |",
            StringComparison.Ordinal);
        string renamed = real.Replace("| Custom XML |", "| Custom XML parts |", StringComparison.Ordinal);

        Assert.AreNotEqual(real, wrongStrict);
        Assert.AreNotEqual(real, missingRow);
        Assert.AreNotEqual(real, swapped);
        Assert.AreNotEqual(real, renamed);
        Assert.IsEmpty(SpecNamespaceTable.Compare(SpecNamespaceTable.Parse(real), OoxmlNamespaces.Table));
        StringAssert.Contains(string.Join('\n', SpecNamespaceTable.Compare(SpecNamespaceTable.Parse(wrongStrict), OoxmlNamespaces.Table)), "drawingml/charts");
        Assert.IsNotEmpty(SpecNamespaceTable.Compare(SpecNamespaceTable.Parse(missingRow), OoxmlNamespaces.Table));
        Assert.IsNotEmpty(SpecNamespaceTable.Compare(SpecNamespaceTable.Parse(swapped), OoxmlNamespaces.Table));
        StringAssert.Contains(string.Join('\n', SpecNamespaceTable.Compare(SpecNamespaceTable.Parse(renamed), OoxmlNamespaces.Table)), "Custom XML");
    }

    [TestMethod]
    public void Fixture_ACodeTableWithAnExtraRowOrAnotherOrder_Fails()
    {
        var spec = SpecNamespaceTable.Parse(ReadChapter("06-packaging.md"));
        List<OoxmlNamespacePair> extra = [.. OoxmlNamespaces.Table, new("Extra", TransitionalHost + "x", StrictHost + "ooxml/x")];
        List<OoxmlNamespacePair> reordered = [.. OoxmlNamespaces.Table];
        (reordered[0], reordered[1]) = (reordered[1], reordered[0]);

        Assert.IsNotEmpty(SpecNamespaceTable.Compare(spec, extra));
        Assert.IsNotEmpty(SpecNamespaceTable.Compare(spec, reordered));
    }

    [TestMethod]
    public void Parse_AnyShapeOfTheSectionThatIsNotATable_ThrowsWithAMessage()
    {
        Assert.ThrowsExactly<InvalidDataException>(() => SpecNamespaceTable.Parse("# nothing\n"));
        Assert.ThrowsExactly<InvalidDataException>(() => SpecNamespaceTable.Parse("### 6.9 Strict and Transitional namespaces\n\nno table here\n"));
        Assert.ThrowsExactly<InvalidDataException>(() => SpecNamespaceTable.Parse(
            "### 6.9 Strict and Transitional namespaces\n\n| Vocabulary | Transitional | Strict |\n|---|---|---|\n| Only | `http://a` |\n"));
        Assert.ThrowsExactly<InvalidDataException>(() => SpecNamespaceTable.Parse(
            "### 6.9 Strict and Transitional namespaces\n\n| Vocabulary | Transitional | Strict |\n|---|---|---|\n| A | `http://a` | `http://b` |\n"));
    }

    [TestMethod]
    public void Parse_ReadsCrLfDocumentsAndStopsAtTheEndOfTheTable()
    {
        const string Markdown =
            "### 6.8 Other\r\n\r\n| a | b |\r\n|---|---|\r\n| `x` | `y` |\r\n\r\n" +
            "### 6.9 Strict and Transitional namespaces\r\n\r\n| Vocabulary | Transitional | Strict |\r\n|---|---|---|\r\n" +
            "| One | `http://schemas.openxmlformats.org/a` | `http://purl.oclc.org/ooxml/a` |\r\n" +
            "| Two | `http://schemas.openxmlformats.org/b` | `http://purl.oclc.org/ooxml/b` |\r\n" +
            "| Relationship types | `http://schemas.openxmlformats.org/officeDocument/2006/relationships/<name>` | `http://purl.oclc.org/ooxml/officeDocument/relationships/<name>` |\r\n\r\n" +
            "| After | `http://schemas.openxmlformats.org/c` | `http://purl.oclc.org/ooxml/c` |\r\n";

        var table = SpecNamespaceTable.Parse(Markdown);

        Assert.HasCount(2, table.Rows);
        Assert.AreEqual("One", table.Rows[0].Vocabulary);
        Assert.AreEqual("http://schemas.openxmlformats.org/b", table.Rows[1].Transitional);
        Assert.AreEqual("http://purl.oclc.org/ooxml/b", table.Rows[1].Strict);
        Assert.AreEqual("http://purl.oclc.org/ooxml/officeDocument/relationships/<name>", table.RelationshipTypePattern.Strict);
    }

    // ---- the checks -----------------------------------------------------------------------------------------------------------------------------

    // Checks the vocabulary URIs of one chapter: each must be in the table (or be an excluded or pattern URI), and the URIs of one line that has both
    // a Strict and a Transitional URI must be counterparts of each other.
    private static List<string> CheckChapter(string chapterName, string text, SpecNamespaceTable table)
    {
        List<string> problems = [];
        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (int index = 0; index < lines.Length; index++)
        {
            string where = $"{chapterName}:{index + 1}";
            List<string> strictUris = [];
            List<string> transitionalUris = [];
            foreach (Match match in UriPattern().Matches(lines[index]))
            {
                string uri = match.Value.TrimEnd('.', ':', '/');
                bool isStrict = uri.StartsWith(StrictHost, StringComparison.Ordinal);
                if (!isStrict && IsExcluded(uri))
                {
                    continue;
                }

                if (Array.Exists(s_graphicDataUris, u => string.Equals(u, uri, StringComparison.Ordinal)))
                {
                    continue;
                }

                string? counterpart = FindCounterpart(uri, isStrict, table);
                if (counterpart is null)
                {
                    problems.Add($"{where}: {(isStrict ? "Strict" : "Transitional")} URI {uri} is not in the table of spec 06 section 6.9.");
                    continue;
                }

                (isStrict ? strictUris : transitionalUris).Add(uri);
            }

            if (strictUris.Count > 0 && transitionalUris.Count > 0)
            {
                foreach (string strict in strictUris)
                {
                    string expected = FindCounterpart(strict, true, table)!;
                    if (!transitionalUris.Contains(expected, StringComparer.Ordinal))
                    {
                        problems.Add($"{where}: {strict} is paired with {string.Join(", ", transitionalUris)}, but its counterpart in the table is {expected}.");
                    }
                }

                foreach (string transitional in transitionalUris)
                {
                    string expected = FindCounterpart(transitional, false, table)!;
                    if (!strictUris.Contains(expected, StringComparer.Ordinal))
                    {
                        problems.Add($"{where}: {transitional} is paired with {string.Join(", ", strictUris)}, but its counterpart in the table is {expected}.");
                    }
                }
            }
        }

        return problems;
    }

    private static bool IsExcluded(string uri)
    {
        foreach ((string prefix, _) in s_excluded)
        {
            if (uri.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // The counterpart of a URI by the table (or the pattern row of relationship types), or null when the URI is not in it.
    private static string? FindCounterpart(string uri, bool isStrict, SpecNamespaceTable table)
    {
        foreach (SpecNamespaceRow row in table.Rows)
        {
            if (string.Equals(isStrict ? row.Strict : row.Transitional, uri, StringComparison.Ordinal))
            {
                return isStrict ? row.Transitional : row.Strict;
            }
        }

        // The pattern row: <prefix><name>, the prefix swapped and the name kept (two names are spelled differently in the two classes).
        string fromPrefix = isStrict ? StrictRelationshipPrefix : TransitionalRelationshipPrefix;
        string toPrefix = isStrict ? TransitionalRelationshipPrefix : StrictRelationshipPrefix;
        if (!uri.StartsWith(fromPrefix, StringComparison.Ordinal) || uri.Length == fromPrefix.Length)
        {
            return null;
        }

        string name = uri[fromPrefix.Length..];
        foreach ((string strictName, string transitionalName) in s_renamedRelationshipTypes)
        {
            if (isStrict && name == strictName)
            {
                return toPrefix + transitionalName;
            }

            if (!isStrict && name == transitionalName)
            {
                return toPrefix + strictName;
            }
        }

        return toPrefix + name;
    }

    private static string ReadChapter(string fileName)
    {
        return File.ReadAllText(Path.Combine(Corpus.Default.RepositoryRoot, "docs", "spec", fileName));
    }

    // One row of the table of spec 06 section 6.9.
    private sealed record SpecNamespaceRow(string Vocabulary, string Transitional, string Strict);

    // The table of spec 06 section 6.9, parsed from the Markdown of the chapter.
    private sealed class SpecNamespaceTable
    {
        private const string HeadingPrefix = "### 6.9 ";

        private SpecNamespaceTable(IReadOnlyList<SpecNamespaceRow> rows, SpecNamespaceRow pattern)
        {
            Rows = rows;
            RelationshipTypePattern = pattern;
        }

        // The rows that are namespaces, in the order of the table.
        public IReadOnlyList<SpecNamespaceRow> Rows { get; }

        // The last row, whose URIs end in <name>: the relationship types.
        public SpecNamespaceRow RelationshipTypePattern { get; }

        public static SpecNamespaceTable Parse(string markdown)
        {
            string[] lines = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            int heading = Array.FindIndex(lines, static line => line.StartsWith(HeadingPrefix, StringComparison.Ordinal));
            if (heading < 0)
            {
                throw new InvalidDataException("The chapter has no heading that starts with '### 6.9 '.");
            }

            int index = heading + 1;
            while (index < lines.Length && !lines[index].StartsWith('|'))
            {
                if (lines[index].StartsWith('#'))
                {
                    throw new InvalidDataException("Section 6.9 has no table before the next heading.");
                }

                index++;
            }

            if (index >= lines.Length)
            {
                throw new InvalidDataException("Section 6.9 has no table.");
            }

            // The header row and the separator row.
            string[] header = Cells(lines[index]);
            if (header.Length != 3 || header[0] != "Vocabulary" || header[1] != "Transitional" || header[2] != "Strict")
            {
                throw new InvalidDataException("The table of section 6.9 does not have the columns Vocabulary, Transitional and Strict.");
            }

            index += 2;
            List<SpecNamespaceRow> rows = [];
            while (index < lines.Length && lines[index].StartsWith('|'))
            {
                string[] cells = Cells(lines[index]);
                if (cells.Length != 3)
                {
                    throw new InvalidDataException($"A row of the table of section 6.9 has {cells.Length} cells, not 3: {lines[index]}");
                }

                rows.Add(new SpecNamespaceRow(cells[0], cells[1], cells[2]));
                index++;
            }

            if (rows.Count < 2 || !rows[^1].Transitional.EndsWith("<name>", StringComparison.Ordinal) || !rows[^1].Strict.EndsWith("<name>", StringComparison.Ordinal))
            {
                throw new InvalidDataException("The last row of the table of section 6.9 must be the relationship types row, whose URIs end in <name>.");
            }

            return new SpecNamespaceTable(rows.GetRange(0, rows.Count - 1), rows[^1]);
        }

        // Compares the namespace rows with the table of the code: the same rows, in the same order, with the same vocabulary names and URIs.
        public static List<string> Compare(SpecNamespaceTable spec, IReadOnlyList<OoxmlNamespacePair> code)
        {
            List<string> problems = [];
            if (spec.Rows.Count != code.Count)
            {
                problems.Add($"The specification has {spec.Rows.Count} namespace rows, the code {code.Count}.");
            }

            for (int i = 0; i < Math.Min(spec.Rows.Count, code.Count); i++)
            {
                SpecNamespaceRow row = spec.Rows[i];
                OoxmlNamespacePair pair = code[i];
                if (row.Vocabulary != pair.Vocabulary)
                {
                    problems.Add($"Row {i + 1}: the specification names the vocabulary '{row.Vocabulary}', the code '{pair.Vocabulary}'.");
                }

                if (row.Transitional != pair.Transitional)
                {
                    problems.Add($"Row {i + 1} ({row.Vocabulary}): the Transitional URI is {row.Transitional} in the specification and {pair.Transitional} in the code.");
                }

                if (row.Strict != pair.Strict)
                {
                    problems.Add($"Row {i + 1} ({row.Vocabulary}): the Strict URI is {row.Strict} in the specification and {pair.Strict} in the code.");
                }

                // The generated mappings give the same counterparts.
                if (OoxmlNamespaces.ToStrict(row.Transitional) != row.Strict)
                {
                    problems.Add($"Row {i + 1} ({row.Vocabulary}): the code maps {row.Transitional} to {OoxmlNamespaces.ToStrict(row.Transitional)}, the specification to {row.Strict}.");
                }

                if (OoxmlNamespaces.ToTransitional(row.Strict) != row.Transitional)
                {
                    problems.Add($"Row {i + 1} ({row.Vocabulary}): the code maps {row.Strict} to {OoxmlNamespaces.ToTransitional(row.Strict)}, the specification to {row.Transitional}.");
                }
            }

            return problems;
        }

        private static string[] Cells(string line)
        {
            string trimmed = line.Trim();
            if (!trimmed.StartsWith('|') || !trimmed.EndsWith('|'))
            {
                throw new InvalidDataException($"A table row must start and end with a bar: {line}");
            }

            string[] parts = trimmed[1..^1].Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = parts[i].Trim().Trim('`');
            }

            return parts;
        }
    }
}
