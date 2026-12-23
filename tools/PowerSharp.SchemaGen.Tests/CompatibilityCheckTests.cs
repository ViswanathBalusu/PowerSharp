using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.SchemaGen.Tests;

/// <summary>
/// The schema compatibility policy (T38.10.03, FR-AIX-202): a document that only grows needs a higher minor version, a document from
/// which something is removed or whose type changes needs a higher major version, checked against the schemas of the previous release.
/// The expected classifications below follow <c>docs/agents/schema-versioning.md</c>.
/// </summary>
[TestClass]
public sealed class CompatibilityCheckTests
{
    private const string IdBase = "https://schemas.powersharp.dev/agent/";

    // ------------------------------------------------------------------ the classification of one change

    // Each case: name, baseline, current, expected changes as "Kind pointer" lines. Single quotes stand for double quotes.
    private static readonly (string Name, string Baseline, string Current, string[] Expected)[] s_cases =
    [
        ("identical", "{'type':'object'}", "{'type':'object'}", []),
        ("text for people", "{'title':'a','description':'a','examples':[1],'default':1,'$comment':'a'}", "{'title':'b','description':'b','examples':[2],'default':2,'$comment':'b'}", []),
        ("the root $id is the version, not a change", "{'$id':'a/1.0/x'}", "{'$id':'a/1.1/x'}", []),
        (
            "optional property added",
            "{'type':'object','properties':{'a':{'type':'string'}}}",
            "{'type':'object','properties':{'a':{'type':'string'},'b':{'type':'integer'}}}",
            ["Compatible /properties/b"]),
        (
            "property removed",
            "{'type':'object','properties':{'a':{'type':'string'},'b':{'type':'integer'}}}",
            "{'type':'object','properties':{'a':{'type':'string'}}}",
            ["Breaking /properties/b"]),
        (
            "required property added",
            "{'type':'object','properties':{'a':{'type':'string'}}}",
            "{'type':'object','properties':{'a':{'type':'string'},'b':{'type':'integer'}},'required':['b']}",
            ["Compatible /properties/b", "Breaking /required"]),
        (
            "existing property becomes required",
            "{'type':'object','properties':{'a':{'type':'string'}}}",
            "{'type':'object','properties':{'a':{'type':'string'}},'required':['a']}",
            ["Breaking /required"]),
        (
            "required property becomes optional",
            "{'type':'object','properties':{'a':{'type':'string'}},'required':['a']}",
            "{'type':'object','properties':{'a':{'type':'string'}}}",
            ["Compatible /required"]),
        ("type changed", "{'properties':{'a':{'type':'string'}}}", "{'properties':{'a':{'type':'integer'}}}", ["Breaking /properties/a/type"]),
        ("type widened is still a type change", "{'type':'string'}", "{'type':['string','null']}", ["Breaking /type"]),
        ("type removed", "{'type':'string'}", "{}", ["Breaking /type"]),
        ("enum value added", "{'enum':['a','b']}", "{'enum':['a','b','c']}", ["Compatible /enum"]),
        ("enum value removed", "{'enum':['a','b']}", "{'enum':['a']}", ["Breaking /enum"]),
        ("enum added", "{'type':'string'}", "{'type':'string','enum':['a']}", ["Breaking /enum"]),
        ("enum dropped", "{'type':'string','enum':['a']}", "{'type':'string'}", ["Compatible /enum"]),
        ("minimum raised", "{'minimum':0}", "{'minimum':1}", ["Breaking /minimum"]),
        ("minimum lowered", "{'minimum':1}", "{'minimum':0}", ["Compatible /minimum"]),
        ("minimum added", "{'type':'integer'}", "{'type':'integer','minimum':0}", ["Breaking /minimum"]),
        ("minimum removed", "{'type':'integer','minimum':0}", "{'type':'integer'}", ["Compatible /minimum"]),
        ("maximum lowered", "{'maximum':10}", "{'maximum':9}", ["Breaking /maximum"]),
        ("maximum raised", "{'maximum':10}", "{'maximum':11}", ["Compatible /maximum"]),
        ("maxLength raised", "{'maxLength':4}", "{'maxLength':8}", ["Compatible /maxLength"]),
        ("minItems raised", "{'minItems':1}", "{'minItems':2}", ["Breaking /minItems"]),
        ("exclusiveMaximum lowered", "{'exclusiveMaximum':5.5}", "{'exclusiveMaximum':5.25}", ["Breaking /exclusiveMaximum"]),
        ("pattern changed", "{'pattern':'^a'}", "{'pattern':'^b'}", ["Breaking /pattern"]),
        ("pattern removed", "{'pattern':'^a'}", "{}", ["Compatible /pattern"]),
        ("const changed", "{'const':'a'}", "{'const':'b'}", ["Breaking /const"]),
        ("$ref changed", "{'$ref':'#/$defs/a'}", "{'$ref':'#/$defs/b'}", ["Breaking /$ref"]),
        ("uniqueItems required", "{'type':'array'}", "{'type':'array','uniqueItems':true}", ["Breaking /uniqueItems"]),
        ("uniqueItems dropped", "{'type':'array','uniqueItems':true}", "{'type':'array','uniqueItems':false}", ["Compatible /uniqueItems"]),
        ("additional properties forbidden", "{'type':'object'}", "{'type':'object','additionalProperties':false}", ["Breaking /additionalProperties"]),
        ("additional properties allowed", "{'type':'object','additionalProperties':false}", "{'type':'object'}", ["Compatible /additionalProperties"]),
        (
            "additional properties constrained",
            "{'additionalProperties':true}",
            "{'additionalProperties':{'type':'string'}}",
            ["Breaking /additionalProperties/type"]),
        ("items retyped", "{'items':{'type':'string'}}", "{'items':{'type':'integer'}}", ["Breaking /items/type"]),
        ("items gain a limit", "{'items':{'type':'string'}}", "{'items':{'type':'string','maxLength':3}}", ["Breaking /items/maxLength"]),
        ("a definition added", "{'$defs':{'a':{'type':'string'}}}", "{'$defs':{'a':{'type':'string'},'b':{'type':'integer'}}}", ["Compatible /$defs/b"]),
        ("a definition removed", "{'$defs':{'a':{'type':'string'},'b':{'type':'integer'}}}", "{'$defs':{'a':{'type':'string'}}}", ["Breaking /$defs/b"]),
        (
            "a definition changed",
            "{'$defs':{'a':{'type':'object','properties':{'x':{'type':'string'}}}}}",
            "{'$defs':{'a':{'type':'object','properties':{'x':{'type':'string'},'y':{'type':'string'}}}}}",
            ["Compatible /$defs/a/properties/y"]),
        ("a pointer is escaped", "{'properties':{'a/b':{'type':'string'},'c~d':{'type':'string'}}}", "{'properties':{}}", ["Breaking /properties/a~1b", "Breaking /properties/c~0d"]),
        ("an alternative added", "{'oneOf':[{'$ref':'#/$defs/a'}]}", "{'oneOf':[{'$ref':'#/$defs/a'},{'$ref':'#/$defs/b'}]}", ["Compatible /oneOf/1"]),
        ("an alternative removed", "{'anyOf':[{'type':'string'},{'type':'integer'}]}", "{'anyOf':[{'type':'string'}]}", ["Breaking /anyOf/1"]),
        ("alternatives reordered", "{'oneOf':[{'type':'string'},{'type':'integer'}]}", "{'oneOf':[{'type':'integer'},{'type':'string'}]}", []),
        (
            "an alternative grew",
            "{'oneOf':[{'type':'string'},{'type':'object','properties':{'a':{'type':'string'}}}]}",
            "{'oneOf':[{'type':'string'},{'type':'object','properties':{'a':{'type':'string'},'b':{'type':'string'}}}]}",
            ["Compatible /oneOf/1/properties/b"]),
        ("a schema added to allOf", "{'allOf':[{'minimum':0}]}", "{'allOf':[{'minimum':0},{'maximum':9}]}", ["Breaking /allOf/1"]),
        ("a schema removed from allOf", "{'allOf':[{'minimum':0},{'maximum':9}]}", "{'allOf':[{'minimum':0}]}", ["Compatible /allOf/1"]),
        ("anyOf added", "{'type':'string'}", "{'type':'string','anyOf':[{'minLength':1}]}", ["Breaking /anyOf"]),
        ("prefixItems extended", "{'prefixItems':[{'type':'string'}]}", "{'prefixItems':[{'type':'string'},{'type':'string'}]}", ["Breaking /prefixItems/1"]),
        ("a schema that accepted nothing", "{'items':false}", "{'items':{'type':'string'}}", ["Compatible /items"]),
        ("a schema that accepts nothing", "{'items':{'type':'string'}}", "{'items':false}", ["Breaking /items"]),
        ("true becomes a constraint", "{'items':true}", "{'items':{'type':'string'}}", ["Breaking /items/type"]),
        ("a keyword the policy does not know", "{'x-flavour':'a'}", "{'x-flavour':'b'}", ["Breaking /x-flavour"]),
        ("a keyword the policy does not know is added", "{}", "{'dependentRequired':{'a':['b']}}", ["Breaking /dependentRequired"]),
        (
            "several changes keep document order",
            "{'type':'object','properties':{'a':{'type':'string','maxLength':5},'z':{'type':'string'}},'required':['a']}",
            "{'type':'object','properties':{'a':{'type':'string','maxLength':9},'b':{'type':'string'}},'required':['a','b']}",
            ["Compatible /properties/a/maxLength", "Compatible /properties/b", "Breaking /properties/z", "Breaking /required"]),
    ];

