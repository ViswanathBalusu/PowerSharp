// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Cli.Commands;
using PowerSharp.Cli.Output;
using PowerSharp.Cli.Parsing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-141")]
public sealed class GlobalOptionsTests
{
    [TestMethod]
    public void TheDefaults_AreTheLimitsForFilesThatNobodyVouchesFor()
    {
        GlobalOptions options = From();
        Assert.AreEqual(ResourceLimits.Untrusted, options.Limits);
        Assert.IsNull(options.Timeout);
        Assert.AreEqual(RasterBackendKind.Auto, options.Renderer);
        var load = options.ToLoadOptions(null, DiagnosticsSinks.Null);
        Assert.AreEqual(ResourceLimits.Untrusted, load.Limits);
        Assert.IsNull(load.Resources, "Nothing is read from the network.");
    }

    [TestMethod]
    public void EveryOption_ReachesTheLibraries()
    {
        using var folder = new TestTempDirectory();
        GlobalOptions options = From(
            "--json", "--verbose", "--overwrite", "--no-system-fonts", "--font-dir", folder.Path, "--font-dir=" + folder.Path, "--max-memory", "64", "--timeout", "5",
            "--diagnostics", "d.json", "--renderer", "native");
        Assert.IsTrue(options is { Json: true, Verbose: true, Overwrite: true, Quiet: false, DiagnosticsFile: "d.json", Renderer: RasterBackendKind.Native });
        Assert.AreEqual(64L << 20, options.Limits.MemoryBudgetBytes);
        Assert.AreEqual(TimeSpan.FromSeconds(5), options.Limits.MaxDuration);
        Assert.AreEqual(TimeSpan.FromSeconds(5), options.Timeout);
        Assert.IsFalse(options.Fonts.Sources.IncludeSystemFonts);
        Assert.HasCount(2, options.Fonts.Sources.Folders);
        Assert.AreSame(options.Fonts, options.ToLoadOptions(null, DiagnosticsSinks.Null).Fonts);
    }

    [TestMethod]
    [DataRow(2, "--quiet", "--verbose")]
    [DataRow(2, "--timeout", "0")]
    [DataRow(2, "--timeout", "soon")]
    [DataRow(2, "--max-memory", "1")]
    [DataRow(2, "--renderer", "other")]
    [DataRow(3, "--font-dir", "no such folder")]
    public void AWrongValue_EndsTheCommand(int exitCode, string first, string second)
    {
        using var cli = new CliRunner();
        Assert.AreEqual(exitCode, cli.Run("inspect", cli.Deck(), first, second).ExitCode);
    }

    [TestMethod]
    public void HelpAndVersion_AreOnTheStandardOutput()
    {
        using var cli = new CliRunner();
        CliRun help = cli.Run("--help");
        Assert.AreEqual(0, help.ExitCode);
        Assert.Contains("Commands:", help.Output);
        Assert.IsEmpty(help.Error);
        CliRun command = cli.Run("convert", "-h");
        Assert.AreEqual(0, command.ExitCode);
        Assert.Contains("--name-pattern <pattern>", command.Output);
        CliRun version = cli.Run("--version");
        Assert.AreEqual(0, version.ExitCode);
        Assert.StartsWith("powersharp ", version.Output);
        Assert.DoesNotContain("+", version.Output);
    }

    [TestMethod]
    public void TheDiagnosticsFile_HasOneObjectOnEachLine_AlsoAfterAFailure()
    {
        using var cli = new CliRunner();
        string deck = Repairs.Damage(cli.Deck());
        Assert.AreEqual(0, cli.Run("inspect", deck, "--text", "--quiet", "--diagnostics", cli["d.jsonl"]).ExitCode);
        string[] lines = File.ReadAllText(cli["d.jsonl"]).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.IsNotEmpty(lines);
        foreach (string line in lines)
        {
            using var json = JsonDocument.Parse(line);
            Assert.StartsWith("PS", json.RootElement.GetProperty("code").GetString());
        }

        Assert.AreEqual(7, cli.Run("inspect", deck, "--diagnostics", cli["d.jsonl"]).ExitCode, "The file exists.");
        Assert.AreEqual(3, cli.Run("inspect", cli["none.pptx"], "--diagnostics", cli["e.jsonl"]).ExitCode);
        Assert.IsTrue(File.Exists(cli["e.jsonl"]));
    }

    private static GlobalOptions From(params string[] args)
    {
        return GlobalOptions.From(CommandLineParser.Parse(["inspect", "in", .. args], CommandTable.Create(OutputFormatTable.Default)));
    }
}
