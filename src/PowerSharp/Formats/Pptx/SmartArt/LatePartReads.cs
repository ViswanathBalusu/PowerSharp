// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>
/// Reads parts of a loaded package after the load, one at a time, because the diagrams of an unmodified presentation can be used on several threads (NFR-SMA-006).
/// </summary>
internal sealed class LatePartReads
{
    private readonly Lock _gate = new();
    private readonly OperationScope? _scope;
    private readonly ResourceLimits _limits;
    private readonly ConformanceClass _conformance;

    /// <summary>Initializes the reads of a loaded package.</summary>
    /// <param name="scope">The operation of the package, which lives as long as the package (<see cref="PptxSourcePackage.Scope"/>).</param>
    /// <param name="conformance">The conformance class of the package.</param>
    public LatePartReads(OperationScope scope, ConformanceClass conformance)
        : this(scope.Limits, conformance)
    {
        _scope = scope;
    }

    /// <summary>Initializes the reads of content that was made in memory and is in no package; only <see cref="RunSilently"/> works.</summary>
    /// <param name="limits">The limits.</param>
    /// <param name="conformance">The conformance class.</param>
    public LatePartReads(ResourceLimits limits, ConformanceClass conformance)
    {
        ArgumentNullException.ThrowIfNull(limits);
        _limits = limits;
        _conformance = conformance;
    }

    /// <summary>Runs a read.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="read">The read. It gets a context of its own.</param>
    /// <returns>The result.</returns>
    public T Run<T>(Func<PptxReadContext, T> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        lock (_gate)
        {
            return read(new PptxReadContext(_scope ?? throw new InvalidOperationException("There is no package to read from."), conformance: _conformance));
        }
    }

    /// <summary>Runs a read of a part that the load has read already, so that nothing is reported twice.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="read">The read. It gets a context of its own.</param>
    /// <returns>The result.</returns>
    public T RunSilently<T>(Func<PptxReadContext, T> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        lock (_gate)
        {
            using var silent = new OperationScope(_limits, new DiagnosticsReporter(DiagnosticsSinks.Null));
            return read(new PptxReadContext(silent, conformance: _conformance));
        }
    }
}
