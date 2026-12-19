// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.CorpusDecks;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Formatting.Effects;

/// <summary>
/// Tests of <see cref="PresetShadowTable"/> (T10.03.07): all 20 presets are there, the element's distance, direction and color override
/// the table, and the table agrees with the deck that was rendered with PowerPoint to measure it. The expected rows and colors are typed out here from
/// the measurements (scales and offsets read off the rendered edges, colors read off the pixels), not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-123")]
[Requirement("RR-FMT-030")]
public sealed class PresetShadowTableTests
{
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";

    private static readonly ColorSpec s_color = ColorSpec.FromSrgb(0xC0, 0x40, 0x30);

    // preset, distance factor of the rear shadow or 0, sx and sy in percent, horizontal shift of the top edge in shape heights, anchor
    private static readonly (int Preset, int Rear, int ScaleX, int ScaleY, double Shift, RectAlignment Anchor)[] s_measured =
    [
        (1, 0, 100, 100, 0, RectAlignment.Bottom),
        (2, 0, 100, 100, 0, RectAlignment.Bottom),
        (3, 0, 100, 50, -0.8660, RectAlignment.Bottom),
        (4, 0, 100, 50, 0.8660, RectAlignment.Bottom),
        (5, 0, 100, 100, 0, RectAlignment.Bottom),
        (6, 0, 100, 100, 0, RectAlignment.Bottom),
        (7, 0, 100, -50, -0.8660, RectAlignment.Bottom),
        (8, 0, 100, -50, 0.8660, RectAlignment.Bottom),
        (9, 0, 75, 75, 0, RectAlignment.TopLeft),
        (10, 0, 125, 125, 0, RectAlignment.BottomRight),
        (11, 0, 100, 50, -0.8660, RectAlignment.Bottom),
        (12, 0, 100, 50, 0.8660, RectAlignment.Bottom),
        (13, 2, 100, 100, 0, RectAlignment.Bottom),
        (14, 0, 100, 100, 0, RectAlignment.Bottom),
        (15, 0, 100, -50, -0.8660, RectAlignment.Bottom),
        (16, 0, 100, -50, 0.8660, RectAlignment.Bottom),
        (17, -1, 100, 100, 0, RectAlignment.Bottom),
        (18, -1, 100, 100, 0, RectAlignment.Bottom),
        (19, 0, 100, 50, 0, RectAlignment.Bottom),
        (20, 0, 100, -100, 0, RectAlignment.Bottom),
    ];

    // ---- completeness -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Expand_EveryPreset_HasTheMeasuredParameters()
    {
        Assert.HasCount(PresetShadowKindTokens.Count, s_measured);
        foreach ((int preset, int rear, int scaleX, int scaleY, double shift, RectAlignment anchor) in s_measured)
        {
            string token = string.Create(CultureInfo.InvariantCulture, $"shdw{preset}");
            PresetShadow element = new(PresetShadowKindTokens.GetKind(token), s_color, new Length(304_800), new Angle(2_700_000));

            IReadOnlyList<OuterShadow> shadows = PresetShadowTable.Expand(element);

            Assert.HasCount(rear == 0 ? 1 : 2, shadows, token);
            foreach (OuterShadow shadow in shadows)
            {
                Assert.AreEqual(Length.Zero, shadow.BlurRadius, token);
                Assert.AreEqual(scaleX * 1_000, shadow.ScaleX.Units, token);
                Assert.AreEqual(scaleY * 1_000, shadow.ScaleY.Units, token);

                // A point one shape height above the bottom edge moves by -tan(kx) of that height.
                Assert.AreEqual(shift, -Math.Tan(shadow.SkewX.Radians), 0.0001, token);
                Assert.AreEqual(Angle.Zero, shadow.SkewY, token);
                Assert.AreEqual(anchor, shadow.Alignment, token);
                Assert.IsFalse(shadow.RotateWithShape, token);
            }

            // The front shadow has the element's own offset and color.
            Assert.AreEqual(304_800L, shadows[^1].Distance.Emu, token);
            Assert.AreEqual(2_700_000, shadows[^1].Direction.Units, token);
            Assert.AreEqual(s_color, shadows[^1].Color, token);

            if (rear != 0)
            {
                Assert.AreEqual(304_800L * Math.Abs(rear), shadows[0].Distance.Emu, token);
                Assert.AreEqual(rear < 0 ? 13_500_000 : 2_700_000, shadows[0].Direction.Units, token);
            }
        }
    }

