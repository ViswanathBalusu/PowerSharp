// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>WordArt (T22.10.05). The numbers are the ones in the PPTX files that PowerPoint made of the same properties.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class WordArtMapperTests
{
    [TestMethod]
    [Requirement("FR-PPT-146")]
    public void The40WordArtTypes_HaveTheirWarps()
    {
        var warps = new HashSet<TextWarpPreset>();
        for (ushort type = 136; type <= 175; type++)
        {
            AutoShape shape = Load(type);
            TextWarp warp = shape.TextBody!.Properties.Warp!;
            Assert.AreEqual(MsosptMap.Get(type).Warp, warp.Preset);
            Assert.IsTrue(warps.Add(warp.Preset));
            Assert.AreEqual("Word", shape.TextBody.Paragraphs[0].Text);
            Assert.AreEqual(PresetShape.Rectangle, ((PresetGeometry)shape.Geometry!).Preset);
        }

        Assert.HasCount(40, warps);
    }

    [TestMethod]
    [Requirement("FR-PPT-146")]
    [DataRow(5, "Bold")]
    [DataRow(4, "Italic")]
    [DataRow(3, "Underline")]
    [DataRow(1, "Caps")]
    [DataRow(0, "Strike")]
    [DataRow(7, "Normalize")]
    [DataRow(12, "Kern")]
    public void StyleBooleans_AreRunProperties(int bit, string expected)
    {
        RunProperties run = Run(Load(136, (0x00FF, 0x00010001 << bit)));

        List<string> found = [];
        void Check(bool isSet, string name)
        {
            if (isSet)
            {
                found.Add(name);
            }
        }

        Check(run.Bold == true, "Bold");
        Check(run.Italic == true, "Italic");
        Check(run.Underline == TextUnderline.Single, "Underline");
        Check(run.Caps == TextCaps.Small, "Caps");
        Check(run.Strike == TextStrike.Single, "Strike");
        Check(run.NormalizeHeight == true, "Normalize");
        Check(run.KerningMinSize is not null, "Kern");
        Assert.AreEqual(expected, string.Join(' ', found));
    }

    [TestMethod]
    [Requirement("FR-PPT-146")]
    public void FontSizeAndSpacing_Map()
    {
        RunProperties run = Run(Load(136, (0x00C3, F.Fixed(24)), (0x00C5, F.Text("Arial")), (0x00C4, F.Fixed(1.5))));

        Assert.AreEqual(24 * 12700, run.Size!.Value.Emu);
        Assert.AreEqual("Arial", run.Latin!.Typeface);
        Assert.AreEqual(12 * 12700, run.Spacing!.Value.Emu);
        Assert.AreEqual(36 * 12700, Run(Load(136)).Size!.Value.Emu);
        Assert.AreEqual(-6, WordArtMapper.ToSpacing(F.Fixed(0.5), 24), 1e-9);
    }

    [TestMethod]
    [Requirement("FR-PPT-146")]
    [DataRow(0, TextAlignment.Center)]
    [DataRow(1, TextAlignment.Center)]
    [DataRow(2, null)]
    [DataRow(3, TextAlignment.Right)]
    [DataRow(4, TextAlignment.Distributed)]
    [DataRow(5, TextAlignment.Distributed)]
    public void Alignment_Maps(int value, TextAlignment? expected)
    {
        Assert.AreEqual(expected, Load(136, (0x00C2, value)).TextBody!.Paragraphs[0].Properties.Alignment);
    }

    [TestMethod]
    [Requirement("FR-PPT-146")]
    public void FormatOfTheShape_IsTheOneOfTheLetters()
    {
        AutoShape shape = Load(136, (0x0181, 0xFF), (0x01CB, 25400));

        Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(255, 0, 0)), Run(shape).Fill);
        Assert.AreEqual(25400, Run(shape).Outline!.Width!.Value.Emu);
        Assert.AreNotEqual(Fill.Solid(ColorSpec.FromSrgb(255, 0, 0)), shape.Format.Fill);
        Assert.AreEqual(true, shape.TextBody!.Properties.FromWordArt);
        Assert.AreEqual(TextWrapping.None, shape.TextBody.Properties.Wrap);
    }

    [TestMethod]
    [Requirement("FR-PPT-146")]
    public void Paragraphs_VerticalText_AndOtherTypes()
    {
        var shape = (AutoShape)F.Load(F.Shape(24, (0x00C0, F.Text("One\rTwo\r")), (0x00FF, 0x60006000))).Shapes[0];

        Assert.HasCount(2, shape.TextBody!.Paragraphs);
        Assert.AreEqual(VerticalTextKind.WordArtVertical, shape.TextBody.Properties.VerticalType);
        Assert.IsNull(shape.TextBody.Properties.Warp);
        Assert.IsNull(F.Auto(1, (0x00C0, F.Text("No WordArt"))).TextBody);
    }

    [TestMethod]
    [Requirement("FR-PPT-146")]
    public void ControlCharacters_DoNotStopTheLoad()
    {
        var shape = (AutoShape)F.Load(F.Shape(136, (0x00C0, F.Text("One\vTwo\u2028\u0001\uFFFF\uD800x")))).Shapes[0];

        Assert.AreEqual(3, shape.TextBody!.Paragraphs.Single().Runs.Count());
        Assert.HasCount(2, shape.TextBody.Paragraphs[0].Items.OfType<LineBreak>());
        Assert.AreEqual("\uFFFD\uFFFD\uFFFDx", shape.TextBody.Paragraphs[0].Runs.Last().Text);
    }

    [TestMethod]
    [Requirement("FR-PPT-146")]
    public void LineOfTheLetters_HasRoundJoins()
    {
        Assert.AreEqual(LineJoin.Round, Run(Load(136, (0x01C0, 0xFF))).Outline!.Join);
    }

    private static AutoShape Load(ushort type, params (ushort Id, object Value)[] properties)
    {
        return (AutoShape)F.Load(F.Shape(type, [(0x00C0, F.Text("Word")), .. properties])).Shapes[0];
    }

    private static RunProperties Run(AutoShape shape)
    {
        return shape.TextBody!.Paragraphs[0].Runs.First().Properties;
    }
}
