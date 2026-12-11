using PowerSharp.Testing;

namespace PowerSharp.Tests.Model;

/// <summary>
/// Tests of the deterministic identifier service (T07.01.06, FR-DOM-006, FR-DOM-150, spec 07 section 6.10). The golden
/// values were computed independently of the implementation with SHA-1 (UUID version 5) and SHA-256 over the
/// documented inputs.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-006")]
[Requirement("FR-DOM-150")]
public sealed class DeterministicIdsTests
{
    private static readonly Guid s_seed = new("00112233-4455-6677-8899-aabbccddeeff");

    // ---- Golden GUIDs ----

    [TestMethod]
    public void NewSectionId_FixedSeed_MatchesGoldenSequence()
    {
        var ids = new DeterministicIds(s_seed);

        Assert.AreEqual(new Guid("2cf8d326-48af-5eeb-a67d-86c644de9fd0"), ids.NewSectionId());
        Assert.AreEqual(new Guid("96d6158b-a5cf-5b87-9b98-7d7d1ac395f3"), ids.NewSectionId());
    }

    [TestMethod]
    public void NewGuid_EveryKind_MatchesGoldenFirstValue()
    {
        var ids = new DeterministicIds(s_seed);

        Assert.AreEqual(new Guid("ef1869a6-0683-54ac-a017-b9ff72e0193e"), ids.NewCommentId());
        Assert.AreEqual(new Guid("6f0b9b82-e296-5965-8976-bb7ee90930ba"), ids.NewCommentAuthorId());
        Assert.AreEqual(new Guid("ec07863d-1d55-5885-9040-2bfb6623b3cd"), ids.NewCustomXmlItemId());
        Assert.AreEqual(new Guid("e5209769-f4e4-5a0d-b5c0-310b92d7d119"), ids.NewFieldId());
    }

    [TestMethod]
    public void NewGuid_Allocated_AreUuidVersion5Variant1()
    {
        var ids = new DeterministicIds(s_seed);

        string text = ids.NewSectionId().ToString("D");

        Assert.AreEqual('5', text[14]);
        Assert.IsTrue("89ab".Contains(text[19], StringComparison.Ordinal), text);
    }

    [TestMethod]
    public void NewGuid_KindsAreIndependent_AnotherKindDoesNotAdvanceTheCounter()
    {
        var ids = new DeterministicIds(s_seed);

        _ = ids.NewCommentId();
        _ = ids.NewFieldId();
        _ = ids.NewCreationId();

        Assert.AreEqual(new Guid("2cf8d326-48af-5eeb-a67d-86c644de9fd0"), ids.NewSectionId());
    }

    [TestMethod]
    public void NewGuid_CustomKind_UsesItsOwnCounter()
    {
        var first = new DeterministicIds(s_seed);
        var second = new DeterministicIds(s_seed);

        Guid a = first.NewGuid("section");
        Guid b = second.NewSectionId();

        Assert.AreEqual(b, a);
        Assert.AreNotEqual(first.NewGuid("other"), first.NewGuid("section"));
        Assert.ThrowsExactly<ArgumentException>(() => first.NewGuid(string.Empty));
    }

    [TestMethod]
    public void NewGuid_ReservedGuid_IsSkippedAndCountersOnlyIncrease()
    {
        var ids = new DeterministicIds(s_seed);
        Guid first = new("2cf8d326-48af-5eeb-a67d-86c644de9fd0");

        Assert.IsTrue(ids.TryReserveGuid(first));
        Assert.IsFalse(ids.TryReserveGuid(first));
        Assert.IsTrue(ids.IsGuidUsed(first));

        Assert.AreEqual(new Guid("96d6158b-a5cf-5b87-9b98-7d7d1ac395f3"), ids.NewSectionId());
        Assert.AreEqual(2, ids.GuidCount);
    }

    // ---- Golden creation IDs ----

    [TestMethod]
    public void NewCreationId_FixedSeed_MatchesGoldenSequence()
    {
        var ids = new DeterministicIds(s_seed);

        Assert.AreEqual(708957991u, ids.NewCreationId());
        Assert.AreEqual(2869494958u, ids.NewCreationId());
        Assert.AreEqual(4083600956u, ids.NewCreationId());
        Assert.AreEqual(3, ids.CreationIdCount);
    }

    [TestMethod]
    public void NewCreationId_ReservedValue_IsSkippedWithoutReusingTheCounter()
    {
        var ids = new DeterministicIds(s_seed);

        Assert.IsTrue(ids.TryReserveCreationId(708957991u));

        Assert.AreEqual(2869494958u, ids.NewCreationId());
        Assert.AreEqual(4083600956u, ids.NewCreationId());
    }

    [TestMethod]
    public void TryReserveCreationId_ZeroAndDuplicates_AreRejected()
    {
        var ids = new DeterministicIds(s_seed);

        Assert.IsFalse(ids.TryReserveCreationId(0));
        Assert.IsFalse(ids.IsCreationIdUsed(0));
        Assert.IsTrue(ids.TryReserveCreationId(7));
        Assert.IsFalse(ids.TryReserveCreationId(7));
        Assert.IsTrue(ids.IsCreationIdUsed(7));
    }

