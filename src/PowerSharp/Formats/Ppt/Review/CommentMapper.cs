// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Ppt.Review;

/// <summary>
/// Maps the <c>Comment10Container</c> records in the <c>___PPT10</c> tag of a slide to comments (FR-PPT-252). The names of the authors are found by name and
/// initials; the time is the one in the file, which has no time zone.
/// </summary>
internal sealed class CommentMapper
{
    /// <summary>The most characters of the text of a comment ([MS-PPT] 2.5.23: 64000 bytes).</summary>
    internal const int MaxTextCharacters = 32_000;

    private const ushort AuthorInstance = 0;
    private const ushort TextInstance = 1;
    private const ushort InitialsInstance = 2;
    private const int AtomLength = 28;
    private const int IndexAtomLength = 8;
    private const int TimeOffset = 4;
    private const int AnchorOffset = 20;

    private readonly Presentation _presentation;
    private readonly DiagnosticsReporter _reporter;
    private readonly Dictionary<string, int> _colors = new(StringComparer.Ordinal);

    /// <summary>Initializes the mapper with the colors that the presentation gives the authors.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="info">The tags of the presentation.</param>
    /// <param name="presentation">The presentation.</param>
    /// <param name="reporter">The reporter of the load.</param>
    internal CommentMapper(RecordReader reader, DocInfoList info, Presentation presentation, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(reporter);
        _presentation = presentation;
        _reporter = reporter;
        foreach (RecordEntry record in ProgTagMapper.ReadExtension(reader, info, ProgTagMapper.Tag10))
        {
            if (record.Header.Type == (ushort)RecordType.CommentIndex10
                && DocumentReports.TryFindAtom(reader, record, (ushort)RecordType.CommentIndex10Atom, IndexAtomLength, out _, out ReadOnlySequence<byte> body))
            {
                _ = _colors.TryAdd(ReadString(reader, record, AuthorInstance), (int)Math.Min(DocumentReports.ReadUInt32(body, 0), int.MaxValue));
            }
        }
    }

    /// <summary>Adds the comments of a slide.</summary>
    /// <param name="reader">The reader of the slide.</param>
    /// <param name="container">The container of the slide.</param>
    /// <param name="slide">The slide.</param>
    internal void Read(RecordReader reader, in RecordEntry container, Slide slide)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(slide);
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type != (ushort)RecordType.ProgTags || !child.Header.IsContainer)
            {
                continue;
            }

            foreach (RecordEntry record in TextExtensionMapper.ReadTags(reader, child))
            {
                if (record.Header.Type == (ushort)RecordType.Comment10 && record.Header.IsContainer)
                {
                    Add(reader, record, slide);
                }
            }
        }
    }

    private void Add(RecordReader reader, in RecordEntry record, Slide slide)
    {
        DateTimeOffset? created = null;
        Point2D? position = null;
        uint? index = null;
        if (DocumentReports.TryFindAtom(reader, record, (ushort)RecordType.Comment10Atom, AtomLength, out _, out ReadOnlySequence<byte> body))
        {
            Span<byte> atom = stackalloc byte[AtomLength];
            body.Slice(0, AtomLength).CopyTo(atom);
            index = BinaryPrimitives.ReadUInt32LittleEndian(atom);
            created = ReadTime(atom[TimeOffset..AnchorOffset]);
            position = MasterUnits.ToPoint(
                BinaryPrimitives.ReadInt32LittleEndian(atom[AnchorOffset..]), BinaryPrimitives.ReadInt32LittleEndian(atom[(AnchorOffset + 4)..]));
        }

        CommentAuthor author = GetAuthor(ReadString(reader, record, AuthorInstance), ReadString(reader, record, InitialsInstance));
        string text = ReadString(reader, record, TextInstance).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        Comment comment = slide.Comments.AddLoaded(author, text, CommentStorage.Legacy, created, position);
        if (index is { } value && value <= int.MaxValue && author.LegacyIndexes.TryReserve(value))
        {
            comment.LegacyIdx = value;
        }
    }

    private CommentAuthor GetAuthor(string name, string initials)
    {
        CommentAuthorCollection authors = _presentation.CommentAuthors;
        return authors.FindByNameAndInitials(name, initials)
            ?? authors.AddLoaded(name, initials, null, null, null, null, _colors.TryGetValue(name, out int color) ? color : authors.Count);
    }

    private string ReadString(RecordReader reader, in RecordEntry container, ushort instance)
    {
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type == CStringAtom.RecordTypeValue && child.Header.Instance == instance)
            {
                string text = CStringAtom.Read(reader, child, out bool truncated, MaxTextCharacters);
                if (truncated)
                {
                    DocumentReports.Report(_reporter, DiagnosticDescriptors.RecordLengthExceedsItsParent, child.Offset, "comment text cut");
                }

                return text;
            }
        }

        return string.Empty;
    }

    // A SYSTEMTIME: year, month, day of the week, day, hour, minute, second and millisecond.
    private static DateTimeOffset? ReadTime(ReadOnlySpan<byte> time)
    {
        Span<int> parts = stackalloc int[8];
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i] = BinaryPrimitives.ReadUInt16LittleEndian(time[(i * sizeof(ushort))..]);
        }

        bool isValid = parts[0] is >= 1 and <= 9999 && parts[1] is >= 1 and <= 12 && parts[3] >= 1 && parts[3] <= DateTime.DaysInMonth(parts[0], parts[1])
            && parts[4] <= 23 && parts[5] <= 59 && parts[6] <= 59 && parts[7] <= 999;
        return isValid
            ? new DateTimeOffset(parts[0], parts[1], parts[3], parts[4], parts[5], parts[6], parts[7], TimeSpan.Zero)
            : null;
    }
}
