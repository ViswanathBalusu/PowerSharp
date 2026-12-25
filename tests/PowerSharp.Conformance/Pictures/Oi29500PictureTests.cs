// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text.RegularExpressions;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Pictures;

/// <summary>
/// The implementation notes of [MS-OI29500] on pictures, with one fixture each: what PowerPoint writes is read, and written again as it was (T14.25.03, SR-IMG-009). docs/conformance/pictures.md
/// lists the notes and what the library does with each.
/// </summary>
[TestClass]
[Requirement("TR-IMG-024")]
[Requirement("SR-IMG-009")]
public sealed partial class Oi29500PictureTests
{
    private const string Blip = "<a:blip r:embed=\"" + FixtureDeck.Picture + "\"/>";
    private const string Stretch = "<a:stretch><a:fillRect/></a:stretch>";

    // The picture is one color, 200, 100, 40, so that each effect gives one color that can be worked out by hand.
    private const int Pixels = 24;
    private static readonly (int Red, int Green, int Blue) s_color = (200, 100, 40);
    private static readonly (int Red, int Green, int Blue) s_white = (255, 255, 255);

    // The note, and the markup of the picture that it is about.
    private static readonly SortedDictionary<string, string> s_pictures = new(StringComparer.Ordinal)
    {
        ["2.1.1213(a)"] = PictureDecks.Picture(13, Blip + Stretch, "<p:cNvPicPr><a:picLocks noGrp=\"1\" noSelect=\"1\" noChangeAspect=\"1\" noMove=\"1\" noResize=\"1\" noCrop=\"1\"/></p:cNvPicPr>"),
        ["2.1.1213(b)"] = PictureDecks.Picture(13, Blip + Stretch, "<p:cNvPicPr><a:picLocks noRot=\"1\" noEditPoints=\"1\" noAdjustHandles=\"1\" noChangeArrowheads=\"1\" noChangeShapeType=\"1\"/></p:cNvPicPr>"),
        ["2.1.1284(a)"] = PictureDecks.Picture(13, Blip),
        ["2.1.1285(a)"] = Effect("<a:alphaInv><a:srgbClr val=\"0000FF\"/></a:alphaInv>"),
        ["2.1.1286(a)"] = Effect("<a:alphaMod><a:cont><a:alphaModFix amt=\"50000\"/></a:cont></a:alphaMod>"),
        ["2.1.1287(a)"] = Effect("<a:alphaModFix amt=\"150000\"/>"),
        ["2.1.1288(a)"] = FixtureDeck.Shape(13, "<a:blipFill rotWithShape=\"1\">" + Blip + Stretch + "</a:blipFill>"),
        ["2.1.1289(a)"] = Effect("<a:blur rad=\"127000\" grow=\"1\"/>"),
        ["2.1.1289(b)"] = Effect("<a:blur rad=\"38100\" grow=\"0\"/>"),
        ["2.1.1290(a)"] = Effect("<a:clrChange useA=\"0\"><a:clrFrom><a:srgbClr val=\"C86428\"/></a:clrFrom><a:clrTo><a:srgbClr val=\"0000FF\"><a:alpha val=\"0\"/></a:srgbClr></a:clrTo></a:clrChange>"),
        ["2.1.1293(a)"] = Effect("<a:duotone><a:srgbClr val=\"000000\"/><a:srgbClr val=\"FFFFFF\"/></a:duotone>"),
        ["2.1.1299(a)"] = Effect("<a:hsl hue=\"7200000\" sat=\"100000\" lum=\"100000\"/>"),
        ["2.1.1299(b)"] = Effect("<a:hsl hue=\"0\" sat=\"50000\" lum=\"100000\"/>"),
        ["2.1.1301(a)"] = Effect("<a:lum bright=\"20000\" contrast=\"50000\"/>"),
        ["2.1.1307(a)"] = PictureDecks.Picture(13, Blip + "<a:srcRect l=\"-50000\" r=\"-50000\"/><a:tile tx=\"0\" ty=\"0\" sx=\"100000\" sy=\"100000\" flip=\"none\" algn=\"tl\"/>"),
        ["2.1.1317(a)"] = PictureDecks.Picture(13, "<a:blip r:embed=\"" + FixtureDeck.Picture + "\" cstate=\"hqprint\"/>" + Stretch),
        ["2.1.1601(a)"] = PictureDecks.Picture(13, Blip + "<a:tile tx=\"0\" ty=\"0\" sx=\"100000\" sy=\"100000\" flip=\"none\" algn=\"tl\"/>", fillAttributes: " dpi=\"300\""),
    };

