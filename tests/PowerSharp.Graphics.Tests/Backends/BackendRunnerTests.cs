// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Backends;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-070")]
[Requirement("FR-DLS-072")]
public sealed class BackendRunnerTests
{
    private static DisplayList Page(int index)
    {
        return new DisplayListBuilder(new SizeF(960f, 540f), new PageInfo(PageKind.Slide, index, "Slide " + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))).Build();
    }

    private static void AssertCalls(List<string> actual, params ReadOnlySpan<string> expected)
    {
        CollectionAssert.AreEqual(expected.ToArray(), actual);
    }

    private static void Run(IDisplayListBackend backend, IEnumerable<DisplayList> pages)
    {
        BackendRunner.Render(backend, pages, null, default);
    }

    private static DisplayList[] Pages(int count)
    {
        return [.. Enumerable.Range(0, count).Select(Page)];
    }

    [TestMethod]
    public void Render_CallsBeginPagesInOrderAndEnd()
    {
        var backend = new ScriptedBackend();
        DisplayList[] pages = Pages(3);

        Run(backend, pages);

        AssertCalls(backend.Calls, "Begin", "Page 0", "Page 1", "Page 2", "End");
        Assert.AreSame(pages[0], backend.Pages[0]);
        Assert.AreSame(pages[1], backend.Pages[1]);
        Assert.AreSame(pages[2], backend.Pages[2]);
    }

    [TestMethod]
    public void Render_AnEmptyDocumentIsBegunAndEnded()
    {
        var backend = new ScriptedBackend();

        Run(backend, []);

        AssertCalls(backend.Calls, "Begin", "End");
    }

    [TestMethod]
    public void Render_PassesTheCallerDocumentInfoAndTheTokenToTheBackend()
    {
        var backend = new ScriptedBackend();
        var info = new DocumentInfo("Q3 review", "A. Author", "en-US", 2, structureTreeWanted: true);
        using var source = new CancellationTokenSource();

        BackendRunner.Render(backend, info, Pages(2), null, source.Token);

        Assert.AreSame(info, backend.Info);
        Assert.HasCount(2, backend.Tokens);
        Assert.IsTrue(backend.Tokens.All(token => token == source.Token));
    }

    [TestMethod]
    public void Render_WithoutInfoPassesADocumentInfoWithThePageCountOfAKnownSequence()
    {
        var backend = new ScriptedBackend();

        Run(backend, Pages(4));

        Assert.IsNotNull(backend.Info);
        Assert.AreEqual(4, backend.Info.PageCountHint);
        Assert.IsNull(backend.Info.Title);
        Assert.IsFalse(backend.Info.StructureTreeWanted);
    }

    [TestMethod]
    public void Render_WithoutInfoLeavesTheHintEmptyForALazySequence()
    {
        var backend = new ScriptedBackend();

        Run(backend, Lazy(2));

        Assert.IsNull(backend.Info!.PageCountHint);
        Assert.HasCount(2, backend.Pages);
    }

    [TestMethod]
    public void Render_PullsAPageOnlyWhenTheRunnerNeedsItAndEnumeratesOnce()
    {
        var backend = new ScriptedBackend();
        var log = new List<string>();
        backend.Log = log;

        Run(backend, Logged(3, log));

        AssertCalls(log, "Begin", "Capabilities", "Pull 0", "Page 0", "Pull 1", "Page 1", "Pull 2", "Page 2", "End");
    }

    [TestMethod]
    public void Render_ReadsTheCapabilitiesAfterBeginDocument()
    {
        var backend = new ScriptedBackend { CapabilitiesAfterBegin = BackendCapabilities.Links };
        var log = new List<string>();
        backend.Log = log;

        Run(backend, Pages(1));

        AssertCalls(log, "Begin", "Capabilities", "Page 0", "End");
    }

    [TestMethod]
    public void Render_CancellationAfterPageTwoStopsBeforePageThreeAndSkipsEndDocument()
    {
        using var source = new CancellationTokenSource();
        var backend = new ScriptedBackend { OnPage = index => { if (index == 1) { source.Cancel(); } } };

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => BackendRunner.Render(backend, Pages(4), null, source.Token));

        AssertCalls(backend.Calls, "Begin", "Page 0", "Page 1");
    }

    [TestMethod]
    public void Render_ATokenCanceledBeforeTheCallDoesNotBeginTheDocument()
    {
        var backend = new ScriptedBackend();
        using var source = new CancellationTokenSource();
        source.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => BackendRunner.Render(backend, Pages(2), null, source.Token));

        Assert.IsEmpty(backend.Calls);
    }

    [TestMethod]
    public void Render_ATokenCanceledByTheLastPageStillEndsTheDocument()
    {
        // The runner checks between pages only; the backend that was running when the token fired has honoured it or finished the page.
        using var source = new CancellationTokenSource();
        var backend = new ScriptedBackend { OnPage = index => { if (index == 1) { source.Cancel(); } } };

        BackendRunner.Render(backend, Pages(2), null, source.Token);

        AssertCalls(backend.Calls, "Begin", "Page 0", "Page 1", "End");
    }

    [TestMethod]
    public void Render_APageFailurePropagatesUnchangedAndSkipsEndDocument()
    {
        var failure = new InvalidOperationException("page 1 failed");
        var backend = new ScriptedBackend { OnPage = index => { if (index == 1) { throw failure; } } };

        InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() => Run(backend, Pages(3)));

        Assert.AreSame(failure, thrown);
        AssertCalls(backend.Calls, "Begin", "Page 0", "Page 1");
    }

    [TestMethod]
    public void Render_ABeginDocumentFailurePropagatesAndRendersNothing()
    {
        var failure = new InvalidOperationException("no document");
        var backend = new ScriptedBackend { OnBegin = () => throw failure };

        InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() => Run(backend, Pages(2)));

        Assert.AreSame(failure, thrown);
        AssertCalls(backend.Calls, "Begin");
    }

    [TestMethod]
    public void Render_AnEndDocumentFailurePropagates()
    {
        var failure = new InvalidOperationException("cannot finish");
        var backend = new ScriptedBackend { OnEnd = () => throw failure };

        InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() => Run(backend, Pages(1)));

        Assert.AreSame(failure, thrown);
    }

    [TestMethod]
    public void Render_APageThatFailsWhileTheSequenceIsBeingPulledPropagatesAndSkipsEndDocument()
    {
        var backend = new ScriptedBackend();

        _ = Assert.ThrowsExactly<FormatException>(() => Run(backend, Throwing()));

        AssertCalls(backend.Calls, "Begin", "Page 0");
    }

    [TestMethod]
    public void Render_ANullPageIsRejectedByIndexBeforeTheBackendSeesIt()
    {
        var backend = new ScriptedBackend();
        DisplayList?[] pages = [Page(0), null, Page(2)];

        ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(() => Run(backend, pages!));

        StringAssert.Contains(thrown.Message, "Page 1");
        AssertCalls(backend.Calls, "Begin", "Page 0");
    }

    [TestMethod]
    public void Render_RejectsNullArguments()
    {
        var backend = new ScriptedBackend();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => Run(null!, Pages(1)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => Run(backend, (IEnumerable<DisplayList>)null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => BackendRunner.Render(backend, null!, Pages(1), null, default));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => BackendRunner.Render(backend, DocumentInfo.Default, null!, null, default));
        Assert.IsEmpty(backend.Calls);
    }

    [TestMethod]
    public void Render_UsesTheDefaultPlannerOptionsWhenNoneAreGiven()
    {
        var backend = new ScriptedBackend();

        BackendRunner.Render(backend, Pages(1), new PlannerOptions { IslandDpi = 150f }, default);
        BackendRunner.Render(new ScriptedBackend(), Pages(1), null, default);

        AssertCalls(backend.Calls, "Begin", "Page 0", "End");
    }

    [TestMethod]
    public void Render_AFullyCapableBackendReceivesTheSamePageInstances()
    {
        // The planner returns its input unchanged when nothing is missing (FR-DLS-073); the seam keeps that guarantee for every backend.
        var backend = new ScriptedBackend { CapabilitiesAfterBegin = (BackendCapabilities)8191 };
        DisplayList[] pages = Pages(2);

        Run(backend, pages);

        Assert.AreSame(pages[0], backend.Pages[0]);
        Assert.AreSame(pages[1], backend.Pages[1]);
    }

    private static IEnumerable<DisplayList> Lazy(int count)
    {
        for (int i = 0; i < count; i++)
        {
            yield return Page(i);
        }
    }

    private static IEnumerable<DisplayList> Logged(int count, List<string> log)
    {
        for (int i = 0; i < count; i++)
        {
            log.Add("Pull " + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            yield return Page(i);
        }
    }

    private static IEnumerable<DisplayList> Throwing()
    {
        yield return Page(0);
        throw new FormatException("the second page cannot be built");
    }

    // A backend that records its calls; the recording backend of T03.08.07 replaces it in other epics' tests.
    private sealed class ScriptedBackend : IDisplayListBackend
    {
        public List<string> Calls { get; } = [];

        public List<DisplayList> Pages { get; } = [];

        public List<CancellationToken> Tokens { get; } = [];

        public DocumentInfo? Info { get; private set; }

        public List<string>? Log { get; set; }

        public BackendCapabilities CapabilitiesAfterBegin { get; set; }

        public Action<int>? OnPage { get; set; }

        public Action? OnBegin { get; set; }

        public Action? OnEnd { get; set; }

        public BackendCapabilities Capabilities
        {
            get
            {
                Log?.Add("Capabilities");
                return CapabilitiesAfterBegin;
            }
        }

        public void BeginDocument(DocumentInfo info)
        {
            Calls.Add("Begin");
            Log?.Add("Begin");
            Info = info;
            OnBegin?.Invoke();
        }

        public void RenderPage(DisplayList page, CancellationToken ct)
        {
            string name = "Page " + page.Info.Index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Calls.Add(name);
            Log?.Add(name);
            Pages.Add(page);
            Tokens.Add(ct);
            OnPage?.Invoke(page.Info.Index);
        }

        public void EndDocument()
        {
            Calls.Add("End");
            Log?.Add("End");
            OnEnd?.Invoke();
        }
    }
}
