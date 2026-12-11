using System.Globalization;
using System.Runtime.CompilerServices;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Model;

/// <summary>
/// Tests of the effective-value cache (T01.06.02, FR-ARC-031, FR-ARC-070, spec 01 sections 6.3 and 8): entries keyed by
/// (node, property group), stamped with the presentation version, recomputed when stale, published lock-free, shared by
/// concurrent readers, and dropped for detached and collected nodes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ARC-031")]
public sealed class EffectiveCacheTests
{
    private const int Threads = 8;

    /// <summary>A record of several effective values computed at once, like <c>EffectiveRunProperties</c>.</summary>
    private sealed record TextLook(EffectiveValue<int> Size, EffectiveValue<string> Font);

    // ---- Fixtures ----

    /// <summary>A size chain whose declared level counts its lookups, so tests can see when the chain is computed.</summary>
    private static ResolutionChain<StyledTestNode, int> CountingSizeChain(StrongBox<int> calls)
    {
        return new ResolutionChain<StyledTestNode, int>(
            "size",
            StyledTestChains.DefaultSize,
            new ResolutionStep<StyledTestNode, int>(SourceLevel.Declared, node =>
            {
                Interlocked.Increment(ref calls.Value);
                return node.Size is int size ? LevelResult<int>.Declared(size, node) : LevelResult<int>.Inherit(node);
            }),
            ResolutionStep<StyledTestNode, int>.FromLevel(StyledTestChains.Levels[1], ResolutionChain.Nullable(static (StyledTestNode node) => node.Size)),
            ResolutionStep<StyledTestNode, int>.FromLevel(StyledTestChains.Levels[2], ResolutionChain.Nullable(static (StyledTestNode node) => node.Size)),
            ResolutionStep<StyledTestNode, int>.FromLevel(StyledTestChains.Levels[3], ResolutionChain.Nullable(static (StyledTestNode node) => node.Size)));
    }

    /// <summary>A group computed from two chains, read through the cache, that counts its computations.</summary>
    private static EffectiveGroup<StyledTestNode, TextLook> CountingLookGroup(StrongBox<int> calls)
    {
        return new EffectiveGroup<StyledTestNode, TextLook>("look", node =>
        {
            Interlocked.Increment(ref calls.Value);
            return new TextLook(StyledTestChains.Size.ResolveCached(node), StyledTestChains.Font.ResolveCached(node));
        });
    }

    // ---- Reuse and invalidation ----

    [TestMethod]
    public void ResolveCached_UnmodifiedPresentation_ComputesOnce()
    {
        var deck = new StyledTestDeck();
        deck.Master.Size = 22;
        var calls = new StrongBox<int>();
        ResolutionChain<StyledTestNode, int> chain = CountingSizeChain(calls);

        EffectiveValue<int> first = chain.ResolveCached(deck.Shape);
        EffectiveValue<int> second = chain.ResolveCached(deck.Shape);

        Assert.AreEqual(1, calls.Value);
        Assert.AreEqual(first, second);
        Assert.AreEqual(new EffectiveValue<int>(22, SourceLevel.Master, deck.Master), second);
        Assert.AreEqual(1, EffectiveCache.CountCurrent(deck.Shape));
    }

    [TestMethod]
    [DataRow(SourceLevel.Declared)]
    [DataRow(SourceLevel.Layout)]
    [DataRow(SourceLevel.Master)]
    [DataRow(SourceLevel.Theme)]
    public void ResolveCached_ChangeAtAnyLevel_Recomputes(SourceLevel level)
    {
        var deck = new StyledTestDeck();
        EffectiveValue<int> before = StyledTestChains.Size.ResolveCached(deck.Shape);

        deck.LevelNode(level).Size = 50;
        EffectiveValue<int> after = StyledTestChains.Size.ResolveCached(deck.Shape);

        Assert.AreEqual(SourceLevel.BuiltInDefault, before.Source);
        Assert.AreEqual(new EffectiveValue<int>(50, level, deck.LevelNode(level)), after);
        Assert.AreEqual(StyledTestChains.Size.Resolve(deck.Shape), after);
    }