    [TestMethod]
    public void Diff_ClassifiesEveryChange_AsTheVersioningDocumentSays()
    {
        foreach ((string name, string baseline, string current, string[] expected) in s_cases)
        {
            IReadOnlyList<SchemaChange> changes = SchemaDiff.Compare(Parse(baseline), Parse(current));

            CollectionAssert.AreEqual(expected, changes.Select(static change => change.Kind + " " + change.Pointer).ToArray(), name);
        }
    }

    [TestMethod]
    public void Diff_DescribesWhatChanged()
    {
        IReadOnlyList<SchemaChange> changes = SchemaDiff.Compare(
            Parse("{'properties':{'a':{'type':'integer','minimum':0,'enum':[1,2]}}}"),
            Parse("{'properties':{'a':{'type':'integer','minimum':3,'enum':[2,5]}}}"));

        Assert.AreEqual(
            "Breaking /properties/a/enum: enum value 1 removed\n"
            + "Compatible /properties/a/enum: enum value 5 added\n"
            + "Breaking /properties/a/minimum: 'minimum' raised from 0 to 3",
            string.Join('\n', changes.Select(static change => change.Kind + " " + change.Pointer + ": " + change.Description)));
    }

    [TestMethod]
    public void Diff_AMalformedKeywordValue_DoesNotThrow()
    {
        // The documents are valid against the meta-schema when they come from the generator, but the check also reads files that people write.
        IReadOnlyList<SchemaChange> changes = SchemaDiff.Compare(Parse("{'required':'a','enum':3,'properties':4}"), Parse("{'required':['a'],'enum':[1],'properties':{'b':{}}}"));

        Assert.IsNotEmpty(changes);
    }

