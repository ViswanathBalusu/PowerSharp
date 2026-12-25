using System.Text;
using PowerSharp.CodeRegistry;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of <c>CodeRegistry validate</c> (T05.01.06, FR-DIA-080 to FR-DIA-082, FR-DIA-086, FR-DIA-087, TR-DIA-004): one fixture per
/// failure condition, run in process against a temporary repository that holds a small valid registry, its generated files, spec
/// chapters with code tables and a source file with raise sites. A last test validates the committed repository.
/// </summary>
[TestClass]
public sealed class CodeRegistryValidationTests
{
    private const string BaseRegistry = """
        {
          "$schema": "./registry.schema.json",
          "schemaVersion": 1,
          "blocks": {
            "01": {"chapter": 1, "assemblies": ["PowerSharp.Primitives"]},
            "05": {"chapter": 5, "assemblies": ["PowerSharp.Primitives"]},
            "38": {"chapter": 38, "assemblies": ["PowerSharp"]},
            "42": {"chapter": null, "assemblies": []}
          },
          "codes": [
            {"code": "PS0101", "name": "ConcurrentMutation", "kind": "diagnostic", "chapter": 1, "severity": "error", "category": "KnownIssue", "message": "A presentation was mutated from two threads at the same time.", "remediation": "Serialize all mutations on one thread.", "status": "active", "since": "1.0.0", "requirements": ["FR-ARC-071"]},
            {"code": "PS0501", "name": "PerCodeCapReached", "kind": "diagnostic", "chapter": 5, "severity": "warning", "category": "Limits", "message": "{count} more diagnostics with the code {code} were left out.", "remediation": "Raise MaxPerCode.", "status": "active", "since": "1.0.0", "requirements": ["FR-DIA-043"]},
            {"code": "PS0502", "name": "TotalCapReached", "kind": "diagnostic", "chapter": 5, "severity": "warning", "category": "Limits", "message": "The cap of {cap} diagnostics was reached.", "remediation": "Raise MaxTotal.", "status": "active", "since": "1.0.0", "requirements": []},
            {"code": "PS0503", "name": "SinkFailed", "kind": "diagnostic", "chapter": 5, "severity": "error", "category": "KnownIssue", "message": "The sink threw.", "remediation": "Fix the sink.", "status": "retired", "since": "1.0.0", "retiredIn": "1.1.0", "requirements": []},
            {"code": "PSA3801", "name": "ElementNotFound", "kind": "operationError", "chapter": 38, "message": "No element has the reference {ref}.", "remediation": "Use a reference from the last DeckView, or read the deck again to get the current references.", "status": "active", "since": "1.0.0", "requirements": []},
            {"code": "PSL3801", "name": "UnreadableTitle", "kind": "lintRule", "chapter": 38, "severity": "warning", "message": "The title of slide {slide} cannot be read.", "remediation": "Give the slide a title in its title placeholder, or turn the lint rule off for this deck.", "status": "active", "since": "1.0.0", "requirements": []}
          ]
        }
        """;

    private const string ExtraCode = """
            {"code": "PS0504", "name": "OperationAborted", "kind": "diagnostic", "chapter": 5, "severity": "error", "category": "KnownIssue", "message": "The operation was aborted.", "remediation": "Check the sink.", "status": "active", "since": "1.0.0", "requirements": []},

        """;

    private const string Spec01 = """
        # 1 Architecture

        | Code | Name | Severity | Meaning |
        |---|---|---|---|
        | PS0101 | ConcurrentMutation | error | A presentation was mutated from two threads. |

        Ranges such as PS04xx and PSA04xx are placeholders, and a registered code in prose (PS0101) is not a table row.

        ```text
        | PS0101 | InFence | error | Not a table. |
        ```
        """;

    private const string Spec05 = """
        # 5 Diagnostics

        | Code | Name | Severity | Meaning |
        |---|---|---|---|
        | PS0501 | PerCodeCapReached | warning | Further diagnostics were left out. |
        | `PS0503` | SinkFailed | error | The sink threw; see `a \| b`. |
        """;

    private const string Spec38 = """
        # 38 Agent interface

        | Code | Meaning | `expected` | `hint` |
        |---|---|---|---|
        | PSA3801 | No such element. | a ref | use the DeckView |

        | Code | Severity | Meaning |
        |---|---|---|
        | PSL3801 | warning | The title is unreadable. |
        """;

    private const string BaseSource = """
        namespace PowerSharp.Primitives.Raising;

        internal static class Raising
        {
            internal static void Raise(object reporter)
            {
                reporter.Report(DiagnosticDescriptors.PerCodeCapReached, ("count", 3), ("code", "PS0101"));
                reporter.Report(DiagnosticDescriptors.ConcurrentMutation);
            }
        }
        """;

    [TestMethod]
    public void Validate_FixtureRepository_Passes()
    {
        using var tree = ValidationTree.Create();

        CliOutput result = tree.Validate();

        Assert.AreEqual(0, result.ExitCode, result.Error);
        StringAssert.Contains(result.Output, "validate: passed.");
        StringAssert.Contains(result.Output, "6 codes in 4 blocks checked");
        StringAssert.Contains(result.Output, "spec code table rows compared");
        StringAssert.Contains(result.Output, "2 raise sites with their arguments compared");
        StringAssert.Contains(result.Output, "The removed-code rule was skipped");
    }

