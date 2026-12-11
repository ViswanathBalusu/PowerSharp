// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Resources;

/// <summary>
/// Tests of the external resource inventory: <c>Presentation.GetExternalResources</c> aggregates what the registered
/// <c>IExternalResourceSource</c> instances report, in a deterministic order and without fetching (T05.04.06, FR-DIA-244,
/// spec 05 section 4.12).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-244")]
public sealed class ExternalResourceInventoryTests
{
    private static readonly Guid s_seed = new("5b1c7e90-2d4a-4f68-9e03-7a61d8c2f415");

    private static readonly ExternalResourceInfo s_picture = new(ResourceKind.Image, "slide:256/shape:2", "https://example.com/a.png", "rId3");

    private static readonly ExternalResourceInfo s_video = new(ResourceKind.Video, "slide:256/shape:5", "..\\media\\clip.mp4", "rId4");

    private static readonly ExternalResourceInfo s_workbook = new(ResourceKind.Workbook, null, "file:///C:/data/book.xlsx", null);

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    // ---- The empty presentation ----

    [TestMethod]
    public void GetExternalResources_OfAnEmptyPresentation_IsEmpty()
    {
        using Presentation presentation = NewPresentation();

        IReadOnlyList<ExternalResourceInfo> items = presentation.GetExternalResources();

        Assert.IsNotNull(items);
        Assert.IsEmpty(items);
    }

    [TestMethod]
    public void GetExternalResources_WithASourceThatHasNothing_IsEmpty()
    {
        using Presentation presentation = NewPresentation();
        presentation.RegisterExternalResourceSource(new FakeSource());

        Assert.IsEmpty(presentation.GetExternalResources());
    }

    // ---- Aggregation ----

    [TestMethod]
    public void GetExternalResources_ListsTheItemsOfASourceInItsOrder()
    {
        using Presentation presentation = NewPresentation();
        presentation.RegisterExternalResourceSource(new FakeSource(s_video, s_picture));

        IReadOnlyList<ExternalResourceInfo> items = presentation.GetExternalResources();

        CollectionAssert.AreEqual(new[] { s_video, s_picture }, items.ToArray());
    }

    [TestMethod]
    public void GetExternalResources_AsksTheSourcesInTheOrderOfRegistration()
    {
        using Presentation presentation = NewPresentation();
        presentation.RegisterExternalResourceSource(new FakeSource(s_workbook));
        presentation.RegisterExternalResourceSource(new FakeSource(s_picture, s_video));

        IReadOnlyList<ExternalResourceInfo> items = presentation.GetExternalResources();

        CollectionAssert.AreEqual(new[] { s_workbook, s_picture, s_video }, items.ToArray());
    }

    [TestMethod]
    public void GetExternalResources_DoesNotRemoveDuplicateItemsOfDifferentSources()
    {
        using Presentation presentation = NewPresentation();
        presentation.RegisterExternalResourceSource(new FakeSource(s_picture));
        presentation.RegisterExternalResourceSource(new FakeSource(s_picture));

        Assert.HasCount(2, presentation.GetExternalResources());
    }

    [TestMethod]
    public void RegisterExternalResourceSource_TheSameInstanceTwice_ListsItsItemsOnce()
    {
        using Presentation presentation = NewPresentation();
        var source = new FakeSource(s_picture);
        presentation.RegisterExternalResourceSource(source);
        presentation.RegisterExternalResourceSource(source);

        Assert.HasCount(1, presentation.GetExternalResources());
        Assert.AreEqual(1, source.Calls);
    }

    [TestMethod]
    public void GetExternalResources_PassesThePresentationToTheSource()
    {
        using Presentation presentation = NewPresentation();
        var source = new FakeSource(s_picture);
        presentation.RegisterExternalResourceSource(source);

        _ = presentation.GetExternalResources();

        Assert.AreSame(presentation, source.LastPresentation);
    }

    [TestMethod]
    public void GetExternalResources_ASourceCanBeSharedByPresentationsAndEachSeesItsOwn()
    {
        using Presentation first = NewPresentation();
        using Presentation second = NewPresentation();
        var source = new FakeSource(s_picture);
        first.RegisterExternalResourceSource(source);
        second.RegisterExternalResourceSource(source);
        second.RegisterExternalResourceSource(new FakeSource(s_video));

        Assert.HasCount(1, first.GetExternalResources());
        Assert.HasCount(2, second.GetExternalResources());
    }

