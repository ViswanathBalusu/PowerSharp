// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// Tests of the token tables of <see cref="PresetShape"/> and <see cref="PresetTextWarp"/> (T09.03.01, IR-SHP-004, FR-SHP-153):
/// one member per schema token plus <c>Unknown</c>, every token round-trips, and tokens that are not in the schema parse as
/// <c>Unknown</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-SHP-004")]
[Requirement("FR-SHP-153")]
public sealed class TokenTableTests
{
    // The members of spec 09 section 3.5, in schema order.
    private static readonly string[] s_warpMembers =
    [
        "NoShape", "Plain", "Stop", "Triangle", "TriangleInverted", "Chevron", "ChevronInverted", "RingInside", "RingOutside",
        "ArchUp", "ArchDown", "Circle", "Button", "ArchUpPour", "ArchDownPour", "CirclePour", "ButtonPour", "CurveUp", "CurveDown", "CanUp", "CanDown",
        "Wave1", "Wave2", "DoubleWave1", "Wave4", "Inflate", "Deflate", "InflateBottom", "DeflateBottom", "InflateTop", "DeflateTop", "DeflateInflate",
        "DeflateInflateDeflate", "FadeRight", "FadeLeft", "FadeUp", "FadeDown", "SlantUp", "SlantDown", "CascadeUp", "CascadeDown", "Unknown",
    ];

    [TestMethod]
    public void PresetShape_HasOneMemberPerTokenAndUnknownLast()
    {
        PresetShape[] members = Enum.GetValues<PresetShape>();

        Assert.AreEqual(187, PresetShapeTokens.Count);
        Assert.HasCount(188, members);
        CollectionAssert.AreEqual(Enumerable.Range(0, 188).ToArray(), members.Select(static m => (int)m).ToArray());
        Assert.AreEqual(187, (int)PresetShape.Unknown);
        Assert.AreEqual(PresetShape.Line, members[0]);
        Assert.AreEqual(PresetShape.ChartPlus, members[186]);
    }

    [TestMethod]
    public void PresetShape_EveryToken_RoundTrips()
    {
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < PresetShapeTokens.Count; i++)
        {
            var preset = (PresetShape)i;
            string token = PresetShapeTokens.ToToken(preset);

            Assert.IsTrue(tokens.Add(token), token + " appears twice.");
            Assert.IsTrue(PresetShapeTokens.TryParse(token, out PresetShape parsed), token);
            Assert.AreEqual(preset, parsed, token);
        }
    }

    [TestMethod]
    [DataRow(PresetShape.Line, "line")]
    [DataRow(PresetShape.LineInverse, "lineInv")]
    [DataRow(PresetShape.RightTriangle, "rtTriangle")]
    [DataRow(PresetShape.Rectangle, "rect")]
    [DataRow(PresetShape.RoundRectangle, "roundRect")]
    [DataRow(PresetShape.Round2DiagonalRectangle, "round2DiagRect")]
    [DataRow(PresetShape.UpArrow, "upArrow")]
    [DataRow(PresetShape.UTurnArrow, "uturnArrow")]
    [DataRow(PresetShape.FlowChartOffpageConnector, "flowChartOffpageConnector")]
    [DataRow(PresetShape.ChartPlus, "chartPlus")]
    public void PresetShape_KnownMembers_HaveTheirSchemaTokens(PresetShape preset, string token)
    {
        Assert.AreEqual(token, PresetShapeTokens.ToToken(preset));
        Assert.IsTrue(PresetShapeTokens.TryParse(token, out PresetShape parsed));
        Assert.AreEqual(preset, parsed);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("RoundRect")]
    [DataRow("roundrect")]
    [DataRow("roundRect ")]
    [DataRow(" rect")]
    [DataRow("roundedRectangle")]
    [DataRow("textArchUp")]
    [DataRow("aVeryLongTokenThatIsLongerThanAnyShapeToken")]
    public void PresetShape_TokensOutsideTheSchema_ParseAsUnknown(string token)
    {
        Assert.IsFalse(PresetShapeTokens.TryParse(token, out PresetShape parsed));
        Assert.AreEqual(PresetShape.Unknown, parsed);
    }

    [TestMethod]
    public void PresetShape_UnknownAndUndefinedValues_HaveNoToken()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => PresetShapeTokens.ToToken(PresetShape.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => PresetShapeTokens.ToToken((PresetShape)(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => PresetShapeTokens.ToToken((PresetShape)500));
    }

    [TestMethod]
    public void PresetTextWarp_HasTheMembersOfTheSpecInSchemaOrder()
    {
        PresetTextWarp[] members = Enum.GetValues<PresetTextWarp>();

        Assert.AreEqual(41, PresetTextWarpTokens.Count);
        CollectionAssert.AreEqual(s_warpMembers, members.Select(static m => m.ToString()).ToArray());
        CollectionAssert.AreEqual(Enumerable.Range(0, 42).ToArray(), members.Select(static m => (int)m).ToArray());
    }

    [TestMethod]
    public void PresetTextWarp_EveryToken_RoundTripsAndIsTheMemberWithTheTextPrefix()
    {
        for (int i = 0; i < PresetTextWarpTokens.Count; i++)
        {
            var warp = (PresetTextWarp)i;
            string token = PresetTextWarpTokens.ToToken(warp);

            Assert.AreEqual("text" + warp.ToString(), token);
            Assert.IsTrue(PresetTextWarpTokens.TryParse(token, out PresetTextWarp parsed), token);
            Assert.AreEqual(warp, parsed, token);
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("NoShape")]
    [DataRow("textnoShape")]
    [DataRow("textArchUp2")]
    [DataRow("rect")]
    public void PresetTextWarp_TokensOutsideTheSchema_ParseAsUnknown(string token)
    {
        Assert.IsFalse(PresetTextWarpTokens.TryParse(token, out PresetTextWarp parsed));
        Assert.AreEqual(PresetTextWarp.Unknown, parsed);
    }

    [TestMethod]
    public void PresetTextWarp_UnknownAndUndefinedValues_HaveNoToken()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => PresetTextWarpTokens.ToToken(PresetTextWarp.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => PresetTextWarpTokens.ToToken((PresetTextWarp)(-1)));
    }
}
