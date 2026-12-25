// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Xml;

/// <summary>
/// Decompresses and parses XML parts on other threads before the load comes to them (spec 21 FR-PPTX-034). The reader that <see cref="SafeXml.CreatePartReader"/> gives for one of the parts then has the
/// parsed part at once.
/// </summary>
/// <remarks>
/// <para>
/// <b>Nothing depends on the threads.</b> A worker reads a part in an operation of its own, and only a part that was read to its end without a diagnostic, a limit or an error is handed over. Every other part, and one that no
/// worker has begun when the load comes to it, is read by the load as if there were no workers, so that diagnostics and failures arise there, in the order of the load. The bytes that a worker read are charged to the
/// operation of the load when it takes the part.
/// </para>
/// <para>
/// <b>Memory.</b> The parsed parts that wait are bounded: the workers stop until the load has taken some. Parts that the load passes over are released when it takes a later one.
/// </para>
/// <para>
/// <b>Waiting.</b> The load only waits for a part that a worker is reading at that moment, never for one that has not been begun, so it makes progress however busy the thread pool is.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class XmlPartReadAhead : IDisposable
{
    // How many parts may be in work or wait for the load, for each worker.
    private const int WindowPerWorker = 4;

    private readonly object _gate = new();
    private readonly OperationScope _packageScope;
    private readonly SafeXmlReaderResources _resources;
    private readonly ResourceLimits _limits;
    private readonly CancellationTokenSource _stop;
    private readonly Dictionary<OpcPart, Item> _items;
    private readonly Item[] _order;
    private readonly Stack<PlainXmlNames> _names = new();
    private readonly int _window;

    // The number of parts that are in work or wait, of workers that run, the first part that no worker has looked at, and the first that the load has not passed.
    private int _held;
    private int _running;
    private int _next;
    private int _passed;
    private bool _isStopped;

    /// <summary>Starts to read parts ahead.</summary>
    /// <param name="parts">The parts, in the order in which the load reads them.</param>
    /// <param name="resources">What the readers of the load share. Its name table has to be safe for several threads.</param>
    /// <param name="workers">The number of threads that read ahead, beside the one of the load.</param>
    /// <param name="packageScope">The operation that the streams of the package run in; the bytes of the parts are charged to it.</param>
    /// <param name="cancellation">The cancellation of the load, which ends the workers.</param>
    /// <exception cref="ArgumentNullException"><paramref name="parts"/>, <paramref name="resources"/> or <paramref name="packageScope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="workers"/> is below 1.</exception>
    public XmlPartReadAhead(IReadOnlyList<OpcPart> parts, SafeXmlReaderResources resources, int workers, OperationScope packageScope, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(packageScope);
        ArgumentOutOfRangeException.ThrowIfLessThan(workers, 1);
        _packageScope = packageScope;
        _resources = resources;
        _limits = packageScope.Limits with { MaxDuration = null };
        _items = new Dictionary<OpcPart, Item>(parts.Count, ReferenceEqualityComparer.Instance);
        var order = new List<Item>(parts.Count);
        foreach (OpcPart part in parts)
        {
            // A part that is read twice is read ahead for the first time only.
            var item = new Item(part, order.Count);
            if (part.Length is > 0 and <= PlainXmlDocument.MaxLength && _items.TryAdd(part, item))
            {
                order.Add(item);
            }
        }

        _order = [.. order];
        workers = Math.Min(workers, _order.Length);
        _window = workers * WindowPerWorker;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        resources.ReadAhead = this;
        for (int i = 0; i < workers; i++)
        {
            _ = Task.Run(Work, CancellationToken.None);
        }
    }

    private enum ItemState
    {
        Waiting,
        InWork,
        Ready,
        Passed,
    }

    /// <summary>Ends the workers, waits for the parts that they are reading and releases what was not taken.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_isStopped)
            {
                return;
            }

            _isStopped = true;
            _resources.ReadAhead = null;
        }

        _stop.Cancel();
        lock (_gate)
        {
            Monitor.PulseAll(_gate);
            while (_running > 0)
            {
                _ = Monitor.Wait(_gate);
            }

            foreach (Item item in _order)
            {
                item.Document?.Dispose();
                item.Document = null;
            }
        }

        _stop.Dispose();
    }

    /// <summary>Gives a part that was read ahead, once. The load must not have opened the part.</summary>
    /// <param name="part">What stands for the part.</param>
    /// <returns>The part, which belongs to the caller now, or <see langword="null"/> when the load has to read it.</returns>
    internal PlainXmlDocument? Take(object part)
    {
        if (part is not OpcPart opc || !_items.TryGetValue(opc, out Item? item))
        {
            return null;
        }

        PlainXmlDocument? document;
        lock (_gate)
        {
            while (item.State == ItemState.InWork)
            {
                _ = Monitor.Wait(_gate);
            }

            document = item.Document;
            item.Document = null;
            for (; _passed <= item.Index; _passed++)
            {
                Pass(_order[_passed]);
            }

            Monitor.PulseAll(_gate);
        }

        if (document is null)
        {
            return null;
        }

        // A total that the bytes do not fit into fails where it is exceeded, which only a read of the part finds.
        ResourceBudget budget = _packageScope.Budget;
        if (_packageScope.IsClosed || item.Charged > _packageScope.Limits.MaxTotalUncompressedBytes - budget.GetCharged(LimitIds.MaxTotalUncompressedBytes))
        {
            document.Dispose();
            return null;
        }

        budget.Charge(LimitIds.MaxTotalUncompressedBytes, item.Charged);
        opc.CheckSignatureOnce();
        return document;
    }

    // A part that the load has come to or left behind. One that a worker still reads is released by the worker.
    private void Pass(Item item)
    {
        if (item.State == ItemState.Ready)
        {
            _held--;
            item.Document?.Dispose();
            item.Document = null;
        }

        if (item.State != ItemState.InWork)
        {
            item.State = ItemState.Passed;
        }
    }

    private void Work()
    {
        lock (_gate)
        {
            _running++;
        }

        // The load waits for the part in work and Dispose for the workers, so both are told also when a worker ends with an exception, such as one of the memory.
        try
        {
            while (Next() is { } item)
            {
                PlainXmlDocument? document = null;
                try
                {
                    document = Read(item);
                }
                finally
                {
                    lock (_gate)
                    {
                        item.Document = document;
                        item.State = ItemState.Ready;
                        if (item.Index < _passed || _isStopped)
                        {
                            Pass(item);
                        }

                        Monitor.PulseAll(_gate);
                    }
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _running--;
                Monitor.PulseAll(_gate);
            }
        }
    }

    // Gives a worker its next part, or null when there is no more to do. It waits while enough parts are held.
    private Item? Next()
    {
        lock (_gate)
        {
            while (!_isStopped && _held >= _window)
            {
                _ = Monitor.Wait(_gate);
            }

            while (!_isStopped && _next < _order.Length)
            {
                Item item = _order[_next++];
                if (item.State == ItemState.Waiting)
                {
                    item.State = ItemState.InWork;
                    _held++;
                    return item;
                }
            }

            return null;
        }
    }

    private PlainXmlDocument? Read(Item item)
    {
        var findings = new Findings();
        PlainXmlNames? names = null;
        PlainXmlDocument? document = null;
        try
        {
            var diagnostics = new DiagnosticsReporter(findings) { EmitTelemetry = false };
            using var scope = new OperationScope(_limits, diagnostics, timeProvider: _packageScope.TimeProvider, cancellation: _stop.Token);
            using (Stream? content = item.Part.OpenReadAhead(scope))
            {
                if (content is null)
                {
                    return null;
                }

                using var limited = new LimitedReadStream(content, scope.Budget, LimitIds.MaxXmlPartBytes, leaveOpen: true);
                using var buffered = new BufferedPart(limited, (int)item.Part.Length!.Value);
                names = RentNames();
                document = buffered.TryScan(names, _limits);
            }

            item.Charged = scope.Budget.GetCharged(LimitIds.MaxTotalUncompressedBytes);
            if (document is not null && !findings.Any)
            {
                PlainXmlNames used = names;
                document.OnDisposed = () => ReturnNames(used);
                names = null;
                PlainXmlDocument result = document;
                document = null;
                return result;
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The load reads the part itself and meets the error there; a cancelled load looks at its token.
        }
        finally
        {
            document?.Dispose();
            if (names is not null)
            {
                ReturnNames(names);
            }
        }

        return null;
    }

    // A set of names serves one document at a time: the load reads a document with it while the workers scan others.
    private PlainXmlNames RentNames()
    {
        lock (_names)
        {
            return _names.TryPop(out PlainXmlNames? names) ? names : new PlainXmlNames(_resources.NameTable);
        }
    }

    private void ReturnNames(PlainXmlNames names)
    {
        if (!names.IsCrowded)
        {
            lock (_names)
            {
                _names.Push(names);
            }
        }
    }

    private sealed class Item(OpcPart part, int index)
    {
        public OpcPart Part { get; } = part;

        public int Index { get; } = index;

        public ItemState State { get; set; }

        public PlainXmlDocument? Document { get; set; }

        /// <summary>Gets or sets the uncompressed bytes that the read counted against the total of the operation.</summary>
        public long Charged { get; set; }
    }

    private sealed class Findings : IDiagnosticsSink
    {
        public bool Any { get; private set; }

        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            Any = true;
            return DiagnosticAction.Continue;
        }
    }
}
