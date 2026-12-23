using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.SchemaGen.Tests;

/// <summary>
/// The drift check of the checked-in schemas (T38.10.02, FR-AIX-201): <c>generate --check</c> compares a directory with a fresh
/// generation and writes nothing, and the checked-in <c>schemas/agent</c> of this repository equals a fresh generation, so that a
/// contract change without regeneration fails <c>dotnet test</c> as well as the CI step.
/// </summary>
[TestClass]
public sealed class SchemaDriftTests
{
    private const string IdPattern = @"^https://schemas\.powersharp\.dev/agent/(?<name>[A-Za-z0-9/-]+)/(?<major>[0-9]+)\.(?<minor>[0-9]+)/(?<last>[A-Za-z0-9-]+)\.schema\.json$";

    // ------------------------------------------------------------------ the checked-in schemas of this repository

    [TestMethod]
    public void CheckedInSchemas_EqualAFreshGeneration()
    {
        var output = new StringWriter { NewLine = "\n" };
        var error = new StringWriter { NewLine = "\n" };

        // No --out: the default directory is schemas/agent below the repository root, found from the working directory.
        int exit = Cli.Run(["generate", "--check"], SchemaSources.Default, output, error, RepositoryRoot());

        Assert.AreEqual(Cli.Success, exit, error.ToString());
        Assert.AreEqual(string.Empty, error.ToString());
        Assert.Contains("are up to date: " + CheckedInSchemas.GeneratedCount + " generated, 2 hand-written.", output.ToString());
    }

