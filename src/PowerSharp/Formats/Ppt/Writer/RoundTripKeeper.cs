// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>Finds the round-trip payloads of the file that was read which still say what the model says, so that a save writes them as they were (FR-PPT-290).</summary>
/// <remarks>
/// The reader keeps the payloads with their page. A payload is read again into an empty presentation and written from there: when that gives the bytes that the model gives now,
/// nothing that the payload describes has changed. So an edit needs no notice, and what the library does not know of a payload survives as long as the rest is the same.
/// </remarks>
internal sealed class RoundTripKeeper : IDisposable
{
    private readonly OperationScope _owner;
    private OperationScope? _scope;
    private Presentation? _presentation;
    private RoundTripPayloads? _payloads;

    // All layouts of a master have its theme, its color map and its styles.
    private readonly Dictionary<RecordType, (ReadOnlyMemory<byte> Kept, ReadOnlyMemory<byte> Now, ReadOnlyMemory<byte> Chosen)> _last = [];

    /// <summary>Creates the keeper of a save.</summary>
    /// <param name="owner">The scope of the save.</param>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> is <see langword="null"/>.</exception>
    internal RoundTripKeeper(OperationScope owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _owner = owner;
    }

    /// <summary>Gets whether the reader keeps the records of a type for this class. Other writers must leave them out.</summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> for a payload that is a package or XML.</returns>
    internal static bool IsKept(RecordType type)
    {
        return type is RecordType.RoundTripTheme12Atom
            or RecordType.RoundTripColorMapping12Atom
            or RecordType.RoundTripContentMasterInfo12Atom
            or RecordType.RoundTripOArtTextStyles12Atom
            or RecordType.RoundTripNotesMasterTextStyles12Atom
            or RecordType.RoundTripCustomTableStyles12Atom;
    }

    /// <summary>Chooses between the payload that was read and the one of the model.</summary>
    /// <param name="node">The element that the reader kept the payload with.</param>
    /// <param name="type">The type of the record.</param>
    /// <param name="now">The payload that the model gives.</param>
    /// <param name="writeAgain">Reads the kept record into the presentation and gives the payload that the writer makes of it, or <see langword="null"/>.</param>
    /// <returns>The payload to write.</returns>
    internal ReadOnlyMemory<byte> Choose(
        ModelNode node, RecordType type, ReadOnlyMemory<byte> now, Func<RoundTripPayloads, RoundTripRecordSet, Presentation, ReadOnlyMemory<byte>?> writeAgain)
    {
        ArgumentNullException.ThrowIfNull(writeAgain);
        if (Find(node, type) is not { } kept)
        {
            return now;
        }

        ReadOnlyMemory<byte> body = kept[RecordHeader.Size..];
        if (body.Span.SequenceEqual(now.Span))
        {
            return now;
        }

        if (_last.TryGetValue(type, out (ReadOnlyMemory<byte> Kept, ReadOnlyMemory<byte> Now, ReadOnlyMemory<byte> Chosen) last)
            && last.Kept.Span.SequenceEqual(kept.Span) && last.Now.Span.SequenceEqual(now.Span))
        {
            return last.Chosen;
        }

        (RoundTripPayloads payloads, Presentation presentation, OperationScope scope) = Open();

        // The readers look for their record in a container.
        byte[] container = new byte[RecordHeader.Size + kept.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(container, 0x000F);
        BinaryPrimitives.WriteUInt16LittleEndian(container.AsSpan(2), (ushort)RecordType.Slide);
        BinaryPrimitives.WriteUInt32LittleEndian(container.AsSpan(4), (uint)kept.Length);
        kept.CopyTo(container.AsMemory(RecordHeader.Size));
        var reader = new RecordReader(new ReadOnlySequence<byte>(container), scope.Diagnostics, PptStreamSet.PowerPointDocumentName);
        foreach (RecordEntry record in reader.Walk(0, container.Length))
        {
            var records = RoundTripRecordSet.Read(reader, record);
            ReadOnlyMemory<byte> chosen = writeAgain(payloads, records, presentation) is { } again && again.Span.SequenceEqual(now.Span) ? body : now;
            _last[type] = (kept, now, chosen);
            return chosen;
        }

        return now;
    }

    /// <summary>Gets what reads a payload again, the same for the whole save.</summary>
    /// <returns>The reader, the presentation that it reads into, and a scope that reports to nobody.</returns>
    internal (RoundTripPayloads Payloads, Presentation Presentation, OperationScope Scope) Open()
    {
        _scope ??= new OperationScope(_owner.Limits, new DiagnosticsReporter(DiagnosticsSinks.Null), cancellation: _owner.Cancellation);
        _presentation ??= Presentation.Create();
        _payloads ??= new RoundTripPayloads(_presentation, _scope);
        return (_payloads, _presentation, _scope);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _payloads?.Dispose();
        _presentation?.Dispose();
        _scope?.Dispose();
    }

    private static ReadOnlyMemory<byte>? Find(ModelNode node, RecordType type)
    {
        if (node.PreservedOrNull is not { } preserved)
        {
            return null;
        }

        foreach (PreservedPayload payload in preserved)
        {
            if (payload is { Format: PreservedFormat.Ppt, IsBinary: true } && PreservedRecords.IsWholeRecord(payload.Data.Span) && PreservedRecords.GetType(payload.Data.Span) == type)
            {
                return payload.Data;
            }
        }

        return null;
    }
}
