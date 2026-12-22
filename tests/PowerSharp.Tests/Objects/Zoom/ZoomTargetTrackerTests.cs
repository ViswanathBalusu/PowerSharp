// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Objects.Zoom;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-164")]
[Requirement("FR-MED-165")]
public sealed class ZoomTargetTrackerTests
{
    private static readonly Rect2D s_bounds = new(new Point2D(new Length(10), new Length(20)), new Size2D(new Length(300), new Length(400)));

    private static Presentation Deck(out ShapeCollection shapes, out CollectingDiagnosticsSink sink)
    {
        var presentation = Presentation.Create();
        for (int i = 0; i < 4; i++)
        {
            _ = presentation.Slides.Add(presentation.Layouts[0]);
        }

        _ = presentation.Sections.Add("A", presentation.Slides[0]);
        _ = presentation.Sections.Add("B", presentation.Slides[2]);
        sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        shapes = presentation.Slides[0].Shapes.Shapes;
        return presentation;
    }

    private static int Reports(CollectingDiagnosticsSink sink)
    {
        return sink.Diagnostics.Count(static d => d.Code.ToString() == "PS1508");
    }

    [TestMethod]
    public void RemovedSlide_LeavesTheZoomStale_AndReportsEachZoomOnce()
    {
        Presentation presentation = Deck(out ShapeCollection shapes, out CollectingDiagnosticsSink sink);
        Slide target = presentation.Slides[1];
        SlideZoomFrame first = shapes.AddSlideZoom(target, s_bounds);
        SlideZoomFrame second = shapes.AddSlideZoom(target, s_bounds);
        SlideZoomFrame other = shapes.AddSlideZoom(presentation.Slides[2], s_bounds);

        presentation.Slides.RemoveAt(1);

        Assert.IsTrue(first.IsStale);
        Assert.IsTrue(second.IsStale);
        Assert.IsFalse(other.IsStale);
        Assert.AreSame(target, first.Target);
        Assert.AreEqual(2, Reports(sink));
        Assert.IsTrue(shapes.Contains(first));
        first.Target = presentation.Slides[1];
        Assert.IsFalse(first.IsStale);
    }

    [TestMethod]
    [DataRow(SectionRemoval.KeepSlides)]
    [DataRow(SectionRemoval.DeleteSlides)]
    public void RemovedSection_LeavesSectionAndSummaryZoomsStale(SectionRemoval mode)
    {
        Presentation presentation = Deck(out ShapeCollection shapes, out CollectingDiagnosticsSink sink);
        Section section = presentation.Sections[1];
        SectionZoomFrame zoom = shapes.AddSectionZoom(section, s_bounds);
        SummaryZoomFrame summary = shapes.AddSummaryZoom([presentation.Sections[0], section], s_bounds);

        presentation.Sections.Remove(section, mode);

        Assert.IsTrue(zoom.IsStale);
        Assert.IsFalse(summary.Items[0].IsStale);
        Assert.IsTrue(summary.Items[1].IsStale);
        Assert.AreEqual(2, Reports(sink));
    }

    [TestMethod]
    public void MovedSlidesAndSections_KeepTheTargetByIdentity()
    {
        Presentation presentation = Deck(out ShapeCollection shapes, out CollectingDiagnosticsSink sink);
        Section section = presentation.Sections[1];
        SectionZoomFrame zoom = shapes.AddSectionZoom(section, s_bounds);
        Slide moved = presentation.Slides[1];

        presentation.Sections.MoveSlides([moved], section, 0);
        Assert.AreSame(moved, zoom.Target.FirstSlide);
        presentation.Sections.Move(section, 0);

        Assert.AreSame(section, zoom.Target);
        Assert.IsFalse(zoom.IsStale);
        Assert.AreEqual(0, Reports(sink));
    }

    [TestMethod]
    public void EmptiedSection_IsNoMissingTarget()
    {
        Presentation presentation = Deck(out ShapeCollection shapes, out CollectingDiagnosticsSink sink);
        SectionZoomFrame zoom = shapes.AddSectionZoom(presentation.Sections[1], s_bounds);

        presentation.Slides.RemoveAt(3);
        presentation.Slides.RemoveAt(2);

        Assert.IsFalse(zoom.IsStale);
        Assert.AreEqual(0, Reports(sink));
    }

    [TestMethod]
    public void StaleZoom_IsSavedWithTheTargetItHad()
    {
        Presentation presentation = Deck(out ShapeCollection shapes, out _);
        _ = shapes.AddSlideZoom(presentation.Slides[1], s_bounds);
        presentation.Slides.RemoveAt(1);

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);

        output.Position = 0;
        var sink = new CollectingDiagnosticsSink();
        var again = Presentation.Load(output, new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        _ = Assert.ContainsSingle(again.Slides[0].Shapes.Shapes.OfType<UnknownGraphicFrame>());
        Assert.AreEqual(1, Reports(sink));
    }
}
