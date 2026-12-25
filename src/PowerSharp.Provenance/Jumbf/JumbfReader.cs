// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Unicode;

namespace PowerSharp.Provenance.Jumbf;

/// <summary>
/// Parses JUMBF boxes (ISO/IEC 19566-5) from untrusted bytes. Every length is checked against the data that is
/// really there, nesting and size are bounded by <see cref="JumbfReaderOptions"/>, and malformed input is reported
/// as a result, not as a crash.
/// </summary>
public static class JumbfReader
{
    private const int UuidLength = 16;
    private const int ShortHeaderLength = 8;
    private const int ExtendedHeaderLength = 16;

    /// <summary>Parses a sequence of top-level boxes (for example the content of a <c>.c2pa</c> sidecar file).</summary>
    /// <param name="data">The bytes. The returned boxes reference this memory.</param>
    /// <param name="options">The limits, or <see langword="null"/> for <see cref="JumbfReaderOptions.Default"/>.</param>
    /// <param name="boxes">The parsed top-level boxes when the method returns <see langword="true"/>; otherwise empty.</param>
    /// <param name="error">A message with the byte offset of the problem when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when all of <paramref name="data"/> is a well-formed box sequence within the limits.</returns>
    public static bool TryRead(
        ReadOnlyMemory<byte> data,
        JumbfReaderOptions? options,
        out IReadOnlyList<JumbfBox> boxes,
        [NotNullWhen(false)] out string? error)
    {
        options ??= JumbfReaderOptions.Default;
        boxes = [];
        if (data.Length > options.MaxSize)
        {
            error = string.Create(CultureInfo.InvariantCulture, $"The input is {data.Length} bytes; the limit is {options.MaxSize}.");
            return false;
        }

        Parser parser = new(options);
        List<JumbfBox> result = [];
        if (!parser.TryParseSequence(data, 0, 1, result))
        {
            error = parser.Error ?? "The JUMBF data is malformed.";
            return false;
        }

        boxes = result;
        error = null;
        return true;
    }

    /// <summary>Parses a sequence of top-level boxes and throws when the data is malformed.</summary>
    /// <param name="data">The bytes. The returned boxes reference this memory.</param>
    /// <param name="options">The limits, or <see langword="null"/> for <see cref="JumbfReaderOptions.Default"/>.</param>
    /// <returns>The top-level boxes.</returns>
    /// <exception cref="FormatException">The data is malformed or exceeds a limit.</exception>
    public static IReadOnlyList<JumbfBox> Read(ReadOnlyMemory<byte> data, JumbfReaderOptions? options = null)
    {
        if (!TryRead(data, options, out IReadOnlyList<JumbfBox> boxes, out string? error))
        {
            throw new FormatException(error);
        }

        return boxes;
    }

