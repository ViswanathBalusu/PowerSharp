// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Layers;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Transparency;

/// <summary>
/// Tests of the tracker behind the page groups (T27.05.04, spec 27 FR-PDF-098): which ExtGState parameters are transparency, what the registry
/// marks, and how a resource scope is asked. The cases follow ISO 32000-2 section 11.6.1 (what transparency is: a constant opacity below 1, a
/// blend mode other than Normal, a soft mask other than None).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PageTransparencyTrackerTests
{
    [TestMethod]
    [Requirement("FR-PDF-098")]
    [DataRow(9_999L, null, true)]
    [DataRow(null, 9_999L, true)]
    [DataRow(0L, 0L, true)]
    [DataRow(10_000L, 10_000L, false)]
    [DataRow(10_000L, null, false)]
    [DataRow(null, 10_000L, false)]
    public void OpacityBelowOne_IsTransparency(long? stroking, long? nonStroking, bool transparent)
    {
        Assert.AreEqual(transparent, PageTransparencyTracker.IsTransparent(new ExtGStateParameters(stroking, nonStroking)));
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    [Requirement("FR-PDF-093")]
    public void BlendMode_IsTransparency_ExceptNormal()
    {
        Assert.IsFalse(PageTransparencyTracker.IsTransparent(new ExtGStateParameters(10_000, 10_000, BlendMode.Normal)));
        foreach (BlendMode mode in Enum.GetValues<BlendMode>().Where(static m => m != BlendMode.Normal))
        {
            Assert.IsTrue(PageTransparencyTracker.IsTransparent(new ExtGStateParameters(10_000, 10_000, mode)), mode.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    [Requirement("FR-PDF-094")]
    public void SoftMask_IsTransparency_ExceptNone()
    {
        Assert.IsFalse(PageTransparencyTracker.IsTransparent(new ExtGStateParameters(10_000, 10_000, null, ExtGStateSoftMask.None)));
        Assert.IsTrue(PageTransparencyTracker.IsTransparent(new ExtGStateParameters(10_000, 10_000, null, ExtGStateSoftMask.Of(5))));
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    public void Registry_MarksOnlyTheStatesThatAreTransparency()
    {
        PageTransparencyTracker tracker = new();
        int opaque = 0;
        int half = 0;
        int blend = 0;
        int mask = 0;
        int ended = 0;
        _ = WrittenObjects.Capture(objects =>
        {
            ExtGStateRegistry states = new(objects, 0, tracker);
            opaque = states.GetState(new ExtGStateParameters(10_000, 10_000));
            half = states.GetState(new ExtGStateParameters(5_000, 5_000));
            blend = states.GetState(new ExtGStateParameters(10_000, 10_000, BlendMode.Overlay));
            mask = states.GetState(new ExtGStateParameters(10_000, 10_000, null, ExtGStateSoftMask.Of(2)));
            ended = states.GetState(new ExtGStateParameters(10_000, 10_000, null, ExtGStateSoftMask.None));

            // A second request finds the same object and the mark stays.
            Assert.AreEqual(half, states.GetState(new ExtGStateParameters(5_000, 5_000)));
        });

        Assert.IsFalse(tracker.IsMarked(opaque));
        Assert.IsTrue(tracker.IsMarked(half));
        Assert.IsTrue(tracker.IsMarked(blend));
        Assert.IsTrue(tracker.IsMarked(mask));
        Assert.IsFalse(tracker.IsMarked(ended));
        Assert.AreEqual(3, tracker.MarkedCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    public void Registry_WithoutATracker_StillWrites()
    {
        _ = WrittenObjects.Capture(objects =>
        {
            ExtGStateRegistry states = new(objects);

            Assert.IsNull(states.Transparency);
            Assert.AreEqual(3, states.GetState(new ExtGStateParameters(5_000, 5_000)));
        });
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    public void Uses_IsTrueWhenTheScopeNamesAMarkedObject_OfAnyKindThatCarriesTransparency()
    {
        foreach (PdfResourceKind kind in new[] { PdfResourceKind.ExtGState, PdfResourceKind.Form, PdfResourceKind.Pattern, PdfResourceKind.Image })
        {
            PageTransparencyTracker tracker = new();
            tracker.MarkTransparent(9);
            PdfResourceScope scope = new();
            _ = scope.Use(kind, 4);
            Assert.IsFalse(tracker.Uses(scope), kind + " 4 is not marked");

            _ = scope.Use(kind, 9);
            Assert.IsTrue(tracker.Uses(scope), kind + " 9 is marked");
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    public void Uses_IgnoresFontsShadingsColorSpacesAndProperties()
    {
        PageTransparencyTracker tracker = new();
        tracker.MarkTransparent(9);
        PdfResourceScope scope = new();
        _ = scope.Use(PdfResourceKind.Font, 9);
        _ = scope.Use(PdfResourceKind.Shading, 9);
        _ = scope.Use(PdfResourceKind.ColorSpace, 9);
        _ = scope.Use(PdfResourceKind.Properties, 9);

        Assert.IsFalse(tracker.Uses(scope));
        Assert.IsFalse(tracker.Uses(new PdfResourceScope()));
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    public void MarkTransparent_IsIdempotent_AndChecksTheNumber()
    {
        PageTransparencyTracker tracker = new();
        tracker.MarkTransparent(3);
        tracker.MarkTransparent(3);

        Assert.AreEqual(1, tracker.MarkedCount);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tracker.MarkTransparent(0));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => tracker.Uses(null!));
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    public void UsesAny_LooksAtOneKindAtATime_EvenWhenImagesAndFormsShareADictionary()
    {
        PdfResourceScope scope = new();
        _ = scope.Use(PdfResourceKind.Image, 5);
        _ = scope.Use(PdfResourceKind.Form, 6);

        Assert.IsTrue(scope.UsesAny(PdfResourceKind.Image, static n => n == 5));
        Assert.IsFalse(scope.UsesAny(PdfResourceKind.Image, static n => n == 6));
        Assert.IsTrue(scope.UsesAny(PdfResourceKind.Form, static n => n == 6));
        Assert.IsFalse(scope.UsesAny(PdfResourceKind.Form, static n => n == 5));
        Assert.IsFalse(scope.UsesAny(PdfResourceKind.Font, static _ => true));
        Assert.IsFalse(new PdfResourceScope().UsesAny(PdfResourceKind.Form, static _ => true));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => scope.UsesAny(PdfResourceKind.Form, null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => scope.UsesAny((PdfResourceKind)99, static _ => true));
    }
}
