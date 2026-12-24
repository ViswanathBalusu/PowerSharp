// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Agents.Stores.FileSystem;
using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Ai.TestKit;
using PowerSharp.Imaging;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Imaging;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Agents.Tests.Uploads;

/// <summary>Files of people: what they are is read from their content, and nothing that a client says about them is believed.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-164")]
public sealed class UploadTests
{
    private const string Svg = """<svg xmlns="http://www.w3.org/2000/svg" width="10" height="10"><rect width="5" height="5"/></svg>""";

    [TestMethod]
    [DataRow("One line.\nAnd another one, with a comma.\n", "text/plain")]
    [DataRow("Umlauts: \u00e4\u00f6\u00fc \u4f60\u597d", "text/plain")]
    [DataRow("\uFEFFWith a mark\r\n\tand a tab", "text/plain")]
    [DataRow("A < B, and <b> is no page", "text/plain")]
    [DataRow("# Title\n\nText\n", "text/markdown")]
    [DataRow("See [this](https://example.com).", "text/markdown")]
    [DataRow("```\ncode\n```", "text/markdown")]
    [DataRow("name,count\nA,1\nB,2\n", "text/csv")]
    [DataRow("name;count\n\"A;\nB\";1", "text/csv")]
    [DataRow("name\tcount\r\nA\t1\r\n", "text/csv")]
    public async Task Text_IsTypedByItsContent(string content, string mediaType)
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        byte[] bytes = Encoding.UTF8.GetBytes(content);
        UploadRecord upload = await UploadAsync(host, id, bytes, "notes.exe");
        Assert.AreEqual(UploadType.Text, upload.Type);
        Assert.AreEqual(mediaType, upload.MediaType);
        Assert.AreEqual(bytes.Length, upload.Size);
        Assert.StartsWith("notes.exe.", upload.Name);
        using var copy = new MemoryStream();
        await using (Stream stored = await host.Artifacts.OpenUploadAsync(TestHost.Ann, id, upload.Id))
        {
            await stored.CopyToAsync(copy);
        }

