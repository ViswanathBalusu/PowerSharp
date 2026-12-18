// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.ThreeD;

/// <summary>
/// Tests of the scene records of T10.04.01: <see cref="Scene3D"/>, <see cref="Camera3D"/>, <see cref="LightRig3D"/>,
/// <see cref="Backdrop3D"/> and the three token tables. The expected tokens are the <c>ST_PresetCameraType</c>,
/// <c>ST_LightRigType</c> and <c>ST_LightRigDirection</c> lists of ECMA-376 Part 1 (DrawingML) typed out here in schema order,
/// together with the member each one maps to.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-180")]
[Requirement("FR-FMT-181")]
[Requirement("FR-FMT-182")]
[Requirement("FR-FMT-183")]
[Requirement("SR-FMT-101")]
[Requirement("SR-FMT-102")]
public sealed class SceneRecordTests
{
    private static readonly (string Token, string Member)[] s_cameras =
    [
        ("legacyObliqueTopLeft", "LegacyObliqueTopLeft"), ("legacyObliqueTop", "LegacyObliqueTop"),
        ("legacyObliqueTopRight", "LegacyObliqueTopRight"), ("legacyObliqueLeft", "LegacyObliqueLeft"),
        ("legacyObliqueFront", "LegacyObliqueFront"), ("legacyObliqueRight", "LegacyObliqueRight"),
        ("legacyObliqueBottomLeft", "LegacyObliqueBottomLeft"), ("legacyObliqueBottom", "LegacyObliqueBottom"),
        ("legacyObliqueBottomRight", "LegacyObliqueBottomRight"), ("legacyPerspectiveTopLeft", "LegacyPerspectiveTopLeft"),
        ("legacyPerspectiveTop", "LegacyPerspectiveTop"), ("legacyPerspectiveTopRight", "LegacyPerspectiveTopRight"),
        ("legacyPerspectiveLeft", "LegacyPerspectiveLeft"), ("legacyPerspectiveFront", "LegacyPerspectiveFront"),
        ("legacyPerspectiveRight", "LegacyPerspectiveRight"), ("legacyPerspectiveBottomLeft", "LegacyPerspectiveBottomLeft"),
        ("legacyPerspectiveBottom", "LegacyPerspectiveBottom"), ("legacyPerspectiveBottomRight", "LegacyPerspectiveBottomRight"),
        ("orthographicFront", "OrthographicFront"), ("isometricTopUp", "IsometricTopUp"),
        ("isometricTopDown", "IsometricTopDown"), ("isometricBottomUp", "IsometricBottomUp"),
        ("isometricBottomDown", "IsometricBottomDown"), ("isometricLeftUp", "IsometricLeftUp"),
        ("isometricLeftDown", "IsometricLeftDown"), ("isometricRightUp", "IsometricRightUp"),
        ("isometricRightDown", "IsometricRightDown"), ("isometricOffAxis1Left", "IsometricOffAxis1Left"),
        ("isometricOffAxis1Right", "IsometricOffAxis1Right"), ("isometricOffAxis1Top", "IsometricOffAxis1Top"),
        ("isometricOffAxis2Left", "IsometricOffAxis2Left"), ("isometricOffAxis2Right", "IsometricOffAxis2Right"),
        ("isometricOffAxis2Top", "IsometricOffAxis2Top"), ("isometricOffAxis3Left", "IsometricOffAxis3Left"),
        ("isometricOffAxis3Right", "IsometricOffAxis3Right"), ("isometricOffAxis3Bottom", "IsometricOffAxis3Bottom"),
        ("isometricOffAxis4Left", "IsometricOffAxis4Left"), ("isometricOffAxis4Right", "IsometricOffAxis4Right"),
        ("isometricOffAxis4Bottom", "IsometricOffAxis4Bottom"), ("obliqueTopLeft", "ObliqueTopLeft"),
        ("obliqueTop", "ObliqueTop"), ("obliqueTopRight", "ObliqueTopRight"), ("obliqueLeft", "ObliqueLeft"),
        ("obliqueRight", "ObliqueRight"), ("obliqueBottomLeft", "ObliqueBottomLeft"), ("obliqueBottom", "ObliqueBottom"),
        ("obliqueBottomRight", "ObliqueBottomRight"), ("perspectiveFront", "PerspectiveFront"),
        ("perspectiveLeft", "PerspectiveLeft"), ("perspectiveRight", "PerspectiveRight"), ("perspectiveAbove", "PerspectiveAbove"),
        ("perspectiveBelow", "PerspectiveBelow"), ("perspectiveAboveLeftFacing", "PerspectiveAboveLeftFacing"),
        ("perspectiveAboveRightFacing", "PerspectiveAboveRightFacing"),
        ("perspectiveContrastingLeftFacing", "PerspectiveContrastingLeftFacing"),
        ("perspectiveContrastingRightFacing", "PerspectiveContrastingRightFacing"),
        ("perspectiveHeroicLeftFacing", "PerspectiveHeroicLeftFacing"),
        ("perspectiveHeroicRightFacing", "PerspectiveHeroicRightFacing"),
        ("perspectiveHeroicExtremeLeftFacing", "PerspectiveHeroicExtremeLeftFacing"),
        ("perspectiveHeroicExtremeRightFacing", "PerspectiveHeroicExtremeRightFacing"),
        ("perspectiveRelaxed", "PerspectiveRelaxed"), ("perspectiveRelaxedModerately", "PerspectiveRelaxedModerately"),
    ];

