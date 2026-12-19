// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>
/// Tests of the text warp value (<see cref="TextWarp"/>, T11.29.01, FR-TXT-027, SR-TXT-025, SR-TXT-026): a preset with its adjustment guides, the raw token of a preset that is not in the
/// schema, the difference between <c>textNoShape</c> and no warp, and the slot on <see cref="TextBodyProperties.Warp"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-027")]
[Requirement("SR-TXT-025")]
[Requirement("SR-TXT-026")]
public sealed class TextWarpTests
{
    private static GeometryGuide Guide(string name, string formula)
    {
        return new GeometryGuide(name, GuideFormula.Parse(formula, name));
    }

    [TestMethod]
    public void Constructor_HoldsThePresetAndTheGuidesInTheOrderGiven()
    {
        var warp = new TextWarp(TextWarpPreset.Wave2, [Guide("adj2", "val 0"), Guide("adj1", "val 12500")]);

        Assert.AreEqual(TextWarpPreset.Wave2, warp.Preset);
        Assert.IsNull(warp.RawToken);
        Assert.HasCount(2, warp.Adjustments);
        Assert.AreEqual("adj2", warp.Adjustments[0].Name);
        Assert.AreEqual("val 0", warp.Adjustments[0].Formula.Text);
        Assert.AreEqual("adj1", warp.Adjustments[1].Name);
        Assert.AreEqual("val 12500", warp.Adjustments[1].Formula.Text);
    }

    [TestMethod]
    public void NoGuides_GiveAnEmptyList_NotNull()
    {
        Assert.IsEmpty(new TextWarp(TextWarpPreset.Plain).Adjustments);
        Assert.IsEmpty(new TextWarp(TextWarpPreset.Plain, null).Adjustments);
        Assert.IsEmpty(new TextWarp(TextWarpPreset.Plain, []).Adjustments);
    }

    [TestMethod]
    public void Guides_AreCopied_SoLaterChangesToTheSourceDoNotReachTheWarp()
    {
        var source = new List<GeometryGuide> { Guide("adj1", "val 1") };
        var warp = new TextWarp(TextWarpPreset.Stop, source);

        source.Add(Guide("adj2", "val 2"));
        source[0] = Guide("adj1", "val 99");

        Assert.HasCount(1, warp.Adjustments);
        Assert.AreEqual("val 1", warp.Adjustments[0].Formula.Text);
    }

    [TestMethod]
    public void TextNoShape_IsADeclaredWarp_NotTheAbsenceOfOne()
    {
        var properties = new TextBodyProperties();
        Assert.IsNull(properties.Warp);

        properties.Warp = new TextWarp(TextWarpPreset.NoShape);

        Assert.IsNotNull(properties.Warp);
        Assert.AreEqual(TextWarpPreset.NoShape, properties.Warp.Preset);
        Assert.AreNotEqual<TextWarp?>(null, properties.Warp);
    }

    [TestMethod]
    public void UnknownAndUndefinedPresets_AreRejected()
    {
        ArgumentException unknown = Assert.ThrowsExactly<ArgumentException>(() => new TextWarp(TextWarpPreset.Unknown));
        Assert.AreEqual("preset", unknown.ParamName);
        ArgumentOutOfRangeException undefined = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextWarp((TextWarpPreset)(-1)));
        Assert.AreEqual("preset", undefined.ParamName);