    // ------------------------------------------------------------------ the version that a change needs

    [TestMethod]
    public void Compare_NoChange_NeedsNoVersion()
    {
        DocumentCompatibility result = CompatibilityCheck.Compare("a.schema.json", Doc("a", "1.0", "'a':{'type':'string'}"), Doc("a", "1.0", "'a':{'type':'string'}"));

        Assert.IsNull(result.Problem);
        Assert.AreEqual(VersionBump.None, result.Required);
        Assert.IsEmpty(result.Changes);
    }

    [TestMethod]
    public void Compare_AnAddition_NeedsAMinorVersion()
    {
        string baseline = Doc("a", "1.2", "'a':{'type':'string'}");
        string added = "'a':{'type':'string'},'b':{'type':'string'}";

        DocumentCompatibility same = CompatibilityCheck.Compare("a.schema.json", baseline, Doc("a", "1.2", added));
        DocumentCompatibility minor = CompatibilityCheck.Compare("a.schema.json", baseline, Doc("a", "1.3", added));
        DocumentCompatibility major = CompatibilityCheck.Compare("a.schema.json", baseline, Doc("a", "2.0", added));

        Assert.AreEqual(VersionBump.Minor, same.Required);
        Assert.AreEqual("additions since 1.2 need a minor version; the document is at 1.2, it must be at least 1.3.", same.Problem);
        Assert.IsNull(minor.Problem);
        Assert.IsNull(major.Problem);
    }