    [TestMethod]
    public void Expand_UnknownOrUndefinedPreset_HasNoShadow()
    {
        Assert.IsEmpty(PresetShadowTable.Expand(new PresetShadow(PresetShadowKind.Unknown, s_color, RawToken: "shdw21")));
        Assert.AreEqual(0, PresetShadowTable.GetLayers((PresetShadowKind)(-1)).Length);
        Assert.AreEqual(0, PresetShadowTable.GetLayers((PresetShadowKind)99).Length);
        Assert.ThrowsExactly<ArgumentNullException>(static () => PresetShadowTable.Expand(null!));
    }

    // ---- overrides --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Expand_DistanceAndDirectionOfTheElement_ReplaceTheOffset()
    {
        foreach (PresetShadowKind kind in Enum.GetValues<PresetShadowKind>().Where(static k => k != PresetShadowKind.Unknown))
        {
            // Absent attributes are 0 in the schema: PowerPoint then draws the shadow without an offset.
            Assert.IsTrue(PresetShadowTable.Expand(new PresetShadow(kind, s_color)).All(static s => s.Distance == Length.Zero), kind.ToString());

            OuterShadow front = PresetShadowTable.Expand(new PresetShadow(kind, s_color, new Length(12_345), new Angle(16_200_001)))[^1];
            Assert.AreEqual(12_345L, front.Distance.Emu, kind.ToString());
            Assert.AreEqual(16_200_001, front.Direction.Units, kind.ToString());
        }
    }

    [TestMethod]
    [DataRow(0, 10_800_000)]
    [DataRow(5_400_000, 16_200_000)]
    [DataRow(10_800_000, 0)]
    [DataRow(21_599_999, 10_799_999)]
    [DataRow(-5_400_000, 5_400_000)]
    [DataRow(int.MaxValue, 19_883_647)]
    public void Expand_OppositeCopy_TurnsTheDirectionByHalfATurn(int direction, int expected)
    {
        IReadOnlyList<OuterShadow> shadows = PresetShadowTable.Expand(new PresetShadow(PresetShadowKind.Shadow17, s_color, new Length(1), new Angle(direction)));

        Assert.AreEqual(expected, shadows[0].Direction.Units);
        Assert.AreEqual(direction, shadows[1].Direction.Units);
    }

    [TestMethod]
    public void Expand_DoubledDistance_Saturates()
    {
        IReadOnlyList<OuterShadow> shadows = PresetShadowTable.Expand(new PresetShadow(PresetShadowKind.Shadow13, s_color, new Length(long.MaxValue)));

        Assert.AreEqual(long.MaxValue, shadows[0].Distance.Emu);
    }

    // The colors of the second copy as read off the PowerPoint renders, for opaque elements on white.
    [TestMethod]
    [DataRow("000000", "666666")]
    [DataRow("808080", "E6E6E6")]
    [DataRow("204060", "86A6C6")]
    [DataRow("C04030", "FFA696")]
    [DataRow("F0E0D0", "FFFFFF")]
    [DataRow("999A98", "FFFFFE")]
    [DataRow("070B13", "6D7179")]
    [DataRow("FF0000", "FF6666")]
    public void Expand_RearCopy_HasTheLightenedColor(string color, string expected)
    {
        foreach (PresetShadowKind kind in (PresetShadowKind[])[PresetShadowKind.Shadow13, PresetShadowKind.Shadow17, PresetShadowKind.Shadow18])
        {
            IReadOnlyList<OuterShadow> shadows = PresetShadowTable.Expand(new PresetShadow(kind, ColorSpec.FromHex(color), new Length(12_700)));

            Assert.AreEqual(expected + "@255", Resolve(shadows[0].Color), kind.ToString());
            Assert.AreEqual(color + "@255", Resolve(shadows[1].Color), kind.ToString());
        }
    }

    [TestMethod]
    public void Expand_RearCopyOfAThemeColorWithAlpha_LightensTheResolvedColorAndKeepsTheAlpha()
    {
        ColorSpec color = ColorSpec.FromScheme(SchemeColor.Accent1).WithAlpha(new Ratio(40_000));

        IReadOnlyList<OuterShadow> shadows = PresetShadowTable.Expand(new PresetShadow(PresetShadowKind.Shadow13, color, new Length(12_700)));

        // accent1 is 3060C0 in the context, as it was in the measurement deck; 40 percent of 255 is 102.
        Assert.AreEqual("96C6FF@102", Resolve(shadows[0].Color));
        Assert.AreEqual("3060C0@102", Resolve(shadows[1].Color));
        Assert.AreEqual(color, shadows[1].Color);
    }

