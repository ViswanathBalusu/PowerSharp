// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>
/// Tests of <see cref="OdfMediaWriter"/> and <see cref="FontFaceWriter"/> (T23.17.03, FR-ODP-384, FR-ODP-385, FR-ODP-390, FR-ODP-391): pictures with
/// their SVG raster fallbacks (generated through a fake rendering service), audio and video, OLE objects with their replacement images and the
/// compound-file wrapper of an OOXML package, the thumbnail, and the font face declarations with embedded fonts. The expected file names use a
/// SHA-256 digest computed here with the framework; the PNG headers and the font signatures are written byte by byte from their specifications.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-384")]
[Requirement("FR-ODP-385")]
[Requirement("FR-ODP-390")]
[Requirement("FR-ODP-391")]
public sealed class OdfMediaWriterTests
{
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";

    private static readonly XNamespace s_draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private static readonly XNamespace s_xlink = "http://www.w3.org/1999/xlink";
    private static readonly XNamespace s_style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace s_svg = "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0";

    private sealed class Bytes : IBlobSource
    {
        private readonly byte[] _bytes;

        public Bytes(params byte[] bytes)
        {
            _bytes = bytes;
        }

        public long Length => _bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(_bytes, writable: false);
        }

        public bool TryGetMemory(out ReadOnlyMemory<byte> memory)
        {
            memory = _bytes;
            return true;
        }
    }

    private sealed class Package
    {
        public List<(string Path, string MediaType, IBlobSource Content)> Files { get; } = [];

        public void Add(string path, string mediaType, IBlobSource content)
        {
            Files.Add((path, mediaType, content));
        }

        public (string Path, string MediaType, IBlobSource Content) Get(string path)
        {
            return Files.Single(f => f.Path == path);
        }

        public string[] Paths => Files.Select(f => f.Path).ToArray();
    }

    private sealed class Session : IDisposable
    {
        public Session(OdpSaveOptions? options = null, OdfRenderingServices? services = null, ResourceLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Files = new Package();
            Options = options ?? new OdpSaveOptions();
            Media = new OdfMediaWriter(Options, Files.Add, services, Scope);
            Fonts = new FontFaceWriter(Options, Files.Add, Scope);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public Package Files { get; }

        public OdpSaveOptions Options { get; }

        public OdfMediaWriter Media { get; }

        public FontFaceWriter Fonts { get; }

        public int Count(string code)
        {
            return Sink.Diagnostics.Count(d => d.Code.Value == code);
        }

        public static XElement Frame(Action<XmlWriter> write)
        {
            var builder = new StringBuilder();
            using (var xml = XmlWriter.Create(builder, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
            {
                xml.WriteStartElement("draw", "frame", s_draw.NamespaceName);
                write(xml);
                xml.WriteEndElement();
            }

            return XElement.Parse(builder.ToString());
        }

        public XElement Decls()
        {
            var builder = new StringBuilder();
            using (var xml = XmlWriter.Create(builder, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
            {
                xml.WriteStartElement("office", "font-face-decls", OfficeNs);
                Fonts.Write(xml);
                xml.WriteEndElement();
            }

            return XElement.Parse(builder.ToString());
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    // ---- Test files ----

    private static byte[] PngBytes(int width, int height)
    {
        byte[] png = new byte[33];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(png, 0);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(8), 13);
        "IHDR"u8.CopyTo(png.AsSpan(12));
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(16), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(20), (uint)height);
        png[24] = 8;
        png[25] = 6;
        return png;
    }

    private static Bytes Png(int width = 4, int height = 4)
    {
        return new Bytes(PngBytes(width, height));
    }

    private static Bytes Svg(string body = "")
    {
        return new Bytes(Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\">" + body + "</svg>"));
    }

    private static string Hash16(IBlobSource source)
    {
        using Stream stream = source.OpenRead();
        return Convert.ToHexStringLower(SHA256.HashData(stream))[..16];
    }

    private static string Link(XElement element)
    {
        Assert.AreEqual("simple", (string?)element.Attribute(s_xlink + "type"));
        return (string)element.Attribute(s_xlink + "href")!;
    }

    // ---- Pictures (FR-ODP-384) ----

    [TestMethod]
    public void AddPicture_WritesTheFileUnderItsHashAndOnlyOnce()
    {
        using var session = new Session();
        Bytes image = Png(7, 9);
        Bytes same = Png(7, 9);

        string path = session.Media.AddPicture(image);
        string again = session.Media.AddPicture(same);

        Assert.AreEqual("Pictures/" + Hash16(image) + ".png", path);
        Assert.AreEqual(path, again);
        Assert.AreEqual(1, session.Files.Files.Count);
        Assert.AreEqual("image/png", session.Files.Get(path).MediaType);
        Assert.AreSame(image, session.Files.Get(path).Content);
    }

    [TestMethod]
    public void AddPicture_NamesTheExtensionAfterTheFormat()
    {
        using var session = new Session();
        string jpeg = session.Media.AddPicture(new Bytes(0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 0x4A, 0x46, 0x49, 0x46, 0));
        string gif = session.Media.AddPicture(new Bytes(Encoding.ASCII.GetBytes("GIF89a\u0001\0\u0001\0")));
        string svg = session.Media.AddPicture(Svg());

        StringAssert.EndsWith(jpeg, ".jpg");
        Assert.AreEqual("image/jpeg", session.Files.Get(jpeg).MediaType);
        StringAssert.EndsWith(gif, ".gif");
        Assert.AreEqual("image/gif", session.Files.Get(gif).MediaType);
        StringAssert.EndsWith(svg, ".svg");
        Assert.AreEqual("image/svg+xml", session.Files.Get(svg).MediaType);
    }

    [TestMethod]
    public void WritePicture_WritesOneImageForARasterPicture()
    {
        using var session = new Session();
        Bytes image = Png();

        XElement frame = Session.Frame(xml => session.Media.WritePicture(xml, new OdfPictureSource(image)));

        XElement draw = frame.Elements().Single();
        Assert.AreEqual(s_draw + "image", draw.Name);
        Assert.AreEqual("Pictures/" + Hash16(image) + ".png", Link(draw));
        Assert.AreEqual("embed", (string?)draw.Attribute(s_xlink + "show"));
        Assert.AreEqual("onLoad", (string?)draw.Attribute(s_xlink + "actuate"));
        Assert.AreEqual(0, session.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void WritePicture_FollowsAnSvgPictureWithTheRasterFallbackOfTheModel()
    {
        using var session = new Session();
        Bytes svg = Svg("<rect/>");
        Bytes fallback = Png(10, 10);

        XElement frame = Session.Frame(xml => session.Media.WritePicture(xml, new OdfPictureSource(svg, fallback)));

        string[] links = frame.Elements(s_draw + "image").Select(Link).ToArray();
        Assert.AreEqual(2, links.Length);
        Assert.AreEqual("Pictures/" + Hash16(svg) + ".svg", links[0]);
        Assert.AreEqual("Pictures/" + Hash16(fallback) + ".png", links[1]);
        Assert.AreEqual(0, session.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void WritePicture_RendersTheRasterFallbackOfAnSvgPictureThroughTheService()
    {
        int calls = 0;
        Bytes rendered = Png(32, 32);
        var services = new OdfRenderingServices
        {
            RasterizeSvg = source =>
            {
                calls++;
                return source.Length > 0 ? rendered : null;
            },
        };
        using var session = new Session(services: services);
        Bytes svg = Svg("<circle/>");

        XElement frame = Session.Frame(xml => session.Media.WritePicture(xml, new OdfPictureSource(svg)));

        Assert.AreEqual(1, calls);
        Assert.AreEqual(2, frame.Elements(s_draw + "image").Count());
        Assert.AreEqual("Pictures/" + Hash16(rendered) + ".png", Link(frame.Elements(s_draw + "image").ElementAt(1)));
        Assert.IsTrue(session.Files.Paths.Contains("Pictures/" + Hash16(rendered) + ".png"));
    }

    [TestMethod]
    public void WritePicture_WritesNoFallbackWhenTheOptionIsOff()
    {
        int calls = 0;
        var services = new OdfRenderingServices { RasterizeSvg = _ => { calls++; return Png(); } };
        using var session = new Session(new OdpSaveOptions { WriteSvgRasterFallback = false }, services);

        XElement frame = Session.Frame(xml => session.Media.WritePicture(xml, new OdfPictureSource(Svg(), Png())));

        Assert.AreEqual(0, calls);
        Assert.AreEqual(1, frame.Elements(s_draw + "image").Count());
        Assert.AreEqual(1, session.Files.Files.Count);
        Assert.AreEqual(0, session.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void WritePicture_ReportsAnSvgPictureThatHasNoFallback()
    {
        using var session = new Session();

        XElement frame = Session.Frame(xml => session.Media.WritePicture(xml, new OdfPictureSource(Svg())));

        Assert.AreEqual(1, frame.Elements(s_draw + "image").Count());
        Assert.AreEqual(1, session.Count("PS2325"));

        var failing = new OdfRenderingServices { RasterizeSvg = _ => null };
        using var other = new Session(services: failing);
        XElement second = Session.Frame(xml => other.Media.WritePicture(xml, new OdfPictureSource(Svg("<a/>"))));
        Assert.AreEqual(1, second.Elements(s_draw + "image").Count());
        Assert.AreEqual(1, other.Count("PS2325"));
    }

    // ---- Media (FR-ODP-384, FR-ODP-408) ----

    [TestMethod]
    public void WriteMedia_WritesAPluginWithItsParametersAndThePoster()
    {
        using var session = new Session();
        var content = new Bytes(1, 2, 3, 4);
        Bytes poster = Png(2, 2);

        XElement frame = Session.Frame(xml => session.Media.WriteMedia(
            xml,
            new OdfMediaSource(content, ".MP4", poster, Loop: true, Mute: false, VolumeDecibel: -6.5)));

        XElement plugin = frame.Element(s_draw + "plugin")!;
        string path = "Media/" + Hash16(content) + ".mp4";
        Assert.AreEqual(path, Link(plugin));
        Assert.AreEqual("application/vnd.sun.star.media", (string?)plugin.Attribute(s_draw + "mime-type"));
        var parameters = plugin.Elements(s_draw + "param").ToDictionary(p => (string)p.Attribute(s_draw + "name")!, p => (string)p.Attribute(s_draw + "value")!);
        Assert.AreEqual("true", parameters["Loop"]);
        Assert.AreEqual("false", parameters["Mute"]);
        Assert.AreEqual("-6.5", parameters["VolumeDB"]);
        Assert.AreEqual("Pictures/" + Hash16(poster) + ".png", Link(frame.Element(s_draw + "image")!));
        Assert.AreEqual("video/mp4", session.Files.Get(path).MediaType);
        Assert.AreEqual(0, session.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void WriteMedia_ReportsTheOptionsThatOdfCannotHoldOnce()
    {
        using var session = new Session();

        _ = Session.Frame(xml => session.Media.WriteMedia(xml, new OdfMediaSource(new Bytes(1), "mp3", HasBookmarks: true, HasTrim: true)));
        _ = Session.Frame(xml => session.Media.WriteMedia(xml, new OdfMediaSource(new Bytes(2), "mp3", HasFade: true)));

        Assert.AreEqual(1, session.Count("PS2350"));
        Assert.AreEqual("audio/mpeg", session.Files.Files[0].MediaType);
    }

    [TestMethod]
    public void AddSound_WritesAWavUnderItsHash()
    {
        using var session = new Session();
        var sound = HyperlinkSound.FromWav("ding", new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 2 });

        string path = session.Media.AddSound(sound);

        Assert.AreEqual("Media/" + Hash16(new Bytes(0x52, 0x49, 0x46, 0x46, 1, 2)) + ".wav", path);
        Assert.AreEqual("audio/wav", session.Files.Get(path).MediaType);
        Assert.AreEqual(path, session.Media.AddSound(sound));
        Assert.AreEqual(1, session.Files.Files.Count);
    }

    // ---- OLE (FR-ODP-385) ----

    [TestMethod]
    public void WriteOle_WritesTheObjectAndItsReplacementImage()
    {
        using var session = new Session();
        var compound = new Bytes(0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 9);
        Bytes replacement = Png(20, 10);

        XElement frame = Session.Frame(xml => session.Media.WriteOle(xml, new OdfOleSource(compound, Replacement: replacement)));
        XElement second = Session.Frame(xml => session.Media.WriteOle(xml, new OdfOleSource(compound, Replacement: replacement)));

        Assert.AreEqual("./Object 1", Link(frame.Element(s_draw + "object-ole")!));
        Assert.AreEqual("./ObjectReplacements/Object 1", Link(frame.Element(s_draw + "image")!));
        Assert.AreEqual("./Object 2", Link(second.Element(s_draw + "object-ole")!));
        Assert.AreEqual(2, session.Media.ObjectCount);
        (string Path, string MediaType, IBlobSource Content) file = session.Files.Get("Object 1");
        Assert.AreEqual("application/vnd.sun.star.oleobject", file.MediaType);
        Assert.AreSame(compound, file.Content);
        Assert.AreEqual("image/png", session.Files.Get("ObjectReplacements/Object 1").MediaType);
        Assert.AreEqual(0, session.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void WriteOle_RendersTheReplacementThroughTheService()
    {
        OdfOleSource? seen = null;
        Bytes rendered = Png(5, 5);
        var services = new OdfRenderingServices { RenderOleReplacement = source => { seen = source; return rendered; } };
        using var session = new Session(services: services);
        var source = new OdfOleSource(new Bytes(1, 2, 3), ProgId: "Excel.Sheet.12");

        XElement frame = Session.Frame(xml => session.Media.WriteOle(xml, source));

        Assert.AreSame(source, seen);
        Assert.AreEqual("./ObjectReplacements/Object 1", Link(frame.Element(s_draw + "image")!));
        Assert.AreSame(rendered, session.Files.Get("ObjectReplacements/Object 1").Content);
    }

    [TestMethod]
    public void WriteOle_ReportsAMissingReplacementAndSkipsItWhenTheOptionIsOff()
    {
        using var session = new Session();
        XElement frame = Session.Frame(xml => session.Media.WriteOle(xml, new OdfOleSource(new Bytes(1))));
        Assert.IsNull(frame.Element(s_draw + "image"));
        Assert.IsNotNull(frame.Element(s_draw + "object-ole"));
        Assert.AreEqual(1, session.Count("PS2325"));

        int calls = 0;
        var services = new OdfRenderingServices { RenderOleReplacement = _ => { calls++; return Png(); } };
        using var off = new Session(new OdpSaveOptions { WriteObjectReplacements = false }, services);
        XElement without = Session.Frame(xml => off.Media.WriteOle(xml, new OdfOleSource(new Bytes(1), Replacement: Png())));
        Assert.AreEqual(0, calls);
        Assert.IsNull(without.Element(s_draw + "image"));
        Assert.AreEqual(1, off.Files.Files.Count);
        Assert.AreEqual(0, off.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void WriteOle_WrapsAnOoxmlPackageInACompoundFile()
    {
        using var session = new Session();
        byte[] package = [0x50, 0x4B, 3, 4, 10, 20, 30, 40, 50];
        var classId = new Guid("00020906-0000-0000-C000-000000000046");
        var source = new OdfOleSource(new Bytes(package), OdfOleContent.OoxmlPackage, Png(), "Word.Document.12", "Microsoft Word Document", classId);

        _ = Session.Frame(xml => session.Media.WriteOle(xml, source));

        (string Path, string MediaType, IBlobSource Content) file = session.Files.Get("Object 1");
        Assert.AreEqual("application/vnd.sun.star.oleobject", file.MediaType);
        using var stream = new MemoryStream();
        using (Stream read = file.Content.OpenRead())
        {
            read.CopyTo(stream);
        }

        stream.Position = 0;
        using var compound = CompoundFile.Open(stream, session.Scope);
        Assert.AreEqual(classId, compound.Root.ClassId);
        CollectionAssert.AreEqual(package, ReadAll(compound.Root.GetStream("Package")!));
        byte[] compObj = ReadAll(compound.Root.GetStream("\u0001CompObj")!);
        byte[] expected = ExpectedCompObj(classId, "Microsoft Word Document", "Word.Document.12");
        CollectionAssert.AreEqual(expected, compObj);
    }

    private static byte[] ReadAll(CfbStreamEntry entry)
    {
        using Stream stream = entry.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // The CompObj stream of MS-OLEDS 2.3.7, written out field by field.
    private static byte[] ExpectedCompObj(Guid classId, string userType, string progId)
    {
        var bytes = new List<byte>();
        bytes.AddRange([0x01, 0x00, 0xFE, 0xFF]);
        bytes.AddRange([0x03, 0x0A, 0x00, 0x00]);
        bytes.AddRange([0xFF, 0xFF, 0xFF, 0xFF]);
        bytes.AddRange(classId.ToByteArray());
        void Ansi(string text)
        {
            bytes.AddRange(BitConverter.GetBytes(text.Length + 1));
            bytes.AddRange(Encoding.ASCII.GetBytes(text));
            bytes.Add(0);
        }

        void Unicode(string text)
        {
            bytes.AddRange(BitConverter.GetBytes(text.Length + 1));
            bytes.AddRange(Encoding.Unicode.GetBytes(text));
            bytes.AddRange([0, 0]);
        }

        Ansi(userType);
        bytes.AddRange([0, 0, 0, 0]);
        Ansi(progId);
        bytes.AddRange([0xF4, 0x39, 0xB2, 0x71]);
        Unicode(userType);
        bytes.AddRange([0, 0, 0, 0]);
        Unicode(progId);
        return bytes.ToArray();
    }

    [TestMethod]
    public void WriteOle_RejectsAnOoxmlPackageLargerThanTheStreamLimit()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxCfbStreamBytes = 8 };
        using var session = new Session(limits: limits);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Session.Frame(xml => session.Media.WriteOle(xml, new OdfOleSource(new Bytes(new byte[9]), OdfOleContent.OoxmlPackage, Png(), "P", "U"))));

        Assert.AreEqual(8, exception.ConfiguredValue);
        Assert.AreEqual(9, exception.ObservedValue);
    }

    // ---- Thumbnail (FR-ODP-391) ----

    [TestMethod]
    public void AddThumbnail_WritesAPngOfAtMost256PixelsOnTheLongEdge()
    {
        int asked = 0;
        Bytes thumbnail = Png(256, 144);
        var services = new OdfRenderingServices { RenderThumbnail = edge => { asked = edge; return thumbnail; } };
        using var session = new Session(services: services);

        bool added = session.Media.AddThumbnail();

        Assert.IsTrue(added);
        Assert.AreEqual(256, asked);
        (string Path, string MediaType, IBlobSource Content) file = session.Files.Get("Thumbnails/thumbnail.png");
        Assert.AreEqual("image/png", file.MediaType);
        Assert.AreSame(thumbnail, file.Content);
        Assert.IsFalse(session.Media.AddThumbnail());
        Assert.AreEqual(1, session.Files.Files.Count);
    }

    [TestMethod]
    public void AddThumbnail_DropsAnImageThatIsNotAPngOfTheRightSize()
    {
        foreach (IBlobSource image in new IBlobSource[] { Png(257, 10), Png(10, 300), new Bytes(0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0), Png(0, 5), new Bytes(0x89, 0x50, 0x4E, 0x47) })
        {
            var services = new OdfRenderingServices { RenderThumbnail = _ => image };
            using var session = new Session(services: services);

            Assert.IsFalse(session.Media.AddThumbnail());
            Assert.AreEqual(0, session.Files.Files.Count);
            Assert.AreEqual(1, session.Count("PS2325"));
        }
    }

    [TestMethod]
    public void AddThumbnail_DoesNothingWithoutTheOptionOrTheService()
    {
        int calls = 0;
        var services = new OdfRenderingServices { RenderThumbnail = _ => { calls++; return Png(); } };
        using var off = new Session(new OdpSaveOptions { WriteThumbnail = false }, services);
        Assert.IsFalse(off.Media.AddThumbnail());
        Assert.AreEqual(0, calls);

        using var none = new Session();
        Assert.IsFalse(none.Media.AddThumbnail());
        Assert.AreEqual(0, none.Files.Files.Count);
        Assert.AreEqual(0, none.Sink.Diagnostics.Count);

        var empty = new OdfRenderingServices { RenderThumbnail = _ => null };
        using var nothing = new Session(services: empty);
        Assert.IsFalse(nothing.Media.AddThumbnail());
    }

    [TestMethod]
    public void TryReadPngSize_ReadsTheHeaderChunkOnly()
    {
        Assert.IsTrue(OdfMediaWriter.TryReadPngSize(PngBytes(300, 200), out int width, out int height));
        Assert.AreEqual(300, width);
        Assert.AreEqual(200, height);

        byte[] notHeader = PngBytes(1, 1);
        notHeader[12] = (byte)'X';
        Assert.IsFalse(OdfMediaWriter.TryReadPngSize(notHeader, out _, out _));
        Assert.IsFalse(OdfMediaWriter.TryReadPngSize(PngBytes(1, 1).AsSpan(0, 23), out _, out _));
        Assert.IsFalse(OdfMediaWriter.TryReadPngSize(PngBytes(0, 1), out _, out _));
        byte[] huge = PngBytes(1, 1);
        BinaryPrimitives.WriteUInt32BigEndian(huge.AsSpan(16), 0x80000000);
        Assert.IsFalse(OdfMediaWriter.TryReadPngSize(huge, out _, out _));
    }

    [TestMethod]
    public void OdfMediaWriter_RejectsMissingArguments()
    {
        using var session = new Session();
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfMediaWriter(null!, session.Files.Add, null, session.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfMediaWriter(session.Options, null!, null, session.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfMediaWriter(session.Options, session.Files.Add, null, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => session.Media.AddPicture(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => session.Media.AddSound(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => session.Media.WritePicture(null!, new OdfPictureSource(Png())));
        Assert.ThrowsExactly<ArgumentNullException>(() => Session.Frame(xml => session.Media.WriteMedia(xml, null!)));
        Assert.ThrowsExactly<ArgumentNullException>(() => Session.Frame(xml => session.Media.WriteOle(xml, null!)));
    }

    // ---- Font faces (FR-ODP-390) ----

    private static Bytes FontFile(string signature, int length = 64)
    {
        byte[] bytes = new byte[length];
        Encoding.Latin1.GetBytes(signature).CopyTo(bytes, 0);
        return new Bytes(bytes);
    }

    private static readonly byte[] s_trueTypeSignature = [0x00, 0x01, 0x00, 0x00];

    private static Bytes TrueType(int length = 64)
    {
        byte[] bytes = new byte[length];
        s_trueTypeSignature.CopyTo(bytes, 0);
        bytes[length - 1] = 7;
        return new Bytes(bytes);
    }

    [TestMethod]
    public void FontFaceWriter_DeclaresTheFacesInOrdinalOrderWithTheirHints()
    {
        using var session = new Session();
        session.Fonts.Add(new OdfFontSource("Verdana", PitchFamily: 0x22, Panose: "020B0604030504040204"));
        session.Fonts.Add(new OdfFontSource("Courier New", PitchFamily: 0x31));
        session.Fonts.Add(new OdfFontSource("Wingdings", PitchFamily: 0x42, Charset: 2));
        session.Fonts.Add("Plain");
        session.Fonts.Add("Plain");
        session.Fonts.AddRange(["Arial", "Verdana"]);

        XElement decls = session.Decls();

        string[] names = decls.Elements(s_style + "font-face").Select(e => (string)e.Attribute(s_style + "name")!).ToArray();
        Assert.AreEqual("Arial,Courier New,Plain,Verdana,Wingdings", string.Join(",", names));
        Assert.AreEqual(5, session.Fonts.Count);
        Assert.AreEqual("Arial,Courier New,Plain,Verdana,Wingdings", string.Join(",", session.Fonts.Names));

        XElement Face(string name)
        {
            return decls.Elements(s_style + "font-face").Single(e => (string?)e.Attribute(s_style + "name") == name);
        }

        XElement verdana = Face("Verdana");
        Assert.AreEqual("Verdana", (string?)verdana.Attribute(s_svg + "font-family"));
        Assert.AreEqual("swiss", (string?)verdana.Attribute(s_style + "font-family-generic"));
        Assert.AreEqual("variable", (string?)verdana.Attribute(s_style + "font-pitch"));
        Assert.AreEqual("2 11 6 4 3 5 4 4 2 4", (string?)verdana.Attribute(s_svg + "panose-1"));
        Assert.IsNull(verdana.Attribute(s_style + "font-charset"));
        XElement courier = Face("Courier New");
        Assert.AreEqual("'Courier New'", (string?)courier.Attribute(s_svg + "font-family"));
        Assert.AreEqual("modern", (string?)courier.Attribute(s_style + "font-family-generic"));
        Assert.AreEqual("fixed", (string?)courier.Attribute(s_style + "font-pitch"));
        XElement wingdings = Face("Wingdings");
        Assert.AreEqual("script", (string?)wingdings.Attribute(s_style + "font-family-generic"));
        Assert.AreEqual("x-symbol", (string?)wingdings.Attribute(s_style + "font-charset"));
        XElement plain = Face("Plain");
        Assert.AreEqual("system", (string?)plain.Attribute(s_style + "font-family-generic"));
        Assert.AreEqual("variable", (string?)plain.Attribute(s_style + "font-pitch"));
        Assert.IsNull(plain.Attribute(s_svg + "panose-1"));
        Assert.AreEqual(0, session.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void FontFaceWriter_MapsEveryFamilyNibble()
    {
        (byte Hint, string Generic)[] cases = [(0x10, "roman"), (0x20, "swiss"), (0x30, "modern"), (0x40, "script"), (0x50, "decorative"), (0x00, "system"), (0x60, "system")];
        using var session = new Session();
        for (int i = 0; i < cases.Length; i++)
        {
            session.Fonts.Add(new OdfFontSource("F" + i.ToString(CultureInfo.InvariantCulture), PitchFamily: cases[i].Hint));
        }

        XElement decls = session.Decls();

        for (int i = 0; i < cases.Length; i++)
        {
            string name = "F" + i.ToString(CultureInfo.InvariantCulture);
            XElement face = decls.Elements(s_style + "font-face").Single(e => (string?)e.Attribute(s_style + "name") == name);
            Assert.AreEqual(cases[i].Generic, (string?)face.Attribute(s_style + "font-family-generic"), name);
        }
    }

    [TestMethod]
    public void FontFaceWriter_QuotesNamesThatAreNotPlainIdentifiers()
    {
        using var session = new Session();
        session.Fonts.Add("Bob's Font");
        session.Fonts.Add("Calibri Light");
        session.Fonts.Add("Segoe-UI_2");
        session.Fonts.Add("3Dfont");
        session.Fonts.Add("\u5B8B\u4F53");

        XElement decls = session.Decls();

        string Family(string name)
        {
            return (string)decls.Elements(s_style + "font-face").Single(e => (string?)e.Attribute(s_style + "name") == name).Attribute(s_svg + "font-family")!;
        }

        Assert.AreEqual("\"Bob's Font\"", Family("Bob's Font"));
        Assert.AreEqual("'Calibri Light'", Family("Calibri Light"));
        Assert.AreEqual("Segoe-UI_2", Family("Segoe-UI_2"));
        Assert.AreEqual("'3Dfont'", Family("3Dfont"));
        Assert.AreEqual("'\u5B8B\u4F53'", Family("\u5B8B\u4F53"));
    }

    [TestMethod]
    public void FontFaceWriter_FirstDescriptionOfAFaceWinsAndALaterOneFillsTheGaps()
    {
        using var session = new Session();
        session.Fonts.Add(new OdfFontSource("Mixed", PitchFamily: 0x12));
        session.Fonts.Add(new OdfFontSource("Mixed", PitchFamily: 0x31, Panose: "020B0604030504040204", Charset: 2));
        session.Fonts.Add(new OdfFontSource(string.Empty));

        XElement face = session.Decls().Elements(s_style + "font-face").Single();

        Assert.AreEqual("roman", (string?)face.Attribute(s_style + "font-family-generic"));
        Assert.AreEqual("variable", (string?)face.Attribute(s_style + "font-pitch"));
        Assert.AreEqual("2 11 6 4 3 5 4 4 2 4", (string?)face.Attribute(s_svg + "panose-1"));
        Assert.AreEqual("x-symbol", (string?)face.Attribute(s_style + "font-charset"));
    }

    [TestMethod]
    public void FontFaceWriter_IgnoresAMalformedPanose()
    {
        using var session = new Session();
        session.Fonts.Add(new OdfFontSource("Short", Panose: "0204"));
        session.Fonts.Add(new OdfFontSource("Bad", Panose: "ZZ0B0604030504040204"));

        XElement decls = session.Decls();

        Assert.IsTrue(decls.Elements(s_style + "font-face").All(e => e.Attribute(s_svg + "panose-1") is null));
    }

    [TestMethod]
    public void FontFaceWriter_EmbedsAPermittedFontUnderFonts()
    {
        using var session = new Session(new OdpSaveOptions { EmbedFonts = true });
        Bytes font = TrueType();
        session.Fonts.Add(new OdfFontSource("Embedded", EmbeddedData: font, EmbeddingPermitted: true));

        XElement face = session.Decls().Elements(s_style + "font-face").Single();

        string path = "Fonts/" + Hash16(font) + ".ttf";
        XElement uri = face.Element(s_svg + "font-face-src")!.Element(s_svg + "font-face-uri")!;
        Assert.AreEqual(path, (string?)uri.Attribute(s_xlink + "href"));
        Assert.AreEqual("simple", (string?)uri.Attribute(s_xlink + "type"));
        Assert.AreEqual("onRequest", (string?)uri.Attribute(s_xlink + "actuate"));
        Assert.AreEqual("truetype", (string?)uri.Element(s_svg + "font-face-format")!.Attribute(s_svg + "string"));
        Assert.AreEqual("font/ttf", session.Files.Get(path).MediaType);
        Assert.AreEqual(0, session.Sink.Diagnostics.Count);

        session.Fonts.Add(new OdfFontSource("Again", EmbeddedData: TrueType(), EmbeddingPermitted: true));
        Assert.AreEqual(1, session.Files.Files.Count);
    }

    [TestMethod]
    public void FontFaceWriter_WritesEachFormatWithItsOdfName()
    {
        using var session = new Session(new OdpSaveOptions { EmbedFonts = true });
        session.Fonts.Add(new OdfFontSource("A", EmbeddedData: FontFile("OTTO"), EmbeddingPermitted: true));
        session.Fonts.Add(new OdfFontSource("B", EmbeddedData: FontFile("wOFF"), EmbeddingPermitted: true));
        session.Fonts.Add(new OdfFontSource("C", EmbeddedData: FontFile("wOF2"), EmbeddingPermitted: true));

        XElement decls = session.Decls();

        string Format(string name)
        {
            return (string)decls.Elements(s_style + "font-face").Single(e => (string?)e.Attribute(s_style + "name") == name)
                .Element(s_svg + "font-face-src")!.Element(s_svg + "font-face-uri")!.Element(s_svg + "font-face-format")!.Attribute(s_svg + "string")!;
        }

        Assert.AreEqual("opentype", Format("A"));
        Assert.AreEqual("woff", Format("B"));
        Assert.AreEqual("woff2", Format("C"));
        string[] types = session.Files.Files.Select(f => f.MediaType).Order(StringComparer.Ordinal).ToArray();
        Assert.AreEqual("font/otf,font/woff,font/woff2", string.Join(",", types));
        Assert.AreEqual(0, session.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void FontFaceWriter_DropsAnEmbeddedFontThatIsNotAllowedOrNotWanted()
    {
        // The option is off.
        using var off = new Session();
        off.Fonts.Add(new OdfFontSource("Off", EmbeddedData: TrueType(), EmbeddingPermitted: true));
        Assert.IsNull(off.Decls().Descendants(s_svg + "font-face-src").FirstOrDefault());
        Assert.AreEqual(0, off.Files.Files.Count);
        Assert.AreEqual(1, off.Count("PS2362"));

        // The license of the font does not permit it.
        using var forbidden = new Session(new OdpSaveOptions { EmbedFonts = true });
        forbidden.Fonts.Add(new OdfFontSource("Locked", EmbeddedData: TrueType(), EmbeddingPermitted: false));
        Assert.AreEqual(0, forbidden.Files.Files.Count);
        Assert.AreEqual(1, forbidden.Count("PS2362"));

        // The file is larger than the limit.
        using var large = new Session(new OdpSaveOptions { EmbedFonts = true }, limits: ResourceLimits.Server with { MaxFontBytes = 32 });
        large.Fonts.Add(new OdfFontSource("Large", EmbeddedData: TrueType(33), EmbeddingPermitted: true));
        Assert.AreEqual(0, large.Files.Files.Count);
        Assert.AreEqual(1, large.Count("PS2362"));
        large.Fonts.Add(new OdfFontSource("Fits", EmbeddedData: TrueType(32), EmbeddingPermitted: true));
        Assert.AreEqual(1, large.Files.Files.Count);

        // The file is not a font ODF names a format for.
        using var unknown = new Session(new OdpSaveOptions { EmbedFonts = true });
        unknown.Fonts.Add(new OdfFontSource("Junk", EmbeddedData: new Bytes(1, 2, 3, 4, 5, 6, 7, 8), EmbeddingPermitted: true));
        unknown.Fonts.Add(new OdfFontSource("Empty", EmbeddedData: new Bytes(), EmbeddingPermitted: true));
        Assert.AreEqual(0, unknown.Files.Files.Count);
        Assert.AreEqual(2, unknown.Count("PS2362"));
        Assert.AreEqual(2, unknown.Fonts.Count);
    }

    [TestMethod]
    public void FontFaceWriter_WritesTheSameDeclarationsForEveryPart()
    {
        using var session = new Session();
        session.Fonts.AddRange(["B", "A"]);

        string first = session.Decls().ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
        string second = session.Decls().ToString(System.Xml.Linq.SaveOptions.DisableFormatting);

        Assert.AreEqual(first, second);
    }

    [TestMethod]
    public void FontFaceWriter_RejectsMissingArguments()
    {
        using var session = new Session();
        Assert.ThrowsExactly<ArgumentNullException>(() => new FontFaceWriter(null!, session.Files.Add, session.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new FontFaceWriter(session.Options, null!, session.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new FontFaceWriter(session.Options, session.Files.Add, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => session.Fonts.Add((string)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => session.Fonts.Add((OdfFontSource)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => session.Fonts.AddRange(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => session.Fonts.Write(null!));
    }
}