    [TestMethod]
    public void CheckedInSchemas_EveryFileIsAMetaSchemaValidDocumentWithAVersionedIdThatNamesItsPath()
    {
        string directory = Path.Combine(RepositoryRoot(), "schemas", "agent");
        string[] files = [.. Directory.EnumerateFiles(directory, "*.schema.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];
        Assert.IsNotEmpty(files);
        var check = JsonSchemaCheck.WithMetaSchemas();

        foreach (string file in files)
        {
            string name = Path.GetRelativePath(directory, file).Replace(Path.DirectorySeparatorChar, '/')[..^".schema.json".Length];
            var document = JsonElement.Parse(File.ReadAllText(file, Encoding.UTF8));
            Assert.AreEqual("https://json-schema.org/draft/2020-12/schema", document.GetProperty("$schema").GetString(), name);
            Match id = Regex.Match(document.GetProperty("$id").GetString()!, IdPattern);
            Assert.IsTrue(id.Success, name + ": the $id is not versioned");
            Assert.AreEqual(name, id.Groups["name"].Value);
            Assert.AreEqual(name[(name.LastIndexOf('/') + 1)..], id.Groups["last"].Value);
            IReadOnlyList<string> errors = check.ValidateAgainstMetaSchema(document);
            Assert.IsEmpty(errors, name + ": " + string.Join("; ", errors));
        }
    }

    // ------------------------------------------------------------------ generate --check

    [TestMethod]
    public void Check_AfterGenerate_Passes()
    {
        using var directory = new TempDirectory();
        GenerateInto(directory.Path, SchemaSources.Default);

        (int exit, string output, string error) = Check(directory.Path, SchemaSources.Default);

        Assert.AreEqual(Cli.Success, exit, error);
        Assert.AreEqual("The schemas in " + directory.Path + " are up to date: " + CheckedInSchemas.GeneratedCount + " generated, 2 hand-written.\n", output);
        Assert.AreEqual(string.Empty, error);
    }

    [TestMethod]
    public void Check_ContractChangedWithoutRegeneration_FailsAndNamesTheFile()
    {
        using var directory = new TempDirectory();
        GenerateInto(directory.Path, SchemaSources.Default);
        string file = Path.Combine(directory.Path, "deck-view.schema.json");
        byte[] before = File.ReadAllBytes(file);
        SchemaInput changed = WithVersion(SchemaSources.Default, "deck-view", new SchemaVersion(1, 1));

        (int exit, string output, string error) = Check(directory.Path, changed);

        Assert.AreEqual(Cli.Drift, exit);
        Assert.AreEqual(string.Empty, output);
        // The $id is line 3 of every document, and it is the only line that the new version changes.
        Assert.AreEqual(
            "The schemas in " + directory.Path + " are out of date (FR-AIX-201):\n"
            + "  deck-view.schema.json: differs from a fresh generation (first difference at line 3).\n"
            + "Regenerate them with: dotnet run --project tools/PowerSharp.SchemaGen -c Release -- generate\n",
            error);
        CollectionAssert.AreEqual(before, File.ReadAllBytes(file), "--check writes nothing");
    }

    [TestMethod]
    public void Check_AHandEditedFile_Fails()
    {
        using var directory = new TempDirectory();
        GenerateInto(directory.Path, SchemaSources.Default);
        string file = Path.Combine(directory.Path, "deck-view.schema.json");
        File.WriteAllText(file, File.ReadAllText(file).Replace("\"minimum\": 0", "\"minimum\": 1", StringComparison.Ordinal));

        (int exit, _, string error) = Check(directory.Path, SchemaSources.Default);

        Assert.AreEqual(Cli.Drift, exit);
        Assert.Contains("deck-view.schema.json: differs from a fresh generation (first difference at line 32).", error);
    }

    [TestMethod]
    public void Check_CrLfLineEnds_Fail()
    {
        using var directory = new TempDirectory();
        GenerateInto(directory.Path, SchemaSources.Default);
        string file = Path.Combine(directory.Path, "deck-view.schema.json");
        File.WriteAllText(file, File.ReadAllText(file).Replace("\n", "\r\n", StringComparison.Ordinal));

        (int exit, _, string error) = Check(directory.Path, SchemaSources.Default);

        Assert.AreEqual(Cli.Drift, exit);
        Assert.Contains("deck-view.schema.json: differs from a fresh generation (first difference at line 1).", error);
    }

    [TestMethod]
    public void Check_AGeneratedFileThatIsMissing_Fails()
    {
        using var directory = new TempDirectory();
        GenerateInto(directory.Path, SchemaSources.Default);
        File.Delete(Path.Combine(directory.Path, "deck-view.schema.json"));

        (int exit, _, string error) = Check(directory.Path, SchemaSources.Default);

        Assert.AreEqual(Cli.Drift, exit);
        Assert.Contains("  deck-view.schema.json: missing; a contract produces it.\n", error);
    }

    [TestMethod]
    public void Check_ADirectoryThatDoesNotExist_ReportsEveryFileMissing()
    {
        using var directory = new TempDirectory();
        string missing = Path.Combine(directory.Path, "nothing");

        (int exit, _, string error) = Check(missing, SchemaSources.Default);

        Assert.AreEqual(Cli.Drift, exit);
        Assert.Contains("  deck-view.schema.json: missing; a contract produces it.\n", error);
        Assert.Contains("  presentation-text.schema.json: missing; it is listed as a hand-written schema.\n", error);
        Assert.IsFalse(Directory.Exists(missing), "--check creates nothing");
    }

    [TestMethod]
    public void Check_ASchemaFileThatNoContractProduces_FailsEvenInASubdirectory()
    {
        using var directory = new TempDirectory();
        GenerateInto(directory.Path, SchemaSources.Default);
        _ = Directory.CreateDirectory(Path.Combine(directory.Path, "operations"));
        File.WriteAllText(Path.Combine(directory.Path, "operations", "removedOp.schema.json"), "{}\n");

        (int exit, _, string error) = Check(directory.Path, SchemaSources.Default);

        Assert.AreEqual(Cli.Drift, exit);
        Assert.Contains("  operations/removedOp.schema.json: no contract produces this file; delete it, or list it as hand-written if a person maintains it.\n", error);
    }

    [TestMethod]
    public void Check_AMissingHandWrittenSchema_Fails()
    {
        using var directory = new TempDirectory();
        GenerateInto(directory.Path, SchemaSources.Default);
        File.Delete(Path.Combine(directory.Path, "presentation-text.schema.json"));

        (int exit, _, string error) = Check(directory.Path, SchemaSources.Default);

        Assert.AreEqual(Cli.Drift, exit);
        Assert.Contains("  presentation-text.schema.json: missing; it is listed as a hand-written schema.\n", error);
    }

    [TestMethod]
    public void Check_HandWrittenContentAndOtherFiles_AreNotCompared()
    {
        using var directory = new TempDirectory();
        GenerateInto(directory.Path, SchemaSources.Default);
        File.WriteAllText(Path.Combine(directory.Path, "presentation-text.schema.json"), "anything a person writes");
        File.WriteAllText(Path.Combine(directory.Path, "README.md"), "not a schema");

        (int exit, _, string error) = Check(directory.Path, SchemaSources.Default);

        Assert.AreEqual(Cli.Success, exit, error);
    }

    [TestMethod]
    public void Check_ProblemsOfTheContracts_ExitWithOneAndNameNoDrift()
    {
        using var directory = new TempDirectory();
        SchemaInput input = new() { Contracts = [SchemaSources.DeckView, SchemaSources.DeckView], Constraints = SchemaConstraints.Core };

        (int exit, _, string error) = Check(directory.Path, input);

        Assert.AreEqual(Cli.Failed, exit);
        Assert.Contains("The document name 'deck-view' is used by two contracts.", error);
        Assert.DoesNotContain("out of date", error);
    }

    [TestMethod]
    public void Check_ListsEveryProblemInOrdinalOrder()
    {
        using var directory = new TempDirectory();
        GenerateInto(directory.Path, SchemaSources.Default);
        File.Delete(Path.Combine(directory.Path, "deck-view.schema.json"));
        File.WriteAllText(Path.Combine(directory.Path, "zzz.schema.json"), "{}\n");
        File.WriteAllText(Path.Combine(directory.Path, "aaa.schema.json"), "{}\n");

        (_, _, string error) = Check(directory.Path, SchemaSources.Default);

        string[] lines = error.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.HasCount(5, lines);
        Assert.StartsWith("  aaa.schema.json: no contract", lines[1], StringComparison.Ordinal);
        Assert.StartsWith("  deck-view.schema.json: missing", lines[2], StringComparison.Ordinal);
        Assert.StartsWith("  zzz.schema.json: no contract", lines[3], StringComparison.Ordinal);
    }

    [TestMethod]
    public void Cli_Check_WithAnIncompleteOption_IsAUsageError()
    {
        using var directory = new TempDirectory();

        int exit = Cli.Run(["generate", "--check", "--out"], SchemaSources.Default, new StringWriter(), new StringWriter(), directory.Path);

        Assert.AreEqual(Cli.UsageError, exit);
    }

    // ------------------------------------------------------------------ helpers

    private static (int Exit, string Output, string Error) Check(string directory, SchemaInput input)
    {
        var output = new StringWriter { NewLine = "\n" };
        var error = new StringWriter { NewLine = "\n" };
        int exit = Cli.Run(["generate", "--check", "--out", directory], input, output, error, Path.GetTempPath());
        return (exit, output.ToString(), error.ToString());
    }

    // Writes what a fresh generation holds, plus the hand-written files that the input lists.
    private static void GenerateInto(string directory, SchemaInput input)
    {
        int exit = Cli.Run(["generate", "--out", directory], input, new StringWriter(), new StringWriter(), Path.GetTempPath());
        Assert.AreEqual(Cli.Success, exit);
        foreach (string path in input.HandWritten)
        {
            File.WriteAllText(Path.Combine(directory, path), "{}\n");
        }
    }

    private static SchemaInput WithVersion(SchemaInput input, string name, SchemaVersion version)
    {
        return new SchemaInput
        {
            Contracts = input.Contracts,
            Modules = input.Modules,
            Constraints = input.Constraints,
            HandWritten = input.HandWritten,
            Versions = new Dictionary<string, SchemaVersion>(input.Versions) { [name] = version },
        };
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
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "powersharp-schemadrift-" + Guid.NewGuid().ToString("N"));
            _ = Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
