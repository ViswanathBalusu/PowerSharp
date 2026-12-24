// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using PowerSharp.Ai.Export;
using PowerSharp.Conversion;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests.Commands;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-145")]
[Requirement("FR-LOW-157")]
public sealed class ConvertCommandTests
{
    [TestMethod]
    [DataRow("pdf", "deck.pdf")]
    [DataRow("xps", "deck.xps")]
    [DataRow("tiff", "deck.tiff")]
    [DataRow("gif", "deck.gif")]
    [DataRow("html", "deck.html")]
    [DataRow("html5", "deck.html")]
    [DataRow("text", "deck.txt")]
    [DataRow("ppsx", "deck.ppsx")]
    [DataRow("ppt", "deck.ppt")]
    [DataRow("pps", "deck.pps")]
    [DataRow("pot", "deck.pot")]
    [DataRow("odp", "deck.odp")]
    [DataRow("otp", "deck.otp")]
    [DataRow("fodp", "deck.fodp")]
    [DataRow("png", "deck_001.png|deck_002.png")]
    [DataRow("jpeg", "deck_001.jpg|deck_002.jpg")]
    [DataRow("bmp", "deck_001.bmp|deck_002.bmp")]
    [DataRow("tiff-per-slide", "deck_001.tiff|deck_002.tiff")]
    [DataRow("svg", "deck_001.svg|deck_002.svg")]
    [DataRow("emf", "deck_001.emf|deck_002.emf")]
    public void EveryFormat_IsWrittenNextToTheInput(string format, string expected)
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        CliRun run = cli.Run("convert", deck, "--to", format, "--json");
        Assert.AreEqual(0, run.ExitCode, run.Error);
        JsonElement result = run.Json("cli/convert-result").GetProperty("results")[0];
        string[] names = expected.Split('|');
        CollectionAssert.AreEqual(names, result.GetProperty("outputs").EnumerateArray().Select(static path => Path.GetFileName(path.GetString()!)).ToArray());
        CollectionAssert.AreEquivalent(names.Append("deck.pptx").ToArray(), cli.Files);
        Assert.AreEqual(2, result.GetProperty("pageCount").GetInt32());
        Assert.AreEqual(format, result.GetProperty("format").GetString());
        Assert.IsTrue(names.All(name => new FileInfo(cli[name]).Length > 0));
        if (result.TryGetProperty("export", out JsonElement export))
        {
            Assert.AreEqual(names.Sum(name => new FileInfo(cli[name]).Length), export.GetProperty("bytesWritten").GetInt64());
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-491")]
    [DataRow("pdf", "a.pdf")]
    [DataRow("html5", "a.html")]
    [DataRow("svg", "a.zip")]
    [DataRow("xps", "a.xps")]
    public async Task AnExport_IsTheOneOfExportOperations(string format, string name)
    {
        // The command line and the tool of an agent have one path: the same request gives the same bytes and the same result.
        using var cli = new CliRunner();
        string deck = cli.Deck(slides: 3);
        string layout = format == "pdf" ? ",\"layout\":{\"kind\":\"handout\",\"handout\":{\"slidesPerPage\":2}},\"pdf\":{\"compliance\":\"pdfa-2b\"}" : string.Empty;
        string options = cli.Write("options.json", "{\"slides\":\"1,3\"" + layout + "}");
        CliRun run = cli.Run("convert", deck, "--to", format, "-o", cli[name], "--options", options, "--json");
        Assert.AreEqual(0, run.ExitCode, run.Error);
        JsonElement export = run.Json("cli/convert-result").GetProperty("results")[0].GetProperty("export");

        using var presentation = Presentation.Load(deck, new LoadOptions { Limits = ResourceLimits.Untrusted, Fonts = FontOptions.Default });
        var host = new MemoryHost();
        JsonElement expected = await ExportOperations.Default.ExecuteAsync(
            presentation,
            JsonElement.Parse("{\"format\":\"" + format + "\",\"slides\":\"1,3\",\"includeHidden\":false" + layout + ",\"output\":{\"target\":\"" + name + "\",\"overwrite\":false}}"),
            new ExportHostServices(host, ExportSecretResolvers.None));
        Assert.AreEqual(expected.ToString(), export.ToString());
        CollectionAssert.AreEqual(host.Bytes.ToArray(), File.ReadAllBytes(cli[name]));
    }

    [TestMethod]
    public void AZipFile_HasTheSlidesOfAnImageFormat()
    {
        using var cli = new CliRunner();
        CliRun run = cli.Run("convert", cli.Deck(), "--to", "png", "-o", cli["slides.zip"]);
        Assert.AreEqual(0, run.ExitCode, run.Error);
        using ZipArchive zip = ZipFile.OpenRead(cli["slides.zip"]);
        Assert.HasCount(2, zip.Entries);
        Assert.AreEqual(2, cli.Run("convert", cli["deck.pptx"], "--to", "odp", "-o", cli["b.zip"]).ExitCode);
        Assert.AreEqual(2, cli.Run("convert", cli["deck.pptx"], "-o", cli["b.zip"]).ExitCode);
    }

    [TestMethod]
    [Requirement("FR-LOW-154")]
    public void SlidesHiddenSlidesAndNames_AreThoseOfTheOptions()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(slides: 4, change: static presentation => presentation.Slides[1].Hidden = true);
        Assert.AreEqual(0, cli.Run("convert", deck, "--to", "png", "--slides", "2-3", "-o", cli["a"] + "/", "--name-pattern", "s{number:00}-{index}.{ext}").ExitCode);
        Assert.AreEqual(0, cli.Run("convert", deck, "--to", "bmp", "--slides", "2-3", "-o", cli["b"] + "/", "--include-hidden", "--parallel", "2").ExitCode);
        CliRunner.AssertList(cli.Files, "a/s03-2.png", "b/deck_002.bmp", "b/deck_003.bmp", "deck.pptx");
    }

