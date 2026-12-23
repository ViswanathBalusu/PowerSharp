#!/usr/bin/env dotnet
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:project ../../../src/PowerSharp.Rendering/PowerSharp.Rendering.csproj

// Makes the decks of T12.17.06 and T12.11.04 whose PowerPoint copies and renders are corpus files (docs/research/embedded-fonts-checks.md):
//   dotnet run tools/corpus-decks/text/GenerateTextDecks.cs -- decks <folder> <NotoSans-Regular.ttf> [<NotoSansCJKsc-Regular.otf>]
//   dotnet run tools/corpus-decks/text/GenerateTextDecks.cs -- combine <folder>
// "decks" writes embedded-font-*.pptx with a font that this program draws (their copies saved by PowerPoint are corpus files), and for the check by hand embed-*.pptx,
// control-none.pptx and warps-embedded.pptx; the fonts get family names that no machine has, so that only the embedded font can draw them.
// PowerPoint exports warps-embedded.pptx as PDF (its picture export without a window does not use embedded fonts), and a PDF renderer makes warps-1.png and warps-2.png of
// 1920 x 1080 pixels. "combine" writes warps-powerpoint.pptx: the text in Noto Sans, then the two pictures.
using System.Buffers.Binary;
using System.Text;
using PowerSharp;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;

string output = args[1];
if (args[0] == "decks")
{
    const string Text = "Quick 0123 RagW";
    byte[] font = File.ReadAllBytes(args[2]);
    Embedded("embedded-font-full", "PS Box Full", BoxFont(), FontEmbeddingScope.AllCharacters, Text);
    Embedded("embedded-font-subset", "PS Box Subset", BoxFont(), FontEmbeddingScope.UsedCharacters, Text);
    Embedded("embed-full", "PS Check Full", font, FontEmbeddingScope.AllCharacters, Text);
    Embedded("embed-subset", "PS Check Subset", font, FontEmbeddingScope.UsedCharacters, Text);
    if (args.Length > 3)
    {
        Embedded("embed-cff", "PS Check Cff", File.ReadAllBytes(args[3]), FontEmbeddingScope.UsedCharacters, Text);
    }

    Embedded("control-none", "PS Check None", null, default, Text);
    using Presentation warps = Warps("PS Warp Check");
    _ = warps.Fonts.AddEmbeddedFont(Rename(font, "PS Warp Check"), FontEmbeddingScope.AllCharacters);
    Save(warps, "warps-embedded");
}
else
{
    using Presentation warps = Warps("Noto Sans");
    foreach (string picture in (string[])["warps-1.png", "warps-2.png"])
    {
        Slide slide = AddSlide(warps);
        _ = slide.Shapes.Shapes.AddPicture(warps.Images.AddFile(Path.Combine(output, picture)).Reference, new Rect2D(Length.Zero, Length.Zero, warps.SlideSize.Width, warps.SlideSize.Height), PowerSharp.Pictures.PictureFit.Stretch);
    }

    Save(warps, "warps-powerpoint");
}

void Embedded(string name, string family, byte[]? font, FontEmbeddingScope scope, string text)
{
    using Presentation deck = New(1);
    Add(deck.Slides[0], text, family, 40, 60, 60, 800, 80, null);
    Add(deck.Slides[0], "Control in Arial", "Arial", 40, 60, 300, 800, 80, null);
    if (font is not null) { _ = deck.Fonts.AddEmbeddedFont(Rename(font, family), scope); }
    Save(deck, name);
}

void Save(Presentation deck, string name)
{
    deck.Save(Path.Combine(output, name + ".pptx"), new SaveOptions { Layout = RenderingLayoutServices.Default });
}

static Presentation Warps(string family)
{
    Presentation deck = New(2);
    for (int i = 0; i <= 40; i++)
    {
        double x = 10 + (i % 7 * 135), y = 10 + (i / 7 * 88);
        Add(deck.Slides[0], "Sample", family, 24, x, y, 120, 70, (TextWarpPreset)i);
        Add(deck.Slides[1], "Sample\nhills", family, 24, x, y, 120, 70, (TextWarpPreset)i);
    }
    return deck;
}

