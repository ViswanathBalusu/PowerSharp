// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests.Commands;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-147")]
public sealed class RenderCommandTests
{
    // The slides have 960 by 540 points.
    [TestMethod]
    [DataRow(1280, 720, "--dpi", "96")]
    [DataRow(1280, 720, "--dpi=96", "--quiet")]
    [DataRow(960, 540, "--scale", "1")]
    [DataRow(640, 360, "--width", "640")]
    [DataRow(640, 360, "--height", "360")]
    [DataRow(480, 270, "--scale", "0.5")]
    public void AnImage_HasTheSizeOfTheOption(int width, int height, string first, string second)
    {
        using var cli = new CliRunner();
        CliRun run = cli.Run("render", cli.Deck(slides: 1), "--out-dir", cli["out"], first, second);
        Assert.AreEqual(0, run.ExitCode, run.Error);
        Assert.AreEqual((width, height), SizeOf(cli["out/deck_001.png"]));
    }

    [TestMethod]
    [DataRow("width=\"640px\"", "--width", "640")]
    [DataRow("width=\"960px\"", "--dpi", "72")]
    [DataRow("height=\"1080px\"", "--scale", "2")]
    [DataRow("height=\"270px\"", "--height", "270")]
    public void AnSvgFile_HasTheSizeOfTheOption(string expected, string option, string value)
    {
        using var cli = new CliRunner();
        CliRun run = cli.Run("render", cli.Deck(slides: 1), "--format", "svg", option, value);
        Assert.AreEqual(0, run.ExitCode, run.Error);
        string svg = File.ReadAllText(cli["deck_001.svg"]);
        Assert.Contains(expected, svg[..svg.IndexOf('>', svg.IndexOf("<svg", StringComparison.Ordinal))]);
    }

    [TestMethod]
    [DataRow("jpeg", ".jpg")]
    [DataRow("bmp", ".bmp")]
    [DataRow("tiff", ".tiff")]
    [DataRow("gif", ".gif")]
    [DataRow("svg", ".svg")]
    public void EveryFormat_IsWritten(string format, string extension)
    {
        using var cli = new CliRunner();
        CliRun run = cli.Run("render", cli.Deck(slides: 3), "-f", format, "--slides", "2-", "--scale", "0.5", "--json");
        Assert.AreEqual(0, run.ExitCode, run.Error);
        JsonElement images = run.Json("cli/render-result").GetProperty("images");
        CliRunner.AssertList(images.EnumerateArray().Select(static image => image.GetProperty("slide").GetInt32()), 2, 3);
        CliRunner.AssertList(cli.Files, "deck.pptx", "deck_002" + extension, "deck_003" + extension);
    }

    [TestMethod]
    [Requirement("FR-LOW-202")]
    public void Marks_HaveAMapThatFollowsTheSchema()
    {
        using var cli = new CliRunner();
        CliRun run = cli.Run("render", cli.Deck(), "--marks", "--out-dir", cli["out"], "--json");
        Assert.AreEqual(0, run.ExitCode, run.Error);
        JsonElement images = run.Json("cli/render-result").GetProperty("images");
        Assert.AreEqual(2, images.GetArrayLength());
        CliRunner.AssertList(cli.Files, "deck.pptx", "out/deck_001.marks.json", "out/deck_001.png", "out/deck_002.marks.json", "out/deck_002.png");
        using var map = JsonDocument.Parse(File.ReadAllBytes(images[0].GetProperty("map").GetString()!));
        CliRunner.AssertFollows(map.RootElement, "agent/mark-map");
        Assert.AreEqual(1, map.RootElement.GetProperty("entries").GetArrayLength());
        Assert.StartsWith("slide:", map.RootElement.GetProperty("slide").GetString());
        (int width, int height) = SizeOf(cli["out/deck_001.png"]);
        Assert.AreEqual(width, map.RootElement.GetProperty("width").GetInt32());
        Assert.AreEqual(height, map.RootElement.GetProperty("height").GetInt32());
        CliRun plain = cli.Run("render", cli["deck.pptx"], "--vision", "--out-dir", cli["plain"]);
        Assert.AreEqual(0, plain.ExitCode, plain.Error);
        Assert.IsFalse(cli.Files.Any(static file => file.StartsWith("plain/", StringComparison.Ordinal) && file.EndsWith(".json", StringComparison.Ordinal)));
        CollectionAssert.AreNotEqual(File.ReadAllBytes(cli["plain/deck_001.png"]), File.ReadAllBytes(cli["out/deck_001.png"]), "The marks are drawn.");
    }

    [TestMethod]
    public void AContactSheet_HasAMapOfItsCells()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(slides: 5, change: static presentation => presentation.Slides[1].Hidden = true);
        CliRun run = cli.Run("render", deck, "--contact-sheet", "--slides", "1-4");
        Assert.AreEqual(0, run.ExitCode, run.Error);
        using var map = JsonDocument.Parse(File.ReadAllBytes(cli["deck_contact-sheet.json"]));
        CliRunner.AssertList(map.RootElement.GetProperty("cells").EnumerateArray().Select(static cell => cell.GetProperty("number").GetInt32()), 1, 3, 4);
        Assert.AreEqual(SizeOf(cli["deck_contact-sheet.png"]), (map.RootElement.GetProperty("width").GetInt32(), map.RootElement.GetProperty("height").GetInt32()));
    }

    [TestMethod]
    [DataRow("--width 10 --height 10")]
    [DataRow("--vision --contact-sheet")]
    [DataRow("--vision --dpi 10")]
    [DataRow("--marks --format svg")]
    [DataRow("--format pdf")]
    [DataRow("--dpi 0")]
    [DataRow("--dpi 10 --format svg")]
    [DataRow("--scale 1,5")]
    [DataRow("--slides 9")]
    public void OptionsThatDoNotGoTogether_AreAUsageError(string options)
    {
        using var cli = new CliRunner();
        CliRun run = cli.Run(["render", cli.Deck(), .. options.Split(' ')]);
        Assert.AreEqual(2, run.ExitCode, run.Error);
        CliRunner.AssertList(cli.Files, "deck.pptx");
    }

    private static (int Width, int Height) SizeOf(string png)
    {
        byte[] bytes = File.ReadAllBytes(png);
        return (BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)));
    }
}
