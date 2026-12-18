// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>
/// Tests of the load-side report of the PPT reader (T22.22.07, IR-PPT-004, FR-PPT-371): one fixture that holds every approximated feature, as
/// the mappers of the reader would report it, with the entries, codes and element refs that the spec requires. The expected codes, feature keys
/// and order are written out by hand from spec 22 sections 4 and 8.2, not read back from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-371")]
[Requirement("IR-PPT-004")]
public sealed class PptLoadReportBuilderTests
{
    // The entries of a report that holds every feature, in the ordinal order of (code, feature) that a report keeps.
    private static readonly string[] s_allFeatures =
    [
        "PS2205/diagram.legacy",
        "PS2219/picture.pict",
        "PS2241/effect.legacy3d",
        "PS2241/shadow.legacyType",
        "PS2250/field.customDateFormat",
        "PS2250/text.emboss",
    ];

    private static readonly string[] s_featureRefs =
    [
        "slide:260/shape:7",
        "slide:261/shape:8",
        "slide:258/shape:5",
        "slide:259/shape:6",
        "slide:257/shape:4/text/para:2",
        "slide:257/shape:4/text/para:1",
    ];

    private static ElementRef Ref(string text)
    {
        return ElementRef.Parse(text);
    }

    // The fixture: each feature once, on its own element.
    private static PptLoadReportBuilder BuildFixture()
    {
        var builder = new PptLoadReportBuilder(DocumentFormat.Ppt, enabled: true);
        builder.Emboss(Ref("slide:257/shape:4/text/para:1"));
        builder.CustomDateFormat(Ref("slide:257/shape:4/text/para:2"));
        builder.LegacyThreeD(Ref("slide:258/shape:5"));
        builder.LegacyShadow(PptLegacyShadowType.Double, Ref("slide:259/shape:6"));
        builder.LegacyDiagram(Ref("slide:260/shape:7"));
        builder.PictPicture(Ref("slide:261/shape:8"));
        return builder;
    }

    private static ConversionLoss Find(ConversionReport report, string feature)
    {
        return report.Losses.Single(loss => loss.Feature == feature);
    }

    [TestMethod]
    public void Build_FixtureWithEveryFeature_HasOneEntryPerFeatureWithItsRef()
    {
        ConversionReport report = BuildFixture().Build();

        CollectionAssert.AreEqual(s_allFeatures, report.Losses.Select(static loss => loss.Code + "/" + loss.Feature).ToArray());
        CollectionAssert.AreEqual(s_featureRefs, report.Losses.Select(static loss => loss.Target!.ToString()).ToArray());
        Assert.IsTrue(report.Losses.All(static loss => loss.Occurrences == 1));
    }