    [TestMethod]
    [DataRow("\"code\": \"PS0101\"", "\"code\": \"PS010\"", "malformed-code", "The code PS010 is malformed")]
    [DataRow("\"code\": \"PS0101\"", "\"code\": \"PSX0101\"", "malformed-code", "The code PSX0101 is malformed")]
    [DataRow("\"code\": \"PS0101\"", "\"code\": \"ps0101\"", "malformed-code", "The code ps0101 is malformed")]
    [DataRow("\"code\": \"PS0101\"", "\"code\": \"PS0100\"", "malformed-code", "The code PS0100 is malformed")]
    [DataRow("\"code\": \"PS0502\"", "\"code\": \"PS0501\"", "duplicate-code", "The code PS0501 is registered 2 times")]
    [DataRow("\"name\": \"TotalCapReached\"", "\"name\": \"PerCodeCapReached\"", "duplicate-name", "The name PerCodeCapReached is used by PS0501, PS0502")]
    [DataRow("\"name\": \"ConcurrentMutation\"", "\"name\": \"concurrentMutation\"", "entry", "not a PascalCase identifier")]
    [DataRow("\"name\": \"PerCodeCapReached\", \"kind\": \"diagnostic\", \"chapter\": 5", "\"name\": \"PerCodeCapReached\", \"kind\": \"diagnostic\", \"chapter\": 6", "block", "PS0501 is registered for chapter 6 but lies in block 05, which chapter 5 owns")]
    [DataRow("\"code\": \"PS0502\"", "\"code\": \"PS0602\"", "block", "PS0602 lies in block 06, which the block table does not list")]
    [DataRow("\"code\": \"PS0502\", \"name\": \"TotalCapReached\", \"kind\": \"diagnostic\", \"chapter\": 5", "\"code\": \"PS4202\", \"name\": \"TotalCapReached\", \"kind\": \"diagnostic\", \"chapter\": 5", "block", "PS4202 lies in block 42, an overflow block that no chapter owns yet")]
    [DataRow("\"05\": {\"chapter\": 5,", "\"05\": {\"chapter\": 6,", "block", "Block 05 belongs to chapter 5 (FR-DIA-081) but the block table assigns it to chapter 6")]
    [DataRow("\"kind\": \"operationError\"", "\"kind\": \"diagnostic\"", "entry", "PSA3801 has the kind diagnostic but its prefix means operationError")]
    [DataRow("\"message\": \"The cap of {cap} diagnostics was reached.\"", "\"message\": \"The cap of {Cap} diagnostics was reached.\"", "entry", "PS0502 has a malformed message template")]
    [DataRow("\"severity\": \"error\", \"category\": \"KnownIssue\", \"message\": \"A presentation", "\"category\": \"KnownIssue\", \"message\": \"A presentation", "entry", "PS0101 needs a severity")]
    [DataRow("\"chapter\": 38, \"message\": \"No element", "\"chapter\": 38, \"severity\": \"info\", \"message\": \"No element", "entry", "PSA3801 is not a diagnostic or lint rule and must not have a severity")]
    [DataRow("\"status\": \"retired\", \"since\": \"1.0.0\", \"retiredIn\": \"1.1.0\"", "\"status\": \"retired\", \"since\": \"1.0.0\"", "entry", "PS0503 is retired but has no retiredIn version")]
    public void Validate_BrokenRegistry_FailsWithTheRule(string find, string replace, string rule, string expected)
    {
        using var tree = ValidationTree.Create();
        tree.SetRegistry(Mutate(BaseRegistry, find, replace));

        CliOutput result = tree.Validate();

        Assert.AreEqual(1, result.ExitCode, result.Output);
        StringAssert.Contains(result.Error, "[" + rule + "] ");
        StringAssert.Contains(result.Error, expected);
    }

    [TestMethod]
    public void Validate_RegistryThatIsNotJson_FailsAtOnce()
    {
        using var tree = ValidationTree.Create();
        tree.SetRegistry("{ \"codes\": [");

        CliOutput result = tree.Validate();

        Assert.AreEqual(1, result.ExitCode);
        StringAssert.Contains(result.Error, "[registry] the registry is not valid JSON");
    }

    [TestMethod]
    public void Validate_EveryProblemIsListedInOneRun()
    {
        using var tree = ValidationTree.Create();
        string broken = Mutate(Mutate(Mutate(BaseRegistry, "\"code\": \"PS0101\"", "\"code\": \"PS010\""), "\"code\": \"PS0502\"", "\"code\": \"PS0501\""), "\"name\": \"SinkFailed\"", "\"name\": \"concurrentMutation\"");
        tree.SetRegistry(broken);

        CliOutput result = tree.Validate();

        Assert.AreEqual(1, result.ExitCode);
        foreach (string expected in new[] { "[malformed-code]", "[duplicate-code]", "[entry]" })
        {
            StringAssert.Contains(result.Error, expected);
        }
    }

    [TestMethod]
    public void Validate_NameSharedByDifferentKinds_IsAllowed()
    {
        using var tree = ValidationTree.Create();
        tree.SetRegistry(Mutate(BaseRegistry, "\"name\": \"UnreadableTitle\"", "\"name\": \"ElementNotFound\""));
        Assert.AreEqual(0, tree.Generate().ExitCode);

        CliOutput result = tree.Validate();

        Assert.AreEqual(0, result.ExitCode, result.Error);
    }

    [TestMethod]
    public void Validate_OverflowBlockAssignedToTheChapter_Passes()
    {
        using var tree = ValidationTree.Create();
        string assigned = Mutate(Mutate(BaseRegistry, "\"42\": {\"chapter\": null", "\"42\": {\"chapter\": 5"), "\"code\": \"PS0502\"", "\"code\": \"PS4202\"");
        tree.SetRegistry(assigned);
        Assert.AreEqual(0, tree.Generate().ExitCode);

        CliOutput result = tree.Validate();

        Assert.AreEqual(0, result.ExitCode, result.Error);
    }

