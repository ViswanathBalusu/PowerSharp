// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Graphics.Building;

/// <summary>
/// Keeps the builders of finished pages for the next ones (NFR-DLS-001). A builder gives its arrays back to the shared array pool at the end of each page; what it keeps is
/// itself, the index of its resource tables and its stack of scopes.
/// </summary>
/// <remarks>
/// A builder from the pool records exactly what a new one does. After <see cref="Return"/> it belongs to the pool: its methods that record throw until it is rented again. A builder that is not
/// returned, because drawing failed, is left to the garbage collector. Thread-safe.
/// </remarks>
internal sealed class BuilderPool
{
    private readonly DisplayListBuilder?[] _builders;

    /// <summary>Creates an empty pool.</summary>
    /// <param name="capacity">The most builders that it keeps; more are left to the garbage collector.</param>
    internal BuilderPool(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _builders = new DisplayListBuilder?[capacity];
    }

    /// <summary>Gets the pool of the process: a builder for each page that is drawn at the same time.</summary>
    internal static BuilderPool Shared { get; } = new(Math.Clamp(Environment.ProcessorCount, 1, 16));

    /// <summary>Gets an empty builder for a page; the parameters are those of the constructor of <see cref="DisplayListBuilder"/>.</summary>
    /// <param name="pageSize">The size of the page in points.</param>
    /// <param name="info">The description of the page.</param>
    /// <param name="background">The color that fills the page before the first command, or <see langword="null"/> for a transparent page.</param>
    /// <param name="diagnostics">The reporter of the builder, or <see langword="null"/>.</param>
    /// <param name="limits">The resource limits of the operation, or <see langword="null"/> for those of a server.</param>
    /// <param name="commandBudget">The value of <see cref="DisplayListBuilder.CommandBudget"/>.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An argument is out of the range that the constructor accepts; the pool is unchanged.</exception>
    internal DisplayListBuilder Rent(
        SizeF pageSize, PageInfo info = default, ColorF? background = null, DiagnosticsReporter? diagnostics = null, ResourceLimits? limits = null, long? commandBudget = null)
    {
        DisplayListBuilder.Validate(pageSize, background);
        ArgumentOutOfRangeException.ThrowIfNegative(commandBudget ?? 0, nameof(commandBudget));
        for (int i = 0; i < _builders.Length; i++)
        {
            if (Volatile.Read(ref _builders[i]) is not null && Interlocked.Exchange(ref _builders[i], null) is { } builder)
            {
                builder.LeavePool(pageSize, info, background, diagnostics, limits, commandBudget);
                return builder;
            }
        }

        return new DisplayListBuilder(pageSize, info, background, diagnostics, limits) { CommandBudget = commandBudget };
    }

    /// <summary>Takes a builder back whose page is finished. The caller must not use it any more.</summary>
    /// <param name="builder">The builder of a page.</param>
    /// <exception cref="ArgumentException">It records a sub-list, has open scopes or recorded commands, or is in the pool already.</exception>
    internal void Return(DisplayListBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.EnterPool();
        for (int i = 0; i < _builders.Length; i++)
        {
            if (Interlocked.CompareExchange(ref _builders[i], builder, null) is null)
            {
                return;
            }
        }
    }
}
