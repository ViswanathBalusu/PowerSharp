// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Threading;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Output;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Platform;

/// <summary>
/// No threads within a page and sequential page scheduling (T25.11.01, FR-RAS-350, FR-PLT-012, FR-PLT-014): a page renders on the calling
/// thread, <see cref="PageScheduler"/> follows the shared <see cref="ParallelismPolicy"/> and delivers in page order, and an audit of the
/// compiled raster namespace finds no threading API outside the scheduler.
/// </summary>
/// <remarks>
/// The class does not run in parallel with other classes: it counts the work items of the process-wide thread pool and sets the
/// <c>PowerSharp.Threading.ForceSequential</c> switch, which every other scheduler in the process would see.
/// </remarks>
[TestClass]
[DoNotParallelize] // Resource: ThreadPool.CompletedWorkItemCount and the process-wide ForceSequential AppContext switch.
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-350")]
[Requirement("FR-PLT-012")]
[Requirement("FR-PLT-014")]
public sealed class ThreadingTests
{
    private const string RasterNamespace = "PowerSharp.Rendering.Raster";
    private const string SchedulerType = "PowerSharp.Rendering.Raster.Output.PageScheduler";
    private const string PolicyType = "PowerSharp.Primitives.Threading.ParallelismPolicy";

    private static readonly Path s_square = new PathBuilder()
        .MoveTo(new Vector2(0f, 0f))
        .LineTo(new Vector2(10f, 0f))
        .LineTo(new Vector2(10f, 10f))
        .LineTo(new Vector2(0f, 10f))
        .Close()
        .ToPath();

    private static readonly SolidPaint s_red = new(new ColorF(1f, 0f, 0f, 1f));

    private static readonly int[] s_pagesZeroToFive = [0, 1, 2, 3, 4, 5];

    private static readonly int[] s_pageZero = [0];

    private static readonly int[] s_pagesZeroAndOne = [0, 1];

    private static readonly int[] s_pagesZeroAndTwo = [0, 2];

    private static readonly int[] s_degrees = [1, 4];

    private static readonly int?[] s_requestedDegrees = [4, null];

    private static readonly bool[] s_bothTrue = [true, true];

    private static readonly string[] s_sequentialEvents =
        ["render 0", "deliver 0", "render 1", "deliver 1", "render 2", "deliver 2", "render 3", "deliver 3"];

    private static readonly Dictionary<short, OpCode> s_opCodes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(static f => f.FieldType == typeof(OpCode))
        .Select(static f => (OpCode)f.GetValue(null)!)
        .ToDictionary(static o => o.Value);

    // ------------------------------------------------------------------ a page renders on the calling thread

    private sealed class ThreadRecordingExecutor : CommandExecutor
    {
        internal List<int> ThreadIds { get; } = [];

        internal override void FillPath(RenderContext context, FillPathView command)
        {
            ThreadIds.Add(Environment.CurrentManagedThreadId);
        }

        internal override void PushClip(RenderContext context, PushClipView command)
        {
            ThreadIds.Add(Environment.CurrentManagedThreadId);
        }

        internal override void PopClip(RenderContext context)
        {
            ThreadIds.Add(Environment.CurrentManagedThreadId);
        }

        internal override void PushLayer(RenderContext context, PushLayerView command)
        {
            ThreadIds.Add(Environment.CurrentManagedThreadId);
        }

        internal override void PopLayer(RenderContext context)
        {
            ThreadIds.Add(Environment.CurrentManagedThreadId);
        }
    }

