// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>
/// Tests of the seed registry <c>eng/diagnostics/registry.json</c> and its schema (T05.01.01, FR-DIA-080 to FR-DIA-082,
/// SR-DIA-001 to SR-DIA-003). The registry tool of T05.01.05 and T05.01.06 takes over the checks that run in CI; these
/// tests keep the seed honest until then.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class RegistryTests
{
    private static readonly string[] s_kindNames = ["diagnostic", "operationError", "lintRule"];

    [GeneratedRegex(@"^\|\s*`?\*{0,2}(?<code>PS[AL]?\d{4})\*{0,2}`?\s*\|", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CodeTableRow();

    [GeneratedRegex(@"^\|\s*(?<id>(?:FR|NFR|IR|SR|RR|TR)-[A-Z]+-\d{3})\s*\|", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex RequirementRow();

    [TestMethod]
    [TestCategory(TestCategories.Schema)]
    [Requirement("SR-DIA-001")]
    public void Registry_ValidatesAgainstItsSchema()
    {
        using var schema = JsonDocument.Parse(RegistryFiles.ReadText("eng/diagnostics/registry.schema.json"));
        using var registry = JsonDocument.Parse(RegistryFiles.ReadText("eng/diagnostics/registry.json"));

        IReadOnlyList<string> errors = new MiniJsonSchema(schema.RootElement).Validate(registry.RootElement);

        Assert.IsEmpty(errors, string.Join(Environment.NewLine, errors.Take(20)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Schema)]
    [Requirement("SR-DIA-001")]
    [DataRow("\"code\": \"PS0411\"", "\"code\": \"PS0400\"", "does not match")]
    [DataRow("\"code\": \"PS0411\"", "\"code\": \"ps0411\"", "does not match")]
    [DataRow("\"code\": \"PS0411\"", "\"code\": \"PS04111\"", "does not match")]
    [DataRow("\"name\": \"ValueClamped\"", "\"name\": \"valueClamped\"", "does not match")]
    [DataRow("\"kind\": \"diagnostic\"", "\"kind\": \"warning\"", "not one of the allowed values")]
    [DataRow("\"severity\": \"info\"", "\"severity\": \"fatal\"", "not one of the allowed values")]
    [DataRow("\"category\": \"MinorFormattingLoss\"", "\"category\": \"Cosmetic\"", "not one of the allowed values")]
    [DataRow("\"status\": \"active\"", "\"status\": \"gone\"", "not one of the allowed values")]
    [DataRow("\"status\": \"active\"", "\"status\": \"retired\"", "retiredIn")]
    [DataRow("\"since\": \"1.0.0\"", "\"since\": \"v1\"", "does not match")]
    [DataRow("\"remediation\": \"The file contains", "\"remedy\": \"The file contains", "remediation")]
    [DataRow("\"schemaVersion\": 1", "\"schemaVersion\": 2", "must be 1")]
    [DataRow("\"FR-CORE-235\"", "\"FR-235\"", "does not match")]
    public void Schema_MutatedRegistry_IsRejected(string find, string replace, string expectedError)
    {
        string text = RegistryFiles.ReadText("eng/diagnostics/registry.json").Replace("\r\n", "\n", StringComparison.Ordinal);
        int index = text.IndexOf(find, StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, index, "The seed registry no longer contains: " + find);
        string mutated = string.Concat(text.AsSpan(0, index), replace, text.AsSpan(index + find.Length));
        using var schema = JsonDocument.Parse(RegistryFiles.ReadText("eng/diagnostics/registry.schema.json"));
        using var registry = JsonDocument.Parse(mutated);

        IReadOnlyList<string> errors = new MiniJsonSchema(schema.RootElement).Validate(registry.RootElement);

        Assert.IsNotEmpty(errors);
        Assert.IsTrue(errors.Any(e => e.Contains(expectedError, StringComparison.Ordinal)), string.Join(Environment.NewLine, errors.Take(5)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Schema)]
    [Requirement("SR-DIA-001")]
    public void Schema_OperationErrorWithSeverity_IsRejected()
    {
        string text = RegistryFiles.ReadText("eng/diagnostics/registry.json").Replace("\r\n", "\n", StringComparison.Ordinal);
        int at = text.IndexOf("\"kind\": \"operationError\"", StringComparison.Ordinal);
        string mutated = text.Insert(at, "\"severity\": \"info\",\n      ");
        using var schema = JsonDocument.Parse(RegistryFiles.ReadText("eng/diagnostics/registry.schema.json"));
        using var registry = JsonDocument.Parse(mutated);

        IReadOnlyList<string> errors = new MiniJsonSchema(schema.RootElement).Validate(registry.RootElement);

        Assert.IsNotEmpty(errors);
    }

    [TestMethod]
    [TestCategory(TestCategories.Schema)]
    [Requirement("FR-DIA-080")]
    public void Schema_CategoryEnum_ListsExactlyTheValuesOfDiagnosticCategory()
    {
        using var schema = JsonDocument.Parse(RegistryFiles.ReadText("eng/diagnostics/registry.schema.json"));
        string[] listed = [.. schema.RootElement.GetProperty("$defs").GetProperty("entry").GetProperty("properties").GetProperty("category").GetProperty("enum").EnumerateArray().Select(v => v.GetString()!)];

        CollectionAssert.AreEquivalent(Enum.GetNames<DiagnosticCategory>(), listed);
    }

    [TestMethod]
    [Requirement("SR-DIA-002")]
    public void Registry_File_IsInCanonicalForm()
    {
        string text = RegistryFiles.ReadText("eng/diagnostics/registry.json");

        Assert.DoesNotContain("\r", text, StringComparison.Ordinal);
        Assert.StartsWith("{\n  \"$schema\": \"./registry.schema.json\",\n  \"schemaVersion\": 1,\n", text, StringComparison.Ordinal);
        Assert.EndsWith("}\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\t", text, StringComparison.Ordinal);
        Assert.AreEqual(1, RegistryFiles.Registry.SchemaVersion);
    }

    [TestMethod]
    [Requirement("SR-DIA-002")]
    public void Codes_AreSortedByCodeInOrdinalOrder()
    {
        string[] codes = [.. RegistryFiles.Registry.Codes.Select(c => c.Code)];

        string[] sorted = [.. codes.Order(StringComparer.Ordinal)];

        CollectionAssert.AreEqual(sorted, codes);
    }

    [TestMethod]
    [Requirement("SR-DIA-002")]
    public void Codes_AreSortedTheSameWayAsDiagnosticCodeOrdering()
    {
        DiagnosticCode[] parsed = [.. RegistryFiles.Registry.Codes.Select(c => DiagnosticCode.Parse(c.Code))];

        DiagnosticCode[] sorted = [.. parsed.Order()];

        CollectionAssert.AreEqual(sorted, parsed);
    }

    [TestMethod]
    [Requirement("FR-DIA-080")]
    public void Codes_EveryCode_IsUniqueAndWellFormed()
    {
        string[] codes = [.. RegistryFiles.Registry.Codes.Select(c => c.Code)];

        Assert.AreEqual(codes.Length, codes.Distinct(StringComparer.Ordinal).Count(), "A code is registered twice.");
        foreach (string code in codes)
        {
            Assert.IsTrue(DiagnosticCode.TryParse(code, out _), code);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-080")]
    public void Names_EveryName_IsPascalCaseAndUniqueWithinItsKind()
    {
        foreach (IGrouping<string, RegistryEntry> kind in RegistryFiles.Registry.Codes.GroupBy(c => c.Kind, StringComparer.Ordinal))
        {
            string[] duplicates = [.. kind.GroupBy(c => c.Name, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key + " (" + string.Join(", ", g.Select(c => c.Code)) + ")")];
            Assert.IsEmpty(duplicates, kind.Key + ": duplicate names " + string.Join("; ", duplicates));
        }

        foreach (RegistryEntry entry in RegistryFiles.Registry.Codes)
        {
            Assert.IsTrue(Regex.IsMatch(entry.Name, "^[A-Z][A-Za-z0-9]*$"), entry.Code + " " + entry.Name);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-080")]
    public void Kind_MatchesThePrefixOfTheCode()
    {
        foreach (RegistryEntry entry in RegistryFiles.Registry.Codes)
        {
            var code = DiagnosticCode.Parse(entry.Code);
            string expected = s_kindNames[(int)code.Kind];
            Assert.AreEqual(expected, entry.Kind, entry.Code);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-080")]
    public void SeverityAndCategory_FollowTheKind()
    {
        foreach (RegistryEntry entry in RegistryFiles.Registry.Codes)
        {
            switch (entry.Kind)
            {
                case "diagnostic":
                    Assert.IsTrue(entry.Severity is "info" or "warning" or "error", entry.Code + " severity");
                    Assert.IsTrue(Enum.TryParse(entry.Category, ignoreCase: false, out DiagnosticCategory _), entry.Code + " category");
                    break;
                case "lintRule":
                    Assert.IsTrue(entry.Severity is "info" or "warning" or "error", entry.Code + " severity");
                    Assert.IsNull(entry.Category, entry.Code);
                    break;
                default:
                    Assert.IsNull(entry.Severity, entry.Code);
                    Assert.IsNull(entry.Category, entry.Code);
                    break;
            }
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-081")]
    public void Blocks_TableHasOneHundredBlocksAndChaptersOwnTheirOwnNumber()
    {
        IReadOnlyList<RegistryBlock> blocks = RegistryFiles.Registry.Blocks;

        Assert.HasCount(100, blocks);
        for (int number = 0; number < 100; number++)
        {
            RegistryBlock block = blocks[number];
            Assert.AreEqual(number, block.Number);
            if (number <= 41)
            {
                Assert.AreEqual(number, block.Chapter, "Block " + number + " belongs to the chapter with its number.");
            }
            else
            {
                Assert.IsNull(block.Chapter, "Overflow block " + number + " is unassigned until the lead assigns it.");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-081")]
    public void Blocks_EveryAssemblyIsAPackableProjectOfTheRepository()
    {
        Match list = Regex.Match(RegistryFiles.ReadText("Directory.Build.props"), "<PowerSharpPackableProjects>(?<names>[^<]*)</PowerSharpPackableProjects>");
        Assert.IsTrue(list.Success, "Directory.Build.props no longer lists the packable projects.");
        string[] known = list.Groups["names"].Value.Split(';', StringSplitOptions.RemoveEmptyEntries);

        foreach (RegistryBlock block in RegistryFiles.Registry.Blocks)
        {
            foreach (string assembly in block.Assemblies)
            {
                Assert.IsTrue(known.Contains(assembly, StringComparer.Ordinal), "Block " + block.Number + " names " + assembly + ", which is not a packable project.");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-081")]
    public void Codes_EveryCodeLiesInABlockOfItsOwnChapter()
    {
        foreach (RegistryEntry entry in RegistryFiles.Registry.Codes)
        {
            var code = DiagnosticCode.Parse(entry.Code);
            RegistryBlock block = RegistryFiles.Registry.Blocks[code.Block];

            Assert.IsNotNull(block.Chapter, entry.Code + " lies in the unassigned overflow block " + code.Block);
            Assert.AreEqual(block.Chapter, entry.Chapter, entry.Code);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-082")]
    public void Status_SeedEntries_AreActiveWithoutARetirementVersion()
    {
        foreach (RegistryEntry entry in RegistryFiles.Registry.Codes)
        {
            Assert.AreEqual("active", entry.Status, entry.Code);
            Assert.IsNull(entry.RetiredIn, entry.Code);
            Assert.IsTrue(Regex.IsMatch(entry.Since, @"^\d+\.\d+\.\d+$"), entry.Code);
        }
    }

    [TestMethod]
    [Requirement("SR-DIA-003")]
    public void Messages_EveryTemplate_ParsesAndUsesCamelCasePlaceholders()
    {
        foreach (RegistryEntry entry in RegistryFiles.Registry.Codes)
        {
            Assert.IsTrue(CompositeFormatTemplate.TryParse(entry.Message, out CompositeFormatTemplate? template), entry.Code + ": " + entry.Message);
            Assert.IsNotNull(template);
            foreach (string name in template.PlaceholderNames)
            {
                Assert.IsTrue(Regex.IsMatch(name, "^[a-z][A-Za-z0-9]*$"), entry.Code + " " + name);
            }

            Assert.IsFalse(string.IsNullOrWhiteSpace(entry.Message), entry.Code);
            Assert.DoesNotContain("\n", entry.Message, StringComparison.Ordinal);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-006")]
    public void Messages_AreSingleSentencesEndingInTerminalPunctuation()
    {
        foreach (RegistryEntry entry in RegistryFiles.Registry.Codes)
        {
            Assert.IsTrue(entry.Message.TrimEnd().EndsWith('.') || entry.Message.TrimEnd().EndsWith('!') || entry.Message.TrimEnd().EndsWith('?'), entry.Code + ": " + entry.Message);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-080")]
    public void Requirements_EveryListedId_IsARequirementRowOfTheSpec()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (string file in RegistryFiles.SpecChapterFiles())
        {
            foreach (Match match in RequirementRow().Matches(File.ReadAllText(file)))
            {
                ids.Add(match.Groups["id"].Value);
            }
        }

        foreach (RegistryEntry entry in RegistryFiles.Registry.Codes)
        {
            foreach (string id in entry.Requirements)
            {
                Assert.IsTrue(ids.Contains(id), entry.Code + " lists " + id + ", which is not a requirement row of the spec.");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-090")]
    public void Spec_EveryCodeOfACodeTable_IsRegisteredForTheChapterOfItsBlock()
    {
        var registered = RegistryFiles.Registry.Codes.ToDictionary(c => c.Code, StringComparer.Ordinal);
        var missing = new List<string>();
        foreach (string file in RegistryFiles.SpecChapterFiles())
        {
            int chapter = int.Parse(System.IO.Path.GetFileName(file)[..2], System.Globalization.CultureInfo.InvariantCulture);
            foreach (Match match in CodeTableRow().Matches(File.ReadAllText(file)))
            {
                string code = match.Groups["code"].Value;
                if (!registered.TryGetValue(code, out RegistryEntry? entry))
                {
                    missing.Add(code + " (chapter " + chapter + ")");
                }
                else
                {
                    Assert.AreEqual(chapter, entry.Chapter, code + " is defined in chapter " + chapter + " but registered for chapter " + entry.Chapter);
                }
            }
        }

        Assert.IsEmpty(missing, "Missing from the registry: " + string.Join(", ", missing.Distinct(StringComparer.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-DIA-090")]
    public void Registry_DoneWhenCodes_ArePresentWithTheirKinds()
    {
        string[] diagnostics = ["PS0101", "PS0102", "PS0301", "PS0302", "PS0304", "PS0902", "PS4001", "PS4020", "PS4021", "PS4022", "PS4023", "PS4024"];
        string[] operationErrors = [.. Enumerable.Range(1, 6).Select(n => "PSA38" + n.ToString("00", System.Globalization.CultureInfo.InvariantCulture)), .. Enumerable.Range(1, 14).Select(n => "PSA41" + n.ToString("00", System.Globalization.CultureInfo.InvariantCulture))];
        string[] lintRules = ["PSL3801", "PSL3802", "PSL3803", "PSL3810", "PSL3811", "PSL3812", "PSL3813", "PSL3814", "PSL3820", "PSL3821", "PSL3822", "PSL3823", "PSL3824", "PSL3825", "PSL3826", "PSL3827", "PSL3828", "PSL3829"];
        var registered = RegistryFiles.Registry.Codes.ToDictionary(c => c.Code, StringComparer.Ordinal);

        AssertKind(registered, diagnostics, "diagnostic");
        AssertKind(registered, operationErrors, "operationError");
        AssertKind(registered, lintRules, "lintRule");
    }

    [TestMethod]
    [Requirement("FR-DIA-090")]
    public void Registry_ChaptersFourFiveAndSix_HoldEveryCodeTheirTablesDefine()
    {
        ILookup<int, RegistryEntry> registered = RegistryFiles.Registry.Codes.ToLookup(c => c.Chapter);

        Assert.IsGreaterThanOrEqualTo(19, registered[4].Count(c => c.Kind == "diagnostic"), "chapter 04 diagnostics");
        Assert.IsGreaterThanOrEqualTo(10, registered[4].Count(c => c.Kind == "operationError"), "chapter 04 operation errors");
        Assert.IsGreaterThanOrEqualTo(22, registered[5].Count(c => c.Kind == "diagnostic"), "chapter 05 diagnostics");
        Assert.IsGreaterThanOrEqualTo(7, registered[5].Count(c => c.Kind == "operationError"), "chapter 05 operation errors");
        Assert.IsGreaterThanOrEqualTo(3, registered[5].Count(c => c.Kind == "lintRule"), "chapter 05 lint rules");
        Assert.IsGreaterThanOrEqualTo(47, registered[6].Count(c => c.Kind == "diagnostic"), "chapter 06 diagnostics");
        Assert.IsGreaterThanOrEqualTo(4, registered[6].Count(c => c.Kind == "operationError"), "chapter 06 operation errors");
        Assert.IsGreaterThanOrEqualTo(3, registered[6].Count(c => c.Kind == "lintRule"), "chapter 06 lint rules");
    }

    [TestMethod]
    [Requirement("FR-DIA-043")]
    public void Registry_ChapterFiveCodes_CarryTheArgumentsTheReporterNeeds()
    {
        var registered = RegistryFiles.Registry.Codes.ToDictionary(c => c.Code, StringComparer.Ordinal);

        AssertPlaceholders(registered["PS0501"], "code", "count");
        AssertPlaceholders(registered["PS0511"], "limit", "configured", "observed");
        AssertPlaceholders(registered["PS0510"], "limit", "configured", "observed");
        AssertPlaceholders(registered["PS0411"], "value", "attribute", "type", "clamped");
        Assert.AreEqual("DiagnosticsSuppressedSummary", registered["PS0501"].Name);
        Assert.AreEqual("LimitExceeded", registered["PS0511"].Name);
        Assert.AreEqual("TimeLimitExceeded", registered["PS0512"].Name);
        Assert.AreEqual("error", registered["PS0511"].Severity);
        Assert.AreEqual("Limits", registered["PS0511"].Category);
    }

    [TestMethod]
    [Requirement("FR-DIA-080")]
    public void Registry_Ps3301_IsRegisteredBecauseTheVbaDecompressorRaisesIt()
    {
        RegistryEntry entry = RegistryFiles.Registry.Codes.Single(c => c.Code == "PS3301");

        Assert.AreEqual("diagnostic", entry.Kind);
        Assert.AreEqual(33, entry.Chapter);
        Assert.AreEqual("error", entry.Severity);
    }

    private static void AssertKind(Dictionary<string, RegistryEntry> registered, string[] codes, string kind)
    {
        foreach (string code in codes)
        {
            Assert.IsTrue(registered.TryGetValue(code, out RegistryEntry? entry), code + " is not registered.");
            Assert.AreEqual(kind, entry.Kind, code);
        }
    }

    private static void AssertPlaceholders(RegistryEntry entry, params string[] expected)
    {
        var template = CompositeFormatTemplate.Parse(entry.Message);
        foreach (string name in expected)
        {
            Assert.IsTrue(template.PlaceholderNames.Contains(name), entry.Code + " misses {" + name + "}: " + entry.Message);
        }
    }
}