    /// <summary>Parses data that must hold exactly one top-level box.</summary>
    /// <param name="data">The bytes. The returned box references this memory.</param>
    /// <param name="options">The limits, or <see langword="null"/> for <see cref="JumbfReaderOptions.Default"/>.</param>
    /// <returns>The single top-level box.</returns>
    /// <exception cref="FormatException">The data is malformed, exceeds a limit, or does not hold exactly one box.</exception>
    public static JumbfBox ReadSingle(ReadOnlyMemory<byte> data, JumbfReaderOptions? options = null)
    {
        IReadOnlyList<JumbfBox> boxes = Read(data, options);
        return boxes.Count == 1
            ? boxes[0]
            : throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"Expected one top-level box, found {boxes.Count}."));
    }

    private sealed class Parser
    {
        private readonly JumbfReaderOptions _options;
        private readonly int _maxDepth;
        private int _boxCount;

        public Parser(JumbfReaderOptions options)
        {
            _options = options;
            _maxDepth = Math.Min(options.MaxNestingDepth, JumbfReaderOptions.HardMaxNestingDepth);
        }

        public string? Error { get; private set; }

        /// <summary>Parses boxes until the region is used up. <paramref name="origin"/> is the offset of the region in the input.</summary>
        public bool TryParseSequence(ReadOnlyMemory<byte> region, int origin, int depth, List<JumbfBox> result)
        {
            int position = 0;
            while (position < region.Length)
            {
                if (!TryParseBox(region, origin, position, depth, out JumbfBox? box, out int consumed))
                {
                    return false;
                }

                result.Add(box);
                position += consumed;
            }

            return true;
        }

        private bool TryParseBox(ReadOnlyMemory<byte> region, int origin, int position, int depth, [NotNullWhen(true)] out JumbfBox? box, out int consumed)
        {
            box = null;
            consumed = 0;
            int at = origin + position;
            if (depth > _maxDepth)
            {
                return Fail(at, "Boxes nest deeper than the limit of " + _maxDepth.ToString(CultureInfo.InvariantCulture) + ".");
            }

            if (++_boxCount > _options.MaxBoxCount)
            {
                return Fail(at, "The input holds more boxes than the limit of " + _options.MaxBoxCount.ToString(CultureInfo.InvariantCulture) + ".");
            }

            ReadOnlySpan<byte> span = region.Span;
            int remaining = span.Length - position;
            if (remaining < ShortHeaderLength)
            {
                return Fail(at, "Truncated box header.");
            }

            uint lbox = BinaryPrimitives.ReadUInt32BigEndian(span[position..]);
            uint type = BinaryPrimitives.ReadUInt32BigEndian(span[(position + 4)..]);
            int headerLength = ShortHeaderLength;
            ulong length;
            if (lbox == 0)
            {
                // LBox 0: the box runs to the end of the enclosing data and must be the last box there.
                length = (ulong)remaining;
            }
            else if (lbox == 1)
            {
                if (remaining < ExtendedHeaderLength)
                {
                    return Fail(at, "Truncated extended box header.");
                }

                length = BinaryPrimitives.ReadUInt64BigEndian(span[(position + 8)..]);
                headerLength = ExtendedHeaderLength;
                if (length < ExtendedHeaderLength)
                {
                    return Fail(at, "The extended box length is smaller than the extended header.");
                }
            }
            else
            {
                if (lbox < ShortHeaderLength)
                {
                    return Fail(at, "The box length is smaller than the box header.");
                }

                length = lbox;
            }

            if (length > (ulong)remaining)
            {
                return Fail(at, "The box length exceeds the available data.");
            }

            int payloadStart = position + headerLength;
            int payloadLength = (int)length - headerLength;
            ReadOnlyMemory<byte> payload = region.Slice(payloadStart, payloadLength);
            int payloadOrigin = origin + payloadStart;

            if (type == JumbfBoxTypes.Superbox)
            {
                if (!TryParseSuperbox(payload, payloadOrigin, depth, out JumbfBox? superbox))
                {
                    return false;
                }

                box = superbox;
            }
            else if (type == JumbfBoxTypes.Description)
            {
                return Fail(at, "A description box is only valid as the first box of a superbox.");
            }
            else
            {
                box = JumbfBox.FromParsedContent(type, payload);
            }

            consumed = (int)length;
            return true;
        }

        private bool TryParseSuperbox(ReadOnlyMemory<byte> payload, int origin, int depth, [NotNullWhen(true)] out JumbfBox? superbox)
        {
            superbox = null;
            ReadOnlySpan<byte> span = payload.Span;
            if (span.Length < ShortHeaderLength)
            {
                return Fail(origin, "A superbox must start with a description box.");
            }

            // The description box is the first box. Parse its header with the same bounds checks as any box.
            uint lbox = BinaryPrimitives.ReadUInt32BigEndian(span);
            uint type = BinaryPrimitives.ReadUInt32BigEndian(span[4..]);
            if (type != JumbfBoxTypes.Description)
            {
                return Fail(origin, "A superbox must start with a description box.");
            }

            if (++_boxCount > _options.MaxBoxCount)
            {
                return Fail(origin, "The input holds more boxes than the limit of " + _options.MaxBoxCount.ToString(CultureInfo.InvariantCulture) + ".");
            }

            int headerLength = ShortHeaderLength;
            ulong length;
            if (lbox == 0)
            {
                length = (ulong)span.Length;
            }
            else if (lbox == 1)
            {
                if (span.Length < ExtendedHeaderLength)
                {
                    return Fail(origin, "Truncated extended description box header.");
                }

                length = BinaryPrimitives.ReadUInt64BigEndian(span[8..]);
                headerLength = ExtendedHeaderLength;
                if (length < ExtendedHeaderLength)
                {
                    return Fail(origin, "The extended description box length is smaller than its header.");
                }
            }
            else
            {
                if (lbox < ShortHeaderLength)
                {
                    return Fail(origin, "The description box length is smaller than its header.");
                }

                length = lbox;
            }

            if (length > (ulong)span.Length)
            {
                return Fail(origin, "The description box length exceeds its superbox.");
            }

            if (!TryParseDescription(payload.Slice(headerLength, (int)length - headerLength), origin + headerLength, depth, out JumbfDescription? description))
            {
                return false;
            }

            int contentStart = (int)length;
            List<JumbfBox> children = [];
            if (!TryParseSequence(payload[contentStart..], origin + contentStart, depth + 1, children))
            {
                return false;
            }

            superbox = JumbfBox.FromParsedSuperbox(description, [.. children], payload);
            return true;
        }

        private bool TryParseDescription(ReadOnlyMemory<byte> payload, int origin, int depth, [NotNullWhen(true)] out JumbfDescription? description)
        {
            description = null;
            ReadOnlySpan<byte> span = payload.Span;
            if (span.Length < UuidLength + 1)
            {
                return Fail(origin, "The description box is shorter than its UUID and toggles.");
            }

            Guid typeUuid = new(span[..UuidLength], bigEndian: true);
            byte toggles = span[UuidLength];
            if ((toggles & JumbfDescription.ReservedToggles) != 0)
            {
                return Fail(origin + UuidLength, "The description box sets reserved toggle bits.");
            }

            int position = UuidLength + 1;
            string? label = null;
            if ((toggles & JumbfDescription.LabelToggle) != 0)
            {
                int end = span[position..].IndexOf((byte)0);
                if (end < 0)
                {
                    return Fail(origin + position, "The label is not null-terminated within the description box.");
                }

                ReadOnlySpan<byte> labelBytes = span.Slice(position, end);
                if (!Utf8.IsValid(labelBytes))
                {
                    return Fail(origin + position, "The label is not valid UTF-8.");
                }

                label = Encoding.UTF8.GetString(labelBytes);
                position += end + 1;
            }

            uint? id = null;
            if ((toggles & JumbfDescription.IdToggle) != 0)
            {
                if (span.Length - position < 4)
                {
                    return Fail(origin + position, "The description box is truncated before its ID.");
                }

                id = BinaryPrimitives.ReadUInt32BigEndian(span[position..]);
                position += 4;
            }

            ReadOnlySpan<byte> sha256 = default;
            if ((toggles & JumbfDescription.Sha256Toggle) != 0)
            {
                if (span.Length - position < JumbfDescription.Sha256Length)
                {
                    return Fail(origin + position, "The description box is truncated before its SHA-256 digest.");
                }

                sha256 = span.Slice(position, JumbfDescription.Sha256Length);
                position += JumbfDescription.Sha256Length;
            }

            JumbfBox? privateBox = null;
            if ((toggles & JumbfDescription.PrivateToggle) != 0)
            {
                // The private box is a complete box and takes the rest of the description box.
                ReadOnlyMemory<byte> rest = payload[position..];
                List<JumbfBox> boxes = [];
                if (!TryParseSequence(rest, origin + position, depth + 1, boxes))
                {
                    return false;
                }

                if (boxes.Count != 1)
                {
                    return Fail(origin + position, "The description box must hold exactly one private box.");
                }

                privateBox = boxes[0];
                position = span.Length;
            }

            if (position != span.Length)
            {
                return Fail(origin + position, "The description box has unexpected trailing bytes.");
            }

            description = new JumbfDescription(typeUuid, label, (toggles & JumbfDescription.RequestableToggle) != 0, id, sha256, privateBox);
            return true;
        }

        private bool Fail(int offset, string message)
        {
            Error ??= "JUMBF at byte " + offset.ToString(CultureInfo.InvariantCulture) + ": " + message;
            return false;
        }
    }
}
