// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt.Masters;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Ppt.Masters;

/// <summary>The masters of slides with their own color scheme (T22.04.04).</summary>
[TestClass]
public sealed class DerivedMasterFactoryTests
{
    private const string Own = "FFFFFF 000000 808080 000000 BBE0E3 333399 009999 99CC00";
    private const string Red = "FFFFFF 000000 808080 000000 FF0000 333399 009999 99CC00";
    private const string Dark = "000000 FFFFFF 808080 000000 BBE0E3 333399 009999 99CC00";

    [TestMethod]
    public void GetOrCreate_ThreeSlidesWithTwoSchemes_AreTwoMasters()
    {
        using MasterFixture fixture = Create();

        SlideMaster first = fixture.Derived.GetOrCreate(fixture.Master, ThemeSynthesisTests.Scheme(Red));
        SlideMaster second = fixture.Derived.GetOrCreate(fixture.Master, ThemeSynthesisTests.Scheme(Dark));
        SlideMaster third = fixture.Derived.GetOrCreate(fixture.Master, ThemeSynthesisTests.Scheme(Red));

        Assert.AreSame(first, third);
        Assert.AreNotSame(first, second);
        Assert.HasCount(3, fixture.Presentation.Masters);
        Assert.AreEqual("Design (1)", first.Name);
        Assert.AreEqual("Design (2)", second.Name);
        Assert.HasCount(5, first.Shapes.Shapes);
        Assert.AreEqual(2, fixture.Sink.Diagnostics.Count(static d => d.Code.Value == "PS2213"));
    }

    [TestMethod]
    public void GetOrCreate_SchemeOfTheMaster_IsTheMaster()
    {
        using MasterFixture fixture = Create();

        Assert.AreSame(fixture.Master, fixture.Derived.GetOrCreate(fixture.Master, ThemeSynthesisTests.Scheme(Own)));
        Assert.HasCount(1, fixture.Presentation.Masters);
    }

    [TestMethod]
    public void GetOrCreate_DerivedMaster_HasTheColorsOfTheSlideAndTheFontsOfTheMaster()
    {
        using MasterFixture fixture = Create();

        SlideMaster derived = fixture.Derived.GetOrCreate(fixture.Master, ThemeSynthesisTests.Scheme(Red));

        Assert.AreEqual(new Rgb24(0xFF, 0, 0), derived.Theme.Colors[derived.ColorMap.Map(SchemeColor.Accent1)].Srgb);
        Assert.AreEqual(new Rgb24(0xBB, 0xE0, 0xE3), fixture.Master.Theme.Colors.Accent1.Srgb);
        Assert.AreEqual("Georgia", derived.Theme.Fonts.Major.Latin.Typeface);
    }

    [TestMethod]
    public void GetOrCreate_MasterWithTitleMaster_CopiesTheTitleLayout()
    {
        using MasterFixture fixture = Create();
        var title = new SlideLayout(fixture.Presentation) { LayoutType = SlideLayoutType.Title, Name = "Title Slide" };
        _ = fixture.Presentation.PageIds.AssignNewId(title);
        fixture.Layouts.Attach(fixture.Master, title);
        Assert.IsTrue(fixture.Layouts.RegisterTitleLayout(fixture.Master, title));
        title.Shapes.Shapes.Add(new AutoShape { Name = "Decoration" });

        SlideMaster derived = fixture.Derived.GetOrCreate(fixture.Master, ThemeSynthesisTests.Scheme(Red));

        SlideLayout copy = fixture.Layouts.GetOrCreate(derived, 0, [0x0F, 0x10]);
        Assert.AreNotSame(title, copy);
        Assert.AreSame(derived, copy.Master);
        Assert.AreEqual("Decoration", copy.Shapes.Shapes.Single().Name);
    }

    [TestMethod]
    public void GetOrCreate_MoreMastersThanTheLimit_Throws()
    {
        using MasterFixture fixture = Create(maxMasters: 2);
        _ = fixture.Derived.GetOrCreate(fixture.Master, ThemeSynthesisTests.Scheme(Red));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => fixture.Derived.GetOrCreate(fixture.Master, ThemeSynthesisTests.Scheme(Dark)));

        Assert.Contains("MaxMasters", exception.Message);
    }

    private static MasterFixture Create(int maxMasters = 100)
    {
        var fixture = new MasterFixture(maxMasters: maxMasters);
        PptColorScheme scheme = ThemeSynthesisTests.Scheme(Own);
        ThemeSynthesis.Apply(fixture.Master.Theme, scheme, "Design", "Georgia", "Verdana");
        fixture.Derived.Register(fixture.Master, scheme);
        return fixture;
    }
}
