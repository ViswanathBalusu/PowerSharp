// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paths;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-020")]
[Requirement("FR-DLS-022")]
public sealed class PathBuilderTests
{
    private static readonly Vector2 s_a = new(1f, 2f);
    private static readonly Vector2 s_b = new(10f, 2f);
    private static readonly Vector2 s_c = new(10f, 12f);
    private static readonly Vector2 s_d = new(1f, 12f);
    private static readonly string[] s_verbValues = ["MoveTo=0", "LineTo=1", "QuadTo=2", "CubicTo=3", "Close=4"];
    private static readonly string[] s_fillRuleValues = ["NonZero=0", "EvenOdd=1"];

    private static PathVerb[] Verbs(Path path)
    {
        return path.Verbs.ToArray();
    }

    private static Vector2[] Points(Path path)
    {
        return path.Points.ToArray();
    }

    [TestMethod]
    public void EveryVerb_IsRecordedWithItsPointsInOrder()
    {
        var path = new PathBuilder()
            .MoveTo(s_a)
            .LineTo(s_b)
            .QuadTo(s_c, s_d)
            .CubicTo(s_b, s_c, s_a)
            .Close()
            .ToPath();

        CollectionAssert.AreEqual(
            new[] { PathVerb.MoveTo, PathVerb.LineTo, PathVerb.QuadTo, PathVerb.CubicTo, PathVerb.Close },
            Verbs(path));
        CollectionAssert.AreEqual(new[] { s_a, s_b, s_c, s_d, s_b, s_c, s_a }, Points(path));
        Assert.AreEqual(5, path.VerbCount);
        Assert.AreEqual(7, path.PointCount);
        Assert.AreEqual(1, path.SubpathCount);
        Assert.IsFalse(path.IsEmpty);
    }