    [TestMethod]
    public void Validate_CodeOfThePreviousRegistryThatIsGone_Fails()
    {
        using var tree = ValidationTree.Create();
        string previous = Mutate(BaseRegistry, "\"codes\": [\n", "\"codes\": [\n" + ExtraCode);
        Assert.Contains("PS0504", previous, StringComparison.Ordinal);

        CliOutput result = tree.Validate(tree.WritePrevious(previous));

        Assert.AreEqual(1, result.ExitCode, result.Output);
        StringAssert.Contains(result.Error, "[removed-code] PS0504 OperationAborted was in the previous registry and is gone");
    }

    [TestMethod]
    public void Validate_RetiredCodeThatIsActiveAgain_Fails()
    {
        using var tree = ValidationTree.Create();
        tree.SetRegistry(Mutate(BaseRegistry, "\"status\": \"retired\", \"since\": \"1.0.0\", \"retiredIn\": \"1.1.0\"", "\"status\": \"active\", \"since\": \"1.0.0\""));
        Assert.AreEqual(0, tree.Generate().ExitCode);

        CliOutput result = tree.Validate(tree.WritePrevious(BaseRegistry));

        Assert.AreEqual(1, result.ExitCode, result.Output);
        StringAssert.Contains(result.Error, "[removed-code] PS0503 was retired in the previous registry and is active again");
    }

    [TestMethod]
    public void Validate_PreviousRegistryWithTheSameCodesOrFewer_Passes()
    {
        using var tree = ValidationTree.Create();
        string fewer = string.Join("\n", BaseRegistry.Split('\n').Where(l => !l.Contains("\"PS0502\"", StringComparison.Ordinal)));

        CliOutput same = tree.Validate(tree.WritePrevious(BaseRegistry));
        CliOutput added = tree.Validate(tree.WritePrevious(fewer));

        Assert.AreEqual(0, same.ExitCode, same.Error);
        StringAssert.Contains(same.Output, "6 codes of the previous registry compared");
        Assert.AreEqual(0, added.ExitCode, added.Error);
    }

    [TestMethod]
    public void Validate_PreviousRegistryThatIsMissing_Fails()
    {
        using var tree = ValidationTree.Create();

        CliOutput result = tree.Validate(Path.Combine(tree.Root, "no-such-file.json"));

        Assert.AreEqual(1, result.ExitCode);
        StringAssert.Contains(result.Error, "[registry] The previous registry");
    }

    [TestMethod]
    [DataRow("src/PowerSharp.Primitives/Diagnostics/DiagnosticDescriptors.g.cs", "// edited\n")]
    [DataRow("docs/reference/codes.md", "\nEdited.\n")]
    [DataRow("src/PowerSharp/Agent/Catalog/codes.json", " ")]
    public void Validate_EditedGeneratedFile_FailsAsStale(string relative, string append)
    {
        using var tree = ValidationTree.Create();
        tree.Write(relative, tree.Read(relative) + append);

        CliOutput result = tree.Validate();

        Assert.AreEqual(1, result.ExitCode);
        StringAssert.Contains(result.Error, "[stale-file] " + relative + " is stale");
    }

    [TestMethod]
    public void Validate_RegistryEditedWithoutGenerating_FailsAsStale()
    {
        using var tree = ValidationTree.Create();
        tree.SetRegistry(Mutate(BaseRegistry, "Raise MaxTotal.", "Raise the total cap."));

        CliOutput result = tree.Validate();

        Assert.AreEqual(1, result.ExitCode);
        StringAssert.Contains(result.Error, "[stale-file] eng/diagnostics/registry.json is stale");
        StringAssert.Contains(result.Error, "[stale-file] docs/reference/codes.md is stale");
    }

    [TestMethod]
    public void Validate_MissingAndLeftoverDescriptorFiles_FailAsStale()
    {
        using var tree = ValidationTree.Create();
        File.Delete(Path.Combine(tree.Root, "docs", "reference", "codes.md"));
        tree.Write("src/PowerSharp.Rendering/Diagnostics/DiagnosticDescriptors.g.cs", "// old\n");

        CliOutput result = tree.Validate();

        Assert.AreEqual(1, result.ExitCode);
        StringAssert.Contains(result.Error, "[stale-file] docs/reference/codes.md is stale");
        StringAssert.Contains(result.Error, "[stale-file] src/PowerSharp.Rendering/Diagnostics/DiagnosticDescriptors.g.cs is stale: no assembly is assigned to it any more");
    }

    [TestMethod]
    [DataRow("docs/spec/01-architecture.md", "| PS0101 | ConcurrentMutation |", "| PS0101 | Mutation |", "docs/spec/01-architecture.md:5 names PS0101 Mutation, the registry says ConcurrentMutation")]
    [DataRow("docs/spec/01-architecture.md", "| PS0101 | ConcurrentMutation | error |", "| PS0101 | ConcurrentMutation | warning |", "gives PS0101 the severity warning, the registry says error")]
    [DataRow("docs/spec/01-architecture.md", "| PS0101 | ConcurrentMutation | error | A presentation was mutated from two threads. |", "| PS0101 | ConcurrentMutation | error | A presentation was mutated from two threads. |\n| PS0199 | Invented | error | Not registered. |", "lists PS0199, which is not in the registry")]
    [DataRow("docs/spec/05-diagnostics-limits-resources.md", "| PS0501 | PerCodeCapReached | warning |", "| PS0301 | PerCodeCapReached | warning |", "lists PS0301, which is not in the registry")]
    [DataRow("docs/spec/05-diagnostics-limits-resources.md", "| PS0501 | PerCodeCapReached | warning |", "| PS0101 | ConcurrentMutation | error |", "lists PS0101 in chapter 5, but the registry owns it for chapter 1")]
    [DataRow("docs/spec/38-ai-agent-interface.md", "| PSL3801 | warning |", "| PSL3801 | error |", "gives PSL3801 the severity error, the registry says warning")]
    [DataRow("docs/spec/05-diagnostics-limits-resources.md", "| `PS0503` | SinkFailed |", "| **PS0503** | SinkFail |", "names PS0503 SinkFail, the registry says SinkFailed")]
    public void Validate_SpecTableThatDiffers_Fails(string file, string find, string replace, string expected)
    {
        using var tree = ValidationTree.Create();
        tree.Write(file, Mutate(tree.Read(file), find, replace));

        CliOutput result = tree.Validate();

        Assert.AreEqual(1, result.ExitCode, result.Output);
        StringAssert.Contains(result.Error, "[spec-table] ");
        StringAssert.Contains(result.Error, expected);
    }

