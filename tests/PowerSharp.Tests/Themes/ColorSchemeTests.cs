// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>
/// Tests of the theme and color scheme model: the twelve slots by property and by index, the rejection of scheme colors, system
/// colors that keep <c>lastClr</c>, and deep, independent copies (T08.01.01, FR-THM-001, FR-THM-002, FR-THM-020 to FR-THM-023).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-001")]
[Requirement("FR-THM-002")]
[Requirement("FR-THM-020")]
[Requirement("FR-THM-021")]
[Requirement("FR-THM-022")]
[Requirement("FR-THM-023")]
public sealed class ColorSchemeTests
{
    private const string Ns = "urn:test:theme";

    /// <summary>The slots in the order of <c>ST_ColorSchemeIndex</c> and <c>a:clrScheme</c>, with the token of each, written out here.</summary>
    private static readonly (ThemeColorSlot Slot, string Token, string Property)[] s_slots =
    [
        (ThemeColorSlot.Dark1, "dk1", "Dark1"),
        (ThemeColorSlot.Light1, "lt1", "Light1"),
        (ThemeColorSlot.Dark2, "dk2", "Dark2"),
        (ThemeColorSlot.Light2, "lt2", "Light2"),
        (ThemeColorSlot.Accent1, "accent1", "Accent1"),
        (ThemeColorSlot.Accent2, "accent2", "Accent2"),
        (ThemeColorSlot.Accent3, "accent3", "Accent3"),
        (ThemeColorSlot.Accent4, "accent4", "Accent4"),
        (ThemeColorSlot.Accent5, "accent5", "Accent5"),
        (ThemeColorSlot.Accent6, "accent6", "Accent6"),
        (ThemeColorSlot.Hyperlink, "hlink", "Hyperlink"),
        (ThemeColorSlot.FollowedHyperlink, "folHlink", "FollowedHyperlink"),
    ];

    // ---- Slots ----

    [TestMethod]
    public void ThemeColorSlot_HasTheTwelveSchemaMembersInOrder()
    {
        Assert.HasCount(12, Enum.GetValues<ThemeColorSlot>());
        for (int i = 0; i < s_slots.Length; i++)
        {
            Assert.AreEqual(i, (int)s_slots[i].Slot, s_slots[i].Token);
            Assert.AreEqual(s_slots[i].Property, s_slots[i].Slot.ToString());
        }
    }

    [TestMethod]
    public void NewScheme_HasAllTwelveSlotsAndNoSchemeColor()
    {
        var scheme = new ColorScheme();

        Assert.AreEqual(string.Empty, scheme.Name);
        Assert.IsNull(scheme.Parent);
        foreach ((ThemeColorSlot slot, string token, _) in s_slots)
        {
            ColorSpec color = scheme[slot];
            Assert.IsNotNull(color, token);
            Assert.AreNotEqual(ColorKind.Scheme, color.Kind, token);
            Assert.AreNotEqual(ColorKind.Unknown, color.Kind, token);
        }

        // The first two slots are the system colors that a theme usually declares, with the last color that a viewer shows.
        Assert.AreEqual(ColorKind.System, scheme.Dark1.Kind);
        Assert.AreEqual(SystemColor.WindowText, scheme.Dark1.System);
        Assert.AreEqual(new Rgb24(0, 0, 0), scheme.Dark1.LastColor);
        Assert.AreEqual(ColorKind.System, scheme.Light1.Kind);
        Assert.AreEqual(SystemColor.Window, scheme.Light1.System);
        Assert.AreEqual(new Rgb24(255, 255, 255), scheme.Light1.LastColor);
    }

