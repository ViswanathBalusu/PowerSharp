// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The single place that decides whether library work may run on more than one thread (FR-PLT-012, FR-PLT-014).
// Every parallel library API calls ParallelismPolicy.ForEach or consults EffectiveDegree; nothing else in the
// library starts threads or calls Parallel.* directly. This file is listed in eng/source-policy.json because it
// branches on the operating system (OperatingSystem.IsBrowser, IsWasi): browser-wasm and WASI have no threads.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Primitives.Threading;

/// <summary>
/// Decides whether library work may run in parallel and runs index-based work items accordingly (FR-PLT-014).
/// </summary>
/// <remarks>
/// <para>
/// Parallel execution is chosen only when the platform supports threads (not browser-wasm, not WASI) and the
/// <see cref="ForceSequentialSwitchName"/> AppContext switch is not set to <see langword="true"/>. Otherwise
/// <see cref="ForEach{T}(IReadOnlyList{T}, int?, Action{T, int}, CancellationToken)"/> runs every callback inline on the calling thread, in index order, and never touches
/// the thread pool or <see cref="Parallel"/>. The switch is read on every call and is not cached.
/// </para>
/// <para>
/// Ordering: in sequential mode the callbacks run in ascending index order, one at a time. In parallel mode the
/// callbacks may run concurrently and in any order, so a callback must write only to state owned by its own index
/// (for example <c>results[index]</c>) and the caller merges the results in index order afterwards. Output that
/// must be deterministic is the caller's responsibility; the policy only guarantees that sequential mode is
/// ordered.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public static class ParallelismPolicy
{
    /// <summary>The name of the AppContext switch that forces sequential execution: <c>PowerSharp.Threading.ForceSequential</c>.</summary>
    public const string ForceSequentialSwitchName = "PowerSharp.Threading.ForceSequential";

    /// <summary>
    /// Gets a value indicating whether library work may run on more than one thread: <see langword="false"/> on
    /// browser-wasm and WASI and when the <see cref="ForceSequentialSwitchName"/> switch is set.
    /// </summary>
    /// <value><see langword="true"/> when parallel execution is allowed.</value>
    public static bool IsParallelismSupported => !IsSequentialForced();

    /// <summary>
    /// Computes the number of threads <see cref="ForEach{T}(IReadOnlyList{T}, int?, Action{T, int}, CancellationToken)"/> may use for a request.
    /// </summary>
    /// <param name="requested">
    /// The requested maximum degree of parallelism, or <see langword="null"/> for the default, which is
    /// <see cref="Environment.ProcessorCount"/>.
    /// </param>
    /// <returns>
    /// 1 when parallelism is not supported; otherwise <paramref name="requested"/> clamped to the range from 1
    /// to <see cref="Environment.ProcessorCount"/>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="requested"/> is less than 1.</exception>
    public static int EffectiveDegree(int? requested)
    {
        return EffectiveDegree(requested, IsSequentialForced());
    }

    /// <summary>
    /// Calls <paramref name="action"/> once for every element of <paramref name="items"/>, in parallel when the
    /// policy allows it and inline in index order otherwise.
    /// </summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="items">The elements. The list must not change while the call runs.</param>
    /// <param name="maxDegree">The requested maximum degree of parallelism; see <see cref="EffectiveDegree(int?)"/>.</param>
    /// <param name="action">The work item. It receives the element and its index in <paramref name="items"/>.</param>
    /// <param name="cancellationToken">Stops the loop before the next item starts.</param>
    /// <remarks>
    /// When the effective degree is 1, or <paramref name="items"/> has at most one element, the callbacks run
    /// inline on the calling thread in ascending index order. The cancellation token is checked before every
    /// item, so a cancelled loop does not start another callback; a callback that already runs is not interrupted.
    /// If a callback throws, no further items are started (in parallel mode, items already running finish).
    /// A single failure is rethrown as the original exception in both modes; several concurrent failures, which
    /// only parallel mode can produce, are thrown together as an <see cref="AggregateException"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> or <paramref name="action"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxDegree"/> is less than 1.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled before all items had started.</exception>
    public static void ForEach<T>(
        IReadOnlyList<T> items,
        int? maxDegree,
        Action<T, int> action,
        CancellationToken cancellationToken)
    {
        ForEachCore(items, maxDegree, action, IsSequentialForced(), cancellationToken);
    }

    /// <summary>Test seam: <c>EffectiveDegree</c> with the sequential decision supplied by the caller.</summary>
    internal static int EffectiveDegree(int? requested, bool sequential)
    {
        if (requested is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(requested), requested, "The degree of parallelism must be at least 1.");
        }

        if (sequential)
        {
            return 1;
        }

        int processors = Math.Max(1, Environment.ProcessorCount);
        return requested is int value ? Math.Min(value, processors) : processors;
    }

    /// <summary>Test seam: <c>ForEach</c> with the sequential decision supplied by the caller.</summary>
    internal static void ForEachCore<T>(
        IReadOnlyList<T> items,
        int? maxDegree,
        Action<T, int> action,
        bool sequential,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(action);

        int degree = EffectiveDegree(maxDegree, sequential);
        cancellationToken.ThrowIfCancellationRequested();

        int count = items.Count;
        if (degree == 1 || count <= 1)
        {
            for (int index = 0; index < count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                action(items[index], index);
            }

            return;
        }

        ParallelOptions options = new()
        {
            MaxDegreeOfParallelism = degree,
            CancellationToken = cancellationToken,
        };

        try
        {
            Parallel.For(0, count, options, index => action(items[index], index));
        }
        catch (AggregateException exception) when (exception.InnerExceptions.Count == 1)
        {
            ExceptionDispatchInfo.Capture(exception.InnerExceptions[0]).Throw();
        }
    }

    private static bool IsSequentialForced()
    {
        if (OperatingSystem.IsBrowser() || OperatingSystem.IsWasi())
        {
            return true;
        }

        return AppContext.TryGetSwitch(ForceSequentialSwitchName, out bool forced) && forced;
    }
}