    [TestMethod]
    public void PointCount_MatchesTheVerbs()
    {
        Assert.AreEqual(1, PathVerb.MoveTo.PointCount());
        Assert.AreEqual(1, PathVerb.LineTo.PointCount());
        Assert.AreEqual(2, PathVerb.QuadTo.PointCount());
        Assert.AreEqual(3, PathVerb.CubicTo.PointCount());
        Assert.AreEqual(0, PathVerb.Close.PointCount());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((PathVerb)5).PointCount());
    }

    [TestMethod]
    public void Verbs_AreOneByteWithStableValues()
    {
        Assert.AreEqual(typeof(byte), Enum.GetUnderlyingType(typeof(PathVerb)));
        CollectionAssert.AreEqual(s_verbValues, Enum.GetValues<PathVerb>().Select(v => $"{v}={(int)v}").ToArray());
        CollectionAssert.AreEqual(s_fillRuleValues, Enum.GetValues<FillRule>().Select(v => $"{v}={(int)v}").ToArray());
    }

    [TestMethod]
    public void EmptyBuilder_GivesTheSharedEmptyPath()
    {
        var path = new PathBuilder().ToPath();

        Assert.AreSame(Path.Empty, path);
        Assert.IsTrue(path.IsEmpty);
        Assert.AreEqual(0, path.VerbCount);
        Assert.AreEqual(0, path.PointCount);
        Assert.AreEqual(0, path.SubpathCount);
        Assert.AreEqual(string.Empty, path.ToString());
    }

    [TestMethod]
    public void Close_ThenDrawing_StartsTheNextSubpathAtTheClosedSubpathsStart()
    {
        PathBuilder builder = new PathBuilder().MoveTo(s_a).LineTo(s_b).LineTo(s_c).Close();

        Assert.AreEqual(s_a, builder.CurrentPoint);

        var path = builder.LineTo(s_d).ToPath();

        CollectionAssert.AreEqual(
            new[] { PathVerb.MoveTo, PathVerb.LineTo, PathVerb.LineTo, PathVerb.Close, PathVerb.MoveTo, PathVerb.LineTo },
            Verbs(path));
        CollectionAssert.AreEqual(new[] { s_a, s_b, s_c, s_a, s_d }, Points(path));
        Assert.AreEqual(2, path.SubpathCount);
    }

    [TestMethod]
    public void Close_ThenMoveTo_StartsWhereTheMoveToSays()
    {
        var path = new PathBuilder().MoveTo(s_a).LineTo(s_b).Close().MoveTo(s_c).LineTo(s_d).ToPath();

        CollectionAssert.AreEqual(
            new[] { PathVerb.MoveTo, PathVerb.LineTo, PathVerb.Close, PathVerb.MoveTo, PathVerb.LineTo },
            Verbs(path));
        CollectionAssert.AreEqual(new[] { s_a, s_b, s_c, s_d }, Points(path));
    }

    [TestMethod]
    public void Close_WithoutAnOpenSubpath_DoesNothing()
    {
        var atStart = new PathBuilder().Close().ToPath();
        var twice = new PathBuilder().MoveTo(s_a).LineTo(s_b).Close().Close().ToPath();

        Assert.AreSame(Path.Empty, atStart);
        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.LineTo, PathVerb.Close }, Verbs(twice));
    }

    [TestMethod]
    public void DrawingWithoutMoveTo_InsertsAMoveToAtTheOrigin()
    {
        var line = new PathBuilder().LineTo(s_b).ToPath();
        var quad = new PathBuilder().QuadTo(s_b, s_c).ToPath();
        var cubic = new PathBuilder().CubicTo(s_b, s_c, s_d).ToPath();

        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.LineTo }, Verbs(line));
        CollectionAssert.AreEqual(new[] { Vector2.Zero, s_b }, Points(line));
        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.QuadTo }, Verbs(quad));
        CollectionAssert.AreEqual(new[] { Vector2.Zero, s_b, s_c }, Points(quad));
        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.CubicTo }, Verbs(cubic));
        CollectionAssert.AreEqual(new[] { Vector2.Zero, s_b, s_c, s_d }, Points(cubic));
    }

    [TestMethod]
    public void ZeroLengthSubpaths_AreKept()
    {
        var closedDot = new PathBuilder().MoveTo(s_a).Close().ToPath();
        var lineDot = new PathBuilder().MoveTo(s_a).LineTo(s_a).ToPath();
        var curveDot = new PathBuilder().MoveTo(s_a).CubicTo(s_a, s_a, s_a).ToPath();
        var twoDots = new PathBuilder().MoveTo(s_a).Close().MoveTo(s_b).Close().ToPath();

        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.Close }, Verbs(closedDot));
        CollectionAssert.AreEqual(new[] { s_a }, Points(closedDot));
        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.LineTo }, Verbs(lineDot));
        CollectionAssert.AreEqual(new[] { s_a, s_a }, Points(lineDot));
        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.CubicTo }, Verbs(curveDot));
        Assert.AreEqual(2, twoDots.SubpathCount);
        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.Close, PathVerb.MoveTo, PathVerb.Close }, Verbs(twoDots));
    }

    [TestMethod]
    public void MoveToAfterMoveTo_ReplacesThePendingStart()
    {
        var path = new PathBuilder().MoveTo(s_a).MoveTo(s_b).LineTo(s_c).ToPath();

        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.LineTo }, Verbs(path));
        CollectionAssert.AreEqual(new[] { s_b, s_c }, Points(path));
    }

    [TestMethod]
    public void TrailingMoveTo_IsLeftOutOfThePathButKeptInTheBuilder()
    {
        PathBuilder builder = new PathBuilder().MoveTo(s_a).LineTo(s_b).MoveTo(s_c);

        var withoutTail = builder.ToPath();
        var continued = builder.LineTo(s_d).ToPath();

        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.LineTo }, Verbs(withoutTail));
        CollectionAssert.AreEqual(new[] { s_a, s_b }, Points(withoutTail));
        Assert.AreEqual(1, withoutTail.SubpathCount);
        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.LineTo, PathVerb.MoveTo, PathVerb.LineTo }, Verbs(continued));
        CollectionAssert.AreEqual(new[] { s_a, s_b, s_c, s_d }, Points(continued));
        Assert.AreSame(Path.Empty, new PathBuilder().MoveTo(s_a).ToPath());
    }

    [TestMethod]
    public void CurrentPoint_FollowsTheLastVerb()
    {
        var builder = new PathBuilder();
        Assert.AreEqual(Vector2.Zero, builder.CurrentPoint);

        builder.MoveTo(s_a);
        Assert.AreEqual(s_a, builder.CurrentPoint);
        builder.QuadTo(s_b, s_c);
        Assert.AreEqual(s_c, builder.CurrentPoint);
        builder.CubicTo(s_a, s_b, s_d);
        Assert.AreEqual(s_d, builder.CurrentPoint);
        builder.Close();
        Assert.AreEqual(s_a, builder.CurrentPoint);
        builder.Clear();
        Assert.AreEqual(Vector2.Zero, builder.CurrentPoint);
    }

    [TestMethod]
    public void ToPath_CopiesSoTheBuilderCanContinueOrBeReused()
    {
        PathBuilder builder = new PathBuilder().MoveTo(s_a).LineTo(s_b);
        var first = builder.ToPath();
        PathVerb[] firstVerbs = Verbs(first);
        Vector2[] firstPoints = Points(first);

        builder.LineTo(s_c).Close();
        var second = builder.ToPath();
        builder.Clear().MoveTo(s_d).LineTo(s_a);
        var third = builder.ToPath();

        CollectionAssert.AreEqual(firstVerbs, Verbs(first));
        CollectionAssert.AreEqual(firstPoints, Points(first));
        Assert.AreEqual(4, second.VerbCount);
        CollectionAssert.AreEqual(new[] { s_d, s_a }, Points(third));
        Assert.AreEqual(1, third.SubpathCount);
    }

    [TestMethod]
    public void Clear_ForgetsTheClosedSubpathStart()
    {
        var path = new PathBuilder().MoveTo(s_a).LineTo(s_b).Close().Clear().LineTo(s_c).ToPath();

        CollectionAssert.AreEqual(new[] { Vector2.Zero, s_c }, Points(path));
    }

    [TestMethod]
    [DataRow(float.NaN, 0f, "X")]
    [DataRow(0f, float.NaN, "Y")]
    [DataRow(float.PositiveInfinity, 0f, "X")]
    [DataRow(0f, float.NegativeInfinity, "Y")]
    public void NonFinitePoints_AreRejectedNamingParameterAndComponent(float x, float y, string component)
    {
        var bad = new Vector2(x, y);
        PathBuilder builder = new PathBuilder().MoveTo(s_a).LineTo(s_b);

        AssertRejected(() => builder.MoveTo(bad), "point", component);
        AssertRejected(() => builder.LineTo(bad), "point", component);
        AssertRejected(() => builder.QuadTo(bad, s_c), "control", component);
        AssertRejected(() => builder.QuadTo(s_c, bad), "end", component);
        AssertRejected(() => builder.CubicTo(bad, s_c, s_d), "control1", component);
        AssertRejected(() => builder.CubicTo(s_c, bad, s_d), "control2", component);
        AssertRejected(() => builder.CubicTo(s_c, s_d, bad), "end", component);

        // A rejected call leaves the builder unchanged.
        var path = builder.ToPath();
        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.LineTo }, Verbs(path));
        CollectionAssert.AreEqual(new[] { s_a, s_b }, Points(path));
        Assert.AreEqual(s_b, builder.CurrentPoint);
    }

    [TestMethod]
    public void Equality_IsStructuralOverVerbsAndPoints()
    {
        var first = new PathBuilder().MoveTo(s_a).LineTo(s_b).QuadTo(s_c, s_d).Close().ToPath();
        var same = new PathBuilder().MoveTo(s_a).LineTo(s_b).QuadTo(s_c, s_d).Close().ToPath();
        var unclosed = new PathBuilder().MoveTo(s_a).LineTo(s_b).QuadTo(s_c, s_d).ToPath();
        var moved = new PathBuilder().MoveTo(s_a).LineTo(s_b).QuadTo(s_c, s_a).Close().ToPath();
        var lineInsteadOfQuad = new PathBuilder().MoveTo(s_a).LineTo(s_b).LineTo(s_c).LineTo(s_d).Close().ToPath();

        Assert.AreNotSame(first, same);
        Assert.IsTrue(first.Equals(same));
        Assert.IsTrue(first.Equals((object)same));
        Assert.IsTrue(first == same);
        Assert.IsFalse(first != same);
        Assert.AreEqual(first.GetHashCode(), same.GetHashCode());
        Assert.IsFalse(first.Equals(unclosed));
        Assert.IsFalse(first.Equals(moved));
        Assert.IsFalse(first.Equals(lineInsteadOfQuad));
        Assert.IsFalse(first.Equals(null));
        Assert.IsFalse(first.Equals("M 1 2"));
        Assert.IsTrue(first != null);
        Assert.IsTrue((Path?)null == null);
        Assert.IsTrue(Path.Empty.Equals(new PathBuilder().ToPath()));
    }

    [TestMethod]
    public void Equality_ComparesFloatBits()
    {
        var positive = new PathBuilder().MoveTo(new Vector2(0f, 1f)).LineTo(s_b).ToPath();
        var negative = new PathBuilder().MoveTo(new Vector2(-0f, 1f)).LineTo(s_b).ToPath();

        Assert.IsFalse(positive.Equals(negative));
        Assert.AreNotEqual(positive, negative);
    }

    [TestMethod]
    public void HashSet_FindsStructurallyEqualPaths()
    {
        var set = new HashSet<Path>();
        for (int i = 0; i < 100; i++)
        {
            set.Add(new PathBuilder().MoveTo(new Vector2(i % 10, 0f)).LineTo(s_b).ToPath());
        }

        Assert.HasCount(10, set);
    }

    [TestMethod]
    public void ToString_IsSvgLikeAndInvariant()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(0.5f, -1f))
            .LineTo(new Vector2(10f, 0f))
            .QuadTo(new Vector2(10f, 5f), new Vector2(5f, 5f))
            .CubicTo(new Vector2(0f, 5f), new Vector2(0f, 2.25f), new Vector2(0.5f, -1f))
            .Close()
            .ToPath();

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            odd.NumberFormat.NumberDecimalSeparator = ",";
            odd.NumberFormat.NegativeSign = "~";
            CultureInfo.CurrentCulture = odd;

            Assert.AreEqual("M 0.5 -1 L 10 0 Q 10 5 5 5 C 0 5 0 2.25 0.5 -1 Z", path.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static void AssertRejected(Action action, string parameter, string component)
    {
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(action);
        Assert.AreEqual(parameter, error.ParamName);
        StringAssert.Contains(error.Message, $"{parameter}.{component} is ");
        StringAssert.Contains(error.Message, "FR-DLS-013");
    }
}
