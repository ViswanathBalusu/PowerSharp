using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Model;

/// <summary>Tests of the scoped ID allocators (T01.04.02, IR-ARC-011, spec 01 section 6.1, spec 07 section 6.10).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-011")]
public sealed class IdAllocatorTests
{
    private static readonly Guid s_seed = new("00112233-4455-6677-8899-aabbccddeeff");

    // ---- Ranges ----

    [TestMethod]
    public void ForSlides_FirstIds_StartAt256AndIncrease()
    {
        var allocator = IdAllocator.ForSlides();

        Assert.AreEqual(256u, allocator.Allocate());
        Assert.AreEqual(257u, allocator.Allocate());
        Assert.AreEqual(258u, allocator.Allocate());
        Assert.AreEqual(256u, allocator.Min);
        Assert.AreEqual(2147483647u, allocator.Max);
    }

    [TestMethod]
    public void ForMastersAndLayouts_FirstIds_StartAt2147483648()
    {
        var allocator = IdAllocator.ForMastersAndLayouts();

        Assert.AreEqual(2147483648u, allocator.Allocate());
        Assert.AreEqual(2147483649u, allocator.Allocate());
        Assert.AreEqual(4294967295u, allocator.Max);
    }

    [TestMethod]
    public void ForShapes_FirstIds_StartAtOneAndNeverAllocateZero()
    {
        var allocator = IdAllocator.ForShapes();

        Assert.AreEqual(1u, allocator.Allocate());
        Assert.AreEqual(2u, allocator.Allocate());
        Assert.IsFalse(allocator.IsUsed(0));
        Assert.IsFalse(allocator.TryReserve(0));
        Assert.AreEqual(2147483647u, allocator.Max);
    }

    [TestMethod]
    public void ForCommentNumbers_FirstId_IsZero()
    {
        var allocator = IdAllocator.ForCommentNumbers();

        Assert.AreEqual(0u, allocator.Allocate());
        Assert.AreEqual(1u, allocator.Allocate());
    }