    [TestMethod]
    public void NewCreationId_ManyValues_AreNonZeroAndUnique()
    {
        var ids = new DeterministicIds(s_seed);
        HashSet<uint> seen = [];

        for (int i = 0; i < 2000; i++)
        {
            uint id = ids.NewCreationId();
            Assert.AreNotEqual(0u, id);
            Assert.IsTrue(seen.Add(id));
        }
    }

    // ---- Determinism ----

    [TestMethod]
    public void SameSeed_GivesIdenticalSequences_DifferentSeedsGiveDifferentOnes()
    {
        var first = new DeterministicIds(s_seed);
        var second = new DeterministicIds(s_seed);
        var other = new DeterministicIds(new Guid("ffeeddcc-bbaa-9988-7766-554433221100"));

        for (int i = 0; i < 20; i++)
        {
            Assert.AreEqual(first.NewCommentAuthorId(), second.NewCommentAuthorId());
            Assert.AreEqual(first.NewCreationId(), second.NewCreationId());
        }

        Assert.AreNotEqual(first.NewSectionId(), other.NewSectionId());
        Assert.AreNotEqual(first.NewCreationId(), other.NewCreationId());
    }

    // ---- Seeds ----

    [TestMethod]
    public void ForCreate_IdSeedGiven_UsesItAndIgnoresTheClock()
    {
        var clock = new TestClock();

        var ids = DeterministicIds.ForCreate(new CreateOptions { IdSeed = s_seed, TimeProvider = clock });

        Assert.AreEqual(s_seed, ids.Seed);
    }

    [TestMethod]
    public void ForCreate_NoIdSeed_DerivesTheSeedFromTheClockTicks()
    {
        var clock = new TestClock();

        var ids = DeterministicIds.ForCreate(new CreateOptions { TimeProvider = clock });

        Assert.AreEqual(new Guid("e162f96f-31e1-a704-4c20-6e8e11e8c20f"), ids.Seed);
        Assert.AreEqual(ids.Seed, DeterministicIds.SeedFromCreateTime(clock));
    }

    [TestMethod]
    public void ForCreate_ClockAdvanced_GivesAnotherSeed()
    {
        var clock = new TestClock();
        clock.Advance(TimeSpan.FromSeconds(1));

        var ids = DeterministicIds.ForCreate(new CreateOptions { TimeProvider = clock });

        Assert.AreEqual(new Guid("55953edd-0a1d-df11-7823-6501d32363a4"), ids.Seed);
    }

    [TestMethod]
    public void ForCreate_NullTimeProvider_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => DeterministicIds.SeedFromCreateTime(null!));
    }

    [TestMethod]
    public void ForCreate_NullOptions_UsesTheDefaults()
    {
        var ids = DeterministicIds.ForCreate(null);

        Assert.AreNotEqual(Guid.Empty, ids.Seed);
    }

    [TestMethod]
    public void ForLoad_IdSeedGiven_UsesItAndIgnoresTheBytes()
    {
        var ids = DeterministicIds.ForLoad(new LoadOptions { IdSeed = s_seed }, "abc"u8);

        Assert.AreEqual(s_seed, ids.Seed);
    }

    [TestMethod]
    public void ForLoad_NoIdSeed_DerivesTheSeedFromTheMainPartHash()
    {
        // SHA-256("abc") = ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad (FIPS 180-4 example).
        var ids = DeterministicIds.ForLoad(new LoadOptions(), "abc"u8);

        Assert.AreEqual(new Guid("ba7816bf-8f01-cfea-4141-40de5dae2223"), ids.Seed);
        Assert.AreEqual(ids.Seed, DeterministicIds.ForLoad(null, "abc"u8).Seed);
        Assert.AreNotEqual(ids.Seed, DeterministicIds.ForLoad(null, "abd"u8).Seed);
    }

    [TestMethod]
    public void ForLoad_SameBytesTwice_AllocateTheSameNewIdentifiers()
    {
        var first = DeterministicIds.ForLoad(null, "<p:presentation/>"u8);
        var second = DeterministicIds.ForLoad(null, "<p:presentation/>"u8);

        Assert.AreEqual(first.NewSectionId(), second.NewSectionId());
        Assert.AreEqual(first.NewCreationId(), second.NewCreationId());
    }

    // ---- Options ----

    [TestMethod]
    public void IdSeed_DefaultAndWith_AreNullThenCopied()
    {
        Assert.IsNull(new CreateOptions().IdSeed);
        Assert.IsNull(new LoadOptions().IdSeed);

        CreateOptions create = new CreateOptions() with { IdSeed = s_seed };
        LoadOptions load = new LoadOptions() with { IdSeed = s_seed };

        Assert.AreEqual(s_seed, create.IdSeed);
        Assert.AreEqual(s_seed, load.IdSeed);
        Assert.AreNotEqual(new CreateOptions(), create);
        Assert.AreNotEqual(new LoadOptions(), load);
        create.Validate();
        load.Validate();
    }
}
