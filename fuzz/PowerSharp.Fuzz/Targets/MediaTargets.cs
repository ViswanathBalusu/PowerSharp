// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>A WebVTT caption file (spec 15 section 6.4), with the plain text of its cues.</summary>
internal sealed class WebVttTarget : IFuzzTarget
{
    public string Name => "webvtt";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Encoding.UTF8.GetBytes("WEBVTT\n\nREGION\nid:a width:40% lines:3 regionanchor:0%,100% scroll:up\n\nSTYLE\n::cue { color: red }\n\nNOTE x\n\n1\n00:00.000 --> 01:02:03.004 line:-1,start position:10% size:50% align:left region:a\n<v A><i>Hi &amp; bye</i></v> <00:00.500><ruby>a<rt>b</rt></ruby>\n"),
    ];

    public IReadOnlyList<string> Dictionary { get; } = ["WEBVTT", "-->", "\n\n", "NOTE", "STYLE", "REGION", "00:00.000", "&amp;", "<v ", "line:", "position:", "%", ",", ":"];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        WebVttDocument document = WebVttParser.Parse(input);
        string text = document.GetPlainText();
        return new FuzzRunResult(document.Cues.Count, document.IsValid ? TextInput.Ok : "invalid", $"{document.Cues.Count}|{document.Errors.Count}|{text.Length}");
    }
}

/// <summary>A SubRip file that is converted to WebVTT (FR-MED-064); what is converted must be valid WebVTT.</summary>
internal sealed class SubRipTarget : IFuzzTarget
{
    public string Name => "subrip";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
        [Encoding.UTF8.GetBytes("1\n00:00:01,500 --> 00:00:04,000 X1:1\n<font color=red><i>Hi</i></font> {\\an8}a < b & c\n\n2\n00:00:05.2 --> 00:00:06.25\nx\n")];

    public IReadOnlyList<string> Dictionary { get; } = ["-->", "\n\n", "00:00:00,000", "<i>", "</i>", "{\\", "}", "<", "&"];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        byte[] converted;
        try
        {
            converted = SrtConverter.Convert(input);
        }
        catch (ArgumentException)
        {
            return new FuzzRunResult(0, "refused", "refused");
        }

        WebVttDocument document = WebVttParser.Parse(converted);
        if (!document.IsValid)
        {
            throw new InvalidOperationException("The converted file is not valid WebVTT.");
        }

        return new FuzzRunResult(document.Cues.Count, TextInput.Ok, Convert.ToHexString(converted));
    }
}

/// <summary>The headers of audio and video containers (spec 15 section 6.2); probing must not throw and stays within its read budget.</summary>
internal sealed class MediaProbeTarget : IFuzzTarget
{
    public string Name => "media-probe";

    public FuzzInputFormat InputFormat => FuzzInputFormat.BinaryRecords;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        // A movie header and one video track with its sample description and time table.
        Box("moov", Box("mvhd", new byte[12], [0, 0, 3, 0xE8, 0, 0, 0x13, 0x88], new byte[80]), VideoTrack()),

        // RIFF WAVE and AVI.
        (byte[])[.. "RIFF"u8, 38, 0, 0, 0, .. "WAVEfmt "u8, 16, 0, 0, 0, 1, 0, 2, 0, 0x40, 0x1F, 0, 0, 0, 0x7D, 0, 0, 4, 0, 16, 0, .. "data"u8, 2, 0, 0, 0, 1, 2],
        (byte[])[.. "RIFF"u8, 84, 0, 0, 0, .. "AVI LIST"u8, 72, 0, 0, 0, .. "hdrlavih"u8, 56, 0, 0, 0, .. new byte[56]],

        // An ASF header object with a stream properties object of an audio stream.
        (byte[])
        [
            .. new Guid("75B22630-668E-11CF-A6D9-00AA0062CE6C").ToByteArray(), 126, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 1, 2,
            .. new Guid("B7DC0791-A9B7-11CF-8EE6-00C00C205365").ToByteArray(), 96, 0, 0, 0, 0, 0, 0, 0,
            .. new Guid("F8699E40-5B4D-11CF-A8FD-00805F5C442B").ToByteArray(), .. new byte[38], 1, 0, 2, 0, 0x40, 0x1F, 0, 0, 0, 0x7D, 0, 0, 4, 0, 16, 0, 0, 0,
        ],

