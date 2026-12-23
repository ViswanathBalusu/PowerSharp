// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Builds pages concurrently and yields them in page order (FR-SCN-470, FR-SCN-471): no more than the degree of parallelism are built or wait to be
/// taken at a time, so a slow consumer holds the builds back. With a degree of 1, which is the only one on browser-wasm
/// (<see cref="PowerSharp.Primitives.Threading.ParallelismPolicy"/>), every page is built on the calling thread when it is asked for.
/// </summary>
internal static class ParallelPageBuilder
{
    /// <summary>Builds the pages of a list.</summary>
    /// <param name="pages">The pages.</param>
    /// <param name="degree">The largest number of builds at a time; at least 1.</param>
    /// <param name="build">Builds one page.</param>
    /// <param name="progress">
    /// Is told of each page when it is done and all pages before it are, on the thread that takes the pages (FR-SCN-474); <see langword="null"/> for nobody.
    /// </param>
    /// <param name="ct">A token that cancels the builds. After it nothing is reported.</param>
    internal static IEnumerable<ScenePage> Build(IReadOnlyList<PageRef> pages, int degree, Func<PageRef, ScenePage> build, IProgress<ProgressInfo>? progress, CancellationToken ct)
    {
        int done = 0;
        if (degree <= 1 || pages.Count <= 1)
        {
            foreach (PageRef page in pages)
            {
                ct.ThrowIfCancellationRequested();
                yield return Complete(build(page));
            }

            yield break;
        }

        var pending = new Queue<Task<ScenePage>>();
        try
        {
            int next = 0;
            while (next < pages.Count || pending.Count > 0)
            {
                while (next < pages.Count && pending.Count < degree)
                {
                    PageRef page = pages[next++];
                    pending.Enqueue(Task.Run(() => build(page), ct));
                }

                yield return Complete(pending.Dequeue().GetAwaiter().GetResult());
            }
        }
        finally
        {
            // Builds that still run end before the session is disposed; nobody wants their pages and failures.
            if (pending.Count > 0)
            {
                Task all = Task.WhenAll(pending);
                ((IAsyncResult)all).AsyncWaitHandle.WaitOne();
                _ = all.Exception;
            }
        }

        ScenePage Complete(ScenePage page)
        {
            ct.ThrowIfCancellationRequested();
            done++;
            progress?.Report(new ProgressInfo(
                ProgressPhase.Rendering,
                (double)done / pages.Count,
                done,
                pages.Count,
                ProgressUnit.Pages,
                SlideIndex: page.Page.Kind is ScenePageKind.Slide or ScenePageKind.NotesPage ? page.Page.Index : null));
            return page;
        }
    }
}
