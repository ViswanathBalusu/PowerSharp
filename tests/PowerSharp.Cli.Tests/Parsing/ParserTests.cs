// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Cli.Commands;
using PowerSharp.Cli.Output;
using PowerSharp.Cli.Parsing;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests.Parsing;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-141")]
public sealed class ParserTests
{
    private static readonly CommandTable s_table = new(new CommandSpec(
        "run", "Runs.", "<input>", 1, 3, [new("output", "The output.", "path", 'o'), new("all", "All.", Short: 'a'), new("tag", "A tag.", "text", 't', Repeatable: true)], static _ => 0));

    [TestMethod]
    [DataRow("run in --output out")]
    [DataRow("run in --output=out")]
    [DataRow("run in -o out")]
    [DataRow("run in -oout")]
    [DataRow("run in -o=out")]
    [DataRow("run -o out in")]
    [DataRow("-q run in -qaoout")]
    [DataRow("--quiet run -a -o out -- in")]
    public void LongAndShortForms_GiveTheSame(string text)
    {
        ParsedCommandLine line = Parse(text.Split(' '));
        Assert.AreEqual("run", line.Command!.Name);
        CliRunner.AssertList(line.Arguments, "in");
        Assert.AreEqual("out", line.Get("output"));
        Assert.AreEqual(text.Contains('q', StringComparison.Ordinal), line.Has("quiet"));
    }

    [TestMethod]
    public void AfterTwoHyphens_NothingIsAnOption()
    {
        ParsedCommandLine line = Parse("run", "--", "--output", "-o", "--");
        CliRunner.AssertList(line.Arguments, "--output", "-o", "--");
        Assert.IsEmpty(line.Options);
    }

    [TestMethod]
    public void AHyphenAlone_IsAValueAndAnArgument()
    {
        ParsedCommandLine line = Parse("run", "-", "-o", "-");
        Assert.AreEqual("-", line.Arguments.Single());
        Assert.AreEqual("-", line.Get("output"));
        Assert.AreEqual("-3", Parse("run", "x", "--output=-3").Get("output"));
    }

    [TestMethod]
    public void OnlyARepeatableOption_CanBeThereTwice()
    {
        CliRunner.AssertList(Parse("run", "in", "-tx", "--tag=y").GetAll("tag"), "x", "y");
        AssertRefused("more than once", "run", "in", "-o", "x", "-o", "y");
        Assert.IsTrue(Parse("run", "in", "-a", "--all").Has("all"));
    }

    [TestMethod]
    public void WhatIsNotKnownOrMissing_IsAUsageError()
    {
        AssertRefused("--outputs is not known", "run", "in", "--outputs", "x");
        AssertRefused("-z is not known", "run", "in", "-z");
        AssertRefused("needs a value", "run", "in", "--output");
        AssertRefused("needs a value", "run", "in", "--output", "--all");
        AssertRefused("needs a value", "run", "in", "--output=");
        AssertRefused("has no value", "run", "in", "--all=yes");
        AssertRefused("no such command", "walk");
        AssertRefused("command is missing");
        AssertRefused("input is missing", "run");
        AssertRefused("too many", "run", "1", "2", "3", "4");
        AssertRefused("after its name", "--output", "x", "run", "in");
    }

    [TestMethod]
    [Requirement("FR-LOW-144")]
    [DataRow("run in --password=S3cret")]
    [DataRow("run in --password S3cret")]
    [DataRow("run in -pS3cret")]
    [DataRow("run in --S3cret")]
    [DataRow("run in --all=S3cret")]
    [DataRow("S3cret")]
    [DataRow("run 1 2 3 S3cret")]
    public void AUsageError_DoesNotRepeatWhatCouldBeAPassword(string text)
    {
        UsageException error = Assert.ThrowsExactly<UsageException>(() => Parse(text.Split(' ')));
        Assert.DoesNotContain("S3cret", error.Message);
    }

