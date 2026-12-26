// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-143")]
[Requirement("FR-LOW-155")]
public sealed class OutputTests
{
    private static readonly string[] s_formats = ["pdf", "png", "svg", "html5", "pptx", "text", "markdown"];
    private static readonly List<CliRun> s_first = [];
    private static CliRunner s_converted = null!;

    /// <summary>
    /// Makes the first of the two conversions that <see cref="TheSameInput_GivesTheSameFilesAndText"/> compares. The first one into a format compiles its
    /// exporter, which is more than half of its time; a coverage run on Windows did not get all fourteen conversions done in the ten seconds of a test.
    /// </summary>
    [ClassInitialize]
    public static void ConvertOnce(TestContext context)
    {
        s_converted = new CliRunner();
        string deck = s_converted.Deck();
        foreach (string format in s_formats)
        {
            s_first.Add(s_converted.Run("convert", deck, "--to", format, "--json", "-o", s_converted["one"] + "/"));
            context.CancellationToken.ThrowIfCancellationRequested();
        }
    }

    [ClassCleanup]
    public static void DeleteFiles()
    {
        s_converted.Dispose();
    }

    [TestMethod]
    public void Text_IsTheSameOnEverySystem()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        CliRun run = cli.Run("inspect", deck, "--text");
        Assert.AreEqual(
            """
            format: pptx
            conformance: transitional
            isEncrypted: no
            isPasswordProtected: no
            isWriteProtected: no
            isIrmProtected: no
            hasMacros: no
            hasDigitalSignatures: no
            hasSensitivityLabels: no
            slideCount: 2
            slideWidthPt: 960
            slideHeightPt: 540
            hiddenSlideCount: 0
            notesPageCount: 0
            commentCount: 0
            embeddedObjectCount: 0
            customXmlPartCount: 0
            externalRelationshipCount: 0
            Slide text 1
            Slide text 2

            """.ReplaceLineEndings("\n"),
            run.Output);
        Assert.IsEmpty(run.Error);
    }

    [TestMethod]
    public void Json_IsOneDocumentOnTheStandardOutput_AndDiagnosticsAreNot()
    {
        using var cli = new CliRunner();
        string deck = Repairs.Damage(cli.Deck());
        CliRun run = cli.Run("inspect", deck, "--json", "--text", "--verbose");
        JsonElement json = run.Json("cli/inspect-result");
        Assert.AreEqual(2, json.GetProperty("slideCount").GetInt32());
        Assert.EndsWith("\n", run.Output);
        Assert.AreEqual(1, run.Output.Count(static c => c == '\n'));
        Assert.Contains(" PS", run.Error);
        CliRunner.AssertFollows(json.GetProperty("text"), "agent/presentation-text");
    }

    [TestMethod]
    public void QuietAndVerbose_DecideWhatIsOnTheStandardError()
    {
        using var cli = new CliRunner();
        string deck = Repairs.Damage(cli.Deck());
        Assert.IsNotEmpty(cli.Run("inspect", deck, "--text", "--verbose").Error);
        Assert.IsEmpty(cli.Run("inspect", deck, "--text", "--quiet").Error);
        CliRun quiet = cli.Run("convert", deck, "-o", cli["a.txt"], "--quiet");
        Assert.AreEqual(0, quiet.ExitCode);
        Assert.IsEmpty(quiet.Output);
        Assert.IsEmpty(quiet.Error);
        Assert.StartsWith("error: ", cli.Run("inspect", cli["none.pptx"], "--quiet").Error);
    }

    [TestMethod]
    public void TheCulture_DoesNotMatter()
    {
        TestGlobalization.RequireCultureData();
        using var cli = new CliRunner();
        string deck = cli.Deck(change: static presentation => presentation.SetSlideSize(SlideSize.FromPreset(SlideSizePreset.A4)));
        CliRun plain = cli.Run("inspect", deck, "--parts", "--json");
        System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
            Assert.AreEqual(plain.Output, cli.Run("inspect", deck, "--parts", "--json").Output);
            CliRun text = cli.Run("inspect", deck);
            Assert.DoesNotContain(",", text.Output);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }

    [TestMethod]
    public void TheSameInput_GivesTheSameFilesAndText()
    {
        CliRunner cli = s_converted;
        string deck = cli["deck.pptx"];
        foreach ((string format, CliRun first) in s_formats.Zip(s_first))
        {
            CliRun second = cli.Run("convert", deck, "--to", format, "--json", "--parallel", "4", "-o", cli["two"] + "/");
            Assert.AreEqual(0, first.ExitCode, first.Error);
            Assert.AreEqual(first.Output.Replace("/one/", "/two/", StringComparison.Ordinal), second.Output);
        }

        string[] files = [.. cli.Files.Where(static file => file.StartsWith("one/", StringComparison.Ordinal))];
        Assert.IsGreaterThan(6, files.Length);
        foreach (string file in files)
        {
            CollectionAssert.AreEqual(File.ReadAllBytes(cli[file]), File.ReadAllBytes(cli["two" + file[3..]]), file);
        }
    }
}