static Presentation New(int slides)
{
    var deck = Presentation.Create();
    for (int i = 0; i < slides; i++) { _ = AddSlide(deck); }
    return deck;
}

static Slide AddSlide(Presentation deck)
{
    Slide slide = deck.Slides.Add(deck.Layouts.OrderBy(static layout => layout.Shapes.Shapes.Count).First());
    foreach (Shape shape in slide.Shapes.Shapes.ToArray()) { slide.Shapes.Shapes.Remove(shape); }
    return slide;
}
static void Add(Slide slide, string text, string family, double size, double x, double y, double width, double height, TextWarpPreset? warp)
{
    var box = new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    TextBody body = slide.Shapes.Shapes.AddTextBox(box, "x").TextBody!;
    body.Properties.InsetLeft = body.Properties.InsetTop = body.Properties.InsetRight = body.Properties.InsetBottom = Length.Zero;
    body.Properties.Wrap = TextWrapping.None;
    body.Properties.Autofit = new Autofit.None();
    if (warp is { } preset) { body.Properties.Warp = new TextWarp(preset); }
    body.Paragraphs[0].RemoveItemAt(0);
    string[] lines = text.Split('\n');
    for (int i = 0; i < lines.Length; i++)
    {
        Paragraph paragraph = i == 0 ? body.Paragraphs[0] : body.AddParagraph();
        _ = paragraph.AppendRun(lines[i], new RunProperties { Language = "en-US", Size = Length.FromPoints(size), Latin = new TextFont(family) });
    }
}

// A TrueType font for U+0020 to U+007E: every character is a bar, 400 units wide, whose height tells the characters apart. Rename gives it its family.
static byte[] BoxFont()
{
    const int Glyphs = 96;
    var outlines = new List<byte>();
    var offsets = new List<byte>(U16(0));
    for (int i = 0; i < Glyphs; i++)
    {
        // Glyph 1 is the space.
        if (i != 1)
        {
            int height = 100 + (6 * i);
            outlines.AddRange(Words(1, 50, 0, 450, height, 3, 0));
            outlines.AddRange([1, 1, 1, 1]);
            outlines.AddRange(Words(50, 0, 400, 0, 0, height, 0, -height));
        }

        offsets.AddRange(U16(outlines.Count / 2));
    }

    byte[] family = Encoding.BigEndianUnicode.GetBytes("Box");
    byte[] style = Encoding.BigEndianUnicode.GetBytes("Regular");
    (string Tag, byte[] Data)[] tables =
    [
        ("OS/2", Words([4, 500, 400, 5, 0, 650, 700, 0, 140, 650, 700, 0, 480, 50, 258, 0, .. new int[5], 0, 1, .. new int[6], 0x5053, 0x4852, 0x40, 0x20, 0x7E, 800, -200, 0, 800, 200, 0, 1, 0, 0, 500, 700, 0, 0x20, 0])),
        ("cmap", Words(0, 1, 3, 1, 0, 12, 4, 32, 0, 4, 4, 1, 0, 0x7E, 0xFFFF, 0, 0x20, 0xFFFF, -31, 1, 0, 0)),
        ("glyf", outlines.ToArray()),
        ("head", Words(1, 0, 1, 0, 0, 0, 0x5F0F, 0x3CF5, 3, 1000, 0, 0, 0, 0, 0, 0, 0, 0, 50, 0, 450, 700, 0, 8, 2, 0, 0)),
        ("hhea", Words(1, 0, 800, -200, 0, 500, 50, 50, 450, 1, 0, 0, 0, 0, 0, 0, 0, Glyphs)),
        ("hmtx", Words([.. Enumerable.Range(0, Glyphs).SelectMany(static i => (int[])[500, i == 1 ? 0 : 50])])),
        ("loca", offsets.ToArray()),
        ("maxp", Words(1, 0, Glyphs, 4, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0)),
        ("name", [.. Words(0, 6, 78), .. new[] { (1, family.Length, 0), (2, style.Length, family.Length), (3, family.Length, 0), (4, family.Length, 0), (5, 0, 0), (6, family.Length, 0) }.SelectMany(static n => Words(3, 1, 0x409, n.Item1, n.Item2, n.Item3)), .. family, .. style]),
        ("post", Words([3, .. new int[15]])),
    ];
    var directory = new List<byte>(Words(1, 0, tables.Length, 128, 3, 32));
    var body = new List<byte>();
    foreach ((string tag, byte[] data) in tables)
    {
        directory.AddRange([.. Encoding.ASCII.GetBytes(tag), 0, 0, 0, 0, .. U32((uint)(12 + (16 * tables.Length) + body.Count)), .. U32((uint)data.Length)]);
        body.AddRange([.. data, .. new byte[-data.Length & 3]]);
    }

    return [.. directory, .. body];
}

