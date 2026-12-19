// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
// The deck of tools/corpus-decks/GenerateCameraPresetDeck.cs (T10.04.04). This file is compiled into the file-based app with #:include and into
// tests/PowerSharp.Tests, which regenerates the deck in process and checks it against the manifest.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using PowerSharp.Testing.Builders;

namespace PowerSharp.CorpusDecks;

/// <summary>The deck from whose renders the camera preset definitions were measured: one slide per preset, each with two marker planes.</summary>
internal static class CameraPresetDeck
{
    /// <summary>The file name of the deck.</summary>
    public const string FileName = "camera-presets.pptx";

    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";
    private const string Namespaces = "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"";
    private const string OfficeRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string MainType = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string EmptyGroup = "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";
    private const int Point = 12_700;

    private static readonly string[] s_presets =
    [
        "legacyObliqueTopLeft", "legacyObliqueTop", "legacyObliqueTopRight", "legacyObliqueLeft", "legacyObliqueFront",
        "legacyObliqueRight", "legacyObliqueBottomLeft", "legacyObliqueBottom", "legacyObliqueBottomRight",
        "legacyPerspectiveTopLeft", "legacyPerspectiveTop", "legacyPerspectiveTopRight", "legacyPerspectiveLeft",
        "legacyPerspectiveFront", "legacyPerspectiveRight", "legacyPerspectiveBottomLeft", "legacyPerspectiveBottom",
        "legacyPerspectiveBottomRight", "orthographicFront", "isometricTopUp", "isometricTopDown", "isometricBottomUp",
        "isometricBottomDown", "isometricLeftUp", "isometricLeftDown", "isometricRightUp", "isometricRightDown",
        "isometricOffAxis1Left", "isometricOffAxis1Right", "isometricOffAxis1Top", "isometricOffAxis2Left", "isometricOffAxis2Right",
        "isometricOffAxis2Top", "isometricOffAxis3Left", "isometricOffAxis3Right", "isometricOffAxis3Bottom", "isometricOffAxis4Left",
        "isometricOffAxis4Right", "isometricOffAxis4Bottom", "obliqueTopLeft", "obliqueTop", "obliqueTopRight", "obliqueLeft",
        "obliqueRight", "obliqueBottomLeft", "obliqueBottom", "obliqueBottomRight", "perspectiveFront", "perspectiveLeft",
        "perspectiveRight", "perspectiveAbove", "perspectiveBelow", "perspectiveAboveLeftFacing", "perspectiveAboveRightFacing",
        "perspectiveContrastingLeftFacing", "perspectiveContrastingRightFacing", "perspectiveHeroicLeftFacing",
        "perspectiveHeroicRightFacing", "perspectiveHeroicExtremeLeftFacing", "perspectiveHeroicExtremeRightFacing",
        "perspectiveRelaxed", "perspectiveRelaxedModerately",
    ];

    /// <summary>Gets the tokens of the presets (<c>ST_PresetCameraType</c>), one per slide, in slide order.</summary>
    public static IReadOnlyList<string> Presets => s_presets;

