// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>
/// Tests of the other components of a theme: the format scheme with its four style lists held as preserved XML, the object defaults,
/// the extra color schemes, the custom colors and the theme family, with the rule that editing a theme clears its family
/// (T08.01.03, FR-THM-005, FR-THM-064, FR-THM-080, FR-THM-082, FR-THM-083, INV-THM-3).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-002")]
[Requirement("FR-THM-005")]
[Requirement("FR-THM-064")]
[Requirement("FR-THM-080")]
[Requirement("FR-THM-082")]
[Requirement("FR-THM-083")]
public sealed class ThemeComponentsTests
{
    private const string Ns = "urn:test:theme";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private static readonly Guid s_familyId = new("11111111-2222-3333-4444-555555555555");
    private static readonly Guid s_variantId = new("66666666-7777-8888-9999-aaaaaaaaaaaa");

    /// <summary>The four lists of a format scheme, each with the members that read and change it.</summary>
    private static readonly ListAccess[] s_lists =
    [
        new("fill", s => s.Entries(FormatStyleList.Fill), (s, i, e) => s.SetEntry(FormatStyleList.Fill, i, e), (s, e) => s.AddEntry(FormatStyleList.Fill, e), (s, i) => s.RemoveFillStyleAt(i)),
        new("line", s => s.Entries(FormatStyleList.Line), (s, i, e) => s.SetEntry(FormatStyleList.Line, i, e), (s, e) => s.AddEntry(FormatStyleList.Line, e), (s, i) => s.RemoveLineStyleAt(i)),
        new("effect", s => s.Entries(FormatStyleList.Effect), (s, i, e) => s.SetEntry(FormatStyleList.Effect, i, e), (s, e) => s.AddEntry(FormatStyleList.Effect, e), (s, i) => s.RemoveEffectStyleAt(i)),
        new("background", s => s.Entries(FormatStyleList.BackgroundFill), (s, i, e) => s.SetEntry(FormatStyleList.BackgroundFill, i, e), (s, e) => s.AddEntry(FormatStyleList.BackgroundFill, e), (s, i) => s.RemoveBackgroundFillStyleAt(i)),
    ];

    // ---- Format scheme ----

    [TestMethod]
    public void NewFormatScheme_HasThreeEntriesPerListThatUsePlaceholderColors()
    {
        var scheme = new FormatScheme();

        Assert.AreEqual(string.Empty, scheme.Name);
        foreach (ListAccess list in s_lists)
        {
            IReadOnlyList<PreservedPayload> entries = list.Entries(scheme);
            Assert.HasCount(3, entries, list.Name);
            foreach (PreservedPayload entry in entries)
            {
                Assert.AreEqual(PreservedFormat.Ooxml, entry.Format, list.Name);
                Assert.AreEqual(PreservedKind.Element, entry.Kind, list.Name);
                Assert.AreEqual(A, entry.NamespaceUri, list.Name);
            }
        }

        // Fills and background fills are solid fills of the placeholder color, kept unresolved (FR-THM-063).
        foreach (PreservedPayload entry in scheme.Entries(FormatStyleList.Fill).Concat(scheme.Entries(FormatStyleList.BackgroundFill)))
        {
            Assert.AreEqual("solidFill", entry.LocalName);
            Assert.Contains("<a:schemeClr val=\"phClr\"/>", entry.Text!);
        }

        // Lines of half a point, one point and one and a half points (6350, 12700 and 19050 EMU).
        Assert.Contains("w=\"6350\"", scheme.Entries(FormatStyleList.Line)[0].Text!);
        Assert.Contains("w=\"12700\"", scheme.Entries(FormatStyleList.Line)[1].Text!);
        Assert.Contains("w=\"19050\"", scheme.Entries(FormatStyleList.Line)[2].Text!);
        foreach (PreservedPayload entry in scheme.Entries(FormatStyleList.Line))
        {
            Assert.AreEqual("ln", entry.LocalName);
            Assert.Contains("phClr", entry.Text!);
        }

        foreach (PreservedPayload entry in scheme.Entries(FormatStyleList.Effect))
        {
            Assert.AreEqual("effectStyle", entry.LocalName);
        }
    }

    [TestMethod]
    public void FormatScheme_NameIsKeptAsGivenAndRejectsNull()
    {
        var scheme = new FormatScheme { Name = " Scheme 1 " };

        Assert.AreEqual(" Scheme 1 ", scheme.Name);
        Assert.ThrowsExactly<ArgumentNullException>(() => scheme.Name = null!);
    }

