// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>
/// Reads parts of a loaded package after the load, one at a time, because the diagrams of an unmodified presentation can be used on several threads (NFR-SMA-006).
/// </summary>
/// <param name="scope">The operation of the package, which lives as long as the package (<see cref="PptxSourcePackage.Scope"/>).</param>
/// <param name="conformance">The conformance class of the package.</param>
internal sealed class LatePartReads(OperationScope scope, ConformanceClass conformance)
{
    private readonly Lock _gate = new();

    /// <summary>Runs a read.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="read">The read. It gets a context of its own.</param>
    /// <returns>The result.</returns>
    public T Run<T>(Func<PptxReadContext, T> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        lock (_gate)
        {
            return read(new PptxReadContext(scope, conformance: conformance));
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
            using var silent = new OperationScope(scope.Limits, new DiagnosticsReporter(DiagnosticsSinks.Null));
            return read(new PptxReadContext(silent, conformance: conformance));
        }
    }
}
