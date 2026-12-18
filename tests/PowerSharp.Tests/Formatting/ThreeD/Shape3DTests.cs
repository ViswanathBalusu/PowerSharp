// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.ThreeD;

/// <summary>
/// Tests of the shape records of T10.04.02: <see cref="Shape3D"/>, <see cref="Bevel3D"/> and the two token tables. The expected
/// tokens are the <c>ST_PresetMaterialType</c> and <c>ST_BevelPresetType</c> lists of ECMA-376 Part 1 (DrawingML) typed out here
/// in schema order, together with the member each one maps to.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-184")]
[Requirement("SR-FMT-104")]
public sealed class Shape3DTests
{
    private static readonly (string Token, string Member)[] s_materials =
    [
        ("legacyMatte", "LegacyMatte"), ("legacyPlastic", "LegacyPlastic"), ("legacyMetal", "LegacyMetal"),
        ("legacyWireframe", "LegacyWireframe"), ("matte", "Matte"), ("plastic", "Plastic"), ("metal", "Metal"),
        ("warmMatte", "WarmMatte"), ("translucentPowder", "TranslucentPowder"), ("powder", "Powder"), ("dkEdge", "DarkEdge"),
        ("softEdge", "SoftEdge"), ("clear", "Clear"), ("flat", "Flat"), ("softmetal", "SoftMetal"),
    ];

    private static readonly (string Token, string Member)[] s_bevels =
    [
        ("relaxedInset", "RelaxedInset"), ("circle", "Circle"), ("slope", "Slope"), ("cross", "Cross"), ("angle", "Angle"),
        ("softRound", "SoftRound"), ("convex", "Convex"), ("coolSlant", "CoolSlant"), ("divot", "Divot"), ("riblet", "Riblet"),
        ("hardEdge", "HardEdge"), ("artDeco", "ArtDeco"),
    ];

    private static Bevel3D NewTop()
    {
        // w="152400" h="76200" prst="slope": 12 and 6 points.
        return new Bevel3D(new Length(152_400), new Length(76_200), BevelPreset.Slope);
    }

    private static Shape3D NewShape()
    {
        return new Shape3D(
            new Length(-12_700),
            new Length(254_000),
            new Length(25_400),
            PresetMaterial.Metal,
            NewTop(),
            new Bevel3D(null, null, BevelPreset.HardEdge),
            ColorSpec.FromHex("FF0000"),
            ColorSpec.FromHex("00FF00"));
    }

    [TestMethod]
    public void MaterialTable_HasFifteenDistinctSchemaTokens()
    {
        Assert.AreEqual(15, s_materials.Length);
        Assert.AreEqual(15, new HashSet<string>(Array.ConvertAll(s_materials, static e => e.Token), StringComparer.Ordinal).Count);
        Assert.AreEqual(15, PresetMaterialTokens.Count);
        Assert.AreEqual(15, (int)PresetMaterial.Unknown);
        Assert.AreEqual(16, Enum.GetValues<PresetMaterial>().Length);
    }

    [TestMethod]
    public void BevelTable_HasTwelveDistinctSchemaTokens()
    {
        Assert.AreEqual(12, s_bevels.Length);
        Assert.AreEqual(12, new HashSet<string>(Array.ConvertAll(s_bevels, static e => e.Token), StringComparer.Ordinal).Count);
        Assert.AreEqual(12, BevelPresetTokens.Count);
        Assert.AreEqual(12, (int)BevelPreset.Unknown);
        Assert.AreEqual(13, Enum.GetValues<BevelPreset>().Length);
    }

    [TestMethod]
    public void EveryMaterial_MapsToItsSchemaTokenAndBack_FromUtf16AndUtf8()
    {
        for (int i = 0; i < s_materials.Length; i++)
        {
            (string token, string member) = s_materials[i];
            var value = (PresetMaterial)i;

            Assert.AreEqual(member, value.ToString(), token);
            Assert.AreEqual(token, PresetMaterialTokens.GetToken(value), member);
            Assert.AreSame(PresetMaterialTokens.GetToken(value), PresetMaterialTokens.GetToken(value), member);
            Assert.AreEqual(value, PresetMaterialTokens.GetPresetMaterial(token.AsSpan()), token);
            Assert.AreEqual(value, PresetMaterialTokens.GetPresetMaterial(Encoding.UTF8.GetBytes(token)), token);
        }
    }

