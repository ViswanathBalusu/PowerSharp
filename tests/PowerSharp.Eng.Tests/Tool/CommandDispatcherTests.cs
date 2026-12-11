// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng;

namespace PowerSharp.Eng.Tests.Tool;

/// <summary>T02.01.06: the powersharp-eng dispatcher registers every subcommand of epic E02 and reports the ones that later tasks implement.</summary>
[TestClass]
public sealed class CommandDispatcherTests
{
    private static (int ExitCode, string Output, string Error) Run(params string[] arguments)
    {
        using StringWriter output = new();
        using StringWriter error = new();
        int exitCode = CommandDispatcher.CreateDefault().Run(arguments, output, error);
        return (exitCode, output.ToString(), error.ToString());
    }

    [TestMethod]
    public void Help_ListsEverySubcommandAndExitsWithZero()
    {
        (int exitCode, string output, _) = Run("help");

        Assert.AreEqual(0, exitCode);
        foreach (string command in new[] { "check-sources", "audit-deps", "verify-packages", "lint-workflows", "compare-packages", "sbom-convert", "measure" })
        {
            StringAssert.Contains(output, command, StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void NoArguments_PrintsTheUsageToStandardErrorAndExitsWithTwo()
    {
        (int exitCode, string output, string error) = Run();

        Assert.AreEqual(2, exitCode);
        Assert.AreEqual(string.Empty, output);
        StringAssert.Contains(error, "usage: powersharp-eng", StringComparison.Ordinal);
    }

    [TestMethod]
    public void UnknownCommand_ExitsWithTwoAndNamesTheCommand()
    {
        (int exitCode, _, string error) = Run("frobnicate");

        Assert.AreEqual(2, exitCode);
        StringAssert.Contains(error, "unknown command 'frobnicate'", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("audit-deps", "T02.02.03")]
    [DataRow("verify-packages", "T02.06.06")]
    [DataRow("lint-workflows", "T02.03.03")]
    [DataRow("compare-packages", "T02.06.07")]
    [DataRow("sbom-convert", "T02.06.04")]
    [DataRow("measure", "T02.09.01")]
    public void UnimplementedCommand_SaysWhichTaskDeliversItAndExitsWithTwo(string command, string task)
    {
        (int exitCode, string output, string error) = Run(command, "ignored-argument");

        Assert.AreEqual(2, exitCode);
        Assert.AreEqual(string.Empty, output);
        StringAssert.Contains(error, $"powersharp-eng {command}: not implemented yet ({task})", StringComparison.Ordinal);
    }

    [TestMethod]
    public void CommandNames_AreUniqueAndSorted()
    {
        List<string> names = [.. CommandDispatcher.CreateDefault().Commands.Select(static command => command.Name)];

        Assert.HasCount(7, names);
        CollectionAssert.AreEqual(names.Order(StringComparer.Ordinal).ToList(), names);
    }
}
