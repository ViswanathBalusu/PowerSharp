// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>
/// Tests of the body properties: nullable declared values, ranges, the raw tokens of unknown enumeration values and the
/// difference between <c>textNoShape</c> and no warp (T11.01.04, FR-TXT-020 to FR-TXT-028, FR-TXT-030, SR-TXT-167).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-020")]
[Requirement("FR-TXT-021")]
[Requirement("FR-TXT-022")]
[Requirement("FR-TXT-023")]
[Requirement("FR-TXT-024")]
[Requirement("FR-TXT-025")]
[Requirement("FR-TXT-027")]
[Requirement("FR-TXT-028")]
[Requirement("FR-TXT-030")]
public sealed class TextBodyPropertiesTests
{
    [TestMethod]
    public void NewProperties_DeclareNothing()
    {
        var properties = new TextBodyProperties();

        Assert.IsNull(properties.Rotation);
        Assert.IsNull(properties.SpaceFirstLastParagraph);
        Assert.IsNull(properties.VerticalOverflow);
        Assert.IsNull(properties.HorizontalOverflow);
        Assert.IsNull(properties.VerticalType);
        Assert.IsNull(properties.Wrap);
        Assert.IsNull(properties.InsetLeft);
        Assert.IsNull(properties.InsetTop);
        Assert.IsNull(properties.InsetRight);
        Assert.IsNull(properties.InsetBottom);
        Assert.IsNull(properties.ColumnCount);
        Assert.IsNull(properties.ColumnSpacing);
        Assert.IsNull(properties.RightToLeftColumns);
        Assert.IsNull(properties.FromWordArt);
        Assert.IsNull(properties.Anchor);
        Assert.IsNull(properties.AnchorCenter);
        Assert.IsNull(properties.ForceAntialias);
        Assert.IsNull(properties.Upright);
        Assert.IsNull(properties.CompatibleLineSpacing);
        Assert.IsNull(properties.WarpPreset);
        Assert.IsNull(properties.Autofit);
        Assert.IsNull(properties.VerticalOverflowRawToken);
        Assert.IsNull(properties.AnchorRawToken);
        Assert.IsNull(properties.WarpPresetRawToken);
        Assert.IsFalse(properties.HasPreserved);
    }

    [TestMethod]
    public void NullMeansInherit_SettingAValueDeclaresItAndNullClearsIt()
    {
        var properties = new TextBodyProperties
        {
            Rotation = new Angle(5_400_000),
            SpaceFirstLastParagraph = false,
            VerticalOverflow = TextVerticalOverflow.Ellipsis,
            HorizontalOverflow = TextHorizontalOverflow.Clip,
            Wrap = TextWrapping.None,
            InsetLeft = Length.Zero,
            ColumnCount = 2,
            Anchor = TextAnchor.Center,
            AnchorCenter = false,
            Autofit = new Autofit.Shape(),
        };

        Assert.AreEqual(new Angle(5_400_000), properties.Rotation);
        Assert.AreEqual(false, properties.SpaceFirstLastParagraph);
        Assert.AreEqual(TextVerticalOverflow.Ellipsis, properties.VerticalOverflow);
        Assert.AreEqual(TextHorizontalOverflow.Clip, properties.HorizontalOverflow);
        Assert.AreEqual(TextWrapping.None, properties.Wrap);
        Assert.AreEqual(Length.Zero, properties.InsetLeft);
        Assert.AreEqual(2, properties.ColumnCount);
        Assert.AreEqual(TextAnchor.Center, properties.Anchor);
        Assert.AreEqual(false, properties.AnchorCenter);
        Assert.IsInstanceOfType<Autofit.Shape>(properties.Autofit);

        properties.Wrap = null;
        properties.Anchor = null;
        properties.Autofit = null;
        properties.InsetLeft = null;

        Assert.IsNull(properties.Wrap);
        Assert.IsNull(properties.Anchor);
        Assert.IsNull(properties.Autofit);
        Assert.IsNull(properties.InsetLeft);
        Assert.AreEqual(2, properties.ColumnCount);
    }

