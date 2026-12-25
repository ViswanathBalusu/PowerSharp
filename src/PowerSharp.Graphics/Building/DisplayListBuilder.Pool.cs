// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Graphics.Building;

// The part of the builder that BuilderPool uses.
public sealed partial class DisplayListBuilder
{
    private int _isPooled;

    /// <summary>Forgets the page, so that the pool keeps nothing of it alive.</summary>
    /// <exception cref="ArgumentException">The builder records a sub-list, is not empty, or is in the pool already.</exception>
    internal void EnterPool()
    {
        if (_isSubList || _scopes.Count != 0 || _commands.Count != 0)
        {
            throw new ArgumentException("Only the builder of a page that was built goes back to the pool.");
        }

        if (Interlocked.Exchange(ref _isPooled, 1) != 0)
        {
            throw new ArgumentException("The builder is in the pool already.");
        }

        Diagnostics = null;
        Info = default;
        ColorFilter = null;
        StructureViolation = null;
        _limits = new BuilderLimits(null, null, default);

        // Resources that were added after the last page are dropped too.
        Empty();
    }

    /// <summary>Makes the builder that of another page. The arguments are checked.</summary>
    internal void LeavePool(SizeF pageSize, PageInfo info, ColorF? background, DiagnosticsReporter? diagnostics, ResourceLimits? limits, long? commandBudget)
    {
        PageSize = pageSize;
        Info = info;
        Background = background;
        Diagnostics = diagnostics;
        _commandBudget = commandBudget;
        _limits = new BuilderLimits(limits, diagnostics, info);
        _resources = new BuilderResources(_limits, _resources.Close());
        Volatile.Write(ref _isPooled, 0);
    }

    private void EnsureNotPooled()
    {
        if (_isPooled != 0)
        {
            throw new InvalidOperationException("The builder was returned to its pool; it belongs to the next page.");
        }
    }
}