    [TestMethod]
    public void Validate_SpecTables_IgnorePlaceholdersProseAndFencedBlocks()
    {
        using var tree = ValidationTree.Create();

        CliOutput result = tree.Validate();

        Assert.AreEqual(0, result.ExitCode, result.Error);
        Assert.IsFalse(result.Error.Contains("InFence", StringComparison.Ordinal) || result.Error.Contains("PS04xx", StringComparison.Ordinal));
        StringAssert.Contains(result.Output, "5 spec code table rows compared");
    }

    [TestMethod]
    public void Validate_RaiseSiteWithAnUnregisteredCodeLiteral_FailsWithFileAndLine()
    {
        using var tree = ValidationTree.Create();
        tree.Write("src/PowerSharp.Primitives/Other.cs", "namespace N;\n\ninternal static class Other\n{\n    internal const string Code = \"PS0999\";\n    internal const string Lint = \"PSL3899\";\n}\n");

        CliOutput result = tree.Validate();

        Assert.AreEqual(1, result.ExitCode);
        StringAssert.Contains(result.Error, "[unregistered-raise] src/PowerSharp.Primitives/Other.cs:5 uses the code PS0999, which is not in the registry.");
        StringAssert.Contains(result.Error, "src/PowerSharp.Primitives/Other.cs:6 uses the code PSL3899");
    }

    [TestMethod]
    public void Validate_RaiseSiteWithAnUnregisteredDescriptor_Fails()
    {
        using var tree = ValidationTree.Create();
        tree.Write("src/PowerSharp.Primitives/Other.cs", "namespace N;\n\ninternal static class Other\n{\n    internal static void M(object r)\n    {\n        r.Report(PowerSharp.Primitives.Diagnostics.DiagnosticDescriptors.NoSuchDiagnostic);\n    }\n}\n");

        CliOutput result = tree.Validate();

        Assert.AreEqual(1, result.ExitCode);
        StringAssert.Contains(result.Error, "[unregistered-raise] src/PowerSharp.Primitives/Other.cs:7 uses DiagnosticDescriptors.NoSuchDiagnostic, which is not a registered diagnostic.");
    }

    [TestMethod]
    [DataRow("r.Report(DiagnosticDescriptors.PerCodeCapReached, (\"count\", 3));", "the placeholder code of the template missing")]
    [DataRow("r.Report(DiagnosticDescriptors.PerCodeCapReached, (\"count\", 3), (\"code\", 1), (\"extra\", 2));", "the argument extra that the template does not have")]
    [DataRow("r.Report(DiagnosticDescriptors.PerCodeCapReached, (\"count\", 3), (\"cod\", 1));", "the placeholder code of the template missing and the argument cod that the template does not have")]
    [DataRow("r.Report(DiagnosticDescriptors.ConcurrentMutation, (\"value\", 1));", "the argument value that the template does not have")]
    [DataRow("r.Report(DiagnosticDescriptors.PerCodeCapReached, new(\"count\", \"1\"));", "the placeholder code of the template missing")]
    [DataRow("r.Report(DiagnosticDescriptors.PerCodeCapReached, [new KeyValuePair<string, string>(\"count\", \"1\")]);", "the placeholder code of the template missing")]
    [DataRow("r.Report(DiagnosticDescriptors.PerCodeCapReached, Arg(\"count\", 1));", "the placeholder code of the template missing")]
    [DataRow("r.Report(location, DiagnosticDescriptors.PerCodeCapReached, (\"count\", 1), (\"code\", Other(\"nested\", 2)), (\"extra\", 1));", "the argument extra")]
    [DataRow("r.Report(descriptor: DiagnosticDescriptors.PerCodeCapReached, (\"count\", 1));", "the placeholder code of the template missing")]
    [DataRow("r.ReportAndThrow(DiagnosticDescriptors.PerCodeCapReached, new FailedException(a), a.Location, [new KeyValuePair<string, string>(\"count\", \"1\")]);", "the placeholder code of the template missing")]
    public void Validate_RaiseSiteWhoseArgumentsDifferFromTheTemplate_Fails(string call, string expected)
    {
        using var tree = ValidationTree.Create();
        tree.Write("src/PowerSharp.Primitives/Other.cs", "namespace N;\n\ninternal static class Other\n{\n    internal static void M(object r)\n    {\n        " + call + "\n    }\n}\n");

        CliOutput result = tree.Validate();

        Assert.AreEqual(1, result.ExitCode, result.Output);
        StringAssert.Contains(result.Error, "[raise-arguments] src/PowerSharp.Primitives/Other.cs:7 raises ");
        StringAssert.Contains(result.Error, expected);
    }