        CollectionAssert.AreEqual(bytes, copy.ToArray());
    }

    [TestMethod]
    [DataRow(ImageFormatName.Png, "image/png", ".png")]
    [DataRow(ImageFormatName.Jpeg, "image/jpeg", ".jpg")]
    [DataRow(ImageFormatName.Svg, "image/svg+xml", ".svg")]
    public async Task Picture_IsTypedByItsContent(ImageFormatName format, string mediaType, string extension)
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        UploadRecord upload = await UploadAsync(host, id, Picture(format), "deck.pptx");
        Assert.AreEqual((UploadType.Image, mediaType, "deck.pptx" + extension), (upload.Type, upload.MediaType, upload.Name));
        Assert.AreEqual("a" + extension.ToUpperInvariant(), (await UploadAsync(host, id, Picture(format), "a" + extension.ToUpperInvariant())).Name);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptx, ".pptx")]
    [DataRow(DocumentFormat.Ppsx, ".ppsx")]
    [DataRow(DocumentFormat.Potx, ".potx")]
    [DataRow(DocumentFormat.PptxFlatXml, ".xml")]
    public async Task Deck_IsTypedByItsContent(DocumentFormat format, string extension)
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        UploadRecord upload = await UploadAsync(host, id, TestHost.Deck(format, "Two"), "photo.png");
        Assert.AreEqual((UploadType.Deck, DeckFormats.Of(format).MediaType, "photo.png" + extension), (upload.Type, upload.MediaType, upload.Name));
        CollectionAssert.AreEqual((string[])["One"], await host.TitlesAsync(TestHost.Ann, id), "An upload changes no deck.");
    }

    [TestMethod]
    public async Task BinaryDeck_IsTypedByItsContent()
    {
        const string Id = "team-authored/ppt-basic";
        CorpusFile? file = CorpusApi.Default.Files.FirstOrDefault(candidate => candidate.Id == Id);
        if (file is not { IsCached: true })
        {
            Assert.Inconclusive("The deck " + Id + " is not in corpus/.cache. Fill it with: " + CorpusApi.FetchCommand);
        }

        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        UploadRecord upload = await UploadAsync(host, id, file.ReadAllBytes(), "photo.png");
        Assert.AreEqual((UploadType.Deck, "application/vnd.ms-powerpoint", "photo.png.ppt"), (upload.Type, upload.MediaType, upload.Name));
    }

    [TestMethod]
    public async Task DamagedDeck_IsTakenWhenTheReaderRecoversIt()
    {
        // The reader decides what a deck is, and it reads what is left of a package whose end is missing.
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        byte[] deck = TestHost.Deck(DocumentFormat.Pptx, "Two");
        byte[] half = deck[..(deck.Length / 2)];
        using (var recovered = Presentation.Load(half))
        {
            Assert.AreEqual(DocumentFormat.Pptx, recovered.SourceFormat);
        }

        UploadRecord upload = await UploadAsync(host, id, half, "half.pptx");
        Assert.AreEqual(UploadType.Deck, upload.Type);
        Assert.IsTrue(upload.Check!.WasRepaired, "A person learns that something may be missing.");
        Assert.IsNotEmpty(upload.Check.Issues);
        Assert.IsTrue(upload.Check.Issues.All(issue => issue.Code.StartsWith("PS", StringComparison.Ordinal) && issue.Name.Length > 0 && issue.Count > 0));
        Assert.AreEqual(upload.Check, Assert.ContainsSingle(await host.Artifacts.ListUploadsAsync(TestHost.Ann, id)).Check, "It is kept with the file.");
    }

    [TestMethod]
    public async Task WholeDeck_SaysThatNothingWasRepaired()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        UploadRecord deck = await UploadAsync(host, id, TestHost.Deck(DocumentFormat.Pptx, "Two"), "whole.pptx");
        Assert.IsFalse(deck.Check!.WasRepaired, string.Join("; ", deck.Check.Issues));
        UploadRecord text = await UploadAsync(host, id, "Hello."u8.ToArray(), "notes.txt");
        Assert.IsNull(text.Check, "It is no deck.");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Check_IsKeptInFilesAndTheModelLearnsOfARepair(bool isDamaged)
    {
        using var folder = new TestTempDirectory();
        byte[] deck = TestHost.Deck(DocumentFormat.Pptx, "Two");
        byte[] content = isDamaged ? deck[..(deck.Length / 2)] : deck;
        string workspace;
        UploadRecord upload;
        using (var stores = FileSystemStores.Open(folder.Path))
        {
            await using var host = new AgentHost(TestHost.Options().With(stores));
            workspace = await host.CreateAsync(TestHost.Ann, "One");
            upload = await UploadAsync(host, workspace, content, "deck.pptx");
        }

        using var again = FileSystemStores.Open(folder.Path);
        await using var kit = new AgentTestHost(new ChatScript().Respond("I see."), options => options.With(again));
        Assert.AreEqual(upload, Assert.ContainsSingle(await kit.Host.Artifacts.ListUploadsAsync(TestHost.Ann, workspace)));
        string thread = (await kit.Host.Threads.CreateAsync(TestHost.Ann, workspace)).Id;
        RunTest.AssertCompleted(await RunTest.ReadAsync(kit.Host.StartRunAsync(new RunRequest(TestHost.Ann, workspace, thread, [new TextInput("Look."), new UploadInput(upload.Id)]))));
        string seen = string.Join('\n', kit.Client.Requests[0].Messages.Select(message => message.Text));
        Assert.Contains(upload.Id, seen);
        Assert.AreEqual(isDamaged, seen.Contains("Content may be missing", StringComparison.Ordinal), seen);
    }

    [TestMethod]
    public async Task WhatTheHostDoesNotTake_IsRefusedAndNotStored()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        byte[] deck = TestHost.Deck(DocumentFormat.Pptx, "Two");
        (string Name, byte[] Content)[] files =
        [
            ("nothing", []),
            ("blank", "  \n"u8.ToArray()),
            ("binary", [1, 2, 3, 4, 5, 6, 7, 8, 9]),
            ("zero", "text\0text"u8.ToArray()),
            ("latin1", [(byte)'a', 0xE4, (byte)'b']),
            ("cut character", [(byte)'a', 0xE4, 0xBD]),
            ("utf16", Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("Text")).ToArray()),
            ("html", "<!DOCTYPE html><html><script>alert(1)</script></html>"u8.ToArray()),
            ("xml", "<?xml version=\"1.0\"?><a/>"u8.ToArray()),
            ("pdf", "%PDF-1.7\n1 0 obj"u8.ToArray()),
            ("rtf", @"{\rtf1 Text}"u8.ToArray()),
            ("zip", Zip()),
            ("beginning of a deck", deck[..200]),
            ("half a picture", Picture(ImageFormatName.Png)[..12]),
            ("program", "MZ\u0090\0\u0003"u8.ToArray()),
        ];
        foreach ((string name, byte[] content) in files)
        {
            try
            {
                UploadRecord taken = await UploadAsync(host, id, content, "a.txt");
                Assert.Fail(name + " was taken as " + taken.MediaType + ".");
            }
            catch (AgentHostException exception)
            {
                Assert.AreEqual("PSA4112", exception.Code.ToString(), name);
                Assert.DoesNotContain("a.txt", exception.Message, name);
            }
        }

        Assert.IsEmpty(await host.Artifacts.ListUploadsAsync(TestHost.Ann, id));
    }

    [TestMethod]
    public async Task Polyglot_IsWhatItBeginsAs()
    {
        // A picture with a deck behind it: a ZIP reader finds the deck from the end.
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        UploadRecord upload = await UploadAsync(host, id, [.. Picture(ImageFormatName.Png), .. TestHost.Deck(DocumentFormat.Pptx, "Two")], "two.pptx");
        Assert.AreEqual((UploadType.Image, "image/png", "two.pptx.png"), (upload.Type, upload.MediaType, upload.Name));
    }

    [TestMethod]
    public async Task Limit_IsReachedInTheMiddleOfTheStream()
    {
        const int Limit = 200_000;
        await using var host = new AgentHost(TestHost.Options() with { Limits = new AgentHostLimits { MaxFileUploadBytes = Limit, MaxDeckUploadBytes = 3 * Limit } });
        string id = await host.CreateAsync(TestHost.Ann, "One");
        Assert.AreEqual(Limit, (await UploadAsync(host, id, Enumerable.Repeat((byte)'a', Limit).ToArray(), null)).Size);

        foreach ((byte first, int most) in new[] { ((byte)'a', Limit), ((byte)'<', 3 * Limit) })
        {
            // Only what begins like a deck is read as far as a deck may go.
            var endless = new EndlessStream(first);
            _ = await TestHost.FailsAsync("PSA4112", async () => await host.Artifacts.UploadAsync(TestHost.Ann, id, endless));
            Assert.IsLessThanOrEqualTo(most + (128 * 1024), endless.Position);
        }

        _ = await TestHost.FailsAsync("PSA4112", async () => await UploadAsync(host, id, [.. "<"u8, .. Enumerable.Repeat((byte)'a', Limit)], null));
        Assert.HasCount(1, await host.Artifacts.ListUploadsAsync(TestHost.Ann, id));
    }

    [TestMethod]
    public async Task Picture_WithTooManyPixels_IsRefused()
    {
        PowerSharp.Ai.PresentationSessionOptions session = TestHost.Options().Session;
        await using var host = new AgentHost(TestHost.Options() with { Session = session with { Limits = session.Limits with { MaxImagePixels = 63 } } });
        string id = await host.CreateAsync(TestHost.Ann, "One");
        _ = await TestHost.FailsAsync("PSA4112", async () => await UploadAsync(host, id, Picture(ImageFormatName.Png), null));
    }

    [TestMethod]
    [Requirement("FR-AGT-167")]
    public async Task Files_AreCountedListedDeletedAndGoWithTheWorkspace()
    {
        var clock = new TestClock();
        AgentHostOptions options = TestHost.Options(clock) with { Limits = new AgentHostLimits { MaxUploadsPerWorkspace = 2 } };
        await using var host = new AgentHost(options);
        string id = await host.CreateAsync(TestHost.Ann, "One");
        UploadRecord first = await UploadAsync(host, id, "b"u8.ToArray(), "../../etc/pass\u202Ewd.txt");
        clock.Advance(TimeSpan.FromSeconds(1));
        UploadRecord second = await UploadAsync(host, id, "a"u8.ToArray(), null);
        Assert.AreEqual("passwd.txt", first.Name);
        Assert.AreEqual("upload.txt", second.Name);
        Assert.IsTrue(EntityId.Is(first.Id, EntityKind.Upload));
        Assert.AreEqual(TestClock.DefaultStart, first.CreatedAt);
        Assert.AreEqual("3e23e8160039594a33894f6564e1b1348bbd7a0088d42c4acb73eeaed59c009d", first.Sha256);
        CollectionAssert.AreEqual(new[] { first, second }, (await host.Artifacts.ListUploadsAsync(TestHost.Ann, id)).ToArray());

        var unread = new EndlessStream((byte)'a');
        _ = await TestHost.FailsAsync("PSA4112", async () => await host.Artifacts.UploadAsync(TestHost.Ann, id, unread));
        Assert.AreEqual(0, unread.Position, "There is no room, so nothing is read.");
        await host.Artifacts.DeleteUploadAsync(TestHost.Ann, id, first.Id);
        _ = await TestHost.FailsAsync("PSA4101", async () => await host.Artifacts.DeleteUploadAsync(TestHost.Ann, id, first.Id));
        _ = await TestHost.FailsAsync("PSA4101", async () => await host.Artifacts.OpenUploadAsync(TestHost.Ann, id, first.Id));
        _ = await UploadAsync(host, id, "c"u8.ToArray(), null);
        await host.Workspaces.DeleteAsync(TestHost.Ann, id);
        Assert.IsEmpty(await options.ArtifactStore.ListAsync(TestHost.Ann, id, StoredFileKind.Upload, CancellationToken.None));
    }

    [TestMethod]
    public async Task UploadsAtTheSameTime_AreLimitedForEachPrincipal()
    {
        await using var host = new AgentHost(TestHost.Options() with { Limits = new AgentHostLimits { MaxConcurrentUploads = 1 } });
        string ann = await host.CreateAsync(TestHost.Ann, "One");
        string bob = await host.CreateAsync(TestHost.Bob, "One");
        var gate = new GatedStream("text"u8.ToArray());
        Task<UploadRecord> slow = host.Artifacts.UploadAsync(TestHost.Ann, ann, gate).AsTask();
        await gate.Reached.WaitAsync(TimeSpan.FromSeconds(60));
        _ = await TestHost.FailsAsync("PSA4110", async () => await UploadAsync(host, ann, "a"u8.ToArray(), null));
        using (var file = new MemoryStream("a"u8.ToArray()))
        {
            _ = await host.Artifacts.UploadAsync(TestHost.Bob, bob, file);
        }

        // The workspace is free while the file comes in.
        await host.AddSlideAsync(TestHost.Ann, ann, "Two");
        gate.Open();
        _ = await slow.WaitAsync(TimeSpan.FromSeconds(60));
        _ = await UploadAsync(host, ann, "a"u8.ToArray(), null);
    }

    [TestMethod]
    [Requirement("FR-AGT-167")]
    public async Task ForeignPrincipalAndOtherWorkspace_FindNothing()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        string other = await host.CreateAsync(TestHost.Ann, "Other");
        UploadRecord upload = await UploadAsync(host, id, "a"u8.ToArray(), null);
        IArtifactCatalog files = host.Artifacts;
        _ = await TestHost.FailsAsync("PSA4101", async () => await files.UploadAsync(TestHost.Bob, id, new MemoryStream("a"u8.ToArray())));
        _ = await TestHost.FailsAsync("PSA4101", async () => await files.ListUploadsAsync(TestHost.Bob, id));
        _ = await TestHost.FailsAsync("PSA4101", async () => await files.OpenUploadAsync(TestHost.Bob, id, upload.Id));
        _ = await TestHost.FailsAsync("PSA4101", async () => await files.DeleteUploadAsync(TestHost.Bob, id, upload.Id));
        Assert.IsEmpty(await files.ListUploadsAsync(TestHost.Ann, other));
        foreach (string file in (string[])[upload.Id, "../" + upload.Id, "deck.pptx", string.Empty])
        {
            _ = await TestHost.FailsAsync("PSA4101", async () => await files.OpenUploadAsync(TestHost.Ann, other, file));
        }
    }

    internal static async Task<UploadRecord> UploadAsync(AgentHost host, string id, byte[] content, string? name)
    {
        // As a request body comes: without a length, and in small pieces.
        await using var stream = new TrickleStream(content);
        return await host.Artifacts.UploadAsync(TestHost.Ann, id, stream, name);
    }

    internal static byte[] Picture(ImageFormatName format)
    {
        if (format == ImageFormatName.Svg)
        {
            return Encoding.UTF8.GetBytes(Svg);
        }

        byte[] png = TestPng.Write(new RgbaImage(8, 8));
        if (format == ImageFormatName.Png)
        {
            return png;
        }

        using var image = RasterImage.Decode(png);
        using var file = new MemoryStream();
        image.Encode(file, new JpegEncoderOptions());
        return file.ToArray();
    }

    private static byte[] Zip()
    {
        using var file = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(file, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            _ = zip.CreateEntry("a.txt");
        }

        return file.ToArray();
    }

    /// <summary>The pictures of these tests.</summary>
    public enum ImageFormatName
    {
        /// <summary>PNG.</summary>
        Png,

        /// <summary>JPEG.</summary>
        Jpeg,

        /// <summary>SVG.</summary>
        Svg,
    }
}
