// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Layers;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-040")]
[Requirement("FR-DLS-042")]
[Requirement("FR-DLS-045")]
[Requirement("IR-DLS-001")]
public sealed class LayerParamsTests
{
    private static readonly string[] s_blendNames =
    [
        "Normal", "Multiply", "Screen", "Overlay", "Darken", "Lighten", "ColorDodge", "ColorBurn",
        "HardLight", "SoftLight", "Difference", "Exclusion", "Hue", "Saturation", "Color", "Luminosity",
    ];

    private static readonly SoftMask s_alphaMask = SoftMask.CreateAlpha(new SubListId(1));

    [TestMethod]
    public void BlendMode_HasTheSixteenW3CModesWithStableNumbers()
    {
        BlendMode[] modes = Enum.GetValues<BlendMode>();

        Assert.HasCount(16, modes);
        for (int i = 0; i < s_blendNames.Length; i++)
        {
            Assert.AreEqual(s_blendNames[i], modes[i].ToString());
            Assert.AreEqual(i, (int)modes[i]);
        }
    }

    [TestMethod]
    public void SoftMaskKind_HasAlphaAndLuminosityWithStableNumbers()
    {
        Assert.AreEqual(0, (int)SoftMaskKind.Alpha);
        Assert.AreEqual(1, (int)SoftMaskKind.Luminosity);
        Assert.HasCount(2, Enum.GetValues<SoftMaskKind>());
    }

    [TestMethod]
    public void Constructor_StoresEveryField()
    {
        var bounds = new RectangleF(1f, 2f, 30f, 40f);
        EffectStack effects = CreateEffects(2);
        var layer = new LayerParams(0.25f, BlendMode.SoftLight, true, new PathId(7), s_alphaMask, effects, bounds);

        Assert.AreEqual(0.25f, layer.Opacity);
        Assert.AreEqual(BlendMode.SoftLight, layer.Blend);
        Assert.IsTrue(layer.Isolated);
        Assert.AreEqual(new PathId(7), layer.ClipPathId);
        Assert.AreSame(s_alphaMask, layer.Mask);
        Assert.AreSame(effects, layer.Effects);
        Assert.AreEqual(bounds, layer.Bounds);

        (float opacity, BlendMode blend, bool isolated, PathId? clip, SoftMask? mask, EffectStack? stack, RectangleF? rect) = layer;
        Assert.AreEqual(0.25f, opacity);
        Assert.AreEqual(BlendMode.SoftLight, blend);
        Assert.IsTrue(isolated);
        Assert.AreEqual(new PathId(7), clip);
        Assert.AreSame(s_alphaMask, mask);
        Assert.AreSame(effects, stack);
        Assert.AreEqual(bounds, rect);
    }

    [TestMethod]
    public void Default_IsThePlainOpaqueNormalLayer()
    {
        LayerParams layer = LayerParams.Default;

        Assert.AreEqual(1f, layer.Opacity);
        Assert.AreEqual(BlendMode.Normal, layer.Blend);
        Assert.IsFalse(layer.Isolated);
        Assert.IsNull(layer.ClipPathId);
        Assert.IsNull(layer.Mask);
        Assert.IsNull(layer.Effects);
        Assert.IsNull(layer.Bounds);
        Assert.AreEqual(new LayerParams(1f), layer);
        Assert.AreEqual(0f, default(LayerParams).Opacity, "the default struct is the transparent layer");
    }

    [TestMethod]
    [DataRow(0f)]
    [DataRow(-0f)]
    [DataRow(0.5f)]
    [DataRow(1f)]
    public void Constructor_AcceptsOpacityInTheUnitInterval(float opacity)
    {
        Assert.AreEqual(opacity, new LayerParams(opacity).Opacity);
    }