    [TestMethod]
    public void EveryBevelPreset_MapsToItsSchemaTokenAndBack_FromUtf16AndUtf8()
    {
        for (int i = 0; i < s_bevels.Length; i++)
        {
            (string token, string member) = s_bevels[i];
            var value = (BevelPreset)i;

            Assert.AreEqual(member, value.ToString(), token);
            Assert.AreEqual(token, BevelPresetTokens.GetToken(value), member);
            Assert.AreSame(BevelPresetTokens.GetToken(value), BevelPresetTokens.GetToken(value), member);
            Assert.AreEqual(value, BevelPresetTokens.GetBevelPreset(token.AsSpan()), token);
            Assert.AreEqual(value, BevelPresetTokens.GetBevelPreset(Encoding.UTF8.GetBytes(token)), token);
        }
    }

    [TestMethod]
    public void SchemaDefaults_AreWarmMatteAndCircle()
    {
        // SR-FMT-104: prstMaterial defaults to warmMatte, a bevel's prst to circle.
        Assert.AreEqual("warmMatte", PresetMaterialTokens.GetToken(PresetMaterial.WarmMatte));
        Assert.AreEqual("circle", BevelPresetTokens.GetToken(BevelPreset.Circle));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("WarmMatte")]
    [DataRow("WARMMATTE")]
    [DataRow("warmmatte")]
    [DataRow("warmMatte ")]
    [DataRow("softMetal")]
    [DataRow("Circle")]
    [DataRow("CIRCLE")]
    [DataRow("hardedge")]
    [DataRow("custom")]
    public void UnrecognizedTokens_MapToUnknown_AndAreCaseSensitive(string token)
    {
        Assert.AreEqual(PresetMaterial.Unknown, PresetMaterialTokens.GetPresetMaterial(token.AsSpan()));
        Assert.AreEqual(PresetMaterial.Unknown, PresetMaterialTokens.GetPresetMaterial(Encoding.UTF8.GetBytes(token)));
        Assert.AreEqual(BevelPreset.Unknown, BevelPresetTokens.GetBevelPreset(token.AsSpan()));
        Assert.AreEqual(BevelPreset.Unknown, BevelPresetTokens.GetBevelPreset(Encoding.UTF8.GetBytes(token)));
    }

    [TestMethod]
    public void TokenLookup_RejectsOverlongAndNonAsciiBytes()
    {
        Assert.AreEqual(PresetMaterial.Unknown, PresetMaterialTokens.GetPresetMaterial(new byte[200]));
        Assert.AreEqual(PresetMaterial.Unknown, PresetMaterialTokens.GetPresetMaterial(new byte[] { 0xC3, 0xA9 }));
        Assert.AreEqual(BevelPreset.Unknown, BevelPresetTokens.GetBevelPreset(Encoding.UTF8.GetBytes(new string('a', 49))));
        Assert.AreEqual(BevelPreset.Unknown, BevelPresetTokens.GetBevelPreset(new byte[] { 0xFF }));
    }