    private static readonly (string Token, string Member)[] s_rigs =
    [
        ("legacyFlat1", "LegacyFlat1"), ("legacyFlat2", "LegacyFlat2"), ("legacyFlat3", "LegacyFlat3"), ("legacyFlat4", "LegacyFlat4"),
        ("legacyNormal1", "LegacyNormal1"), ("legacyNormal2", "LegacyNormal2"), ("legacyNormal3", "LegacyNormal3"),
        ("legacyNormal4", "LegacyNormal4"), ("legacyHarsh1", "LegacyHarsh1"), ("legacyHarsh2", "LegacyHarsh2"),
        ("legacyHarsh3", "LegacyHarsh3"), ("legacyHarsh4", "LegacyHarsh4"), ("threePt", "ThreePoint"), ("balanced", "Balanced"),
        ("soft", "Soft"), ("harsh", "Harsh"), ("flood", "Flood"), ("contrasting", "Contrasting"), ("morning", "Morning"),
        ("sunrise", "Sunrise"), ("sunset", "Sunset"), ("chilly", "Chilly"), ("freezing", "Freezing"), ("flat", "Flat"),
        ("twoPt", "TwoPoint"), ("glow", "Glow"), ("brightRoom", "BrightRoom"),
    ];

    private static readonly (string Token, string Member)[] s_directions =
    [
        ("tl", "TopLeft"), ("t", "Top"), ("tr", "TopRight"), ("l", "Left"), ("r", "Right"), ("bl", "BottomLeft"),
        ("b", "Bottom"), ("br", "BottomRight"),
    ];

    private static readonly Rotation3D s_rotation = new(new Angle(1_800_000), new Angle(3_600_000), new Angle(5_400_000));

    private static Camera3D NewCamera()
    {
        return new Camera3D(PresetCamera.PerspectiveFront, new Angle(2_700_000), new Ratio(120_000), s_rotation);
    }

