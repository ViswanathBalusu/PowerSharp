// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>The color values of the property tables (T22.09.01). The transforms are the ones that PowerPoint wrote for the same values.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColorRefMapperTests
{
    [TestMethod]
    [Requirement("SR-PPT-004")]
    [DataRow(0x00332211u)]
    [DataRow(0x02332211u)]
    [DataRow(0x01332211u)]
    [DataRow(0x04332211u)]
    public void RedIsTheLowByte_AlsoForPaletteColors(uint value)
    {
        Assert.AreEqual(ColorSpec.FromSrgb(0x11, 0x22, 0x33), Map(value));
    }

    [TestMethod]
    [Requirement("SR-PPT-004")]
    [DataRow(0, SchemeColor.Background1)]
    [DataRow(1, SchemeColor.Text1)]
    [DataRow(2, SchemeColor.Background2)]
    [DataRow(3, SchemeColor.Text2)]
    [DataRow(4, SchemeColor.Accent1)]
    [DataRow(5, SchemeColor.Accent2)]
    [DataRow(6, SchemeColor.Hyperlink)]
    [DataRow(7, SchemeColor.FollowedHyperlink)]
    public void SchemeIndex_IsASchemeColor(int index, SchemeColor expected)
    {
        Assert.AreEqual(ColorSpec.FromScheme(expected), Map(0x08000000u | (uint)index));
    }

    [TestMethod]
    [Requirement("SR-PPT-004")]
    public void SchemeIndexOutsideTheScheme_IsReported()
    {
        var fixture = F.Load(F.Shape(1, (0x0181, 0x08332211u)));

        Assert.AreEqual("PS2221", string.Join(' ', fixture.Codes));
        Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(0x11, 0x22, 0x33)), ((PowerSharp.Shapes.AutoShape)fixture.Shapes[0]).Format.Fill);
    }

    [TestMethod]
    [Requirement("SR-PPT-004")]
    public void SystemIndex_IsASystemColor()
    {
        // The numbers of GetSysColor: 5 is COLOR_WINDOW, 15 COLOR_3DFACE.
        Assert.AreEqual(ColorSpec.FromSystem(SystemColor.Window), Map(0x10000005));
        Assert.AreEqual(ColorSpec.FromSystem(SystemColor.ButtonFace), Map(0x1000000F));
    }

    [TestMethod]
    [Requirement("SR-PPT-004")]
    [DataRow(0xF0u, 0x10)]
    [DataRow(0xF1u, 0x20)]
    [DataRow(0xF2u, 0x20)]
    [DataRow(0xF3u, 0x30)]
    [DataRow(0xF5u, 0x40)]
    [DataRow(0xF6u, 0x50)]
    [DataRow(0xF7u, 0x10)]
    public void ReferenceToAnotherColor_IsThatColor(uint index, int red)
    {
        Assert.AreEqual(ColorSpec.FromSrgb((byte)red, 0, 0), Map(0x10000000 | index, (0x0181, 0x10), (0x01C0, 0x20), (0x0201, 0x30), (0x0183, 0x40), (0x01C2, 0x50)));
    }

    [TestMethod]
    [Requirement("SR-PPT-004")]
    public void ReferencesInACircle_EndInBlack()
    {
        Assert.AreEqual(ColorSpec.FromSrgb(0, 0, 0), Map(0x100000F0, (0x0181, 0x100000F1), (0x01C0, 0x100000F0)));
    }

    [TestMethod]
    [Requirement("SR-PPT-004")]
    [DataRow(0x100001F0u, "gamma shade 50196 invGamma")]
    [DataRow(0x100002F0u, "gamma tint 50196 invGamma")]
    [DataRow(0x100003F0u, "gamma redOff 50196 greenOff 50196 blueOff 50196 invGamma")]
    [DataRow(0x100004F0u, "gamma redOff -50196 greenOff -50196 blueOff -50196 invGamma")]
    [DataRow(0x100020F0u, "gamma inv invGamma")]
    [DataRow(0x100080F0u, "gamma gray invGamma")]
    [DataRow(0x1000A1F0u, "gamma gray shade 50196 inv invGamma")]
    public void Modification_IsATransformList(uint value, string expected)
    {
        // The parameter is the blue byte: 128 of 255 is 50.196 percent.
        ColorSpec color = Map(value | 0x00800000, (0x0181, 0x10));

        var amount = new Ratio(50196);
        var known = new Dictionary<string, ColorTransform>
        {
            ["gamma"] = ColorTransform.Gamma(),
            ["invGamma"] = ColorTransform.InverseGamma(),
            ["gray"] = ColorTransform.Gray(),
            ["inv"] = ColorTransform.Inverse(),
            ["shade 50196"] = ColorTransform.Shade(amount),
            ["tint 50196"] = ColorTransform.Tint(amount),
            ["redOff 50196"] = ColorTransform.RedOffset(amount),
            ["greenOff 50196"] = ColorTransform.GreenOffset(amount),
            ["blueOff 50196"] = ColorTransform.BlueOffset(amount),
            ["redOff -50196"] = ColorTransform.RedOffset(-amount),
            ["greenOff -50196"] = ColorTransform.GreenOffset(-amount),
            ["blueOff -50196"] = ColorTransform.BlueOffset(-amount),
        };
        var wanted = ColorSpec.FromSrgb(0x10, 0, 0);
        string[] words = expected.Split(' ');
        for (int i = 0; i < words.Length; i++)
        {
            string key = i + 1 < words.Length && !char.IsLetter(words[i + 1][0]) ? words[i] + " " + words[++i] : words[i];
            wanted = wanted.AddTransform(known[key]);
        }

        Assert.AreEqual(wanted, color);
    }

    [TestMethod]
    [Requirement("SR-PPT-006")]
    [Requirement("SR-PPT-007")]
    public void Opacity_IsAnAlpha()
    {
        var red = ColorSpec.FromSrgb(255, 0, 0);

        Assert.AreEqual(red, ColorRefMapper.WithOpacity(red, 0x10000));
        Assert.AreEqual(red.AddTransform(ColorTransform.Alpha(new Ratio(50000))), ColorRefMapper.WithOpacity(red, 0x8000));
        Assert.AreEqual(red.AddTransform(ColorTransform.Alpha(Ratio.Zero)), ColorRefMapper.WithOpacity(red, -5));
        Assert.AreEqual(25000, FillMapper.ToRatio(0x4000).Units);
        Assert.AreEqual(-150000, FillMapper.ToRatio(-0x18000).Units);
    }

    private static ColorSpec Map(uint value, params (ushort Id, object Value)[] properties)
    {
        ShapeFormatContext context = F.Format(1, false, properties);
        return ColorRefMapper.Map(context.Properties, value, context.Reporter);
    }
}
