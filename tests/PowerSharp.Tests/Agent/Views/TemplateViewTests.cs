// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>The template view (T38.07.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-020")]
public sealed class TemplateViewTests
{
    [TestMethod]
    public void DescribeTemplate_GivesSizeColorsAndFonts()
    {
        using var presentation = Presentation.Create();
        Theme theme = presentation.Masters[0].Theme;
        theme.Name = "Kit";
        theme.Colors.Accent1 = ColorSpec.FromSrgb(0x12, 0xAB, 0xEF);
        theme.Fonts.Major.Latin = new ThemeFont("Heading Face");
        theme.Fonts.Minor.Latin = new ThemeFont("Body Face");
        long version = presentation.Version;

        TemplateView view = presentation.DescribeTemplate();

        // 13 1/3 by 7 1/2 inches at 914400 EMU per inch.
        Assert.AreEqual(new TemplateSlideSize(12192000, 6858000, "widescreen", "landscape"), view.SlideSize);
        TemplateTheme described = Assert.ContainsSingle(view.Themes);
        Assert.AreEqual("Kit", described.Name);
        Assert.HasCount(12, described.Colors);
        Assert.AreEqual(new TemplateColor(ThemeColorSlot.Accent1, "#12ABEF"), described.Colors.Single(static c => c.Slot == ThemeColorSlot.Accent1));
        Assert.AreEqual("Heading Face", described.Major.Latin);
        Assert.AreEqual("Body Face", described.Minor.Latin);
        Assert.AreEqual("master:" + presentation.Masters[0].Id, described.Master.ToString());
        Assert.AreEqual(version, presentation.Version);
    }
}
