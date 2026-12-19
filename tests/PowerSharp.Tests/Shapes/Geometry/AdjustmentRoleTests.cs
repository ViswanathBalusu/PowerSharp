// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// The role table of the adjust values of the preset shapes (T09.22.07, FR-SHP-085, FR-SHP-086): every adjust value of every preset
/// has a role, the roles agree with what the compiled definitions say wherever that can be computed (which handle binds the value,
/// on which axis or polar coordinate, and which side of the shape the guides scale it by), the whole vocabulary of roles is used,
/// and twenty presets are checked against roles read by hand from <c>presetShapeDefinitions.xml</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-085")]
[Requirement("FR-SHP-086")]
public sealed class AdjustmentRoleTests
{
    // Counted from the 187 definitions of the attachment, with the team-authored upArrow: 123 presets have adjust values.
    private const int PresetsWithAdjustValues = 123;
    private const int AdjustValueCount = 300;

    private static readonly AdjustmentRole[] s_xRoles =
    [
        AdjustmentRole.StartPointX,
        AdjustmentRole.ConnectorPoint1X,
        AdjustmentRole.ConnectorPoint2X,
        AdjustmentRole.ConnectorBendPositionX,
        AdjustmentRole.AttachX,
        AdjustmentRole.VerticalThickness,
        AdjustmentRole.HorizontalSize,
        AdjustmentRole.CalloutWidth,
        AdjustmentRole.Top,
    ];

    private static readonly AdjustmentRole[] s_yRoles =
    [
        AdjustmentRole.StartPointY,
        AdjustmentRole.ConnectorPoint1Y,
        AdjustmentRole.ConnectorPoint2Y,
        AdjustmentRole.ConnectorBendPositionY,
        AdjustmentRole.AttachY,
        AdjustmentRole.HorizontalThickness,
        AdjustmentRole.VerticalSize,
        AdjustmentRole.CalloutHeight,
    ];

    // The roles of a value that is a position given as a fraction of the width or of the height.
    private static readonly AdjustmentRole[] s_xPositionRoles =
    [
        AdjustmentRole.StartPointX,
        AdjustmentRole.ConnectorPoint1X,
        AdjustmentRole.ConnectorPoint2X,
        AdjustmentRole.ConnectorBendPositionX,
        AdjustmentRole.AttachX,
    ];

    private static readonly AdjustmentRole[] s_yPositionRoles =
    [
        AdjustmentRole.StartPointY,
        AdjustmentRole.ConnectorPoint1Y,
        AdjustmentRole.ConnectorPoint2Y,
        AdjustmentRole.ConnectorBendPositionY,
        AdjustmentRole.AttachY,
    ];

    // A value that a polar angle handle moves is an angle: a start, an end, the slant of the not-equal slash, or the angular length of
    // the head of a circular arrow.
    private static readonly AdjustmentRole[] s_angleRoles =
    [
        AdjustmentRole.Angle,
        AdjustmentRole.StartAngle,
        AdjustmentRole.EndAngle,
        AdjustmentRole.ArrowheadLength,
    ];

    // A value that a polar radius handle moves is the width of a ring or of the shaft or head of a circular arrow.
    private static readonly AdjustmentRole[] s_radialRoles =
    [
        AdjustmentRole.Thickness,
        AdjustmentRole.ArrowTailThickness,
        AdjustmentRole.ArrowheadWidth,
    ];

    private static readonly AdjustmentRole[] s_cornerRoles =
    [
        AdjustmentRole.CornerSize,
        AdjustmentRole.LeftUpCorner,
        AdjustmentRole.RightUpCorner,
        AdjustmentRole.UpCorners,
        AdjustmentRole.DownCorners,
    ];

    private static IEnumerable<PresetShape> Presets()
    {
        return Enumerable.Range(0, PresetShapeTokens.Count).Select(static i => (PresetShape)i);
    }

    // What the compiled definition says about an adjust value: the handles that bind it and the unit the guides give it.
    private sealed record Facts(PresetShape Preset, string Name, AdjustmentRole Role, AdjustmentUnit Unit, bool XBound, bool YBound, bool RadiusBound, bool AngleBound)
    {
        public bool HasHandle => XBound || YBound || RadiusBound || AngleBound;

        public override string ToString()
        {
            return $"{Preset}.{Name} ({Role}, {Unit})";
        }
    }