    public static IEnumerable<string> Notes()
    {
        return s_pictures.Keys;
    }

    [TestMethod]
    public void TheConformanceNotes_ListEveryFixtureAndNoOther()
    {
        string document = File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", "conformance", "pictures.md"));

        string[] listed = [.. NoteRow().Matches(document).Select(static match => match.Groups[1].Value).Order(StringComparer.Ordinal)];

        CollectionAssert.AreEqual(s_pictures.Keys.Concat(["2.1.33(a)", "2.1.33(b)", "2.1.33(c)"]).Order(StringComparer.Ordinal).ToArray(), listed);
    }

    // The form of PowerPoint is accepted without a repair, and a slide that is written anew has it again.
    [TestMethod]
    [DynamicData(nameof(Notes))]
    public void TheFormOfPowerPoint_IsReadAndWrittenAgain(string note)
    {
        FeatureCorpus.AssertRoundTrip(note, Deck(s_pictures[note]), "pptx");
    }

    [TestMethod]
    [DataRow("2.1.33(a)", "emf", "image/x-emf")]
    [DataRow("2.1.33(b)", "emf", "image/x-emf")]
    [DataRow("2.1.33(c)", "wmf", "image/x-wmf")]
    public void AMetafilePart_IsReadAndKept(string note, string extension, string contentType)
    {
        byte[] metafile = extension == "wmf" ? Wmf() : Emf(isPlus: note == "2.1.33(b)");
        var deck = new FixtureDeck();
        string name = "/ppt/media/image7." + extension;
        _ = deck.Attach(deck.Slide(PictureDecks.Picture(13, "<a:blip r:embed=\"rIdMetafile\"/>" + Stretch)), "rIdMetafile", FixtureDeck.OfficeRelationship + "image", name, contentType, metafile);
        byte[] file = deck.Build();

        using var loaded = Presentation.Load(file);

        PresentationImage image = loaded.Images.Single();
        Assert.AreEqual(extension == "wmf" ? PowerSharp.Primitives.Imaging.ImageFormat.Wmf : PowerSharp.Primitives.Imaging.ImageFormat.Emf, image.Format);
        Assert.AreEqual(contentType, image.ContentType);
        CollectionAssert.AreEqual(PictureRoundTripTests.ImageParts(file), PictureRoundTripTests.ImageParts(FeatureCorpus.Rewrite(file)));
    }

    // PowerPoint ignores some of the locks on a picture; they are still in the model, because another program may heed them.
    [TestMethod]
    public void Locks_OfTheSharedGroup_AreInTheModel()
    {
        using var all = Presentation.Load(Deck(s_pictures["2.1.1213(a)"]));
        using var ignored = Presentation.Load(Deck(s_pictures["2.1.1213(b)"]));

        Assert.AreEqual(new PictureLocks(NoGrouping: true, NoSelect: true, NoChangeAspect: true, NoMove: true, NoResize: true, NoCrop: true), Frame(all).Locks);
        Assert.AreEqual(new PictureLocks(NoRotation: true, NoEditPoints: true, NoAdjustHandles: true, NoChangeArrowheads: true, NoChangeShapeType: true), Frame(ignored).Locks);
    }

    [TestMethod]
    public void HighQualityPrint_IsAValueOfTheModel()
    {
        using var deck = Presentation.Load(Deck(s_pictures["2.1.1317(a)"]));

        Assert.AreEqual(BlipCompression.HighQualityPrint, Frame(deck).Fill.Blip.Compression);
    }