        // An ID3 tag and a frame header with a Xing header.
        (byte[])[.. "ID3"u8, 4, 0, 0, 0, 0, 0, 2, 0, 0, 0xFF, 0xFB, 0x90, 0x00, .. new byte[32], .. "Xing"u8, 0, 0, 0, 1, 0, 0, 0, 9, .. new byte[8]],
    ];

    public IReadOnlyList<string> Dictionary { get; } = ["ftyp", "moov", "trak", "mdia", "minf", "stbl", "stsd", "stts", "mvhd", "tkhd", "RIFF", "LIST", "strh", "strf", "vids", "auds", "ID3", "Xing", "VBRI", "TAG"];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        MediaProbeInfo info = MediaProbe.Read(stream, scope.Cancellation);
        return new FuzzRunResult(info.Duration is null && info.VideoCodec is null && info.AudioCodec is null ? 0 : 1, info.IsPartial ? "partial" : TextInput.Ok, info.ToString());
    }

    private static byte[] VideoTrack()
    {
        byte[] description = Box("stsd", [0, 0, 0, 0, 0, 0, 0, 1], Box("avc1", new byte[70]));
        byte[] times = Box("stts", [0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 5, 0, 0, 1, 0]);
        byte[] information = Box("minf", Box("stbl", description, times));
        byte[] media = Box("mdia", Box("mdhd", new byte[24]), Box("hdlr", new byte[8], "vide"u8.ToArray()), information);
        return Box("trak", Box("tkhd", new byte[84]), media);
    }

    private static byte[] Box(string type, params byte[][] content)
    {
        byte[] data = [.. content.SelectMany(static part => part)];
        byte[] box = new byte[data.Length + 8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(box, box.Length);
        Encoding.ASCII.GetBytes(type, box.AsSpan(4));
        data.CopyTo(box, 8);
        return box;
    }
}

/// <summary>The <c>\1CompObj</c> stream of an embedded object (spec 15 FR-MED-111).</summary>
internal sealed class CompObjTarget : IFuzzTarget
{
    public string Name => "ole-compobj";

    public FuzzInputFormat InputFormat => FuzzInputFormat.BinaryRecords;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
        [(byte[])[.. new byte[28], 2, 0, 0, 0, 0x41, 0, 2, 0, 0, 0, 0x42, 0, 2, 0, 0, 0, 0x43, 0, 0xF4, 0x39, 0xB2, 0x71, 4, 0, 0, 0, 0x44, 0, 0, 0]];

    public IReadOnlyList<string> Dictionary { get; } = ["\u00F4\u0039\u00B2\u0071", "\u00FF\u00FF\u00FF\u00FF", "\0\0\0"];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        var read = CompObjStream.Read(stream);
        return new FuzzRunResult(read is null ? 0 : 1, read is null ? "refused" : TextInput.Ok, read?.ToString() ?? string.Empty);
    }
}

/// <summary>The compound file of an embedded object: directory, <c>\1CompObj</c>, the <c>Package</c> layout and the file name that is offered (spec 15 FR-MED-111 to FR-MED-113).</summary>
internal sealed class OleEmbeddedTarget : IFuzzTarget
{
    public string Name => "ole-embedded";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Cfb;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [PackageObjectWriter.Write("notes.txt", "hello"u8)];

    public IReadOnlyList<string> Dictionary { get; } = [];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        using var content = new MemoryStream(input.ToArray(), writable: false);
        using CompoundFile? file = OleEmbeddedData.TryOpen(content);
        if (file is null)
        {
            return new FuzzRunResult(0, "refused", "refused");
        }

        string digest = string.Empty;
        try
        {
            if (file.Root.GetStream(CompObjStream.Name) is { } compObj)
            {
                using Stream stream = compObj.OpenRead();
                digest = CompObjStream.Read(stream)?.ToString() ?? string.Empty;
            }

            if (file.Root.GetStream(Ole10NativeStream.Name) is { } native)
            {
                using Stream stream = native.OpenRead();
                OlePackageInfo? package = Ole10NativeStream.Read(stream, out long offset);
                digest += $"|{NativeDataExtractor.Sanitize(package?.Label)}|{package?.DataLength}|{offset}";
            }
        }
        catch (PowerSharpException exception)
        {
            return new FuzzRunResult(0, "damaged", exception.GetType().Name);
        }

        return new FuzzRunResult(file.Root.Entries.Count, TextInput.Ok, digest);
    }
}