    private static IEnumerable<Facts> AllValues()
    {
        foreach (PresetShape preset in Presets())
        {
            CompiledHandle[] handles = GeometryBody.ForPreset(preset).Handles;
            IReadOnlyList<AdjustmentInfo> infos = PresetGeometry.Create(preset).DescribeAdjustments();
            for (int i = 0; i < infos.Count; i++)
            {
                yield return new Facts(
                    preset,
                    infos[i].Name,
                    infos[i].Role,
                    infos[i].Unit,
                    handles.Any(h => !h.Polar && h.Reference1 == i),
                    handles.Any(h => !h.Polar && h.Reference2 == i),
                    handles.Any(h => h.Polar && h.Reference1 == i),
                    handles.Any(h => h.Polar && h.Reference2 == i));
            }
        }
    }

    // ------------------------------------------------------------------ completeness

    [TestMethod]
    public void EveryAdjustValueOfEveryPreset_HasARoleOfTheVocabulary()
    {
        int presets = 0;
        int values = 0;
        foreach (PresetShape preset in Presets())
        {
            IReadOnlyList<AdjustmentInfo> infos = PresetGeometry.Create(preset).DescribeAdjustments();
            Assert.HasCount(infos.Count, AdjustmentRoles.ForPreset(preset), $"{preset}: one role for each adjust value of avLst");
            presets += infos.Count > 0 ? 1 : 0;
            values += infos.Count;
            foreach (AdjustmentInfo info in infos)
            {
                Assert.IsTrue(Enum.IsDefined(info.Role), $"{preset}.{info.Name}: {info.Role}");
            }
        }

        Assert.AreEqual(PresetsWithAdjustValues, presets);
        Assert.AreEqual(AdjustValueCount, values);
    }

    [TestMethod]
    public void TheVocabulary_IsTheThirtyFiveRolesOfTheSpec_AndEveryRoleIsUsed()
    {
        AdjustmentRole[] vocabulary = Enum.GetValues<AdjustmentRole>();
        HashSet<AdjustmentRole> used = [.. AllValues().Select(static v => v.Role)];

        Assert.HasCount(35, vocabulary);
        for (int i = 0; i < vocabulary.Length; i++)
        {
            Assert.AreEqual(i, (int)vocabulary[i], "the members are in the order of the spec");
        }

        CollectionAssert.AreEquivalent(vocabulary, used.ToArray(), "a role no preset uses is a role nothing describes");
    }

    [TestMethod]
    public void Describe_ReportsTheRoleForEveryAdjustValue_WithOrWithoutASize()
    {
        foreach (PresetShape preset in Presets())
        {
            AdjustmentRole[] roles = AdjustmentRoles.ForPreset(preset);
            var geometry = PresetGeometry.Create(preset);
            CollectionAssert.AreEqual(roles, geometry.DescribeAdjustments().Select(static i => i.Role).ToArray(), preset.ToString());
            CollectionAssert.AreEqual(roles, geometry.DescribeAdjustments(new Length(2_743_200), new Length(914_400)).Select(static i => i.Role).ToArray(), preset.ToString());
        }
    }

    [TestMethod]
    public void Describe_RolesDoNotDependOnTheDeclaredValues_AndAnUnknownPresetHasNone()
    {
        PresetGeometry changed = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 40_000);

