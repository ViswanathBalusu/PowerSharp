// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Records;

/// <summary>How <see cref="RecordClassifier"/> placed a record against <see cref="RecordTypeTable"/> (FR-PPT-012).</summary>
internal enum RecordPlacement : byte
{
    /// <summary>The type is in the table and the parent may hold it, or the table does not check the parent.</summary>
    Known = 0,

    /// <summary>The type is not in the table; the caller keeps the record as a preserved payload.</summary>
    Unknown = 1,

    /// <summary>The type is in the table but not in this parent; the caller keeps the record as a preserved payload.</summary>
    Misplaced = 2,
}

/// <summary>
/// Places each record a <see cref="RecordReader"/> walk finds against <see cref="RecordTypeTable"/> and reports PS2205 for an unknown or
/// misplaced record once per record type (FR-PPT-011, FR-PPT-012, FR-PPT-014).
/// </summary>
/// <remarks>
/// <para>
/// One classifier serves one load operation, so "once per record type" holds across every stream and container of the file. It decides and
/// reports; keeping the header and body bytes as a preserved payload anchored after the previous mapped sibling is the job of the caller,
/// which knows the model node of the parent. A walk is single-threaded, so the classifier is not thread-safe either.
/// </para>
/// <para>
/// The look-up allocates nothing. The set of reported types is an 8 KiB bit set created when the first unknown or misplaced record is met, so
/// a well-formed file allocates nothing here at all.
/// </para>
/// </remarks>
internal sealed class RecordClassifier
{
    private readonly DiagnosticsReporter _reporter;
    private readonly string _partName;
    private ulong[]? _reported;
    private int _reportedTypes;

    /// <summary>Initializes a classifier for one load operation.</summary>
    /// <param name="reporter">The reporter of the load operation, for PS2205.</param>
    /// <param name="partName">The stream path that locates the diagnostics; <see cref="RecordReader.DefaultPartName"/> when <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    internal RecordClassifier(DiagnosticsReporter reporter, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        _reporter = reporter;
        _partName = partName ?? RecordReader.DefaultPartName;
    }

    /// <summary>Gets the number of distinct record types reported as unknown or misplaced so far.</summary>
    internal int ReportedTypeCount => _reportedTypes;

    /// <summary>
    /// Places a record: known, unknown, or misplaced in its parent. An unknown or misplaced record is reported as PS2205 the first time its
    /// type is met in the load, and the caller then preserves its header and body bytes (FR-PPT-012).
    /// </summary>
    /// <param name="record">A record returned by a walk of a <see cref="RecordReader"/>.</param>
    /// <param name="parentType">
    /// The <c>recType</c> of the enclosing container, or <see cref="RecordTypeTable.RootParent"/> at the top level of a stream.
    /// </param>
    /// <returns>The placement.</returns>
    internal RecordPlacement Classify(in RecordEntry record, ushort parentType)
    {
        ushort type = record.Header.Type;
        if (!RecordTypeTable.TryGet(type, out RecordTypeInfo info))
        {
            ReportOnce(type, record.Offset);
            return RecordPlacement.Unknown;
        }

        if (!info.IsAllowedIn(parentType))
        {
            ReportOnce(type, record.Offset);
            return RecordPlacement.Misplaced;
        }

        return RecordPlacement.Known;
    }

    /// <summary>
    /// Compares the version and instance of a record with the values its table entry requires and reports PS2206 through
    /// <paramref name="reader"/> when they differ (FR-PPT-014). Nothing is checked for a version or instance the table leaves open.
    /// </summary>
    /// <param name="reader">The reader the record came from.</param>
    /// <param name="record">A record returned by a walk of <paramref name="reader"/>.</param>
    /// <param name="info">The table entry of the record's type.</param>
    /// <returns><see langword="true"/> when the record has the expected version and instance, or the table fixes neither.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    internal static bool CheckVersionAndInstance(RecordReader reader, in RecordEntry record, in RecordTypeInfo info)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return info.ExpectedVersion is not int version || reader.CheckVersionAndInstance(record, version, info.ExpectedInstance);
    }

    private void ReportOnce(ushort type, long offset)
    {
        ulong[] reported = _reported ??= new ulong[ushort.MaxValue / 64 + 1];
        ulong bit = 1UL << (type & 63);
        ref ulong word = ref reported[type >> 6];
        if ((word & bit) != 0)
        {
            return;
        }

        word |= bit;
        _reportedTypes++;
        if (!_reporter.IsEnabled(DiagnosticDescriptors.UnknownOrMisplacedRecordPreserved))
        {
            return;
        }

        _reporter.Report(
            DiagnosticDescriptors.UnknownOrMisplacedRecordPreserved,
            new DiagnosticLocation(PartName: _partName, ByteOffset: offset),
            default,
            type.ToString("X4", CultureInfo.InvariantCulture));
    }
}