    [TestMethod]
    public void Compare_ARemoval_NeedsAMajorVersion()
    {
        string baseline = Doc("a", "1.2", "'a':{'type':'string'},'b':{'type':'string'}");
        string removed = "'a':{'type':'string'}";

        DocumentCompatibility same = CompatibilityCheck.Compare("a.schema.json", baseline, Doc("a", "1.2", removed));
        DocumentCompatibility minor = CompatibilityCheck.Compare("a.schema.json", baseline, Doc("a", "1.9", removed));
        DocumentCompatibility major = CompatibilityCheck.Compare("a.schema.json", baseline, Doc("a", "2.0", removed));

        Assert.AreEqual(VersionBump.Major, same.Required);
        Assert.AreEqual("1 breaking change(s) since 1.2 need a major version; the document is at 1.2, it must be at least 2.0.", same.Problem);
        Assert.AreEqual("1 breaking change(s) since 1.2 need a major version; the document is at 1.9, it must be at least 2.0.", minor.Problem);
        Assert.IsNull(major.Problem);
    }

    [TestMethod]
    public void Compare_ATypeChange_NeedsAMajorVersion()
    {
        DocumentCompatibility result = CompatibilityCheck.Compare("a.schema.json", Doc("a", "1.0", "'a':{'type':'string'}"), Doc("a", "1.1", "'a':{'type':'integer'}"));

        Assert.AreEqual(VersionBump.Major, result.Required);
        Assert.Contains("it must be at least 2.0.", result.Problem!);
    }

    [TestMethod]
    public void Compare_AMajorChangeAndAdditions_NeedOneMajorVersion()
    {
        DocumentCompatibility result = CompatibilityCheck.Compare(
            "a.schema.json",
            Doc("a", "1.0", "'a':{'type':'string'},'b':{'type':'string'}"),
            Doc("a", "2.0", "'a':{'type':'string'},'c':{'type':'string'}"));

        Assert.IsNull(result.Problem);
        Assert.AreEqual(VersionBump.Major, result.Required);
        Assert.HasCount(2, result.Changes);
    }

    [TestMethod]
    public void Compare_TextOnlyChanges_NeedNoVersion_AndAHigherVersionWithoutChangesIsAccepted()
    {
        string baseline = Doc("a", "1.0", "'a':{'type':'string','description':'one'}");

        DocumentCompatibility text = CompatibilityCheck.Compare("a.schema.json", baseline, Doc("a", "1.0", "'a':{'type':'string','description':'two'}"));
        DocumentCompatibility bumped = CompatibilityCheck.Compare("a.schema.json", baseline, Doc("a", "1.1", "'a':{'type':'string','description':'one'}"));

        Assert.IsNull(text.Problem);
        Assert.AreEqual(VersionBump.None, text.Required);
        Assert.IsNull(bumped.Problem);
    }

    [TestMethod]
    public void Compare_AVersionThatGoesBack_Fails()
    {
        DocumentCompatibility lower = CompatibilityCheck.Compare("a.schema.json", Doc("a", "1.4", "'a':{}"), Doc("a", "1.3", "'a':{}"));
        DocumentCompatibility major = CompatibilityCheck.Compare("a.schema.json", Doc("a", "2.0", "'a':{}"), Doc("a", "1.9", "'a':{}"));

        Assert.AreEqual("the version went back from 1.4 to 1.3; a version never decreases.", lower.Problem);
        Assert.AreEqual("the version went back from 2.0 to 1.9; a version never decreases.", major.Problem);
    }

