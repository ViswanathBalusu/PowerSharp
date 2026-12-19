// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// Adjust values and adjustment metadata of preset geometry (T09.03.06): declared values override defaults by name, unknown names
/// are kept and ignored, out-of-range values are kept and limited only by the preset's <c>pin</c> guides (<c>roundRect</c>,
/// <c>rightArrow</c>), <see cref="PresetGeometry.DescribeAdjustments()"/> reports defaults, values, the limits of the bound handle
/// and the unit, and changing the preset resets the adjust values unless values are supplied. Expected values come from
/// ECMA-376 <c>presetShapeDefinitions.xml</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-083")]
[Requirement("FR-SHP-084")]
[Requirement("FR-SHP-085")]
[Requirement("FR-SHP-088")]
public sealed class AdjustValueTests
{
    private static readonly Length s_wide = new(2_743_200);
    private static readonly Length s_inch = new(914_400);

    private static GeometryGuide Gd(string name, string fmla)
    {
        return new GeometryGuide(name, GuideFormula.Parse(fmla, name));
    }

    private static EvaluatedSegment[] Segments(PresetGeometry geometry, Length width, Length height)
    {
        return [.. GeometryEvaluator.Evaluate(geometry, width, height).Paths.SelectMany(static p => p.Segments)];
    }

    // ------------------------------------------------------------------ override by name

    [TestMethod]
    public void DeclaredValue_OverridesTheDefaultByName()
    {
        PresetGeometry geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 30_000);

