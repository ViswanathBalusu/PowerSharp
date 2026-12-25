// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json.Nodes;
using PowerSharp.ReferenceRenderTool;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Tools.Tests.Reference;

/// <summary>Tests of <c>powersharp-reference-render render</c> with a session without PowerPoint (T36.15.01, T36.15.04; FR-TST-170, FR-TST-171, FR-TST-174, FR-TST-176).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-171")]
[Requirement("FR-TST-174")]
[Requirement("FR-TST-176")]
public sealed class ReferenceRenderTests
{
    [TestMethod]
    public void Render_RecordsEverySlideWithItsProvenance()
    {
        using ReferenceFixture fixture = new ReferenceFixture().With("a", "slides=2").With("b", "slides=1");
        FakePowerPoint session = new();

        (int code, string output, string error) = fixture.Tool(session, "render", "--query", "format:pptx", "--runner", "image-7");

        Assert.AreEqual(Cli.Success, code, output + error);
        // One PowerPoint for both files.
        Assert.AreEqual("start, open slides=2, export slide, close, open slides=1, export slide, close, end", string.Join(", ", session.Calls));
        var store = BaselineStore.Open(fixture.Output);
        BaselineEntry entry = store.Find(new VisualPage("team/a", "slide", 2)).Truth!;
        Assert.AreEqual(("powerpoint", "16.0", "100"), (entry.Renderer, entry.RendererVersion, entry.RendererBuild));
        Assert.AreEqual(new VisualSettings(1920, 144, "color"), entry.Settings);
        Assert.AreEqual((ReferenceProvenance.Windows, "1.2.3", "image-7", true), (entry.Provenance!.Platform, entry.Provenance.OsVersion, entry.Provenance.Runner, entry.Provenance.BundledFontsOnly));
        Assert.AreEqual(2, TestPng.Read(store.ReadImage(entry)!)[0, 0].G, "The pages are in the wrong order.");
        Assert.IsEmpty(store.Manifests["team"].Validate("team", committed: true));
        JsonNode report = JsonNode.Parse(File.ReadAllText(Path.Combine(fixture.Output, ReferenceReport.FileName)))!;
        Assert.AreEqual("Opened", (string?)report["files"]![0]!["outcome"]);
        Assert.AreEqual("team/a#slide-2", (string?)report["files"]![0]!["pages"]![1]!["page"]);
        // Without --record the repository stays as it was, and the copies are gone.
        Assert.IsFalse(Directory.Exists(Path.Combine(fixture.Root, "corpus", "baselines")));
        Assert.IsEmpty(Directory.GetFileSystemEntries(Path.Combine(fixture.Output, "work")));
    }

    [TestMethod]
    public void Record_WritesTheManifestAndTheStoreAndKeepsMasks()
    {
        using ReferenceFixture fixture = new ReferenceFixture().With("a", "slides=1");
        string cloud = Path.Combine(fixture.Root, "cloud");
        VisualPage page = new("team/a", "slide", 1);
        Assert.AreEqual(Cli.Success, fixture.Tool(new FakePowerPoint(), "render", "--id", "team/a", "--record").Code);
        var store = BaselineStore.Open(fixture.Root);
        store.Record(store.Find(page).Truth! with { Masks = [new MaskRegion(1, 2, 3, 4, "the date")] });

        Assert.AreEqual(Cli.Success, fixture.Tool(new FakePowerPoint { Shade = 90 }, "render", "--id", "team/a", "--record", "--store", cloud).Code);

        BaselineEntry entry = BaselineStore.Open(fixture.Root).Find(page).Truth!;
        Assert.AreEqual("the date", entry.Masks!.Single().Reason);
        Assert.IsTrue(File.Exists(Path.Combine(cloud, entry.Sha256[..2], entry.Sha256)));
    }

    // The pictures of the two platforms are not the same baseline.
    [TestMethod]
    [Requirement("FR-TST-170")]
    public void Platforms_HaveBaselinesOfTheirOwn()
    {
        using ReferenceFixture fixture = new ReferenceFixture().With("a", "slides=1");
        _ = fixture.Tool(new FakePowerPoint(), "render", "--id", "team/a", "--record");
        _ = fixture.Tool(new FakePowerPoint(ReferenceProvenance.MacOS) { Shade = 50 }, "render", "--id", "team/a", "--record");

        var store = BaselineStore.Open(fixture.Root);
        VisualPage page = new("team/a", "slide", 1);
        BaselineEntry windows = store.Find(page).Truth!;
        BaselineEntry mac = store.Find(page, ReferenceProvenance.MacOS).Truth!;
        Assert.AreEqual(ReferenceProvenance.Windows, windows.Provenance!.Platform);
        Assert.AreEqual(ReferenceProvenance.MacOS, mac.Provenance!.Platform);
        Assert.AreNotEqual(windows.Sha256, mac.Sha256);
        Assert.IsEmpty(store.Manifests["team"].Validate("team", committed: true));
    }

