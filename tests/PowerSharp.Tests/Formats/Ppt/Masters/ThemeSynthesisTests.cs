// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt.Masters;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Ppt.Masters;

/// <summary>The theme of a master without a round-trip theme (T22.04.01). The expected colors are those of the theme that PowerPoint 16.0 wrote for the same scheme.</summary>
[TestClass]
public sealed class ThemeSynthesisTests
{
    [TestMethod]
    [DataRow(0, ThemeColorSlot.Light1)]
    [DataRow(1, ThemeColorSlot.Dark1)]
    [DataRow(2, ThemeColorSlot.Light2)]
    [DataRow(3, ThemeColorSlot.Dark2)]
    [DataRow(4, ThemeColorSlot.Accent1)]
    [DataRow(5, ThemeColorSlot.Accent2)]
    [DataRow(6, ThemeColorSlot.Hyperlink)]
    [DataRow(7, ThemeColorSlot.FollowedHyperlink)]
    public void TryGetSlot_SchemeIndex_IsTheSlotPowerPointConvertsTo(int index, ThemeColorSlot expected)
    {
        Assert.IsTrue(ColorSchemeMap.TryGetSlot(index, out ThemeColorSlot slot));
        Assert.AreEqual(expected, slot);
        Assert.IsTrue(ColorSchemeMap.TryGetIndex(slot, out int back));
        Assert.AreEqual(index, back);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(8)]
    [DataRow(254)]
    public void TryGetSlot_IndexOutsideTheScheme_IsRefused(int index)
    {
        Assert.IsFalse(ColorSchemeMap.TryGetSlot(index, out _));
        Assert.IsFalse(ColorSchemeMap.TryGetSchemeColor(index, out _));
    }

    [TestMethod]
    public void TryGetIndex_DerivedAccents_HaveNoIndex()
    {
        foreach (ThemeColorSlot slot in new[] { ThemeColorSlot.Accent3, ThemeColorSlot.Accent4, ThemeColorSlot.Accent5, ThemeColorSlot.Accent6 })
        {
            Assert.IsFalse(ColorSchemeMap.TryGetIndex(slot, out _), slot.ToString());
        }
    }

    [TestMethod]
    [DataRow("F3F2F1 121110 E3E2E1 222120 C04140 51C050 C2A1A0 B1C2B0", "F8F7F7 0E0D0C DCB0AF 49AE48")]
    [DataRow("B0A090 604020 E3E2E1 222120 F06030 2080E0 C2A1A0 B1C2B0", "D4CDC6 51351A F6B6AD 1C73CB")]
    public void Apply_Scheme_GivesTheColorsOfPowerPoint(string scheme, string derived)
    {
        var theme = new Theme();

        ThemeSynthesis.Apply(theme, Scheme(scheme), "Design", null, null);

        string[] colors = scheme.Split(' ');
        ThemeColorSlot[] slots = [ThemeColorSlot.Light1, ThemeColorSlot.Dark1, ThemeColorSlot.Light2, ThemeColorSlot.Dark2, ThemeColorSlot.Accent1, ThemeColorSlot.Accent2, ThemeColorSlot.Hyperlink, ThemeColorSlot.FollowedHyperlink];
        for (int i = 0; i < slots.Length; i++)
        {
            Assert.AreEqual(Color(colors[i]), theme.Colors[slots[i]].Srgb, slots[i].ToString());
        }

        Rgb24[] accents = [theme.Colors.Accent3.Srgb, theme.Colors.Accent4.Srgb, theme.Colors.Accent5.Srgb, theme.Colors.Accent6.Srgb];
        CollectionAssert.AreEqual(derived.Split(' ').Select(Color).ToArray(), accents);
    }

    [TestMethod]
    public void Apply_Typefaces_BecomeTheMajorAndMinorFont()
    {
        var theme = new Theme();

        ThemeSynthesis.Apply(theme, Scheme("FFFFFF 000000 808080 000000 BBE0E3 333399 009999 99CC00"), "Pulse", "Georgia", "Verdana");

        Assert.AreEqual("Georgia", theme.Fonts.Major.Latin.Typeface);
        Assert.AreEqual("Verdana", theme.Fonts.Minor.Latin.Typeface);
        Assert.AreEqual("Pulse", theme.Name);
    }

    [TestMethod]
    public void Apply_MasterWithoutName_IsTheOfficeTheme()
    {
        var theme = new Theme();

        ThemeSynthesis.Apply(theme, Scheme("FFFFFF 000000 808080 000000 BBE0E3 333399 009999 99CC00"), null, null, null);

        Assert.AreEqual("Office Theme", theme.Name);
    }

    [TestMethod]
    public void Read_Atom_KeepsTheOrderRedGreenBlue()
    {
        byte[] atom = new byte[PptColorScheme.AtomLength];
        atom[16] = 0x11;
        atom[17] = 0x22;
        atom[18] = 0x33;

        var scheme = PptColorScheme.Read(new System.Buffers.ReadOnlySequence<byte>(atom));

        Assert.AreEqual(new Rgb24(0x11, 0x22, 0x33), scheme[4]);
        Assert.AreEqual(scheme, PptColorScheme.Read(new System.Buffers.ReadOnlySequence<byte>(atom)));
    }

    internal static PptColorScheme Scheme(string colors)
    {
        return new PptColorScheme([.. colors.Split(' ').Select(Color)]);
    }

    private static Rgb24 Color(string hex)
    {
        uint value = uint.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new Rgb24((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }
}
