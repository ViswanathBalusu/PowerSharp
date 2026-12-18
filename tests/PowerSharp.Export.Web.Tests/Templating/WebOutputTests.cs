// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Web.Tests.Templating;

/// <summary>
/// Tests of <c>WebOutput</c>, the resource binding and the sinks (T30.13.02, FR-WEB-208, FR-WEB-210): files of every kind that are registered under
/// validated, unique paths; model objects and resource values that the <c>resource</c> helper resolves to relative URLs; and sinks that receive each
/// file once and write it through an export output. Expected values are written out by hand from the spec and from the templates used.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-208")]
[Requirement("FR-WEB-210")]
public sealed class WebOutputTests
{
    private static readonly DiagnosticCode s_ps3014 = DiagnosticCode.Parse("PS3014");

    // ------------------------------------------------------------------ helpers

    private static WebValue S(string text)
    {
        return WebValue.From(text);
    }

    private static WebValue Obj(params (string Name, WebValue Value)[] members)
    {
        return WebValue.Object(members.Select(static m => new KeyValuePair<string, WebValue>(m.Name, m.Value)));
    }

    private static byte[] Bytes(params byte[] bytes)
    {
        return bytes;
    }

    private static string Utf8(ReadOnlyMemory<byte> bytes)
    {
        return new UTF8Encoding(false).GetString(bytes.Span);
    }

    private static async Task<(string Path, string MediaType, byte[] Bytes)[]> SaveToListAsync(WebExportPipeline pipeline)
    {
        var sink = new ListSink();
        await pipeline.SaveAsync(sink);
        return [.. sink.Files];
    }

    private sealed class ListSink : IWebOutputSink
    {
        public List<(string Path, string MediaType, byte[] Bytes)> Files { get; } = [];

        public async ValueTask SaveAsync(WebOutputFile file, CancellationToken ct)
        {
            using var buffer = new MemoryStream();
            await file.WriteAsync(buffer, ct);
            Files.Add((file.Path, file.MediaType, buffer.ToArray()));
        }
    }