    [TestMethod]
    public void AnchorAndAnchorCenter_AreIndependent()
    {
        var properties = new TextBodyProperties { Anchor = TextAnchor.Bottom };

        Assert.IsNull(properties.AnchorCenter);

        properties.AnchorCenter = true;
        properties.Anchor = TextAnchor.Distributed;

        Assert.AreEqual(true, properties.AnchorCenter);
        Assert.AreEqual(TextAnchor.Distributed, properties.Anchor);

        properties.AnchorCenter = null;
        Assert.AreEqual(TextAnchor.Distributed, properties.Anchor);
    }

    [TestMethod]
    public void VerticalType_HoldsAllSevenSchemaValues()
    {
        var properties = new TextBodyProperties();

        foreach (VerticalTextKind kind in Enum.GetValues<VerticalTextKind>().Where(k => k != VerticalTextKind.Unknown))
        {
            properties.VerticalType = kind;
            Assert.AreEqual(kind, properties.VerticalType);
            Assert.IsNull(properties.VerticalTypeRawToken);
        }

        Assert.AreEqual(7, Enum.GetValues<VerticalTextKind>().Count(k => k != VerticalTextKind.Unknown));
    }

    [TestMethod]
    [DataRow(0, true)]
    [DataRow(1, false)]
    [DataRow(16, false)]
    [DataRow(17, true)]
    [DataRow(-1, true)]
    public void ColumnCount_AcceptsOneToSixteen(int count, bool throws)
    {
        var properties = new TextBodyProperties();

        if (throws)
        {
            ArgumentOutOfRangeException ex = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.ColumnCount = count);
            Assert.AreEqual("value", ex.ParamName);
            Assert.IsNull(properties.ColumnCount);
        }
        else
        {
            properties.ColumnCount = count;
            Assert.AreEqual(count, properties.ColumnCount);
        }
    }

    [TestMethod]
    public void ColumnSpacing_AcceptsZeroAndMoreAndRejectsNegative()
    {
        var properties = new TextBodyProperties { ColumnSpacing = Length.Zero };
        Assert.AreEqual(Length.Zero, properties.ColumnSpacing);

        properties.ColumnSpacing = new Length(int.MaxValue);
        Assert.AreEqual(new Length(int.MaxValue), properties.ColumnSpacing);

        ArgumentOutOfRangeException negative = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.ColumnSpacing = new Length(-1));
        Assert.AreEqual("value", negative.ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.ColumnSpacing = new Length(int.MaxValue + 1L));
        Assert.AreEqual(new Length(int.MaxValue), properties.ColumnSpacing);
    }

    [TestMethod]
    public void Insets_AcceptZeroAndMoreAndRejectNegativeInTheApi()
    {
        var properties = new TextBodyProperties();

        properties.InsetLeft = new Length(91_440);
        properties.InsetTop = Length.Zero;
        properties.InsetRight = new Length(int.MaxValue);
        properties.InsetBottom = new Length(45_720);

        Assert.AreEqual(new Length(91_440), properties.InsetLeft);
        Assert.AreEqual(Length.Zero, properties.InsetTop);
        Assert.AreEqual(new Length(int.MaxValue), properties.InsetRight);
        Assert.AreEqual(new Length(45_720), properties.InsetBottom);

        var negative = new Length(-1);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.InsetLeft = negative);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.InsetTop = negative);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.InsetRight = negative);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.InsetBottom = negative);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.InsetLeft = new Length(int.MaxValue + 1L));
        Assert.AreEqual(new Length(91_440), properties.InsetLeft);
    }

    [TestMethod]
    public void LoadInsets_KeepsNegativeValuesOfAFile()
    {
        var properties = new TextBodyProperties();

        properties.LoadInsets(new Length(-100), null, new Length(-5), new Length(7));

        Assert.AreEqual(new Length(-100), properties.InsetLeft);
        Assert.IsNull(properties.InsetTop);
        Assert.AreEqual(new Length(-5), properties.InsetRight);
        Assert.AreEqual(new Length(7), properties.InsetBottom);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.LoadInsets(new Length(int.MinValue - 1L), null, null, null));
    }

    [TestMethod]
    public void Rotation_IsKeptWithoutNormalization()
    {
        var properties = new TextBodyProperties { Rotation = new Angle(-21_600_000 * 2 - 1) };

        Assert.AreEqual(new Angle(-21_600_000 * 2 - 1), properties.Rotation);

        properties.Rotation = new Angle(43_200_000);
        Assert.AreEqual(43_200_000, properties.Rotation!.Value.Units);
    }

    [TestMethod]
    public void Booleans_KeepFalseDifferentFromUndeclared()
    {
        var properties = new TextBodyProperties
        {
            FromWordArt = false,
            ForceAntialias = true,
            Upright = false,
            CompatibleLineSpacing = true,
            RightToLeftColumns = false,
            SpaceFirstLastParagraph = true,
        };

        Assert.AreEqual(false, properties.FromWordArt);
        Assert.AreEqual(true, properties.ForceAntialias);
        Assert.AreEqual(false, properties.Upright);
        Assert.AreEqual(true, properties.CompatibleLineSpacing);
        Assert.AreEqual(false, properties.RightToLeftColumns);
        Assert.AreEqual(true, properties.SpaceFirstLastParagraph);
    }

    [TestMethod]
    public void Autofit_HoldsTheThreeChoicesAndNormalKeepsItsValuesExactly()
    {
        var properties = new TextBodyProperties();

        properties.Autofit = new Autofit.None();
        Assert.IsInstanceOfType<Autofit.None>(properties.Autofit);

        properties.Autofit = new Autofit.Normal(Ratio.FromPercent(92.5), Ratio.FromPercent(10));
        var normal = (Autofit.Normal)properties.Autofit!;
        Assert.AreEqual(Ratio.FromPercent(92.5), normal.FontScale);
        Assert.AreEqual(Ratio.FromPercent(10), normal.LineSpacingReduction);

        properties.Autofit = new Autofit.Shape();
        Assert.IsInstanceOfType<Autofit.Shape>(properties.Autofit);

        properties.Autofit = null;
        Assert.IsNull(properties.Autofit);
    }

    [TestMethod]
    public void WarpPreset_TextNoShapeIsADeclaredWarpAndDiffersFromNoWarp()
    {
        var properties = new TextBodyProperties();
        Assert.IsNull(properties.WarpPreset);

        properties.WarpPreset = TextWarpPreset.NoShape;

        Assert.IsNotNull(properties.WarpPreset);
        Assert.AreEqual(TextWarpPreset.NoShape, properties.WarpPreset);

        properties.WarpPreset = TextWarpPreset.ArchUp;
        Assert.AreEqual(TextWarpPreset.ArchUp, properties.WarpPreset);

        properties.WarpPreset = null;
        Assert.IsNull(properties.WarpPreset);
    }

    [TestMethod]
    public void UnknownTokens_KeepTheirRawTokenAndAKnownTokenClearsIt()
    {
        var properties = new TextBodyProperties();

        properties.SetVerticalOverflowToken("fancy");
        properties.SetHorizontalOverflowToken("wrapAround");
        properties.SetVerticalTypeToken("vertX");
        properties.SetWrapToken("Square");
        properties.SetAnchorToken("middle");
        properties.SetWarpPresetToken("textFuture");

        Assert.AreEqual(TextVerticalOverflow.Unknown, properties.VerticalOverflow);
        Assert.AreEqual("fancy", properties.VerticalOverflowRawToken);
        Assert.AreEqual(TextHorizontalOverflow.Unknown, properties.HorizontalOverflow);
        Assert.AreEqual("wrapAround", properties.HorizontalOverflowRawToken);
        Assert.AreEqual(VerticalTextKind.Unknown, properties.VerticalType);
        Assert.AreEqual("vertX", properties.VerticalTypeRawToken);
        Assert.AreEqual(TextWrapping.Unknown, properties.Wrap);
        Assert.AreEqual("Square", properties.WrapRawToken);
        Assert.AreEqual(TextAnchor.Unknown, properties.Anchor);
        Assert.AreEqual("middle", properties.AnchorRawToken);
        Assert.AreEqual(TextWarpPreset.Unknown, properties.WarpPreset);
        Assert.AreEqual("textFuture", properties.WarpPresetRawToken);

        properties.SetAnchorToken("ctr");
        properties.WarpPreset = TextWarpPreset.Plain;
        properties.Wrap = null;

        Assert.AreEqual(TextAnchor.Center, properties.Anchor);
        Assert.IsNull(properties.AnchorRawToken);
        Assert.AreEqual(TextWarpPreset.Plain, properties.WarpPreset);
        Assert.IsNull(properties.WarpPresetRawToken);
        Assert.IsNull(properties.Wrap);
        Assert.IsNull(properties.WrapRawToken);
    }

    [TestMethod]
    public void Enumerations_RejectUnknownAndUndefinedMembersThroughTheSetter()
    {
        var properties = new TextBodyProperties();

        ArgumentException unknown = Assert.ThrowsExactly<ArgumentException>(() => properties.Anchor = TextAnchor.Unknown);
        Assert.AreEqual("value", unknown.ParamName);
        Assert.ThrowsExactly<ArgumentException>(() => properties.WarpPreset = TextWarpPreset.Unknown);
        Assert.ThrowsExactly<ArgumentException>(() => properties.VerticalOverflow = TextVerticalOverflow.Unknown);
        Assert.ThrowsExactly<ArgumentException>(() => properties.HorizontalOverflow = TextHorizontalOverflow.Unknown);
        Assert.ThrowsExactly<ArgumentException>(() => properties.VerticalType = VerticalTextKind.Unknown);
        Assert.ThrowsExactly<ArgumentException>(() => properties.Wrap = TextWrapping.Unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Anchor = (TextAnchor)99);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.WarpPreset = (TextWarpPreset)(-1));
        Assert.IsNull(properties.Anchor);
        Assert.IsNull(properties.WarpPreset);
    }

    [TestMethod]
    public void TokenSetters_RejectNullEmptyAndInvalidXmlTokens()
    {
        var properties = new TextBodyProperties();

        Assert.ThrowsExactly<ArgumentNullException>(() => properties.SetAnchorToken(null!));
        Assert.ThrowsExactly<ArgumentException>(() => properties.SetAnchorToken(string.Empty));
        Assert.ThrowsExactly<ArgumentException>(() => properties.SetAnchorToken("a\u0001b"));
        Assert.IsNull(properties.Anchor);
    }

    [TestMethod]
    public void Setters_RecordOneMutationEachAndIgnoreEqualValues()
    {
        var presentation = new Presentation();
        var properties = new TextBodyProperties();
        properties.AttachTo(presentation);
        long version = presentation.Version;

        properties.Wrap = TextWrapping.None;
        properties.Wrap = TextWrapping.None;
        properties.ColumnCount = 3;
        properties.InsetTop = new Length(10);
        properties.Autofit = new Autofit.Normal(Ratio.FromPercent(80));
        properties.Autofit = new Autofit.Normal(Ratio.FromPercent(80));
        properties.SetAnchorToken("odd");
        properties.SetAnchorToken("odd");
        properties.WarpPreset = TextWarpPreset.NoShape;
        properties.LoadInsets(new Length(-1), null, null, null);
        properties.LoadInsets(new Length(-1), null, null, null);

        Assert.AreEqual(version + 7, presentation.Version);

        long before = presentation.Version;
        _ = properties.Wrap;
        _ = properties.AnchorRawToken;
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void FailedSetters_RecordNoMutation()
    {
        var presentation = new Presentation();
        var properties = new TextBodyProperties();
        properties.AttachTo(presentation);
        long version = presentation.Version;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.ColumnCount = 17);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.InsetLeft = new Length(-1));
        Assert.ThrowsExactly<ArgumentException>(() => properties.Wrap = TextWrapping.Unknown);

        Assert.AreEqual(version, presentation.Version);
    }
}