        Assert.AreEqual(30_000L, geometry.GetAdjustment("adj"));
        EvaluatedGeometry g = GeometryEvaluator.Evaluate(geometry, s_wide, s_inch);
        Assert.AreEqual(914_400.0 * 30_000 / 100_000, g.GetGuide("x1"));
    }

    [TestMethod]
    public void Default_IsThePresetValueWhenNothingIsDeclared()
    {
        var geometry = PresetGeometry.Create(PresetShape.RightArrow);

        Assert.IsEmpty(geometry.Adjustments);
        Assert.AreEqual(50_000L, geometry.GetAdjustment("adj1"));
        Assert.AreEqual(50_000L, geometry.GetAdjustment("adj2"));
    }

    [TestMethod]
    public void NameDeclaredTwice_TheLastWins()
    {
        var geometry = new PresetGeometry(PresetShape.RoundRectangle, [Gd("adj", "val 10000"), Gd("adj", "val 20000")]);

        Assert.AreEqual(20_000L, geometry.GetAdjustment("adj"));
        Assert.AreEqual(20_000.0, GeometryEvaluator.Evaluate(geometry, s_inch, s_inch).GetGuide("adj"));
    }

    [TestMethod]
    public void WithAdjustment_ReplacesTheFirstDeclarationAndRemovesLaterOnes()
    {
        var geometry = new PresetGeometry(PresetShape.RightArrow, [Gd("adj1", "val 1"), Gd("adj2", "val 2"), Gd("adj1", "val 3")]);

        PresetGeometry changed = geometry.WithAdjustment("adj1", 40_000);

        CollectionAssert.AreEqual(new[] { Gd("adj1", "val 40000"), Gd("adj2", "val 2") }, changed.Adjustments.ToArray());
        Assert.HasCount(3, geometry.Adjustments, "the original is unchanged");
    }

    [TestMethod]
    public void DeclaredFormula_SeesTheBuiltInAngles()
    {
        var geometry = new PresetGeometry(PresetShape.Pie, [Gd("adj2", "*/ cd4 1 2")]);

        Assert.AreEqual(2_700_000L, geometry.GetAdjustment("adj2"));
    }

    // ------------------------------------------------------------------ unknown names

    [TestMethod]
    public void UnknownName_IsKeptAndIgnoredInEvaluation()
    {
        var withUnknown = new PresetGeometry(PresetShape.RoundRectangle, [Gd("foo", "val 5"), Gd("adj", "val 25000")]);
        PresetGeometry without = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 25_000);

        Assert.AreEqual("foo", withUnknown.Adjustments[0].Name);
        Assert.AreEqual(5L, withUnknown.GetAdjustment("foo"));
        CollectionAssert.AreEqual(Segments(without, s_wide, s_inch), Segments(withUnknown, s_wide, s_inch));
        Assert.HasCount(1, withUnknown.DescribeAdjustments(), "only the preset's own adjust values are described");
    }

    [TestMethod]
    public void WithAdjustment_OfANameThePresetDoesNotDefine_ListsTheNames()
    {
        var geometry = PresetGeometry.Create(PresetShape.RightArrow);

        ArgumentException error = Assert.Throws<ArgumentException>(() => geometry.WithAdjustment("adj", 1));

        Assert.Contains("adj1, adj2", error.Message);
        Assert.Throws<ArgumentException>(() => geometry.GetAdjustment("adj3"));
        Assert.Throws<ArgumentException>(() => geometry.WithAdjustment(string.Empty, 1));
        Assert.Throws<ArgumentNullException>(() => geometry.WithAdjustment(null!, 1));
    }

    [TestMethod]
    public void UnknownPreset_KeepsAnyAdjustValueAndEvaluatesAsRect()
    {
        PresetGeometry geometry = new PresetGeometry(PresetShape.Unknown, [], "futureShape").WithAdjustment("adj", 7);

        Assert.AreEqual("futureShape", geometry.RawToken);
        Assert.AreEqual(7L, geometry.GetAdjustment("adj"));
        Assert.IsEmpty(geometry.DescribeAdjustments());
        CollectionAssert.AreEqual(Segments(PresetGeometry.Create(PresetShape.Rectangle), s_inch, s_inch), Segments(geometry, s_inch, s_inch));
    }

    // ------------------------------------------------------------------ out-of-range values

    [TestMethod]
    [DataRow(80_000L, 50_000L)]
    [DataRow(-1_000L, 0L)]
    public void RoundRect_OutOfRangeValue_IsKeptAndLimitedOnlyByThePinGuide(long declared, long limited)
    {
        PresetGeometry outOfRange = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", declared);
        PresetGeometry atLimit = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", limited);

        Assert.AreEqual(declared, outOfRange.GetAdjustment("adj"));
        Assert.AreEqual(declared, outOfRange.DescribeAdjustments()[0].Value);
        EvaluatedGeometry g = GeometryEvaluator.Evaluate(outOfRange, s_wide, s_inch);
        Assert.AreEqual((double)declared, g.GetGuide("adj"));
        Assert.AreEqual((double)limited, g.GetGuide("a"));
        CollectionAssert.AreEqual(Segments(atLimit, s_wide, s_inch), Segments(outOfRange, s_wide, s_inch));
    }

    [TestMethod]
    public void RightArrow_OutOfRangeValues_AreLimitedOnlyByThePinGuides()
    {
        // At 2,743,200 × 914,400, maxAdj2 = 100,000·w/ss = 300,000.
        PresetGeometry outOfRange = PresetGeometry.Create(PresetShape.RightArrow).WithAdjustment("adj1", 150_000).WithAdjustment("adj2", 400_000);
        PresetGeometry atLimit = PresetGeometry.Create(PresetShape.RightArrow).WithAdjustment("adj1", 100_000).WithAdjustment("adj2", 300_000);

        Assert.AreEqual(150_000L, outOfRange.GetAdjustment("adj1"));
        Assert.AreEqual(400_000L, outOfRange.GetAdjustment("adj2"));
        CollectionAssert.AreEqual(Segments(atLimit, s_wide, s_inch), Segments(outOfRange, s_wide, s_inch));

        // In a square frame maxAdj2 is 100,000, so the same declared value is limited further.
        EvaluatedGeometry square = GeometryEvaluator.Evaluate(outOfRange, s_inch, s_inch);
        Assert.AreEqual(100_000.0, square.GetGuide("a2"));
    }

    [TestMethod]
    public void WithAdjustment_BeyondWhatAFormulaHolds_Throws()
    {
        var geometry = PresetGeometry.Create(PresetShape.RoundRectangle);

        Assert.Throws<ArgumentOutOfRangeException>(() => geometry.WithAdjustment("adj", GeometryValue.MaxLiteralMagnitude + 1));
        Assert.AreEqual(-GeometryValue.MaxLiteralMagnitude, geometry.WithAdjustment("adj", -GeometryValue.MaxLiteralMagnitude).GetAdjustment("adj"));
    }

    // ------------------------------------------------------------------ DescribeAdjustments

    [TestMethod]
    public void Describe_RoundRect_ReportsDefaultValueLimitsUnitAndHandle()
    {
        PresetGeometry geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 80_000);

        AdjustmentInfo info = geometry.DescribeAdjustments().Single();

        Assert.AreEqual(new AdjustmentInfo("adj", 16_667, 80_000, 0, 50_000, AdjustmentUnit.ShortSideRatio, AdjustmentRole.CornerSize, 0), info);
    }

    [TestMethod]
    public void Describe_RightArrow_WithASize_EvaluatesSizeDependentLimits()
    {
        IReadOnlyList<AdjustmentInfo> infos = PresetGeometry.Create(PresetShape.RightArrow).DescribeAdjustments(s_wide, s_inch);

        Assert.HasCount(2, infos);
        Assert.AreEqual(new AdjustmentInfo("adj1", 50_000, 50_000, 0, 100_000, AdjustmentUnit.HeightRatio, AdjustmentRole.ArrowTailThickness, 0), infos[0]);
        Assert.AreEqual(new AdjustmentInfo("adj2", 50_000, 50_000, 0, 300_000, AdjustmentUnit.ShortSideRatio, AdjustmentRole.ArrowheadLength, 1), infos[1]);
    }

    [TestMethod]
    public void Describe_RightArrow_WithoutASize_LeavesSizeDependentLimitsOut()
    {
        IReadOnlyList<AdjustmentInfo> infos = PresetGeometry.Create(PresetShape.RightArrow).DescribeAdjustments();

        Assert.AreEqual(100_000L, infos[0].Maximum);
        Assert.AreEqual(0L, infos[1].Minimum);
        Assert.IsNull(infos[1].Maximum, "maxAdj2 = 100,000·w/ss depends on the size");
    }

    [TestMethod]
    public void Describe_PolarHandles_ReportAnglesAndRadius()
    {
        IReadOnlyList<AdjustmentInfo> pie = PresetGeometry.Create(PresetShape.Pie).DescribeAdjustments();
        IReadOnlyList<AdjustmentInfo> blockArc = PresetGeometry.Create(PresetShape.BlockArc).DescribeAdjustments();

        Assert.AreEqual(new AdjustmentInfo("adj1", 0, 0, 0, 21_599_999, AdjustmentUnit.Angle, AdjustmentRole.StartAngle, 0), pie[0]);
        Assert.AreEqual(new AdjustmentInfo("adj2", 16_200_000, 16_200_000, 0, 21_599_999, AdjustmentUnit.Angle, AdjustmentRole.EndAngle, 1), pie[1]);
        Assert.AreEqual(new AdjustmentInfo("adj2", 0, 0, 0, 21_599_999, AdjustmentUnit.Angle, AdjustmentRole.EndAngle, 1), blockArc[1]);
        Assert.AreEqual(new AdjustmentInfo("adj3", 25_000, 25_000, 0, 50_000, AdjustmentUnit.ShortSideRatio, AdjustmentRole.Thickness, 1), blockArc[2]);
    }

    [TestMethod]
    public void Describe_UnitsFollowTheSideTheValueScales()
    {
        Assert.AreEqual(AdjustmentUnit.WidthRatio, PresetGeometry.Create(PresetShape.Triangle).DescribeAdjustments()[0].Unit);
        AdjustmentInfo connector = PresetGeometry.Create(PresetShape.BentConnector3).DescribeAdjustments()[0];
        Assert.AreEqual(AdjustmentUnit.WidthRatio, connector.Unit);
        Assert.AreEqual(-2_147_483_647L, connector.Minimum);
        Assert.AreEqual(2_147_483_647L, connector.Maximum);
        Assert.IsEmpty(PresetGeometry.Create(PresetShape.Rectangle).DescribeAdjustments());
    }

    [TestMethod]
    public void Describe_EveryPreset_HasOneEntryPerAdjustValue()
    {
        foreach (PresetShape preset in Enum.GetValues<PresetShape>())
        {
            var geometry = PresetGeometry.Create(preset);
            IReadOnlyList<AdjustmentInfo> infos = geometry.DescribeAdjustments(s_wide, s_inch);

            Assert.AreEqual(GuideProgram.ForPreset(preset).AdjustCount, infos.Count, preset.ToString());
            foreach (AdjustmentInfo info in infos)
            {
                Assert.AreEqual(info.DefaultValue, info.Value, preset.ToString());
                Assert.AreEqual(info.DefaultValue, geometry.GetAdjustment(info.Name), preset.ToString());
                Assert.IsTrue(info.Minimum is null || info.Maximum is null || info.Minimum <= info.Maximum, preset + " " + info.Name);
            }
        }
    }

    // ------------------------------------------------------------------ changing the preset

    [TestMethod]
    public void WithPreset_ResetsTheAdjustValuesToTheNewDefaults()
    {
        PresetGeometry roundRect = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 40_000);

        PresetGeometry arrow = roundRect.WithPreset(PresetShape.RightArrow);

        Assert.AreEqual(PresetShape.RightArrow, arrow.Preset);
        Assert.IsEmpty(arrow.Adjustments);
        Assert.AreEqual(50_000L, arrow.GetAdjustment("adj1"));
    }

    [TestMethod]
    public void WithPreset_KeepsSuppliedValuesAndDropsTheRawToken()
    {
        var unknown = new PresetGeometry(PresetShape.Unknown, [Gd("adj", "val 1")], "futureShape");

        PresetGeometry arrow = unknown.WithPreset(PresetShape.RightArrow, [Gd("adj1", "val 70000")]);

        Assert.IsNull(arrow.RawToken);
        Assert.AreEqual(70_000L, arrow.GetAdjustment("adj1"));
        Assert.AreEqual(50_000L, arrow.GetAdjustment("adj2"));
    }

    [TestMethod]
    public void WithPreset_ToTheSamePresetWithoutValues_KeepsTheGeometry()
    {
        PresetGeometry geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 40_000);

        Assert.AreSame(geometry, geometry.WithPreset(PresetShape.RoundRectangle));
        Assert.IsEmpty(geometry.WithPreset(PresetShape.RoundRectangle, []).Adjustments);
    }

    [TestMethod]
    public void WithDefaultAdjustments_ClearsTheDeclaredValues()
    {
        PresetGeometry geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 40_000);

        PresetGeometry reset = geometry.WithDefaultAdjustments();

        Assert.IsEmpty(reset.Adjustments);
        Assert.AreEqual(16_667L, reset.GetAdjustment("adj"));
        Assert.AreEqual(PresetGeometry.Create(PresetShape.RoundRectangle), reset);
    }

    // ------------------------------------------------------------------ value semantics

    [TestMethod]
    public void Equality_ComparesPresetRawTokenAndDeclaredValuesInOrder()
    {
        PresetGeometry a = PresetGeometry.Create(PresetShape.RightArrow).WithAdjustment("adj1", 1).WithAdjustment("adj2", 2);
        PresetGeometry b = PresetGeometry.Create(PresetShape.RightArrow).WithAdjustment("adj1", 1).WithAdjustment("adj2", 2);
        PresetGeometry reordered = PresetGeometry.Create(PresetShape.RightArrow).WithAdjustment("adj2", 2).WithAdjustment("adj1", 1);

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.IsTrue(a == b);
        Assert.AreNotEqual(a, reordered);
        Assert.AreNotEqual(new PresetGeometry(PresetShape.Unknown, [], "x"), new PresetGeometry(PresetShape.Unknown, [], "y"));
        Assert.AreNotEqual<ShapeGeometry>(a, PresetGeometry.Create(PresetShape.LeftArrow));
    }

    [TestMethod]
    public void Constructor_CopiesTheListAndValidatesThePreset()
    {
        var list = new List<GeometryGuide> { Gd("adj", "val 1") };
        var geometry = new PresetGeometry(PresetShape.RoundRectangle, list);
        list.Add(Gd("adj", "val 2"));

        Assert.HasCount(1, geometry.Adjustments);
        Assert.Throws<ArgumentOutOfRangeException>(() => PresetGeometry.Create((PresetShape)(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => PresetGeometry.Create(PresetShape.Unknown + 1));
        Assert.Throws<ArgumentNullException>(() => new PresetGeometry(PresetShape.Rectangle, null!));
    }
}
