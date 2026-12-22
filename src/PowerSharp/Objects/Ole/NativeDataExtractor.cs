// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PowerSharp.Packaging.Cfb;

namespace PowerSharp.Objects;

/// <summary>Finds the original file of embedded data (spec 15 section 6.7, FR-MED-113) and gives it a name that is safe to offer. The data is only copied, never run.</summary>
internal static partial class NativeDataExtractor
{
    private const int MaxNameLength = 255;

    internal static Stream Open(OleEmbeddedData data, OleObjectInfo info, Presentation home)
    {
        Stream content = home.Blobs.Get(data.Data).OpenRead();
        string? streamName = info.Package is not null ? Ole10NativeStream.Name : FindNativeStream(data, info)?.Stream;
        if (!info.IsValid || streamName is null)
        {
            return content;
        }

        CompoundFile? file = OleEmbeddedData.TryOpen(content);
        if (file?.Root.GetStream(streamName) is not { } entry)
        {
            file?.Dispose();
            content.Position = 0;
            return content;
        }

        Stream stream = entry.OpenRead();
        long start = info.Package is null ? 0 : info.PackageDataOffset;
        long length = info.Package?.DataLength ?? stream.Length;
        return new WindowStream(stream, start, length, file, content);
    }

    internal static string GetFileName(OleEmbeddedData data, OleObjectInfo info)
    {
        if (info.Package is { } package)
        {
            return Sanitize(package.Label);
        }

        string extension = data.SignatureKind == OleDataKind.OoxmlPackage ? OoxmlEmbedding.ExtensionOf(data.ContentType) ?? data.Extension ?? "bin"
            : !info.IsValid ? "bin"
            : FindNativeStream(data, info)?.Extension ?? (s_storageDocuments.GetValueOrDefault(ProgIdOf(data, info) ?? string.Empty) ?? "bin");
        string name = Sanitize(data.ObjectName);
        string suffix = "." + Sanitize(extension);
        return name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? name : name[..Math.Min(name.Length, MaxNameLength - suffix.Length)] + suffix;
    }

    /// <summary>Makes a file name of text of a document: the part behind the last separator, without control, format and reserved characters.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The name; <c>object</c> when nothing is left.</returns>
    internal static string Sanitize(string? text)
    {
        ReadOnlySpan<char> name = text.AsSpan();
        name = name[(name.LastIndexOfAny('/', '\\') + 1)..];
        var result = new StringBuilder();
        foreach (char value in name)
        {
            UnicodeCategory category = char.GetUnicodeCategory(value);
            if (category is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) && !"<>:\"|?*".Contains(value, StringComparison.Ordinal))
            {
                _ = result.Append(value);
            }

            if (result.Length == MaxNameLength)
            {
                break;
            }
        }

        string clean = result.ToString().Trim().Trim('.').Trim();
        return clean.Length > 0 ? clean : "object";
    }

    private static string? ProgIdOf(OleEmbeddedData data, OleObjectInfo info)
    {
        return data.ProgId is { Length: > 0 } progId ? progId : info.CompObj?.ProgId;
    }

    private static (string Stream, string Extension)? FindNativeStream(OleEmbeddedData data, OleObjectInfo info)
    {
        if (ProgIdOf(data, info) is { } progId)
        {
            foreach ((string known, string stream, string extension) in s_nativeStreams)
            {
                if (progId.StartsWith(known, StringComparison.OrdinalIgnoreCase) && (progId.Length == known.Length || progId[known.Length] == '.'))
                {
                    return (stream, extension);
                }
            }
        }

        return null;
    }

    // A part of a stream, which owns what it reads from.
    private sealed class WindowStream(Stream inner, long start, long length, IDisposable file, IDisposable content) : Stream
    {
        private long _position;

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => length;

        public override long Position
        {
            get => _position;
            set
            {
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                _position = value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            int count = (int)Math.Min(buffer.Length, Math.Max(length - _position, 0));
            if (count == 0)
            {
                return 0;
            }

            inner.Position = start + _position;
            int read = inner.Read(buffer[..count]);
            _position += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            Position = offset + (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? _position : length);
            return _position;
        }

        public override void Flush()
        {
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
                file.Dispose();
                content.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
