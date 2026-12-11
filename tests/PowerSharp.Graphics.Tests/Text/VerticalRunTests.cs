// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Text;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-064")]
public sealed class VerticalRunTests
{
    // Two ideographs, two sideways Latin letters and one more ideograph, in a column 10 points wide per em.
    private const string Text = "日本AB語";

    private static readonly BoxGlyphFontFace s_face = BoxGlyphFontFace.Default;

    private static VerticalGlyphForm[] MixedForms()
    {
        return [VerticalGlyphForm.Upright, VerticalGlyphForm.Upright, VerticalGlyphForm.Rotated90, VerticalGlyphForm.Rotated90, VerticalGlyphForm.Upright];
    }

    private static GlyphRun MakeVertical(
        PointF? origin = null,
        VerticalGlyphForm[]? forms = null,
        GlyphPositions? positions = null,
        GlyphOrientation orientation = GlyphOrientation.Vertical)
    {
        // Ideographs advance one em (10 points); the sideways Latin letters advance 6 points each.
        GlyphPositions glyphPositions = positions ?? GlyphPositions.FromAdvances([10f, 10f, 6f, 6f, 10f]);
        return GlyphRun.Create(
            s_face,
            10f,
            [101u, 102u, 103u, 104u, 105u],
            glyphPositions,
            origin ?? new PointF(100f, 50f),
            orientation,
            0,
            "ja",
            Text,
            [new(0, 1), new(1, 1), new(2, 1), new(3, 1), new(4, 1)],
            forms ?? MixedForms());
    }

    [TestMethod]
    public void Create_MixedUprightAndRotatedGlyphsAreStored()
    {
        GlyphRun run = MakeVertical();

        Assert.AreEqual(GlyphOrientation.Vertical, run.Orientation);
        CollectionAssert.AreEqual(MixedForms(), run.GlyphForms.ToArray());
        Assert.AreEqual(VerticalGlyphForm.Upright, run.GetGlyphForm(0));
        Assert.AreEqual(VerticalGlyphForm.Rotated90, run.GetGlyphForm(2));
        Assert.AreEqual(VerticalGlyphForm.Rotated90, run.GetGlyphForm(3));
        Assert.AreEqual(VerticalGlyphForm.Upright, run.GetGlyphForm(4));
    }

    [TestMethod]
    public void GetGlyphOrigin_VerticalAdvancesAccumulateDownTheCenterLine()
    {
        GlyphRun run = MakeVertical();

        Assert.AreEqual(new PointF(100f, 50f), run.GetGlyphOrigin(0));
        Assert.AreEqual(new PointF(100f, 60f), run.GetGlyphOrigin(1));
        Assert.AreEqual(new PointF(100f, 70f), run.GetGlyphOrigin(2));
        Assert.AreEqual(new PointF(100f, 76f), run.GetGlyphOrigin(3));
        Assert.AreEqual(new PointF(100f, 82f), run.GetGlyphOrigin(4));
    }

    [TestMethod]
    public void GetGlyphOrigin_VerticalOffsetsMoveTheGlyphWithoutMovingThePen()
    {
        var positions = GlyphPositions.Create(
            [10f, 10f, 6f, 6f, 10f],
            [default, new PointF(0.5f, -1f), default, new PointF(-2f, 0.25f), default]);
        GlyphRun run = MakeVertical(positions: positions);

        Assert.AreEqual(new PointF(100f, 50f), run.GetGlyphOrigin(0));
        Assert.AreEqual(new PointF(100.5f, 59f), run.GetGlyphOrigin(1));
        Assert.AreEqual(new PointF(100f, 70f), run.GetGlyphOrigin(2));
        Assert.AreEqual(new PointF(98f, 76.25f), run.GetGlyphOrigin(3));
        Assert.AreEqual(new PointF(100f, 82f), run.GetGlyphOrigin(4));
    }

    [TestMethod]
    public void GetGlyphOrigin_HorizontalAdvancesAccumulateAlongTheBaseline()
    {
        var positions = GlyphPositions.Create(
            [6f, 6f, 6f, 3f, 6f],
            [default, default, new PointF(0.5f, -1f), default, default]);
        GlyphRun run = MakeVertical(positions: positions, forms: new VerticalGlyphForm[5], orientation: GlyphOrientation.Horizontal);

        Assert.AreEqual(new PointF(100f, 50f), run.GetGlyphOrigin(0));
        Assert.AreEqual(new PointF(106f, 50f), run.GetGlyphOrigin(1));
        Assert.AreEqual(new PointF(112.5f, 49f), run.GetGlyphOrigin(2));
        Assert.AreEqual(new PointF(118f, 50f), run.GetGlyphOrigin(3));
        Assert.AreEqual(new PointF(121f, 50f), run.GetGlyphOrigin(4));
    }

    [TestMethod]
    public void GetGlyphOrigin_AdvancesOfTheFaceGiveOneEmPerIdeographInAColumn()
    {
        float em = 10f;
        float advance = s_face.GetVerticalAdvance(101u) * em;
        GlyphRun run = MakeVertical(positions: GlyphPositions.FromAdvances([advance, advance, advance, advance, advance]));

        for (int i = 0; i < 5; i++)
        {
            Assert.AreEqual(new PointF(100f, 50f + (i * 10f)), run.GetGlyphOrigin(i));
        }
    }