    [TestMethod]
    [DataRow("r.Report(DiagnosticDescriptors.PerCodeCapReached, (\"count\", 1), (\"code\", \"PS0101\"));")]
    [DataRow("r.Report(DiagnosticDescriptors.PerCodeCapReached, (\"code\", 1), (\"count\", 2));")]
    [DataRow("r.Report(DiagnosticDescriptors.PerCodeCapReached, new(\"count\", \"1\"), new(\"code\", \"2\"));")]
    [DataRow("r.Report(DiagnosticDescriptors.PerCodeCapReached, [new KeyValuePair<string, string>(\"count\", \"1\"), new KeyValuePair<string, string>(\"code\", \"2\")]);")]
    [DataRow("r.Report(DiagnosticDescriptors.PerCodeCapReached, Arg(\"count\", 1), Arg(\"code\", Nested(\"x\", 2)));")]
    [DataRow("r.Report(DiagnosticDescriptors.ConcurrentMutation, new DiagnosticLocation(\"slide\", 3));")]
    [DataRow("r.Report(Location(\"part\"), DiagnosticDescriptors.PerCodeCapReached, key: \"k\", args: [(\"count\", 1), (\"code\", 2)]);")]
    [DataRow("var d = DiagnosticDescriptors.PerCodeCapReached;")]
    [DataRow("r.Report(DiagnosticDescriptors.PerCodeCapReached, makeArguments());")]
    [DataRow("r.ReportAndThrow(DiagnosticDescriptors.PerCodeCapReached, new FailedException(a), a.Location, [new KeyValuePair<string, string>(\"count\", \"1\"), new KeyValuePair<string, string>(\"code\", a.Code.Value)]);")]
    public void Validate_RaiseSiteThatMatchesTheTemplateOrCannotBeRead_Passes(string call)
    {
        using var tree = ValidationTree.Create();
        tree.Write("src/PowerSharp.Primitives/Other.cs", "namespace N;\n\ninternal static class Other\n{\n    internal static void M(object r)\n    {\n        " + call + "\n    }\n}\n");

        CliOutput result = tree.Validate();

        Assert.AreEqual(0, result.ExitCode, result.Error);
    }

    [TestMethod]
    [DataRow("reporter.Report(DiagnosticDescriptors.PerCodeCapReached);")]
    [DataRow("_reporter?.Report(DiagnosticDescriptors.PerCodeCapReached, new DiagnosticLocation(PartName: name), deduplicationKey: \"k\");")]
    [DataRow("session.Scope.Diagnostics.Report(DiagnosticDescriptors.PerCodeCapReached, location, default, key);")]
    [DataRow("reporter.Report(DiagnosticDescriptors.PerCodeCapReached, location, []);")]
    [DataRow("reporter.Report(DiagnosticDescriptors.PerCodeCapReached, arguments: default);")]
    [DataRow("reporter.Report(b ? DiagnosticDescriptors.PerCodeCapReached : DiagnosticDescriptors.ConcurrentMutation, location);")]
    public void Validate_CallOfTheReporterWithoutArguments_FailsWhenTheTemplateHasPlaceholders(string call)
    {
        using var tree = ValidationTree.Create();
        tree.Write("src/PowerSharp.Primitives/Other.cs", "namespace N;\n\ninternal static class Other\n{\n    internal static void M(object r)\n    {\n        " + call + "\n    }\n}\n");

        CliOutput result = tree.Validate();

        Assert.AreEqual(1, result.ExitCode, result.Output);
        StringAssert.Contains(result.Error, "[raise-arguments] src/PowerSharp.Primitives/Other.cs:7 raises PS0501 PerCodeCapReached with the placeholder code, count of the template missing");
    }

    [TestMethod]
    [DataRow("reporter.Report(DiagnosticDescriptors.PerCodeCapReached, location, arguments);", true)]
    [DataRow("reporter.Report(DiagnosticDescriptors.PerCodeCapReached, arguments: MakeArguments(1, 2));", true)]
    [DataRow("Reports.Report(reporter, DiagnosticDescriptors.PerCodeCapReached, 3, \"text\");", true)]
    [DataRow("var d = DiagnosticDescriptors.PerCodeCapReached;", true)]
    [DataRow("if (reporter.IsEnabled(DiagnosticDescriptors.PerCodeCapReached)) { }", false)]
    [DataRow("var d = DiagnosticDescriptors.ConcurrentMutation;", false)]
    public void Validate_RaiseSiteThatCannotBeResolved_IsListedWithItsPlace(string call, bool isListed)
    {
        using var tree = ValidationTree.Create();
        tree.Write("src/PowerSharp.Primitives/Other.cs", "namespace N;\n\ninternal static class Other\n{\n    internal static void M(object r)\n    {\n        " + call + "\n    }\n}\n");

        CliOutput result = tree.Validate();

        Assert.AreEqual(0, result.ExitCode, result.Error);
        Assert.AreEqual(isListed, result.Output.Contains("Not resolved: src/PowerSharp.Primitives/Other.cs:7 PS0501 PerCodeCapReached.", StringComparison.Ordinal), result.Output);
    }