    [TestMethod]
    public void Constructor_InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IdAllocator("X", 5, 4));
        Assert.ThrowsExactly<ArgumentException>(() => new IdAllocator(" ", 1, 2));
        Assert.ThrowsExactly<ArgumentNullException>(() => new IdAllocator(null!, 1, 2));
    }

    // ---- Reservation ----

    [TestMethod]
    public void TryReserve_FileId_MarksUsedAndAllocationContinuesAboveIt()
    {
        var allocator = IdAllocator.ForSlides();

        bool reserved = allocator.TryReserve(300);
        uint next = allocator.Allocate();

        Assert.IsTrue(reserved);
        Assert.IsTrue(allocator.IsUsed(300));
        Assert.AreEqual(301u, next);
    }

    [TestMethod]
    public void TryReserve_SameIdTwice_ReturnsFalse()
    {
        var allocator = IdAllocator.ForSlides();

        Assert.IsTrue(allocator.TryReserve(256));
        Assert.IsFalse(allocator.TryReserve(256));
        Assert.AreEqual(1, allocator.Count);
    }

    [TestMethod]
    [DataRow(0u)]
    [DataRow(255u)]
    [DataRow(2147483648u)]
    [DataRow(uint.MaxValue)]
    public void TryReserve_SlideIdOutsideRange_ReturnsFalseAndReservesNothing(uint id)
    {
        var allocator = IdAllocator.ForSlides();

        Assert.IsFalse(allocator.TryReserve(id));
        Assert.IsFalse(allocator.IsUsed(id));
        Assert.AreEqual(0, allocator.Count);
        Assert.IsNull(allocator.Highest);
    }

    [TestMethod]
    [DataRow(0u)]
    [DataRow(2147483647u)]
    public void TryReserve_MasterIdBelowRange_ReturnsFalse(uint id)
    {
        Assert.IsFalse(IdAllocator.ForMastersAndLayouts().TryReserve(id));
    }

    [TestMethod]
    public void TryReserve_ReadIdsInAnyOrder_AllocationSkipsEveryUsedId()
    {
        var allocator = IdAllocator.ForShapes();
        foreach (uint id in new uint[] { 5, 2, 3, 9 })
        {
            Assert.IsTrue(allocator.TryReserve(id));
        }

        uint a = allocator.Allocate();
        uint b = allocator.Allocate();

        Assert.AreEqual(10u, a);
        Assert.AreEqual(11u, b);
        Assert.AreEqual(11u, allocator.Highest);
    }

    [TestMethod]
    public void Allocate_AfterGapsInReservedIds_DoesNotFillGaps()
    {
        var allocator = IdAllocator.ForSlides();
        allocator.TryReserve(256);
        allocator.TryReserve(400);

        Assert.AreEqual(401u, allocator.Allocate());
    }

    // ---- No reuse ----

    [TestMethod]
    public void Allocate_AfterNodeDeleted_NeverReusesItsId()
    {
        var presentation = new Presentation();
        var slides = new TestNodeCollection(presentation);
        var allocator = IdAllocator.ForSlides();
        var seen = new HashSet<uint>();

        for (int i = 0; i < 10; i++)
        {
            uint id = allocator.Allocate();
            Assert.IsTrue(seen.Add(id), "ID " + id + " was handed out twice.");
            TestNode slide = slides.Add(new TestNode("slide " + id));
            slides.Remove(slide);
        }

        Assert.HasCount(10, seen);
        Assert.AreEqual(265u, allocator.Highest);
    }

    [TestMethod]
    public void Allocate_ManyIds_AreUniqueAndIncreasing()
    {
        var allocator = IdAllocator.ForShapes();
        uint previous = 0;

        for (int i = 0; i < 1000; i++)
        {
            uint id = allocator.Allocate();
            Assert.IsGreaterThan(previous, id);
            previous = id;
        }

        Assert.AreEqual(1000, allocator.Count);
        Assert.AreEqual(1000u, allocator.Highest);
    }

    // ---- Exhaustion ----

    [TestMethod]
    public void Allocate_MaximumReached_TakesLowestNeverUsedValue()
    {
        var allocator = new IdAllocator("Small", 10, 14);
        allocator.TryReserve(11);
        allocator.TryReserve(14);

        Assert.AreEqual(14u, allocator.Highest);
        Assert.AreEqual(10u, allocator.Allocate());
        Assert.AreEqual(12u, allocator.Allocate());
        Assert.AreEqual(13u, allocator.Allocate());
    }

    [TestMethod]
    public void Allocate_ScopeExhausted_ThrowsResourceLimitExceeded()
    {
        var allocator = new IdAllocator("Small", 1, 3);
        allocator.Allocate();
        allocator.Allocate();
        allocator.Allocate();

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => allocator.Allocate());

        Assert.AreEqual("Small", exception.LimitId.Name);
        Assert.AreEqual(3L, exception.ConfiguredValue);
        Assert.AreEqual(4L, exception.ObservedValue);
        Assert.AreEqual(3, allocator.Count);
    }

    [TestMethod]
    public void Allocate_SlideMaximumReservedFromFile_TakesLowestUnused()
    {
        var allocator = IdAllocator.ForSlides();
        allocator.TryReserve(2147483647);

        Assert.AreEqual(256u, allocator.Allocate());
        Assert.AreEqual(257u, allocator.Allocate());
    }

    // ---- Determinism ----

    [TestMethod]
    public void Allocate_SameReservedSet_GivesSameSequence()
    {
        uint[] first = Sequence();
        uint[] second = Sequence();

        CollectionAssert.AreEqual(first, second);
        CollectionAssert.AreEqual(new uint[] { 301, 302, 303 }, first);

        static uint[] Sequence()
        {
            var allocator = IdAllocator.ForSlides();
            allocator.TryReserve(300);
            allocator.TryReserve(258);
            return [allocator.Allocate(), allocator.Allocate(), allocator.Allocate()];
        }
    }

    // ---- GUID allocator ----

    [TestMethod]
    public void CreateNameBased_Rfc9562Example_MatchesPublishedValue()
    {
        var dns = new Guid("6ba7b810-9dad-11d1-80b4-00c04fd430c8");

        Guid id = GuidIdAllocator.CreateNameBased(dns, "www.example.com");

        Assert.AreEqual(new Guid("2ed6657d-e927-568b-95e1-2665a8aea6a2"), id);
    }

    [TestMethod]
    public void Allocate_SectionAndOtherKinds_MatchUuidV5OfKindColonCounter()
    {
        var allocator = new GuidIdAllocator(s_seed);

        Assert.AreEqual(new Guid("2cf8d326-48af-5eeb-a67d-86c644de9fd0"), allocator.Allocate(GuidIdAllocator.SectionKind));
        Assert.AreEqual(new Guid("96d6158b-a5cf-5b87-9b98-7d7d1ac395f3"), allocator.Allocate(GuidIdAllocator.SectionKind));
        Assert.AreEqual(new Guid("ef1869a6-0683-54ac-a017-b9ff72e0193e"), allocator.Allocate(GuidIdAllocator.CommentKind));
        Assert.AreEqual(new Guid("6f0b9b82-e296-5965-8976-bb7ee90930ba"), allocator.Allocate(GuidIdAllocator.CommentAuthorKind));
    }

    [TestMethod]
    public void Allocate_SameSeed_GivesSameGuidsInSameOrder()
    {
        var first = new GuidIdAllocator(s_seed);
        var second = new GuidIdAllocator(s_seed);

        for (int i = 0; i < 25; i++)
        {
            Assert.AreEqual(first.Allocate("section"), second.Allocate("section"));
        }
    }

    [TestMethod]
    public void Allocate_DifferentSeeds_GiveDifferentGuids()
    {
        var first = new GuidIdAllocator(s_seed);
        var second = new GuidIdAllocator(new Guid("ffeeddcc-bbaa-9988-7766-554433221100"));

        Assert.AreNotEqual(first.Allocate("section"), second.Allocate("section"));
    }

    [TestMethod]
    public void Allocate_KindsHaveIndependentCountersAndDistinctGuids()
    {
        var allocator = new GuidIdAllocator(s_seed);

        Guid section = allocator.Allocate("section");
        Guid comment = allocator.Allocate("comment");
        Guid sectionAgain = allocator.Allocate("section");

        Assert.AreNotEqual(section, comment);
        Assert.AreNotEqual(section, sectionAgain);
        Assert.AreEqual(3, allocator.Count);
        Assert.AreEqual(new Guid("96d6158b-a5cf-5b87-9b98-7d7d1ac395f3"), sectionAgain);
    }

    [TestMethod]
    public void Allocate_Guid_HasVersion5AndRfcVariant()
    {
        var allocator = new GuidIdAllocator(s_seed);

        for (int i = 0; i < 50; i++)
        {
            string text = allocator.Allocate("section").ToString("D");

            Assert.AreEqual('5', text[14]);
            Assert.Contains(text[19], "89ab");
        }
    }

    [TestMethod]
    public void Allocate_ReservedFileGuid_IsSkippedAndKeptUsed()
    {
        var allocator = new GuidIdAllocator(s_seed);
        var firstOfSequence = new Guid("2cf8d326-48af-5eeb-a67d-86c644de9fd0");
        var secondOfSequence = new Guid("96d6158b-a5cf-5b87-9b98-7d7d1ac395f3");

        bool reserved = allocator.TryReserve(firstOfSequence);
        Guid allocated = allocator.Allocate("section");

        Assert.IsTrue(reserved);
        Assert.IsTrue(allocator.IsUsed(firstOfSequence));
        Assert.AreEqual(secondOfSequence, allocated);
    }

    [TestMethod]
    public void TryReserve_SameGuidTwice_ReturnsFalse()
    {
        var allocator = new GuidIdAllocator(s_seed);
        var id = Guid.NewGuid();

        Assert.IsTrue(allocator.TryReserve(id));
        Assert.IsFalse(allocator.TryReserve(id));
    }

    [TestMethod]
    public void Allocate_AfterGuidDeleted_NeverReusesIt()
    {
        var allocator = new GuidIdAllocator(s_seed);
        var seen = new HashSet<Guid>();

        for (int i = 0; i < 100; i++)
        {
            Assert.IsTrue(seen.Add(allocator.Allocate("section")));
        }

        Assert.AreEqual(100, allocator.Count);
    }

    [TestMethod]
    public void Allocate_EmptyKind_Throws()
    {
        var allocator = new GuidIdAllocator(s_seed);

        Assert.ThrowsExactly<ArgumentException>(() => allocator.Allocate(string.Empty));
        Assert.ThrowsExactly<ArgumentNullException>(() => allocator.Allocate(null!));
    }
}
