// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Security;
using PowerSharp.Security.Risk;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Risk;

/// <summary>Tests of <see cref="OleObjectFrame.RiskFlags"/> and <see cref="SecurityRiskSummary"/> (T32.12.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-212")]
[Requirement("FR-SEC-213")]
public sealed class SecurityRiskSummaryTests
{
    private static readonly byte[] s_program = [0x4D, 0x5A, .. new byte[300_000]];

    private static OleObjectFrame AddEmbedded(Presentation presentation, Slide slide, byte[] data)
    {
        BlobId id = presentation.Blobs.Add(data);
        var frame = new OleObjectFrame(new EmbeddedOle(new OleEmbeddedData(id, OleDataKind.CompoundFile) { Home = presentation }));
        slide.Shapes.Shapes.Add(frame);
        return frame;
    }

    [TestMethod]
    public void Flags_AreComputedOnFirstUse_WithinTheReadBound_AndOnce()
    {
        using var presentation = Presentation.Create();
        OleObjectFrame frame = AddEmbedded(presentation, presentation.Slides.Add(presentation.Layouts[0]), s_program);
        long before = presentation.Blobs.Metrics.TotalBytesRead;

        _ = presentation.Slides[0].Shapes.Shapes.Count;
        Assert.AreEqual(before, presentation.Blobs.Metrics.TotalBytesRead);

        Assert.AreEqual(OleRiskFlags.Executable, frame.RiskFlags);
        long read = presentation.Blobs.Metrics.TotalBytesRead - before;
        Assert.IsInRange(1L, OleRiskClassifier.MaxPayloadBytes, read);

        _ = frame.RiskFlags;
        _ = presentation.Security.GetRiskSummary();
        Assert.AreEqual(before + read, presentation.Blobs.Metrics.TotalBytesRead);
    }

    [TestMethod]
    public void AChangedSource_IsExaminedAgain()
    {
        using var presentation = Presentation.Create();
        OleObjectFrame frame = AddEmbedded(presentation, presentation.Slides.Add(presentation.Layouts[0]), s_program);
        Assert.AreEqual(OleRiskFlags.Executable, frame.RiskFlags);

        frame.ChangeToLink(new Uri("file:///c:/data/report.xlsx"), updateAutomatically: false);

        Assert.AreEqual(OleRiskFlags.LinkedToExternalPath, frame.RiskFlags);
    }

    [TestMethod]
    public void MissingData_IsNotFullyChecked()
    {
        var frame = new OleObjectFrame(new EmbeddedOle(new OleEmbeddedData(default(BlobId), OleDataKind.CompoundFile)));

        Assert.AreEqual(OleRiskFlags.NotFullyChecked, frame.RiskFlags);
    }

    [TestMethod]
    public void TheSummary_ListsObjectsOfSlidesGroupsAndMasters()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        OleObjectFrame program = AddEmbedded(presentation, slide, s_program);
        OleObjectFrame second = AddEmbedded(presentation, slide, [0x7F, 0x45, 0x4C, 0x46, 0, 0, 0, 0]);
        _ = slide.Shapes.Group([program, second]);
        var link = new OleObjectFrame(new LinkedOle(new Uri("file:///c:/run.vbs"), false));
        presentation.Masters[0].Shapes.Shapes.Add(link);

        SecurityRiskSummary summary = presentation.Security.GetRiskSummary();

        Assert.HasCount(3, summary.Objects);
        Assert.AreEqual(OleRiskFlags.Executable | OleRiskFlags.Script | OleRiskFlags.LinkedToExternalPath, summary.Flags);
        Assert.AreEqual(OleRiskFlags.Script | OleRiskFlags.LinkedToExternalPath, summary.Objects.Single(risk => ReferenceEquals(risk.Frame, link)).Flags);
    }

    [TestMethod]
    public void APresentationWithoutObjects_HasAnEmptySummary()
    {
        using var presentation = Presentation.Create();
        SecurityRiskSummary summary = presentation.Security.GetRiskSummary();

        Assert.IsEmpty(summary.Objects);
        Assert.AreEqual(OleRiskFlags.None, summary.Flags);
    }
}