    [TestMethod]
    public void Validate_CodesInCommentsAndInGeneratedDescriptors_AreNotRaiseSites()
    {
        using var tree = ValidationTree.Create();
        tree.Write("src/PowerSharp.Primitives/Other.cs", """"
            // "PS0999" in a line comment
            /* "PS0998" and DiagnosticDescriptors.Missing in a block comment
               over two lines */
            #if DEBUG
            #warning "PS0997"
            #endif
            namespace N;

            /// <summary>The code "PS0996" in documentation, DiagnosticDescriptors.AlsoMissing.</summary>
            internal static class Other
            {
                internal const string Text = "see PS0995 for details";
                internal const char Quote = '"';
                internal const string Verbatim = @"PS0994";
                internal const string Escaped = @"x""PS0000""y";
                internal const string Raw = """
                    PS0993
                    """;
                internal static string Interpolated(int n) => $"{n} {(n > 0 ? "PS0990" : "b")} text";
                internal const string After = "PS0992";
            }
            """");
        tree.Write("src/PowerSharp.Rendering/Diagnostics/DiagnosticDescriptors.g.cs", "internal static partial class DiagnosticDescriptors { static string S = \"PS0991\"; }\n");

        CliOutput result = tree.Validate();

        Assert.AreEqual(1, result.ExitCode, result.Output);
        StringAssert.Contains(result.Error, "uses the code PS0994");
        StringAssert.Contains(result.Error, "uses the code PS0993");
        StringAssert.Contains(result.Error, "uses the code PS0992");
        foreach (string notASite in new[] { "PS0999", "PS0998", "PS0997", "PS0996", "PS0995", "PS0991", "PS0990", "PS0000", "Missing", "AlsoMissing" })
        {
            Assert.IsFalse(result.Error.Contains(notASite, StringComparison.Ordinal), notASite + " is not a raise site:\n" + result.Error);
        }
    }

    [TestMethod]
    public void Validate_NotesCountRaiseSitesWhoseArgumentsCannotBeRead()
    {
        using var tree = ValidationTree.Create();
        tree.Write("src/PowerSharp.Primitives/Other.cs", "namespace N;\n\ninternal static class Other\n{\n    internal static void M(object r, bool b)\n    {\n        r.Report(DiagnosticDescriptors.PerCodeCapReached, makeArguments());\n        r.Report(b ? DiagnosticDescriptors.PerCodeCapReached : DiagnosticDescriptors.TotalCapReached);\n    }\n}\n");

        CliOutput result = tree.Validate();

        Assert.AreEqual(0, result.ExitCode, result.Error);
        StringAssert.Contains(result.Output, "2 raise sites with their arguments compared, 3 without a recognizable argument list");
    }

    [TestMethod]
    public void Tokenize_KeepsLineNumbersAcrossCommentsStringsAndDirectives()
    {
        string source = "// one\n/* two\nthree */ a\n#if X\n#endif\n\"four\\\"\" b @\"five\n\"\"six\" c $\"\"\"\n  seven\n  \"\"\" d 'x' e 12.5 f\n";

        List<RegistryValidator.Token> tokens = RegistryValidator.Tokenize(source);

        string[] shown = [.. tokens.Select(t => t.Kind == RegistryValidator.TokenKind.String ? "\"" + t.Text + "\"@" + t.Line : t.Text + "@" + t.Line)];
        string[] expected = ["a@3", "\"four\\\"\"@6", "b@6", "\"five\n\"six\"@6", "c@7", "\"seven\"@7", "d@9", "e@9", "12.5@9", "f@9"];
        CollectionAssert.AreEqual(expected, shown);
    }

    [TestMethod]
    public void Run_ValidateUsageErrors_ExitWithTwo()
    {
        using var tree = ValidationTree.Create();

        Assert.AreEqual(2, tree.Run("generate", "--previous", "x.json").ExitCode);
        Assert.AreEqual(2, tree.Run("validate", "--check").ExitCode);
        Assert.AreEqual(2, tree.Run("validate", "--previous").ExitCode);
        CliOutput help = tree.Run("help");
        StringAssert.Contains(help.Output, "validate [--previous");
    }

    [TestMethod]
    public void Validate_RegistryFileMissing_Fails()
    {
        using var tree = ValidationTree.Create();
        File.Delete(Path.Combine(tree.Root, "eng", "diagnostics", "registry.json"));

        CliOutput result = tree.Validate();

        Assert.AreEqual(1, result.ExitCode);
        StringAssert.Contains(result.Error, "[registry] eng/diagnostics/registry.json does not exist.");
    }

    [TestMethod]
    [DataRow("\"remediation\": \"Use a reference from the last DeckView, or read the deck again to get the current references.\"", "\"remediation\": \"\"", "PSA3801 ElementNotFound has no remediation text")]
    [DataRow("\"remediation\": \"Use a reference from the last DeckView, or read the deck again to get the current references.\"", "\"remediation\": \"   \"", "PSA3801 ElementNotFound has no remediation text")]
    [DataRow("\"remediation\": \"Use a reference from the last DeckView, or read the deck again to get the current references.\"", "\"remediation\": \"Use a reference from the last DeckView.\"", "PSA3801 ElementNotFound has only 39 characters of remediation text")]
    [DataRow("\"remediation\": \"Use a reference from the last DeckView, or read the deck again to get the current references.\"", "\"remediation\": \"  Use a reference from the last DeckView.  \"", "only 39 characters")]
    [DataRow("\"remediation\": \"Give the slide a title in its title placeholder, or turn the lint rule off for this deck.\"", "\"remediation\": \"Add a title.\"", "PSL3801 UnreadableTitle has only 12 characters of remediation text")]
    [DataRow("\"remediation\": \"Give the slide a title in its title placeholder, or turn the lint rule off for this deck.\"", "\"remediation\": \"\"", "PSL3801 UnreadableTitle has no remediation text")]
    public void Validate_ActivePsaOrPslWithShortRemediation_FailsTheGate(string find, string replace, string expected)
    {
        using var tree = ValidationTree.Create();
        tree.SetRegistry(Mutate(BaseRegistry, find, replace));
        Assert.AreEqual(0, tree.Generate().ExitCode);

        CliOutput result = tree.Validate();

        Assert.AreEqual(1, result.ExitCode, result.Output);
        StringAssert.Contains(result.Error, "[remediation] ");
        StringAssert.Contains(result.Error, expected);
        StringAssert.Contains(result.Error, "at least 40 characters");
    }

    [TestMethod]
    public void Validate_RemediationOfExactlyFortyCharacters_Passes()
    {
        const string Forty = "Read the deck again and rebuild the plan";
        Assert.AreEqual(40, Forty.Length);
        using var tree = ValidationTree.Create();
        tree.SetRegistry(Mutate(BaseRegistry, "Use a reference from the last DeckView, or read the deck again to get the current references.", "  " + Forty + "  "));
        Assert.AreEqual(0, tree.Generate().ExitCode);

        CliOutput result = tree.Validate();

        Assert.AreEqual(0, result.ExitCode, result.Error);
        StringAssert.Contains(result.Output, "validate: passed.");
    }

    [TestMethod]
    public void Validate_RetiredPsaWithoutRemediation_IsNotGated()
    {
        using var tree = ValidationTree.Create();
        tree.SetRegistry(Mutate(
            BaseRegistry,
            "\"remediation\": \"Use a reference from the last DeckView, or read the deck again to get the current references.\", \"status\": \"active\", \"since\": \"1.0.0\"",
            "\"remediation\": \"\", \"status\": \"retired\", \"since\": \"1.0.0\", \"retiredIn\": \"1.1.0\""));
        Assert.AreEqual(0, tree.Generate().ExitCode);

        CliOutput result = tree.Validate();

        Assert.AreEqual(0, result.ExitCode, result.Error);
    }

    [TestMethod]
    public void Validate_PsWithoutRemediation_WarnsAndPasses()
    {
        using var tree = ValidationTree.Create();
        tree.SetRegistry(Mutate(BaseRegistry, "\"remediation\": \"Raise MaxTotal.\"", "\"remediation\": \"\""));
        Assert.AreEqual(0, tree.Generate().ExitCode);

        CliOutput result = tree.Validate();

        Assert.AreEqual(0, result.ExitCode, result.Error);
        StringAssert.Contains(result.Output, "warning: PS0502 TotalCapReached has no remediation text");
        StringAssert.Contains(result.Output, "validate: passed.");
        StringAssert.Contains(result.Output, "1 active PS codes have no remediation text");
        Assert.IsFalse(result.Output.Contains("warning: PS0501", StringComparison.Ordinal), "A PS code with remediation text is not a warning.");
        Assert.IsFalse(result.Output.Contains("warning: PS0503", StringComparison.Ordinal), "A retired code is not a warning.");
    }

    [TestMethod]
    public void Validate_ManyWarnings_AreSummarizedAfterTheFirstFive()
    {
        using var tree = ValidationTree.Create();
        var extra = new StringBuilder();
        for (int number = 10; number < 17; number++)
        {
            extra.Append("    {\"code\": \"PS05").Append(number).Append("\", \"name\": \"Extra").Append(number).Append("\", \"kind\": \"diagnostic\", \"chapter\": 5, \"severity\": \"info\", \"category\": \"Limits\", \"message\": \"Extra.\", \"remediation\": \"\", \"status\": \"active\", \"since\": \"1.0.0\", \"requirements\": []},\n");
        }

        tree.SetRegistry(Mutate(BaseRegistry, "\"codes\": [\n", "\"codes\": [\n" + extra));
        Assert.AreEqual(0, tree.Generate().ExitCode);

        CliOutput result = tree.Validate();

        Assert.AreEqual(0, result.ExitCode, result.Error);
        Assert.AreEqual(5, result.Output.Split('\n').Count(line => line.Contains("validate: warning: PS05", StringComparison.Ordinal) && line.Contains("has no remediation text", StringComparison.Ordinal)));
        StringAssert.Contains(result.Output, "validate: warning: 2 more warnings are not shown (7 in all).");
    }

    [TestMethod]
    public void Validate_DebtList_ExemptsListedCodesOnly()
    {
        using var tree = ValidationTree.Create();
        tree.SetRegistry(Mutate(Mutate(BaseRegistry, "Use a reference from the last DeckView, or read the deck again to get the current references.", "Short."), "Give the slide a title in its title placeholder, or turn the lint rule off for this deck.", "Short."));
        Assert.AreEqual(0, tree.Generate().ExitCode);
        tree.Write("eng/diagnostics/remediation-debt.json", "{\"schemaVersion\": 1, \"codes\": [\"PSA3801\"]}\n");

        CliOutput result = tree.Validate();

        Assert.AreEqual(1, result.ExitCode, result.Output);
        StringAssert.Contains(result.Error, "[remediation] PSL3801 UnreadableTitle has only 6 characters");
        Assert.IsFalse(result.Error.Contains("PSA3801", StringComparison.Ordinal), "A listed code is exempt:\n" + result.Error);
        StringAssert.Contains(result.Output, "Remediation: 1 active PSA and PSL codes are still on the debt list");

        tree.Write("eng/diagnostics/remediation-debt.json", "{\"schemaVersion\": 1, \"codes\": [\"PSA3801\", \"PSL3801\"]}\n");
        CliOutput exempt = tree.Validate();

        Assert.AreEqual(0, exempt.ExitCode, exempt.Error);
        StringAssert.Contains(exempt.Output, "Remediation: 2 active PSA and PSL codes are still on the debt list");
    }

    [TestMethod]
    public void Validate_StaleDebtEntries_WarnSoTheListOnlyShrinks()
    {
        using var tree = ValidationTree.Create();
        tree.Write("eng/diagnostics/remediation-debt.json", "{\"schemaVersion\": 1, \"codes\": [\"PSA3801\", \"PS0501\", \"PSA3899\", \"PS0503\"]}\n");

        CliOutput result = tree.Validate();

        Assert.AreEqual(0, result.ExitCode, result.Error);
        StringAssert.Contains(result.Output, "warning: PSA3801 now has remediation text and is still listed in eng/diagnostics/remediation-debt.json");
        StringAssert.Contains(result.Output, "warning: PS0501 is listed in eng/diagnostics/remediation-debt.json but is not an active PSA or PSL code");
        StringAssert.Contains(result.Output, "warning: PSA3899 is listed in eng/diagnostics/remediation-debt.json but is not an active PSA or PSL code");
        StringAssert.Contains(result.Output, "warning: PS0503 is listed in eng/diagnostics/remediation-debt.json but is not an active PSA or PSL code");
    }

    [TestMethod]
    [DataRow("{ \"codes\": [", "is not valid JSON")]
    [DataRow("[\"PSA3801\"]", "must be an object with a codes array")]
    [DataRow("{\"codes\": \"PSA3801\"}", "must be an object with a codes array")]
    [DataRow("{\"codes\": [\"PSA3801\", 7, \"nope\"]}", "holds an entry that is not a code: 7")]
    public void Validate_MalformedDebtList_Fails(string text, string expected)
    {
        using var tree = ValidationTree.Create();
        tree.Write("eng/diagnostics/remediation-debt.json", text + "\n");

        CliOutput result = tree.Validate();

        Assert.AreEqual(1, result.ExitCode, result.Output);
        StringAssert.Contains(result.Error, "[registry] eng/diagnostics/remediation-debt.json");
        StringAssert.Contains(result.Error, expected);
    }

    [TestMethod]
    public void RemediationDebtList_Committed_IsSortedAndHasNoDuplicates()
    {
        string path = Path.Combine(RepositoryRoot(), "eng", "diagnostics", "remediation-debt.json");
        using var debt = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
        string[] listed = [.. debt.RootElement.GetProperty("codes").EnumerateArray().Select(e => e.GetString()!)];

        CollectionAssert.AreEqual(listed.Order(StringComparer.Ordinal).ToArray(), listed, "The debt list is kept in ordinal order.");
        Assert.AreEqual(listed.Length, listed.Distinct(StringComparer.Ordinal).Count(), "The debt list repeats a code.");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)] // It validates every code against the sources and the spec of the whole repository, so it grows with them.
    public void Validate_CommittedRepository_Passes()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = CodeRegistryTool.Run(["validate", "--root", RepositoryRoot()], output, error, string.Empty);