        Assert.AreEqual(AdjustmentRole.CornerSize, changed.DescribeAdjustments().Single().Role);
        Assert.IsEmpty(new PresetGeometry(PresetShape.Unknown, [], "customShapeX").DescribeAdjustments());
    }

    // ------------------------------------------------------------------ against the compiled definitions

    [TestMethod]
    public void RolesOfHorizontalQuantities_BelongToAHandleWithAnXReference()
    {
        foreach (Facts v in AllValues().Where(static v => s_xRoles.Contains(v.Role)))
        {
            Assert.IsTrue(v.XBound, $"{v}: a horizontal quantity is moved by the x reference of a handle");
        }
    }

    [TestMethod]
    public void RolesOfVerticalQuantities_BelongToAHandleWithAYReference()
    {
        foreach (Facts v in AllValues().Where(static v => s_yRoles.Contains(v.Role)))
        {
            Assert.IsTrue(v.YBound, $"{v}: a vertical quantity is moved by the y reference of a handle");
        }
    }

    [TestMethod]
    public void RolesOfPositions_AreScaledByTheWidthOrTheHeightLikeTheirAxis()
    {
        foreach (Facts v in AllValues())
        {
            if (s_xPositionRoles.Contains(v.Role))
            {
                Assert.AreEqual(AdjustmentUnit.WidthRatio, v.Unit, $"{v}: the guides scale an x position by the width");
            }

            if (s_yPositionRoles.Contains(v.Role))
            {
                Assert.AreEqual(AdjustmentUnit.HeightRatio, v.Unit, $"{v}: the guides scale a y position by the height");
            }
        }
    }

    [TestMethod]
    public void AnglesAndAngleRoles_GoTogether()
    {
        foreach (Facts v in AllValues())
        {
            bool angleRole = s_angleRoles.Contains(v.Role);
            if (v.Unit == AdjustmentUnit.Angle)
            {
                Assert.IsTrue(angleRole, $"{v}: a value read as an angle has an angle role");
            }

            if (v.Role is AdjustmentRole.Angle or AdjustmentRole.StartAngle or AdjustmentRole.EndAngle)
            {
                Assert.AreEqual(AdjustmentUnit.Angle, v.Unit, $"{v}");
                Assert.IsTrue(v.AngleBound, $"{v}: a sweep angle is moved by the angle of a polar handle");
            }

            if (v.AngleBound)
            {
                Assert.IsTrue(angleRole && v.Unit == AdjustmentUnit.Angle, $"{v}: the angle of a polar handle is an angle");
            }
        }
    }

    [TestMethod]
    public void ValuesMovedByTheRadiusOfAPolarHandle_AreTheWidthOfARing()
    {
        foreach (Facts v in AllValues().Where(static v => v.RadiusBound))
        {
            Assert.IsTrue(s_radialRoles.Contains(v.Role), $"{v}: the radius of a polar handle sets a ring, shaft or head width");
        }
    }

    [TestMethod]
    public void CornerRoles_AreMeasuredAgainstTheShortSideAndMovedAlongAnEdge()
    {
        foreach (Facts v in AllValues().Where(static v => s_cornerRoles.Contains(v.Role)))
        {
            Assert.AreEqual(AdjustmentUnit.ShortSideRatio, v.Unit, $"{v}: a corner reaches along the short side");
            if (v.Preset != PresetShape.WedgeRoundRectangleCallout)
            {
                Assert.IsTrue(v.XBound || v.YBound, $"{v}: the handle of a corner sits on an edge and moves along it");
            }
        }
    }

    [TestMethod]
    public void ValuesWithoutAHandle_AreTheFittingFactorsAndTheCornerRadiusOfTheRoundedCallout()
    {
        List<Facts> unbound = [.. AllValues().Where(static v => !v.HasHandle)];

        foreach (Facts v in unbound.Where(static v => v.Preset != PresetShape.WedgeRoundRectangleCallout))
        {
            Assert.AreEqual(AdjustmentRole.Custom, v.Role, $"{v}: a value no handle moves is a tuning factor of the preset (hf, vf)");
            Assert.IsTrue(v.Name is "hf" or "vf", v.ToString());
        }

        Facts callout = unbound.Single(static v => v.Preset == PresetShape.WedgeRoundRectangleCallout);
        Assert.AreEqual("adj3", callout.Name);
        Assert.AreEqual(AdjustmentRole.CornerSize, callout.Role);
        Assert.AreEqual(AdjustmentUnit.ShortSideRatio, callout.Unit);
    }

    [TestMethod]
    public void CustomValues_AreExactlyTheFittingFactorsOfThePolygonsAndStars()
    {
        string[] custom = [.. AllValues().Where(static v => v.Role == AdjustmentRole.Custom).Select(static v => $"{v.Preset}.{v.Name}").Order(StringComparer.Ordinal)];

        string[] expected =
        [
            "Decagon.vf",
            "Heptagon.hf",
            "Heptagon.vf",
            "Hexagon.vf",
            "Pentagon.hf",
            "Pentagon.vf",
            "Star10.hf",
            "Star5.hf",
            "Star5.vf",
            "Star6.hf",
            "Star7.hf",
            "Star7.vf",
        ];
        CollectionAssert.AreEqual(expected, custom);
    }

    [TestMethod]
    public void CalloutBoxRoles_FollowTheAxisOfTheArrow()
    {
        foreach (Facts v in AllValues().Where(static v => v.Role is AdjustmentRole.CalloutWidth or AdjustmentRole.CalloutHeight or AdjustmentRole.CalloutSize))
        {
            Assert.IsTrue(v.XBound || v.YBound, v.ToString());
            Assert.AreEqual(v.Role == AdjustmentRole.CalloutWidth, v.XBound, $"{v}: the width of the box is moved along x");
            Assert.AreEqual(v.Role != AdjustmentRole.CalloutWidth, v.YBound, $"{v}: the height of the box is moved along y");
        }
    }

    // ------------------------------------------------------------------ spot checks, read by hand from the definitions

    [TestMethod]
    public void TwentyPresets_HaveTheRolesReadFromTheirDefinitions()
    {
        (PresetShape Preset, AdjustmentRole[] Roles)[] expected =
        [
            (PresetShape.RoundRectangle, [AdjustmentRole.CornerSize]),
            (PresetShape.Round1Rectangle, [AdjustmentRole.RightUpCorner]),
            (PresetShape.Round2SameRectangle, [AdjustmentRole.UpCorners, AdjustmentRole.DownCorners]),
            (PresetShape.Round2DiagonalRectangle, [AdjustmentRole.LeftUpCorner, AdjustmentRole.RightUpCorner]),
            (PresetShape.SnipRoundRectangle, [AdjustmentRole.LeftUpCorner, AdjustmentRole.RightUpCorner]),
            (PresetShape.RightArrow, [AdjustmentRole.ArrowTailThickness, AdjustmentRole.ArrowheadLength]),
            (PresetShape.LeftRightUpArrow, [AdjustmentRole.ArrowTailThickness, AdjustmentRole.ArrowheadWidth, AdjustmentRole.ArrowheadLength]),
            (PresetShape.BentArrow, [AdjustmentRole.ArrowTailThickness, AdjustmentRole.ArrowheadWidth, AdjustmentRole.ArrowheadLength, AdjustmentRole.Radius]),
            (PresetShape.UTurnArrow, [AdjustmentRole.ArrowTailThickness, AdjustmentRole.ArrowheadWidth, AdjustmentRole.ArrowheadLength, AdjustmentRole.Radius, AdjustmentRole.VerticalSize]),
            (PresetShape.UpArrowCallout, [AdjustmentRole.ArrowTailThickness, AdjustmentRole.ArrowheadWidth, AdjustmentRole.ArrowheadLength, AdjustmentRole.CalloutHeight]),
            (PresetShape.QuadArrowCallout, [AdjustmentRole.ArrowTailThickness, AdjustmentRole.ArrowheadWidth, AdjustmentRole.ArrowheadLength, AdjustmentRole.CalloutSize]),
            (PresetShape.WedgeRectangleCallout, [AdjustmentRole.AttachX, AdjustmentRole.AttachY]),
            (
                PresetShape.BorderCallout3,
                [
                    AdjustmentRole.StartPointY,
                    AdjustmentRole.StartPointX,
                    AdjustmentRole.ConnectorPoint1Y,
                    AdjustmentRole.ConnectorPoint1X,
                    AdjustmentRole.ConnectorPoint2Y,
                    AdjustmentRole.ConnectorPoint2X,
                    AdjustmentRole.AttachY,
                    AdjustmentRole.AttachX,
                ]
            ),
            (PresetShape.BentConnector5, [AdjustmentRole.ConnectorBendPositionX, AdjustmentRole.ConnectorBendPositionY, AdjustmentRole.ConnectorBendPositionX]),
            (PresetShape.BlockArc, [AdjustmentRole.StartAngle, AdjustmentRole.EndAngle, AdjustmentRole.Thickness]),
            (PresetShape.CircularArrow, [AdjustmentRole.ArrowTailThickness, AdjustmentRole.ArrowheadLength, AdjustmentRole.EndAngle, AdjustmentRole.StartAngle, AdjustmentRole.ArrowheadWidth]),
            (PresetShape.MathNotEqual, [AdjustmentRole.HorizontalThickness, AdjustmentRole.Angle, AdjustmentRole.VerticalSize]),
            (PresetShape.Corner, [AdjustmentRole.HorizontalThickness, AdjustmentRole.VerticalThickness]),
            (PresetShape.Star5, [AdjustmentRole.Radius, AdjustmentRole.Custom, AdjustmentRole.Custom]),
            (PresetShape.Cube, [AdjustmentRole.Depth]),
        ];

        Assert.HasCount(20, expected);
        foreach ((PresetShape preset, AdjustmentRole[] roles) in expected)
        {
            CollectionAssert.AreEqual(roles, PresetGeometry.Create(preset).DescribeAdjustments().Select(static i => i.Role).ToArray(), preset.ToString());
        }
    }

    [TestMethod]
    public void PresetsWithoutAdjustValues_HaveNoRoles()
    {
        foreach (PresetShape preset in new[] { PresetShape.Rectangle, PresetShape.Ellipse, PresetShape.Line, PresetShape.Diamond, PresetShape.Heart, PresetShape.Cloud })
        {
            Assert.IsEmpty(PresetGeometry.Create(preset).DescribeAdjustments(), preset.ToString());
        }
    }
}