    [TestMethod]
    public void Folders_AreConvertedWithTheirFolders()
    {
        using var cli = new CliRunner();
        _ = cli.Deck("in/b.pptx", slides: 1);
        _ = cli.Deck("in/a.pptx", slides: 1);
        _ = cli.Deck("in/deep/er/a.pptx", slides: 1);
        _ = cli.Write("in/readme.txt", "no deck");
        _ = cli.Write("in/~$a.pptx", "a lock");
        CliRun flat = cli.Run("convert", cli["in"], "--to", "text", "-o", cli["flat"]);
        Assert.AreEqual(0, flat.ExitCode, flat.Error);
        CliRun deep = cli.Run("convert", cli["in"], "--to", "text", "-o", cli["deep"], "--recursive", "--parallel", "3", "--json");
        Assert.AreEqual(0, deep.ExitCode, deep.Error);
        CliRunner.AssertList(cli.Files.Where(static file => !file.StartsWith("in/", StringComparison.Ordinal)), "deep/a.txt", "deep/b.txt", "deep/deep/er/a.txt", "flat/a.txt", "flat/b.txt");
        CliRunner.AssertList(deep.Json("cli/convert-result").GetProperty("results").EnumerateArray().Select(static result => Path.GetFileName(result.GetProperty("input").GetString()!)), "a.pptx", "b.pptx", "a.pptx");
    }