    [TestMethod]
    public void ResolveCached_LinkToALevelChanges_Recomputes()
    {
        var deck = new StyledTestDeck();
        deck.Layout.Size = 30;
        EffectiveValue<int> before = StyledTestChains.Size.ResolveCached(deck.Shape);

        deck.Shape.Layout = null;
        EffectiveValue<int> after = StyledTestChains.Size.ResolveCached(deck.Shape);

        Assert.AreEqual(SourceLevel.Layout, before.Source);
        Assert.AreEqual(SourceLevel.BuiltInDefault, after.Source);
    }

    [TestMethod]
    public void ResolveCached_UnrelatedMutation_RecomputesTheSameValue()
    {
        var deck = new StyledTestDeck();
        var calls = new StrongBox<int>();
        ResolutionChain<StyledTestNode, int> chain = CountingSizeChain(calls);
        EffectiveValue<int> before = chain.ResolveCached(deck.Shape);

        deck.Nodes.Add(new StyledTestNode("unrelated"));
        EffectiveValue<int> after = chain.ResolveCached(deck.Shape);
        chain.ResolveCached(deck.Shape);

        Assert.AreEqual(2, calls.Value);
        Assert.AreEqual(before, after);
    }

    [TestMethod]
    public void Get_SeveralGroupsOfOneNode_AreCachedSideBySideAndStaleOnesAreDropped()
    {
        var deck = new StyledTestDeck();
        deck.Theme.Font = "Aptos";
        deck.Layout.Size = 30;

        StyledTestChains.Size.ResolveCached(deck.Shape);
        StyledTestChains.Font.ResolveCached(deck.Shape);
        StyledTestChains.Effect.ResolveCached(deck.Shape);
        int allThree = EffectiveCache.CountCurrent(deck.Shape);
        deck.Layout.Size = 31;
        int afterMutation = EffectiveCache.CountCurrent(deck.Shape);
        EffectiveValue<int> size = StyledTestChains.Size.ResolveCached(deck.Shape);

        Assert.AreEqual(3, allThree);
        Assert.AreEqual(0, afterMutation);
        Assert.AreEqual(1, EffectiveCache.CountCurrent(deck.Shape), "The first entry of a new version replaces the stale snapshot.");
        Assert.AreEqual(31, size.Value);
        Assert.AreEqual(new EffectiveValue<string>("Aptos", SourceLevel.Theme, deck.Theme), StyledTestChains.Font.ResolveCached(deck.Shape));
    }

    [TestMethod]
    public void Get_SameChainOnSeveralNodes_KeysByNode()
    {
        var deck = new StyledTestDeck();
        StyledTestNode other = deck.AddShape("other");
        deck.Shape.Size = 12;
        other.Size = 14;

        EffectiveValue<int> shape = StyledTestChains.Size.ResolveCached(deck.Shape);
        EffectiveValue<int> second = StyledTestChains.Size.ResolveCached(other);

        Assert.AreEqual(new EffectiveValue<int>(12, SourceLevel.Declared, deck.Shape), shape);
        Assert.AreEqual(new EffectiveValue<int>(14, SourceLevel.Declared, other), second);
        Assert.AreEqual(shape, StyledTestChains.Size.ResolveCached(deck.Shape));
    }

    [TestMethod]
    public void Get_GroupComputedFromOtherGroupsOfTheSameNode_CachesAll()
    {
        var deck = new StyledTestDeck();
        deck.Master.Size = 24;
        deck.Theme.Font = "Aptos";
        var calls = new StrongBox<int>();
        EffectiveGroup<StyledTestNode, TextLook> look = CountingLookGroup(calls);

        TextLook first = look.Get(deck.Shape);
        TextLook second = look.Get(deck.Shape);

        Assert.AreEqual(1, calls.Value);
        Assert.AreSame(first, second);
        Assert.AreEqual(3, EffectiveCache.CountCurrent(deck.Shape), "The group and the two chains it read.");
        Assert.AreEqual(new EffectiveValue<int>(24, SourceLevel.Master, deck.Master), first.Size);
        Assert.AreEqual(new EffectiveValue<string>("Aptos", SourceLevel.Theme, deck.Theme), first.Font);
    }

    // ---- Detached, moved and collected nodes ----