    [TestMethod]
    [DataRow(-0.0001f)]
    [DataRow(1.0001f)]
    [DataRow(2f)]
    [DataRow(float.NaN)]
    [DataRow(float.PositiveInfinity)]
    [DataRow(float.NegativeInfinity)]
    public void Constructor_RejectsOpacityOutsideTheUnitInterval(float opacity)
    {
        ArgumentOutOfRangeException error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LayerParams(opacity));
        Assert.AreEqual("opacity", error.ParamName);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(16)]
    [DataRow(255)]
    public void Constructor_RejectsAnUndefinedBlendMode(int value)
    {
        ArgumentOutOfRangeException error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LayerParams(1f, (BlendMode)value));
        Assert.AreEqual("blend", error.ParamName);
    }

    [TestMethod]
    public void Constructor_RejectsANegativeClipPathIndex()
    {
        ArgumentOutOfRangeException error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LayerParams(1f, clipPathId: new PathId(-1)));
        Assert.AreEqual("clipPathId", error.ParamName);
        Assert.AreEqual(new PathId(0), new LayerParams(1f, clipPathId: new PathId(0)).ClipPathId);
    }

    [TestMethod]
    [DataRow(float.NaN, 0f, 1f, 1f)]
    [DataRow(0f, float.PositiveInfinity, 1f, 1f)]
    [DataRow(0f, 0f, float.NaN, 1f)]
    [DataRow(0f, 0f, 1f, float.PositiveInfinity)]
    [DataRow(0f, 0f, -1f, 1f)]
    [DataRow(0f, 0f, 1f, -1f)]
    public void Constructor_RejectsBoundsThatAreNotFiniteOrHaveANegativeSize(float x, float y, float width, float height)
    {
        ArgumentOutOfRangeException error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LayerParams(1f, bounds: new RectangleF(x, y, width, height)));
        Assert.AreEqual("bounds", error.ParamName);
    }

    [TestMethod]
    public void Constructor_AcceptsEmptyAndOffsetBounds()
    {
        Assert.AreEqual(new RectangleF(-5f, -5f, 0f, 0f), new LayerParams(1f, bounds: new RectangleF(-5f, -5f, 0f, 0f)).Bounds);
    }

    [TestMethod]
    public void IsPassThrough_TruthTable()
    {
        var clip = new PathId(0);
        EffectStack effects = CreateEffects(1);
        (string Name, LayerParams Layer, bool Expected)[] rows =
        [
            ("plain", new LayerParams(1f), true),
            ("default", LayerParams.Default, true),
            ("opacity below 1", new LayerParams(0.99f), false),
            ("opacity 0", new LayerParams(0f), false),
            ("blend Multiply", new LayerParams(1f, BlendMode.Multiply), false),
            ("blend Luminosity", new LayerParams(1f, BlendMode.Luminosity), false),
            ("alpha mask", new LayerParams(1f, mask: s_alphaMask), false),
            ("luminosity mask", new LayerParams(1f, mask: SoftMask.CreateLuminosity(new SubListId(0))), false),
            ("clip", new LayerParams(1f, clipPathId: clip), false),
            ("one effect", new LayerParams(1f, effects: effects), false),
            ("null effects", new LayerParams(1f, effects: null), true),
            ("empty effects", new LayerParams(1f, effects: EffectStack.Empty), true),
            ("isolated alone", new LayerParams(1f, isolated: true), true),
            ("bounds alone", new LayerParams(1f, bounds: new RectangleF(0f, 0f, 10f, 10f)), true),
            ("everything", new LayerParams(0.5f, BlendMode.Screen, true, clip, s_alphaMask, effects, new RectangleF(0f, 0f, 1f, 1f)), false),
            ("default struct", default, false),
        ];

        foreach ((string name, LayerParams layer, bool expected) in rows)
        {
            Assert.AreEqual(expected, layer.IsPassThrough, name);
        }
    }

    [TestMethod]
    public void Equality_IsStructuralAndIncludesTheMask()
    {
        var first = new LayerParams(0.5f, BlendMode.Overlay, false, new PathId(1), SoftMask.CreateAlpha(new SubListId(2)), CreateEffects(1), new RectangleF(0f, 0f, 5f, 5f));
        var same = new LayerParams(0.5f, BlendMode.Overlay, false, new PathId(1), SoftMask.CreateAlpha(new SubListId(2)), CreateEffects(1), new RectangleF(0f, 0f, 5f, 5f));

        Assert.AreEqual(first, same);
        Assert.AreEqual(first.GetHashCode(), same.GetHashCode());
        Assert.IsTrue(first == same);
        Assert.AreNotEqual(first, new LayerParams(0.6f, BlendMode.Overlay, false, new PathId(1), SoftMask.CreateAlpha(new SubListId(2)), CreateEffects(1), new RectangleF(0f, 0f, 5f, 5f)));
        Assert.AreNotEqual(first, new LayerParams(0.5f, BlendMode.Overlay, false, new PathId(1), SoftMask.CreateAlpha(new SubListId(3)), CreateEffects(1), new RectangleF(0f, 0f, 5f, 5f)));
        Assert.AreNotEqual(first, new LayerParams(0.5f, BlendMode.Overlay, true, new PathId(1), SoftMask.CreateAlpha(new SubListId(2)), CreateEffects(1), new RectangleF(0f, 0f, 5f, 5f)));
        Assert.AreNotEqual(first, new LayerParams(0.5f, BlendMode.Overlay, false, new PathId(1), null, CreateEffects(1), new RectangleF(0f, 0f, 5f, 5f)));
        Assert.AreNotEqual(first, new LayerParams(0.5f, BlendMode.Overlay, false, new PathId(1), SoftMask.CreateAlpha(new SubListId(2)), null, new RectangleF(0f, 0f, 5f, 5f)));
    }

    [TestMethod]
    public void SoftMask_AlphaMaskHasNoBackdrop()
    {
        var mask = SoftMask.CreateAlpha(new SubListId(4));

        Assert.AreEqual(SoftMaskKind.Alpha, mask.Kind);
        Assert.AreEqual(new SubListId(4), mask.SubList);
        Assert.IsNull(mask.BackdropColor);
        Assert.IsFalse(mask.HasTransferTable);
        Assert.IsTrue(mask.TransferTable.IsEmpty);
    }

    [TestMethod]
    public void SoftMask_LuminosityMaskDefaultsToAnOpaqueBlackBackdrop()
    {
        var mask = SoftMask.CreateLuminosity(new SubListId(0));

        Assert.AreEqual(SoftMaskKind.Luminosity, mask.Kind);
        Assert.AreEqual(new ColorF(0f, 0f, 0f, 1f), mask.BackdropColor);
        Assert.AreEqual(mask, SoftMask.CreateLuminosity(new SubListId(0), new ColorF(0f, 0f, 0f, 1f)), "no backdrop means black");
    }

    [TestMethod]
    public void SoftMask_LuminosityMaskStoresItsBackdropColor()
    {
        var backdrop = new ColorF(0.25f, 0.5f, 0.75f, 0.5f);

        Assert.AreEqual(backdrop, SoftMask.CreateLuminosity(new SubListId(1), backdrop).BackdropColor);
    }

    [TestMethod]
    [DataRow(float.NaN)]
    [DataRow(float.PositiveInfinity)]
    [DataRow(-0.1f)]
    [DataRow(1.1f)]
    public void SoftMask_RejectsABackdropComponentOutsideTheUnitInterval(float component)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SoftMask.CreateLuminosity(new SubListId(0), new ColorF(component, 0f, 0f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SoftMask.CreateLuminosity(new SubListId(0), new ColorF(0f, component, 0f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SoftMask.CreateLuminosity(new SubListId(0), new ColorF(0f, 0f, component, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SoftMask.CreateLuminosity(new SubListId(0), new ColorF(0f, 0f, 0f, component)));
    }

    [TestMethod]
    public void SoftMask_RejectsANegativeSubListIndex()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SoftMask.CreateAlpha(new SubListId(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SoftMask.CreateLuminosity(new SubListId(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SoftMask.CreateLuminosity(new SubListId(-1), new ColorF(0f, 0f, 0f, 1f)));
    }

    [TestMethod]
    public void SoftMask_TransferTableIsCopiedAndHas256Entries()
    {
        byte[] table = CreateInvertingTable();
        var mask = SoftMask.CreateAlpha(new SubListId(0), table);

        table[0] = 7;

        Assert.IsTrue(mask.HasTransferTable);
        Assert.AreEqual(SoftMask.TransferTableLength, mask.TransferTable.Length);
        Assert.AreEqual(255, mask.TransferTable[0], "the mask keeps its own copy");
        Assert.AreEqual(0, mask.TransferTable[255]);
        Assert.AreEqual(128, mask.TransferTable[127]);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(255)]
    [DataRow(257)]
    [DataRow(512)]
    public void SoftMask_RejectsATransferTableThatIsNot256Entries(int length)
    {
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => SoftMask.CreateAlpha(new SubListId(0), new byte[length]));
        Assert.AreEqual("transferTable", error.ParamName);
        Assert.ThrowsExactly<ArgumentException>(() => SoftMask.CreateLuminosity(new SubListId(0), new ColorF(1f, 1f, 1f, 1f), new byte[length]));
    }

    [TestMethod]
    public void SoftMask_EqualityComparesKindSubListBackdropAndTableContents()
    {
        var white = new ColorF(1f, 1f, 1f, 1f);
        var reference = SoftMask.CreateLuminosity(new SubListId(2), white, CreateInvertingTable());
        var same = SoftMask.CreateLuminosity(new SubListId(2), white, CreateInvertingTable());

        Assert.AreEqual(reference, same);
        Assert.IsTrue(reference == same);
        Assert.IsFalse(reference != same);
        Assert.AreEqual(reference.GetHashCode(), same.GetHashCode());
        Assert.IsTrue(reference.Equals((object)same));

        byte[] changed = CreateInvertingTable();
        changed[200] ^= 1;
        SoftMask[] different =
        [
            SoftMask.CreateAlpha(new SubListId(2), CreateInvertingTable()),
            SoftMask.CreateLuminosity(new SubListId(3), white, CreateInvertingTable()),
            SoftMask.CreateLuminosity(new SubListId(2), new ColorF(1f, 1f, 1f, 0.5f), CreateInvertingTable()),
            SoftMask.CreateLuminosity(new SubListId(2), white, changed),
            SoftMask.CreateLuminosity(new SubListId(2), white),
        ];

        foreach (SoftMask other in different)
        {
            Assert.AreNotEqual(reference, other, other.ToString());
            Assert.IsTrue(reference != other);
        }
    }

    [TestMethod]
    public void SoftMask_NullComparisons()
    {
        SoftMask? none = null;

        Assert.IsTrue(none == null);
        Assert.IsFalse(s_alphaMask == null);
        Assert.IsTrue(s_alphaMask != null);
        Assert.IsFalse(s_alphaMask.Equals(null));
        Assert.IsFalse(s_alphaMask.Equals("mask"));
    }

    [TestMethod]
    public void SoftMask_WithoutATableIsNotEqualToAnIdentityTable()
    {
        byte[] identity = new byte[SoftMask.TransferTableLength];
        for (int i = 0; i < identity.Length; i++)
        {
            identity[i] = (byte)i;
        }

        Assert.AreNotEqual(SoftMask.CreateAlpha(new SubListId(0)), SoftMask.CreateAlpha(new SubListId(0), identity));
    }

    [TestMethod]
    public void ToString_UsesTheInvariantCulture()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var layer = new LayerParams(0.5f, BlendMode.Multiply, true, new PathId(2), SoftMask.CreateLuminosity(new SubListId(3), new ColorF(0.25f, 0f, 0f, 1f), CreateInvertingTable()), CreateEffects(2), new RectangleF(0.5f, 1.5f, 10f, 20f));

            Assert.AreEqual(
                "PushLayer opacity 0.5 Multiply isolated clip 2 mask SoftMask Luminosity sub 3 backdrop (0.25 0 0 1) table effects 2 bounds (0.5 1.5 10 20)",
                layer.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [TestMethod]
    public void ToString_OfAPlainLayerListsOpacityAndBlend()
    {
        Assert.AreEqual("PushLayer opacity 1 Normal", LayerParams.Default.ToString());
        Assert.AreEqual("PushLayer opacity 0.5 Screen", new LayerParams(0.5f, BlendMode.Screen).ToString());
        Assert.AreEqual("SoftMask Alpha sub 1", s_alphaMask.ToString());
    }

    [TestMethod]
    public void PushLayerView_ToStringShowsTheParameters()
    {
        var writer = new CommandPayloadWriter();
        Command command = writer.PushLayer(new LayerParams(0.5f, BlendMode.Multiply));

        Assert.AreEqual("PushLayer opacity 0.5 Multiply", command.AsPushLayer(writer.Build()).ToString());
    }

    [TestMethod]
    public void LayerTypes_AreImmutable()
    {
        ImmutabilityAssert.IsImmutable(typeof(LayerParams));
        ImmutabilityAssert.IsImmutable(typeof(SoftMask));
        ImmutabilityAssert.IsImmutable(typeof(EffectStack));
        ImmutabilityAssert.IsImmutable(typeof(PushLayerView));
        ImmutabilityAssert.IsImmutable(typeof(BlendMode));
        ImmutabilityAssert.IsImmutable(typeof(SoftMaskKind));
    }

    // A stack of `count` soft edges with radii 1, 2, ...: equal for equal counts, different otherwise.
    private static EffectStack CreateEffects(int count)
    {
        var effects = new Effect[count];
        for (int i = 0; i < count; i++)
        {
            effects[i] = new SoftEdgeEffect(i + 1);
        }

        return EffectStack.Create(effects);
    }

    private static byte[] CreateInvertingTable()
    {
        byte[] table = new byte[SoftMask.TransferTableLength];
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = (byte)(255 - i);
        }

        return table;
    }
}