    [TestMethod]
    public void OneBadInput_DoesNotStopTheOthers()
    {
        using var cli = new CliRunner();
        string good = cli.Deck("good.pptx", slides: 1);
        string bad = cli.Write("bad.pptx", "no deck");
        string secret = cli.Deck("secret.pptx", slides: 1, password: "x");
        _ = Directory.CreateDirectory(cli["sub"]);
        string same = cli.Deck("sub/good.pptx", slides: 1);
        CliRun run = cli.Run("convert", good, bad, secret, same, "--to", "pdf", "-o", cli["out"], "--json");
        Assert.AreEqual(3, run.ExitCode, "The code of the first error.");
        JsonElement[] results = [.. run.Json("cli/convert-result").GetProperty("results").EnumerateArray()];
        Assert.AreEqual(1, results[0].GetProperty("outputs").GetArrayLength());
        Assert.AreEqual(3, results[1].GetProperty("error").GetProperty("exitCode").GetInt32());
        Assert.AreEqual(4, results[2].GetProperty("error").GetProperty("exitCode").GetInt32());
        Assert.AreEqual(7, results[3].GetProperty("error").GetProperty("exitCode").GetInt32(), "The first input has the name.");
        CliRunner.AssertList(cli.Files.Where(static file => file.StartsWith("out", StringComparison.Ordinal)), "out/good.pdf");
        Assert.AreEqual(3, run.Error.Split('\n').Count(static line => line.StartsWith("error", StringComparison.Ordinal) && line.Contains(".pptx: ", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void SeveralInputs_NeedAFolder()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        Assert.AreEqual(2, cli.Run("convert", deck, deck, "--to", "pdf").ExitCode);
        Assert.AreEqual(7, cli.Run("convert", deck, deck, "--to", "pdf", "-o", deck).ExitCode);
        _ = Directory.CreateDirectory(cli["empty"]);
        Assert.AreEqual(3, cli.Run("convert", cli["empty"], "--to", "pdf", "-o", cli["out"]).ExitCode);
        CliRunner.AssertList(cli.Files, "deck.pptx");
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void LinksOutOfTheFolder_AreNotFollowed()
    {
        using var cli = new CliRunner();
        _ = cli.Deck("in/a.pptx", slides: 1);
        _ = cli.Deck("other/b.pptx", slides: 1);
        _ = File.CreateSymbolicLink(cli["in/file.pptx"], cli["other/b.pptx"]);
        _ = Directory.CreateSymbolicLink(cli["in/folder"], cli["other"]);
        _ = Directory.CreateSymbolicLink(cli["in/circle"], cli["in"]);
        CliRun run = cli.Run("convert", cli["in"], "--recursive", "--to", "text", "-o", cli["out"]);
        Assert.AreEqual(0, run.ExitCode, run.Error);
        Assert.AreEqual("out/a.txt", cli.Files.Single(static file => file.StartsWith("out", StringComparison.Ordinal)));
        Assert.AreEqual(3, run.Error.Split('\n').Count(static line => line.StartsWith("note: A link", StringComparison.Ordinal)), run.Error);
    }

    [TestMethod]
    [Requirement("FR-LOW-144")]
    public void ThePasswordOfAPdf_ComesFromAnEnvironmentVariable()
    {
        using var cli = new CliRunner();
        cli.Variables["PDF_PASSWORD"] = "tulip-42";
        string deck = cli.Deck();
        CliRun run = cli.Run("convert", deck, "--to", "pdf", "--options", cli.Write("o.json", """{"pdf":{"encryption":{"userPasswordRef":"env:PDF_PASSWORD"}}}"""), "--json");
        Assert.AreEqual(0, run.ExitCode, run.Error);
        Assert.Contains("/Encrypt", Encoding.Latin1.GetString(File.ReadAllBytes(cli["deck.pdf"])));
        Assert.DoesNotContain("tulip", run.Output + run.Error);
        CliRun inline = cli.Run("convert", deck, "--to", "pdf", "--overwrite", "--options", cli.Write("o.json", """{"pdf":{"encryption":{"userPassword":"tulip-42"}}}"""));
        Assert.AreEqual(2, inline.ExitCode);
        Assert.Contains("PSA27", inline.Error);
        Assert.DoesNotContain("tulip", inline.Error);
    }

    [TestMethod]
    public void TheNativeRenderer_FallsBackWithANote()
    {
        using var cli = new CliRunner();
        CliRun run = cli.Run("convert", cli.Deck(slides: 1), "--to", "png", "--renderer", "native");
        Assert.AreEqual(0, run.ExitCode, run.Error);
        Assert.Contains("PS2601", run.Error);
        CliRun managed = cli.Run("convert", cli["deck.pptx"], "--to", "png", "--renderer", "managed", "--overwrite");
        Assert.DoesNotContain("PS2601", managed.Error);
    }

    private sealed class MemoryHost : IExportOutputResolver
    {
        public MemoryStream Bytes { get; } = new();

        public ValueTask<ExportOutputTarget?> ResolveAsync(string target, bool overwrite, CancellationToken ct)
        {
            return ValueTask.FromResult<ExportOutputTarget?>(new Target(Bytes));
        }

        private sealed class Target(MemoryStream bytes) : ExportOutputTarget
        {
            public override ValueTask<Stream> OpenAsync(string mediaType, CancellationToken ct)
            {
                return ValueTask.FromResult<Stream>(bytes);
            }

            public override ValueTask CommitAsync(CancellationToken ct)
            {
                return ValueTask.CompletedTask;
            }
        }
    }
}