    // The color in the middle of the picture. The numbers follow from 200, 100, 40 and the formulas of spec 10 section 6.14, which were measured in PowerPoint.
    [TestMethod]
    [DataRow("2.1.1285(a)", 255, 255, 255, DisplayName = "alphaInv with a color: an opaque picture turns transparent")]
    [DataRow("2.1.1287(a)", 200, 100, 40, DisplayName = "alphaModFix above 100 percent changes nothing")]
    [DataRow("2.1.1288(a)", 200, 100, 40, DisplayName = "blipFill of a shape")]
    [DataRow("2.1.1290(a)", 0, 0, 255, DisplayName = "clrChange without useA leaves the alpha")]
    [DataRow("2.1.1293(a)", 117, 117, 117, DisplayName = "duotone goes by the luminance")]
    [DataRow("2.1.1299(a)", 40, 200, 100, DisplayName = "hsl turns the hue by 120 degrees")]
    [DataRow("2.1.1299(b)", 100, 50, 20, DisplayName = "hsl scales by the percentage")]
    [DataRow("2.1.1301(a)", 255, 149, 29, DisplayName = "lum moves to white and spreads")]
    [DataRow("2.1.1317(a)", 200, 100, 40, DisplayName = "hqprint does not change the picture")]
    public void ThePicture_IsDrawnAsInPowerPoint(string note, int red, int green, int blue)
    {
        using RenderedImage image = Draw(s_pictures[note]);

        AssertColor((red, green, blue), At(image, 0.5, 0.5), note);
    }

    // The note keeps a blur of the blip inside of the frame. FR-FMT-159 does that only without grow; PowerPoint 2019 was seen to draw no such picture at all.
    [TestMethod]
    [DataRow("2.1.1289(a)", true)]
    [DataRow("2.1.1289(b)", false)]
    public void ABlurOfTheBlip_LeavesTheFrameOnlyWithGrow(string note, bool leaves)
    {
        using RenderedImage image = Draw(s_pictures[note]);

        foreach ((double x, double y) in ((double, double)[])[(-0.04, 0.5), (1.04, 0.5), (0.5, -0.04), (0.5, 1.04)])
        {
            Assert.AreEqual(leaves, At(image, x, y) != s_white, note);
        }
    }

    [TestMethod]
    public void ANegativeCrop_LeavesRoomOnlyWithoutTiles()
    {
        using RenderedImage stretched = Draw(PictureDecks.Picture(13, Blip + "<a:srcRect l=\"-50000\" r=\"-50000\"/>" + Stretch));
        using RenderedImage tiled = Draw(s_pictures["2.1.1307(a)"]);

        AssertColor(s_white, At(stretched, 0.1, 0.5), "stretched");
        AssertColor(s_color, At(stretched, 0.5, 0.5), "stretched");
        for (double x = 0.05; x < 1; x += 0.05)
        {
            AssertColor(s_color, At(tiled, x, 0.5), "tiled");
        }
    }

    // Without a:tile and a:stretch the defaults of note 2.1.1284 hold: tiles of the natural size from the top left corner. The dpi of note 2.1.1601 does nothing.
    [TestMethod]
    [DataRow("2.1.1284(a)")]
    [DataRow("2.1.1601(a)")]
    public void AFillWithoutAModeOrWithDpi_IsDrawnLikeTheDefaultTiles(string note)
    {
        using RenderedImage expected = Draw(PictureDecks.Picture(13, Blip + "<a:tile tx=\"0\" ty=\"0\" sx=\"100000\" sy=\"100000\" flip=\"none\" algn=\"tl\"/>"));
        using RenderedImage actual = Draw(s_pictures[note]);

        AssertColor(s_color, At(expected, 0.5, 0.5), note);
        for (int y = 0; y < expected.Height; y++)
        {
            Assert.IsTrue(expected.Pixels.GetRowSpan(y).SequenceEqual(actual.Pixels.GetRowSpan(y)), $"Row {y} differs.");
        }
    }

    private static string Effect(string effect)
    {
        return PictureDecks.Picture(13, "<a:blip r:embed=\"" + FixtureDeck.Picture + "\">" + effect + "</a:blip>" + Stretch);
    }

    private static byte[] Deck(string shape)
    {
        var deck = new FixtureDeck();
        const string Id = "rIdColor";
        return deck.Attach(deck.Slide(shape.Replace(FixtureDeck.Picture, Id, StringComparison.Ordinal)), Id, FixtureDeck.OfficeRelationship + "image", "/ppt/media/image7.bmp", "image/bmp", Bmp()).Build();
    }