    // ---- the measurement deck ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Deck_Manifest_IsCurrent()
    {
        string committed = File.ReadAllText(RepositoryFiles.Path(PresetShadowDeck.ManifestPath)).Replace("\r\n", "\n", StringComparison.Ordinal);

        Assert.AreEqual(committed, PresetShadowDeck.UpdateManifest(committed, PresetShadowDeck.Generate()), "Run tools/corpus-decks/GeneratePresetShadowDeck.cs and commit the manifest.");
    }

    // The right half of the deck is what PowerPoint drew like the presets on the left; the table must give the same attributes.
    [TestMethod]
    public void Deck_EveryExpansion_IsWhatTheTableGives()
    {
        using ZipArchive archive = new(new MemoryStream(PresetShadowDeck.Generate()));
        int compared = 0;
        for (int slide = 1; slide <= PresetShadowDeck.PresetCount; slide++)
        {
            ZipArchiveEntry entry = archive.GetEntry(string.Create(CultureInfo.InvariantCulture, $"ppt/slides/slide{slide}.xml"))!;
            using Stream stream = entry.Open();
            Queue<string> expected = new();
            foreach (XElement shape in XDocument.Load(stream).Descendants(s_p + "sp"))
            {
                if (shape.Descendants(s_a + "prstShdw").SingleOrDefault() is { } preset)
                {
                    Assert.IsEmpty(expected);
                    PresetShadow element = new(
                        PresetShadowKindTokens.GetKind((string)preset.Attribute("prst")!),
                        s_color,
                        new Length((long?)preset.Attribute("dist") ?? 0),
                        new Angle((int?)preset.Attribute("dir") ?? 0));
                    foreach (OuterShadow shadow in PresetShadowTable.Expand(element))
                    {
                        expected.Enqueue(Describe(
                            shadow.Distance.Emu,
                            shadow.Direction.Units,
                            shadow.ScaleX.Units,
                            shadow.ScaleY.Units,
                            shadow.SkewX.Units,
                            shadow.Alignment switch { RectAlignment.TopLeft => "tl", RectAlignment.BottomRight => "br", _ => "b" },
                            shadow.RotateWithShape,
                            !shadow.Color.Equals(s_color)));
                    }

                    continue;
                }

                XElement outer = shape.Descendants(s_a + "outerShdw").Single();
                string actual = Describe(
                    (long?)outer.Attribute("dist") ?? 0,
                    (int?)outer.Attribute("dir") ?? 0,
                    (int?)outer.Attribute("sx") ?? 100_000,
                    (int?)outer.Attribute("sy") ?? 100_000,
                    (int?)outer.Attribute("kx") ?? 0,
                    (string)outer.Attribute("algn")!,
                    (string?)outer.Attribute("rotWithShape") != "0",
                    outer.Descendants(s_a + "invGamma").Any());
                Assert.AreEqual(expected.Dequeue(), actual, string.Create(CultureInfo.InvariantCulture, $"slide {slide}"));
                compared++;
            }

            Assert.IsEmpty(expected);
        }

        // Six shapes for each of 17 presets with one shadow and 3 with two.
        Assert.AreEqual(6 * (17 + (3 * 2)), compared);
    }

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static string Describe(long distance, int direction, int scaleX, int scaleY, int skewX, string alignment, bool rotates, bool lightened)
    {
        return string.Create(CultureInfo.InvariantCulture, $"dist={distance} dir={direction} sx={scaleX} sy={scaleY} kx={skewX} algn={alignment} rot={rotates} light={lightened}");
    }

    private static string Resolve(ColorSpec color)
    {
        ColorF c = ColorResolver.Resolve(color, new Context());
        return string.Create(CultureInfo.InvariantCulture, $"{Byte(c.R):X2}{Byte(c.G):X2}{Byte(c.B):X2}@{Byte(c.A)}");
    }

    private static int Byte(float value)
    {
        return (int)MathF.Round(value * 255);
    }

    private sealed class Context : IColorContext
    {
        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return slot == SchemeColor.Accent1 ? ColorSpec.FromSrgb(0x30, 0x60, 0xC0) : null;
        }
    }
}