    [TestMethod]
    public void GetToken_OfUnknownOrUndefinedMember_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = PresetMaterialTokens.GetToken(PresetMaterial.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = PresetMaterialTokens.GetToken((PresetMaterial)(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = BevelPresetTokens.GetToken(BevelPreset.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = BevelPresetTokens.GetToken((BevelPreset)99));
    }

    [TestMethod]
    public void Bevel_KeepsDeclaredMembers_AndAbsentOnesAreNull()
    {
        Bevel3D bevel = NewTop();
        Assert.AreEqual(152_400, bevel.Width!.Value.Emu);
        Assert.AreEqual(76_200, bevel.Height!.Value.Emu);
        Assert.AreEqual(BevelPreset.Slope, bevel.Preset);
        Assert.IsNull(bevel.RawPresetToken);

        var bare = new Bevel3D(null, null, null);
        Assert.IsNull(bare.Width);
        Assert.IsNull(bare.Height);
        Assert.IsNull(bare.Preset);
        Assert.IsNull(bare.RawPresetToken);
    }

    [TestMethod]
    public void Bevel_WithUnknownPreset_KeepsTheRawToken()
    {
        string token = "futureBevel";
        BevelPreset preset = BevelPresetTokens.GetBevelPreset(token.AsSpan());
        var bevel = new Bevel3D(null, null, preset, token);

        Assert.AreEqual(BevelPreset.Unknown, bevel.Preset);
        Assert.AreEqual("futureBevel", bevel.RawPresetToken);
        Assert.AreEqual(bevel, new Bevel3D(null, null, BevelPreset.Unknown, "futureBevel"));
        Assert.AreNotEqual(bevel, new Bevel3D(null, null, BevelPreset.Unknown, "otherBevel"));
    }

    [TestMethod]
    public void Bevel_HasValueEquality()
    {
        Assert.AreEqual(NewTop(), NewTop());
        Assert.AreEqual(NewTop().GetHashCode(), NewTop().GetHashCode());
        Assert.AreNotEqual(NewTop(), NewTop() with { Width = new Length(1) });
        Assert.AreNotEqual(NewTop(), NewTop() with { Height = null });
        Assert.AreNotEqual(NewTop(), NewTop() with { Preset = BevelPreset.Circle });
        Assert.IsFalse(NewTop().Equals(null));
    }

    [TestMethod]
    public void Shape_KeepsDeclaredMembers_InEmu()
    {
        Shape3D shape = NewShape();
        Assert.AreEqual(-12_700, shape.Z!.Value.Emu);
        Assert.AreEqual(254_000, shape.ExtrusionHeight!.Value.Emu);
        Assert.AreEqual(25_400, shape.ContourWidth!.Value.Emu);
        Assert.AreEqual(PresetMaterial.Metal, shape.Material);
        Assert.AreEqual(NewTop(), shape.Top);
        Assert.AreEqual(BevelPreset.HardEdge, shape.Bottom!.Preset);
        Assert.AreEqual(ColorKind.Srgb, shape.ExtrusionColor!.Kind);
        Assert.AreEqual(ColorSpec.FromHex("00FF00"), shape.ContourColor);
        Assert.IsNull(shape.RawMaterialToken);
    }

    [TestMethod]
    public void Shape_WithNothingDeclared_HasAllMembersNull()
    {
        var shape = new Shape3D(null, null, null, null, null, null, null, null);
        Assert.IsNull(shape.Z);
        Assert.IsNull(shape.ExtrusionHeight);
        Assert.IsNull(shape.ContourWidth);
        Assert.IsNull(shape.Material);
        Assert.IsNull(shape.Top);
        Assert.IsNull(shape.Bottom);
        Assert.IsNull(shape.ExtrusionColor);
        Assert.IsNull(shape.ContourColor);
        Assert.IsNull(shape.RawMaterialToken);
    }

    [TestMethod]
    public void Shape_WithUnknownMaterial_KeepsTheRawToken()
    {
        string token = "futureMaterial";
        PresetMaterial material = PresetMaterialTokens.GetPresetMaterial(token.AsSpan());
        Shape3D shape = NewShape() with { Material = material, RawMaterialToken = token };

        Assert.AreEqual(PresetMaterial.Unknown, shape.Material);
        Assert.AreEqual("futureMaterial", shape.RawMaterialToken);
        Assert.AreNotEqual(shape, shape with { RawMaterialToken = "otherMaterial" });
        Assert.AreEqual(shape, NewShape() with { Material = PresetMaterial.Unknown, RawMaterialToken = "futureMaterial" });
    }

    [TestMethod]
    public void Shape_HasValueEquality_IncludingBevelsAndColors()
    {
        Assert.AreEqual(NewShape(), NewShape());
        Assert.AreEqual(NewShape().GetHashCode(), NewShape().GetHashCode());
        Assert.AreNotEqual(NewShape(), NewShape() with { Z = null });
        Assert.AreNotEqual(NewShape(), NewShape() with { ExtrusionHeight = new Length(1) });
        Assert.AreNotEqual(NewShape(), NewShape() with { ContourWidth = Length.Zero });
        Assert.AreNotEqual(NewShape(), NewShape() with { Material = PresetMaterial.Matte });
        Assert.AreNotEqual(NewShape(), NewShape() with { Top = null });
        Assert.AreNotEqual(NewShape(), NewShape() with { Bottom = NewTop() });
        Assert.AreNotEqual(NewShape(), NewShape() with { ExtrusionColor = ColorSpec.FromHex("0000FF") });
        Assert.AreNotEqual(NewShape(), NewShape() with { ContourColor = null });
        Assert.IsFalse(NewShape().Equals(null));
    }

    [TestMethod]
    public void Shape_Deconstructs_IntoTheEightSpecMembers()
    {
        (Length? z, Length? extrusion, Length? contour, PresetMaterial? material, Bevel3D? top, Bevel3D? bottom,
            ColorSpec? extrusionColor, ColorSpec? contourColor, string? raw) = NewShape();

        Assert.AreEqual(-12_700, z!.Value.Emu);
        Assert.AreEqual(254_000, extrusion!.Value.Emu);
        Assert.AreEqual(25_400, contour!.Value.Emu);
        Assert.AreEqual(PresetMaterial.Metal, material);
        Assert.AreEqual(NewTop(), top);
        Assert.AreEqual(BevelPreset.HardEdge, bottom!.Preset);
        Assert.AreEqual(ColorSpec.FromHex("FF0000"), extrusionColor);
        Assert.AreEqual(ColorSpec.FromHex("00FF00"), contourColor);
        Assert.IsNull(raw);
    }
}