    [TestMethod]
    public void EverySlot_IsReadAndWrittenByIndexerAndByTheMatchingProperty()
    {
        for (int index = 0; index < s_slots.Length; index++)
        {
            // By index: the other eleven slots keep their values.
            var byIndex = new ColorScheme();
            var untouched = new ColorScheme();
            var value = ColorSpec.FromSrgb((byte)(index + 1), (byte)(0x10 + index), 0xAB);
            byIndex[s_slots[index].Slot] = value;

            for (int other = 0; other < s_slots.Length; other++)
            {
                ThemeColorSlot slot = s_slots[other].Slot;
                if (other == index)
                {
                    Assert.AreSame(value, byIndex[slot], s_slots[index].Token);
                    Assert.AreSame(value, GetByProperty(byIndex, s_slots[index].Property), s_slots[index].Token);
                }
                else
                {
                    Assert.AreEqual(untouched[slot], byIndex[slot], s_slots[other].Token);
                }
            }

            // By property: the indexer sees the same color.
            var byProperty = new ColorScheme();
            var second = ColorSpec.FromSrgb(0xE0, (byte)index, (byte)(0x40 + index));
            SetByProperty(byProperty, s_slots[index].Property, second);
            Assert.AreSame(second, byProperty[s_slots[index].Slot], s_slots[index].Token);
        }
    }

    [TestMethod]
    public void Setter_AcceptsEveryModelExceptScheme()
    {
        var scheme = new ColorScheme();
        ColorSpec[] accepted =
        [
            ColorSpec.FromSrgb(0x12, 0x34, 0x56),
            ColorSpec.FromScRgb(Ratio.FromPercent(10), Ratio.FromPercent(20), Ratio.FromPercent(30)),
            ColorSpec.FromHsl(Angle.FromDegrees(120), Ratio.FromPercent(50), Ratio.FromPercent(40)),
            ColorSpec.FromSystem(SystemColor.WindowText, new Rgb24(1, 2, 3)),
            ColorSpec.FromPreset(PresetColor.Red),
            ColorSpec.FromUnknown("not-a-color"),
            ColorSpec.FromSrgb(0x12, 0x34, 0x56).Lighter(Ratio.FromPercent(40)),
        ];

        foreach (ColorSpec color in accepted)
        {
            scheme[ThemeColorSlot.Accent3] = color;

            Assert.AreSame(color, scheme.Accent3, color.ToString());
        }
    }

    [TestMethod]
    public void Setter_RejectsSchemeColorsOnEverySlotAndKeepsTheOldValue()
    {
        ColorSpec[] rejected =
        [
            ColorSpec.FromScheme(SchemeColor.Accent1),
            ColorSpec.FromScheme(SchemeColor.Dark1),
            ColorSpec.FromScheme(SchemeColor.PlaceholderColor),
            ColorSpec.FromScheme(SchemeColor.Text1).Darker(Ratio.FromPercent(25)),
            ColorSpec.FromUnknownToken(ColorKind.Scheme, "accent9"),
        ];

        foreach ((ThemeColorSlot slot, string token, string property) in s_slots)
        {
            var scheme = new ColorScheme();
            ColorSpec before = scheme[slot];
            foreach (ColorSpec color in rejected)
            {
                Assert.ThrowsExactly<ArgumentException>(() => scheme[slot] = color, token);
                Assert.ThrowsExactly<ArgumentException>(() => SetByProperty(scheme, property, color), token);
                Assert.AreSame(before, scheme[slot], token);
            }
        }
    }

