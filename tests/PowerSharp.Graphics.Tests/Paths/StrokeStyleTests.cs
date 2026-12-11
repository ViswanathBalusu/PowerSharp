// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Paths;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-013")]
[Requirement("FR-DLS-020")]
public sealed class StrokeStyleTests
{
    private static readonly string[] s_capValues = ["Flat=0", "Square=1", "Round=2"];
    private static readonly string[] s_joinValues = ["Miter=0", "Round=1", "Bevel=2"];

    [TestMethod]
    public void Defaults_FollowSpec03Section4_4()
    {
        var style = new StrokeStyle(2f);

        Assert.AreEqual(2f, style.Width);
        Assert.AreEqual(StrokeCap.Flat, style.Cap);
        Assert.AreEqual(StrokeJoin.Miter, style.Join);
        Assert.AreEqual(10f, style.MiterLimit);
        Assert.AreEqual(10f, StrokeStyle.DefaultMiterLimit);
        Assert.IsTrue(style.DashArray.IsEmpty);
        Assert.AreEqual(0f, style.DashOffset);
        Assert.IsTrue(style.CapsOnDashes);
        Assert.IsFalse(style.IsDashed);
        Assert.IsFalse(style.IsHairline);
        Assert.AreEqual(0f, style.DashPatternLength);
    }

    [TestMethod]
    public void AllValues_AreKept()
    {
        float[] dashes = [6f, 2f, 1f, 2f];
        var style = new StrokeStyle(1.5f, StrokeCap.Round, StrokeJoin.Bevel, 4f, dashes, -3.5f, capsOnDashes: false);

        Assert.AreEqual(1.5f, style.Width);
        Assert.AreEqual(StrokeCap.Round, style.Cap);
        Assert.AreEqual(StrokeJoin.Bevel, style.Join);
        Assert.AreEqual(4f, style.MiterLimit);
        CollectionAssert.AreEqual(dashes, style.DashArray.ToArray());
        Assert.AreEqual(-3.5f, style.DashOffset);
        Assert.IsFalse(style.CapsOnDashes);
        Assert.IsTrue(style.IsDashed);
        Assert.AreEqual(11f, style.DashPatternLength);
    }

    [TestMethod]
    public void DashArray_IsCopied()
    {
        float[] dashes = [3f, 1f];
        var style = new StrokeStyle(1f, dashArray: dashes);

        dashes[0] = 100f;

        Assert.AreEqual(3f, style.DashArray[0]);
    }

    [TestMethod]
    public void Hairline_IsWidthZero()
    {
        Assert.AreEqual(0f, StrokeStyle.Hairline.Width);
        Assert.IsTrue(StrokeStyle.Hairline.IsHairline);
        Assert.IsFalse(StrokeStyle.Hairline.IsDashed);
        Assert.AreEqual(StrokeStyle.Hairline, new StrokeStyle(0f));
    }

    [TestMethod]
    public void BoundaryValues_AreAccepted()
    {
        Assert.AreEqual(0f, new StrokeStyle(0f).Width);
        Assert.AreEqual(1f, new StrokeStyle(1f, miterLimit: 1f).MiterLimit);
        Assert.AreEqual(float.MaxValue, new StrokeStyle(float.MaxValue).Width);
        Assert.AreEqual(float.Epsilon, new StrokeStyle(1f, dashArray: [float.Epsilon, float.Epsilon]).DashArray[0]);
        Assert.AreEqual(-1e30f, new StrokeStyle(1f, dashArray: [1f, 1f], dashOffset: -1e30f).DashOffset);
    }

    [TestMethod]
    [DataRow(-1f, "width", "Width is -1")]
    [DataRow(-float.Epsilon, "width", "Width is -1E-45")]
    [DataRow(float.NaN, "width", "Width is NaN")]
    [DataRow(float.PositiveInfinity, "width", "Width is Infinity")]
    public void InvalidWidth_IsRejected(float width, string parameter, string message)
    {
        AssertRejected(() => new StrokeStyle(width), parameter, message);
    }

    [TestMethod]
    [DataRow(0.999f, "MiterLimit is 0.999")]
    [DataRow(0f, "MiterLimit is 0")]
    [DataRow(-10f, "MiterLimit is -10")]
    [DataRow(float.NaN, "MiterLimit is NaN")]
    [DataRow(float.PositiveInfinity, "MiterLimit is Infinity")]
    public void InvalidMiterLimit_IsRejected(float miterLimit, string message)
    {
        AssertRejected(() => new StrokeStyle(1f, miterLimit: miterLimit), "miterLimit", message);
    }

    [TestMethod]
    [DataRow(float.NaN, "DashOffset is NaN")]
    [DataRow(float.NegativeInfinity, "DashOffset is -Infinity")]
    public void InvalidDashOffset_IsRejected(float offset, string message)
    {
        AssertRejected(() => new StrokeStyle(1f, dashArray: [1f, 1f], dashOffset: offset), "dashOffset", message);
    }