        var warp = new TextWarp(TextWarpPreset.Plain);
        Assert.ThrowsExactly<ArgumentException>(() => _ = warp with { Preset = TextWarpPreset.Unknown });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = warp with { Preset = (TextWarpPreset)99 });
        Assert.AreEqual(TextWarpPreset.Plain, warp.Preset);
    }

    [TestMethod]
    public void FromToken_GivesTheSchemaMemberForASchemaToken_AndTheRawTokenForAnotherOne()
    {
        var known = TextWarp.FromToken("textArchUp", []);
        Assert.AreEqual(TextWarpPreset.ArchUp, known.Preset);
        Assert.IsNull(known.RawToken);

        var unknown = TextWarp.FromToken("textSpiral", [Guide("adj", "val 5")]);
        Assert.AreEqual(TextWarpPreset.Unknown, unknown.Preset);
        Assert.AreEqual("textSpiral", unknown.RawToken);
        Assert.HasCount(1, unknown.Adjustments);

        // The match is exact: the token is case sensitive.
        Assert.AreEqual(TextWarpPreset.Unknown, TextWarp.FromToken("TextArchUp", []).Preset);
    }

    [TestMethod]
    public void FromToken_RejectsNullEmptyAndInvalidXmlTokens()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => TextWarp.FromToken(null!, []));
        Assert.ThrowsExactly<ArgumentException>(() => TextWarp.FromToken(string.Empty, []));
        Assert.ThrowsExactly<ArgumentException>(() => TextWarp.FromToken("a\u0001b", []));
        Assert.ThrowsExactly<ArgumentNullException>(() => TextWarp.FromToken("textPlain", null!));
    }

    [TestMethod]
    public void WithAKnownPreset_ClearsTheRawTokenOfAnUnknownOne()
    {
        var unknown = TextWarp.FromToken("textSpiral", [Guide("adj", "val 5")]);

        TextWarp replaced = unknown with { Preset = TextWarpPreset.Wave1 };

        Assert.AreEqual(TextWarpPreset.Wave1, replaced.Preset);
        Assert.IsNull(replaced.RawToken);
        Assert.HasCount(1, replaced.Adjustments);
        Assert.AreEqual("textSpiral", unknown.RawToken);
    }

    [TestMethod]
    public void WithGuides_ReplacesThemAndLeavesThePreset()
    {
        var warp = new TextWarp(TextWarpPreset.Wave2, [Guide("adj1", "val 1")]);

        TextWarp replaced = warp with { Adjustments = [Guide("adj2", "val 2"), Guide("adj1", "val 3")] };

        Assert.AreEqual(TextWarpPreset.Wave2, replaced.Preset);
        Assert.HasCount(2, replaced.Adjustments);
        Assert.AreEqual("adj2", replaced.Adjustments[0].Name);
        Assert.HasCount(1, warp.Adjustments);
    }

    [TestMethod]
    public void Equality_ComparesPresetRawTokenAndGuidesInOrder()
    {
        var a = new TextWarp(TextWarpPreset.Wave2, [Guide("adj1", "val 1"), Guide("adj2", "val 2")]);
        var same = new TextWarp(TextWarpPreset.Wave2, [Guide("adj1", "val 1"), Guide("adj2", "val 2")]);
        var reordered = new TextWarp(TextWarpPreset.Wave2, [Guide("adj2", "val 2"), Guide("adj1", "val 1")]);
        var differentFormula = new TextWarp(TextWarpPreset.Wave2, [Guide("adj1", "val 1"), Guide("adj2", "val 3")]);
        var differentPreset = new TextWarp(TextWarpPreset.Wave1, [Guide("adj1", "val 1"), Guide("adj2", "val 2")]);

        Assert.AreEqual(a, same);
        Assert.AreEqual(a.GetHashCode(), same.GetHashCode());
        Assert.AreNotEqual(a, reordered);
        Assert.AreNotEqual(a, differentFormula);
        Assert.AreNotEqual(a, differentPreset);
        Assert.AreNotEqual(TextWarp.FromToken("textSpiral", []), TextWarp.FromToken("textHelix", []));
        Assert.AreEqual(TextWarp.FromToken("textSpiral", []), TextWarp.FromToken("textSpiral", []));
    }

    [TestMethod]
    public void Deconstruct_GivesThePresetAndTheGuides()
    {
        var warp = new TextWarp(TextWarpPreset.Inflate, [Guide("adj", "val 7")]);

        (TextWarpPreset preset, IReadOnlyList<GeometryGuide> guides) = warp;

        Assert.AreEqual(TextWarpPreset.Inflate, preset);
        Assert.HasCount(1, guides);
    }

    [TestMethod]
    public void TheWarpSlot_RecordsOneMutationPerChange_AndIgnoresAnEqualWarp()
    {
        var presentation = new Presentation();
        var properties = new TextBodyProperties();
        properties.AttachTo(presentation);
        long version = presentation.Version;

        properties.Warp = new TextWarp(TextWarpPreset.ArchUp, [Guide("adj", "val 1")]);
        properties.Warp = new TextWarp(TextWarpPreset.ArchUp, [Guide("adj", "val 1")]);
        Assert.AreEqual(version + 1, presentation.Version);

        properties.Warp = properties.Warp with { Adjustments = [Guide("adj", "val 2")] };
        properties.Warp = null;
        Assert.AreEqual(version + 3, presentation.Version);
        Assert.IsNull(properties.Warp);
    }

    [TestMethod]
    public void TheAdjustments_FeedTheEvaluatorOfTheTextWarpGeometry()
    {
        // The guides of a warp are the declared adjust values of a:prstTxWarp, in the form that GeometryEvaluator.EvaluateWarp takes.
        var warp = new TextWarp(TextWarpPreset.ArchUp, [Guide("adj", "val 5400000")]);

        EvaluatedTextWarp evaluated = GeometryEvaluator.EvaluateWarp(PresetTextWarp.ArchUp, warp.Adjustments, new Length(3_000_000), new Length(1_000_000));

        Assert.IsNotEmpty(evaluated.Paths);
    }
}