    [TestMethod]
    public void FormatScheme_SetAddAndRemove_WorkPerListAndKeepOrder()
    {
        foreach (ListAccess list in s_lists)
        {
            var scheme = new FormatScheme();
            PreservedPayload replacement = Entry("custom", "<a:custom xmlns:a=\"" + A + "\"/>");
            PreservedPayload extra = Entry("extra", "<a:extra xmlns:a=\"" + A + "\"/>");
            PreservedPayload second = list.Entries(scheme)[1];
            PreservedPayload third = list.Entries(scheme)[2];

            list.Set(scheme, 0, replacement);
            list.Add(scheme, extra);

            Assert.HasCount(4, list.Entries(scheme), list.Name);
            Assert.AreSame(replacement, list.Entries(scheme)[0], list.Name);
            Assert.AreSame(second, list.Entries(scheme)[1], list.Name);
            Assert.AreSame(third, list.Entries(scheme)[2], list.Name);
            Assert.AreSame(extra, list.Entries(scheme)[3], list.Name);

            list.RemoveAt(scheme, 1);

            Assert.HasCount(3, list.Entries(scheme), list.Name);
            Assert.AreSame(replacement, list.Entries(scheme)[0], list.Name);
            Assert.AreSame(third, list.Entries(scheme)[1], list.Name);
            Assert.AreSame(extra, list.Entries(scheme)[2], list.Name);
        }
    }

    [TestMethod]
    public void FormatScheme_ListsAreIndependentOfEachOther()
    {
        var scheme = new FormatScheme();
        PreservedPayload entry = Entry("onlyHere", "<a:onlyHere xmlns:a=\"" + A + "\"/>");

        scheme.AddEntry(FormatStyleList.Effect, entry);

        Assert.HasCount(4, scheme.Entries(FormatStyleList.Effect));
        Assert.HasCount(3, scheme.Entries(FormatStyleList.Fill));
        Assert.HasCount(3, scheme.Entries(FormatStyleList.Line));
        Assert.HasCount(3, scheme.Entries(FormatStyleList.BackgroundFill));
    }

