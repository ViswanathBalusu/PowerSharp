// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Formats;
using PowerSharp.Primitives.Blobs;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Transactions;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Importing;

/// <summary>
/// Tests of <see cref="ImportTransaction"/> (T31.01.05, FR-IMP-002, FR-IMP-501, TR-IMP-017): a fault injected after N created shapes leaves
/// the saved target byte-identical, a success commits once, cancellation rolls back, the blobs of a failed import stay unreferenced in the
/// store, an import inside an open transaction rolls back to its own savepoint only, and irreversible changes are reported.
/// </summary>
/// <remarks>
/// The PPTX writer is a stub in this build (E21), so "saved" is a deterministic test writer (<see cref="DeckTextWriter"/>) that persists the
/// pages, their shapes with IDs, names and text, the custom XML parts and the first slide number; the exact model is compared as well, by
/// <see cref="ModelStateDump"/>, which also covers state that a writer does not emit. The importer is a fake that creates slides, shapes, a
/// blob-backed part, and changes existing content, and throws after a given number of created shapes.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-501")]
[Requirement("FR-IMP-002")]
[Requirement("TR-IMP-017")]
public sealed class ImportTransactionTests
{
    private const string ImportedXml = "<imported/>";

    private static readonly FormatTable s_table = new([], [DeckTextWriter.Instance]);

    // A fake importer: renames a shape of the existing slide, adds a shape to it, adds two slides of three shapes each and a custom XML
    // part (which lives in the blob store). It has created 7 shapes when it ends. It throws after the failAfter-th created shape.
    private sealed class FakeImporter(Presentation presentation, int failAfter)
    {
        private int _created;

        internal int Created => _created;

        internal void Run()
        {
            Slide existing = presentation.Slides[0];
            existing.Shapes.Shapes[0].Name = "Renamed by the import";
            CreateShape(existing, "Added to the existing slide");
            _ = presentation.CustomXmlParts.Add(ImportedXml);
            for (int slideIndex = 0; slideIndex < 2; slideIndex++)
            {
                Slide slide = AddSlide(presentation);
                for (int shapeIndex = 0; shapeIndex < 3; shapeIndex++)
                {
                    CreateShape(slide, "Imported " + slideIndex.ToString(CultureInfo.InvariantCulture) + "." + shapeIndex.ToString(CultureInfo.InvariantCulture));
                }
            }
        }

        private void CreateShape(SlideBase page, string name)
        {
            TextShape shape = AddTextShape(page, name);
            _ = shape.EnsureTextBody().InsertParagraph(0, name + " text");
            _created++;
            if (_created == failAfter)
            {
                throw new InvalidDataException("Injected failure after " + _created.ToString(CultureInfo.InvariantCulture) + " created shapes.");
            }
        }
    }

    private const int ShapesCreatedBySuccess = 7;

    private static Presentation NewTarget()
    {
        Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        _ = AddTextShape(first, "Original title");
        Slide second = AddSlide(presentation);
        _ = AddTextShape(second, "Original body");
        _ = presentation.CustomXmlParts.Add("<a/>");

        // Removing a shape reads the comments of its slide, which creates the collection on first use; make it before the first dump.
        _ = first.Comments;
        _ = second.Comments;
        return presentation;
    }