        Assert.AreEqual(0, exitCode, error.ToString());
        StringAssert.Contains(output.ToString(), "validate: passed.");
        StringAssert.Contains(output.ToString(), "spec code table rows compared");
    }

    private static string Mutate(string text, string find, string replace)
    {
        Assert.Contains(find, text, StringComparison.Ordinal, "The fixture no longer contains: " + find);
        return text.Replace(find, replace, StringComparison.Ordinal);
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
    }

    private sealed record CliOutput(int ExitCode, string Output, string Error);

    /// <summary>A repository in a temporary folder with a valid registry, generated files, spec chapters and a source file.</summary>
    private sealed class ValidationTree : IDisposable
    {
        private ValidationTree(string root)
        {
            Root = root;
        }

        public string Root { get; }

        public static ValidationTree Create()
        {
            string root = Path.Combine(Path.GetTempPath(), "powersharp-coderegistry-validation-tests", Guid.NewGuid().ToString("N"));
            var tree = new ValidationTree(root);
            tree.Write("PowerSharp.slnx", "<Solution />\n");
            tree.Write("eng/Version.props", "<Project>\n  <PropertyGroup>\n    <VersionPrefix>1.2.3</VersionPrefix>\n  </PropertyGroup>\n</Project>\n");
            tree.Write("eng/Packaging.props", "<Project>\n  <PropertyGroup>\n    <PowerSharpRepositoryUrl Condition=\"'$(PowerSharpRepositoryUrl)' == ''\">https://example.test/PowerSharp</PowerSharpRepositoryUrl>\n  </PropertyGroup>\n</Project>\n");
            tree.Write("eng/diagnostics/registry.json", BaseRegistry + "\n");
            tree.Write("src/PowerSharp.Primitives/PowerSharp.Primitives.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
            tree.Write("src/PowerSharp/PowerSharp.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <ProjectReference Include=\"..\\PowerSharp.Primitives\\PowerSharp.Primitives.csproj\" />\n  </ItemGroup>\n</Project>\n");
            tree.Write("src/PowerSharp.Primitives/Raising.cs", BaseSource + "\n");
            tree.Write("docs/spec/01-architecture.md", Spec01 + "\n");
            tree.Write("docs/spec/05-diagnostics-limits-resources.md", Spec05 + "\n");
            tree.Write("docs/spec/38-ai-agent-interface.md", Spec38 + "\n");
            tree.Write("docs/spec/README.md", "# Spec\n");
            CliOutput generated = tree.Generate();
            Assert.AreEqual(0, generated.ExitCode, generated.Error);
            return tree;
        }

        public CliOutput Generate()
        {
            return Run("generate");
        }

        public CliOutput Validate(string? previous = null)
        {
            return previous is null ? Run("validate") : Run("validate", "--previous", previous);
        }

        public CliOutput Run(params string[] args)
        {
            using var output = new StringWriter { NewLine = "\n" };
            using var error = new StringWriter { NewLine = "\n" };
            int exitCode = CodeRegistryTool.Run([.. args, "--root", Root], output, error, Root);
            return new CliOutput(exitCode, output.ToString(), error.ToString());
        }

        public void SetRegistry(string json)
        {
            Write("eng/diagnostics/registry.json", json + "\n");
        }

        public string WritePrevious(string json)
        {
            Write("previous/registry.json", json + "\n");
            return Path.Combine(Root, "previous", "registry.json");
        }

        public string Read(string relative)
        {
            return File.ReadAllText(Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar)), Encoding.UTF8);
        }

        public void Write(string relative, string content)
        {
            string path = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content, new UTF8Encoding(false));
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
                // Best effort: a locked temp folder must not fail the test.
            }
        }
    }
}