    [TestMethod]
    public void ValuesOfOptions_AreCheckedWithoutTheCulture()
    {
        ParsedCommandLine line = Parse("run", "in", "-o", "1.5");
        Assert.AreEqual(1.5, line.GetDecimal("output", 0, 2));
        _ = Assert.ThrowsExactly<UsageException>(() => line.GetDecimal("output", 0, 1));
        _ = Assert.ThrowsExactly<UsageException>(() => line.GetNumber("output", 0, 5));
        _ = Assert.ThrowsExactly<UsageException>(() => line.GetChoice("output", ("a", 1), ("b", 2)));
        _ = Assert.ThrowsExactly<UsageException>(() => Parse("run", "in", "-o", "1,5").GetDecimal("output", 0, 100));
        Assert.IsNull(line.GetNumber("tag", 0, 1));
    }

    [TestMethod]
    public void EveryCommandOfTheProgram_HasOptionsThatAreNotGlobal_AndHelp()
    {
        var table = CommandTable.Create(OutputFormatTable.Default);
        foreach (CommandSpec command in table.Commands)
        {
            string[] names = [.. command.Options.Concat(GlobalOptions.Specs).Select(static option => option.Name)];
            Assert.HasCount(names.Length, names.Distinct().ToArray(), command.Name);
            char[] letters = [.. command.Options.Concat(GlobalOptions.Specs).Select(static option => option.Short).OfType<char>()];
            Assert.HasCount(letters.Length, letters.Distinct().ToArray(), command.Name);
            string help = HelpText.Of(command);
            foreach (string name in names)
            {
                Assert.Contains("--" + name, help);
            }

            Assert.Contains("  " + command.Name, HelpText.Of(table));
        }
    }

    // The options file of a command comes after the command line and before the defaults (spec 34 section 6.9).
    [TestMethod]
    [Requirement("FR-LOW-158")]
    public void Precedence_IsCommandLineThenFileThenDefault()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(slides: 3);
        string file = cli.Write("options.json", """{"format":"text","slides":"2"}""");
        Assert.AreEqual(0, cli.Run("convert", deck, "--options", file, "-o", cli["file.txt"]).ExitCode);
        Assert.AreEqual(0, cli.Run("convert", deck, "--options", file, "--slides", "3", "-o", cli["line.txt"]).ExitCode);
        Assert.AreEqual(0, cli.Run("convert", deck, "-o", cli["default.txt"]).ExitCode);
        Assert.AreEqual("Slide text 2", File.ReadAllText(cli["file.txt"]).Trim());
        Assert.AreEqual("Slide text 3", File.ReadAllText(cli["line.txt"]).Trim());
        Assert.Contains("Slide text 1", File.ReadAllText(cli["default.txt"]));
    }

    [TestMethod]
    [Requirement("FR-LOW-158")]
    [DataRow("{\"slide\":\"1\"}", "slide")]
    [DataRow("{\"parallel\":0}", "/parallel")]
    [DataRow("{\"slides\":1}", "/slides")]
    [DataRow("[]", "convert-options")]
    [DataRow("{", "not valid JSON")]
    [DataRow("{\"slides\":\"1\",\"slides\":\"2\"}", "not valid JSON")]
    public void AnOptionsFile_ThatDoesNotFollowItsSchema_IsAUsageError(string json, string expected)
    {
        using var cli = new CliRunner();
        CliRun run = cli.Run("convert", cli.Deck(), "--to", "text", "--options", cli.Write("options.json", json));
        Assert.AreEqual(2, run.ExitCode);
        Assert.Contains(expected, run.Error);
    }

    private static ParsedCommandLine Parse(params string[] args)
    {
        return CommandLineParser.Parse(args, s_table);
    }

    private static void AssertRefused(string expected, params string[] args)
    {
        Assert.Contains(expected, Assert.ThrowsExactly<UsageException>(() => Parse(args)).Message);
    }
}
