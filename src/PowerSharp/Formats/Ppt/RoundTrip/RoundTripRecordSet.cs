// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;

namespace PowerSharp.Formats.Ppt.RoundTrip;

/// <summary>
/// The records in which PowerPoint 2007 and later keep what the binary format has no place for, as one container holds them (FR-PPT-280): the theme, the color
/// map, the text styles, the layouts and the identifiers of a master or slide, and the table styles of a document.
/// </summary>
/// <remarks>
/// [MS-PPT] gives none of these records a checksum of its own. The two that hold one, of a shape (section 2.11.23) and of the animation of a slide
/// (<see cref="RoundTripHashes"/>), say whether other content still belongs to the binary records next to it.
/// </remarks>
internal sealed class RoundTripRecordSet
{
    private readonly RecordReader _reader;
    private readonly List<RecordEntry> _records = [];

    private RoundTripRecordSet(RecordReader reader)
    {
        _reader = reader;
    }

    /// <summary>Gets the number of records.</summary>
    internal int Count => _records.Count;

    /// <summary>Collects the records of a container.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="container">The container of a master, a slide, a notes page or the document, or the data of a programmable tag.</param>
    /// <returns>The records.</returns>
    internal static RoundTripRecordSet Read(RecordReader reader, in RecordEntry container)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var set = new RoundTripRecordSet(reader);
        foreach (RecordEntry child in reader.Walk(container.BodyOffset, container.EndOffset))
        {
            if (IsRoundTrip((RecordType)child.Header.Type))
            {
                set._records.Add(child);
            }
        }

        return set;
    }

    /// <summary>Finds a record.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The first record of the type, or <see langword="null"/>.</returns>
    internal RecordEntry? Find(RecordType type)
    {
        foreach (RecordEntry record in _records)
        {
            if (record.Header.Type == (ushort)type)
            {
                return record;
            }
        }

        return null;
    }

    /// <summary>Lists the records of a type, in the order of the file.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The records.</returns>
    internal IEnumerable<RecordEntry> FindAll(RecordType type)
    {
        foreach (RecordEntry record in _records)
        {
            if (record.Header.Type == (ushort)type)
            {
                yield return record;
            }
        }
    }

    /// <summary>Gives the content of a record.</summary>
    /// <param name="record">The record.</param>
    /// <returns>The bytes, which are not more than the stream has.</returns>
    internal byte[] GetContent(in RecordEntry record)
    {
        return _reader.Body(record).ToArray();
    }

    /// <summary>Reads the number at the start of a record.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The number, or <see langword="null"/> without a record that is long enough.</returns>
    internal uint? ReadUInt32(RecordType type)
    {
        return Find(type) is { } record && _reader.TryGetBody(record, sizeof(uint), out ReadOnlySequence<byte> body)
            ? DocumentReports.ReadUInt32(body, 0)
            : null;
    }

    /// <summary>Reads the layout that a slide names: the master and the number of the layout in it.</summary>
    /// <returns>The two numbers, or <see langword="null"/>.</returns>
    internal (uint MasterId, int Instance)? ReadContentMasterId()
    {
        const int Length = 6;
        return Find(RecordType.RoundTripContentMasterId12Atom) is { } record && _reader.TryGetBody(record, Length, out ReadOnlySequence<byte> body)
            ? (DocumentReports.ReadUInt32(body, 0), (int)(DocumentReports.ReadUInt32(body, 2) >> 16))
            : null;
    }

    private static bool IsRoundTrip(RecordType type)
    {
        return type is RecordType.RoundTripTheme12Atom
            or RecordType.RoundTripColorMapping12Atom
            or (>= RecordType.RoundTripOriginalMainMasterId12Atom and <= RecordType.RoundTripCustomTableStyles12Atom)
            or RecordType.RoundTripAnimationAtom12Atom
            or RecordType.RoundTripAnimationHashAtom12Atom;
    }
}