    private static LightRig3D NewRig()
    {
        return new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null);
    }

    [TestMethod]
    public void CameraTable_HasSixtyTwoDistinctSchemaTokens()
    {
        Assert.AreEqual(62, s_cameras.Length);
        Assert.AreEqual(62, new HashSet<string>(Array.ConvertAll(s_cameras, static e => e.Token), StringComparer.Ordinal).Count);
        Assert.AreEqual(62, PresetCameraTokens.Count);
        Assert.AreEqual(62, (int)PresetCamera.Unknown);
        Assert.AreEqual(63, Enum.GetValues<PresetCamera>().Length);
    }

    [TestMethod]
    public void RigTable_HasTwentySevenDistinctSchemaTokens()
    {
        Assert.AreEqual(27, s_rigs.Length);
        Assert.AreEqual(27, new HashSet<string>(Array.ConvertAll(s_rigs, static e => e.Token), StringComparer.Ordinal).Count);
        Assert.AreEqual(27, LightRigTypeTokens.Count);
        Assert.AreEqual(27, (int)LightRigType.Unknown);
        Assert.AreEqual(28, Enum.GetValues<LightRigType>().Length);
    }

    [TestMethod]
    public void DirectionTable_HasEightDistinctSchemaTokens()
    {
        Assert.AreEqual(8, s_directions.Length);
        Assert.AreEqual(8, LightRigDirectionTokens.Count);
        Assert.AreEqual(8, (int)LightRigDirection.Unknown);
        Assert.AreEqual(9, Enum.GetValues<LightRigDirection>().Length);
    }

    [TestMethod]
    public void EveryCamera_MapsToItsSchemaTokenAndBack_FromUtf16AndUtf8()
    {
        for (int i = 0; i < s_cameras.Length; i++)
        {
            (string token, string member) = s_cameras[i];
            var value = (PresetCamera)i;

            Assert.AreEqual(member, value.ToString(), token);
            Assert.AreEqual(token, PresetCameraTokens.GetToken(value), member);
            Assert.AreSame(PresetCameraTokens.GetToken(value), PresetCameraTokens.GetToken(value), member);
            Assert.AreEqual(value, PresetCameraTokens.GetPresetCamera(token.AsSpan()), token);
            Assert.AreEqual(value, PresetCameraTokens.GetPresetCamera(Encoding.UTF8.GetBytes(token)), token);
        }
    }

    [TestMethod]
    public void EveryRig_MapsToItsSchemaTokenAndBack_FromUtf16AndUtf8()
    {
        for (int i = 0; i < s_rigs.Length; i++)
        {
            (string token, string member) = s_rigs[i];
            var value = (LightRigType)i;

            Assert.AreEqual(member, value.ToString(), token);
            Assert.AreEqual(token, LightRigTypeTokens.GetToken(value), member);
            Assert.AreEqual(value, LightRigTypeTokens.GetLightRigType(token.AsSpan()), token);
            Assert.AreEqual(value, LightRigTypeTokens.GetLightRigType(Encoding.UTF8.GetBytes(token)), token);
        }
    }

    [TestMethod]
    public void EveryDirection_MapsToItsSchemaTokenAndBack_FromUtf16AndUtf8()
    {
        for (int i = 0; i < s_directions.Length; i++)
        {
            (string token, string member) = s_directions[i];
            var value = (LightRigDirection)i;

            Assert.AreEqual(member, value.ToString(), token);
            Assert.AreEqual(token, LightRigDirectionTokens.GetToken(value), member);
            Assert.AreEqual(value, LightRigDirectionTokens.GetLightRigDirection(token.AsSpan()), token);
            Assert.AreEqual(value, LightRigDirectionTokens.GetLightRigDirection(Encoding.UTF8.GetBytes(token)), token);
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("PerspectiveFront")]
    [DataRow("PERSPECTIVEFRONT")]
    [DataRow("perspectivefront")]
    [DataRow("perspectiveFront ")]
    [DataRow("perspective")]
    [DataRow("custom")]
    public void UnrecognizedTokens_MapToUnknown_AndAreCaseSensitive(string token)
    {
        Assert.AreEqual(PresetCamera.Unknown, PresetCameraTokens.GetPresetCamera(token.AsSpan()));
        Assert.AreEqual(PresetCamera.Unknown, PresetCameraTokens.GetPresetCamera(Encoding.UTF8.GetBytes(token)));
        Assert.AreEqual(LightRigType.Unknown, LightRigTypeTokens.GetLightRigType(token.AsSpan()));
        Assert.AreEqual(LightRigType.Unknown, LightRigTypeTokens.GetLightRigType(Encoding.UTF8.GetBytes(token)));
        Assert.AreEqual(LightRigDirection.Unknown, LightRigDirectionTokens.GetLightRigDirection(token.AsSpan()));
        Assert.AreEqual(LightRigDirection.Unknown, LightRigDirectionTokens.GetLightRigDirection(Encoding.UTF8.GetBytes(token)));
    }

    [TestMethod]
    public void TokenLookup_RejectsOverlongAndNonAsciiBytes()
    {
        Assert.AreEqual(PresetCamera.Unknown, PresetCameraTokens.GetPresetCamera(new byte[200]));
        Assert.AreEqual(PresetCamera.Unknown, PresetCameraTokens.GetPresetCamera(new byte[] { 0xC3, 0xA9 }));
        Assert.AreEqual(PresetCamera.Unknown, PresetCameraTokens.GetPresetCamera(Encoding.UTF8.GetBytes(new string('a', 49))));
        Assert.AreEqual(LightRigDirection.Unknown, LightRigDirectionTokens.GetLightRigDirection(new byte[] { 0xFF }));
    }

    [TestMethod]
    public void GetToken_OfUnknownOrUndefinedMember_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = PresetCameraTokens.GetToken(PresetCamera.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = PresetCameraTokens.GetToken((PresetCamera)(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = LightRigTypeTokens.GetToken(LightRigType.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = LightRigTypeTokens.GetToken((LightRigType)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = LightRigDirectionTokens.GetToken(LightRigDirection.Unknown));
    }

    [TestMethod]
    public void Rotation_KeepsTypedAnglesInSixtyThousandthsOfADegree()
    {
        // lat="1800000" lon="3600000" rev="5400000" are 30, 60 and 90 degrees.
        Assert.AreEqual(30.0, s_rotation.Latitude.Degrees);
        Assert.AreEqual(60.0, s_rotation.Longitude.Degrees);
        Assert.AreEqual(90.0, s_rotation.Revolution.Degrees);
        Assert.AreEqual(1_800_000, s_rotation.Latitude.Units);
        Assert.AreEqual(5_400_000, s_rotation.Revolution.Units);
        Assert.AreEqual(s_rotation, new Rotation3D(Angle.FromDegrees(30), Angle.FromDegrees(60), Angle.Quarter));
        Assert.AreNotEqual(s_rotation, s_rotation with { Longitude = Angle.Zero });
        Assert.AreEqual(default, new Rotation3D(Angle.Zero, Angle.Zero, Angle.Zero));
    }

    [TestMethod]
    public void Camera_KeepsDeclaredMembers_AndAbsentOnesAreNull()
    {
        Camera3D camera = NewCamera();
        Assert.AreEqual(PresetCamera.PerspectiveFront, camera.Preset);
        Assert.AreEqual(45.0, camera.FieldOfView!.Value.Degrees);
        Assert.AreEqual(120_000, camera.Zoom!.Value.Units);
        Assert.AreEqual(s_rotation, camera.Rotation);
        Assert.IsNull(camera.RawPresetToken);

        var bare = new Camera3D(PresetCamera.OrthographicFront, null, null, null);
        Assert.IsNull(bare.FieldOfView);
        Assert.IsNull(bare.Zoom);
        Assert.IsNull(bare.Rotation);
    }

    [TestMethod]
    public void Camera_WithUnknownPreset_KeepsTheRawToken()
    {
        string token = "futureCamera";
        PresetCamera preset = PresetCameraTokens.GetPresetCamera(token.AsSpan());
        var camera = new Camera3D(preset, null, null, null, token);

        Assert.AreEqual(PresetCamera.Unknown, camera.Preset);
        Assert.AreEqual("futureCamera", camera.RawPresetToken);
        Assert.AreEqual(camera, new Camera3D(PresetCamera.Unknown, null, null, null, "futureCamera"));
        Assert.AreNotEqual(camera, new Camera3D(PresetCamera.Unknown, null, null, null, "otherCamera"));
    }

    [TestMethod]
    public void Camera_HasValueEquality()
    {
        Assert.AreEqual(NewCamera(), NewCamera());
        Assert.AreEqual(NewCamera().GetHashCode(), NewCamera().GetHashCode());
        Assert.AreNotEqual(NewCamera(), NewCamera() with { Preset = PresetCamera.PerspectiveLeft });
        Assert.AreNotEqual(NewCamera(), NewCamera() with { FieldOfView = null });
        Assert.AreNotEqual(NewCamera(), NewCamera() with { Zoom = new Ratio(100_000) });
        Assert.AreNotEqual(NewCamera(), NewCamera() with { Rotation = null });
    }

    [TestMethod]
    public void LightRig_KeepsDeclaredMembers_AndUnknownTokens()
    {
        LightRig3D rig = NewRig();
        Assert.AreEqual(LightRigType.ThreePoint, rig.Rig);
        Assert.AreEqual(LightRigDirection.Top, rig.Direction);
        Assert.IsNull(rig.Rotation);
        Assert.IsNull(rig.RawRigToken);
        Assert.IsNull(rig.RawDirectionToken);

        var unknown = new LightRig3D(LightRigType.Unknown, LightRigDirection.Unknown, s_rotation, "newRig", "tt");
        Assert.AreEqual("newRig", unknown.RawRigToken);
        Assert.AreEqual("tt", unknown.RawDirectionToken);
        Assert.AreEqual(s_rotation, unknown.Rotation);
        Assert.AreEqual(unknown, new LightRig3D(LightRigType.Unknown, LightRigDirection.Unknown, s_rotation, "newRig", "tt"));
        Assert.AreNotEqual(unknown, unknown with { RawDirectionToken = "bb" });
        Assert.AreNotEqual(NewRig(), NewRig() with { Direction = LightRigDirection.Bottom });
        Assert.AreNotEqual(NewRig(), NewRig() with { Rotation = s_rotation });
    }

    [TestMethod]
    public void Backdrop_HoldsAnchorNormalAndUpInEmu()
    {
        var backdrop = new Backdrop3D(
            new Point3D(new Length(10), new Length(20), new Length(30)),
            new Vector3D(new Length(0), new Length(0), new Length(1)),
            new Vector3D(new Length(0), new Length(1), new Length(0)));

        Assert.AreEqual(20, backdrop.Anchor.Y.Emu);
        Assert.AreEqual(1, backdrop.Normal.Dz.Emu);
        Assert.AreEqual(1, backdrop.Up.Dy.Emu);
        Assert.AreEqual(backdrop, backdrop with { });
        Assert.AreNotEqual(backdrop, backdrop with { Up = backdrop.Normal });
        Assert.AreEqual(default, new Point3D(Length.Zero, Length.Zero, Length.Zero));
    }

    [TestMethod]
    public void Scene_HoldsCameraRigAndOptionalBackdrop()
    {
        var backdrop = new Backdrop3D(default, default, default);
        var scene = new Scene3D(NewCamera(), NewRig(), backdrop);
        Assert.AreEqual(NewCamera(), scene.Camera);
        Assert.AreEqual(NewRig(), scene.LightRig);
        Assert.AreEqual(backdrop, scene.Backdrop);

        (Camera3D camera, LightRig3D rig, Backdrop3D? deconstructed) = scene;
        Assert.AreEqual(scene.Camera, camera);
        Assert.AreEqual(scene.LightRig, rig);
        Assert.AreEqual(backdrop, deconstructed);

        Assert.IsNull(new Scene3D(NewCamera(), NewRig(), null).Backdrop);
    }

    [TestMethod]
    public void Scene_HasValueEquality_AndWithExpressions()
    {
        var scene = new Scene3D(NewCamera(), NewRig(), null);
        Assert.AreEqual(scene, new Scene3D(NewCamera(), NewRig(), null));
        Assert.AreEqual(scene.GetHashCode(), new Scene3D(NewCamera(), NewRig(), null).GetHashCode());
        Assert.AreNotEqual(scene, scene with { Backdrop = new Backdrop3D(default, default, default) });
        Assert.AreNotEqual(scene, scene with { Camera = NewCamera() with { Preset = PresetCamera.PerspectiveAbove } });
        Assert.AreNotEqual(scene, scene with { LightRig = NewRig() with { Rig = LightRigType.Soft } });
        Assert.IsFalse(scene.Equals(null));
    }

    [TestMethod]
    public void Scene_RejectsNullCameraAndRig()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new Scene3D(null!, NewRig(), null));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new Scene3D(NewCamera(), null!, null));

        var scene = new Scene3D(NewCamera(), NewRig(), null);
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = scene with { Camera = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = scene with { LightRig = null! });
    }
}