    /// <summary>Generates the deck.</summary>
    /// <returns>The bytes of the PPTX package.</returns>
    public static byte[] Generate()
    {
        OpcPart presentation = Part("/ppt/presentation.xml", MainType + "presentation.main+xml", Presentation());
        Relate(presentation, "rId1", "slideMaster", "slideMasters/slideMaster1.xml");
        Relate(presentation, "rId2", "theme", "theme/theme1.xml");
        OpcPart master = Part("/ppt/slideMasters/slideMaster1.xml", MainType + "slideMaster+xml", Invariant($"<p:sldMaster {Namespaces}><p:cSld><p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"FFFFFF\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg><p:spTree>{EmptyGroup}</p:spTree></p:cSld><p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/><p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/></p:sldLayoutIdLst></p:sldMaster>"));
        Relate(master, "rId1", "slideLayout", "../slideLayouts/slideLayout1.xml");
        Relate(master, "rId2", "theme", "../theme/theme1.xml");
        OpcPart layout = Part("/ppt/slideLayouts/slideLayout1.xml", MainType + "slideLayout+xml", Invariant($"<p:sldLayout {Namespaces} type=\"blank\"><p:cSld name=\"Blank\"><p:spTree>{EmptyGroup}</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>"));
        Relate(layout, "rId1", "slideMaster", "../slideMasters/slideMaster1.xml");

        OpcBuilder builder = new();
        builder.AddPackageRelationship(OfficeRelationships + "officeDocument", "ppt/presentation.xml", id: "rId1");
        builder.AddPart(presentation);
        builder.AddPart(master);
        builder.AddPart(layout);
        builder.AddPart(Part("/ppt/theme/theme1.xml", "application/vnd.openxmlformats-officedocument.theme+xml", Theme()));
        builder.AddPart(new OpcPart("/ppt/media/image1.png", "image/png", MarkerPicture.Build()));
        for (int i = 0; i < s_presets.Length; i++)
        {
            string preset = s_presets[i];
            Relate(presentation, Invariant($"rId{i + 3}"), "slide", Invariant($"slides/slide{i + 1}.xml"));
            OpcPart slide = Part(
                Invariant($"/ppt/slides/slide{i + 1}.xml"),
                MainType + "slide+xml",
                Invariant($"<p:sld {Namespaces}><p:cSld name=\"{preset}\"><p:spTree>{EmptyGroup}{Shape(2, preset, 240, 0)}{Shape(3, preset, 720, 60)}</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sld>"));
            Relate(slide, "rId1", "slideLayout", "../slideLayouts/slideLayout1.xml");
            Relate(slide, "rId2", "image", "../media/image1.png");
            builder.AddPart(slide);
        }

        return builder.Build();
    }

    /// <summary>Updates the entry of the deck in the manifest.</summary>
    /// <param name="manifest">The current text of the manifest, or an empty string.</param>
    /// <param name="deck">The bytes of the deck.</param>
    /// <returns>The JSON text, with LF line ends.</returns>
    public static string UpdateManifest(string manifest, byte[] deck)
    {
        return DeckManifest.Update(
            manifest,
            FileName,
            "tools/corpus-decks/GenerateCameraPresetDeck.cs",
            deck,
            "One slide per camera preset with marker discs in the planes z = 0 and z = 60 pt, from which CameraPresets was measured (T10.04.04, FR-FMT-185)");
    }

    private static OpcPart Part(string name, string contentType, string xml)
    {
        return new OpcPart(name, contentType, Declaration + xml);
    }

    private static void Relate(OpcPart part, string id, string type, string target)
    {
        part.AddRelationship(OfficeRelationships + type, target, id: id);
    }

    private static string Invariant(FormattableString text)
    {
        return FormattableString.Invariant(text);
    }

    private static string Presentation()
    {
        string slideIds = string.Concat(Enumerable.Range(0, s_presets.Length).Select(static i => Invariant($"<p:sldId id=\"{i + 256}\" r:id=\"rId{i + 3}\"/>")));
        return Invariant($"<p:presentation {Namespaces}><p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst><p:sldIdLst>{slideIds}</p:sldIdLst><p:sldSz cx=\"{960 * Point}\" cy=\"{540 * Point}\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/></p:presentation>");
    }

    private static string Shape(int id, string preset, int centerX, int z)
    {
        string depth = z == 0 ? string.Empty : Invariant($" z=\"{z * Point}\" extrusionH=\"{z * Point}\"");
        string extrusionColor = z == 0 ? string.Empty : "<a:extrusionClr><a:srgbClr val=\"B0B0B0\"/></a:extrusionClr>";
        return Invariant($"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"{preset} z{z}\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"{(centerX - 140) * Point}\" y=\"{170 * Point}\"/><a:ext cx=\"{280 * Point}\" cy=\"{200 * Point}\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom><a:blipFill><a:blip r:embed=\"rId2\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill><a:ln><a:noFill/></a:ln><a:scene3d><a:camera prst=\"{preset}\"/><a:lightRig rig=\"flat\" dir=\"t\"/></a:scene3d><a:sp3d{depth} prstMaterial=\"flat\">{extrusionColor}</a:sp3d></p:spPr></p:sp>");
    }

    private static string Theme()
    {
        (string Name, string Color)[] colors =
        [
            ("dk1", "000000"), ("lt1", "FFFFFF"), ("dk2", "202020"), ("lt2", "E0E0E0"), ("accent1", "4060A0"), ("accent2", "A06040"),
            ("accent3", "60A040"), ("accent4", "A040A0"), ("accent5", "40A0A0"), ("accent6", "A0A040"), ("hlink", "0000FF"), ("folHlink", "800080"),
        ];
        string scheme = string.Concat(colors.Select(static c => $"<a:{c.Name}><a:srgbClr val=\"{c.Color}\"/></a:{c.Name}>"));
        string fills = string.Concat(Enumerable.Repeat("<a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill>", 3));
        string lines = string.Concat(Enumerable.Repeat("<a:ln w=\"9525\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:ln>", 3));
        string effects = string.Concat(Enumerable.Repeat("<a:effectStyle><a:effectLst/></a:effectStyle>", 3));
        const string Fonts = "<a:latin typeface=\"Arial\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/>";
        return $"<a:theme xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" name=\"Plain\"><a:themeElements><a:clrScheme name=\"Plain\">{scheme}</a:clrScheme><a:fontScheme name=\"Plain\"><a:majorFont>{Fonts}</a:majorFont><a:minorFont>{Fonts}</a:minorFont></a:fontScheme><a:fmtScheme name=\"Plain\"><a:fillStyleLst>{fills}</a:fillStyleLst><a:lnStyleLst>{lines}</a:lnStyleLst><a:effectStyleLst>{effects}</a:effectStyleLst><a:bgFillStyleLst>{fills}</a:bgFillStyleLst></a:fmtScheme></a:themeElements></a:theme>";
    }
}

/// <summary>Writes the marker picture: a PNG of 1120 x 800 pixels with a palette of 8 colors and a stored zlib stream.</summary>
internal static class MarkerPicture
{
    private const int Scale = 4;
    private const int Width = 280 * Scale;
    private const int Height = 200 * Scale;

    /// <summary>Builds the picture.</summary>
    /// <returns>The bytes of the PNG file.</returns>
    public static byte[] Build()
    {
        const int Stride = (Width / 2) + 1;
        byte[] rows = new byte[Stride * Height];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int color = ColorAt(x, y);
                rows[(y * Stride) + 1 + (x / 2)] |= (byte)((x & 1) == 0 ? color << 4 : color);
            }
        }

        using var stream = new MemoryStream();
        stream.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Height);
        header[8] = 4;
        header[9] = 3;
        WriteChunk(stream, "IHDR", header);
        WriteChunk(stream, "PLTE", [0xFF, 0xFF, 0xFF, 0, 0, 0, 0xC8, 0, 0, 0, 0x96, 0, 0, 0, 0xDC, 0xBE, 0, 0xBE]);
        WriteChunk(stream, "IDAT", Store(rows));
        WriteChunk(stream, "IEND", []);
        return stream.ToArray();
    }

    // 0 white, 1 black, 2 red, 3 green, 4 blue, 5 magenta.
    private static int ColorAt(int x, int y)
    {
        int column = x / (40 * Scale);
        int row = y / (40 * Scale);

        // Distances from the disc centre to the pixel centre in half pixels.
        int dx = (2 * x) + 1 - (2 * ((column * 40) + 20) * Scale);
        int dy = (2 * y) + 1 - (2 * ((row * 40) + 20) * Scale);
        const int Radius = 2 * 7 * Scale;
        if ((dx * dx) + (dy * dy) > Radius * Radius)
        {
            return 0;
        }

        return (column, row) switch
        {
            (0, 0) => 2,
            (6, 0) => 3,
            (0, 4) => 4,
            (6, 4) => 5,
            _ => 1,
        };
    }

    // A zlib stream of stored deflate blocks (RFC 1950, RFC 1951 section 3.2.4).
    private static byte[] Store(byte[] data)
    {
        using var stream = new MemoryStream();
        stream.Write([0x78, 0x01]);
        for (int offset = 0; offset < data.Length; offset += 65_535)
        {
            int length = Math.Min(65_535, data.Length - offset);
            stream.WriteByte(offset + length == data.Length ? (byte)1 : (byte)0);
            stream.Write([(byte)length, (byte)(length >> 8), (byte)~length, (byte)(~length >> 8)]);
            stream.Write(data, offset, length);
        }

        uint a = 1;
        uint b = 0;
        foreach (byte value in data)
        {
            a = (a + value) % 65_521;
            b = (b + a) % 65_521;
        }

        byte[] check = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(check, (b << 16) | a);
        stream.Write(check);
        return stream.ToArray();
    }

    private static void WriteChunk(MemoryStream stream, string type, byte[] data)
    {
        byte[] length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        stream.Write(length);
        byte[] body = [.. Encoding.ASCII.GetBytes(type), .. data];
        stream.Write(body);
        byte[] crc = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(body));
        stream.Write(crc);
    }

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFF_FFFF;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) == 0 ? crc >> 1 : (crc >> 1) ^ 0xEDB8_8320;
            }
        }

        return ~crc;
    }
}