    [TestMethod]
    public void RefusedFile_IsRecordedAndTheRunGoesOn()
    {
        using ReferenceFixture fixture = new ReferenceFixture().With("a", "refuse").With("b", "slides=1");

        (int code, string output, _) = fixture.Tool(new FakePowerPoint(), "render", "--query", "format:pptx");

        Assert.AreEqual(Cli.Failed, code);
        StringAssert.Contains(output, "failed  team/a: PowerPoint cannot read (folder)");
        Assert.DoesNotContain(fixture.Root, output, "The message has a path of the computer.");
        Assert.IsNotNull(BaselineStore.Open(fixture.Output).Find(new VisualPage("team/b", "slide", 1)).Truth);
    }

    [TestMethod]
    [DataRow("hang")]
    [DataRow("hang-export slides=1")]
    public void Hang_IsAReferenceFailure_WindowsStartsAgain_MacStops(string text)
    {
        using ReferenceFixture fixture = new ReferenceFixture().With("a", text).With("b", "slides=1");

        FakePowerPoint windows = new();
        Assert.AreEqual(Cli.Failed, fixture.Tool(windows, "render", "--query", "format:pptx").Code);
        CollectionAssert.Contains(windows.Calls, "open slides=1");

        // On macOS a person has to look at PowerPoint: nothing more is sent to it, not even a close.
        FakePowerPoint mac = new(ReferenceProvenance.MacOS);
        (int code, _, string error) = fixture.Tool(mac, "render", "--query", "format:pptx", "--out", "mac");
        Assert.AreEqual(Cli.NeedsPerson, code);
        StringAssert.Contains(error, "ended early");
        CollectionAssert.DoesNotContain(mac.Calls, "open slides=1");
        CollectionAssert.DoesNotContain(mac.Calls, "close");
        StringAssert.Contains(File.ReadAllText(Path.Combine(fixture.Root, "mac", ReferenceReport.FileName)), "NotRun");
    }

    [TestMethod]
    public void ForeignPresentation_EndsTheRun()
    {
        using ReferenceFixture fixture = new ReferenceFixture().With("a", "foreign").With("b", "slides=1");
        FakePowerPoint session = new();

        Assert.AreEqual(Cli.NeedsPerson, fixture.Tool(session, "render", "--query", "format:pptx").Code);

        CollectionAssert.DoesNotContain(session.Calls, "open slides=1");
    }

    [TestMethod]
    [DataRow(nameof(PowerPointFailure.NotPermitted))]
    [DataRow(nameof(PowerPointFailure.ForeignPresentation))]
    [DataRow(nameof(PowerPointFailure.NoAnswer))]
    public void FailedStart_OpensNothing(string failure)
    {
        using ReferenceFixture fixture = new ReferenceFixture().With("a", "slides=1");
        FakePowerPoint session = new() { StartFailure = Enum.Parse<PowerPointFailure>(failure) };

        Assert.AreEqual(Cli.NeedsPerson, fixture.Tool(session, "render", "--id", "team/a").Code);

        Assert.AreEqual("start, end", string.Join(", ", session.Calls));
    }

    // A file is recorded as a whole or not at all.
    [TestMethod]
    [DataRow("slides=2 wide", "1921 x 20 pixels")]
    [DataRow("slides=2 lost", "exported 1 slide pages of 2")]
    public void WrongPictures_AreNotRecorded(string text, string problem)
    {
        using ReferenceFixture fixture = new ReferenceFixture().With("a", text);

        (int code, string output, _) = fixture.Tool(new FakePowerPoint(), "render", "--id", "team/a");

        Assert.AreEqual(Cli.Failed, code);
        StringAssert.Contains(output, problem);
        Assert.IsEmpty(BaselineStore.Open(fixture.Output).Manifests);
    }

    [TestMethod]
    public void NotesAndHandouts_AreOptional()
    {
        using ReferenceFixture fixture = new ReferenceFixture().With("a", "slides=1");

        (int code, string output, _) = fixture.Tool(new FakePowerPoint(), "render", "--id", "team/a", "--notes", "--handouts");

        Assert.AreEqual(Cli.Success, code);
        StringAssert.Contains(output, "note  team/a: No handouts.");
        Assert.IsNotNull(BaselineStore.Open(fixture.Output).Find(new VisualPage("team/a", "notes", 1)).Truth);
    }