    private static PictureFrame Frame(Presentation deck)
    {
        return deck.Slides[0].Shapes.Shapes.OfType<PictureFrame>().Single();
    }

    private static RenderedImage Draw(string shape)
    {
        using var deck = Presentation.Load(Deck(shape));
        return deck.Slides[0].RenderToImage();
    }

    // The pixel at a place given as a part of the frame, whose box FixtureDeck.Transform gives for the ID 13.
    private static (int Red, int Green, int Blue) At(RenderedImage image, double x, double y)
    {
        const double SlideWidth = 12_192_000;
        double scale = image.Width / SlideWidth;
        int column = (int)((1_100_000 + (x * 900_000)) * scale);
        int row = (int)((1_050_000 + (y * 850_000)) * scale);
        ReadOnlySpan<byte> pixel = image.Pixels.GetRowSpan(row).Slice(column * 4, 4);
        return image.Pixels.PixelFormat is PixelFormat.Bgra32Premultiplied ? (pixel[2], pixel[1], pixel[0]) : (pixel[0], pixel[1], pixel[2]);
    }

    private static void AssertColor((int Red, int Green, int Blue) expected, (int Red, int Green, int Blue) actual, string message)
    {
        int difference = Math.Max(Math.Abs(expected.Red - actual.Red), Math.Max(Math.Abs(expected.Green - actual.Green), Math.Abs(expected.Blue - actual.Blue)));
        Assert.IsLessThanOrEqualTo(2, difference, $"{message}: expected {expected}, was {actual}");
    }

    private static byte[] Bmp()
    {
        const int Stride = Pixels * 3;
        byte[] data = new byte[54 + (Stride * Pixels)];
        "BM"u8.CopyTo(data);
        int[] header = [data.Length, 0, 54, 40, Pixels, Pixels, 1 | (24 << 16), 0, Stride * Pixels, 3780, 3780, 0, 0];
        for (int i = 0; i < header.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(2 + (i * 4)), header[i]);
        }

        for (int i = 54; i < data.Length; i += 3)
        {
            (data[i], data[i + 1], data[i + 2]) = ((byte)s_color.Blue, (byte)s_color.Green, (byte)s_color.Red);
        }

        return data;
    }

    // EMR_HEADER, for EMF+ an EMR_COMMENT with the signature "EMF+" and the records Header and EndOfFile, and EMR_EOF.
    private static byte[] Emf(bool isPlus)
    {
        int[] comment = isPlus ? [70, 56, 44, 0x2B464D45, 0x00014001, 28, 16, unchecked((int)0xDBC01002), 0, 96, 96, 0x00004002, 12, 0] : [];
        int size = 88 + (comment.Length * 4) + 20;
        int[] records =
        [
            1, 88, 0, 0, 99, 99, 0, 0, 2645, 2645, 0x464D4520, 0x10000, size, isPlus ? 3 : 2, 1, 0, 0, 0, 1920, 1080, 508, 286,
            .. comment, 14, 20, 0, 16, 20,
        ];
        byte[] data = new byte[records.Length * 4];
        for (int i = 0; i < records.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(i * 4), records[i]);
        }

        return data;
    }

    // A placeable header, META_HEADER and META_EOF.
    private static byte[] Wmf()
    {
        ushort[] words = [0xCDD7, 0x9AC6, 0, 0, 0, 1440, 1440, 1440, 0, 0, 0, 1, 9, 0x300, 12, 0, 0, 3, 0, 0, 3, 0, 0];
        words[10] = words[..10].Aggregate((ushort)0, static (sum, word) => (ushort)(sum ^ word));
        byte[] data = new byte[words.Length * 2];
        for (int i = 0; i < words.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(i * 2), words[i]);
        }

        return data;
    }

    private static string RepositoryRoot()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "PowerSharp.slnx")))
        {
            folder = folder.Parent;
        }

        return folder!.FullName;
    }

    [GeneratedRegex(@"^\| (2\.1\.\d+\([a-z]\)) \|", RegexOptions.Multiline)]
    private static partial Regex NoteRow();
}
