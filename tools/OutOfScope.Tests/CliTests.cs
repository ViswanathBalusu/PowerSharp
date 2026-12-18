namespace PowerSharp.OutOfScope.Tests;

/// <summary>Tests of the command line: usage, options and root discovery.</summary>
[TestClass]
public sealed class CliTests
{
    [TestMethod]
    public void Help_PrintsUsageAndSucceeds()
    {
        using var repo = TestRepository.Create();

        CliResult result = repo.Run("help");

        Assert.AreEqual(Cli.Success, result.ExitCode);
        StringAssert.StartsWith(result.Output, "powersharp-out-of-scope: generates the out-of-scope register page");
        Assert.AreEqual(string.Empty, result.Error);
    }

    [TestMethod]
    public void NoArguments_IsAUsageError()
    {
        using var repo = TestRepository.Create();

        CliResult result = repo.Run();

        Assert.AreEqual(Cli.UsageError, result.ExitCode);
        StringAssert.Contains(result.Error, "Usage:");
    }

    [TestMethod]
    public void UnknownCommand_IsAUsageError()
    {
        using var repo = TestRepository.Create();

        CliResult result = repo.Run("frobnicate");

        Assert.AreEqual(Cli.UsageError, result.ExitCode);
        StringAssert.StartsWith(result.Error, "unknown command 'frobnicate'\n");
    }

    [TestMethod]
    public void UnknownOption_IsAUsageError()
    {
        using var repo = TestRepository.Create();

        CliResult result = repo.Run("check", "--bogus", "x");

        Assert.AreEqual(Cli.UsageError, result.ExitCode);
        Assert.AreEqual("unknown option '--bogus'\n", result.Error);
    }

    [TestMethod]
    public void OptionWithoutValue_IsAUsageError()
    {
        using var repo = TestRepository.Create();

        CliResult result = repo.Run("check", "--page");

        Assert.AreEqual(Cli.UsageError, result.ExitCode);
        Assert.AreEqual("option '--page' needs a value\n", result.Error);
    }

    [TestMethod]
    public void WorkingDirectoryBelowTheRoot_FindsTheRoot()
    {
        using var repo = TestRepository.Create();
        string deep = Path.Combine(repo.Root, "docs", "out-of-scope");
        StringWriter output = new() { NewLine = "\n" };

        int code = Cli.Run(["generate"], output, new StringWriter(), deep);

        Assert.AreEqual(Cli.Success, code);
        Assert.IsTrue(File.Exists(repo.FullPath(TestRepository.PagePath)));
    }

    [TestMethod]
    public void WorkingDirectoryOutsideAnyRepository_IsAUsageError()
    {
        string empty = Path.Combine(Path.GetTempPath(), "powersharp-out-of-scope-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(empty);
        try
        {
            StringWriter error = new() { NewLine = "\n" };

            int code = Cli.Run(["check"], new StringWriter(), error, empty);

            Assert.AreEqual(Cli.UsageError, code);
            StringAssert.StartsWith(error.ToString(), "no repository root found");
        }
        finally
        {
            Directory.Delete(empty);
        }
    }

    [TestMethod]
    public void PageOption_WritesToTheGivenFile()
    {
        using var repo = TestRepository.Create();
        string target = Path.Combine(repo.Root, "elsewhere", "page.md");

        CliResult generate = repo.Run("generate", "--page", target);
        CliResult check = repo.Run("check", "--page", target);

        Assert.AreEqual(Cli.Success, generate.ExitCode, generate.Error);
        Assert.AreEqual(Cli.Success, check.ExitCode, check.Error);
        Assert.IsTrue(File.Exists(target));
        Assert.IsFalse(File.Exists(repo.FullPath(TestRepository.PagePath)));
    }

    [TestMethod]
    public void TableOption_WritesToTheGivenFile()
    {
        using var repo = TestRepository.Create();
        string target = Path.Combine(repo.Root, "elsewhere", "table.g.cs");

        CliResult generate = repo.Run("generate", "--table", target);
        CliResult check = repo.Run("check", "--table", target);

        Assert.AreEqual(Cli.Success, generate.ExitCode, generate.Error);
        Assert.AreEqual(Cli.Success, check.ExitCode, check.Error);
        Assert.IsTrue(File.Exists(target));
        Assert.IsFalse(File.Exists(repo.FullPath(TestRepository.TablePath)));
    }
}