    [TestMethod]
    public void Get_DetachedNode_ComputesEveryTimeAndCachesNothing()
    {
        var calls = new StrongBox<int>();
        ResolutionChain<StyledTestNode, int> chain = CountingSizeChain(calls);
        var detached = new StyledTestNode("detached") { Size = 16 };

        chain.ResolveCached(detached);
        detached.Size = 17;
        EffectiveValue<int> after = chain.ResolveCached(detached);

        Assert.AreEqual(2, calls.Value);
        Assert.AreEqual(17, after.Value);
        Assert.IsFalse(EffectiveCache.IsTracked(detached));
    }

    [TestMethod]
    public void Get_NodeDetachedAfterCaching_DropsItsEntries()
    {
        var deck = new StyledTestDeck();
        deck.Shape.Size = 20;
        var calls = new StrongBox<int>();
        ResolutionChain<StyledTestNode, int> chain = CountingSizeChain(calls);
        chain.ResolveCached(deck.Shape);
        bool trackedWhileAttached = EffectiveCache.IsTracked(deck.Shape);

        deck.Nodes.Remove(deck.Shape);
        deck.Shape.Size = 21;
        EffectiveValue<int> detached = chain.ResolveCached(deck.Shape);

        Assert.IsTrue(trackedWhileAttached);
        Assert.IsFalse(EffectiveCache.IsTracked(deck.Shape));
        Assert.AreEqual(2, calls.Value);
        Assert.AreEqual(21, detached.Value);
    }

    [TestMethod]
    public void Get_NodeMovedToPresentationAtSameVersion_Recomputes()
    {
        var first = new Presentation();
        var firstNodes = new StyledTestNodeCollection(first);
        StyledTestNode shape = firstNodes.Add(new StyledTestNode("shape"));
        shape.Size = 10;
        EffectiveValue<int> before = StyledTestChains.Size.ResolveCached(shape);
        long cachedVersion = first.Version;

        firstNodes.Remove(shape);
        var second = new Presentation();
        var secondNodes = new StyledTestNodeCollection(second);
        secondNodes.Add(shape);
        shape.Size = 20;
        EffectiveValue<int> after = StyledTestChains.Size.ResolveCached(shape);

        Assert.AreEqual(cachedVersion, second.Version, "The fixture must give both presentations the same version.");
        Assert.AreEqual(10, before.Value);
        Assert.AreEqual(20, after.Value);
    }

