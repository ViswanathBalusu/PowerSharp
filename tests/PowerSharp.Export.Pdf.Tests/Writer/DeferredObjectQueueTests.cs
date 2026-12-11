// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>
/// Tests of the deferred objects at <c>EndDocument</c> (T27.01.06): they run phase by phase in the order of spec 27 FR-PDF-040 whatever
/// the order in which they were added, and a whole small document written through the queue puts the page tree, deferred images, fonts,
/// structure tree, outline, name trees, metadata, output intent, information dictionary and catalog in the file in that order.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DeferredObjectQueueTests
{
    private static readonly PdfDeferredPhase[] s_requiredOrder =
    [
        PdfDeferredPhase.Images,
        PdfDeferredPhase.Fonts,
        PdfDeferredPhase.StructureTree,
        PdfDeferredPhase.Outline,
        PdfDeferredPhase.NameTrees,
        PdfDeferredPhase.Metadata,
        PdfDeferredPhase.OutputIntent,
        PdfDeferredPhase.Information,
        PdfDeferredPhase.Catalog,
    ];

    [TestMethod]
    [Requirement("FR-PDF-040")]
    public void WriteAll_ForWritersAddedInAnyOrder_RunsThemInTheOrderOfTheRequirement()
    {
        DeferredObjectQueue queue = new();
        List<PdfDeferredPhase> ran = [];

        foreach (PdfDeferredPhase phase in s_requiredOrder.Reverse().Append(PdfDeferredPhase.PageTree))
        {
            PdfDeferredPhase captured = phase;
            queue.Add(phase, () => ran.Add(captured));
        }

        Assert.AreEqual(10, queue.Count);
        queue.WriteAll();

        CollectionAssert.AreEqual(s_requiredOrder.Prepend(PdfDeferredPhase.PageTree).ToList(), ran);
        Assert.AreEqual(0, queue.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-040")]
    public void WriteAll_ForSeveralWritersInOnePhase_KeepsTheOrderOfAdding()
    {
        DeferredObjectQueue queue = new();
        List<string> ran = [];

        queue.Add(PdfDeferredPhase.Fonts, () => ran.Add("font 1"));
        queue.Add(PdfDeferredPhase.Images, () => ran.Add("image"));
        queue.Add(PdfDeferredPhase.Fonts, () => ran.Add("font 2"));
        queue.Add(PdfDeferredPhase.Fonts, () => ran.Add("font 3"));
        queue.WriteAll();

        string[] expected = ["image", "font 1", "font 2", "font 3"];
        CollectionAssert.AreEqual(expected, ran);
    }

    [TestMethod]
    [Requirement("FR-PDF-040")]
    public void WriteAll_ForAWriterThatAddsAnotherToItsOwnOrALaterPhase_RunsTheNewOneInOrder()
    {
        DeferredObjectQueue queue = new();
        List<string> ran = [];

        queue.Add(PdfDeferredPhase.Fonts, () =>
        {
            ran.Add("font");
            queue.Add(PdfDeferredPhase.Fonts, () => ran.Add("descendant font"));
            queue.Add(PdfDeferredPhase.Outline, () => ran.Add("late outline"));
        });
        queue.Add(PdfDeferredPhase.StructureTree, () => ran.Add("structure"));
        queue.WriteAll();

        string[] expected = ["font", "descendant font", "structure", "late outline"];
        CollectionAssert.AreEqual(expected, ran);
    }

    [TestMethod]
    [Requirement("FR-PDF-040")]
    public void Add_ToAnEarlierPhaseWhileRunning_Throws()
    {
        DeferredObjectQueue queue = new();
        InvalidOperationException? thrown = null;

        queue.Add(PdfDeferredPhase.Outline, () =>
        {
            try
            {
                queue.Add(PdfDeferredPhase.Fonts, () => { });
            }
            catch (InvalidOperationException exception)
            {
                thrown = exception;
            }
        });
        queue.WriteAll();

        Assert.IsNotNull(thrown);
    }

    [TestMethod]
    [Requirement("FR-PDF-040")]
    public void WriteAll_WhileRunningOrAfterAFailure_BehavesPredictably()
    {
        DeferredObjectQueue queue = new();
        InvalidOperationException? nested = null;
        queue.Add(PdfDeferredPhase.Images, () =>
        {
            try
            {
                queue.WriteAll();
            }
            catch (InvalidOperationException exception)
            {
                nested = exception;
            }
        });
        queue.WriteAll();
        Assert.IsNotNull(nested, "A nested WriteAll is rejected.");

        queue.Add(PdfDeferredPhase.Images, () => throw new InvalidOperationException("boom"));
        Action failing = queue.WriteAll;
        Assert.ThrowsExactly<InvalidOperationException>(failing);

        // The queue can be used again after a failure; it is not stuck in the running state.
        queue.Add(PdfDeferredPhase.Images, () => { });
        queue.Add(PdfDeferredPhase.Catalog, () => { });
        Assert.AreEqual(3, queue.Count, "The failed writer stays queued with the two added after it.");
    }

    [TestMethod]
    [Requirement("FR-PDF-040")]
    public void Add_WithInvalidArguments_Throws()
    {
        DeferredObjectQueue queue = new();

        Action nullWriter = () => queue.Add(PdfDeferredPhase.Fonts, null!);
        Action badPhase = () => queue.Add((PdfDeferredPhase)99, () => { });
        Assert.ThrowsExactly<ArgumentNullException>(nullWriter);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(badPhase);
    }

    [TestMethod]
    [Requirement("FR-PDF-040")]
    [Requirement("FR-PDF-041")]
    [Requirement("FR-PDF-022")]
    public void EndDocument_WritingTheWholeSetThroughTheQueue_PutsTheObjectsInTheFileInTheRequiredOrder()
    {
        int pageNumber = 0;
        int contents = 0;
        List<int> expectedAfterTree = [];
        var written = WrittenObjects.Capture(objects =>
        {
            PageTreeBuilder tree = new(objects);
            DeferredObjectQueue queue = new();
            List<PdfDeferredPhase> deferred = [.. s_requiredOrder.Where(phase => phase is not PdfDeferredPhase.Catalog)];
            Dictionary<PdfDeferredPhase, int> allocated = [];
            foreach (PdfDeferredPhase phase in deferred)
            {
                allocated[phase] = objects.AllocateObjectNumber();
            }

            // One page whose resources are the deferred font and image, and whose content stream is written at once.
            PdfResourceScope scope = new();
            _ = scope.Use(PdfResourceKind.Font, allocated[PdfDeferredPhase.Fonts]);
            _ = scope.Use(PdfResourceKind.Image, allocated[PdfDeferredPhase.Images]);
            contents = objects.AllocateObjectNumber();
            pageNumber = tree.AddPage(new PdfPageEntry(960, 540, contents, scope));
            objects.BeginObject(contents).WriteNull();
            objects.EndObject();

            // Register in a scrambled order, the catalog first, to show that the queue and not the caller orders the objects.
            queue.Add(PdfDeferredPhase.Catalog, () => CatalogWriter.Write(objects, new PdfCatalogEntries { Outlines = allocated[PdfDeferredPhase.Outline], Metadata = allocated[PdfDeferredPhase.Metadata] }));
            foreach (PdfDeferredPhase phase in Enumerable.Reverse(deferred))
            {
                PdfDeferredPhase captured = phase;
                queue.Add(captured, () =>
                {
                    objects.BeginObject(allocated[captured]).WriteNull();
                    objects.EndObject();
                });
            }

            queue.Add(PdfDeferredPhase.PageTree, tree.Finish);
            queue.WriteAll();

            Assert.AreEqual(0, objects.FirstUnwrittenObject(), "Object numbers are not dense.");
            expectedAfterTree = [.. deferred.Select(phase => allocated[phase]), PdfObjectWriter.CatalogObjectNumber];
        });

        // The content stream first, then the page tree (the held page, then the root), then the deferred phases in the order of FR-PDF-040
        // with the catalog last.
        List<int> expected = [contents, pageNumber, PdfObjectWriter.PageTreeRootObjectNumber, .. expectedAfterTree];
        CollectionAssert.AreEqual(expected, written.Order.ToList());
    }
}