    [TestMethod]
    [DataRow(new[] { 1f }, "DashArray has 1 entries")]
    [DataRow(new[] { 1f, 2f, 3f }, "DashArray has 3 entries")]
    [DataRow(new[] { 0f, 2f }, "DashArray[0] is 0")]
    [DataRow(new[] { 1f, 2f, 3f, -4f }, "DashArray[3] is -4")]
    [DataRow(new[] { 1f, float.NaN }, "DashArray[1] is NaN")]
    [DataRow(new[] { 1f, float.PositiveInfinity }, "DashArray[1] is Infinity")]
    [DataRow(new[] { float.MaxValue, float.MaxValue }, "The sum of DashArray is not finite")]
    public void InvalidDashArray_IsRejected(float[] dashes, string message)
    {
        AssertRejected(() => new StrokeStyle(1f, dashArray: dashes), "dashArray", message);
    }

    [TestMethod]
    public void UndefinedCapOrJoin_IsRejected()
    {
        ArgumentOutOfRangeException cap = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new StrokeStyle(1f, cap: (StrokeCap)3));
        ArgumentOutOfRangeException join = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new StrokeStyle(1f, join: (StrokeJoin)(-1)));

        Assert.AreEqual("cap", cap.ParamName);
        Assert.AreEqual("join", join.ParamName);
    }

    [TestMethod]
    public void EnumValues_AreStable()
    {
        CollectionAssert.AreEqual(s_capValues, Enum.GetValues<StrokeCap>().Select(v => $"{v}={(int)v}").ToArray());
        CollectionAssert.AreEqual(s_joinValues, Enum.GetValues<StrokeJoin>().Select(v => $"{v}={(int)v}").ToArray());
    }

    [TestMethod]
    public void Equality_IsStructural()
    {
        var style = new StrokeStyle(2f, StrokeCap.Square, StrokeJoin.Round, 3f, [4f, 2f], 1f, capsOnDashes: false);
        var same = new StrokeStyle(2f, StrokeCap.Square, StrokeJoin.Round, 3f, [4f, 2f], 1f, capsOnDashes: false);

        Assert.IsTrue(style.Equals(same));
        Assert.IsTrue(style == same);
        Assert.IsFalse(style != same);
        Assert.AreEqual(style.GetHashCode(), same.GetHashCode());
        Assert.IsFalse(style.Equals(null));
        Assert.IsFalse(style.Equals((object)"style"));

        StrokeStyle[] different =
        [
            new(2.5f, StrokeCap.Square, StrokeJoin.Round, 3f, [4f, 2f], 1f, capsOnDashes: false),
            new(2f, StrokeCap.Round, StrokeJoin.Round, 3f, [4f, 2f], 1f, capsOnDashes: false),
            new(2f, StrokeCap.Square, StrokeJoin.Bevel, 3f, [4f, 2f], 1f, capsOnDashes: false),
            new(2f, StrokeCap.Square, StrokeJoin.Round, 3.5f, [4f, 2f], 1f, capsOnDashes: false),
            new(2f, StrokeCap.Square, StrokeJoin.Round, 3f, [4f, 3f], 1f, capsOnDashes: false),
            new(2f, StrokeCap.Square, StrokeJoin.Round, 3f, [4f, 2f, 4f, 2f], 1f, capsOnDashes: false),
            new(2f, StrokeCap.Square, StrokeJoin.Round, 3f, [], 1f, capsOnDashes: false),
            new(2f, StrokeCap.Square, StrokeJoin.Round, 3f, [4f, 2f], 0f, capsOnDashes: false),
            new(2f, StrokeCap.Square, StrokeJoin.Round, 3f, [4f, 2f], 1f, capsOnDashes: true),
        ];

        foreach (StrokeStyle other in different)
        {
            Assert.IsFalse(style.Equals(other), other.ToString());
            Assert.IsTrue(style != other, other.ToString());
        }
    }

    [TestMethod]
    public void Equality_ComparesFloatBits()
    {
        Assert.AreNotEqual(new StrokeStyle(1f, dashArray: [1f, 1f], dashOffset: 0f), new StrokeStyle(1f, dashArray: [1f, 1f], dashOffset: -0f));
    }

    [TestMethod]
    public void ToString_IsInvariant()
    {
        var style = new StrokeStyle(2.5f, StrokeCap.Round, StrokeJoin.Bevel, 4f, [6f, 2.5f], -1f);
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            odd.NumberFormat.NumberDecimalSeparator = ",";
            odd.NumberFormat.NegativeSign = "~";
            CultureInfo.CurrentCulture = odd;

            Assert.AreEqual(
                "StrokeStyle { Width = 2.5, Cap = Round, Join = Bevel, MiterLimit = 4, DashArray = [6, 2.5], DashOffset = -1, CapsOnDashes = True }",
                style.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static void AssertRejected(Func<StrokeStyle> create, string parameter, string message)
    {
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => create());
        Assert.AreEqual(parameter, error.ParamName);
        StringAssert.Contains(error.Message, message);
        StringAssert.Contains(error.Message, "FR-DLS-013");
    }
}