    // A blob source over bytes that does not reveal them as memory, so the sink reads them through a stream.
    private sealed class StreamOnlySource(byte[] bytes) : IBlobSource
    {
        public int Opened { get; private set; }

        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            Opened++;
            return new MemoryStream(bytes, writable: false);
        }
    }

    private sealed class ResidentSource(byte[] bytes) : IBlobSource
    {
        public int Opened { get; private set; }

        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            Opened++;
            return new MemoryStream(bytes, writable: false);
        }

        public bool TryGetMemory(out ReadOnlyMemory<byte> memory)
        {
            memory = bytes;
            return true;
        }
    }

    private sealed class StubFace(FontProgramFormat format) : IFontFaceRef
    {
        public FontProgram Program { get; } = FontProgram.Create(format, new byte[] { 0, 1, 0, 0, 7 });

        public FontFaceIdentity Identity => FontFaceIdentity.ForProgram("Stub", 400, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, Program);

        public int UnitsPerEm => 1000;

        public int GlyphCount => 1;

        public FontFaceMetrics Metrics { get; } = new(0.8f, -0.2f, 0f);

        public GraphicsPath GetOutline(uint glyphId)
        {
            return GraphicsPath.Empty;
        }

        public float GetHorizontalAdvance(uint glyphId)
        {
            return 0.5f;
        }

        public float GetVerticalAdvance(uint glyphId)
        {
            return 1f;
        }
    }

    // An export output that records what it is asked, to see the content type and the moment of creation.
    private sealed class RecordingOutput : IExportOutput
    {
        public List<(string Path, string ContentType)> Created { get; } = [];

        public Stream CreateFile(string relativePath, string contentType)
        {
            Created.Add((relativePath, contentType));
            return new MemoryStream();
        }

        public bool Exists(string relativePath)
        {
            return Created.Any(c => c.Path == relativePath);
        }
    }

    // ------------------------------------------------------------------ registration

    [TestMethod]
    public void Output_IsPartOfThePipeline_AndStartsEmpty()
    {
        var pipeline = new WebExportPipeline();

        WebOutput output = pipeline.Output;

        Assert.IsNotNull(output);
        Assert.AreSame(output, pipeline.Output);
        Assert.AreEqual(0, pipeline.Output.Files.Count);
        Assert.IsFalse(pipeline.Output.Contains("index.html"));
    }

    [TestMethod]
    public async Task Add_FilesOfEveryKind_AreRegisteredInOrderWithTheirMediaTypes()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("page", "<p>{{title}}</p>");
        WebOutput output = pipeline.Output;

        WebOutputFile page = output.AddTemplate("index.html", "page", Obj(("title", S("Hi"))));
        WebOutputFile image = output.AddImage("images/a.png", Bytes(1, 2, 3), "image/png");
        WebOutputFile blobImage = output.AddImage("images/b.jpg", new ResidentSource(Bytes(4, 5)), "image/jpeg");
        WebOutputFile media = output.AddMedia("media/v.mp4", Bytes(6), "video/mp4");
        WebOutputFile blobMedia = output.AddMedia("media/c.vtt", new StreamOnlySource(Bytes(7, 8)), "text/vtt");
        WebOutputFile font = output.AddFont("fonts/f.woff2", Bytes(9, 9), "font/woff2");
        WebOutputFile text = output.AddText("assets/site.css", "a{b:c}", "text/css");

        Assert.AreEqual(7, output.Files.Count);
        Assert.AreEqual(
            "index.html|images/a.png|images/b.jpg|media/v.mp4|media/c.vtt|fonts/f.woff2|assets/site.css",
            string.Join('|', output.Files.Select(static f => f.Path)));
        Assert.AreSame(page, output.Files[0]);
        Assert.AreSame(text, output.Files[6]);
        Assert.AreEqual("text/html", page.MediaType);
        Assert.AreEqual("image/png", image.MediaType);
        Assert.AreEqual("image/jpeg", blobImage.MediaType);
        Assert.AreEqual("video/mp4", media.MediaType);
        Assert.AreEqual("text/vtt", blobMedia.MediaType);
        Assert.AreEqual("font/woff2", font.MediaType);
        Assert.AreEqual("text/css", text.MediaType);
        Assert.IsTrue(output.Contains("images/a.png"));
        Assert.IsTrue(output.Contains("IMAGES/A.PNG"), "Paths are compared without regard to case.");
        Assert.IsFalse(output.Contains("images/missing.png"));

        (string Path, string MediaType, byte[] Bytes)[] saved = await SaveToListAsync(pipeline);

        Assert.AreEqual(7, saved.Length);
        Assert.AreEqual("<p>Hi</p>", Utf8(saved[0].Bytes));
        CollectionAssert.AreEqual(Bytes(1, 2, 3), saved[1].Bytes);
        CollectionAssert.AreEqual(Bytes(4, 5), saved[2].Bytes);
        CollectionAssert.AreEqual(Bytes(6), saved[3].Bytes);
        CollectionAssert.AreEqual(Bytes(7, 8), saved[4].Bytes);
        CollectionAssert.AreEqual(Bytes(9, 9), saved[5].Bytes);
        Assert.AreEqual("a{b:c}", Utf8(saved[6].Bytes));
    }

    [TestMethod]
    public void Files_IsACopy_ThatLaterRegistrationsDoNotChange()
    {
        var pipeline = new WebExportPipeline();
        _ = pipeline.Output.AddText("a.txt", "a", "text/plain");
        IReadOnlyList<WebOutputFile> before = pipeline.Output.Files;

        _ = pipeline.Output.AddText("b.txt", "b", "text/plain");

        Assert.AreEqual(1, before.Count);
        Assert.AreEqual(2, pipeline.Output.Files.Count);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("../a.png")]
    [DataRow("a/../b.png")]
    [DataRow("/a.png")]
    [DataRow("a\\b.png")]
    [DataRow("a//b.png")]
    [DataRow("a/")]
    [DataRow("./a.png")]
    [DataRow("C:/a.png")]
    [DataRow("a:b.png")]
    [DataRow("con.png")]
    [DataRow("images/NUL.txt")]
    [DataRow("LPT1")]
    [DataRow("a.png.")]
    [DataRow("a b ")]
    [DataRow("a?b.png")]
    [DataRow("a\u0000b.png")]
    public void Add_UnsafePath_IsRefusedByEveryKindAndRegistersNothing(string path)
    {
        var pipeline = new WebExportPipeline();
        WebOutput output = pipeline.Output;

        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddTemplate(path, "t", WebValue.Null));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddImage(path, Bytes(1), "image/png"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddImage(path, new ResidentSource(Bytes(1)), "image/png"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddMedia(path, Bytes(1), "video/mp4"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddMedia(path, new ResidentSource(Bytes(1)), "video/mp4"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddFont(path, Bytes(1), "font/woff2"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddFont(path, new StubFace(FontProgramFormat.TrueType)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddText(path, "x", "text/plain"));

        Assert.AreEqual(0, output.Files.Count);
        Assert.IsFalse(output.Contains(path));
    }

    [TestMethod]
    public void Add_PathLongerThanTheLimit_IsRefused()
    {
        var pipeline = new WebExportPipeline();
        string longest = new string('a', ExportPathValidator.MaxPathLength - 4) + ".txt";
        string tooLong = longest + "x";

        _ = pipeline.Output.AddText(longest, "x", "text/plain");
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.AddText(tooLong, "x", "text/plain"));
        Assert.AreEqual(1, pipeline.Output.Files.Count);
    }

    [TestMethod]
    public void Add_NullArguments_AreRefused()
    {
        var pipeline = new WebExportPipeline();
        WebOutput output = pipeline.Output;

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => output.AddTemplate(null!, "t", WebValue.Null));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => output.AddTemplate("a.html", null!, WebValue.Null));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => output.AddTemplate("a.html", "t", null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => output.AddImage(null!, Bytes(1), "image/png"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => output.AddImage("a.png", Bytes(1), null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => output.AddImage("a.png", (IBlobSource)null!, "image/png"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => output.AddMedia("a.mp4", (IBlobSource)null!, "video/mp4"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => output.AddFont("a.woff2", (IFontFaceRef)null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => output.AddText("a.txt", null!, "text/plain"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => output.AddText(null!, "x", "text/plain"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => output.AddText("a.txt", "x", null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => output.Contains(null!));
        Assert.AreEqual(0, output.Files.Count);
    }

    // ------------------------------------------------------------------ duplicate and conflicting paths

    [TestMethod]
    public void Add_DuplicatePath_IsRefusedForEveryKindAndKeepsTheFirstFile()
    {
        var pipeline = new WebExportPipeline();
        WebOutput output = pipeline.Output;
        WebOutputFile first = output.AddText("a/b.txt", "first", "text/plain");

        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddTemplate("a/b.txt", "t", WebValue.Null));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddImage("a/b.txt", Bytes(1), "image/png"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddImage("a/b.txt", new ResidentSource(Bytes(1)), "image/png"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddMedia("a/b.txt", Bytes(1), "audio/mpeg"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddMedia("a/b.txt", new ResidentSource(Bytes(1)), "audio/mpeg"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddFont("a/b.txt", Bytes(1), "font/ttf"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddFont("a/b.txt", new StubFace(FontProgramFormat.Cff)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddText("a/b.txt", "second", "text/plain"));

        Assert.AreEqual(1, output.Files.Count);
        Assert.AreSame(first, output.Files[0]);
    }

    [TestMethod]
    public void Add_PathThatDiffersOnlyInCase_IsADuplicate()
    {
        var pipeline = new WebExportPipeline();
        _ = pipeline.Output.AddImage("images/Logo.PNG", Bytes(1), "image/png");

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.AddImage("images/logo.png", Bytes(2), "image/png"));

        Assert.AreEqual("path", error.ParamName);
        Assert.DoesNotContain("logo", error.Message, "The message names the rule and does not repeat the path.");
    }

    [TestMethod]
    public void Add_FileAndFolderOfTheSameName_ConflictInBothOrders()
    {
        var pipeline = new WebExportPipeline();
        _ = pipeline.Output.AddText("a/b/c.txt", "x", "text/plain");
        _ = pipeline.Output.AddText("d", "x", "text/plain");

        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.AddText("a", "x", "text/plain"), "'a' is the folder of a/b/c.txt");
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.AddText("A/B", "x", "text/plain"), "'A/B' is a folder, compared without regard to case");
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.AddText("d/e.txt", "x", "text/plain"), "'d' is a file");
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.AddText("D/e/f.txt", "x", "text/plain"), "'D' is a file");

        // Other files in the same folders, and a file whose name starts like a folder, are fine.
        _ = pipeline.Output.AddText("a/b/d.txt", "x", "text/plain");
        _ = pipeline.Output.AddText("a/b.txt", "x", "text/plain");
        _ = pipeline.Output.AddText("dd/e.txt", "x", "text/plain");
        Assert.AreEqual(5, pipeline.Output.Files.Count);
    }

    [TestMethod]
    public void Add_RefusedFile_LeavesNoTraceInTheRegistry()
    {
        var pipeline = new WebExportPipeline();
        _ = pipeline.Output.AddText("a.txt", "x", "text/plain");

        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.AddText("a.txt/b.txt", "x", "text/plain"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.AddImage("z/y.png", Bytes(1), "text/plain"));

        // Neither refused path reserved anything: a.txt/b.txt did not make a folder, z/y.png did not make a file.
        _ = pipeline.Output.AddText("z", "x", "text/plain");
        Assert.AreEqual(2, pipeline.Output.Files.Count);
    }

    [TestMethod]
    public void Pipeline_AddFile_UsesTheSameRegistry()
    {
        var pipeline = new WebExportPipeline();
        _ = pipeline.Output.AddText("a.html", "x", "text/html");

        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.AddFile(pipeline.CreateTemplateFile("A.html", "t", WebValue.Null)));
        pipeline.AddFile(pipeline.CreateTemplateFile("b.html", "t", WebValue.Null));
        Assert.AreEqual(2, pipeline.FileCount);
    }

    // ------------------------------------------------------------------ content and media types

    [TestMethod]
    [DataRow("image/png", "image/png")]
    [DataRow("IMAGE/SVG+XML", "image/svg+xml")]
    [DataRow("Image/X-Icon", "image/x-icon")]
    public void AddImage_MediaType_IsWrittenInLowerCase(string given, string expected)
    {
        var pipeline = new WebExportPipeline();

        WebOutputFile file = pipeline.Output.AddImage("i.bin", Bytes(1), given);

        Assert.AreEqual(expected, file.MediaType);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("image")]
    [DataRow("image/")]
    [DataRow("/png")]
    [DataRow("image/png; charset=utf-8")]
    [DataRow("image/png/extra")]
    [DataRow("image/p ng")]
    [DataRow("image/\u00E9")]
    [DataRow("text/plain")]
    [DataRow("video/mp4")]
    [DataRow("font/woff2")]
    public void AddImage_MediaTypeThatIsNotAnImageType_IsRefused(string mediaType)
    {
        var pipeline = new WebExportPipeline();

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.AddImage("i.png", Bytes(1), mediaType));

        Assert.AreEqual("mediaType", error.ParamName);
        Assert.AreEqual(0, pipeline.Output.Files.Count);
    }

    [TestMethod]
    [DataRow("video/mp4", true)]
    [DataRow("audio/ogg", true)]
    [DataRow("text/vtt", true)]
    [DataRow("TEXT/VTT", true)]
    [DataRow("text/plain", false)]
    [DataRow("image/png", false)]
    [DataRow("application/octet-stream", false)]
    public void AddMedia_AcceptsVideoAudioAndCaptionTracksOnly(string mediaType, bool accepted)
    {
        var pipeline = new WebExportPipeline();

        if (accepted)
        {
            Assert.AreEqual(mediaType.ToLowerInvariant(), pipeline.Output.AddMedia("m.bin", Bytes(1), mediaType).MediaType);
        }
        else
        {
            _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.AddMedia("m.bin", Bytes(1), mediaType));
        }
    }

    [TestMethod]
    [DataRow("font/woff2", true)]
    [DataRow("font/ttf", true)]
    [DataRow("application/font-woff", true)]
    [DataRow("application/vnd.ms-fontobject", true)]
    [DataRow("image/png", false)]
    [DataRow("application/octet-stream", false)]
    public void AddFont_AcceptsFontTypesOnly(string mediaType, bool accepted)
    {
        var pipeline = new WebExportPipeline();

        if (accepted)
        {
            Assert.AreEqual(mediaType, pipeline.Output.AddFont("f.bin", Bytes(1), mediaType).MediaType);
        }
        else
        {
            _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.AddFont("f.bin", Bytes(1), mediaType));
        }
    }

    [TestMethod]
    [DataRow("text/css", "text/css")]
    [DataRow("application/json", "application/json")]
    [DataRow("Application/LD+JSON", "application/ld+json")]
    [DataRow("application/x-custom.v2", "application/x-custom.v2")]
    public void AddText_AnyWellFormedMediaType_IsAccepted(string given, string expected)
    {
        var pipeline = new WebExportPipeline();

        Assert.AreEqual(expected, pipeline.Output.AddText("t.txt", "x", given).MediaType);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("text")]
    [DataRow("text/css; charset=utf-8")]
    [DataRow("te xt/css")]
    [DataRow("text/css\n")]
    public void AddText_MalformedMediaType_IsRefused(string mediaType)
    {
        var pipeline = new WebExportPipeline();

        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.AddText("t.txt", "x", mediaType));
        Assert.AreEqual(0, pipeline.Output.Files.Count);
    }

    [TestMethod]
    public void Add_EmptyContent_IsRefusedForImagesMediaAndFonts_ButNotForText()
    {
        var pipeline = new WebExportPipeline();
        WebOutput output = pipeline.Output;

        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddImage("a.png", ReadOnlyMemory<byte>.Empty, "image/png"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddImage("a.png", new ResidentSource([]), "image/png"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddMedia("a.mp4", ReadOnlyMemory<byte>.Empty, "video/mp4"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddMedia("a.mp4", new StreamOnlySource([]), "video/mp4"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => output.AddFont("a.woff2", ReadOnlyMemory<byte>.Empty, "font/woff2"));
        Assert.AreEqual(0, output.Files.Count);

        _ = output.AddText("empty.txt", string.Empty, "text/plain");
        Assert.AreEqual(1, output.Files.Count);
    }

    [TestMethod]
    [DataRow(FontProgramFormat.TrueType, "font/ttf")]
    [DataRow(FontProgramFormat.Cff, "font/otf")]
    [DataRow(FontProgramFormat.Cff2, "font/otf")]
    [DataRow(FontProgramFormat.Woff2, "font/woff2")]
    public async Task AddFont_Face_WritesTheProgramBytesWithTheMediaTypeOfItsContainer(FontProgramFormat format, string mediaType)
    {
        var pipeline = new WebExportPipeline();
        WebOutputFile file = pipeline.Output.AddFont("fonts/f.bin", new StubFace(format));

        Assert.AreEqual(mediaType, file.MediaType);
        using var buffer = new MemoryStream();
        await file.WriteAsync(buffer);
        CollectionAssert.AreEqual(Bytes(0, 1, 0, 0, 7), buffer.ToArray());
    }

    [TestMethod]
    public async Task AddImage_BlobSource_IsReadWhenTheFileIsWrittenAndEachTimeItIsWritten()
    {
        var pipeline = new WebExportPipeline();
        var streamed = new StreamOnlySource(Bytes(1, 2, 3, 4));
        var resident = new ResidentSource(Bytes(5, 6));
        WebOutputFile a = pipeline.Output.AddImage("a.png", streamed, "image/png");
        WebOutputFile b = pipeline.Output.AddImage("b.png", resident, "image/png");

        Assert.AreEqual(0, streamed.Opened, "Nothing is read when the file is registered.");

        using var first = new MemoryStream();
        using var second = new MemoryStream();
        using var third = new MemoryStream();
        await a.WriteAsync(first);
        await a.WriteAsync(second);
        await b.WriteAsync(third);

        CollectionAssert.AreEqual(Bytes(1, 2, 3, 4), first.ToArray());
        CollectionAssert.AreEqual(Bytes(1, 2, 3, 4), second.ToArray());
        CollectionAssert.AreEqual(Bytes(5, 6), third.ToArray());
        Assert.AreEqual(2, streamed.Opened);
        Assert.AreEqual(0, resident.Opened, "A source that holds its bytes in memory is written without opening a stream.");
    }

    [TestMethod]
    public async Task AddText_WritesUtf8WithoutAByteOrderMark_AndKeepsLineEnds()
    {
        var pipeline = new WebExportPipeline();
        WebOutputFile file = pipeline.Output.AddText("t.txt", "a\r\nb\n\u00E9\u20AC\uD83D\uDE00", "text/plain");

        using var buffer = new MemoryStream();
        await file.WriteAsync(buffer);

        CollectionAssert.AreEqual(
            new byte[] { 0x61, 0x0D, 0x0A, 0x62, 0x0A, 0xC3, 0xA9, 0xE2, 0x82, 0xAC, 0xF0, 0x9F, 0x98, 0x80 },
            buffer.ToArray());
    }

    [TestMethod]
    public async Task AddText_SurrogatePairAcrossAChunkBoundary_IsWrittenAsOneCharacter()
    {
        // The text is written in chunks of 8192 UTF-16 units; the pair starts at the last unit of the first chunk.
        string text = new string('x', 8191) + "\uD83D\uDE00" + "end";
        var pipeline = new WebExportPipeline();
        WebOutputFile file = pipeline.Output.AddText("t.txt", text, "text/plain");

        using var buffer = new MemoryStream();
        await file.WriteAsync(buffer);

        byte[] bytes = buffer.ToArray();
        Assert.AreEqual(8191 + 4 + 3, bytes.Length);
        CollectionAssert.AreEqual(Bytes(0xF0, 0x9F, 0x98, 0x80), bytes[8191..8195]);
        Assert.AreEqual("end", Encoding.ASCII.GetString(bytes, 8195, 3));
    }

    [TestMethod]
    public async Task AddText_LoneSurrogate_IsWrittenAsTheReplacementCharacter()
    {
        var pipeline = new WebExportPipeline();
        WebOutputFile file = pipeline.Output.AddText("t.txt", "a\uD83Db", "text/plain");

        using var buffer = new MemoryStream();
        await file.WriteAsync(buffer);

        CollectionAssert.AreEqual(Bytes(0x61, 0xEF, 0xBF, 0xBD, 0x62), buffer.ToArray());
    }

    [TestMethod]
    public void AddText_LongerThanTheOutputLimit_IsRefused()
    {
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Limits = new WebTemplateLimits { MaxOutputBytes = 5 } });

        _ = pipeline.Output.AddText("ok.txt", "abcde", "text/plain");
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.AddText("big.txt", "abcdef", "text/plain"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.AddText("wide.txt", "\u20AC\u20AC", "text/plain"), "Two euro signs are six bytes of UTF-8.");
        Assert.AreEqual(1, pipeline.Output.Files.Count);
    }

    [TestMethod]
    public async Task AddText_CancelledWrite_StopsWithOperationCanceled()
    {
        var pipeline = new WebExportPipeline();
        WebOutputFile file = pipeline.Output.AddText("t.txt", new string('x', 20000), "text/plain");
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        using var buffer = new MemoryStream();

        _ = await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await file.WriteAsync(buffer, cancelled.Token));
    }

    // ------------------------------------------------------------------ resource binding

    [TestMethod]
    public void BindResource_ModelObject_ResolvesThroughTheResourceHelperRelativeToTheRenderedFile()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("page", "<img src=\"{{resource pic}}\">");
        WebValue picture = S("Sunset");
        WebOutputFile image = pipeline.Output.AddImage("images/a b.png", Bytes(1), "image/png");
        pipeline.Output.BindResource(image, picture);
        WebValue model = Obj(("pic", picture));

        Assert.AreEqual("images/a b.png", pipeline.Output.GetResourcePath(picture));
        Assert.AreEqual("<img src=\"images/a%20b.png\">", Render(pipeline, "page", model, "index.html"));
        Assert.AreEqual("<img src=\"../images/a%20b.png\">", Render(pipeline, "page", model, "slides/s1.html"));
        Assert.AreEqual("<img src=\"../../images/a%20b.png\">", Render(pipeline, "page", model, "a/b/c.html"));
        Assert.AreEqual("<img src=\"a%20b.png\">", Render(pipeline, "page", model, "images/x.html"));
    }

    [TestMethod]
    public void BindResource_ObjectThatIsNotBound_HasNoPath()
    {
        var pipeline = new WebExportPipeline();
        WebOutputFile image = pipeline.Output.AddImage("a.png", Bytes(1), "image/png");
        pipeline.Output.BindResource(image, S("bound"));

        Assert.IsNull(pipeline.Output.GetResourcePath(S("bound")), "A text with the same content is another object.");
        Assert.IsNull(pipeline.Output.GetResourcePath(new object()));
        Assert.IsNull(pipeline.Output.GetResourcePath("a.png"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => pipeline.Output.GetResourcePath(null!));
    }

    [TestMethod]
    public void BindResource_ArbitraryReferenceObject_IsFoundByReference()
    {
        var pipeline = new WebExportPipeline();
        WebOutputFile image = pipeline.Output.AddImage("a.png", Bytes(1), "image/png");
        var model = new List<int> { 1 };

        pipeline.Output.BindResource(image, model);

        Assert.AreEqual("a.png", pipeline.Output.GetResourcePath(model));
        Assert.IsNull(pipeline.Output.GetResourcePath(new List<int> { 1 }), "Equal content is not the same object.");
    }

    [TestMethod]
    public void BindResource_SameObjectToSameFileAgain_DoesNothing_ButAnotherFileIsRefused()
    {
        var pipeline = new WebExportPipeline();
        WebOutputFile a = pipeline.Output.AddImage("a.png", Bytes(1), "image/png");
        WebOutputFile b = pipeline.Output.AddImage("b.png", Bytes(1), "image/png");
        WebValue picture = S("p");

        pipeline.Output.BindResource(a, picture);
        pipeline.Output.BindResource(a, picture);

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.BindResource(b, picture));
        Assert.AreEqual("modelObject", error.ParamName);
        Assert.AreEqual("a.png", pipeline.Output.GetResourcePath(picture));

        // Two objects may stand for one file.
        WebValue other = S("q");
        pipeline.Output.BindResource(a, other);
        Assert.AreEqual("a.png", pipeline.Output.GetResourcePath(other));
    }

    [TestMethod]
    public void BindResource_FileOfAnotherOutput_IsRefused()
    {
        var pipeline = new WebExportPipeline();
        var other = new WebExportPipeline();
        WebOutputFile foreign = other.Output.AddImage("a.png", Bytes(1), "image/png");

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.BindResource(foreign, S("p")));

        Assert.AreEqual("file", error.ParamName);
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.BindResource(pipeline.CreateTemplateFile("t.html", "t", WebValue.Null), S("p")), "A file that is made but not registered.");
    }

    [TestMethod]
    public void BindResource_ObjectsWithoutAnIdentityOfTheirOwn_AreRefused()
    {
        var pipeline = new WebExportPipeline();
        WebOutputFile image = pipeline.Output.AddImage("a.png", Bytes(1), "image/png");

        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.BindResource(image, WebValue.Null));
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.BindResource(image, WebValue.True));
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.BindResource(image, WebValue.False));
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.BindResource(image, "a string"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.BindResource(image, 42));
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Output.BindResource(image, WebValue.Resource(image)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => pipeline.Output.BindResource(null!, S("p")));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => pipeline.Output.BindResource(image, null!));
        Assert.IsNull(pipeline.Output.GetResourcePath(WebValue.Null), "Nothing was bound to the shared null.");
    }

    [TestMethod]
    public void ResourceValue_StandsForItsRegisteredFile()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("page", "<img src=\"{{resource slide.image}}\">");
        WebOutputFile image = pipeline.Output.AddImage("slides/slide-1.png", Bytes(1), "image/png");
        var resource = WebValue.Resource(image);
        WebValue model = Obj(("slide", Obj(("image", resource))));

        Assert.AreEqual(WebValueKind.Resource, resource.Kind);
        Assert.IsTrue(resource.TryGetResource(out WebOutputFile? file));
        Assert.AreSame(image, file);
        Assert.IsTrue(resource.IsTruthy);
        Assert.AreEqual("slides/slide-1.png", pipeline.Output.GetResourcePath(resource));
        Assert.AreEqual("<img src=\"slides/slide-1.png\">", Render(pipeline, "page", model, "index.html"));
        Assert.AreEqual("<img src=\"slide-1.png\">", Render(pipeline, "page", model, "slides/index.html"));
        Assert.AreEqual("<img src=\"../slides/slide-1.png\">", Render(pipeline, "page", model, "other/index.html"));
    }

    [TestMethod]
    public void ResourceValue_Factory_AndAccessors()
    {
        var pipeline = new WebExportPipeline();
        WebOutputFile image = pipeline.Output.AddImage("a.png", Bytes(1), "image/png");

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => WebValue.Resource(null!));
        Assert.AreNotSame(WebValue.Resource(image), WebValue.Resource(image));

        Assert.IsFalse(WebValue.Null.TryGetResource(out WebOutputFile? none));
        Assert.IsNull(none);
        Assert.IsFalse(S("a.png").TryGetResource(out none));
        Assert.IsFalse(WebValue.Resource(image).TryGetText(out _));
        Assert.IsFalse(WebValue.Resource(image).TryGetTrustedHtml(out _));
        Assert.AreEqual(0, WebValue.Resource(image).Items.Count);
        Assert.AreEqual(0, WebValue.Resource(image).Members.Count);
    }

    [TestMethod]
    public void ResourceValue_OfAFileThatThisOutputDoesNotHold_HasNoPath()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("page", "<img src=\"{{resource image}}\">");
        var other = new WebExportPipeline();
        var foreign = WebValue.Resource(other.Output.AddImage("a.png", Bytes(1), "image/png"));

        Assert.IsNull(pipeline.Output.GetResourcePath(foreign));
        Assert.AreEqual("<img src=\"\">", Render(pipeline, "page", Obj(("image", foreign)), "index.html"));
    }

    [TestMethod]
    public void ResourceHelper_UnboundValue_IsEmpty_AndFailsWithPs3014InStrictMode()
    {
        var lenient = new WebExportPipeline();
        lenient.Templates.Add("page", "<img src=\"{{resource pic}}\">");
        var strict = new WebExportPipeline(new WebPipelineOptions { Strict = true });
        strict.Templates.Add("page", "<img src=\"{{resource pic}}\">");
        WebValue model = Obj(("pic", S("unbound")));

        Assert.AreEqual("<img src=\"\">", Render(lenient, "page", model, "index.html"));
        WebTemplateException error = Assert.ThrowsExactly<WebTemplateException>(() => Render(strict, "page", model, "index.html"));
        Assert.AreEqual(s_ps3014, error.Code);
    }

    [TestMethod]
    public void CssAndJsonHelpers_WriteTheRelativeUrlOfAResourceValue()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("style", "<style>.a{background:{{css bg}}}</style>");
        pipeline.Templates.Add("data", "<script type=\"application/json\">{{json this}}</script>");
        WebOutputFile image = pipeline.Output.AddImage("images/a b.png", Bytes(1), "image/png");
        var bg = WebValue.Resource(image);
        WebValue model = Obj(("bg", bg), ("none", WebValue.Null));

        Assert.AreEqual("<style>.a{background:url(\"../images/a%20b.png\")}</style>", Render(pipeline, "style", model, "slides/s.html"));
        Assert.AreEqual("<script type=\"application/json\">{\"bg\":\"../images/a%20b.png\",\"none\":null}</script>", Render(pipeline, "data", model, "slides/s.html"));
    }

    [TestMethod]
    public void JsonHelper_ResourceValueOfAFileThatIsNotRegistered_IsNull()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("data", "<script type=\"application/json\">{{json this}}</script>");
        var other = new WebExportPipeline();
        var foreign = WebValue.Resource(other.Output.AddImage("a.png", Bytes(1), "image/png"));

        Assert.AreEqual("<script type=\"application/json\">null</script>", Render(pipeline, "data", foreign, "index.html"));
    }

    [TestMethod]
    public void TextHelper_ResourceValue_HasNoTextForm()
    {
        var lenient = new WebExportPipeline();
        lenient.Templates.Add("page", "<p>{{image}}</p>");
        var strict = new WebExportPipeline(new WebPipelineOptions { Strict = true });
        strict.Templates.Add("page", "<p>{{image}}</p>");
        WebValue model = Obj(("image", WebValue.Resource(lenient.Output.AddImage("a.png", Bytes(1), "image/png"))));
        _ = strict.Output.AddImage("a.png", Bytes(1), "image/png");

        Assert.AreEqual("<p></p>", Render(lenient, "page", model, "index.html"));
        WebTemplateException error = Assert.ThrowsExactly<WebTemplateException>(() => Render(strict, "page", model, "index.html"));
        Assert.AreEqual(s_ps3014, error.Code);
        StringAssert.Contains(error.Message, "output file");
    }

    [TestMethod]
    public void SectionHelpers_TreatAResourceValueAsTruthy_AndNotAnArray()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("page", "{{#if image}}yes{{else}}no{{/if}}|{{#each image}}x{{/each}}|{{#with image}}w{{/with}}");
        WebValue model = Obj(("image", WebValue.Resource(pipeline.Output.AddImage("a.png", Bytes(1), "image/png"))));

        Assert.AreEqual("yes||w", Render(pipeline, "page", model, "index.html"));
    }

    [TestMethod]
    public void Context_Output_IsTheOutputOfThePipeline()
    {
        WebOutput? seen = null;
        WebOutputFile? file = null;
        var engine = new LambdaEngine((context, writer) =>
        {
            seen = context.Output;
            writer.Write(context.Output.GetResourcePath(context.Model));
        });
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Engine = engine });
        pipeline.Templates.Add("page", "-");
        WebValue picture = S("p");
        file = pipeline.Output.AddImage("img/p.png", Bytes(1), "image/png");
        pipeline.Output.BindResource(file, picture);

        using var writer = new StringWriter();
        pipeline.RenderTemplate("page", picture, "index.html", writer, CancellationToken.None);

        Assert.AreSame(pipeline.Output, seen);
        Assert.AreEqual("img/p.png", writer.ToString());
    }

    private sealed class LambdaEngine(Action<WebTemplateContext, TextWriter> render) : IWebTemplateEngine
    {
        public IWebTemplate Compile(string key, string templateText)
        {
            return new LambdaTemplate(render);
        }
    }

    private sealed class LambdaTemplate(Action<WebTemplateContext, TextWriter> render) : IWebTemplate
    {
        public void Render(WebTemplateContext context, TextWriter output)
        {
            render(context, output);
        }
    }

    private static string Render(WebExportPipeline pipeline, string key, WebValue model, string path)
    {
        using var writer = new StringWriter();
        pipeline.RenderTemplate(key, model, path, writer, CancellationToken.None);
        return writer.ToString();
    }

    // ------------------------------------------------------------------ sinks

    [TestMethod]
    public async Task Sink_CustomTemplateSet_RendersTheModelIntoSeveralFilesThroughACustomSink()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("layout", "<html><body>{{> body}}</body></html>");
        pipeline.Templates.Add("body", "<h1>{{title}}</h1>{{#each slides}}<a href=\"{{resource page}}\">{{name}}</a>{{/each}}");
        pipeline.Templates.Add("slide", "<h2>{{name}}</h2><img src=\"{{resource image}}\"><a href=\"../index.html\">back</a>");
        pipeline.Templates.Add("css", "body{margin:0}");
        WebOutputFile s1 = pipeline.Output.AddTemplate("slides/1.html", "slide", Obj(("name", S("One")), ("image", WebValue.Resource(pipeline.Output.AddImage("images/1.png", Bytes(1), "image/png")))));
        WebOutputFile s2 = pipeline.Output.AddTemplate("slides/2.html", "slide", Obj(("name", S("Two")), ("image", WebValue.Resource(pipeline.Output.AddImage("images/2.png", Bytes(2), "image/png")))));
        var slides = WebValue.Array(
        [
            Obj(("name", S("One")), ("page", WebValue.Resource(s1))),
            Obj(("name", S("Two")), ("page", WebValue.Resource(s2))),
        ]);
        _ = pipeline.Output.AddTemplate("index.html", "layout", Obj(("title", S("Deck")), ("slides", slides)));
        _ = pipeline.Output.AddTemplate("assets/site.css", "css", WebValue.Null);
        var calls = new List<string>();
        var sink = new ObservingSink(calls);

        await pipeline.SaveAsync(sink);

        Assert.AreEqual("images/1.png|slides/1.html|images/2.png|slides/2.html|index.html|assets/site.css", string.Join('|', calls));
        Assert.AreEqual("<h2>One</h2><img src=\"../images/1.png\"><a href=\"../index.html\">back</a>", sink.Text["slides/1.html"]);
        Assert.AreEqual("<h2>Two</h2><img src=\"../images/2.png\"><a href=\"../index.html\">back</a>", sink.Text["slides/2.html"]);
        Assert.AreEqual("<html><body><h1>Deck</h1><a href=\"slides/1.html\">One</a><a href=\"slides/2.html\">Two</a></body></html>", sink.Text["index.html"]);
        Assert.AreEqual("body{margin:0}", sink.Text["assets/site.css"]);
    }

    private sealed class ObservingSink(List<string> calls) : IWebOutputSink
    {
        public Dictionary<string, string> Text { get; } = [];

        public async ValueTask SaveAsync(WebOutputFile file, CancellationToken ct)
        {
            calls.Add(file.Path);
            using var buffer = new MemoryStream();
            await file.WriteAsync(buffer, ct);
            Text[file.Path] = Utf8(buffer.ToArray());
        }
    }

    [TestMethod]
    public async Task Sink_ReplacingATemplateByKey_ChangesOnlyThatPartOfTheOutput()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("page", "<main>{{> header}}|{{> footer}}</main>");
        pipeline.Templates.Add("header", "<h1>H</h1>");
        pipeline.Templates.Add("footer", "<p>F</p>");
        _ = pipeline.Output.AddTemplate("index.html", "page", WebValue.Null);
        _ = pipeline.Output.AddText("keep.txt", "same", "text/plain");

        (string Path, string MediaType, byte[] Bytes)[] before = await SaveToListAsync(pipeline);
        pipeline.Templates.Add("footer", "<p>NEW</p>");
        (string Path, string MediaType, byte[] Bytes)[] after = await SaveToListAsync(pipeline);

        Assert.AreEqual("<main><h1>H</h1>|<p>F</p></main>", Utf8(before[0].Bytes));
        Assert.AreEqual("<main><h1>H</h1>|<p>NEW</p></main>", Utf8(after[0].Bytes));
        CollectionAssert.AreEqual(before[1].Bytes, after[1].Bytes);
    }

    [TestMethod]
    public async Task To_MemoryOutput_ReceivesEveryFileOnceWithItsBytes()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("page", "<b>{{x}}</b>");
        _ = pipeline.Output.AddTemplate("p/index.html", "page", Obj(("x", S("<&>"))));
        _ = pipeline.Output.AddImage("p/i.png", Bytes(0x89, 0x50), "image/png");
        _ = pipeline.Output.AddText("empty.txt", string.Empty, "text/plain");
        var memory = new MemoryExportOutput();

        await pipeline.SaveAsync(WebOutputSinks.To(memory));

        Assert.AreEqual("p/index.html|p/i.png|empty.txt", string.Join('|', memory.Files.Keys));
        Assert.AreEqual("<b>&lt;&amp;&gt;</b>", Utf8(memory.Files["p/index.html"]));
        CollectionAssert.AreEqual(Bytes(0x89, 0x50), memory.Files["p/i.png"].ToArray());
        Assert.AreEqual(0, memory.Files["empty.txt"].Length, "A file without content is created empty.");
    }

    [TestMethod]
    public async Task To_Output_GetsThePathAndTheMediaTypeAsTheContentType_AndCreatesTheFileOnTheFirstByte()
    {
        var pipeline = new WebExportPipeline();
        _ = pipeline.Output.AddText("a/b.json", "{}", "application/json");
        _ = pipeline.Output.AddImage("i.svg", Bytes(1), "image/svg+xml");
        var recording = new RecordingOutput();

        await pipeline.SaveAsync(WebOutputSinks.To(recording));

        CollectionAssert.AreEqual(new[] { ("a/b.json", "application/json"), ("i.svg", "image/svg+xml") }, recording.Created);
    }

    [TestMethod]
    public async Task To_FailingTemplate_LeavesNoFileForIt_AndTheFilesBeforeItAreComplete()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("ok", "fine");
        pipeline.Templates.Add("bad", "{{{x}}}");
        _ = pipeline.Output.AddTemplate("a.html", "ok", WebValue.Null);
        _ = pipeline.Output.AddTemplate("b.html", "bad", Obj(("x", S("not trusted html"))));
        _ = pipeline.Output.AddTemplate("c.html", "ok", WebValue.Null);
        var memory = new MemoryExportOutput();

        WebTemplateException error = await Assert.ThrowsExactlyAsync<WebTemplateException>(async () => await pipeline.SaveAsync(WebOutputSinks.To(memory)));

        Assert.AreEqual(s_ps3014, error.Code);
        Assert.AreEqual("a.html", string.Join('|', memory.Files.Keys));
        Assert.IsFalse(memory.Exists("b.html"), "The failing template created no file.");
        Assert.IsFalse(memory.Exists("c.html"));
    }

    [TestMethod]
    public async Task To_FileThatTheOutputAlreadyHolds_FailsWithIoException()
    {
        var pipeline = new WebExportPipeline();
        _ = pipeline.Output.AddText("a.txt", "x", "text/plain");
        var memory = new MemoryExportOutput();
        using (Stream existing = memory.CreateFile("a.txt", "text/plain"))
        {
            existing.WriteByte(1);
        }

        _ = await Assert.ThrowsExactlyAsync<IOException>(async () => await pipeline.SaveAsync(WebOutputSinks.To(memory)));
    }

    [TestMethod]
    public async Task To_ZipOutput_WritesEveryFileAsAnEntry()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("page", "<p>{{t}}</p>");
        _ = pipeline.Output.AddTemplate("index.html", "page", Obj(("t", S("zip"))));
        _ = pipeline.Output.AddImage("images/a.png", Bytes(1, 2, 3), "image/png");
        _ = pipeline.Output.AddMedia("media/m.bin.mp4", new StreamOnlySource(Bytes(4, 5)), "video/mp4");
        using var archive = new MemoryStream();

        using (var zip = new ZipExportOutput(archive, leaveOpen: true))
        {
            await pipeline.SaveAsync(WebOutputSinks.To(zip));
        }

        archive.Position = 0;
        using var reader = new ZipArchive(archive, ZipArchiveMode.Read);
        Assert.AreEqual("images/a.png|index.html|media/m.bin.mp4", string.Join('|', reader.Entries.Select(static e => e.FullName).Order(StringComparer.Ordinal)));
        Assert.AreEqual("<p>zip</p>", Utf8(ReadEntry(reader, "index.html")));
        CollectionAssert.AreEqual(Bytes(1, 2, 3), ReadEntry(reader, "images/a.png"));
        CollectionAssert.AreEqual(Bytes(4, 5), ReadEntry(reader, "media/m.bin.mp4"));
    }

    private static byte[] ReadEntry(ZipArchive archive, string name)
    {
        using Stream stream = archive.GetEntry(name)!.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    [TestMethod]
    public async Task To_DirectoryOutput_WritesTheFilesBelowTheRoot()
    {
        using var temp = new TestTempDirectory();
        string root = temp.GetPath("site");
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("page", "<p>{{t}}</p>");
        _ = pipeline.Output.AddTemplate("index.html", "page", Obj(("t", S("dir"))));
        _ = pipeline.Output.AddImage("images/a.png", Bytes(7, 8), "image/png");

        await pipeline.SaveAsync(WebOutputSinks.To(new DirectoryExportOutput(root)));

        Assert.AreEqual("<p>dir</p>", await File.ReadAllTextAsync(Path.Combine(root, "index.html")));
        CollectionAssert.AreEqual(Bytes(7, 8), await File.ReadAllBytesAsync(Path.Combine(root, "images", "a.png")));
    }

    [TestMethod]
    public async Task To_CancelledSave_StopsBeforeTheNextFile()
    {
        var pipeline = new WebExportPipeline();
        _ = pipeline.Output.AddText("a.txt", "x", "text/plain");
        _ = pipeline.Output.AddText("b.txt", "x", "text/plain");
        var memory = new MemoryExportOutput();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        _ = await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await pipeline.SaveAsync(WebOutputSinks.To(memory), cancelled.Token));

        Assert.AreEqual(0, memory.Files.Count);
    }

    [TestMethod]
    public async Task To_SinkCalledDirectly_ValidatesItsArguments()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => WebOutputSinks.To(null!));
        IWebOutputSink sink = WebOutputSinks.To(new MemoryExportOutput());

        _ = await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await sink.SaveAsync(null!, CancellationToken.None));
    }

    [TestMethod]
    public async Task Save_SavingTwiceWithTwoOutputs_WritesTheSameBytes()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("page", "<p>{{t}}</p>");
        _ = pipeline.Output.AddTemplate("index.html", "page", Obj(("t", S("again"))));
        _ = pipeline.Output.AddImage("a.png", Bytes(1), "image/png");
        var first = new MemoryExportOutput();
        var second = new MemoryExportOutput();

        await pipeline.SaveAsync(WebOutputSinks.To(first));
        await pipeline.SaveAsync(WebOutputSinks.To(second));

        CollectionAssert.AreEqual(first.Files.Keys.ToArray(), second.Files.Keys.ToArray());
        foreach (string path in first.Files.Keys)
        {
            CollectionAssert.AreEqual(first.Files[path].ToArray(), second.Files[path].ToArray(), path);
        }
    }
}