    [TestMethod]
    [DataRow("MIT", true)]
    [DataRow("MPL-2.0", true)]
    [DataRow("CC-BY-ND-4.0 OR MIT", true)]
    [DataRow("CC-BY-ND-4.0", false)]
    [DataRow("CC-BY-NC-4.0", false)]
    [DataRow("MIT AND CC-BY-NC-4.0", false)]
    [DataRow("LicenseRef-permission-9", false)]
    [DataRow("No-Such-License", false)]
    public void License_DecidesWhatIsRendered(string license, bool rendered)
    {
        using ReferenceFixture fixture = new ReferenceFixture().With("a", "slides=1", license);
        FakePowerPoint session = new();

        (int code, string output, _) = fixture.Tool(session, "render", "--id", "team/a");

        Assert.AreEqual(Cli.Success, code);
        Assert.AreEqual(rendered, session.Calls.Contains("open slides=1"));
        Assert.AreEqual(!rendered, output.Contains("left out  team/a", StringComparison.Ordinal), output);
    }

    [TestMethod]
    public void DryRun_NamesTheReasonsAndStartsNothing()
    {
        using ReferenceFixture fixture = new ReferenceFixture()
            .With("good", "slides=1")
            .With("hostile", "1", tags: ["hostile"])
            .With("repair", "2", opens: false)
            .With("locked", "3", tags: ["encrypted"])
            .With("linked", "4", tags: ["rel-external:http://schemas.openxmlformats.org/officeDocument/2006/relationships/oleObject"])
            .With("web", "5", tags: ["rel-external:http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink"])
            .With("odp", "6", format: "odp")
            .With("missing", "7", cached: false);
        FakePowerPoint session = new(ReferenceProvenance.MacOS);

        (int code, string output, _) = fixture.Tool(session, "render", "--query", "format:pptx or format:odp", "--dry-run");

        Assert.AreEqual(Cli.Success, code);
        Assert.AreEqual("end", string.Join(", ", session.Calls));
        foreach (string line in (string[])["open  team/good", "skip  team/hostile: a hostile", "skip  team/repair: the manifest", "skip  team/locked: PowerPoint asks for the password", "skip  team/linked: PowerPoint asks about", "open  team/web", "skip  team/odp: ", "skip  team/missing: the file is not in the cache", "2 of 8 files"])
        {
            StringAssert.Contains(output, line);
        }
    }

    [TestMethod]
    [DataRow("render")]
    [DataRow("render --id team/none")]
    [DataRow("render --id team/a --query format:pptx")]
    [DataRow("render --id team/a --timeout 0")]
    [DataRow("render --id team/a --timeout 601")]
    [DataRow("render --id")]
    [DataRow("render --id team/a --force")]
    [DataRow("open-check")]
    [DataRow("publish")]
    public void WrongArguments_StartNothing(string arguments)
    {
        using ReferenceFixture fixture = new ReferenceFixture().With("a", "slides=1");
        FakePowerPoint session = new();

        Assert.AreEqual(Cli.UsageError, fixture.Tool(session, arguments.Split(' ')).Code);

        CollectionAssert.DoesNotContain(session.Calls, "start");
    }

    // What PowerPoint writes into its files does not reach the store.
    [TestMethod]
    public void Metadata_IsDroppedAndAForeignProfileIsNamed()
    {
        RgbaImage image = new(2, 1);
        image[1, 0] = (1, 2, 3, 255);
        byte[] plain = TestPng.Write(image);
        const int AfterHeader = 8 + 25;
        byte[] Chunk(string type, string content)
        {
            byte[] data = Encoding.Latin1.GetBytes(content);
            byte[] length = [0, 0, 0, (byte)data.Length];
            byte[] body = [.. Encoding.ASCII.GetBytes(type), .. data];
            byte[] crc = BitConverter.GetBytes(System.IO.Hashing.Crc32.HashToUInt32(body));
            Array.Reverse(crc);
            return [.. length, .. body, .. crc];
        }

        byte[] exported = [.. plain[..AfterHeader], .. Chunk("iCCP", "Display P3\0\0x"), .. Chunk("tEXt", "Author\0Somebody"), .. plain[AfterHeader..]];

        var picture = ExportedPicture.Read(exported);

        Assert.AreEqual("Display P3", picture.ColorProfile);
        CollectionAssert.AreEqual(plain, picture.Png);
        Assert.IsNull(ExportedPicture.Read(plain).ColorProfile);
    }
}