    [TestMethod]
    public void Get_CachedNodeNoLongerReferenced_IsCollected()
    {
        var deck = new StyledTestDeck();
        WeakReference node = CacheAndRemoveShape(deck);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.IsFalse(node.IsAlive, "The cache must not keep a node alive.");
        GC.KeepAlive(deck);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CacheAndRemoveShape(StyledTestDeck deck)
    {
        StyledTestNode shape = deck.AddShape("transient");
        shape.Size = 9;

        // The cached value refers back to its node (SourceNode); the weak table must not turn that into a root.
        StyledTestChains.Size.ResolveCached(shape);
        deck.Nodes.Remove(shape);
        return new WeakReference(shape);
    }

    // ---- Concurrency (FR-ARC-070) ----

    [TestMethod]
    [Requirement("FR-ARC-070")]
    public void Get_EightReadersOfUnmodifiedPresentation_AgreeAndShareOneSnapshot()
    {
        const int NodeCount = 64;
        const int Rounds = 200;
        var deck = new StyledTestDeck();
        deck.Master.Size = 26;
        deck.Theme.Font = "Aptos";
        var shapes = new StyledTestNode[NodeCount];
        for (int n = 0; n < NodeCount; n++)
        {
            shapes[n] = deck.AddShape("shape " + n.ToString(CultureInfo.InvariantCulture));
            if (n % 3 == 0)
            {
                shapes[n].Size = n;
            }

            if (n % 5 == 0)
            {
                shapes[n].Font = "Georgia";
            }
        }

        var lookCalls = new StrongBox<int>();
        EffectiveGroup<StyledTestNode, TextLook> look = CountingLookGroup(lookCalls);
        long version = deck.Presentation.Version;
        var seen = new TextLook[Threads][];
        using var start = new Barrier(Threads);

        RunOnThreads(thread =>
        {
            var mine = new TextLook[NodeCount];
            start.SignalAndWait();
            for (int round = 0; round < Rounds; round++)
            {
                for (int n = 0; n < NodeCount; n++)
                {
                    // Each thread walks the nodes in its own order, so first computations race.
                    int index = (n + (thread * 7)) % NodeCount;
                    TextLook value = look.Get(shapes[index]);
                    if (round == 0)
                    {
                        mine[index] = value;
                    }
                    else if (!ReferenceEquals(mine[index], value))
                    {
                        throw new InvalidOperationException("A reader saw two snapshots of one version.");
                    }
                }
            }

            seen[thread] = mine;
        });

        int coldCalls = lookCalls.Value;
        RunOnThreads(_ =>
        {
            for (int n = 0; n < NodeCount; n++)
            {
                look.Get(shapes[n]);
            }
        });

        Assert.AreEqual(version, deck.Presentation.Version, "Reads must not change the version.");
        Assert.AreEqual(coldCalls, lookCalls.Value, "Steady state must not compute again.");
        Assert.IsTrue(coldCalls >= NodeCount && coldCalls <= NodeCount * Threads, coldCalls.ToString(CultureInfo.InvariantCulture));
        for (int n = 0; n < NodeCount; n++)
        {
            var expected = new TextLook(StyledTestChains.Size.Resolve(shapes[n]), StyledTestChains.Font.Resolve(shapes[n]));
            Assert.AreEqual(expected, seen[0][n]);
            for (int thread = 1; thread < Threads; thread++)
            {
                Assert.AreSame(seen[0][n], seen[thread][n], "Every reader of one version returns the published snapshot.");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-ARC-070")]
    public void Get_EightReadersAfterAMutation_AllSeeTheNewValue()
    {
        var deck = new StyledTestDeck();
        deck.Layout.Size = 30;
        var calls = new StrongBox<int>();
        ResolutionChain<StyledTestNode, int> chain = CountingSizeChain(calls);
        var before = new EffectiveValue<int>[Threads];
        var after = new EffectiveValue<int>[Threads];

        RunOnThreads(thread => before[thread] = chain.ResolveCached(deck.Shape));
        deck.Shape.Size = 12;
        using var start = new Barrier(Threads);
        RunOnThreads(thread =>
        {
            start.SignalAndWait();
            for (int i = 0; i < 1000; i++)
            {
                after[thread] = chain.ResolveCached(deck.Shape);
            }
        });
        int warmCalls = calls.Value;
        chain.ResolveCached(deck.Shape);

        Assert.IsTrue(before.All(value => value == new EffectiveValue<int>(30, SourceLevel.Layout, deck.Layout)));
        Assert.IsTrue(after.All(value => value == new EffectiveValue<int>(12, SourceLevel.Declared, deck.Shape)));
        Assert.AreEqual(warmCalls, calls.Value, "Steady state must not compute again.");
    }

    /// <summary>Runs <paramref name="body"/> on <see cref="Threads"/> dedicated threads at once and rethrows the first failure.</summary>
    private static void RunOnThreads(Action<int> body)
    {
        var failures = new Exception?[Threads];
        var threads = new Thread[Threads];
        for (int t = 0; t < Threads; t++)
        {
            int index = t;
            threads[t] = new Thread(() =>
            {
                try
                {
                    body(index);
                }
                catch (Exception exception)
                {
                    failures[index] = exception;
                }
            });
            threads[t].Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        foreach (Exception? failure in failures)
        {
            if (failure is not null)
            {
                throw new AssertFailedException("A reader thread failed: " + failure.Message, failure);
            }
        }
    }

    // ---- Argument validation ----

    [TestMethod]
    public void Group_InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new EffectiveGroup<StyledTestNode, int>(string.Empty, static _ => 0));
        Assert.ThrowsExactly<ArgumentNullException>(() => new EffectiveGroup<StyledTestNode, int>("size", null!));
        var group = new EffectiveGroup<StyledTestNode, int>("size", static _ => 0);
        Assert.ThrowsExactly<ArgumentNullException>(() => group.Get(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => EffectiveCache.Get<StyledTestNode, int>(new StyledTestNode("n"), null!));
    }
}