    // Clips, nested layers, a sub-list and fills: every kind of scope that the executor walks.
    private static DisplayList BusyPage()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId square = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);
        DisplayListBuilder sub = builder.BeginSubList();
        PathId subSquare = sub.AddPath(s_square);
        PaintId subPaint = sub.AddPaint(s_red);
        sub.PushClip(subSquare);
        sub.FillPath(subSquare, subPaint);
        sub.PopClip();
        SubListId subId = sub.EndSubList();

        builder.PushClip(square);
        builder.PushLayer(new LayerParams(0.5f));
        builder.PushLayer(new LayerParams(0.25f, isolated: true));
        builder.FillPath(square, paint);
        builder.DrawList(subId, Matrix3x2.CreateTranslation(3f, 4f));
        builder.PopLayer();
        builder.FillPath(square, paint);
        builder.PopLayer();
        builder.PopClip();
        builder.FillPath(square, paint);
        return builder.Build();
    }

    [TestMethod]
    public void RenderingAPage_RunsEntirelyOnTheCallingThread_AndQueuesNoThreadPoolWork()
    {
        var sink = new CollectingDiagnosticsSink();
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(sink), default);
        using var pool = new SurfacePool(budget);
        Surface target = pool.Rent(100, 100);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default);
        var executor = new ThreadRecordingExecutor();
        DisplayList page = BusyPage();

        // One warm-up render so that the first-use work of the runtime (type loading, tiering) is not counted.
        executor.RenderToSurface(page, context);
        executor.ThreadIds.Clear();
        int callingThread = Environment.CurrentManagedThreadId;

        AssertNoThreadPoolWork(
            () =>
            {
                for (int i = 0; i < 25; i++)
                {
                    executor.RenderToSurface(page, context);
                }
            },
            "No work item ran on the thread pool during the renders.");

        Assert.IsNotEmpty(executor.ThreadIds, "The handlers were called.");
        Assert.IsTrue(executor.ThreadIds.All(id => id == callingThread), "Every handler runs on the thread that called the render.");
        Assert.AreEqual(callingThread, Environment.CurrentManagedThreadId);
    }

    // The work item counter of the thread pool is process-wide, and the test host itself queues an item now and then (timeouts, result
    // reporting). Code that queues work does so on every run, so the check passes when one of a few identical runs leaves the counter alone.
    private static void AssertNoThreadPoolWork(Action work, string message)
    {
        const int Attempts = 5;
        for (int attempt = 0; attempt < Attempts; attempt++)
        {
            long before = ThreadPool.CompletedWorkItemCount;
            work();
            if (ThreadPool.CompletedWorkItemCount == before)
            {
                return;
            }
        }

        Assert.Fail(message + " The completed work item count moved in each of " + Attempts.ToString(CultureInfo.InvariantCulture) + " runs.");
    }

    // ------------------------------------------------------------------ PageScheduler: the policy decides

    private static SwitchRestore ForceSequential(bool value)
    {
        bool had = AppContext.TryGetSwitch(ParallelismPolicy.ForceSequentialSwitchName, out bool previous);
        AppContext.SetSwitch(ParallelismPolicy.ForceSequentialSwitchName, value);
        return new SwitchRestore(had, previous);
    }

    private sealed class SwitchRestore(bool had, bool previous) : IDisposable
    {
        public void Dispose()
        {
            // AppContext cannot remove a switch; a switch that was unset is set to false, which the policy reads as "not forced".
            AppContext.SetSwitch(ParallelismPolicy.ForceSequentialSwitchName, had && previous);
        }
    }

    private sealed record Observation(int Page, int RenderThread, int DeliverThread);

    [TestMethod]
    public void Run_WithForceSequential_SixPagesStayOnTheCallingThreadAndInOrder()
    {
        using IDisposable forced = ForceSequential(true);
        int caller = Environment.CurrentManagedThreadId;
        int[] renderThreads = new int[6];
        var delivered = new List<Observation>();

        // A requested degree of 4 and the default (null) must both be overridden by the switch.
        foreach (int? requested in s_requestedDegrees)
        {
            AssertNoThreadPoolWork(
                () =>
                {
                    delivered.Clear();
                    PageScheduler.Run(
                6,
                requested,
                page =>
                {
                    renderThreads[page] = Environment.CurrentManagedThreadId;
                    return page * 10;
                },
                (page, value) =>
                {
                    Assert.AreEqual(page * 10, value);
                    delivered.Add(new Observation(page, renderThreads[page], Environment.CurrentManagedThreadId));
                },
                null,
                CancellationToken.None);
                },
                "Nothing reached the thread pool.");

            CollectionAssert.AreEqual(s_pagesZeroToFive, delivered.Select(static o => o.Page).ToArray());
            Assert.IsTrue(delivered.All(o => o.RenderThread == caller && o.DeliverThread == caller), "Rendering and delivery stay on one thread.");
        }

        Assert.AreEqual(1, PageScheduler.EffectiveDegree(4, 6));
        Assert.AreEqual(1, PageScheduler.EffectiveDegree(null, 6));
    }

    [TestMethod]
    public void Run_WithMaxDegreeOfParallelismOne_RunsOnTheCallingThreadInOrder_AndRendersOnePageAtATime()
    {
        using IDisposable notForced = ForceSequential(false);
        int caller = Environment.CurrentManagedThreadId;
        var events = new List<string>();

        PageScheduler.Run(
            4,
            1,
            page =>
            {
                Assert.AreEqual(caller, Environment.CurrentManagedThreadId);
                events.Add("render " + page.ToString(CultureInfo.InvariantCulture));
                return page;
            },
            (page, value) =>
            {
                Assert.AreEqual(caller, Environment.CurrentManagedThreadId);
                events.Add("deliver " + value.ToString(CultureInfo.InvariantCulture));
            },
            null,
            CancellationToken.None);

        // Page by page: the writer sees page n before page n + 1 is rendered, so one page is in memory at a time.
        CollectionAssert.AreEqual(
            s_sequentialEvents,
            events);
        Assert.AreEqual(1, PageScheduler.EffectiveDegree(1, 4));
    }

    [TestMethod]
    public void EffectiveDegree_FollowsThePolicyAndIsCappedByThePageCount()
    {
        using IDisposable notForced = ForceSequential(false);
        int processors = Environment.ProcessorCount;

        Assert.AreEqual(Math.Min(processors, 3), PageScheduler.EffectiveDegree(null, 3));
        Assert.AreEqual(Math.Min(processors, 2), PageScheduler.EffectiveDegree(64, 2));
        Assert.AreEqual(1, PageScheduler.EffectiveDegree(64, 0), "No pages still gives a usable degree.");
        Assert.AreEqual(1, PageScheduler.EffectiveDegree(1, 100));
        Assert.Throws<ArgumentOutOfRangeException>(static () => PageScheduler.EffectiveDegree(0, 5));
    }

    [TestMethod]
    public void Run_WithParallelism_DeliversInPageOrderOnTheCallingThread_AndBoundsThePagesInMemory()
    {
        if (Environment.ProcessorCount < 2)
        {
            Assert.Inconclusive("The machine has one processor: the policy never allows parallel rendering.");
        }

        using IDisposable notForced = ForceSequential(false);
        const int Pages = 12;
        int degree = Math.Min(3, Environment.ProcessorCount);
        int caller = Environment.CurrentManagedThreadId;
        int inMemory = 0;
        int maxInMemory = 0;
        var order = new List<int>();
        var renderThreads = new HashSet<int>();

        PageScheduler.Run(
            Pages,
            degree,
            page =>
            {
                // The first page of a batch is the slowest, so the pages finish out of order.
                Thread.Sleep(((degree - (page % degree)) * 5) + 1);
                int now = Interlocked.Increment(ref inMemory);
                int seen;
                do
                {
                    seen = Volatile.Read(ref maxInMemory);
                }
                while (now > seen && Interlocked.CompareExchange(ref maxInMemory, now, seen) != seen);

                lock (renderThreads)
                {
                    _ = renderThreads.Add(Environment.CurrentManagedThreadId);
                }

                return page;
            },
            (page, value) =>
            {
                Assert.AreEqual(caller, Environment.CurrentManagedThreadId, "The writer is called on the calling thread.");
                Assert.AreEqual(page, value);
                order.Add(page);
                _ = Interlocked.Decrement(ref inMemory);
            },
            null,
            CancellationToken.None);

        CollectionAssert.AreEqual(Enumerable.Range(0, Pages).ToArray(), order, "Pages arrive in page order whatever order they finish in.");
        Assert.IsLessThanOrEqualTo(degree, maxInMemory, "No more than 'degree' rendered pages exist at a time.");
        Assert.AreEqual(0, inMemory);
    }

    [TestMethod]
    public void Run_WithParallelism_RendersTheBatchConcurrently()
    {
        if (Environment.ProcessorCount < 2)
        {
            Assert.Inconclusive("The machine has one processor: the policy never allows parallel rendering.");
        }

        using IDisposable notForced = ForceSequential(false);
        using var rendezvous = new Barrier(2);
        bool[] reachedTogether = new bool[2];

        // Both pages of the first batch wait for each other: they can only pass the barrier when they run at the same time.
        PageScheduler.Run(
            2,
            2,
            page =>
            {
                reachedTogether[page] = rendezvous.SignalAndWait(TimeSpan.FromSeconds(6));
                return page;
            },
            static (_, _) => { },
            null,
            CancellationToken.None);

        CollectionAssert.AreEqual(s_bothTrue, reachedTogether, "The two pages of a batch ran at the same time.");
    }

    // ------------------------------------------------------------------ failures, cancellation, release

    [TestMethod]
    public void Run_WhenPagesFail_ThrowsTheExceptionOfTheLowestPage_DeliversNothingOfThatBatch_AndDiscardsRenderedPages()
    {
        foreach (int degree in s_degrees)
        {
            using IDisposable notForced = ForceSequential(false);
            var delivered = new List<int>();
            var discarded = new List<int>();

            // Pages 0-3 are one batch at degree 4; pages 1 and 3 fail with different exceptions. Sequential rendering raises page 1's.
            InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => PageScheduler.Run(
                8,
                degree,
                page => page switch
                {
                    1 => throw new InvalidOperationException("page 1"),
                    3 => throw new ArgumentException("page 3"),
                    _ => page,
                },
                (page, _) => delivered.Add(page),
                page =>
                {
                    lock (discarded)
                    {
                        discarded.Add(page);
                    }
                },
                CancellationToken.None));

            Assert.AreEqual("page 1", thrown.Message);
            if (degree == 1)
            {
                CollectionAssert.AreEqual(s_pageZero, delivered, "Sequentially, page 0 was delivered before page 1 failed.");
                Assert.IsEmpty(discarded);
            }
            else
            {
                Assert.IsEmpty(delivered, "A batch with a failure delivers none of its pages: a partial TIFF is invalid.");
                CollectionAssert.IsSubsetOf(discarded, s_pagesZeroAndTwo, "Only rendered pages of the batch are discarded, each once.");
                Assert.AreEqual(discarded.Distinct().Count(), discarded.Count);
            }
        }
    }

    [TestMethod]
    public void Run_WhenTheWriterThrows_DiscardsTheRenderedPagesBehindIt()
    {
        if (Environment.ProcessorCount < 2)
        {
            Assert.Inconclusive("The machine has one processor: the policy never allows parallel rendering.");
        }

        using IDisposable notForced = ForceSequential(false);
        var delivered = new List<int>();
        var discarded = new List<int>();
        int degree = Math.Min(4, Environment.ProcessorCount);

        Assert.Throws<IOException>(() => PageScheduler.Run(
            4 * degree,
            degree,
            static page => page,
            (page, _) =>
            {
                delivered.Add(page);
                if (page == 1)
                {
                    throw new IOException("disk full");
                }
            },
            discarded.Add,
            CancellationToken.None));

        CollectionAssert.AreEqual(s_pagesZeroAndOne, delivered, "Delivery stops at the failing page.");

        // Page 1 belongs to the writer that threw; the pages of the same batch behind it were rendered and are released here.
        CollectionAssert.AreEqual(Enumerable.Range(2, degree - 2).ToArray(), discarded);
    }

    [TestMethod]
    public void Run_WhenCancelled_StopsBeforeTheNextPage_AndDiscardsRenderedPages()
    {
        using IDisposable notForced = ForceSequential(false);
        using var source = new CancellationTokenSource();
        var delivered = new List<int>();
        var discarded = new List<int>();
        int degree = Math.Min(3, Environment.ProcessorCount);

        Assert.Throws<OperationCanceledException>(() => PageScheduler.Run(
            9,
            degree,
            static page => page,
            (page, _) =>
            {
                delivered.Add(page);
                if (page == 0)
                {
                    source.Cancel();
                }
            },
            discarded.Add,
            source.Token));

        CollectionAssert.AreEqual(s_pageZero, delivered, "Nothing is delivered after the cancellation.");
        CollectionAssert.AreEqual(Enumerable.Range(1, degree - 1).ToArray(), discarded, "The rendered pages of the batch that were not delivered are released.");
    }

    [TestMethod]
    public void Run_WithACancelledToken_RendersNothing()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        int renders = 0;

        Assert.Throws<OperationCanceledException>(() => PageScheduler.Run(
            5,
            null,
            page =>
            {
                renders++;
                return page;
            },
            static (_, _) => { },
            null,
            source.Token));

        Assert.AreEqual(0, renders);
    }

    [TestMethod]
    public void Run_ChecksItsArguments_AndAcceptsNoPages()
    {
        int calls = 0;

        PageScheduler.Run(0, null, page => calls++, (_, _) => calls++, null, CancellationToken.None);

        Assert.AreEqual(0, calls);
        Assert.Throws<ArgumentOutOfRangeException>(static () => PageScheduler.Run(-1, null, static p => p, static (_, _) => { }, null, CancellationToken.None));
        Assert.Throws<ArgumentOutOfRangeException>(static () => PageScheduler.Run(3, 0, static p => p, static (_, _) => { }, null, CancellationToken.None));
        Assert.Throws<ArgumentNullException>(static () => PageScheduler.Run<int>(3, null, null!, static (_, _) => { }, null, CancellationToken.None));
        Assert.Throws<ArgumentNullException>(static () => PageScheduler.Run(3, null, static p => p, null!, null, CancellationToken.None));
    }

    // ------------------------------------------------------------------ the audit: no threading API outside PageScheduler

    [TestMethod]
    public void RasterNamespace_ReferencesNoThreadingMember_AndOnlyPageSchedulerReachesTheParallelismPolicy()
    {
        string path = typeof(ManagedRasterBackend).Assembly.Location;

        ScanResult result = Scan(path, static typeName => IsInNamespace(typeName, RasterNamespace), SchedulerType);

        Assert.IsGreaterThan(50, result.MethodsScanned, "The scan reads the methods of the raster namespace.");
        Assert.IsTrue(result.TypesScanned.Contains("PowerSharp.Rendering.Raster.Execution.CommandExecutor"));
        Assert.IsTrue(result.TypesScanned.Contains("PowerSharp.Rendering.Raster.Surfaces.LayerSurfaceAllocator"));
        Assert.IsTrue(result.TypesScanned.Contains(SchedulerType), "The scheduler is part of the scanned namespace.");
        Assert.IsEmpty(result.Findings, "Threading, timer or parallel-loop references in the raster backend (FR-RAS-350):" + Environment.NewLine + string.Join(Environment.NewLine, result.Findings));
    }

    [TestMethod]
    public void PageScheduler_StartsNoThreadsItself_AndGoesThroughTheParallelismPolicy()
    {
        string path = typeof(ManagedRasterBackend).Assembly.Location;

        // No exemption: the scheduler too must reach threads only through ParallelismPolicy.ForEach, which is the policy's own door.
        ScanResult scheduler = Scan(path, static typeName => typeName == SchedulerType || typeName.StartsWith(SchedulerType + "/", StringComparison.Ordinal), exemptType: null, allowPolicy: true);
        ScanResult withPolicy = Scan(path, static typeName => typeName == SchedulerType || typeName.StartsWith(SchedulerType + "/", StringComparison.Ordinal), exemptType: null);

        Assert.IsGreaterThan(0, scheduler.MethodsScanned);
        Assert.IsEmpty(scheduler.Findings, "PageScheduler uses no threading API of its own:" + Environment.NewLine + string.Join(Environment.NewLine, scheduler.Findings));
        Assert.IsTrue(
            withPolicy.Findings.Any(static f => f.Contains(PolicyType + "::ForEach", StringComparison.Ordinal)),
            "PageScheduler runs its pages through ParallelismPolicy.ForEach.");
        Assert.IsTrue(
            withPolicy.Findings.Any(static f => f.Contains(PolicyType + "::EffectiveDegree", StringComparison.Ordinal)),
            "PageScheduler takes its degree from ParallelismPolicy.EffectiveDegree.");
    }

    [TestMethod]
    public void Scanner_FindsEveryKindOfThreadingReference_AndOnlyThose()
    {
        string path = typeof(ThreadingTests).Assembly.Location;
        string fixtures = typeof(Fixtures).FullName!.Replace('+', '/');

        ScanResult result = Scan(path, typeName => typeName == fixtures || typeName.StartsWith(fixtures + "/", StringComparison.Ordinal), exemptType: null);

        foreach (string offender in new[]
        {
            "Fixtures::RunsATask -> System.Threading.Tasks.Task::Run",
            "Fixtures::StartsATask -> System.Threading.Tasks.TaskFactory",
            "Fixtures::UsesTheTaskFactory -> System.Threading.Tasks.Task::get_Factory",
            "Fixtures::DelaysATask -> System.Threading.Tasks.Task::Delay",
            "Fixtures::ContinuesATask -> System.Threading.Tasks.Task::ContinueWith",
            "Fixtures::RunsAParallelLoop -> System.Threading.Tasks.Parallel::For",
            "Fixtures::QueuesAWorkItem -> System.Threading.ThreadPool::QueueUserWorkItem",
            "Fixtures::CreatesAThread -> System.Threading.Thread::.ctor",
            "Fixtures::CreatesATimer -> System.Threading.Timer::.ctor",
            "Fixtures::CreatesAPeriodicTimer -> System.Threading.PeriodicTimer::.ctor",
            "Fixtures::CancelsAfterADelay -> System.Threading.CancellationTokenSource::CancelAfter",
            "Fixtures::CreatesATimeoutSource -> System.Threading.CancellationTokenSource::.ctor",
            "Fixtures::UsesAParallelQuery -> System.Linq.ParallelEnumerable::AsParallel",
            "Fixtures::CallsThePolicy -> " + PolicyType + "::ForEach",
            "Fixtures::ReadsTheThreadTypeToken -> System.Threading.Thread",
            "Fixtures::HidesTheThreadInAGenericArgument -> System.Collections.Generic.List`1<System.Threading.Thread>::.ctor",
            "<HidesTheTaskRunInALambda>",
            "<AwaitsInAnAsyncMethod>",
        })
        {
            Assert.IsTrue(result.Findings.Any(f => f.Contains(offender, StringComparison.Ordinal)), $"The scan misses: {offender}");
        }

        // These use synchronization, cancellation tokens, ArrayPool and the thread ID, which do not create threads.
        Assert.IsFalse(result.Findings.Any(static f => f.Contains("::AllowedCalls", StringComparison.Ordinal)), "Allowed calls were reported.");
        Assert.IsTrue(result.TypesScanned.Contains(fixtures));
    }

    // ------------------------------------------------------------------ the scanner

    private sealed record ScanResult(int MethodsScanned, HashSet<string> TypesScanned, List<string> Findings);

    private static bool IsInNamespace(string typeName, string root)
    {
        return typeName.StartsWith(root + ".", StringComparison.Ordinal);
    }

    // Reads every method body of the types that the filter accepts and reports the references that can start or schedule work on another
    // thread. A finding reads "Type::Method -> Owner::member". A type named by exemptType, and its nested compiler types, may use them.
    private static ScanResult Scan(string assemblyPath, Func<string, bool> typeFilter, string? exemptType, bool allowPolicy = false)
    {
        using FileStream stream = File.OpenRead(assemblyPath);
        using var pe = new PEReader(stream);
        MetadataReader reader = pe.GetMetadataReader();
        var names = new NameProvider(reader);
        var findings = new List<string>();
        var types = new HashSet<string>(StringComparer.Ordinal);
        int methods = 0;

        foreach (TypeDefinitionHandle typeHandle in reader.TypeDefinitions)
        {
            string typeName = names.TypeName(typeHandle);
            if (!typeFilter(typeName))
            {
                continue;
            }

            _ = types.Add(typeName);
            bool exempt = exemptType is not null && (typeName == exemptType || typeName.StartsWith(exemptType + "/", StringComparison.Ordinal));
            foreach (MethodDefinitionHandle methodHandle in reader.GetTypeDefinition(typeHandle).GetMethods())
            {
                MethodDefinition method = reader.GetMethodDefinition(methodHandle);
                if (method.RelativeVirtualAddress == 0)
                {
                    continue;
                }

                methods++;
                if (exempt)
                {
                    continue;
                }

                string methodName = reader.GetString(method.Name);
                byte[] il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!;
                foreach (EntityHandle operand in OperandsOf(il))
                {
                    string? hit = Forbidden(reader, names, operand, allowPolicy);
                    if (hit is not null)
                    {
                        findings.Add(typeName + "::" + methodName + " -> " + hit);
                    }
                }
            }
        }

        return new ScanResult(methods, types, findings);
    }

    // The metadata tokens that the instructions of a method body carry: calls, object creations, field accesses and type tokens.
    private static IEnumerable<EntityHandle> OperandsOf(byte[] il)
    {
        int i = 0;
        while (i < il.Length)
        {
            short code = il[i++];
            if (code == 0xFE)
            {
                code = unchecked((short)(0xFE00 | il[i++]));
            }

            OpCode op = s_opCodes[code];
            switch (op.OperandType)
            {
                case OperandType.InlineNone:
                    break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar:
                    i += 1;
                    break;
                case OperandType.InlineVar:
                    i += 2;
                    break;
                case OperandType.InlineI8:
                case OperandType.InlineR:
                    i += 8;
                    break;
                case OperandType.InlineSwitch:
                    {
                        int count = BitConverter.ToInt32(il, i);
                        i += 4 + (4 * count);
                        break;
                    }

                case OperandType.InlineField:
                case OperandType.InlineMethod:
                case OperandType.InlineTok:
                case OperandType.InlineType:
                    yield return MetadataTokens.EntityHandle(BitConverter.ToInt32(il, i));
                    i += 4;
                    break;
                default:
                    // InlineBrTarget, InlineI, InlineSig, InlineString and ShortInlineR are four bytes and name no member.
                    i += 4;
                    break;
            }
        }
    }

    // Describes a forbidden reference, or returns null.
    private static string? Forbidden(MetadataReader reader, NameProvider names, EntityHandle handle, bool allowPolicy)
    {
        switch (handle.Kind)
        {
            case HandleKind.MemberReference:
                {
                    MemberReference member = reader.GetMemberReference((MemberReferenceHandle)handle);
                    string owner = member.Parent.Kind switch
                    {
                        HandleKind.TypeReference => names.TypeName((TypeReferenceHandle)member.Parent),
                        HandleKind.TypeSpecification => names.TypeName((TypeSpecificationHandle)member.Parent),
                        _ => string.Empty,
                    };
                    string memberName = reader.GetString(member.Name);
                    int parameters = member.GetKind() == MemberReferenceKind.Method ? member.DecodeMethodSignature(names, null).ParameterTypes.Length : 0;
                    if (IsForbiddenMember(owner, memberName, parameters, allowPolicy))
                    {
                        return owner + "::" + memberName;
                    }

                    return ContainsForbiddenType(owner, allowPolicy) ? owner + "::" + memberName : null;
                }

            case HandleKind.MethodSpecification:
                {
                    MethodSpecification spec = reader.GetMethodSpecification((MethodSpecificationHandle)handle);
                    string? inner = Forbidden(reader, names, spec.Method, allowPolicy);
                    if (inner is not null)
                    {
                        return inner;
                    }

                    foreach (string argument in spec.DecodeSignature(names, null))
                    {
                        if (ContainsForbiddenType(argument, allowPolicy))
                        {
                            return argument;
                        }
                    }

                    return null;
                }

            case HandleKind.TypeReference:
                {
                    string name = names.TypeName((TypeReferenceHandle)handle);
                    return IsForbiddenType(name, allowPolicy) ? name : null;
                }

            case HandleKind.TypeSpecification:
                {
                    string name = names.TypeName((TypeSpecificationHandle)handle);
                    return ContainsForbiddenType(name, allowPolicy) ? name : null;
                }

            default:
                // A method or field of this assembly (MethodDefinition, FieldDefinition) is not a reference to another assembly.
                return null;
        }
    }

    // Types that exist to run work on other threads or on a clock. ParallelismPolicy is the library's own door to them and is allowed
    // only where the caller says so.
    private static bool IsForbiddenType(string fullName, bool allowPolicy)
    {
        string name = WithoutArity(fullName);
        if (name.StartsWith("System.Timers.", StringComparison.Ordinal) || name.StartsWith("System.Threading.Tasks.Dataflow.", StringComparison.Ordinal))
        {
            return true;
        }

        if (name == PolicyType)
        {
            return !allowPolicy;
        }

        return name is "System.Threading.Thread"
            or "System.Threading.ThreadPool"
            or "System.Threading.Timer"
            or "System.Threading.PeriodicTimer"
            or "System.Threading.ThreadPoolBoundHandle"
            or "System.Threading.Tasks.Parallel"
            or "System.Threading.Tasks.TaskFactory"
            or "System.Threading.Tasks.TaskScheduler"
            or "System.Linq.ParallelEnumerable"
            or "System.Linq.ParallelQuery";
    }

    // Members of types that are otherwise fine: Task.Run and the other ways to start a task, a cancellation token source that starts a
    // timer, and the timers of TimeProvider.
    private static bool IsForbiddenMember(string owner, string member, int parameters, bool allowPolicy)
    {
        string name = WithoutArity(owner);
        if (name == "System.Threading.Tasks.Task" || name == "System.Threading.Tasks.ValueTask")
        {
            return member is "Run" or "Start" or "RunSynchronously" or "Delay" or "ContinueWith" or "WaitAsync" or "get_Factory" or "UnsafeStart";
        }

        if (name == "System.Threading.CancellationTokenSource")
        {
            // The parameterless constructor starts no timer; the constructors with a delay and CancelAfter do.
            return member == "CancelAfter" || (member == ".ctor" && parameters > 0);
        }

        if (name == "System.TimeProvider")
        {
            return member is "CreateTimer" or "Delay";
        }

        return ContainsForbiddenType(owner, allowPolicy);
    }

    private static string WithoutArity(string typeName)
    {
        int generic = typeName.IndexOf('<', StringComparison.Ordinal);
        string head = generic < 0 ? typeName : typeName[..generic];
        int tick = head.IndexOf('`', StringComparison.Ordinal);
        return tick < 0 ? head : head[..tick];
    }

    // A type name from a signature may hold generic arguments ("List<System.Threading.Thread>") and array or pointer marks.
    private static bool ContainsForbiddenType(string signatureName, bool allowPolicy)
    {
        foreach (string token in signatureName.Split(['<', '>', ',', '[', ']', '*', '&', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            if (IsForbiddenType(token, allowPolicy))
            {
                return true;
            }
        }

        return false;
    }

    // Names the types of a metadata file: "Namespace.Outer/Nested", with the arguments of a generic instance in angle brackets.
    private sealed class NameProvider(MetadataReader reader) : ISignatureTypeProvider<string, object?>
    {
        internal string TypeName(TypeDefinitionHandle handle)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            TypeDefinitionHandle outer = type.GetDeclaringType();
            string name = reader.GetString(type.Name);
            if (!outer.IsNil)
            {
                return TypeName(outer) + "/" + name;
            }

            string ns = reader.GetString(type.Namespace);
            return ns.Length == 0 ? name : ns + "." + name;
        }

        internal string TypeName(TypeReferenceHandle handle)
        {
            TypeReference type = reader.GetTypeReference(handle);
            string name = reader.GetString(type.Name);
            if (type.ResolutionScope.Kind == HandleKind.TypeReference)
            {
                return TypeName((TypeReferenceHandle)type.ResolutionScope) + "/" + name;
            }

            string ns = reader.GetString(type.Namespace);
            return ns.Length == 0 ? name : ns + "." + name;
        }

        internal string TypeName(TypeSpecificationHandle handle)
        {
            return reader.GetTypeSpecification(handle).DecodeSignature(this, null);
        }

        public string GetPrimitiveType(PrimitiveTypeCode typeCode)
        {
            return typeCode == PrimitiveTypeCode.String ? "System.String" : typeCode.ToString();
        }

        public string GetTypeFromDefinition(MetadataReader metadata, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            return TypeName(handle);
        }

        public string GetTypeFromReference(MetadataReader metadata, TypeReferenceHandle handle, byte rawTypeKind)
        {
            return TypeName(handle);
        }

        public string GetTypeFromSpecification(MetadataReader metadata, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
        {
            return TypeName(handle);
        }

        public string GetSZArrayType(string elementType)
        {
            return elementType + "[]";
        }

        public string GetArrayType(string elementType, ArrayShape shape)
        {
            return elementType + "[]";
        }

        public string GetByReferenceType(string elementType)
        {
            return elementType + "&";
        }

        public string GetPointerType(string elementType)
        {
            return elementType + "*";
        }

        public string GetPinnedType(string elementType)
        {
            return elementType;
        }

        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired)
        {
            return unmodifiedType;
        }

        public string GetFunctionPointerType(MethodSignature<string> signature)
        {
            return "fnptr";
        }

        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments)
        {
            return genericType + "<" + string.Join(",", typeArguments) + ">";
        }

        public string GetGenericMethodParameter(object? genericContext, int index)
        {
            return "!!" + index.ToString(CultureInfo.InvariantCulture);
        }

        public string GetGenericTypeParameter(object? genericContext, int index)
        {
            return "!" + index.ToString(CultureInfo.InvariantCulture);
        }
    }

    // ------------------------------------------------------------------ fixtures: what the audit must find, and what it must leave alone

    // Never called. Each method does one thing that the audit forbids, or, in AllowedCalls, things that look similar and are allowed.
    internal static class Fixtures
    {
        internal static Task RunsATask()
        {
            return Task.Run(static () => { });
        }

        internal static Task StartsATask()
        {
            var factory = new TaskFactory();
            return factory.StartNew(static () => { });
        }

        internal static Task UsesTheTaskFactory()
        {
            return Task.Factory.StartNew(static () => { });
        }

        internal static Task DelaysATask()
        {
            return Task.Delay(1);
        }

        internal static Task ContinuesATask(Task task)
        {
            return task.ContinueWith(static _ => { }, TaskScheduler.Default);
        }

        internal static void RunsAParallelLoop()
        {
            _ = Parallel.For(0, 4, static _ => { });
        }

        internal static bool QueuesAWorkItem()
        {
            return ThreadPool.QueueUserWorkItem(static _ => { });
        }

        internal static Thread CreatesAThread()
        {
            return new Thread(static () => { });
        }

        internal static object CreatesATimer()
        {
            return new Timer(static _ => { });
        }

        internal static object CreatesAPeriodicTimer()
        {
            return new PeriodicTimer(TimeSpan.FromSeconds(1));
        }

        internal static void CancelsAfterADelay(CancellationTokenSource source)
        {
            source.CancelAfter(10);
        }

        internal static CancellationTokenSource CreatesATimeoutSource()
        {
            return new CancellationTokenSource(TimeSpan.FromSeconds(1));
        }

        internal static int UsesAParallelQuery(int[] values)
        {
            return values.AsParallel().Select(static v => v + 1).Sum();
        }

        internal static void CallsThePolicy(IReadOnlyList<int> items)
        {
            ParallelismPolicy.ForEach(items, 2, static (_, _) => { }, CancellationToken.None);
        }

        internal static Type ReadsTheThreadTypeToken()
        {
            return typeof(Thread);
        }

        internal static object HidesTheThreadInAGenericArgument()
        {
            return new List<Thread>();
        }

        internal static Func<Task> HidesTheTaskRunInALambda()
        {
            return static () => Task.Run(static () => { });
        }

        internal static async ValueTask AwaitsInAnAsyncMethod()
        {
            await Task.Delay(1).ConfigureAwait(false);
        }

        // Synchronization, tokens, the thread ID and pooled arrays create no threads.
        internal static long AllowedCalls(CancellationToken token)
        {
            object gate = new();
            long total = 0;
            lock (gate)
            {
                total += Environment.CurrentManagedThreadId;
            }

            total += Interlocked.Increment(ref total);
            total += Volatile.Read(ref total);
            token.ThrowIfCancellationRequested();
            using var source = new CancellationTokenSource();
            total += source.IsCancellationRequested ? 1 : 0;
            byte[] rented = System.Buffers.ArrayPool<byte>.Shared.Rent(16);
            System.Buffers.ArrayPool<byte>.Shared.Return(rented);
            return total + rented.Length;
        }
    }
}
