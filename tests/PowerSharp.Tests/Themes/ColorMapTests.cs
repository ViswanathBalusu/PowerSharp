// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Tests of <see cref="ColorMap"/> and of the color maps of the pages (T08.02.01, FR-THM-120, FR-THM-121). The expected slots are written from spec 08 section 3.3.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-120")]
[Requirement("FR-THM-121")]
public sealed class ColorMapTests
{
    private static readonly SchemeColor[] s_names =
    [
        SchemeColor.Background1, SchemeColor.Text1, SchemeColor.Background2, SchemeColor.Text2,
        SchemeColor.Accent1, SchemeColor.Accent2, SchemeColor.Accent3, SchemeColor.Accent4, SchemeColor.Accent5, SchemeColor.Accent6,
        SchemeColor.Hyperlink, SchemeColor.FollowedHyperlink, SchemeColor.Dark1, SchemeColor.Light1, SchemeColor.Dark2, SchemeColor.Light2,
    ];

    private static readonly ThemeColorSlot[] s_rest =
    [
        ThemeColorSlot.Accent1, ThemeColorSlot.Accent2, ThemeColorSlot.Accent3, ThemeColorSlot.Accent4, ThemeColorSlot.Accent5, ThemeColorSlot.Accent6,
        ThemeColorSlot.Hyperlink, ThemeColorSlot.FollowedHyperlink, ThemeColorSlot.Dark1, ThemeColorSlot.Light1, ThemeColorSlot.Dark2, ThemeColorSlot.Light2,
    ];

    [TestMethod]
    public void Default_MapsEveryName()
    {
        ColorMap map = ColorMap.Default;

        CollectionAssert.AreEqual(
            new[] { ThemeColorSlot.Light1, ThemeColorSlot.Dark1, ThemeColorSlot.Light2, ThemeColorSlot.Dark2 }.Concat(s_rest).ToArray(),
            s_names.Select(map.Map).ToArray());
        Assert.AreNotSame(map, ColorMap.Default, "A shared default could be changed by a caller.");
    }

    [TestMethod]
    public void Inverted_SwapsTheBackgroundAndTextNames()
    {
        CollectionAssert.AreEqual(
            new[] { ThemeColorSlot.Dark1, ThemeColorSlot.Light1, ThemeColorSlot.Dark2, ThemeColorSlot.Light2 }.Concat(s_rest).ToArray(),
            s_names.Select(ColorMap.Inverted.Map).ToArray());
    }

    [TestMethod]
    public void Map_PlaceholderColorAndUnknown_Throw()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ColorMap.Default.Map(SchemeColor.PlaceholderColor));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ColorMap.Default.Map(SchemeColor.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ColorMap.Default.Accent1 = (ThemeColorSlot)12);
    }

    [TestMethod]
    public void Pages_MastersAlwaysHaveAMap_OthersHaveNoOverride()
    {
        var presentation = Presentation.Create();
        var master = new SlideMaster(presentation);

        Assert.AreEqual(ThemeColorSlot.Light1, master.ColorMap.Background1);
        ColorMap first = master.ColorMap;
        Assert.AreSame(first, master.ColorMap);
        Assert.AreEqual(ThemeColorSlot.Light1, new NotesMaster(presentation).ColorMap.Background1);
        Assert.AreEqual(ThemeColorSlot.Light1, new HandoutMaster(presentation).ColorMap.Background1);
        Assert.IsNull(new Slide(presentation).ColorMapOverride);
        Assert.IsNull(new SlideLayout(presentation).ColorMapOverride);
        Assert.IsNull(new NotesSlide(presentation).ColorMapOverride);
    }

    [TestMethod]
    public void MasterSetter_StoresACopy()
    {
        var master = new SlideMaster(Presentation.Create());
        ColorMap value = ColorMap.Inverted;

        master.ColorMap = value;
        value.Background1 = ThemeColorSlot.Accent1;

        Assert.AreEqual(ThemeColorSlot.Dark1, master.ColorMap.Background1);
        Assert.ThrowsExactly<ArgumentNullException>(() => master.ColorMap = null!);
    }
}
