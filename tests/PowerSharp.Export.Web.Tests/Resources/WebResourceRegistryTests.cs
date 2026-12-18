// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Resources;

/// <summary>
/// Tests of the resource registry (T30.01.04, FR-WEB-003, FR-WEB-013 to FR-WEB-015, FR-WEB-111): sequential ids, the path of every kind, one resource
/// and one file for the same content, URLs from nested pages and from a custom mapping, and the data URI of an embedded resource. Hashes in the
/// expected paths are computed here with <see cref="SHA256"/>, not read from the registry.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-013")]
[Requirement("FR-WEB-014")]
[Requirement("FR-WEB-015")]
[Requirement("FR-WEB-111")]
public sealed class WebResourceRegistryTests
{
    private const string Version = "0.1.0";

    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

    private static readonly byte[] s_jpeg = [0xFF, 0xD8, 0xFF, 4, 5, 6];

    private static readonly byte[] s_video = [9];

    private static string Hash12(ReadOnlySpan<byte> bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes))[..12];
    }

    private static string Hash12(string text)
    {
        return Hash12(Encoding.UTF8.GetBytes(text));
    }

    private static WebResourceRegistry NewRegistry(IExportOutput? output, Func<WebResource, string, string>? url = null)
    {
        return new WebResourceRegistry(output, Version, url);
    }

    // ------------------------------------------------------------------ ids and paths

    [TestMethod]
    public void Register_AssignsSequentialIdsFromOne_InTheOrderOfFirstUse()
    {
        WebResourceRegistry registry = NewRegistry(new MemoryExportOutput());

        WebResource a = registry.Register(WebResourceKind.Picture, "image/png", s_png);
        WebResource b = registry.Register(WebResourceKind.Picture, "image/jpeg", s_jpeg);
        WebResource again = registry.Register(WebResourceKind.Picture, "image/png", s_png);
        WebResource c = registry.Register(WebResourceKind.Video, "video/mp4", s_video);

        Assert.AreEqual(1, a.Id);
        Assert.AreEqual(2, b.Id);
        Assert.AreEqual(1, again.Id);
        Assert.AreEqual(3, c.Id);
        Assert.AreEqual(3, registry.Count);
        Assert.AreEqual("1,2,3", string.Join(",", registry.Resources.Select(static r => r.Id)));
    }

    [TestMethod]
    public void Register_PathsOfEveryKind_FollowTheFixedPatterns()
    {
        WebResourceRegistry registry = NewRegistry(new MemoryExportOutput());
        byte[] font = [0, 1, 0, 0, 7];
        byte[] video = [0, 0, 0, 0x20, 0x66];
        byte[] audio = [0x49, 0x44, 0x33];
        byte[] caption = Encoding.UTF8.GetBytes("WEBVTT\n");

        Assert.AreEqual("slides/slide-3.svg", registry.Register(WebResourceKind.SlideSvg, "image/svg+xml", Encoding.UTF8.GetBytes("<svg/>"), slideNumber: 3).SuggestedPath);
        Assert.AreEqual("slides/slide-12.png", registry.Register(WebResourceKind.SlideImage, "image/png", s_png, slideNumber: 12).SuggestedPath);
        Assert.AreEqual("slides/slide-2.jpg", registry.Register(WebResourceKind.SlideImage, "image/jpeg", s_jpeg, slideNumber: 2).SuggestedPath);
        Assert.AreEqual("images/" + Hash12(new byte[] { 1, 1 }) + ".gif", registry.Register(WebResourceKind.Picture, "image/gif", new byte[] { 1, 1 }).SuggestedPath);
        Assert.AreEqual("images/" + Hash12(new byte[] { 2, 2 }) + ".webp", registry.Register(WebResourceKind.Poster, "image/webp", new byte[] { 2, 2 }).SuggestedPath);
        Assert.AreEqual("fonts/" + Hash12("Segoe UI") + ".woff2", registry.Register(WebResourceKind.Font, "font/woff2", font, "Segoe UI").SuggestedPath);
        Assert.AreEqual("media/" + Hash12(video) + ".mp4", registry.Register(WebResourceKind.Video, "video/mp4", video).SuggestedPath);
        Assert.AreEqual("media/" + Hash12(audio) + ".mp3", registry.Register(WebResourceKind.Audio, "audio/mpeg", audio).SuggestedPath);
        Assert.AreEqual("captions/" + Hash12(caption) + ".vtt", registry.Register(WebResourceKind.CaptionTrack, "text/vtt", caption).SuggestedPath);
        Assert.AreEqual("assets/powersharp-0.1.0.css", registry.Register(WebResourceKind.Stylesheet, "text/css", Encoding.UTF8.GetBytes("a{}")).SuggestedPath);
        Assert.AreEqual("assets/powersharp-0.1.0.js", registry.Register(WebResourceKind.Script, "text/javascript", Encoding.UTF8.GetBytes("1;")).SuggestedPath);
    }

    [TestMethod]
    public void Register_ExtensionsOfTheKnownMediaTypes_AreFixed()
    {
        WebResourceRegistry registry = NewRegistry(null);
        (string Type, string Extension)[] cases =
        [
            ("image/png", "png"), ("image/jpeg", "jpg"), ("image/gif", "gif"), ("image/webp", "webp"), ("image/svg+xml", "svg"),
            ("video/webm", "webm"), ("audio/ogg", "ogg"), ("audio/wav", "wav"), ("application/octet-stream", "bin"),
        ];

        for (int i = 0; i < cases.Length; i++)
        {
            WebResource resource = registry.Register(WebResourceKind.Picture, cases[i].Type, new byte[] { (byte)i, 42 });

            Assert.AreEqual("images/" + Hash12(new byte[] { (byte)i, 42 }) + "." + cases[i].Extension, resource.SuggestedPath, cases[i].Type);
        }
    }

    [TestMethod]
    public void Register_FillsTheRecord_WithContentIdNameAndSource()
    {
        WebResourceRegistry registry = NewRegistry(null);
        var source = ElementRef.Parse("slide:1/shape:4");

        WebResource resource = registry.Register(WebResourceKind.Picture, "image/png", s_png, "Logo", source);

        Assert.AreEqual(WebResourceKind.Picture, resource.Kind);
        Assert.AreEqual("image/png", resource.MediaType);
        Assert.AreEqual("Logo", resource.SemanticName);
        Assert.AreEqual(source, resource.Source);
        Assert.AreEqual(Convert.ToHexStringLower(SHA256.HashData(s_png)), resource.Content?.ToString());
    }

    [TestMethod]
    public void Register_Paths_AreValidExportPaths_AndDeterministicAcrossRegistries()
    {
        WebResource[] first = RegisterSample(NewRegistry(null));
        WebResource[] second = RegisterSample(NewRegistry(null));

        CollectionAssert.AreEqual(first, second);
        foreach (WebResource resource in first)
        {
            ExportPathValidator.Validate(resource.SuggestedPath);
        }
    }

    private static WebResource[] RegisterSample(WebResourceRegistry registry)
    {
        return
        [
            registry.Register(WebResourceKind.SlideSvg, "image/svg+xml", new byte[] { 1 }, slideNumber: 1),
            registry.Register(WebResourceKind.Picture, "image/png", s_png, "A"),
            registry.Register(WebResourceKind.Font, "font/woff", new byte[] { 3 }, "F"),
            registry.Register(WebResourceKind.Script, "text/javascript", new byte[] { 4 }),
        ];
    }

    // ------------------------------------------------------------------ deduplication

    [TestMethod]
    public void Register_SameContentFromTwoSlides_IsOneResourceWrittenOnce()
    {
        var output = new MemoryExportOutput();
        WebResourceRegistry registry = NewRegistry(output);

        WebResource fromSlide1 = registry.Register(WebResourceKind.Picture, "image/png", s_png, "Logo", ElementRef.Parse("slide:1/shape:2"));
        WebResource fromSlide2 = registry.Register(WebResourceKind.Picture, "image/png", s_png.ToArray(), "Logo copy", ElementRef.Parse("slide:2/shape:9"));

        Assert.AreSame(fromSlide1, fromSlide2, "The second use gets the first resource, with its name and source.");
        Assert.AreEqual(1, registry.Count);
        Assert.IsTrue(registry.EnsureWritten(fromSlide1));
        Assert.IsFalse(registry.EnsureWritten(fromSlide2), "The file is written once.");
        Assert.AreEqual(1, output.Files.Count);
        CollectionAssert.AreEqual(s_png, output.Files[fromSlide1.SuggestedPath].ToArray());
    }

    [TestMethod]
    public void Register_PosterAndPicture_ShareAFile_ButVideoAndPictureDoNot()
    {
        WebResourceRegistry registry = NewRegistry(null);
        byte[] bytes = [7, 7, 7];

        WebResource picture = registry.Register(WebResourceKind.Picture, "image/png", bytes);
        WebResource poster = registry.Register(WebResourceKind.Poster, "image/png", bytes);
        WebResource video = registry.Register(WebResourceKind.Video, "video/mp4", bytes);
        WebResource audio = registry.Register(WebResourceKind.Audio, "video/mp4", bytes);
        WebResource otherType = registry.Register(WebResourceKind.Picture, "image/jpeg", bytes);

        Assert.AreSame(picture, poster);
        Assert.AreNotSame(picture, video);
        Assert.AreSame(video, audio, "Video and audio are both under media/.");
        Assert.AreNotSame(picture, otherType, "The same bytes under another media type are another file.");
        Assert.AreEqual(3, registry.Count);
    }

    [TestMethod]
    public void Register_IdenticalSlides_ShareTheFileOfTheFirst()
    {
        WebResourceRegistry registry = NewRegistry(null);
        byte[] svg = Encoding.UTF8.GetBytes("<svg>same</svg>");

        WebResource first = registry.Register(WebResourceKind.SlideSvg, "image/svg+xml", svg, slideNumber: 1);
        WebResource second = registry.Register(WebResourceKind.SlideSvg, "image/svg+xml", svg, slideNumber: 2);

        Assert.AreSame(first, second);
        Assert.AreEqual("slides/slide-1.svg", second.SuggestedPath);
    }

    [TestMethod]
    public void Register_DifferentContentForTheSamePath_GetsASuffix()
    {
        WebResourceRegistry registry = NewRegistry(null);

        WebResource one = registry.Register(WebResourceKind.SlideSvg, "image/svg+xml", new byte[] { 1 }, slideNumber: 1);
        WebResource two = registry.Register(WebResourceKind.SlideSvg, "image/svg+xml", new byte[] { 2 }, slideNumber: 1);
        WebResource three = registry.Register(WebResourceKind.SlideSvg, "image/svg+xml", new byte[] { 3 }, slideNumber: 1);

        Assert.AreEqual("slides/slide-1.svg", one.SuggestedPath);
        Assert.AreEqual("slides/slide-1-2.svg", two.SuggestedPath);
        Assert.AreEqual("slides/slide-1-3.svg", three.SuggestedPath);
    }

    [TestMethod]
    public void Register_TwoFacesOfOneFamily_DoNotShareAPath()
    {
        WebResourceRegistry registry = NewRegistry(null);

        WebResource regular = registry.Register(WebResourceKind.Font, "font/woff2", new byte[] { 1 }, "Calibri");
        WebResource bold = registry.Register(WebResourceKind.Font, "font/woff2", new byte[] { 2 }, "Calibri");

        Assert.AreEqual("fonts/" + Hash12("Calibri") + ".woff2", regular.SuggestedPath);
        Assert.AreEqual("fonts/" + Hash12("Calibri") + "-2.woff2", bold.SuggestedPath);
    }

    [TestMethod]
    public void Register_FontWithoutAName_UsesTheHashOfTheContent()
    {
        WebResourceRegistry registry = NewRegistry(null);
        byte[] bytes = [5, 5];

        Assert.AreEqual("fonts/" + Hash12(bytes) + ".ttf", registry.Register(WebResourceKind.Font, "font/ttf", bytes).SuggestedPath);
    }

    // ------------------------------------------------------------------ writing

    [TestMethod]
    public void EnsureWritten_WritesTheContentThroughTheOutput_InChunksAndOnce()
    {
        var output = new MemoryExportOutput();
        WebResourceRegistry registry = NewRegistry(output);
        byte[] big = new byte[(3 * 64 * 1024) + 17];
        new Random(3).NextBytes(big);
        WebResource resource = registry.Register(WebResourceKind.Video, "video/mp4", big);

        Assert.IsFalse(registry.IsWritten(resource));
        Assert.IsTrue(registry.EnsureWritten(resource));
        Assert.IsTrue(registry.IsWritten(resource));
        Assert.IsFalse(registry.EnsureWritten(resource));
        CollectionAssert.AreEqual(big, output.Files[resource.SuggestedPath].ToArray());
        Assert.AreEqual(1, output.Files.Count);
    }

    [TestMethod]
    public void EnsureWritten_Cancelled_CreatesNothingAndLeavesTheResourceUnwritten()
    {
        var output = new MemoryExportOutput();
        WebResourceRegistry registry = NewRegistry(output);
        WebResource resource = registry.Register(WebResourceKind.Picture, "image/png", s_png);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => registry.EnsureWritten(resource, cancelled.Token));

        Assert.IsFalse(output.Exists(resource.SuggestedPath));
        Assert.IsFalse(registry.IsWritten(resource));
        Assert.IsTrue(registry.EnsureWritten(resource), "A later call without cancellation writes it.");
    }

    [TestMethod]
    public void EnsureWritten_WithoutAnOutput_IsAnInvalidOperation_AndEmbeddingStillWorks()
    {
        WebResourceRegistry registry = NewRegistry(null);
        WebResource resource = registry.Register(WebResourceKind.Picture, "image/png", s_png);

        Assert.IsFalse(registry.CanLink);
        Assert.ThrowsExactly<InvalidOperationException>(() => registry.EnsureWritten(resource));
        Assert.StartsWith("data:image/png;base64,", registry.GetDataUri(resource));
    }

    [TestMethod]
    public void GetDataUri_IsTheMediaTypeAndTheBase64OfTheContent()
    {
        WebResourceRegistry registry = NewRegistry(new MemoryExportOutput());
        WebResource resource = registry.Register(WebResourceKind.Picture, "image/png", new byte[] { 1, 2, 3 });
        WebResource svg = registry.Register(WebResourceKind.SlideSvg, "image/svg+xml", Encoding.UTF8.GetBytes("<svg/>"), slideNumber: 1);

        Assert.IsTrue(registry.CanLink);
        Assert.AreEqual("data:image/png;base64,AQID", registry.GetDataUri(resource));
        Assert.AreEqual("data:image/svg+xml;base64,PHN2Zy8+", registry.GetDataUri(svg));
    }

    // ------------------------------------------------------------------ URLs

    [TestMethod]
    [DataRow("index.html", "images/{0}.png")]
    [DataRow("slides/slide-1.html", "../images/{0}.png")]
    [DataRow("a/b/slide.html", "../../images/{0}.png")]
    public void GetUrl_Default_IsTheRelativePathFromThePage(string page, string expectedPattern)
    {
        WebResourceRegistry registry = NewRegistry(null);
        WebResource resource = registry.Register(WebResourceKind.Picture, "image/png", s_png);

        Assert.AreEqual(string.Format(System.Globalization.CultureInfo.InvariantCulture, expectedPattern, Hash12(s_png)), registry.GetUrl(resource, page));
    }

    [TestMethod]
    [DataRow("index.html", "a/b.png", "a/b.png")]
    [DataRow("a/index.html", "a/b/c.png", "b/c.png")]
    [DataRow("a/b/c.html", "a/b/e.png", "e.png")]
    [DataRow("a/b/c.html", "a/d/e.png", "../d/e.png")]
    [DataRow("a/b/c.html", "d.png", "../../d.png")]
    [DataRow("a/b/c.html", "a/e.png", "../e.png")]
    [DataRow("a/c.html", "ab/e.png", "../ab/e.png")]
    [DataRow("index.html", "my files/\u00FC%x#.png", "my%20files/%C3%BC%25x%23.png")]
    public void RelativeUrl_ClimbsOutOfTheFoldersOfThePage_AndEncodesEverySegment(string from, string to, string expected)
    {
        Assert.AreEqual(expected, WebResourceRegistry.RelativeUrl(from, to));
    }

    [TestMethod]
    public void GetUrl_VersionWithSpecialCharacters_IsEncodedPerSegment()
    {
        var registry = new WebResourceRegistry(null, "1.0 beta+5");
        WebResource css = registry.Register(WebResourceKind.Stylesheet, "text/css", new byte[] { 1 });

        Assert.AreEqual("assets/powersharp-1.0 beta+5.css", css.SuggestedPath);
        Assert.AreEqual("assets/powersharp-1.0%20beta%2B5.css", registry.GetUrl(css, "index.html"));
    }

    [TestMethod]
    public void GetUrl_CustomMapping_ReceivesTheResourceAndThePage_AndItsResultIsUsed()
    {
        var seen = new List<(WebResource Resource, string Page)>();
        WebResourceRegistry registry = NewRegistry(
            null,
            (resource, page) =>
            {
                seen.Add((resource, page));
                return "https://cdn.example/r" + resource.Id + "/" + page;
            });
        WebResource a = registry.Register(WebResourceKind.Picture, "image/png", s_png);
        WebResource b = registry.Register(WebResourceKind.Picture, "image/jpeg", s_jpeg);

        Assert.AreEqual("https://cdn.example/r1/index.html", registry.GetUrl(a, "index.html"));
        Assert.AreEqual("https://cdn.example/r2/slides/s.html", registry.GetUrl(b, "slides/s.html"));
        Assert.AreEqual(2, seen.Count);
        Assert.AreSame(a, seen[0].Resource);
        Assert.AreEqual("slides/s.html", seen[1].Page);
    }

    [TestMethod]
    public void GetUrl_CustomMappingThatReturnsNothing_IsAnInvalidOperation()
    {
        WebResourceRegistry nothing = NewRegistry(null, (_, _) => null!);
        WebResourceRegistry empty = NewRegistry(null, (_, _) => string.Empty);

        Assert.ThrowsExactly<InvalidOperationException>(() => nothing.GetUrl(nothing.Register(WebResourceKind.Picture, "image/png", s_png), "index.html"));
        Assert.ThrowsExactly<InvalidOperationException>(() => empty.GetUrl(empty.Register(WebResourceKind.Picture, "image/png", s_png), "index.html"));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("/index.html")]
    [DataRow("../index.html")]
    [DataRow("a\\b.html")]
    [DataRow("a//b.html")]
    public void GetUrl_PageThatIsNotARelativeExportPath_IsRefused(string page)
    {
        WebResourceRegistry registry = NewRegistry(null);
        WebResource resource = registry.Register(WebResourceKind.Picture, "image/png", s_png);

        Assert.ThrowsExactly<ArgumentException>(() => registry.GetUrl(resource, page));
    }

    // ------------------------------------------------------------------ refusals

    [TestMethod]
    public void Resource_OfAnotherRegistry_IsRefused()
    {
        WebResourceRegistry registry = NewRegistry(new MemoryExportOutput());
        WebResourceRegistry other = NewRegistry(new MemoryExportOutput());
        _ = registry.Register(WebResourceKind.Picture, "image/jpeg", s_jpeg);
        WebResource foreign = other.Register(WebResourceKind.Picture, "image/png", s_png);

        Assert.ThrowsExactly<ArgumentException>(() => registry.GetUrl(foreign, "index.html"));
        Assert.ThrowsExactly<ArgumentException>(() => registry.EnsureWritten(foreign));
        Assert.ThrowsExactly<ArgumentException>(() => registry.GetDataUri(foreign));
        Assert.ThrowsExactly<ArgumentException>(() => registry.IsWritten(foreign with { Id = 99 }));
        Assert.ThrowsExactly<ArgumentNullException>(() => registry.GetDataUri(null!));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("png")]
    [DataRow("IMAGE/PNG")]
    [DataRow("image/png; charset=utf-8")]
    [DataRow("image/")]
    [DataRow("/png")]
    [DataRow("image/p ng")]
    [DataRow("image/png,text/html")]
    [DataRow("image/png\n")]
    public void Register_BadMediaType_IsRefused(string mediaType)
    {
        WebResourceRegistry registry = NewRegistry(null);

        Assert.ThrowsExactly<ArgumentException>(() => registry.Register(WebResourceKind.Picture, mediaType, s_png));
    }

    [TestMethod]
    public void Register_SlideWithoutANumber_AndUndefinedKind_AreRefused()
    {
        WebResourceRegistry registry = NewRegistry(null);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => registry.Register(WebResourceKind.SlideSvg, "image/svg+xml", s_png));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => registry.Register(WebResourceKind.SlideImage, "image/png", s_png, slideNumber: -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => registry.Register((WebResourceKind)99, "image/png", s_png));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("a/b")]
    [DataRow("a\\b")]
    [DataRow("1:2")]
    [DataRow("a*b")]
    public void Constructor_VersionThatCannotBePartOfAFileName_IsRefused(string version)
    {
        Assert.ThrowsExactly<ArgumentException>(() => new WebResourceRegistry(null, version));
    }

    [TestMethod]
    public void Constructor_NullVersion_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new WebResourceRegistry(null, null!));
    }
}