    [TestMethod]
    public void GetExternalResources_IsDeterministicAndReturnsASnapshot()
    {
        using Presentation presentation = NewPresentation();
        presentation.RegisterExternalResourceSource(new FakeSource(s_picture, s_video));

        IReadOnlyList<ExternalResourceInfo> first = presentation.GetExternalResources();
        presentation.RegisterExternalResourceSource(new FakeSource(s_workbook));
        IReadOnlyList<ExternalResourceInfo> second = presentation.GetExternalResources();

        Assert.HasCount(2, first, "A later registration changes an earlier result.");
        CollectionAssert.AreEqual(new[] { s_picture, s_video, s_workbook }, second.ToArray());
        CollectionAssert.AreEqual(second.ToArray(), presentation.GetExternalResources().ToArray());
    }

    [TestMethod]
    public void GetExternalResources_DoesNotChangeTheModel()
    {
        using Presentation presentation = NewPresentation();
        presentation.RegisterExternalResourceSource(new FakeSource(s_picture));
        long before = presentation.Version;

        _ = presentation.GetExternalResources();

        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void GetExternalResources_AFailingSourcePropagatesItsException()
    {
        using Presentation presentation = NewPresentation();
        presentation.RegisterExternalResourceSource(new ThrowingSource());

        Assert.ThrowsExactly<InvalidOperationException>(() => presentation.GetExternalResources());
    }

    [TestMethod]
    public void RegisterExternalResourceSource_FromManyThreads_KeepsEverySourceOnce()
    {
        using Presentation presentation = NewPresentation();
        var sources = new FakeSource[32];
        for (int i = 0; i < sources.Length; i++)
        {
            sources[i] = new FakeSource(new ExternalResourceInfo(ResourceKind.Image, null, "https://example.com/" + i, null));
        }

        Parallel.ForEach(sources, source =>
        {
            presentation.RegisterExternalResourceSource(source);
            presentation.RegisterExternalResourceSource(source);
        });

        IReadOnlyList<ExternalResourceInfo> items = presentation.GetExternalResources();
        Assert.HasCount(sources.Length, items);
        Assert.HasCount(sources.Length, items.Select(static item => item.Target).Distinct());
    }

    [TestMethod]
    public void RegisterExternalResourceSource_Null_Throws()
    {
        using Presentation presentation = NewPresentation();

        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.RegisterExternalResourceSource(null!));
    }

    // ---- The item ----

    [TestMethod]
    public void ExternalResourceInfo_KeepsKindOwnerTargetAndRelationshipExactlyAsGiven()
    {
        var item = new ExternalResourceInfo(ResourceKind.OleObject, "slide:257/shape:9", " ..\\Ole Dir\\obj.xls ", "rId12");

        Assert.AreEqual(ResourceKind.OleObject, item.Kind);
        Assert.AreEqual("slide:257/shape:9", item.OwnerRef);
        Assert.AreEqual(" ..\\Ole Dir\\obj.xls ", item.Target);
        Assert.AreEqual("rId12", item.RelationshipId);
    }

    [TestMethod]
    public void ExternalResourceInfo_OwnerAndRelationshipMayBeNull_AndEqualityIsByValue()
    {
        var a = new ExternalResourceInfo(ResourceKind.Workbook, null, "book.xlsx", null);
        var b = new ExternalResourceInfo(ResourceKind.Workbook, null, "book.xlsx", null);

        Assert.AreEqual(a, b);
        Assert.AreNotEqual(a, a with { RelationshipId = "rId1" });
    }

    [TestMethod]
    public void ExternalResourceInfo_NullTarget_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ExternalResourceInfo(ResourceKind.Image, null, null!, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => s_picture with { Target = null! });
    }

    [TestMethod]
    public void ExternalResourceInfo_UndefinedKind_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ExternalResourceInfo((ResourceKind)99, null, "a.png", null));
    }

    private sealed class FakeSource : IExternalResourceSource
    {
        private readonly ExternalResourceInfo[] _items;

        public FakeSource(params ExternalResourceInfo[] items)
        {
            _items = items;
        }

        public int Calls { get; private set; }

        public Presentation? LastPresentation { get; private set; }

        public IEnumerable<ExternalResourceInfo> GetExternalResources(Presentation presentation)
        {
            Calls++;
            LastPresentation = presentation;
            return _items;
        }
    }

    private sealed class ThrowingSource : IExternalResourceSource
    {
        public IEnumerable<ExternalResourceInfo> GetExternalResources(Presentation presentation)
        {
            throw new InvalidOperationException("The source failed.");
        }
    }
}