    private static byte[] Save(Presentation presentation)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx, null, s_table);
        return stream.ToArray();
    }

    private static BlobId BlobOf(string text)
    {
        return BlobId.Parse(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))));
    }

    // ---- TR-IMP-017: fault injection ----

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    public void Run_FailingAfterNCreatedShapes_LeavesTheSavedTargetByteIdentical(int failAfter)
    {
        using Presentation presentation = NewTarget();
        byte[] savedBefore = Save(presentation);
        var dump = new ModelStateDump();
        string modelBefore = dump.Dump(presentation);
        var importer = new FakeImporter(presentation, failAfter);

        InvalidDataException thrown = Assert.ThrowsExactly<InvalidDataException>(() => ImportTransaction.Run(presentation, _ => importer.Run()));

        Assert.AreEqual(failAfter, importer.Created, "The failure came after the injected number of created shapes.");
        Assert.Contains("after " + failAfter.ToString(CultureInfo.InvariantCulture) + " created shapes", thrown.Message);
        CollectionAssert.AreEqual(savedBefore, Save(presentation), "The saved target is byte-identical to before.");
        ModelStateDump.AssertSame(modelBefore, dump.Dump(presentation));
        Assert.IsNull(DeckTransaction.GetOpen(presentation), "The scope ended its transaction.");
    }

    [TestMethod]
    public void Run_FailingBeforeAnythingWasCreated_ChangesNothing()
    {
        using Presentation presentation = NewTarget();
        byte[] savedBefore = Save(presentation);
        long version = presentation.Version;

        _ = Assert.ThrowsExactly<InvalidDataException>(() => ImportTransaction.Run(presentation, _ => throw new InvalidDataException("early")));

        CollectionAssert.AreEqual(savedBefore, Save(presentation));
        Assert.AreEqual(version, presentation.Version, "An empty import is rolled back without a change.");
    }

    [TestMethod]
    public void Run_TheExceptionOfTheImportEscapesUnchanged()
    {
        using Presentation presentation = NewTarget();
        var original = new InvalidOperationException("the importer's own failure");

        InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(
            () => ImportTransaction.Run(presentation, scope =>
            {
                _ = AddSlide(presentation);
                throw original;
            }));

        Assert.AreSame(original, thrown);
        Assert.IsFalse(thrown.Data.Contains(ImportTransaction.IrreversibleChangesDataKey), "The rollback was exact.");
    }

    [TestMethod]
    public void Run_Cancellation_RollsBackAndPropagates()
    {
        using Presentation presentation = NewTarget();
        byte[] savedBefore = Save(presentation);
        using var source = new CancellationTokenSource();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => ImportTransaction.Run(presentation, _ =>
        {
            var importer = new FakeImporter(presentation, failAfter: 0);
            importer.Run();
            source.Cancel();
            source.Token.ThrowIfCancellationRequested();
        }));

        CollectionAssert.AreEqual(savedBefore, Save(presentation));
        Assert.HasCount(2, presentation.Slides);
    }

    // ---- Success commits once ----

    [TestMethod]
    public void Run_Success_KeepsTheChangesAndPublishesOneChangeSet()
    {
        using Presentation presentation = NewTarget();
        var published = new List<ChangeSet>();
        DeckTransactionEvents.Of(presentation).Committed += published.Add;
        long versionBefore = presentation.Version;
        var importer = new FakeImporter(presentation, failAfter: 0);

        int created = ImportTransaction.Run(presentation, transaction =>
        {
            Assert.IsTrue(transaction.IsOpen);
            Assert.IsFalse(transaction.IsNested);
            Assert.AreEqual(versionBefore, transaction.VersionBefore);
            importer.Run();
            return importer.Created;
        });

        Assert.AreEqual(ShapesCreatedBySuccess, created);
        Assert.HasCount(4, presentation.Slides);
        Assert.AreEqual("Renamed by the import", presentation.Slides[0].Shapes.Shapes[0].Name);
        Assert.HasCount(1, published, "The import commits once.");
        Assert.AreEqual(versionBefore, published[0].VersionBefore);
        Assert.IsGreaterThan(versionBefore, presentation.Version);
        Assert.IsTrue(published[0].IsReversible);
        Assert.IsNull(DeckTransaction.GetOpen(presentation));
    }

    [TestMethod]
    public void Run_ActionOverload_RunsInTheScope()
    {
        using Presentation presentation = NewTarget();

        ImportTransaction.Run(presentation, transaction =>
        {
            Assert.IsTrue(transaction.IsOpen);
            _ = AddSlide(presentation);
        });

        Assert.HasCount(3, presentation.Slides);

        _ = Assert.ThrowsExactly<InvalidDataException>(() => ImportTransaction.Run(presentation, transaction =>
        {
            _ = AddSlide(presentation);
            throw new InvalidDataException("late");
        }));
        Assert.HasCount(3, presentation.Slides, "Only the failed run was rolled back.");
    }

    [TestMethod]
    public void Run_WhenTheImportCommitsItselfOrRollsBackItself_DoesNotDoItAgain()
    {
        using Presentation presentation = NewTarget();
        var published = new List<ChangeSet>();
        DeckTransactionEvents.Of(presentation).Committed += published.Add;

        ImportTransaction.Run(presentation, transaction =>
        {
            _ = AddSlide(presentation);
            transaction.Commit();
        });
        ImportTransaction.Run(presentation, transaction =>
        {
            _ = AddSlide(presentation);
            transaction.Rollback();
        });

        Assert.HasCount(1, published);
        Assert.HasCount(3, presentation.Slides);
    }

    // ---- The scope ----

    [TestMethod]
    public void Dispose_OfAnOpenScope_RollsItBack()
    {
        using Presentation presentation = NewTarget();
        byte[] savedBefore = Save(presentation);

        using (var transaction = ImportTransaction.Begin(presentation))
        {
            new FakeImporter(presentation, failAfter: 0).Run();
            Assert.HasCount(4, presentation.Slides);
        }

        CollectionAssert.AreEqual(savedBefore, Save(presentation));
        Assert.IsNull(DeckTransaction.GetOpen(presentation));
    }

    [TestMethod]
    public void Rollback_EndsTheScope_AndAnEndedScopeCannotChange()
    {
        using Presentation presentation = NewTarget();
        var rolledBack = ImportTransaction.Begin(presentation);
        _ = AddSlide(presentation);
        rolledBack.Rollback();
        Assert.AreEqual(ImportTransactionState.RolledBack, rolledBack.State);
        Assert.IsFalse(rolledBack.IsOpen);
        _ = Assert.ThrowsExactly<InvalidOperationException>(rolledBack.Commit);
        _ = Assert.ThrowsExactly<InvalidOperationException>(rolledBack.Rollback);
        rolledBack.Dispose();

        var committed = ImportTransaction.Begin(presentation);
        _ = AddSlide(presentation);
        committed.Commit();
        Assert.AreEqual(ImportTransactionState.Committed, committed.State);
        _ = Assert.ThrowsExactly<InvalidOperationException>(committed.Commit);
        _ = Assert.ThrowsExactly<InvalidOperationException>(committed.Rollback);
        committed.Dispose();
        Assert.HasCount(3, presentation.Slides, "Disposing a committed scope keeps its changes.");
    }

    [TestMethod]
    public void Begin_OnlyOneScopeAtATime_ButANewOneMayFollow()
    {
        using Presentation presentation = NewTarget();
        using var first = ImportTransaction.Begin(presentation);

        // A second scope joins the open transaction of the first one with a savepoint; it is nested.
        using var second = ImportTransaction.Begin(presentation);
        Assert.IsTrue(second.IsNested);
        Assert.IsFalse(first.IsNested);
        second.Rollback();
        first.Rollback();

        using var later = ImportTransaction.Begin(presentation);
        Assert.IsFalse(later.IsNested);
    }

    [TestMethod]
    public void Begin_Guards()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ImportTransaction.Begin(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ImportTransaction.Run(NewPresentation(), (Func<ImportTransaction, int>)null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ImportTransaction.Run(null!, _ => 0));
        Presentation disposed = NewPresentation();
        disposed.Dispose();
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => ImportTransaction.Begin(disposed));
    }

    // ---- Blobs ----

    [TestMethod]
    public void Rollback_OfAnImportThatAddedBlobs_RestoresTheReferencesAndKeepsTheBlobsUnreferenced()
    {
        using Presentation presentation = NewTarget();
        byte[] savedBefore = Save(presentation);
        BlobId importedId = BlobOf(ImportedXml);
        Assert.IsFalse(presentation.Blobs.Contains(importedId), "The imported part is new to the store.");
        var transaction = ImportTransaction.Begin(presentation);

        new FakeImporter(presentation, failAfter: 0).Run();
        Assert.IsTrue(presentation.Blobs.Contains(importedId));
        CollectionAssert.AreEqual(new[] { importedId }, transaction.AddedBlobs.ToArray());
        transaction.Rollback();

        Assert.HasCount(1, presentation.CustomXmlParts, "The part that the import added is gone from the model.");
        CollectionAssert.AreEqual(savedBefore, Save(presentation));
        Assert.IsTrue(presentation.Blobs.Contains(importedId), "The blob store has no removal; the blob stays, unreferenced.");
        CollectionAssert.AreEqual(new[] { importedId }, transaction.AddedBlobs.ToArray(), "The scope still names the blobs of the failed import.");
    }

    [TestMethod]
    public void AddedBlobs_ListsOnlyNewContent_InDigestOrder()
    {
        using Presentation presentation = NewTarget();
        BlobId existing = BlobOf("<a/>");
        Assert.IsTrue(presentation.Blobs.Contains(existing));

        using var transaction = ImportTransaction.Begin(presentation);
        Assert.IsEmpty(transaction.AddedBlobs);
        _ = presentation.CustomXmlParts.Add("<a/>");
        _ = presentation.CustomXmlParts.Add("<zeta/>");
        _ = presentation.CustomXmlParts.Add("<alpha/>");
        transaction.Commit();

        BlobId[] expected = [BlobOf("<zeta/>"), BlobOf("<alpha/>")];
        Array.Sort(expected);
        CollectionAssert.AreEqual(expected, transaction.AddedBlobs.ToArray(), "Equal content is stored once, so the blob that existed before is not an added one.");
    }

    [TestMethod]
    public void AddedBlobs_AfterTheScopeEnded_DoesNotNeedThePresentation()
    {
        Presentation presentation = NewTarget();
        var transaction = ImportTransaction.Begin(presentation);
        _ = presentation.CustomXmlParts.Add("<late/>");
        transaction.Commit();
        presentation.Dispose();

        CollectionAssert.AreEqual(new[] { BlobOf("<late/>") }, transaction.AddedBlobs.ToArray());
    }

    // ---- Inside an open transaction of the operations engine ----

    [TestMethod]
    public void Run_InsideAnOpenTransaction_RollsBackToItsOwnSavepointOnly()
    {
        using Presentation presentation = NewTarget();
        var published = new List<ChangeSet>();
        DeckTransactionEvents.Of(presentation).Committed += published.Add;
        var dump = new ModelStateDump();

        using var outer = DeckTransaction.Begin(presentation);
        presentation.Slides[0].Shapes.Shapes[0].Name = "Changed by the batch before the import";
        string afterBatchStep = dump.Dump(presentation);
        int changesBefore = outer.Changes.Count;

        _ = Assert.ThrowsExactly<InvalidDataException>(() => ImportTransaction.Run(presentation, transaction =>
        {
            Assert.IsTrue(transaction.IsNested);
            new FakeImporter(presentation, failAfter: 5).Run();
        }));

        ModelStateDump.AssertSame(afterBatchStep, dump.Dump(presentation));
        Assert.IsTrue(outer.IsOpen, "The enclosing transaction stays open.");
        Assert.AreEqual(changesBefore, outer.Changes.Count);
        Assert.IsEmpty(outer.Savepoints, "The savepoint of the import ended.");
        Assert.IsEmpty(published);
        Assert.AreEqual("Changed by the batch before the import", presentation.Slides[0].Shapes.Shapes[0].Name);
    }

    [TestMethod]
    public void Run_InsideAnOpenTransaction_Success_LeavesThePublishingToTheEnclosingTransaction()
    {
        using Presentation presentation = NewTarget();
        var published = new List<ChangeSet>();
        DeckTransactionEvents.Of(presentation).Committed += published.Add;

        var outer = DeckTransaction.Begin(presentation);
        ImportTransaction.Run(presentation, _ => new FakeImporter(presentation, failAfter: 0).Run());

        Assert.IsEmpty(published, "Nothing is published before the batch commits.");
        Assert.IsTrue(outer.IsOpen);
        Assert.IsEmpty(outer.Savepoints);
        _ = outer.Commit();

        Assert.HasCount(1, published, "The batch publishes the import once, with its other changes.");
        Assert.HasCount(4, presentation.Slides);
    }

    [TestMethod]
    public void Rollback_WhenTheEnclosingTransactionEndedUnderTheImport_IsReportedAsFaulted()
    {
        using Presentation presentation = NewTarget();
        var outer = DeckTransaction.Begin(presentation);
        var transaction = ImportTransaction.Begin(presentation);
        _ = AddSlide(presentation);
        _ = outer.Commit();

        _ = Assert.ThrowsExactly<InvalidOperationException>(transaction.Rollback);

        Assert.AreEqual(ImportTransactionState.Faulted, transaction.State);
        Assert.AreEqual(3, presentation.Slides.Count, "The enclosing commit kept the change; the import could not undo it.");
    }

    // ---- Irreversible changes ----

    [TestMethod]
    public void Run_WithAnIrreversibleChange_RollsBackTheRestAndReportsTheCount()
    {
        using Presentation presentation = NewTarget();
        int firstSlideNumber = presentation.FirstSlideNumber;
        byte[] savedBefore = Save(presentation);
        var original = new InvalidDataException("fails after an irreversible change");

        InvalidDataException thrown = Assert.ThrowsExactly<InvalidDataException>(() => ImportTransaction.Run(presentation, transaction =>
        {
            _ = AddSlide(presentation);
            UnjournaledChange.SetFirstSlideNumber(presentation, firstSlideNumber + 3);
            Assert.AreEqual(1, transaction.IrreversibleChangeCount);
            throw original;
        }));

        Assert.AreSame(original, thrown);
        Assert.AreEqual(1, thrown.Data[ImportTransaction.IrreversibleChangesDataKey]);
        Assert.HasCount(2, presentation.Slides, "Everything reversible is undone.");
        Assert.AreEqual(firstSlideNumber + 3, presentation.FirstSlideNumber, "The irreversible change stays, as reported.");
        Assert.AreNotEqual(Convert.ToHexString(savedBefore), Convert.ToHexString(Save(presentation)), "The saved target shows the irreversible change.");
    }

    [TestMethod]
    public void Rollback_WithAnIrreversibleChange_KeepsTheCountAfterTheScopeEnded()
    {
        using Presentation presentation = NewTarget();
        var transaction = ImportTransaction.Begin(presentation);
        Assert.AreEqual(0, transaction.IrreversibleChangeCount);
        UnjournaledChange.SetFirstSlideNumber(presentation, presentation.FirstSlideNumber + 1);
        UnjournaledChange.SetFirstSlideNumber(presentation, presentation.FirstSlideNumber + 1);
        Assert.AreEqual(2, transaction.IrreversibleChangeCount);
        transaction.Rollback();

        Assert.AreEqual(2, transaction.IrreversibleChangeCount);
    }

    [TestMethod]
    public void Commit_WithAnIrreversibleChange_IsAllowed()
    {
        using Presentation presentation = NewTarget();
        int firstSlideNumber = presentation.FirstSlideNumber;

        ImportTransaction.Run(presentation, _ => UnjournaledChange.SetFirstSlideNumber(presentation, firstSlideNumber + 1));

        Assert.AreEqual(firstSlideNumber + 1, presentation.FirstSlideNumber);
    }

    [TestMethod]
    public void IrreversibleChangeCount_InsideAnOpenTransaction_CountsOnlyTheChangesOfTheImport()
    {
        using Presentation presentation = NewTarget();
        using var outer = DeckTransaction.Begin(presentation);
        UnjournaledChange.SetFirstSlideNumber(presentation, presentation.FirstSlideNumber + 1);
        Assert.IsFalse(outer.IsReversible);

        using var transaction = ImportTransaction.Begin(presentation);
        Assert.AreEqual(0, transaction.IrreversibleChangeCount, "The change before the import is the batch's, not the import's.");
        UnjournaledChange.SetFirstSlideNumber(presentation, presentation.FirstSlideNumber + 1);
        Assert.AreEqual(1, transaction.IrreversibleChangeCount);
        transaction.Rollback();
        Assert.AreEqual(1, transaction.IrreversibleChangeCount);
    }

    // ---- The test writer ----

    /// <summary>The text form of a deck, in the place of the PPTX writer: what the importer can change, one line per fact.</summary>
    private sealed class DeckTextWriter : IPresentationWriter
    {
        private static readonly DocumentFormat[] s_formats = [DocumentFormat.Pptx];

        private DeckTextWriter()
        {
        }

        internal static DeckTextWriter Instance { get; } = new();

        public IReadOnlyList<DocumentFormat> Formats => s_formats;

        public void Write(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options)
        {
            var text = new StringBuilder();
            _ = text.Append("first-slide-number\t").Append(presentation.FirstSlideNumber.ToString(CultureInfo.InvariantCulture)).Append('\n');
            foreach (CustomXmlPart part in presentation.CustomXmlParts)
            {
                _ = text.Append("custom-xml\t").Append(part.GetXml()).Append('\n');
            }

            foreach (Slide slide in presentation.Slides)
            {
                _ = text.Append("slide\t").Append(slide.PageId.ToString(CultureInfo.InvariantCulture)).Append('\n');
                foreach (Shape shape in slide.Shapes.Shapes)
                {
                    _ = text.Append("shape\t").Append(shape.Id.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(shape.Name);
                    if (shape is TextShape { TextBody: { } body })
                    {
                        foreach (Paragraph paragraph in body.Paragraphs)
                        {
                            _ = text.Append('\t').Append(string.Concat(paragraph.Items.OfType<Run>().Select(static run => run.Text)));
                        }
                    }

                    _ = text.Append('\n');
                }
            }

            byte[] bytes = new UTF8Encoding(false).GetBytes(text.ToString());
            stream.Write(bytes, 0, bytes.Length);
        }

        public ValueTask WriteAsync(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken)
        {
            Write(presentation, stream, format, options);
            return ValueTask.CompletedTask;
        }
    }
}
