// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Editing custom colors (T08.05.03, FR-THM-083).</summary>
[TestClass]
[Requirement("FR-THM-083")]
public sealed class CustomColorTests
{
    private static readonly CustomColor s_first = new("Brand", ColorSpec.FromSrgb(1, 2, 3));
    private static readonly CustomColor s_second = new(null, ColorSpec.FromSrgb(4, 5, 6));
    private static readonly CustomColor s_third = new("Brand", ColorSpec.FromSrgb(7, 8, 9));

    [TestMethod]
    public void CustomColors_AreAddedAndRemovedInOrder_AndSurviveWriteAndRead()
    {
        var theme = new Theme();
        theme.CustomColors.Add(s_first);
        theme.CustomColors.Add(s_second);
        theme.CustomColors.Add(s_third);
        CollectionAssert.AreEqual(new[] { s_first, s_second, s_third }, theme.CustomColors.ToArray());

        theme.CustomColors.RemoveAt(1);
        CollectionAssert.AreEqual(new[] { s_first, s_third }, theme.CustomColors.ToArray());

        theme.CustomColors.Add(s_second);
        Theme read = FormatSchemeRoundTrip.Read(FormatSchemeRoundTrip.Write(theme));
        CollectionAssert.AreEqual(new[] { s_first, s_third, s_second }, read.CustomColors.ToArray());

        read.CustomColors.Clear();
        Assert.IsEmpty(FormatSchemeRoundTrip.Read(FormatSchemeRoundTrip.Write(read)).CustomColors);
    }

    [TestMethod]
    public void RemoveAt_OutOfRange_Throws()
    {
        var theme = new Theme();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => theme.CustomColors.RemoveAt(0));
    }
}
