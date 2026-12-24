// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Cli.Commands;
using PowerSharp.Cli.Output;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests.Commands;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-148")]
[Requirement("FR-LOW-151")]
[Requirement("FR-LOW-152")]
public sealed class CommandTableTests
{
    [TestMethod]
    public void AnotherCommand_IsOneMoreEntry()
    {
        using var cli = new CliRunner
        {
            Commands = new CommandTable([.. CommandTable.Create(OutputFormatTable.Default).Commands, new CommandSpec("same", "Compares.", "<before> <after>", 2, 2, [new("patch", "As a patch.")], Same)]),
        };
        CliRun run = cli.Run("same", "a", "b", "--patch");
        Assert.AreEqual(1, run.ExitCode);
        Assert.AreEqual("a b True\n", run.Output);
        Assert.Contains("  same ", cli.Run("--help").Output);
        Assert.Contains("--patch", cli.Run("same", "--help").Output);
        Assert.AreEqual(2, cli.Run("same", "a").ExitCode);

        static int Same(CommandContext context)
        {
            context.Output.Line(string.Join(' ', context.Line.Arguments) + " " + context.Line.Has("patch"));
            return ExitCodes.Findings;
        }
    }

    [TestMethod]
    public void AnotherFormatOfFindings_IsAnOptionOfTheCommandsWithFindings()
    {
        var table = new FindingFormat("table", new("table", "Write a table.", "path"), static (report, stream) =>
            stream.Write(Encoding.UTF8.GetBytes(report.Command + " " + string.Join(',', report.Inputs.SelectMany(static input => input.Findings).Select(static finding => finding.RuleId)))));
        using var cli = new CliRunner { Formats = new OutputFormatTable([.. OutputFormatTable.Default.Formats, table]) };
        string deck = Repairs.Damage(cli.Deck());
        CliRun validate = cli.Run("validate", deck, "--strict", "--table", cli["v.table"], "--json");
        Assert.AreEqual(1, validate.ExitCode, validate.Error);
        _ = validate.Json("cli/findings");
        Assert.StartsWith("validate PS", File.ReadAllText(cli["v.table"]));
        Assert.AreEqual(1, cli.Run("lint", deck, "--table", cli["l.table"]).ExitCode);
        Assert.StartsWith("lint PSL", File.ReadAllText(cli["l.table"]));
        Assert.AreEqual(7, cli.Run("lint", deck, "--table", cli["l.table"]).ExitCode, "It exists.");
        Assert.Contains("--table <path>", cli.Run("lint", "--help").Output);
        using var plain = new CliRunner();
        Assert.AreEqual(2, plain.Run("lint", deck, "--table", plain["l.table"]).ExitCode);
    }
}