    [TestMethod]
    public void Compare_ADocumentThatWasRemoved_FailsAsBreaking()
    {
        DocumentCompatibility result = CompatibilityCheck.Compare("operations/gone.schema.json", Doc("operations/gone", "1.0", "'a':{}"), null);

        Assert.AreEqual(VersionBump.Major, result.Required);
        Assert.AreEqual(new SchemaVersion(1, 0), result.Baseline);
        Assert.IsNull(result.Current);
        Assert.StartsWith("the document of the previous release (1.0) is gone, and a removal is a breaking change", result.Problem!, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Compare_ANewDocument_IsAnAddition()
    {
        DocumentCompatibility result = CompatibilityCheck.Compare("b.schema.json", null, Doc("b", "1.0", "'a':{}"));

        Assert.IsNull(result.Problem);
        Assert.IsNull(result.Baseline);
        Assert.AreEqual(new SchemaVersion(1, 0), result.Current);
        Assert.AreEqual("Compatible /", result.Changes[0].Kind + " /" + result.Changes[0].Pointer);
    }

    [TestMethod]
    [DataRow("not json", "is not JSON")]
    [DataRow("[]", "its $id is missing or carries no version")]
    [DataRow("{'type':'object'}", "its $id is missing or carries no version")]
    [DataRow("{'$id':'https://example.com/a.schema.json'}", "its $id is missing or carries no version")]
    [DataRow("{'$id':'https://schemas.powersharp.dev/agent/a/one/a.schema.json'}", "its $id is missing or carries no version")]
    public void Compare_ADocumentWithoutAVersionedId_IsAProblemNotAnException(string current, string expected)
    {
        DocumentCompatibility result = CompatibilityCheck.Compare("a.schema.json", Doc("a", "1.0", "'a':{}"), current.Replace('\'', '"'));

        Assert.StartsWith("the document is not usable: ", result.Problem!, StringComparison.Ordinal);
        Assert.Contains(expected, result.Problem!);
    }

    [TestMethod]
    public void Compare_ABaselineThatIsDamaged_IsAProblem()
    {
        DocumentCompatibility result = CompatibilityCheck.Compare("a.schema.json", "{", Doc("a", "1.0", "'a':{}"));

        Assert.StartsWith("the baseline document is not usable: it is not JSON", result.Problem!, StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("https://schemas.powersharp.dev/agent/deck-view/1.0/deck-view.schema.json", "deck-view", 1, 0)]
    [DataRow("https://schemas.powersharp.dev/agent/operations/setText/12.34/setText.schema.json", "operations/setText", 12, 34)]
    public void SchemaIds_Parse_ReadsNameAndVersion(string id, string name, int major, int minor)
    {
        Assert.IsTrue(SchemaIds.TryParse(id, out string parsedName, out SchemaVersion version));
        Assert.AreEqual(name, parsedName);
        Assert.AreEqual(new SchemaVersion(major, minor), version);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("https://schemas.powersharp.dev/agent/a/1.0.0/a.schema.json")]
    [DataRow("https://schemas.powersharp.dev/agent/a/-1.0/a.schema.json")]
    [DataRow("https://schemas.powersharp.dev/agent/1.0/a.schema.json")]
    [DataRow("https://schemas.powersharp.dev/agent/a/1.0/a.json")]
    [DataRow("https://elsewhere.dev/agent/a/1.0/a.schema.json")]
    public void SchemaIds_Parse_RejectsWhatIsNotAVersionedId(string id)
    {
        Assert.IsFalse(SchemaIds.TryParse(id, out _, out _));
    }

    // ------------------------------------------------------------------ directories

    [TestMethod]
    public void Check_WithoutABaselineDirectory_ThereIsNothingToCompare()
    {
        using var directory = new TempDirectory();

        CompatibilityReport report = CompatibilityCheck.Check(Path.Combine(directory.Path, "baseline"), directory.Path);

        Assert.IsFalse(report.BaselineFound);
        Assert.IsEmpty(report.Documents);
        Assert.IsTrue(report.IsCompatible);
    }

    [TestMethod]
    public void Check_ComparesEveryDocumentIncludingSubdirectories_InOrdinalOrder()
    {
        using var directory = new TempDirectory();
        string baseline = Path.Combine(directory.Path, "baseline");
        string current = Path.Combine(directory.Path, "current");
        Write(baseline, "zeta.schema.json", Doc("zeta", "1.0", "'a':{}"));
        Write(baseline, "operations/setText.schema.json", Doc("operations/setText", "1.0", "'a':{}"));
        Write(baseline, "gone.schema.json", Doc("gone", "1.0", "'a':{}"));
        Write(baseline, "notes.md", "not a schema");
        Write(current, "zeta.schema.json", Doc("zeta", "1.0", "'a':{}"));
        Write(current, "operations/setText.schema.json", Doc("operations/setText", "1.0", "'a':{},'b':{}"));
        Write(current, "alpha.schema.json", Doc("alpha", "1.0", "'a':{}"));

        CompatibilityReport report = CompatibilityCheck.Check(baseline, current);

        Assert.IsTrue(report.BaselineFound);
        CollectionAssert.AreEqual(
            new[] { "alpha.schema.json", "gone.schema.json", "operations/setText.schema.json", "zeta.schema.json" },
            report.Documents.Select(static document => document.Path).ToArray());
        Assert.IsFalse(report.IsCompatible);
        CollectionAssert.AreEqual(
            new[] { "gone.schema.json", "operations/setText.schema.json" },
            report.Documents.Where(static document => document.Problem is not null).Select(static document => document.Path).ToArray());
    }

    // ------------------------------------------------------------------ the command

    [TestMethod]
    public void Cli_Compat_WithoutABaseline_Succeeds()
    {
        using var directory = new TempDirectory();
        string schemas = Path.Combine(directory.Path, "schemas");
        GenerateInto(schemas);

        (int exit, string output, string error) = Compat(directory.Path, schemas, Path.Combine(directory.Path, "baseline"));

        Assert.AreEqual(Cli.Success, exit, error);
        Assert.Contains("There is no baseline in ", output);
        Assert.AreEqual(string.Empty, error);
    }

    [TestMethod]
    public void Cli_Compat_UnchangedSchemas_Succeed()
    {
        using var directory = new TempDirectory();
        string baseline = Path.Combine(directory.Path, "baseline");
        string schemas = Path.Combine(directory.Path, "schemas");
        GenerateInto(baseline);
        GenerateInto(schemas);

        (int exit, string output, string error) = Compat(directory.Path, schemas, baseline);

        Assert.AreEqual(Cli.Success, exit, error);
        Assert.AreEqual("The schemas in " + schemas + " follow the version policy against the baseline in " + baseline + ": " + CheckedInSchemas.GeneratedCount + " documents compared.\n", output);
    }

    [TestMethod]
    public void Cli_Compat_ARemovedMember_FailsUntilTheMajorVersionRises()
    {
        using var directory = new TempDirectory();
        string baseline = Path.Combine(directory.Path, "baseline");
        string schemas = Path.Combine(directory.Path, "schemas");
        GenerateInto(baseline);
        GenerateInto(schemas);
        string file = Path.Combine(schemas, "deck-view.schema.json");
        JsonNode document = JsonNode.Parse(File.ReadAllText(file))!;
        _ = document["properties"]!.AsObject().Remove("etag");
        _ = document["required"]!.AsArray().Remove(document["required"]!.AsArray().Single(static item => item!.GetValue<string>() == "etag"));
        File.WriteAllText(file, document.ToJsonString());

        (int exit, string output, string error) = Compat(directory.Path, schemas, baseline);

        Assert.AreEqual(Cli.Incompatible, exit);
        Assert.AreEqual(string.Empty, output);
        Assert.AreEqual(
            "The schemas in " + schemas + " break the version policy against the baseline in " + baseline + " (FR-AIX-202):\n"
            + "  deck-view.schema.json: 1 breaking change(s) since 1.0 need a major version; the document is at 1.0, it must be at least 2.0.\n"
            + "    /properties/etag: property 'etag' removed (breaking)\n"
            + "    /required: member 'etag' is no longer required (compatible)\n"
            + "Raise the version of the document in SchemaSources.Default.Versions (or the $id of a hand-written schema), then regenerate with: dotnet run --project tools/PowerSharp.SchemaGen -c Release -- generate\n",
            error);

        document["$id"] = IdBase + "deck-view/2.0/deck-view.schema.json";
        File.WriteAllText(file, document.ToJsonString());
        (int after, string afterOutput, string afterError) = Compat(directory.Path, schemas, baseline);

        Assert.AreEqual(Cli.Success, after, afterError);
        Assert.Contains("deck-view.schema.json: 1.0 -> 2.0, 2 change(s), 1 breaking.", afterOutput);
    }

    [TestMethod]
    public void Cli_Compat_AnAddedMember_NeedsTheMinorVersion()
    {
        using var directory = new TempDirectory();
        string baseline = Path.Combine(directory.Path, "baseline");
        string schemas = Path.Combine(directory.Path, "schemas");
        GenerateInto(baseline);
        GenerateInto(schemas);
        string file = Path.Combine(schemas, "deck-view.schema.json");
        JsonNode document = JsonNode.Parse(File.ReadAllText(file))!;
        document["properties"]!.AsObject()["summary"] = new JsonObject { ["type"] = "string" };
        File.WriteAllText(file, document.ToJsonString());

        (int exit, _, string error) = Compat(directory.Path, schemas, baseline);

        Assert.AreEqual(Cli.Incompatible, exit);
        Assert.Contains("deck-view.schema.json: additions since 1.0 need a minor version; the document is at 1.0, it must be at least 1.1.\n    /properties/summary: property 'summary' added (compatible)\n", error);

        document["$id"] = IdBase + "deck-view/1.1/deck-view.schema.json";
        File.WriteAllText(file, document.ToJsonString());
        (int after, _, string afterError) = Compat(directory.Path, schemas, baseline);

        Assert.AreEqual(Cli.Success, after, afterError);
    }

    [TestMethod]
    public void Cli_Compat_TheCheckedInSchemasOfThisRepository_FollowThePolicyAgainstTheBaseline()
    {
        // The baseline is the schemas of the previous release; before the first release it does not exist and there is nothing to compare.
        var output = new StringWriter { NewLine = "\n" };
        var error = new StringWriter { NewLine = "\n" };

        int exit = Cli.Run(["compat"], SchemaSources.Default, output, error, RepositoryRoot());

        Assert.AreEqual(Cli.Success, exit, error.ToString());
        Assert.AreEqual(string.Empty, error.ToString());
    }

    [TestMethod]
    [DataRow(new[] { "--baseline" })]
    [DataRow(new[] { "--out", "x" })]
    [DataRow(new[] { "--check" })]
    [DataRow(new[] { "--docs", "x" })]
    public void Cli_Compat_UnknownOrIncompleteOptions_AreUsageErrors(string[] options)
    {
        using var directory = new TempDirectory();

        int exit = Cli.Run(["compat", .. options], SchemaSources.Default, new StringWriter(), new StringWriter(), directory.Path);

        Assert.AreEqual(Cli.UsageError, exit);
    }

    [TestMethod]
    public void Cli_Compat_WithoutARepository_NeedsTheDirectories()
    {
        using var directory = new TempDirectory();
        var error = new StringWriter { NewLine = "\n" };

        int exit = Cli.Run(["compat"], SchemaSources.Default, new StringWriter(), error, directory.Path);

        Assert.AreEqual(Cli.UsageError, exit);
        Assert.Contains("pass --schemas <dir>", error.ToString());
    }

    // ------------------------------------------------------------------ helpers

    private static JsonElement Parse(string text)
    {
        return JsonElement.Parse(text.Replace('\'', '"'));
    }

    // A document of the given name and version whose properties are the given members.
    private static string Doc(string name, string version, string properties)
    {
        string last = name[(name.LastIndexOf('/') + 1)..];
        return ("{'$schema':'https://json-schema.org/draft/2020-12/schema','$id':'" + IdBase + name + "/" + version + "/" + last + ".schema.json','type':'object','properties':{" + properties + "}}")
            .Replace('\'', '"');
    }

    private static void Write(string directory, string path, string text)
    {
        string file = Path.Combine(directory, path.Replace('/', Path.DirectorySeparatorChar));
        _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static void GenerateInto(string directory)
    {
        int exit = Cli.Run(["generate", "--out", directory], SchemaSources.Default, new StringWriter(), new StringWriter(), Path.GetTempPath());
        Assert.AreEqual(Cli.Success, exit);
    }

    private static (int Exit, string Output, string Error) Compat(string workingDirectory, string schemas, string baseline)
    {
        var output = new StringWriter { NewLine = "\n" };
        var error = new StringWriter { NewLine = "\n" };
        int exit = Cli.Run(["compat", "--schemas", schemas, "--baseline", baseline], SchemaSources.Default, output, error, workingDirectory);
        return (exit, output.ToString(), error.ToString());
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

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "powersharp-schemacompat-" + Guid.NewGuid().ToString("N"));
            _ = Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
