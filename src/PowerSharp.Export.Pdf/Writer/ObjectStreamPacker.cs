// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>Whether the file uses object streams and a cross-reference stream, and if not, why not (spec 27 section 6.1).</summary>
internal enum ObjectStreamDecision
{
    /// <summary>Object streams and the cross-reference stream are used.</summary>
    Enabled,

    /// <summary>The option <c>ObjectStreams</c> is false; nothing is adjusted, so nothing is reported.</summary>
    DisabledByOption,

    /// <summary>The PDF version is below 1.5, which has neither construct; the option is overridden and reported with <c>PS2702</c>.</summary>
    DisabledByVersion,

    /// <summary>The profile is PDF/A-1, which forbids both (FR-PDF-291); the option is overridden and reported with <c>PS2702</c>.</summary>
    DisabledByPdfA1,
}

/// <summary>An object that must stay a top-level indirect object and never enter an object stream (FR-PDF-027).</summary>
internal enum ObjectStreamExclusion
{
    /// <summary>The object may be packed.</summary>
    None,

    /// <summary>The encryption dictionary: a reader needs it before it can decrypt the object stream that would hold it.</summary>
    EncryptionDictionary,

    /// <summary>The signature dictionary, whose <c>/Contents</c> placeholder is patched at a known file offset (section 6.16).</summary>
    SignatureDictionary,

    /// <summary>The signature field (the widget annotation of the signature).</summary>
    SignatureField,
}

/// <summary>
/// Packs non-stream objects into object streams (ISO 32000-2 section 7.5.7, spec 27 FR-PDF-027, FR-PDF-028, FR-PDF-393): the objects of a
/// body that the caller writes through <see cref="BeginObject"/> are collected, up to <see cref="MaxObjectsPerStream"/> of them, and written
/// as one <c>/Type /ObjStm</c> stream as soon as the group is full or at <see cref="Flush"/>.
/// </summary>
/// <remarks>
/// <para>
/// The packer is the single door for objects that are not streams. When it is not <see cref="Enabled"/> (the profile has no object
/// streams, <see cref="Decide"/>), or when the caller names an <see cref="ObjectStreamExclusion"/>, <see cref="BeginObject"/> opens a
/// plain top-level object on the <see cref="PdfObjectWriter"/> instead, so the call site is the same in both modes. Streams are written
/// with <see cref="PdfStreamWriter"/> directly and never enter an object stream.
/// </para>
/// <para>
/// A packed object is held as bytes in a pooled buffer, so a body is serialized once, in order of submission (the interpretation of
/// "allocation order" in FR-PDF-028 that the writer pipeline needs: it hands objects over in the order in which it finishes them). The
/// object number of an object stream is allocated when the stream is written, so it follows the objects it holds. The stream is Flate
/// compressed at the level of the <see cref="PdfStreamWriter"/> whatever the content streams use (FR-PDF-393) and is encrypted as a whole
/// by the encryption hook; the objects inside are not encrypted one by one (FR-PDF-371). The writer does not read the stream back, so the
/// cross-reference stream (<see cref="CrossReferenceStream"/>) gets the place of every packed object from <see cref="TryGetLocation"/>.
/// </para>
/// <para>An instance is not thread-safe. If a body throws while it is written, the packer is left with a partial body and must be discarded.</para>
/// </remarks>
internal sealed class ObjectStreamPacker : IDisposable
{
    /// <summary>The most objects that one object stream may be set to hold (IR-PDF-002).</summary>
    public const int MaxAllowedObjectsPerStream = 1000;

    /// <summary>The number of objects per stream when the options do not say (spec 27 section 3.4).</summary>
    public const int DefaultObjectsPerStream = 100;

    private const int InitialBufferCapacity = 4096;

    private static readonly Action<PdfValueWriter, (int Count, int First)> s_writeStreamEntries = static (values, state) =>
    {
        values.WriteName("Type"u8);
        values.WriteName("ObjStm"u8);
        values.WriteName("N"u8);
        values.WriteInteger(state.Count);
        values.WriteName("First"u8);
        values.WriteInteger(state.First);
    };

    private readonly PdfObjectWriter _objects;
    private readonly PdfStreamWriter _streams;
    private readonly PooledBufferWriter _bodies = new(InitialBufferCapacity);
    private readonly PdfValueWriter _bodyValues;
    private readonly PooledBufferWriter _assembled = new(InitialBufferCapacity);
    private readonly List<int> _pendingNumbers = [];
    private readonly List<int> _pendingOffsets = [];
    private readonly Dictionary<int, PackedLocation> _locations = [];
    private int _openNumber;
    private bool _openIsTopLevel;
    private int _openBodyStart;
    private int _streamCount;