    [TestMethod]
    public void Build_Report_NamesThePptFormatAsSourceAndTheModelAsTarget()
    {
        ConversionReport report = BuildFixture().Build();

        Assert.AreEqual(DocumentFormat.Ppt, report.SourceFormat);
        Assert.AreEqual(DocumentFormat.Unknown, report.TargetFormat);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Pps)]
    [DataRow(DocumentFormat.Pot)]
    public void Build_PptFamilyFormat_IsTheSourceFormat(DocumentFormat format)
    {
        var builder = new PptLoadReportBuilder(format, enabled: true);

        Assert.AreEqual(format, builder.Build().SourceFormat);
    }

    [TestMethod]
    public void Emboss_Entry_IsAnApproximatedTextPropertyOfTheRun()
    {
        ConversionLoss loss = Find(BuildFixture().Build(), "text.emboss");

        Assert.AreEqual("PS2250", loss.Code);
        Assert.AreEqual(ConversionLossKind.Approximated, loss.Kind);
        Assert.AreEqual(LossSeverity.Minor, loss.Severity);
        Assert.AreEqual(Ref("slide:257/shape:4/text/para:1"), loss.Target);
    }

    [TestMethod]
    public void CustomDateFormat_Entry_IsAnApproximatedTextProperty()
    {
        ConversionLoss loss = Find(BuildFixture().Build(), "field.customDateFormat");

        Assert.AreEqual("PS2250", loss.Code);
        Assert.AreEqual(ConversionLossKind.Approximated, loss.Kind);
        Assert.AreEqual(Ref("slide:257/shape:4/text/para:2"), loss.Target);
    }

    [TestMethod]
    public void LegacyThreeD_Entry_IsAnApproximatedShapeEffect()
    {
        ConversionLoss loss = Find(BuildFixture().Build(), "effect.legacy3d");

        Assert.AreEqual("PS2241", loss.Code);
        Assert.AreEqual(ConversionLossKind.Approximated, loss.Kind);
        Assert.AreEqual(Ref("slide:258/shape:5"), loss.Target);
    }

    [TestMethod]
    public void LegacyDiagram_Entry_IsAFlattenedGroupWithAMajorSeverity()
    {
        ConversionLoss loss = Find(BuildFixture().Build(), "diagram.legacy");

        Assert.AreEqual("PS2205", loss.Code);
        Assert.AreEqual(ConversionLossKind.Flattened, loss.Kind);
        Assert.AreEqual(LossSeverity.Major, loss.Severity);
        Assert.AreEqual(Ref("slide:260/shape:7"), loss.Target);
    }

    [TestMethod]
    public void PictPicture_Entry_IsTheInfoCodeOfAKeptPictPicture()
    {
        ConversionLoss loss = Find(BuildFixture().Build(), "picture.pict");

        Assert.AreEqual("PS2219", loss.Code);
        Assert.AreEqual(LossSeverity.Info, loss.Severity);
        Assert.AreEqual(Ref("slide:261/shape:8"), loss.Target);
    }

    // ---- Legacy shadow types ----

    [TestMethod]
    public void LegacyShadow_OffsetShadow_IsNotReportedBecauseItMapsExactly()
    {
        var builder = new PptLoadReportBuilder(DocumentFormat.Ppt, enabled: true);

        builder.LegacyShadow(PptLegacyShadowType.Offset, Ref("slide:257/shape:4"));

        Assert.AreEqual(0, builder.Count);
        Assert.AreEqual(0, builder.Build().Losses.Count);
    }

    [TestMethod]
    public void LegacyShadow_DoubleRichPerspectiveAndEmboss_AreOneEntryWithFourOccurrences()
    {
        var builder = new PptLoadReportBuilder(DocumentFormat.Ppt, enabled: true);

        builder.LegacyShadow(PptLegacyShadowType.Double, Ref("slide:257/shape:4"));
        builder.LegacyShadow(PptLegacyShadowType.Rich, Ref("slide:257/shape:5"));
        builder.LegacyShadow(PptLegacyShadowType.Perspective, Ref("slide:258/shape:2"));
        builder.LegacyShadow(PptLegacyShadowType.Emboss, Ref("slide:259/shape:2"));

        ConversionLoss loss = builder.Build().Losses.Single();
        Assert.AreEqual("shadow.legacyType", loss.Feature);
        Assert.AreEqual("PS2241", loss.Code);
        Assert.AreEqual(4, loss.Occurrences);
        Assert.AreEqual(Ref("slide:257/shape:4"), loss.Target);
    }

    [TestMethod]
    public void LegacyShadow_UndefinedType_Throws()
    {
        var builder = new PptLoadReportBuilder(DocumentFormat.Ppt, enabled: true);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.LegacyShadow((PptLegacyShadowType)99, null));
    }

    // ---- Aggregation ----

    [TestMethod]
    public void Build_SameFeatureOnSeveralElements_SumsOccurrencesAndKeepsTheFirstRef()
    {
        var builder = new PptLoadReportBuilder(DocumentFormat.Ppt, enabled: true);

        builder.Emboss(Ref("slide:257/shape:4/text/para:1"));
        builder.Emboss(Ref("slide:258/shape:2/text/para:1"), occurrences: 4);
        builder.Emboss(Ref("slide:259/shape:2/text/para:3"), occurrences: 2);

        ConversionLoss loss = builder.Build().Losses.Single();
        Assert.AreEqual(7, loss.Occurrences);
        Assert.AreEqual(Ref("slide:257/shape:4/text/para:1"), loss.Target);
    }

    [TestMethod]
    public void Build_FeatureWithoutRef_TakesTheFirstRefThatIsGiven()
    {
        var builder = new PptLoadReportBuilder(DocumentFormat.Ppt, enabled: true);

        builder.PictPicture(null);
        builder.PictPicture(Ref("slide:257/shape:9"));

        ConversionLoss loss = builder.Build().Losses.Single();
        Assert.AreEqual(2, loss.Occurrences);
        Assert.AreEqual(Ref("slide:257/shape:9"), loss.Target);
    }

    [TestMethod]
    public void Build_CollectionOrder_DoesNotChangeTheReport()
    {
        var reversed = new PptLoadReportBuilder(DocumentFormat.Ppt, enabled: true);
        reversed.PictPicture(Ref("slide:261/shape:8"));
        reversed.LegacyDiagram(Ref("slide:260/shape:7"));
        reversed.LegacyShadow(PptLegacyShadowType.Double, Ref("slide:259/shape:6"));
        reversed.LegacyThreeD(Ref("slide:258/shape:5"));
        reversed.CustomDateFormat(Ref("slide:257/shape:4/text/para:2"));
        reversed.Emboss(Ref("slide:257/shape:4/text/para:1"));

        Assert.AreEqual(BuildFixture().Build().ToJson(), reversed.Build().ToJson());
    }

    [TestMethod]
    public void Build_Fixture_RoundTripsThroughTheJsonContract()
    {
        ConversionReport report = BuildFixture().Build();

        var read = ConversionReport.FromJson(report.ToJson());

        Assert.AreEqual(DocumentFormat.Ppt, read.SourceFormat);
        Assert.AreEqual(DocumentFormat.Unknown, read.TargetFormat);
        CollectionAssert.AreEqual(report.Losses.ToArray(), read.Losses.ToArray());
    }

    [TestMethod]
    public void Build_Fixture_CountsEachKind()
    {
        ConversionReport report = BuildFixture().Build();

        Assert.AreEqual(5, report.Count(ConversionLossKind.Approximated));
        Assert.AreEqual(1, report.Count(ConversionLossKind.Flattened));
        Assert.AreEqual(0, report.Count(ConversionLossKind.Dropped));
    }

    // ---- ReportConversion off ----

    [TestMethod]
    public void Build_Disabled_IsAnEmptyReportWhateverWasCollected()
    {
        var builder = new PptLoadReportBuilder(DocumentFormat.Ppt, enabled: false);
        builder.Emboss(Ref("slide:257/shape:4/text/para:1"));
        builder.LegacyThreeD(null);
        builder.LegacyShadow(PptLegacyShadowType.Rich, null);
        builder.CustomDateFormat(null);
        builder.LegacyDiagram(null);
        builder.PictPicture(null);

        Assert.IsFalse(builder.IsEnabled);
        Assert.AreEqual(0, builder.Count);
        Assert.AreEqual(0, builder.Build().Losses.Count);
    }

    [TestMethod]
    public void For_Options_FollowsReportConversion()
    {
        var on = PptLoadReportBuilder.For(DocumentFormat.Pps, new PptLoadOptions());
        var off = PptLoadReportBuilder.For(DocumentFormat.Pps, new PptLoadOptions { ReportConversion = false });

        Assert.IsTrue(on.IsEnabled);
        Assert.IsFalse(off.IsEnabled);
    }

    // ---- Arguments ----

    [TestMethod]
    [DataRow(DocumentFormat.Unknown)]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Ppt95)]
    [DataRow(DocumentFormat.Odp)]
    public void Constructor_NonBinaryPowerPointFormat_Throws(DocumentFormat format)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PptLoadReportBuilder(format, enabled: true));
    }

    [TestMethod]
    public void For_NullOptions_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PptLoadReportBuilder.For(DocumentFormat.Ppt, null!));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void Emboss_OccurrencesBelowOne_Throws(int occurrences)
    {
        var builder = new PptLoadReportBuilder(DocumentFormat.Ppt, enabled: true);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.Emboss(null, occurrences));
    }

    // ---- Presentation.LoadReport ----

    [TestMethod]
    public void LoadReport_PresentationFromCreate_IsAnEmptyReportThatIsNeverNull()
    {
        using var presentation = Presentation.Create();

        Assert.IsNotNull(presentation.LoadReport);
        Assert.AreEqual(0, presentation.LoadReport.Conversion.Losses.Count);
        Assert.AreEqual(DocumentFormat.Unknown, presentation.LoadReport.Conversion.SourceFormat);
    }

    [TestMethod]
    public void SetConversionReport_Report_IsExposedWithoutChangingTheVersion()
    {
        using var presentation = Presentation.Create();
        long version = presentation.Version;
        ConversionReport report = BuildFixture().Build();

        presentation.SetConversionReport(report);

        Assert.AreSame(report, presentation.LoadReport.Conversion);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void SetConversionReport_Null_Throws()
    {
        using var presentation = Presentation.Create();

        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.SetConversionReport(null!));
    }
}
