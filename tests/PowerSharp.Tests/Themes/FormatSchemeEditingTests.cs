// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Set, Add and Remove of the style lists (T08.04.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-060")]
[Requirement("FR-THM-061")]
public sealed class FormatSchemeEditingTests
{
    private const string Solid = "<a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill>";

    [TestMethod]
    public void SetAddAndRemove_WorkOnEveryList()
    {
        FormatScheme formats = new Theme().Formats;
        SolidFill fill = Fill.Solid(ColorSpec.FromSrgb(1, 2, 3));
        var line = new LineProperties(fill: fill);
        var style = new EffectStyle(EffectList.Empty, null, null);

        formats.AddFillStyle(fill);
        formats.AddBackgroundFillStyle(fill);
        formats.AddLineStyle(line);
        formats.AddEffectStyle(style);
        Assert.AreEqual(fill, formats.FillStyles[3]);
        Assert.AreEqual(fill, formats.BackgroundFillStyles[3]);
        Assert.AreEqual(line, formats.LineStyles[3]);
        Assert.AreEqual(style, formats.EffectStyles[3]);

        formats.RemoveFillStyleAt(0);
        formats.RemoveBackgroundFillStyleAt(0);
        formats.RemoveLineStyleAt(0);
        formats.RemoveEffectStyleAt(0);
        Assert.AreEqual(fill, formats.FillStyles[2]);
        Assert.HasCount(3, formats.LineStyles);
        Assert.ThrowsExactly<InvalidOperationException>(() => formats.RemoveFillStyleAt(0));
        Assert.ThrowsExactly<InvalidOperationException>(() => formats.RemoveLineStyleAt(0));
        Assert.ThrowsExactly<InvalidOperationException>(() => formats.RemoveEffectStyleAt(0));
        Assert.ThrowsExactly<InvalidOperationException>(() => formats.RemoveBackgroundFillStyleAt(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => formats.SetFillStyle(3, fill));
    }

    [TestMethod]
    public void AShortListOfAFile_IsKeptAsRead()
    {
        Theme theme = FormatSchemeRoundTrip.Lists(fills: Solid);

        Theme again = FormatSchemeRoundTrip.Read(FormatSchemeRoundTrip.Write(theme));

        Assert.HasCount(1, again.Formats.FillStyles);
        Assert.IsEmpty(again.Formats.LineStyles);
    }
}