    /// <summary>Creates a packer.</summary>
    /// <param name="objects">The object layer; objects that stay top level and the object streams are written through it.</param>
    /// <param name="streams">The stream writer over the same object layer, which compresses, frames and encrypts the object streams.</param>
    /// <param name="maxObjectsPerStream"><c>MaxObjectsPerObjectStream</c>: 1 to <see cref="MaxAllowedObjectsPerStream"/>.</param>
    /// <param name="enabled">Whether objects are packed; <see langword="false"/> makes every object a plain top-level object.</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> or <paramref name="streams"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxObjectsPerStream"/> is outside 1 to <see cref="MaxAllowedObjectsPerStream"/>.</exception>
    public ObjectStreamPacker(PdfObjectWriter objects, PdfStreamWriter streams, int maxObjectsPerStream = DefaultObjectsPerStream, bool enabled = true)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxObjectsPerStream, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxObjectsPerStream, MaxAllowedObjectsPerStream);
        _objects = objects;
        _streams = streams;
        MaxObjectsPerStream = maxObjectsPerStream;
        Enabled = enabled;
        _bodyValues = new PdfValueWriter(_bodies) { Observer = objects.Values.Observer, MaxTextStringBytes = objects.Values.MaxTextStringBytes };
    }

    /// <summary>Gets a value that tells whether objects are packed.</summary>
    public bool Enabled { get; }

    /// <summary>Gets the most objects that one object stream holds.</summary>
    public int MaxObjectsPerStream { get; }

    /// <summary>Gets the number of objects that wait for the next object stream.</summary>
    public int PendingCount => _pendingNumbers.Count;

    /// <summary>Gets the number of object streams written so far.</summary>
    public int StreamCount => _streamCount;

    /// <summary>Gets the number of text strings of packed objects that were cut to the limit of the profile.</summary>
    public int ClampedStringCount => _bodyValues.ClampedStringCount;

    /// <summary>
    /// Decides whether a file uses object streams and a cross-reference stream: only for PDF 1.5 and later, never for PDF/A-1, and only when
    /// the option asks for it (FR-PDF-026, FR-PDF-291).
    /// </summary>
    /// <param name="major">The major version of the file: 1 or 2.</param>
    /// <param name="minor">The minor version of the file.</param>
    /// <param name="optionEnabled">The option <c>ObjectStreams</c>.</param>
    /// <param name="pdfA1">Whether the profile is PDF/A-1.</param>
    /// <returns>The decision; the reason tells the profile resolution whether to report <c>PS2702</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A version number is negative.</exception>
    public static ObjectStreamDecision Decide(int major, int minor, bool optionEnabled, bool pdfA1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(major);
        ArgumentOutOfRangeException.ThrowIfNegative(minor);
        if (!optionEnabled)
        {
            return ObjectStreamDecision.DisabledByOption;
        }

        if (pdfA1)
        {
            return ObjectStreamDecision.DisabledByPdfA1;
        }

        bool supported = major > 1 || (major == 1 && minor >= 5);
        return supported ? ObjectStreamDecision.Enabled : ObjectStreamDecision.DisabledByVersion;
    }

    /// <summary>Tells whether an object is packed or waits in the pending group.</summary>
    /// <param name="objectNumber">An object number.</param>
    /// <returns><see langword="true"/> when the object does not have a top-level offset of its own.</returns>
    public bool IsPacked(int objectNumber)
    {
        return _locations.ContainsKey(objectNumber);
    }

    /// <summary>Gets the place of a packed object that is already in a written object stream, for the cross-reference stream.</summary>
    /// <param name="objectNumber">An object number.</param>
    /// <param name="streamObjectNumber">The number of the object stream that holds it.</param>
    /// <param name="index">The zero-based index of the object inside that stream.</param>
    /// <returns><see langword="false"/> when the object is not packed, or still waits for its object stream.</returns>
    public bool TryGetLocation(int objectNumber, out int streamObjectNumber, out int index)
    {
        if (_locations.TryGetValue(objectNumber, out PackedLocation location) && location.StreamObjectNumber != 0)
        {
            streamObjectNumber = location.StreamObjectNumber;
            index = location.Index;
            return true;
        }

        streamObjectNumber = 0;
        index = 0;
        return false;
    }

    /// <summary>
    /// Starts an indirect object that is not a stream. A packed object's body is written to the returned writer and is not framed with
    /// <c>obj</c> and <c>endobj</c>; an excluded object, or any object when the packer is not <see cref="Enabled"/>, is a top-level object
    /// framed as <see cref="PdfObjectWriter.BeginObject"/> does.
    /// </summary>
    /// <param name="objectNumber">An allocated number that is not written yet.</param>
    /// <param name="exclusion">Names the reason when the object must stay top level; <see cref="ObjectStreamExclusion.None"/> otherwise.</param>
    /// <returns>The writer for the body; write one value, usually a dictionary or an array.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="objectNumber"/> is not an allocated number, or <paramref name="exclusion"/> is not a defined value.</exception>
    /// <exception cref="InvalidOperationException">An object is open, or the object is written or packed already.</exception>
    public PdfValueWriter BeginObject(int objectNumber, ObjectStreamExclusion exclusion = ObjectStreamExclusion.None)
    {
        if (!Enum.IsDefined(exclusion))
        {
            throw new ArgumentOutOfRangeException(nameof(exclusion), exclusion, "The exclusion is not defined.");
        }

        if (_openNumber != 0)
        {
            throw new InvalidOperationException("Object " + _openNumber.ToString(CultureInfo.InvariantCulture) + " is still open.");
        }

        if (!Enabled || exclusion != ObjectStreamExclusion.None)
        {
            // The strings of the encryption dictionary are never encrypted: the reader needs them to derive the keys (FR-PDF-371).
            PdfValueWriter topLevel = _objects.BeginObject(objectNumber, exclusion != ObjectStreamExclusion.EncryptionDictionary);
            _openNumber = objectNumber;
            _openIsTopLevel = true;
            return topLevel;
        }

        if (_objects.OpenObjectNumber != 0)
        {
            throw new InvalidOperationException("Object " + _objects.OpenObjectNumber.ToString(CultureInfo.InvariantCulture) + " is still open.");
        }

        // IsWritten also rejects a number that is not allocated.
        if (_objects.IsWritten(objectNumber) || _locations.ContainsKey(objectNumber))
        {
            throw new InvalidOperationException("Object " + objectNumber.ToString(CultureInfo.InvariantCulture) + " is written already.");
        }

        _openNumber = objectNumber;
        _openIsTopLevel = false;
        _openBodyStart = _bodies.WrittenCount;
        return _bodyValues;
    }

    /// <summary>
    /// Ends the open object. A packed object joins the pending group, and when that makes <see cref="MaxObjectsPerStream"/> objects the
    /// object stream is written at once (FR-PDF-028).
    /// </summary>
    /// <exception cref="InvalidOperationException">No object is open, an array or dictionary of the body is still open, or a packed body is empty.</exception>
    public void EndObject()
    {
        if (_openNumber == 0)
        {
            throw new InvalidOperationException("No object is open.");
        }

        if (_openIsTopLevel)
        {
            _objects.EndObject();
            _openNumber = 0;
            return;
        }

        _bodyValues.WriteLineFeed();
        if (_bodies.WrittenCount - _openBodyStart <= 1)
        {
            throw new InvalidOperationException("Object " + _openNumber.ToString(CultureInfo.InvariantCulture) + " has no body.");
        }

        _locations.Add(_openNumber, new PackedLocation(0, _pendingNumbers.Count));
        _pendingNumbers.Add(_openNumber);
        _pendingOffsets.Add(_openBodyStart);
        _openNumber = 0;
        if (_pendingNumbers.Count >= MaxObjectsPerStream)
        {
            Flush();
        }
    }

    /// <summary>
    /// Writes the pending group as an object stream, if there is one: <c>EndDocument</c> calls this before the cross-reference stream
    /// (FR-PDF-028). The stream gets the next object number.
    /// </summary>
    /// <exception cref="InvalidOperationException">An object is open.</exception>
    public void Flush()
    {
        if (_openNumber != 0)
        {
            throw new InvalidOperationException("Object " + _openNumber.ToString(CultureInfo.InvariantCulture) + " is still open.");
        }

        int count = _pendingNumbers.Count;
        if (count == 0)
        {
            return;
        }

        // Data: "number offset" pairs, one per line, then the bodies; each offset is relative to the first body (/First).
        _assembled.Reset();
        for (int index = 0; index < count; index++)
        {
            AppendInteger(_assembled, _pendingNumbers[index], (byte)' ');
            AppendInteger(_assembled, _pendingOffsets[index], (byte)'\n');
        }

        int first = _assembled.WrittenCount;
        ReadOnlySpan<byte> bodies = _bodies.WrittenSpan;
        bodies.CopyTo(_assembled.GetSpan(bodies.Length));
        _assembled.Advance(bodies.Length);

        int streamNumber = _objects.AllocateObjectNumber();
        _ = _streams.Write(streamNumber, _assembled.WrittenSpan, PdfStreamFilter.Flate, (count, first), s_writeStreamEntries, encrypt: true);
        _streamCount++;

        for (int index = 0; index < count; index++)
        {
            _locations[_pendingNumbers[index]] = new PackedLocation(streamNumber, index);
        }

        _pendingNumbers.Clear();
        _pendingOffsets.Clear();
        _bodies.Reset();
        _assembled.Reset();
    }

    /// <summary>Returns the buffers to the pool without writing the pending group; disposing twice is allowed.</summary>
    public void Dispose()
    {
        _bodies.Dispose();
        _assembled.Dispose();
    }

    private static void AppendInteger(PooledBufferWriter destination, int value, byte separator)
    {
        Span<byte> span = destination.GetSpan(12);
        _ = value.TryFormat(span, out int digits, default, CultureInfo.InvariantCulture);
        span[digits] = separator;
        destination.Advance(digits + 1);
    }

    private readonly record struct PackedLocation(int StreamObjectNumber, int Index);
}
