// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using PowerSharp.Primitives.Threading;

namespace PowerSharp.Rendering.Raster.Output;

/// <summary>
/// Runs the pages of a multi-page raster output: it renders up to a degree of pages ahead, hands the finished pages to the writer one at
/// a time and in page order on the calling thread, and never holds more than that many rendered pages (spec 25 section 6.9, FR-RAS-326,
/// FR-RAS-350, FR-PLT-012, FR-PLT-014).
/// </summary>
/// <remarks>
/// <para>
/// This is the one place of <c>PowerSharp.Rendering.Raster</c> where pages may run on other threads, and it starts none of them itself: the
/// degree comes from <see cref="ParallelismPolicy.EffectiveDegree(int?)"/> and the pages of a batch run through
/// <see cref="ParallelismPolicy.ForEach{T}(IReadOnlyList{T}, int?, Action{T, int}, CancellationToken)"/>, so the pages run one after the
/// other on the calling thread on browser-wasm and wasi-wasm, with a requested degree of 1 and when the
/// <see cref="ParallelismPolicy.ForceSequentialSwitchName"/> switch is set. A page itself never uses a second thread (spec 01 section 8).
/// </para>
/// <para>
/// Pages are rendered in batches of <c>degree</c> pages: the pages of a batch render concurrently, the writer then receives them in page
/// order on the calling thread, and the next batch starts after that. A batch is the bound of memory: at most <c>degree</c> rendered pages
/// exist at any time. When a page of a batch fails, the pages of that batch that did render are discarded and the exception of the page
/// with the lowest index is thrown, which is the exception that sequential rendering would have thrown; the same holds for cancellation.
/// </para>
/// </remarks>
internal static class PageScheduler
{
    /// <summary>
    /// Computes how many pages are rendered at the same time: the requested degree, one when <see cref="ParallelismPolicy"/> forbids
    /// parallelism, and never more than the number of pages.
    /// </summary>
    /// <param name="requested">The requested maximum degree of parallelism, or <see langword="null"/> for <see cref="Environment.ProcessorCount"/>.</param>
    /// <param name="pageCount">The number of pages to render.</param>
    /// <returns>A degree of at least 1.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="requested"/> is less than 1.</exception>
    internal static int EffectiveDegree(int? requested, int pageCount)
    {
        int degree = ParallelismPolicy.EffectiveDegree(requested);
        return Math.Max(1, Math.Min(degree, pageCount));
    }

    /// <summary>Renders pages and delivers them in page order on the calling thread.</summary>
    /// <typeparam name="TPage">The rendered page: a surface, an image or a converted raster.</typeparam>
    /// <param name="pageCount">The number of pages; page indexes run from 0 to <paramref name="pageCount"/> − 1.</param>
    /// <param name="maxDegreeOfParallelism">The requested maximum degree of parallelism, or <see langword="null"/> for the default of <see cref="ParallelismPolicy"/>.</param>
    /// <param name="render">Renders one page. It may run on another thread when the effective degree is above 1, so it must touch only state of its own page.</param>
    /// <param name="deliver">
    /// Receives a rendered page and takes over its ownership. It runs on the calling thread, once per page, in ascending page order, and
    /// never before the pages that precede its page were delivered.
    /// </param>
    /// <param name="discard">
    /// Releases a rendered page that is not delivered because another page failed, the token was cancelled or <paramref name="deliver"/>
    /// threw for an earlier page; <see langword="null"/> when pages need no release. It runs on the calling thread.
    /// </param>
    /// <param name="cancellationToken">Stops the run before the next page starts and before the next page is delivered.</param>
    /// <exception cref="ArgumentNullException"><paramref name="render"/> or <paramref name="deliver"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageCount"/> is negative or <paramref name="maxDegreeOfParallelism"/> is less than 1.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal static void Run<TPage>(
        int pageCount,
        int? maxDegreeOfParallelism,
        Func<int, TPage> render,
        Action<int, TPage> deliver,
        Action<TPage>? discard,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageCount);
        ArgumentNullException.ThrowIfNull(render);
        ArgumentNullException.ThrowIfNull(deliver);
        int degree = EffectiveDegree(maxDegreeOfParallelism, pageCount);

        if (degree == 1)
        {
            for (int page = 0; page < pageCount; page++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                deliver(page, render(page));
            }

            return;
        }

        var pages = new TPage?[degree];
        bool[] rendered = new bool[degree];
        var failures = new Exception?[degree];
        int[] batch = new int[degree];
        for (int first = 0; first < pageCount; first += degree)
        {
            int count = Math.Min(degree, pageCount - first);
            for (int slot = 0; slot < count; slot++)
            {
                batch[slot] = first + slot;
            }

            RenderBatch(new ArraySegment<int>(batch, 0, count), degree, render, pages, rendered, failures, discard, cancellationToken);
            DeliverBatch(first, count, deliver, discard, pages, rendered, cancellationToken);
        }
    }

    private static void RenderBatch<TPage>(
        ArraySegment<int> batch,
        int degree,
        Func<int, TPage> render,
        TPage?[] pages,
        bool[] rendered,
        Exception?[] failures,
        Action<TPage>? discard,
        CancellationToken cancellationToken)
    {
        Array.Clear(failures);
        try
        {
            ParallelismPolicy.ForEach(
                batch,
                degree,
                (page, slot) =>
                {
                    // A page that fails stops the pages of its batch that have not started; the lowest failing index is rethrown below.
                    if (AnyFailure(failures))
                    {
                        return;
                    }

                    try
                    {
                        pages[slot] = render(page);
                        rendered[slot] = true;
                    }
                    catch (Exception exception)
                    {
                        // Kept, not swallowed: it is rethrown after the batch joined, so that the exception does not depend on the order in which threads fail.
                        Volatile.Write(ref failures[slot], exception);
                    }
                },
                cancellationToken);
        }
        catch (Exception)
        {
            DiscardFrom(0, batch.Count, discard, pages, rendered);
            throw;
        }

        // The failure of the lowest page is the one that sequential rendering would have raised, so it is the one that leaves.
        for (int slot = 0; slot < batch.Count; slot++)
        {
            if (failures[slot] is { } failure)
            {
                DiscardFrom(0, batch.Count, discard, pages, rendered);
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }
    }

    private static void DeliverBatch<TPage>(
        int first,
        int count,
        Action<int, TPage> deliver,
        Action<TPage>? discard,
        TPage?[] pages,
        bool[] rendered,
        CancellationToken cancellationToken)
    {
        for (int slot = 0; slot < count; slot++)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                TPage page = pages[slot]!;
                pages[slot] = default;
                rendered[slot] = false;
                deliver(first + slot, page);
            }
            catch (Exception)
            {
                // The page that was handed to the writer belongs to it; the pages behind it were never handed over.
                DiscardFrom(slot, count, discard, pages, rendered);
                throw;
            }
        }
    }

    private static bool AnyFailure(Exception?[] failures)
    {
        for (int slot = 0; slot < failures.Length; slot++)
        {
            if (Volatile.Read(ref failures[slot]) is not null)
            {
                return true;
            }
        }

        return false;
    }

    // Releases the rendered pages of the slots from 'start' on.
    private static void DiscardFrom<TPage>(int start, int count, Action<TPage>? discard, TPage?[] pages, bool[] rendered)
    {
        for (int slot = start; slot < count; slot++)
        {
            if (rendered[slot])
            {
                TPage page = pages[slot]!;
                pages[slot] = default;
                rendered[slot] = false;
                discard?.Invoke(page);
            }
        }
    }
}