    [TestMethod]
    public void FormatScheme_RemovingBelowThree_ThrowsAndChangesNothing()
    {
        foreach (ListAccess list in s_lists)
        {
            var scheme = new FormatScheme();
            PreservedPayload[] before = [.. list.Entries(scheme)];

            InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => list.RemoveAt(scheme, 0), list.Name);

            Assert.Contains("three", exception.Message, list.Name);
            CollectionAssert.AreEqual(before, list.Entries(scheme).ToArray(), list.Name);

            // With a fourth entry one can be removed, and then the list is at its floor again.
            list.Add(scheme, Entry("four", "<a:four xmlns:a=\"" + A + "\"/>"));
            list.RemoveAt(scheme, 3);
            Assert.HasCount(3, list.Entries(scheme), list.Name);
            Assert.ThrowsExactly<InvalidOperationException>(() => list.RemoveAt(scheme, 2), list.Name);
        }
    }

    [TestMethod]
    public void FormatScheme_ListsReadWithFewerThanThreeEntries_AreKeptAsRead()
    {
        var scheme = new FormatScheme();

        scheme.ClearStylesForRead();
        scheme.AddLoadedStyle(FormatStyleList.Fill, Entry("solidFill", "<a:solidFill xmlns:a=\"" + A + "\"/>"), null);
        scheme.AddLoadedStyle(FormatStyleList.Fill, Entry("noFill", "<a:noFill xmlns:a=\"" + A + "\"/>"), null);
        scheme.AddLoadedStyle(FormatStyleList.Line, Entry("ln", "<a:ln xmlns:a=\"" + A + "\"/>"), null);

        Assert.HasCount(2, scheme.Entries(FormatStyleList.Fill));
        Assert.HasCount(1, scheme.Entries(FormatStyleList.Line));
        Assert.IsEmpty(scheme.Entries(FormatStyleList.Effect));
        Assert.IsEmpty(scheme.Entries(FormatStyleList.BackgroundFill));
        Assert.AreEqual("noFill", scheme.Entries(FormatStyleList.Fill)[1].LocalName);
        Assert.ThrowsExactly<InvalidOperationException>(() => scheme.RemoveFillStyleAt(0));
        Assert.HasCount(2, scheme.Entries(FormatStyleList.Fill));
    }

    [TestMethod]
    public void FormatScheme_RejectsEntriesThatAreNotOoxmlElements()
    {
        var scheme = new FormatScheme();
        var record = PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, "RT_Test", [1, 2, 3]);
        var odf = PreservedPayload.CreateXml(PreservedFormat.Odf, PreservedKind.Element, PreservedAnchor.PartLevel, null, "x", "<x/>");
        var attribute = PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Attribute, PreservedAnchor.Attributes, null, "a", "v");

        foreach (ListAccess list in s_lists)
        {
            Assert.ThrowsExactly<ArgumentNullException>(() => list.Add(scheme, null!), list.Name);
            Assert.ThrowsExactly<ArgumentNullException>(() => list.Set(scheme, 0, null!), list.Name);
            foreach (PreservedPayload bad in new[] { record, odf, attribute })
            {
                Assert.ThrowsExactly<ArgumentException>(() => list.Add(scheme, bad), list.Name);
                Assert.ThrowsExactly<ArgumentException>(() => list.Set(scheme, 0, bad), list.Name);
            }

            Assert.HasCount(3, list.Entries(scheme), list.Name);
        }
    }

    [TestMethod]
    public void FormatScheme_IndexesOutOfRange_Throw()
    {
        var scheme = new FormatScheme();
        PreservedPayload entry = Entry("e", "<a:e xmlns:a=\"" + A + "\"/>");

        foreach (ListAccess list in s_lists)
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => list.Set(scheme, -1, entry), list.Name);
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => list.Set(scheme, 3, entry), list.Name);
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => list.RemoveAt(scheme, -1), list.Name);
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => list.RemoveAt(scheme, 3), list.Name);
        }
    }

    [TestMethod]
    public void FormatScheme_AddBeyondTheLimit_ThrowsAndChangesNothing()
    {
        foreach (ListAccess list in s_lists)
        {
            var scheme = new FormatScheme { MaxStylesPerList = 4 };
            PreservedPayload entry = Entry("e", "<a:e xmlns:a=\"" + A + "\"/>");
            list.Add(scheme, entry);

            ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
                () => list.Add(scheme, entry),
                list.Name);

            Assert.AreEqual(LimitIds.MaxFormatStylesPerList, exception.LimitId, list.Name);
            Assert.HasCount(4, list.Entries(scheme), list.Name);
        }
    }

    [TestMethod]
    public void FormatScheme_EntriesKeepTheirExactTextWithUnresolvedPlaceholderColors()
    {
        var scheme = new FormatScheme();
        const string Text = "<a:gradFill xmlns:a=\"" + A + "\" rotWithShape=\"1\"><a:gsLst><a:gs pos=\"0\"><a:schemeClr val=\"phClr\"><a:tint val=\"50000\"/></a:schemeClr></a:gs></a:gsLst></a:gradFill>";

        scheme.SetEntry(FormatStyleList.Fill, 1, Entry("gradFill", Text));

        Assert.AreEqual(Text, scheme.Entries(FormatStyleList.Fill)[1].Text);
        Assert.AreEqual("gradFill", scheme.Entries(FormatStyleList.Fill)[1].LocalName);
    }

    [TestMethod]
    public void FormatScheme_Clone_IsDetachedAndIndependent()
    {
        var original = new FormatScheme { Name = "Original" };
        PreservedPayload custom = Entry("custom", "<a:custom xmlns:a=\"" + A + "\"/>");
        original.SetEntry(FormatStyleList.Line, 2, custom);
        original.AddEntry(FormatStyleList.Effect, custom);
        original.Preserved.Add(Element("fmtExt"));

        FormatScheme copy = original.Clone();

        Assert.IsNull(copy.Parent);
        Assert.AreEqual("Original", copy.Name);
        Assert.HasCount(3, copy.Entries(FormatStyleList.Fill));
        Assert.HasCount(3, copy.Entries(FormatStyleList.Line));
        Assert.HasCount(4, copy.Entries(FormatStyleList.Effect));
        Assert.HasCount(3, copy.Entries(FormatStyleList.BackgroundFill));
        Assert.AreSame(custom, copy.Entries(FormatStyleList.Line)[2]);
        Assert.HasCount(1, copy.Preserved);
        Assert.AreEqual("fmtExt", copy.Preserved[0].LocalName);

        copy.Name = "Copy";
        copy.AddEntry(FormatStyleList.Fill, custom);
        copy.RemoveEffectStyleAt(0);
        original.SetEntry(FormatStyleList.BackgroundFill, 0, custom);

        Assert.AreEqual("Original", original.Name);
        Assert.HasCount(3, original.Entries(FormatStyleList.Fill));
        Assert.HasCount(4, original.Entries(FormatStyleList.Effect));
        Assert.AreNotSame(custom, copy.Entries(FormatStyleList.BackgroundFill)[0]);
    }

    // ---- Object defaults ----

    [TestMethod]
    public void NewObjectDefaults_DeclareNothing()
    {
        var defaults = new ObjectDefaults();

        Assert.IsNull(defaults.Shape);
        Assert.IsNull(defaults.Line);
        Assert.IsNull(defaults.Text);
        Assert.IsNull(defaults.Parent);
    }

    [TestMethod]
    public void ObjectDefaults_HoldTheThreeDefaultsAsGivenIncludingTheTransform()
    {
        var defaults = new ObjectDefaults();
        const string ShapeText = "<a:spDef xmlns:a=\"" + A + "\"><a:spPr><a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm></a:spPr></a:spDef>";
        PreservedPayload payload = Entry("spDef", ShapeText);
        var shape = ShapeDefaults.FromPayload(payload);
        var line = new ShapeDefaults();
        var text = new ShapeDefaults();

        defaults.Shape = shape;
        defaults.Line = line;
        defaults.Text = text;

        Assert.AreSame(shape, defaults.Shape);
        Assert.AreSame(line, defaults.Line);
        Assert.AreSame(text, defaults.Text);
        Assert.AreSame(payload, defaults.Shape.ToPayload("spDef"));
        Assert.AreEqual("lnDef", defaults.Line.ToPayload("lnDef").LocalName);

        defaults.Line = null;
        Assert.IsNull(defaults.Line);
        Assert.IsNull(line.Parent);
        Assert.AreSame(shape, defaults.Shape);
    }

    [TestMethod]
    public void ObjectDefaults_RejectADefaultThatAnotherNodeOwnsAndPayloadsThatAreNoDefault()
    {
        var owner = new ObjectDefaults { Shape = new ShapeDefaults() };
        var defaults = new ObjectDefaults();
        var foreign = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.PartLevel, Ns, "spDef", "<x:spDef xmlns:x=\"" + Ns + "\"/>", "x");
        var record = PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, "spDef", [1]);

        Assert.ThrowsExactly<InvalidOperationException>(() => defaults.Shape = owner.Shape);
        Assert.ThrowsExactly<ArgumentException>(() => ShapeDefaults.FromPayload(foreign));
        Assert.ThrowsExactly<ArgumentException>(() => ShapeDefaults.FromPayload(record));
        Assert.IsNull(defaults.Shape);
    }

    [TestMethod]
    public void ObjectDefaults_Clone_IsDetachedAndKeepsDefaultsAndPreservedContent()
    {
        var original = new ObjectDefaults();
        PreservedPayload payload = Entry("spDef", "<a:spDef xmlns:a=\"" + A + "\"/>");
        original.Shape = ShapeDefaults.FromPayload(payload);
        original.Preserved.Add(Element("defaultsExt"));

        ObjectDefaults copy = original.Clone();
        copy.Text = new ShapeDefaults();

        Assert.IsNull(copy.Parent);
        Assert.AreNotSame(original.Shape, copy.Shape);
        Assert.AreSame(payload, copy.Shape!.ToPayload("spDef"));
        Assert.IsNull(original.Text);
        Assert.HasCount(1, copy.Preserved);
        Assert.AreEqual("defaultsExt", copy.Preserved[0].LocalName);
    }

    // ---- Extra color schemes ----

    [TestMethod]
    public void NewTheme_HasNoExtraColorSchemes()
    {
        var theme = new Theme();

        Assert.IsEmpty(theme.ExtraColorSchemes);
        Assert.IsNull(theme.ExtraColorSchemes.FindByName("anything"));
    }

    [TestMethod]
    public void ExtraColorSchemes_AddKeepsOrderAndTakesTheNameOfTheColorScheme()
    {
        var theme = new Theme();
        var dark = new ColorScheme { Name = "Dark", Dark1 = ColorSpec.FromSrgb(0x10, 0x20, 0x30) };
        var light = new ColorScheme { Name = "Light" };

        ExtraColorScheme first = theme.ExtraColorSchemes.Add(dark);
        ExtraColorScheme second = theme.ExtraColorSchemes.Add(light);

        Assert.HasCount(2, theme.ExtraColorSchemes);
        Assert.AreSame(first, theme.ExtraColorSchemes[0]);
        Assert.AreSame(second, theme.ExtraColorSchemes[1]);
        Assert.AreEqual("Dark", first.Name);
        Assert.AreEqual("Light", second.Name);
        Assert.AreSame(theme, first.Parent);
        Assert.AreSame(first, first.Colors.Parent);
        Assert.AreEqual(ColorSpec.FromSrgb(0x10, 0x20, 0x30), first.Colors.Dark1);
    }

    [TestMethod]
    public void ExtraColorSchemes_AddCopiesTheSchemeSoTheCallersOwnershipIsUntouched()
    {
        var theme = new Theme();
        var scheme = new ColorScheme { Name = "Mine" };

        ExtraColorScheme variant = theme.ExtraColorSchemes.Add(scheme);
        scheme.Accent1 = ColorSpec.FromSrgb(1, 2, 3);
        scheme.Name = "Renamed";
        variant.Colors.Accent2 = ColorSpec.FromSrgb(4, 5, 6);

        Assert.AreNotSame(scheme, variant.Colors);
        Assert.IsNull(scheme.Parent);
        Assert.AreEqual("Mine", variant.Name);
        Assert.AreNotEqual(ColorSpec.FromSrgb(1, 2, 3), variant.Colors.Accent1);
        Assert.AreNotEqual(ColorSpec.FromSrgb(4, 5, 6), scheme.Accent2);

        // A scheme that another node owns, such as the colors of the theme itself, can be copied into a variant.
        ExtraColorScheme fromTheme = theme.ExtraColorSchemes.Add(theme.Colors);
        Assert.AreSame(theme, theme.Colors.Parent);
        Assert.AreEqual(theme.Colors.Dark2, fromTheme.Colors.Dark2);
        Assert.AreNotSame(theme.Colors, fromTheme.Colors);
        Assert.ThrowsExactly<ArgumentNullException>(() => theme.ExtraColorSchemes.Add(null!));
    }

    [TestMethod]
    public void ExtraColorSchemes_FindByName_IsOrdinalAndAnswersTheFirstMatch()
    {
        var theme = new Theme();
        ExtraColorScheme first = theme.ExtraColorSchemes.Add(new ColorScheme { Name = "Blue" });
        _ = theme.ExtraColorSchemes.Add(new ColorScheme { Name = "Blue" });
        ExtraColorScheme other = theme.ExtraColorSchemes.Add(new ColorScheme { Name = "Green" });

        Assert.AreSame(first, theme.ExtraColorSchemes.FindByName("Blue"));
        Assert.AreSame(other, theme.ExtraColorSchemes.FindByName("Green"));
        Assert.IsNull(theme.ExtraColorSchemes.FindByName("blue"));
        Assert.IsNull(theme.ExtraColorSchemes.FindByName("Red"));
        Assert.ThrowsExactly<ArgumentNullException>(() => theme.ExtraColorSchemes.FindByName(null!));
    }

    [TestMethod]
    public void ExtraColorSchemes_RemoveDetachesTheVariantAndKeepsTheOthersInOrder()
    {
        var theme = new Theme();
        ExtraColorScheme a = theme.ExtraColorSchemes.Add(new ColorScheme { Name = "A" });
        ExtraColorScheme b = theme.ExtraColorSchemes.Add(new ColorScheme { Name = "B" });
        ExtraColorScheme c = theme.ExtraColorSchemes.Add(new ColorScheme { Name = "C" });

        Assert.IsTrue(theme.ExtraColorSchemes.Remove(b));
        Assert.IsFalse(theme.ExtraColorSchemes.Remove(b));

        Assert.HasCount(2, theme.ExtraColorSchemes);
        Assert.AreSame(a, theme.ExtraColorSchemes[0]);
        Assert.AreSame(c, theme.ExtraColorSchemes[1]);
        Assert.IsNull(b.Parent);
        Assert.AreEqual("B", b.Name);
        Assert.IsNull(theme.ExtraColorSchemes.FindByName("B"));
        Assert.ThrowsExactly<ArgumentNullException>(() => theme.ExtraColorSchemes.Remove(null!));

        // A variant of another theme is not in this collection.
        var other = new Theme();
        ExtraColorScheme foreign = other.ExtraColorSchemes.Add(new ColorScheme { Name = "F" });
        Assert.IsFalse(theme.ExtraColorSchemes.Remove(foreign));
        Assert.HasCount(1, other.ExtraColorSchemes);
    }

    [TestMethod]
    public void ExtraColorSchemes_AddBeyondTheLimit_ThrowsAndChangesNothing()
    {
        var theme = new Theme();
        theme.ExtraColorSchemes.MaxCount = 2;
        _ = theme.ExtraColorSchemes.Add(new ColorScheme { Name = "1" });
        _ = theme.ExtraColorSchemes.Add(new ColorScheme { Name = "2" });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => theme.ExtraColorSchemes.Add(new ColorScheme { Name = "3" }));

        Assert.AreEqual(LimitIds.MaxExtraColorSchemes, exception.LimitId);
        Assert.HasCount(2, theme.ExtraColorSchemes);
    }

    [TestMethod]
    public void ExtraColorSchemes_AddLoadedTakesTheSchemeItselfAndRefusesAnOwnedOne()
    {
        var theme = new Theme();
        var loaded = new ColorScheme { Name = "Loaded" };

        ExtraColorScheme variant = theme.ExtraColorSchemes.AddLoaded(loaded, null);

        Assert.AreSame(loaded, variant.Colors);
        Assert.AreSame(variant, loaded.Parent);
        Assert.ThrowsExactly<InvalidOperationException>(() => theme.ExtraColorSchemes.AddLoaded(theme.Colors, null));
        Assert.HasCount(1, theme.ExtraColorSchemes);
    }

    // ---- Custom colors ----

    [TestMethod]
    public void CustomColors_KeepOrderOptionalNamesAndDuplicates()
    {
        var theme = new Theme();
        var red = ColorSpec.FromSrgb(0xFF, 0, 0);
        var blue = ColorSpec.FromSrgb(0, 0, 0xFF);

        theme.CustomColors.Add(new CustomColor("Brand red", red));
        theme.CustomColors.Add(new CustomColor(null, blue));
        theme.CustomColors.Add(new CustomColor(string.Empty, red));
        theme.CustomColors.Add(new CustomColor("Brand red", red));

        Assert.HasCount(4, theme.CustomColors);
        Assert.AreEqual(new CustomColor("Brand red", red), theme.CustomColors[0]);
        Assert.IsNull(theme.CustomColors[1].Name);
        Assert.AreEqual(blue, theme.CustomColors[1].Color);
        Assert.AreEqual(string.Empty, theme.CustomColors[2].Name);
        Assert.AreEqual(theme.CustomColors[0], theme.CustomColors[3]);
        CollectionAssert.AreEqual(
            new[] { "Brand red", null, string.Empty, "Brand red" },
            theme.CustomColors.Select(c => c.Name).ToArray());
    }

    [TestMethod]
    public void CustomColors_AcceptAnyColorModelAndRejectAMissingColor()
    {
        var theme = new Theme();
        var scheme = ColorSpec.FromScheme(SchemeColor.Accent1);

        theme.CustomColors.Add(new CustomColor("Scheme based", scheme));

        Assert.AreEqual(scheme, theme.CustomColors[0].Color);
        Assert.ThrowsExactly<ArgumentNullException>(() => theme.CustomColors.Add(default));
        Assert.ThrowsExactly<ArgumentNullException>(() => theme.CustomColors.Add(new CustomColor("x", null!)));
        Assert.HasCount(1, theme.CustomColors);
    }

    [TestMethod]
    public void CustomColors_RemoveAtAndClear()
    {
        var theme = new Theme();
        for (int i = 0; i < 4; i++)
        {
            theme.CustomColors.Add(new CustomColor("c" + i, ColorSpec.FromSrgb((byte)i, 0, 0)));
        }

        theme.CustomColors.RemoveAt(1);

        Assert.HasCount(3, theme.CustomColors);
        Assert.AreEqual("c0", theme.CustomColors[0].Name);
        Assert.AreEqual("c2", theme.CustomColors[1].Name);
        Assert.AreEqual("c3", theme.CustomColors[2].Name);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => theme.CustomColors.RemoveAt(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => theme.CustomColors.RemoveAt(3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = theme.CustomColors[3]);

        theme.CustomColors.Clear();
        Assert.IsEmpty(theme.CustomColors);
        theme.CustomColors.Clear();
        Assert.IsEmpty(theme.CustomColors);
    }

    [TestMethod]
    public void CustomColors_AddBeyondTheLimit_ThrowsAndChangesNothing()
    {
        var theme = new Theme();
        theme.CustomColors.MaxCount = 2;
        theme.CustomColors.Add(new CustomColor("1", ColorSpec.FromSrgb(1, 1, 1)));
        theme.CustomColors.Add(new CustomColor("2", ColorSpec.FromSrgb(2, 2, 2)));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => theme.CustomColors.Add(new CustomColor("3", ColorSpec.FromSrgb(3, 3, 3))));

        Assert.AreEqual(LimitIds.MaxCustomColors, exception.LimitId);
        Assert.HasCount(2, theme.CustomColors);
    }

    // ---- Theme family ----

    [TestMethod]
    public void ThemeFamily_IsAnImmutableRecordWithValueEquality()
    {
        var family = new ThemeFamily("Office", s_familyId, s_variantId);

        Assert.AreEqual(new ThemeFamily("Office", s_familyId, s_variantId), family);
        Assert.AreNotEqual(family, family with { Name = "Other" });
        Assert.AreNotEqual(family, family with { VariantId = s_familyId });
        Assert.AreEqual("Office", family.Name);
        Assert.AreEqual(s_familyId, family.Id);
        Assert.AreEqual(s_variantId, family.VariantId);
    }

    [TestMethod]
    public void Family_IsNullOnANewThemeAndKeptWhenSet()
    {
        var theme = new Theme();
        Assert.IsNull(theme.Family);

        theme.Family = new ThemeFamily("Office", s_familyId, s_variantId);

        Assert.AreEqual(new ThemeFamily("Office", s_familyId, s_variantId), theme.Family);
        Assert.ThrowsExactly<ArgumentException>(() => theme.Family = new ThemeFamily(null!, s_familyId, s_variantId));
        Assert.AreEqual("Office", theme.Family!.Name);

        theme.Family = null;
        Assert.IsNull(theme.Family);
    }

    [TestMethod]
    public void Family_IsClearedByEveryKindOfEdit()
    {
        var edits = new (string Name, Action<Theme> Edit)[]
        {
            ("theme name", t => t.Name = "Renamed"),
            ("color slot", t => t.Colors.Accent1 = ColorSpec.FromSrgb(9, 9, 9)),
            ("color scheme name", t => t.Colors.Name = "Colors"),
            ("color scheme copy", t => t.Colors.CopyFrom(new ColorScheme { Name = "Other" })),
            ("font scheme name", t => t.Fonts.Name = "Fonts"),
            ("latin font", t => t.Fonts.Major.Latin = new ThemeFont("Face")),
            ("east asian font", t => t.Fonts.Minor.EastAsian = new ThemeFont("Face EA")),
            ("script font", t => t.Fonts.Minor.SetScriptFont("Jpan", "Gothic")),
            ("format scheme name", t => t.Formats.Name = "Formats"),
            ("fill style", t => t.Formats.AddEntry(FormatStyleList.Fill, Entry("noFill", "<a:noFill xmlns:a=\"" + A + "\"/>"))),
            ("line style", t => t.Formats.SetEntry(FormatStyleList.Line, 0, Entry("ln", "<a:ln xmlns:a=\"" + A + "\"/>"))),
            ("object default", t => t.ObjectDefaults.Shape = ShapeDefaults.FromPayload(Entry("spDef", "<a:spDef xmlns:a=\"" + A + "\"/>"))),
            ("extra scheme added", t => t.ExtraColorSchemes.Add(new ColorScheme { Name = "V" })),
            ("custom color", t => t.CustomColors.Add(new CustomColor("c", ColorSpec.FromSrgb(1, 2, 3)))),
        };

        foreach ((string name, Action<Theme> edit) in edits)
        {
            var theme = new Theme();
            theme.Family = new ThemeFamily("Office", s_familyId, s_variantId);

            edit(theme);

            Assert.IsNull(theme.Family, name);
        }
    }

    [TestMethod]
    public void Family_IsClearedWhenAVariantOrCustomColorIsRemovedOrAVariantIsEdited()
    {
        var family = new ThemeFamily("Office", s_familyId, s_variantId);
        var theme = new Theme();
        ExtraColorScheme variant = theme.ExtraColorSchemes.Add(new ColorScheme { Name = "V" });
        theme.CustomColors.Add(new CustomColor("c", ColorSpec.FromSrgb(1, 2, 3)));

        theme.Family = family;
        variant.Colors.Dark1 = ColorSpec.FromSrgb(5, 5, 5);
        Assert.IsNull(theme.Family, "edit of a variant");

        theme.Family = family;
        theme.CustomColors.RemoveAt(0);
        Assert.IsNull(theme.Family, "custom color removed");

        theme.Family = family;
        Assert.IsTrue(theme.ExtraColorSchemes.Remove(variant));
        Assert.IsNull(theme.Family, "variant removed");

        theme.CustomColors.Add(new CustomColor("c", ColorSpec.FromSrgb(1, 2, 3)));
        theme.Family = family;
        theme.CustomColors.Clear();
        Assert.IsNull(theme.Family, "custom colors cleared");
    }

    [TestMethod]
    public void Family_SurvivesChangesThatChangeNothing()
    {
        var family = new ThemeFamily("Office", s_familyId, s_variantId);
        var theme = new Theme { Name = "T" };
        theme.Colors.Accent1 = ColorSpec.FromSrgb(7, 7, 7);
        theme.Family = family;

        theme.Name = "T";
        theme.Colors.Accent1 = ColorSpec.FromSrgb(7, 7, 7);
        theme.Colors.CopyFrom(theme.Colors);
        theme.Fonts.Major.Latin = theme.Fonts.Major.Latin;
        theme.CustomColors.Clear();
        Assert.IsFalse(theme.Fonts.Minor.RemoveScriptFont("Jpan"));
        Assert.IsFalse(theme.ExtraColorSchemes.Remove(new Theme().ExtraColorSchemes.Add(new ColorScheme())));

        Assert.AreEqual(family, theme.Family);
    }

    [TestMethod]
    public void Family_CanBeSetAgainAfterAnEditAndStaysUntilTheNextEdit()
    {
        var family = new ThemeFamily("Office", s_familyId, s_variantId);
        var other = new ThemeFamily("Other", s_variantId, s_familyId);
        var theme = new Theme { Family = family };

        theme.Name = "Edited";
        Assert.IsNull(theme.Family);

        theme.Family = other;
        Assert.AreEqual(other, theme.Family);

        theme.Family = other;
        Assert.AreEqual(other, theme.Family);

        theme.Colors.Accent3 = ColorSpec.FromSrgb(3, 3, 3);
        Assert.IsNull(theme.Family);
    }

    [TestMethod]
    public void Family_IsNotClearedByEditsOfDetachedComponentsOrOfAnotherTheme()
    {
        var theme = new Theme { Family = new ThemeFamily("Office", s_familyId, s_variantId) };
        var detached = new ColorScheme();
        Theme copy = theme.Clone();

        detached.Accent1 = ColorSpec.FromSrgb(1, 1, 1);
        copy.Colors.Accent1 = ColorSpec.FromSrgb(2, 2, 2);
        theme.Colors.Clone().Accent1 = ColorSpec.FromSrgb(3, 3, 3);
        theme.Fonts.Clone().Major.Latin = new ThemeFont("Detached");
        theme.Formats.Clone().AddEntry(FormatStyleList.Fill, Entry("noFill", "<a:noFill xmlns:a=\"" + A + "\"/>"));

        Assert.IsNotNull(theme.Family);
        Assert.IsNull(copy.Family);
    }

    [TestMethod]
    public void Family_IsClearedWithTheEditAsOneMutationOfAPresentation()
    {
        using var presentation = Presentation.Create();
        var theme = new Theme { Family = new ThemeFamily("Office", s_familyId, s_variantId) };
        theme.AttachTo(presentation);
        long version = presentation.Version;

        theme.Colors.Accent1 = ColorSpec.FromSrgb(8, 8, 8);

        Assert.IsNull(theme.Family);
        Assert.AreEqual(version + 1, presentation.Version);

        theme.Family = new ThemeFamily("Office", s_familyId, s_variantId);
        Assert.AreEqual(version + 2, presentation.Version);
        theme.Family = new ThemeFamily("Office", s_familyId, s_variantId);
        Assert.AreEqual(version + 2, presentation.Version);
    }

    [TestMethod]
    public void Family_IsRestoredWhenATransactionRollsTheEditBack()
    {
        using var presentation = Presentation.Create();
        var family = new ThemeFamily("Office", s_familyId, s_variantId);
        var theme = new Theme { Family = family };
        ColorSpec accent = theme.Colors.Accent1;
        theme.AttachTo(presentation);

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            theme.Colors.Accent1 = ColorSpec.FromSrgb(8, 8, 8);
            theme.CustomColors.Add(new CustomColor("c", ColorSpec.FromSrgb(1, 2, 3)));
            Assert.IsNull(theme.Family);
            transaction.Rollback();
        }

        Assert.AreEqual(family, theme.Family);
        Assert.AreEqual(accent, theme.Colors.Accent1);
        Assert.IsEmpty(theme.CustomColors);
    }

    // ---- The theme and its components ----

    [TestMethod]
    public void NewTheme_OwnsAllItsComponents()
    {
        var theme = new Theme();

        Assert.AreSame(theme, theme.Colors.Parent);
        Assert.AreSame(theme, theme.Fonts.Parent);
        Assert.AreSame(theme, theme.Formats.Parent);
        Assert.AreSame(theme, theme.ObjectDefaults.Parent);
        Assert.AreSame(theme, theme.CustomColors.Parent);
        Assert.IsEmpty(theme.CustomColors);
        Assert.IsEmpty(theme.ExtraColorSchemes);
        Assert.IsNull(theme.Family);
        Assert.HasCount(3, theme.Formats.Entries(FormatStyleList.Fill));
        Assert.AreEqual("Arial", theme.Fonts.Minor.Latin.Typeface);
    }

    [TestMethod]
    public void Clone_CopiesEveryComponentDeeplyAndIndependently()
    {
        var original = new Theme { Name = "Original" };
        original.Fonts.Major.Latin = new ThemeFont("Head", "020B0604020202020204", 34, 0);
        original.Fonts.Minor.SetScriptFont("Jpan", "Gothic");
        original.Formats.SetEntry(FormatStyleList.Fill, 0, Entry("noFill", "<a:noFill xmlns:a=\"" + A + "\"/>"));
        original.ObjectDefaults.Shape = ShapeDefaults.FromPayload(Entry("spDef", "<a:spDef xmlns:a=\"" + A + "\"/>"));
        ExtraColorScheme variant = original.ExtraColorSchemes.Add(new ColorScheme { Name = "Dark" });
        variant.Preserved.Add(Element("clrMap"));
        original.CustomColors.Add(new CustomColor("Brand", ColorSpec.FromSrgb(0xAB, 0xCD, 0xEF)));
        original.Preserved.Add(Element("themeExt"));
        var family = new ThemeFamily("Office", s_familyId, s_variantId);
        original.Family = family;

        Theme copy = original.Clone();

        Assert.IsNull(copy.Parent);
        Assert.AreEqual("Original", copy.Name);
        Assert.AreEqual(family, copy.Family);
        Assert.AreEqual(original.Fonts.Major.Latin, copy.Fonts.Major.Latin);
        Assert.AreEqual("Gothic", copy.Fonts.Minor.GetScriptFont("Jpan"));
        Assert.AreEqual("noFill", copy.Formats.Entries(FormatStyleList.Fill)[0].LocalName);
        Assert.AreEqual("spDef", copy.ObjectDefaults.Shape!.ToPayload("spDef").LocalName);
        Assert.HasCount(1, copy.ExtraColorSchemes);
        Assert.AreEqual("Dark", copy.ExtraColorSchemes[0].Name);
        Assert.AreNotSame(variant, copy.ExtraColorSchemes[0]);
        Assert.AreSame(copy, copy.ExtraColorSchemes[0].Parent);
        Assert.HasCount(1, copy.ExtraColorSchemes[0].Preserved);
        Assert.AreEqual("clrMap", copy.ExtraColorSchemes[0].Preserved[0].LocalName);
        Assert.HasCount(1, copy.CustomColors);
        Assert.AreEqual(new CustomColor("Brand", ColorSpec.FromSrgb(0xAB, 0xCD, 0xEF)), copy.CustomColors[0]);
        Assert.AreSame(copy, copy.CustomColors.Parent);
        Assert.HasCount(1, copy.Preserved);
        Assert.AreEqual("themeExt", copy.Preserved[0].LocalName);

        // The copy is independent in every component.
        copy.Fonts.Minor.SetScriptFont("Hang", "Batang");
        copy.Formats.AddEntry(FormatStyleList.Line, Entry("ln", "<a:ln xmlns:a=\"" + A + "\"/>"));
        copy.ObjectDefaults.Shape = null;
        copy.ExtraColorSchemes.Add(new ColorScheme { Name = "Light" });
        copy.ExtraColorSchemes[0].Colors.Accent1 = ColorSpec.FromSrgb(1, 1, 1);
        copy.CustomColors.Clear();

        Assert.IsNull(original.Fonts.Minor.GetScriptFont("Hang"));
        Assert.HasCount(3, original.Formats.Entries(FormatStyleList.Line));
        Assert.IsNotNull(original.ObjectDefaults.Shape);
        Assert.HasCount(1, original.ExtraColorSchemes);
        Assert.AreNotEqual(ColorSpec.FromSrgb(1, 1, 1), original.ExtraColorSchemes[0].Colors.Accent1);
        Assert.HasCount(1, original.CustomColors);
        Assert.IsNull(copy.Family);
        Assert.AreEqual(family, original.Family);
    }

    [TestMethod]
    public void Clone_KeepsTheLimitsOfTheOriginal()
    {
        var original = new Theme();
        original.ExtraColorSchemes.MaxCount = 1;
        original.CustomColors.MaxCount = 1;
        _ = original.ExtraColorSchemes.Add(new ColorScheme());
        original.CustomColors.Add(new CustomColor("a", ColorSpec.FromSrgb(1, 2, 3)));

        Theme copy = original.Clone();

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => copy.ExtraColorSchemes.Add(new ColorScheme()));
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => copy.CustomColors.Add(new CustomColor("b", ColorSpec.FromSrgb(1, 2, 3))));
    }

    private static PreservedPayload Entry(string localName, string text)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.PartLevel,
            A,
            localName,
            text,
            "a");
    }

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

    private sealed record ListAccess(
        string Name,
        Func<FormatScheme, IReadOnlyList<PreservedPayload>> Entries,
        Action<FormatScheme, int, PreservedPayload> Set,
        Action<FormatScheme, PreservedPayload> Add,
        Action<FormatScheme, int> RemoveAt);
}
