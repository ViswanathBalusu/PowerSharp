// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Tests.Model;

/// <summary>
/// Tests of the change batch: an edit that changes many nodes is one recorded change, so that a call of the math editing operations
/// increases the presentation version once (T19.05.05, FR-MTH-010, FR-ARC-031).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ARC-031")]
[Requirement("FR-MTH-010")]
public sealed class ChangeBatchTests
{
    private static (Presentation Presentation, TestNode Page, List<PresentationChange> Changes) NewObserved()
    {
        var presentation = new Presentation();
        var pages = new TestNodeCollection(presentation);
        TestNode page = pages.Add(new TestNode("page"));
        var changes = new List<PresentationChange>();
        presentation.VersionStamp.Changed += changes.Add;
        return (presentation, page, changes);
    }

    [TestMethod]
    public void Batch_RecordsOneChangeOfTheScopeForManyMutations()
    {
        (Presentation presentation, TestNode page, List<PresentationChange> changes) = NewObserved();
        long version = presentation.Version;

        using (ChangeBatch.Begin(page))
        {
            page.Value = 1;
            page.Value = 2;
            _ = page.Children.Add(new TestNode("a"));
            _ = page.Children.Add(new TestNode("b"));
            page.Children.RemoveAt(0);
            Assert.AreEqual(version, presentation.Version, "Nothing is recorded while the batch is open.");
            Assert.IsEmpty(changes);
        }

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.HasCount(1, changes);
        Assert.AreEqual(ChangeKind.Property, changes[0].Kind);
        Assert.AreSame(page, changes[0].Scope);
        Assert.AreSame(page, changes[0].Node);
        Assert.AreEqual(version + 1, changes[0].Version);
        Assert.AreEqual(2, page.Value, "The mutations themselves are applied.");
        Assert.HasCount(1, page.Children);
    }

    [TestMethod]
    public void Batch_WithoutAMutationRecordsNothing()
    {
        (Presentation presentation, TestNode page, List<PresentationChange> changes) = NewObserved();
        long version = presentation.Version;

        using (ChangeBatch.Begin(page))
        {
            page.Value = 0;
        }

        Assert.AreEqual(version, presentation.Version);
        Assert.IsEmpty(changes);
    }

    [TestMethod]
    public void Batches_NestAndOnlyTheOutermostRecords()
    {
        (Presentation presentation, TestNode page, List<PresentationChange> changes) = NewObserved();
        TestNode child = page.Children.Add(new TestNode("child"));
        changes.Clear();
        long version = presentation.Version;

        using (ChangeBatch.Begin(page))
        {
            using (ChangeBatch.Begin(child))
            {
                child.Value = 5;
            }

            Assert.AreEqual(version, presentation.Version, "The inner batch ends without recording.");
            page.Value = 6;
        }

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.HasCount(1, changes);
        Assert.AreSame(page, changes[0].Scope, "The outermost batch names the change.");
    }

    [TestMethod]
    public void Batch_RecordsWhatItChangedAlsoWhenTheBodyThrows()
    {
        (Presentation presentation, TestNode page, List<PresentationChange> changes) = NewObserved();
        long version = presentation.Version;

        try
        {
            using var batch = ChangeBatch.Begin(page);
            page.Value = 9;
            throw new FormatException();
        }
        catch (FormatException)
        {
        }

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.HasCount(1, changes);
    }

    [TestMethod]
    public void MutationsAfterABatchRecordOneByOneAgain()
    {
        (Presentation presentation, TestNode page, List<PresentationChange> changes) = NewObserved();

        using (ChangeBatch.Begin(page))
        {
            page.Value = 1;
        }

        long version = presentation.Version;
        page.Value = 2;
        page.Value = 3;

        Assert.AreEqual(version + 2, presentation.Version);
        Assert.HasCount(3, changes);
    }

    [TestMethod]
    public void Batch_OverANodeOutsideAPresentationDoesNothing()
    {
        var detached = new TestNode("detached");

        using (ChangeBatch.Begin(detached))
        {
            detached.Value = 3;
            _ = detached.Children.Add(new TestNode("c"));
        }

        Assert.AreEqual(3, detached.Value);
        Assert.HasCount(1, detached.Children);
        Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            _ = ChangeBatch.Begin(null!);
        });
    }
}
