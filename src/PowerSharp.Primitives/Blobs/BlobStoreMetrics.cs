// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Primitives.Blobs;

/// <summary>
/// The counters of the payload bytes that a <see cref="BlobStore"/> has handed out, per backing (spec 01 section 6.5, NFR-ARC-002).
/// </summary>
/// <remarks>
/// <para>
/// A load registers media, OLE data, fonts and workbooks without reading them (NFR-ARC-002): the blob store holds a range of the source
/// package until somebody asks for the bytes. These counters make that testable. A test, or the performance suite of chapter 21, loads a
/// presentation and asserts that <see cref="TotalBytesRead"/> is still zero, and after an operation that needs the payload it asserts
/// how many bytes came from which backing.
/// </para>
/// <para>
/// A byte is counted when it is delivered to a reader of the blob: by <see cref="System.IO.Stream.Read(byte[], int, int)"/> and its
/// relatives on a stream that <see cref="IBlobSource.OpenRead"/> returned, and by a successful <see cref="IBlobSource.TryGetMemory"/>,
/// which hands out the whole content at once and counts <see cref="IBlobSource.Length"/> bytes on every call. It is also counted when
/// <see cref="BlobStore.AddRange(System.Func{System.IO.Stream}, long, long)"/> reads the range once to compute its id. Bytes that a
/// caller passes <em>into</em> the store (<see cref="BlobStore.Add(System.IO.Stream, System.Threading.CancellationToken)"/>) are not reads of a
/// blob and are not counted; neither are the bytes of the package parts that a reader parses (the XML parts).
/// </para>
/// <para>
/// Each store has its own counters, and they only grow. Every counted read is also added to the counter
/// <see cref="BytesReadInstrumentName"/> of the shared <see cref="System.Diagnostics.Metrics.Meter"/> named <c>PowerSharp</c>
/// (<see cref="PowerSharpTelemetry.Meter"/>), tagged with <see cref="BackingTagName"/> set to <c>package_range</c>, <c>memory</c> or
/// <c>temporary_file</c>; that counter is shared by all stores of the process. With no <see cref="MeterListener"/> attached the meter
/// does nothing. The members are thread-safe.
/// </para>
/// </remarks>
public sealed class BlobStoreMetrics
{
    /// <summary>The name of the counter of blob bytes read on the <c>PowerSharp</c> meter (unit <c>By</c>): <c>powersharp.blobs.bytes_read</c>.</summary>
    public const string BytesReadInstrumentName = "powersharp.blobs.bytes_read";

    /// <summary>The tag of <see cref="BytesReadInstrumentName"/> that names the backing: <c>powersharp.blobs.backing</c>.</summary>
    public const string BackingTagName = "powersharp.blobs.backing";

    private const int BackingCount = 3;

    private static readonly Counter<long> s_bytesReadCounter = PowerSharpTelemetry.Meter.CreateCounter<long>(
        BytesReadInstrumentName,
        unit: "By",
        description: "Blob payload bytes handed out by blob stores, tagged with the backing (package_range, memory, temporary_file).");

    private static readonly KeyValuePair<string, object?>[] s_backingTags =
    [
        new(BackingTagName, "package_range"),
        new(BackingTagName, "memory"),
        new(BackingTagName, "temporary_file"),
    ];

    private readonly long[] _bytes = new long[BackingCount];
    private readonly long[] _operations = new long[BackingCount];

    /// <summary>Initializes the counters of a store, all at zero.</summary>
    internal BlobStoreMetrics()
    {
    }

    /// <summary>Gets the payload bytes handed out so far, from all backings.</summary>
    public long TotalBytesRead
    {
        get
        {
            long total = 0;
            for (int i = 0; i < _bytes.Length; i++)
            {
                total += Volatile.Read(ref _bytes[i]);
            }

            return total;
        }
    }

    /// <summary>Gets the number of reads that handed out at least one byte, from all backings.</summary>
    public long TotalReadOperations
    {
        get
        {
            long total = 0;
            for (int i = 0; i < _operations.Length; i++)
            {
                total += Volatile.Read(ref _operations[i]);
            }

            return total;
        }
    }

    /// <summary>Gets the payload bytes handed out so far from one backing.</summary>
    /// <param name="kind">The backing.</param>
    /// <returns>The number of bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="BlobBackingKind"/>.</exception>
    public long GetBytesRead(BlobBackingKind kind)
    {
        return Volatile.Read(ref _bytes[IndexOf(kind)]);
    }

    /// <summary>Gets the number of reads that handed out at least one byte from one backing.</summary>
    /// <param name="kind">The backing.</param>
    /// <returns>The number of reads: one per successful stream read call and per successful <see cref="IBlobSource.TryGetMemory"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="BlobBackingKind"/>.</exception>
    public long GetReadOperations(BlobBackingKind kind)
    {
        return Volatile.Read(ref _operations[IndexOf(kind)]);
    }

    /// <summary>Counts payload bytes that were handed to a reader.</summary>
    /// <param name="kind">The backing that they came from.</param>
    /// <param name="bytes">The number of bytes; zero or negative values are ignored.</param>
    internal void RecordRead(BlobBackingKind kind, long bytes)
    {
        if (bytes <= 0)
        {
            return;
        }

        int index = IndexOf(kind);
        Interlocked.Add(ref _bytes[index], bytes);
        Interlocked.Increment(ref _operations[index]);
        if (s_bytesReadCounter.Enabled)
        {
            s_bytesReadCounter.Add(bytes, s_backingTags[index]);
        }
    }

    private static int IndexOf(BlobBackingKind kind)
    {
        int index = (int)kind;
        if ((uint)index >= (uint)BackingCount)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The value is not a blob backing.");
        }

        return index;
    }
}