    [TestMethod]
    public void CopyGlyphOrigins_MatchesGetGlyphOriginForBothOrientations()
    {
        var positions = GlyphPositions.Create(
            [0.1f, 0.2f, 0.3f, 0.7f, 1.1f],
            [new PointF(0.1f, 0.2f), default, new PointF(-0.3f, 0.4f), default, new PointF(0.5f, -0.6f)]);

        foreach (GlyphOrientation orientation in new[] { GlyphOrientation.Horizontal, GlyphOrientation.Vertical })
        {
            GlyphRun run = MakeVertical(positions: positions, forms: new VerticalGlyphForm[5], orientation: orientation);
            var origins = new PointF[7];
            origins[5] = new PointF(-1f, -1f);

            run.CopyGlyphOrigins(origins);

            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(run.GetGlyphOrigin(i), origins[i], $"{orientation} glyph {i}");
            }

            Assert.AreEqual(new PointF(-1f, -1f), origins[5]);
            Assert.AreEqual(default, origins[6]);
        }
    }

    [TestMethod]
    public void CopyGlyphOrigins_ShortDestinationIsRejected()
    {
        GlyphRun run = MakeVertical();

        Assert.ThrowsExactly<ArgumentException>(() => run.CopyGlyphOrigins(new PointF[4]));
        run.CopyGlyphOrigins(new PointF[5]);
    }

    [TestMethod]
    public void GetGlyphOrigin_RunWithoutGlyphsHasNoOrigins()
    {
        var run = GlyphRun.Create(s_face, 10f, [], GlyphPositions.Empty, new PointF(1f, 2f), GlyphOrientation.Vertical, 0, null, string.Empty, []);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.GetGlyphOrigin(0));
        run.CopyGlyphOrigins([]);
    }

    [TestMethod]
    public void Indexers_RejectOutOfRangeIndexes()
    {
        GlyphRun run = MakeVertical();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.GetGlyphOrigin(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.GetGlyphOrigin(5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.GetGlyphForm(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.GetGlyphForm(5));
    }

    [TestMethod]
    public void Create_RotatedGlyphInAHorizontalRunIsRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => MakeVertical(orientation: GlyphOrientation.Horizontal));
        _ = MakeVertical(forms: new VerticalGlyphForm[5], orientation: GlyphOrientation.Horizontal);
    }

    [TestMethod]
    public void Create_MismatchedOrUndefinedFormsAreRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => MakeVertical(forms: new VerticalGlyphForm[4]));
        Assert.ThrowsExactly<ArgumentException>(() => MakeVertical(forms: new VerticalGlyphForm[6]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MakeVertical(forms: [VerticalGlyphForm.Upright, VerticalGlyphForm.Upright, (VerticalGlyphForm)2, VerticalGlyphForm.Upright, VerticalGlyphForm.Upright]));
    }

    [TestMethod]
    public void Create_WithoutFormsMakesEveryGlyphUpright()
    {
        var run = GlyphRun.Create(
            s_face,
            10f,
            [1u, 2u],
            GlyphPositions.FromAdvances([10f, 10f]),
            default,
            GlyphOrientation.Vertical,
            0,
            null,
            "ab",
            [new(0, 1), new(1, 1)]);

        CollectionAssert.AreEqual(new VerticalGlyphForm[2], run.GlyphForms.ToArray());
        Assert.AreEqual(run, GlyphRun.Create(s_face, 10f, [1u, 2u], GlyphPositions.FromAdvances([10f, 10f]), default, GlyphOrientation.Vertical, 0, null, "ab", [new(0, 1), new(1, 1)], new VerticalGlyphForm[2]));
    }

    [TestMethod]
    public void Create_CopiesTheForms()
    {
        VerticalGlyphForm[] forms = MixedForms();
        GlyphRun run = MakeVertical(forms: forms);

        forms[0] = VerticalGlyphForm.Rotated90;

        Assert.AreEqual(VerticalGlyphForm.Upright, run.GetGlyphForm(0));
    }

    [TestMethod]
    public void Equality_FormsArePartOfTheIdentityOfARun()
    {
        GlyphRun first = MakeVertical();
        GlyphRun same = MakeVertical();
        VerticalGlyphForm[] flipped = MixedForms();
        flipped[4] = VerticalGlyphForm.Rotated90;
        GlyphRun other = MakeVertical(forms: flipped);

        Assert.AreEqual(first, same);
        Assert.AreEqual(first.GetHashCode(), same.GetHashCode());
        Assert.AreNotEqual(first, other);
        Assert.AreNotEqual(first, MakeVertical(forms: new VerticalGlyphForm[5]));
    }

    [TestMethod]
    public void EnumValuesAreStable()
    {
        Assert.AreEqual(0, (int)VerticalGlyphForm.Upright);
        Assert.AreEqual(1, (int)VerticalGlyphForm.Rotated90);
        Assert.AreEqual(0, (int)GlyphOrientation.Horizontal);
        Assert.AreEqual(1, (int)GlyphOrientation.Vertical);
    }
}
