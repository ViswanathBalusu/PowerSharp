// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// The font corpus of <c>corpus/fonts/manifest.json</c> (T12.22.01, TR-LYT-001): its fonts are registered in the corpus pipeline with their licenses, cover
/// every font format and every shaper, and are what the manifest says. The last part needs the font files and is inconclusive without them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-LYT-001")]
public sealed class FontCorpusTests
{
    private static readonly Lazy<Font[]> s_fonts = new(ReadManifest);

    public static IEnumerable<object[]> FontIds => s_fonts.Value.Select(static font => new object[] { font.Id });

    [TestMethod]
    public void Fonts_CoverEveryFormat()
    {
        string[] formats = [.. s_fonts.Value.SelectMany(static font => font.Formats).Distinct().Order(StringComparer.Ordinal)];

        Assert.AreEqual("cbdt cff cff2 collection colr-v0 colr-v1 sbix svg truetype variable", string.Join(' ', formats));
    }

    [TestMethod]
    public void Fonts_CoverEveryShaper()
    {
        Type[] shapers = [.. typeof(ScriptShaper).Assembly.GetTypes().Where(static type => type.IsSubclassOf(typeof(ScriptShaper)) && !type.IsAbstract)];
        Type[] covered = [.. s_fonts.Value.SelectMany(static font => font.Scripts).Select(static script => ScriptShaper.For(ScriptTag.Parse(script)).GetType()).Distinct()];

        CollectionAssert.AreEquivalent(shapers, covered);
    }

    [TestMethod]
    [DynamicData(nameof(FontIds))]
    public void Font_IsRegisteredWithItsLicense(string id)
    {
        Font font = Get(id);
        var catalog = CorpusCatalog.Open(Root);
        CorpusFile file = catalog.Get(id);
        string licenses = File.ReadAllText(Path.Combine(Root, "corpus", "fonts", "LICENSES.md"), Encoding.UTF8);

        Assert.AreEqual((font.Sha256, font.Size), (file.Sha256, file.Size));
        Assert.Contains("license-text", catalog.Get(font.LicenseFile).ManualTags);
        Assert.Contains($"| `{id}` | {font.Family} | {font.License} | {font.Copyright} | `{font.LicenseFile}` |", licenses);
    }

    [TestMethod]
    [DynamicData(nameof(FontIds))]
    public void Font_HasTheFormatsAndScriptsOfTheManifest(string id)
    {
        Font font = Get(id);
        byte[] data = CorpusCatalog.Open(Root).Get(id).ReadAllBytes();
        IReadOnlyList<FontFace> faces = FontFace.Load(data);

        CollectionAssert.AreEqual(font.Formats, ReadFormats(data));
        Assert.AreEqual(font.Formats.Contains("collection"), faces.Count > 1);
        foreach (string script in font.Scripts)
        {
            Assert.IsTrue(faces[0].TryGetGlyph(Letter(script), out ushort glyph) && glyph != 0, script);
        }
    }

    private static string Root => TestFontFiles.Default.RepositoryRoot;

    // A letter that the script cannot be written without.
    private static int Letter(string script)
    {
        return script switch
        {
            "Arab" => 0x0628,
            "Beng" => 0x0995,
            "Cyrl" => 0x0416,
            "Deva" => 0x0915,
            "Grek" => 0x03B1,
            "Gujr" => 0x0A95,
            "Guru" => 0x0A15,
            "Hang" => 0xAC00,
            "Hani" => 0x4E2D,
            "Hebr" => 0x05D0,
            "Hira" => 0x3042,
            "Java" => 0xA98F,
            "Kana" => 0x30AB,
            "Khmr" => 0x1780,
            "Knda" => 0x0C95,
            "Laoo" => 0x0E81,
            "Latn" => 'A',
            "Mlym" => 0x0D15,
            "Mong" => 0x1820,
            "Mymr" => 0x1000,
            "Nkoo" => 0x07CA,
            "Orya" => 0x0B15,
            "Sinh" => 0x0D9A,
            "Syrc" => 0x0710,
            "Taml" => 0x0B95,
            "Telu" => 0x0C15,
            "Thai" => 0x0E01,
            "Tibt" => 0x0F40,
            _ => throw new ArgumentOutOfRangeException(nameof(script), script, "No letter is known for the script."),
        };
    }

    // The formats from the table directory of the first face, read without the library.
    private static string[] ReadFormats(byte[] data)
    {
        var formats = new SortedSet<string>(StringComparer.Ordinal);
        int directory = 0;
        if (data.AsSpan(0, 4).SequenceEqual("ttcf"u8))
        {
            formats.Add("collection");
            directory = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(12));
        }

        int count = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(directory + 4));
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> record = data.AsSpan(directory + 12 + (16 * i), 16);
            string? format = Encoding.ASCII.GetString(record[..4]) switch
            {
                "glyf" => "truetype",
                "CFF " => "cff",
                "CFF2" => "cff2",
                "fvar" => "variable",
                "COLR" => BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(BinaryPrimitives.ReadInt32BigEndian(record[8..]))) == 0 ? "colr-v0" : "colr-v1",
                "SVG " => "svg",
                "sbix" => "sbix",
                "CBDT" => "cbdt",
                _ => null,
            };
            if (format is not null)
            {
                formats.Add(format);
            }
        }

        return [.. formats];
    }

    private static Font Get(string id)
    {
        return s_fonts.Value.Single(font => font.Id == id);
    }

    private static Font[] ReadManifest()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Root, "corpus", "fonts", "manifest.json")));
        return
        [
            .. document.RootElement.GetProperty("fonts").EnumerateArray().Select(static font => new Font(
                Text(font, "id"),
                Text(font, "family"),
                [.. font.GetProperty("formats").EnumerateArray().Select(static format => format.GetString()!)],
                [.. font.GetProperty("scripts").EnumerateArray().Select(static script => script.GetString()!)],
                Text(font, "sha256"),
                font.GetProperty("size").GetInt64(),
                Text(font, "license"),
                Text(font, "copyright"),
                Text(font, "licenseFile"))),
        ];
    }

    private static string Text(JsonElement font, string property)
    {
        return font.GetProperty(property).GetString()!;
    }

    private sealed record Font(string Id, string Family, string[] Formats, string[] Scripts, string Sha256, long Size, string License, string Copyright, string LicenseFile);
}
