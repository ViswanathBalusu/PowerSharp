// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Builds pages concurrently and yields them in page order (FR-SCN-470, FR-SCN-471): no more than the degree of parallelism are built or wait to be
/// taken at a time, so a slow consumer holds the builds back. With a degree of 1 every page is built on the calling thread when it is asked for.
/// </summary>
internal static class ParallelPageBuilder
{
    /// <summary>Builds the pages of a list.</summary>
    /// <param name="pages">The pages.</param>
    /// <param name="degree">The largest number of builds at a time; at least 1.</param>
    /// <param name="build">Builds one page.</param>
    /// <param name="ct">A token that cancels the builds.</param>
    internal static IEnumerable<ScenePage> Build(IReadOnlyList<PageRef> pages, int degree, Func<PageRef, ScenePage> build, CancellationToken ct)
    {
        if (degree <= 1 || pages.Count <= 1)
        {
            foreach (PageRef page in pages)
            {
                yield return build(page);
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

                yield return pending.Dequeue().GetAwaiter().GetResult();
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
    }
}
