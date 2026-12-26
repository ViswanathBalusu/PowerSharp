// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Tools.Sizes;

namespace PowerSharp.Tools.Tests.SizeCheck;

/// <summary>T35.08.05: the size check fails when a file is above its budget, when nothing was built, and when the budget file is wrong.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SizeBudgetsTests
{
    private static readonly string[] s_requirements = ["NFR-NFR-140", "NFR-NFR-141", "NFR-NFR-142", "NFR-NFR-143", "NFR-NFR-144"];

    private const string Budgets = """
        { "artifacts": [
          { "name": "assembly", "requirement": "NFR-NFR-140", "measure": "file", "paths": ["bin/Core.dll"], "maxBytes": 100 },
          { "name": "package", "requirement": "NFR-NFR-144", "measure": "file", "paths": ["packages/**/*.nupkg"], "except": ["packages/**/Native.*.nupkg"], "maxBytes": 50 },
          { "name": "native-package", "requirement": "NFR-NFR-144", "measure": "file", "paths": ["packages/**/Native.*.nupkg"], "maxBytes": 500 },
          { "name": "data", "requirement": "NFR-NFR-143", "measure": "resources", "paths": ["lib/*.dll"], "maxBytes": 1 } ] }
        """;

    [TestMethod]
    [Requirement("NFR-NFR-140")]
    public void FileWithinItsBudget_Passes_AndOneByteMoreFails()
    {
        using TestTempDirectory root = NewRoot();
        Write(root, "bin/Core.dll", 100);

        Assert.AreEqual(0, Run(root, out string table, out _, "--check", "assembly"));
        StringAssert.Contains(table, "| assembly | NFR-NFR-140 | bin/Core.dll | 0.00 MB | 0.00 MB | ok |", StringComparison.Ordinal);

        Write(root, "bin/Core.dll", 101);

        Assert.AreEqual(1, Run(root, out _, out string error, "--check", "assembly"));
        StringAssert.Contains(error, "bin/Core.dll has 101 bytes, 1 above the budget of 100", StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("NFR-NFR-144")]
    public void Exception_HasItsOwnBudget()
    {
        using TestTempDirectory root = NewRoot();
        Write(root, "packages/Core.1.0.0.nupkg", 40);
        Write(root, "packages/tools/Native.1.0.0.nupkg", 400);

        Assert.AreEqual(0, Run(root, out _, out string error, "--check", "package,native-package"), error);
    }

    [TestMethod]
    public void MissingFile_FailsWhenItIsAskedFor()
    {
        using TestTempDirectory root = NewRoot();

        Assert.AreEqual(1, Run(root, out _, out string error, "--check", "assembly"));
        StringAssert.Contains(error, "assembly: no file matches bin/Core.dll", StringComparison.Ordinal);
        Assert.AreEqual(0, Run(root, out string table, out _, "--all"));
        StringAssert.Contains(table, "not built", StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("NFR-NFR-143")]
    public void Resources_AreCountedOncePerAssembly()
    {
        using TestTempDirectory root = NewRoot();
        string assembly = typeof(SizeBudgetsTests).Assembly.Location;
        Write(root, "lib/none.txt", 1);
        File.Copy(assembly, root.GetPath("lib/a.dll"));
        long expected = SizeBudgets.Resources(assembly).Sum(static resource => resource.Compressed);

        SizeResult result = SizeBudgets.Measure(root.Path, SizeBudgets.Read(Budgets).Single(static budget => budget.Name == "data")).Single();

        Assert.AreEqual(expected, result.Bytes);
        CollectionAssert.AreEquivalent(typeof(SizeBudgetsTests).Assembly.GetManifestResourceNames(), SizeBudgets.Resources(assembly).Select(static resource => resource.Name).ToArray());
        foreach ((string name, long bytes, long compressed) in SizeBudgets.Resources(assembly))
        {
            using Stream stream = typeof(SizeBudgetsTests).Assembly.GetManifestResourceStream(name)!;
            Assert.AreEqual(stream.Length, bytes, name);
            Assert.IsLessThanOrEqualTo(bytes, compressed);
        }
    }

    [TestMethod]
    [DataRow("--check")]
    [DataRow("--all --check assembly")]
    [DataRow("")]
    [DataRow("--check nothing")]
    public void WrongArguments_AreAUsageError(string arguments)
    {
        using TestTempDirectory root = NewRoot();

        Assert.AreEqual(2, Run(root, out _, out string error, arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        Assert.AreNotEqual(string.Empty, error);
    }

    [TestMethod]
    [DataRow("{}")]
    [DataRow("""{ "artifacts": [ { "name": "a", "requirement": "r", "measure": "weight", "paths": [], "maxBytes": 1 } ] }""")]
    [DataRow("""{ "artifacts": [ { "name": "a", "requirement": "r", "measure": "file", "paths": [], "maxBytes": 0 } ] }""")]
    public void WrongBudgetFile_IsAnError(string json)
    {
        using TestTempDirectory root = NewRoot();
        File.WriteAllText(root.GetPath("eng/size-budgets.json"), json);

        Assert.AreEqual(2, Run(root, out _, out _, "--all"));
    }

    /// <summary>Every row of spec 35 section 9.11 about something that is built has an entry in the budget file of the repository.</summary>
    [TestMethod]
    public void BudgetsOfTheRepository_CoverTheRequirements()
    {
        string root = PowerSharp.Testing.Corpus.Corpus.Default.RepositoryRoot;
        IReadOnlyList<SizeBudget> budgets = SizeBudgets.Read(File.ReadAllText(Path.Combine(root, SizeBudgets.FilePath)));

        CollectionAssert.AreEquivalent(
            s_requirements,
            budgets.Select(static budget => budget.Requirement).Distinct().ToArray());
        Assert.HasCount(budgets.Count, budgets.Select(static budget => budget.Name).Distinct().ToArray());
    }

    private static int Run(TestTempDirectory root, out string output, out string error, params string[] args)
    {
        using var outputWriter = new StringWriter();
        using var errorWriter = new StringWriter();
        int code = SizeBudgets.Run([.. args, "--root", root.Path], outputWriter, errorWriter);
        output = outputWriter.ToString();
        error = errorWriter.ToString();
        return code;
    }

    private static TestTempDirectory NewRoot()
    {
        var root = new TestTempDirectory();
        _ = Directory.CreateDirectory(root.GetPath("eng"));
        File.WriteAllText(root.GetPath("eng/size-budgets.json"), Budgets);
        return root;
    }

    private static void Write(TestTempDirectory root, string path, int bytes)
    {
        string full = root.GetPath(path);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, new byte[bytes]);
    }
}