    [TestMethod]
    public void Setter_RejectsNullAndUndefinedSlots()
    {
        var scheme = new ColorScheme();

        Assert.ThrowsExactly<ArgumentNullException>(() => scheme[ThemeColorSlot.Dark2] = null!);
        Assert.ThrowsExactly<ArgumentNullException>(() => scheme.Hyperlink = null!);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = scheme[(ThemeColorSlot)12]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = scheme[(ThemeColorSlot)(-1)]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => scheme[(ThemeColorSlot)12] = ColorSpec.FromSrgb(1, 2, 3));
        Assert.ThrowsExactly<ArgumentNullException>(() => scheme.Name = null!);
    }

    [TestMethod]
    public void Name_IsKeptAsGiven()
    {
        var scheme = new ColorScheme { Name = "  Mixed Case \u00e9  " };

        Assert.AreEqual("  Mixed Case \u00e9  ", scheme.Name);
    }

    // ---- System colors ----

    [TestMethod]
    public void SystemColorSlot_KeepsLastClrAndResolvesByPolicy()
    {
        var scheme = new ColorScheme();
        scheme.Dark1 = ColorSpec.FromSystem(SystemColor.WindowText, new Rgb24(0x33, 0x66, 0x99));
        scheme.Light1 = ColorSpec.FromSystem(SystemColor.Window);

        Assert.AreEqual(new Rgb24(0x33, 0x66, 0x99), scheme.Dark1.LastColor);
        Assert.IsNull(scheme.Light1.LastColor);

        // Default policy (FR-THM-022): prefer lastClr.
        ColorF preferred = ColorResolver.Resolve(scheme.Dark1, new SchemeContext(scheme, SystemColorPolicy.Default));
        AssertColor(0x33, 0x66, 0x99, preferred);

        // Ignoring lastClr uses the override of the policy instead.
        var policy = new SystemColorPolicy(false, new Dictionary<SystemColor, Rgb24> { [SystemColor.WindowText] = new Rgb24(0x10, 0x20, 0x30) });
        ColorF overridden = ColorResolver.Resolve(scheme.Dark1, new SchemeContext(scheme, policy));
        AssertColor(0x10, 0x20, 0x30, overridden);

        // A system color without lastClr resolves from the table: Window is white.
        ColorF window = ColorResolver.Resolve(scheme.Light1, new SchemeContext(scheme, SystemColorPolicy.Default));
        AssertColor(0xFF, 0xFF, 0xFF, window);
    }

    // ---- CopyFrom ----

    [TestMethod]
    public void CopyFrom_CopiesNameAndAllTwelveSlots()
    {
        var source = new ColorScheme { Name = "Source" };
        for (int i = 0; i < s_slots.Length; i++)
        {
            source[s_slots[i].Slot] = ColorSpec.FromSrgb((byte)(i * 20), (byte)(255 - i * 20), (byte)(i + 100));
        }

        var target = new ColorScheme { Name = "Target" };
        target.CopyFrom(source);

        Assert.AreEqual("Source", target.Name);
        foreach ((ThemeColorSlot slot, string token, _) in s_slots)
        {
            Assert.AreEqual(source[slot], target[slot], token);
        }

        // The copy is independent: later changes to either side do not reach the other.
        target.Accent1 = ColorSpec.FromSrgb(1, 1, 1);
        source.Accent2 = ColorSpec.FromSrgb(2, 2, 2);
        Assert.AreNotEqual(source.Accent1, target.Accent1);
        Assert.AreNotEqual(source.Accent2, target.Accent2);
    }

    [TestMethod]
    public void CopyFrom_RejectsNullAndAcceptsItself()
    {
        var scheme = new ColorScheme { Name = "Self" };
        ColorSpec accent = scheme.Accent4;

        scheme.CopyFrom(scheme);

        Assert.AreSame(accent, scheme.Accent4);
        Assert.AreEqual("Self", scheme.Name);
        Assert.ThrowsExactly<ArgumentNullException>(() => scheme.CopyFrom(null!));
    }

    [TestMethod]
    public void CopyFrom_LeavesThePreservedContentOfBothSchemesAlone()
    {
        var source = new ColorScheme();
        source.Preserved.Add(Element("fromSource"));
        var target = new ColorScheme();
        target.Preserved.Add(Element("fromTarget"));

        target.CopyFrom(source);

        Assert.HasCount(1, target.Preserved);
        Assert.AreEqual("fromTarget", target.Preserved[0].LocalName);
        Assert.HasCount(1, source.Preserved);
    }

    // ---- Clone ----

    [TestMethod]
    public void SchemeClone_IsDetachedAndIndependent()
    {
        var theme = new Theme();
        ColorScheme original = theme.Colors;
        original.Name = "Original";
        original.Accent5 = ColorSpec.FromSrgb(0xAA, 0xBB, 0xCC);
        original.Preserved.Add(Element("ext"));

        ColorScheme copy = original.Clone();

        Assert.AreNotSame(original, copy);
        Assert.IsNull(copy.Parent);
        Assert.AreSame(theme, original.Parent);
        Assert.AreEqual("Original", copy.Name);
        foreach ((ThemeColorSlot slot, string token, _) in s_slots)
        {
            Assert.AreEqual(original[slot], copy[slot], token);
        }

        Assert.HasCount(1, copy.Preserved);
        Assert.AreEqual("ext", copy.Preserved[0].LocalName);

        copy.Name = "Copy";
        copy.Accent5 = ColorSpec.FromSrgb(1, 2, 3);
        copy.Preserved.Add(Element("more"));
        original.Dark2 = ColorSpec.FromSrgb(9, 9, 9);

        Assert.AreEqual("Original", original.Name);
        Assert.AreEqual(ColorSpec.FromSrgb(0xAA, 0xBB, 0xCC), original.Accent5);
        Assert.HasCount(1, original.Preserved);
        Assert.AreNotEqual(original.Dark2, copy.Dark2);
    }

    // ---- Theme ----

    [TestMethod]
    public void NewTheme_OwnsItsColorSchemeForLife()
    {
        var theme = new Theme();

        Assert.AreEqual(string.Empty, theme.Name);
        Assert.IsNotNull(theme.Colors);
        ColorScheme first = theme.Colors;
        Assert.AreSame(first, theme.Colors, "the color scheme is created once");
        Assert.AreSame(theme, theme.Colors.Parent);
        Assert.IsNull(theme.Parent);
        Assert.IsNull(typeof(Theme).GetProperty(nameof(Theme.Colors))!.GetSetMethod(nonPublic: true));
        Assert.ThrowsExactly<ArgumentNullException>(() => theme.Name = null!);

        theme.Name = "Quarterly";
        Assert.AreEqual("Quarterly", theme.Name);
    }

    [TestMethod]
    public void ThemeClone_DeepCopiesEveryComponentAndPreservedContent()
    {
        var original = new Theme { Name = "Original" };
        original.Colors.Name = "Colors";
        original.Colors.Hyperlink = ColorSpec.FromSrgb(0x01, 0x02, 0x03);
        original.Colors.Preserved.Add(Element("schemeExt"));
        original.Preserved.Add(Element("themeExt"));

        Theme copy = original.Clone();

        Assert.AreNotSame(original, copy);
        Assert.IsNull(copy.Parent);
        Assert.AreEqual("Original", copy.Name);
        Assert.AreNotSame(original.Colors, copy.Colors);
        Assert.AreSame(copy, copy.Colors.Parent);
        Assert.AreSame(original, original.Colors.Parent);
        Assert.AreEqual("Colors", copy.Colors.Name);
        foreach ((ThemeColorSlot slot, string token, _) in s_slots)
        {
            Assert.AreEqual(original.Colors[slot], copy.Colors[slot], token);
        }

        Assert.HasCount(1, copy.Preserved);
        Assert.AreEqual("themeExt", copy.Preserved[0].LocalName);
        Assert.HasCount(1, copy.Colors.Preserved);
        Assert.AreEqual("schemeExt", copy.Colors.Preserved[0].LocalName);

        // Independence in both directions.
        copy.Name = "Copy";
        copy.Colors.Hyperlink = ColorSpec.FromSrgb(0xFF, 0xFF, 0xFF);
        copy.Colors.Preserved.Add(Element("added"));
        copy.Preserved.Add(Element("added"));
        original.Colors.Accent6 = ColorSpec.FromSrgb(0x77, 0x77, 0x77);

        Assert.AreEqual("Original", original.Name);
        Assert.AreEqual(ColorSpec.FromSrgb(0x01, 0x02, 0x03), original.Colors.Hyperlink);
        Assert.HasCount(1, original.Colors.Preserved);
        Assert.HasCount(1, original.Preserved);
        Assert.AreNotEqual(original.Colors.Accent6, copy.Colors.Accent6);
    }

    [TestMethod]
    public void ThemeClone_OfADefaultThemeEqualsTheDefaultColors()
    {
        Theme copy = new Theme().Clone();
        var fresh = new ColorScheme();

        foreach ((ThemeColorSlot slot, string token, _) in s_slots)
        {
            Assert.AreEqual(fresh[slot], copy.Colors[slot], token);
        }

        Assert.AreEqual(0, copy.Preserved.Count);
        Assert.IsFalse(copy.HasPreserved);
    }

    // ---- Helpers ----

    private static PreservedPayload Element(string name)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            Ns,
            name,
            "<x:" + name + " xmlns:x=\"" + Ns + "\"/>",
            "x");
    }

    private static ColorSpec GetByProperty(ColorScheme scheme, string property)
    {
        return property switch
        {
            "Dark1" => scheme.Dark1,
            "Light1" => scheme.Light1,
            "Dark2" => scheme.Dark2,
            "Light2" => scheme.Light2,
            "Accent1" => scheme.Accent1,
            "Accent2" => scheme.Accent2,
            "Accent3" => scheme.Accent3,
            "Accent4" => scheme.Accent4,
            "Accent5" => scheme.Accent5,
            "Accent6" => scheme.Accent6,
            "Hyperlink" => scheme.Hyperlink,
            "FollowedHyperlink" => scheme.FollowedHyperlink,
            _ => throw new ArgumentOutOfRangeException(nameof(property), property, null),
        };
    }

    private static void SetByProperty(ColorScheme scheme, string property, ColorSpec value)
    {
        switch (property)
        {
            case "Dark1": scheme.Dark1 = value; break;
            case "Light1": scheme.Light1 = value; break;
            case "Dark2": scheme.Dark2 = value; break;
            case "Light2": scheme.Light2 = value; break;
            case "Accent1": scheme.Accent1 = value; break;
            case "Accent2": scheme.Accent2 = value; break;
            case "Accent3": scheme.Accent3 = value; break;
            case "Accent4": scheme.Accent4 = value; break;
            case "Accent5": scheme.Accent5 = value; break;
            case "Accent6": scheme.Accent6 = value; break;
            case "Hyperlink": scheme.Hyperlink = value; break;
            case "FollowedHyperlink": scheme.FollowedHyperlink = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(property), property, null);
        }
    }

    private static void AssertColor(byte r, byte g, byte b, ColorF actual)
    {
        const float Tolerance = 0.5f / 255f;
        Assert.AreEqual(r / 255f, actual.R, Tolerance);
        Assert.AreEqual(g / 255f, actual.G, Tolerance);
        Assert.AreEqual(b / 255f, actual.B, Tolerance);
        Assert.AreEqual(1f, actual.A, 1e-6f);
    }

    /// <summary>A test color context that answers scheme slots from a color scheme by the default color map (bg1 is lt1, tx1 is dk1, ...).</summary>
    private sealed class SchemeContext : IColorContext
    {
        private readonly ColorScheme _scheme;

        public SchemeContext(ColorScheme scheme, SystemColorPolicy policy)
        {
            _scheme = scheme;
            SystemColors = policy;
        }

        public SystemColorPolicy SystemColors { get; }

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return slot switch
            {
                SchemeColor.Dark1 or SchemeColor.Text1 => _scheme.Dark1,
                SchemeColor.Light1 or SchemeColor.Background1 => _scheme.Light1,
                SchemeColor.Dark2 or SchemeColor.Text2 => _scheme.Dark2,
                SchemeColor.Light2 or SchemeColor.Background2 => _scheme.Light2,
                SchemeColor.Accent1 => _scheme.Accent1,
                _ => null,
            };
        }
    }
}
