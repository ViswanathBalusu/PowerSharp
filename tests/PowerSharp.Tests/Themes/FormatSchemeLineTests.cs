// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>The line style list as chapter 10 line properties (T08.04.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-060")]
public sealed class FormatSchemeLineTests
{
    [TestMethod]
    public void WidthsDashesCompoundLinesAndEnds_RoundTrip()
    {
        var line = new LineProperties(
            width: new Length(25400),
            compound: CompoundLine.Double,
            fill: Fill.Solid(ColorSpec.FromScheme(SchemeColor.PlaceholderColor)),
            dash: new PresetDash(PresetLineDash.Dash),
            head: new LineEnd(LineEndType.Triangle, LineEndSize.Large, LineEndSize.Small),
            tail: new LineEnd(LineEndType.Stealth));
        var theme = new Theme();
        theme.Formats.SetLineStyle(1, line);

        IReadOnlyList<LineProperties> read = FormatSchemeRoundTrip.Read(FormatSchemeRoundTrip.Write(theme)).Formats.LineStyles;

        Assert.AreEqual(line, read[1]);
        Assert.AreEqual(new Length(6350), read[0].Width);
        Assert.AreEqual(new Length(19050), read[2].Width);
    }
}