static byte[] Words(params int[] values)
{
    return [.. values.SelectMany(U16)];
}

// Gives a font another family name; the copyright and license entries stay.
static byte[] Rename(byte[] font, string family)
{
    int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
    var tables = new List<(byte[] Tag, byte[] Data)>();
    for (int i = 0; i < count; i++)
    {
        ReadOnlySpan<byte> record = font.AsSpan(12 + (16 * i), 16);
        byte[] data = font.AsSpan(BinaryPrimitives.ReadInt32BigEndian(record[8..]), BinaryPrimitives.ReadInt32BigEndian(record[12..])).ToArray();
        string tag = Encoding.ASCII.GetString(record[..4]);
        if (tag == "DSIG") { continue; }
        tables.Add((record[..4].ToArray(), tag == "name" ? Name(data, family) : data));
    }
    var directory = new List<byte>(font[..4]);
    directory.AddRange(U16(tables.Count));
    int log = System.Numerics.BitOperations.Log2((uint)tables.Count);
    directory.AddRange(U16(16 << log)); directory.AddRange(U16(log)); directory.AddRange(U16((tables.Count * 16) - (16 << log)));
    var body = new List<byte>();
    foreach ((byte[] tag, byte[] data) in tables)
    {
        directory.AddRange(tag);
        byte[] padded = [.. data, .. new byte[-data.Length & 3]];
        uint sum = 0;
        for (int i = 0; i < padded.Length; i += 4) { sum += BinaryPrimitives.ReadUInt32BigEndian(padded.AsSpan(i)); }
        directory.AddRange(U32(sum)); directory.AddRange(U32((uint)(12 + (16 * tables.Count) + body.Count))); directory.AddRange(U32((uint)data.Length));
        body.AddRange(padded);
    }
    return [.. directory, .. body];
}

static byte[] Name(byte[] table, string family)
{
    int count = BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(2)), storage = BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(4));
    var records = new List<byte>(); var texts = new List<byte>(); int kept = 0;
    for (int i = 0; i < count; i++)
    {
        int[] r = [.. Enumerable.Range(0, 6).Select(k => (int)BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(6 + (12 * i) + (2 * k))))];
        if (r[0] != 3 || r[2] != 0x409) { continue; }
        byte[] text = r[3] switch
        {
            1 or 4 or 16 => Encoding.BigEndianUnicode.GetBytes(family),
            6 => Encoding.BigEndianUnicode.GetBytes(family.Replace(" ", "")),
            3 => Encoding.BigEndianUnicode.GetBytes(family + " 1.0"),
            _ => table.AsSpan(storage + r[5], r[4]).ToArray(),
        };
        foreach (int v in (int[])[r[0], r[1], r[2], r[3], text.Length, texts.Count]) { records.AddRange(U16(v)); }
        texts.AddRange(text); kept++;
    }
    return [0, 0, .. U16(kept), .. U16(6 + records.Count), .. records, .. texts];
}

static byte[] U16(int v)
{
    return [(byte)(v >> 8), (byte)v];
}

static byte[] U32(uint v)
{
    return [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];
}
