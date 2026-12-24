// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Disclosure;

/// <summary>What <see cref="DigitalSourceTypeWriter.TryWrite"/> did.</summary>
internal enum DigitalSourceTypeOutcome
{
    /// <summary>The file has the mark now.</summary>
    Written,

    /// <summary>The file had the same mark.</summary>
    Unchanged,

    /// <summary>The file has a C2PA manifest, whose hash covers the bytes that would change.</summary>
    Signed,

    /// <summary>The XMP packet would be larger than its container allows.</summary>
    TooLarge,

    /// <summary>The file is no PNG or JPEG file, or it is damaged.</summary>
    Unsupported,
}

/// <summary>
/// Writes the IPTC Digital Source Type into the XMP metadata of a PNG file (an <c>iTXt</c> chunk) or a JPEG file (an <c>APP1</c> segment), as the IPTC Photo Metadata Standard and
/// XMP part 3 say. Every other byte of the file stays, so the pixels cannot change.
/// </summary>
internal static class DigitalSourceTypeWriter
{
    /// <summary>The picture was made by a model.</summary>
    internal const string TrainedAlgorithmicMedia = "http://cv.iptc.org/newscodes/digitalsourcetype/trainedAlgorithmicMedia";

    /// <summary>The picture has parts that a model made.</summary>
    internal const string CompositeWithTrainedAlgorithmicMedia = "http://cv.iptc.org/newscodes/digitalsourcetype/compositeWithTrainedAlgorithmicMedia";

    // A segment has a length of two bytes, which counts itself.
    private const int MaxSegmentData = ushort.MaxValue - 2;
    private const int MaxPacketBytes = 4 * 1024 * 1024;

    private static readonly XNamespace s_rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    private static readonly XNamespace s_meta = "adobe:ns:meta/";
    private static readonly XNamespace s_iptc = "http://iptc.org/std/Iptc4xmpExt/2008-02-29/";

    private static ReadOnlySpan<byte> PngSignature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    private static ReadOnlySpan<byte> PngKeyword => "XML:com.adobe.xmp\0"u8;

    private static ReadOnlySpan<byte> JpegHeader => "http://ns.adobe.com/xap/1.0/\0"u8;

    /// <summary>Writes the mark.</summary>
    /// <param name="file">The file.</param>
    /// <param name="sourceType">The URI of the source type.</param>
    /// <param name="result">The new file after <see cref="DigitalSourceTypeOutcome.Written"/>.</param>
    /// <returns>What was done.</returns>
    internal static DigitalSourceTypeOutcome TryWrite(ReadOnlySpan<byte> file, string sourceType, out byte[]? result)
    {
        result = null;
        (DigitalSourceTypeOutcome problem, Place place) = Find(file);
        if (problem != DigitalSourceTypeOutcome.Written)
        {
            return problem;
        }

        byte[]? packet = Merge(place.Packet, sourceType);
        if (packet is null)
        {
            return DigitalSourceTypeOutcome.Unchanged;
        }

        byte[] block;
        if (place.IsPng)
        {
            block = PngBlock(packet);
        }
        else if (JpegHeader.Length + packet.Length > MaxSegmentData)
        {
            return DigitalSourceTypeOutcome.TooLarge;
        }
        else
        {
            block = [0xFF, 0xE1, 0, 0, .. JpegHeader, .. packet];
            BinaryPrimitives.WriteUInt16BigEndian(block.AsSpan(2), (ushort)(block.Length - 2));
        }

        result = [.. file[..place.Start], .. block, .. file[(place.Start + place.Length)..]];
        return DigitalSourceTypeOutcome.Written;
    }

    /// <summary>Reads the mark.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The URI, or <see langword="null"/> when there is none.</returns>
    internal static string? Read(ReadOnlySpan<byte> file)
    {
        (_, Place place) = Find(file);
        return place.Packet is { } packet && Parse(packet) is { } document ? ValuesOf(document).FirstOrDefault() : null;
    }

    // Finds the packet, or where a new one goes.
    private static (DigitalSourceTypeOutcome Problem, Place Place) Find(ReadOnlySpan<byte> file)
    {
        return file.StartsWith(PngSignature) ? FindInPng(file)
            : file.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? FindInJpeg(file)
            : (DigitalSourceTypeOutcome.Unsupported, default);
    }

    private static (DigitalSourceTypeOutcome Problem, Place Place) FindInPng(ReadOnlySpan<byte> file)
    {
        var place = new Place(true, 0, 0, null);
        bool isSigned = false;
        int at = PngSignature.Length;
        while (file.Length - at >= 12)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(file[at..]);
            if (length > (uint)(file.Length - at - 12))
            {
                break;
            }

            ReadOnlySpan<byte> type = file.Slice(at + 4, 4);
            ReadOnlySpan<byte> data = file.Slice(at + 8, (int)length);
            int end = at + 12 + (int)length;
            if (type.SequenceEqual("IHDR"u8))
            {
                place = place with { Start = end };
            }
            else if (type.SequenceEqual("caBX"u8))
            {
                isSigned = true;
            }
            else if (type.SequenceEqual("iTXt"u8) && place.Packet is null && data.StartsWith(PngKeyword))
            {
                place = new Place(true, at, end - at, TextOf(data[PngKeyword.Length..]) ?? []);
            }
            else if (type.SequenceEqual("IEND"u8))
            {
                return (isSigned ? DigitalSourceTypeOutcome.Signed : place.Start == 0 ? DigitalSourceTypeOutcome.Unsupported : DigitalSourceTypeOutcome.Written, place);
            }

            at = end;
        }

        return (DigitalSourceTypeOutcome.Unsupported, default);
    }

    // Compression flag, compression method, language, translated keyword, text.
    private static byte[]? TextOf(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4)
        {
            return null;
        }

        bool isCompressed = data[0] == 1;
        ReadOnlySpan<byte> rest = data[2..];
        for (int i = 0; i < 2; i++)
        {
            int end = rest.IndexOf((byte)0);
            if (end < 0)
            {
                return null;
            }

            rest = rest[(end + 1)..];
        }

        if (!isCompressed)
        {
            return rest.Length <= MaxPacketBytes ? rest.ToArray() : null;
        }

        try
        {
            using var inflated = new ZLibStream(new MemoryStream(rest.ToArray(), writable: false), CompressionMode.Decompress);
            using var output = new MemoryStream();
            byte[] buffer = new byte[8192];
            int read;
            while ((read = inflated.Read(buffer)) > 0)
            {
                output.Write(buffer, 0, read);
                if (output.Length > MaxPacketBytes)
                {
                    return null;
                }
            }

            return output.ToArray();
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private static (DigitalSourceTypeOutcome Problem, Place Place) FindInJpeg(ReadOnlySpan<byte> file)
    {
        // A new packet goes behind the JFIF and Exif segments, which their readers want at the start.
        var place = new Place(false, 2, 0, null);
        bool isSigned = false;
        int at = 2;
        while (at + 4 <= file.Length && file[at] == 0xFF)
        {
            byte marker = file[at + 1];
            if (marker == 0xFF)
            {
                at++;
                continue;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(file[(at + 2)..]);
            int end = at + 2 + length;
            if (marker is 0 or (>= 0xD0 and <= 0xD9) || length < 2 || end > file.Length)
            {
                break;
            }

            ReadOnlySpan<byte> data = file[(at + 4)..end];
            if (marker == 0xDA)
            {
                return (isSigned ? DigitalSourceTypeOutcome.Signed : DigitalSourceTypeOutcome.Written, place);
            }

            if (marker == 0xE1 && place.Packet is null && data.StartsWith(JpegHeader))
            {
                place = new Place(false, at, end - at, data[JpegHeader.Length..].ToArray());
            }
            else if (place.Packet is null && at == place.Start && (marker == 0xE0 || (marker == 0xE1 && data.StartsWith("Exif\0"u8))))
            {
                place = place with { Start = end };
            }
            else if (marker == 0xEB && data.StartsWith("JP"u8))
            {
                isSigned = true;
            }

            at = end;
        }

        return (DigitalSourceTypeOutcome.Unsupported, default);
    }

    // Gives nothing when the packet has the value already. A packet that cannot be read is replaced: nobody else can read it either.
    private static byte[]? Merge(byte[]? packet, string sourceType)
    {
        XDocument? document = packet is { Length: > 0 } ? Parse(packet) : null;
        XElement? rdf = document?.Descendants(s_rdf + "RDF").FirstOrDefault();
        if (rdf is null)
        {
            rdf = new XElement(s_rdf + "RDF", new XAttribute(XNamespace.Xmlns + "rdf", s_rdf.NamespaceName));
            document = new XDocument(new XElement(s_meta + "xmpmeta", new XAttribute(XNamespace.Xmlns + "x", s_meta.NamespaceName), rdf));
        }

        string[] present = [.. ValuesOf(document!)];
        if (present.Length == 1 && present[0] == sourceType)
        {
            return null;
        }

        XName name = s_iptc + "DigitalSourceType";
        foreach (XElement description in rdf.Elements(s_rdf + "Description"))
        {
            description.Attribute(name)?.Remove();
            description.Elements(name).Remove();
        }

        XElement? target = rdf.Element(s_rdf + "Description");
        if (target is null)
        {
            target = new XElement(s_rdf + "Description", new XAttribute(s_rdf + "about", string.Empty));
            rdf.Add(target);
        }

        if (target.GetPrefixOfNamespace(s_iptc) is null)
        {
            target.SetAttributeValue(XNamespace.Xmlns + "Iptc4xmpExt", s_iptc.NamespaceName);
        }

        target.Add(new XElement(name, sourceType));

        using var output = new MemoryStream();
        output.Write("<?xpacket begin=\"\uFEFF\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n"u8);
        using (var xml = XmlWriter.Create(output, new XmlWriterSettings { OmitXmlDeclaration = true, Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), CloseOutput = false, NewLineHandling = NewLineHandling.None }))
        {
            document!.Root!.WriteTo(xml);
        }

        output.Write("\n<?xpacket end=\"w\"?>"u8);
        return output.ToArray();
    }

    // The value is an attribute or an element of a description.
    private static IEnumerable<string> ValuesOf(XDocument document)
    {
        XName name = s_iptc + "DigitalSourceType";
        foreach (XElement description in document.Descendants(s_rdf + "Description"))
        {
            if (description.Attribute(name) is { } attribute)
            {
                yield return attribute.Value.Trim();
            }

            foreach (XElement element in description.Elements(name))
            {
                yield return (element.Attribute(s_rdf + "resource")?.Value ?? element.Value).Trim();
            }
        }
    }

    private static XDocument? Parse(byte[] packet)
    {
        try
        {
            // Writers pad the packet with spaces, and some with zeros, which are no XML.
            int length = packet.AsSpan().TrimEnd((byte)0).Length;
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
            using var stream = new MemoryStream(packet, 0, length, writable: false);
            using XmlReader reader = SafeXml.CreateReader(stream, new SafeXmlReaderOptions(XmlDtdPolicy.Prohibit, RecoverInvalidCharacters: false) { ReportNonUtfEncoding = false }, scope);
            var document = XDocument.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
            scope.Complete();
            return document;
        }
        catch (Exception exception) when (exception is XmlException or PowerSharpException)
        {
            return null;
        }
    }

    private static byte[] PngBlock(byte[] packet)
    {
        byte[] block = [0, 0, 0, 0, .. "iTXt"u8, .. PngKeyword, 0, 0, 0, 0, .. packet, 0, 0, 0, 0];
        BinaryPrimitives.WriteUInt32BigEndian(block, (uint)(block.Length - 12));
        BinaryPrimitives.WriteUInt32BigEndian(block.AsSpan(block.Length - 4), Crc(block.AsSpan(4, block.Length - 8)));
        return block;
    }

    // The CRC-32 of PNG (ISO/IEC 15948 annex D), bit by bit: packets are short.
    private static uint Crc(ReadOnlySpan<byte> data)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return ~crc;
    }

    // Where the packet is, or where it goes, with its bytes when there is one.
    private readonly record struct Place(bool IsPng, int Start, int Length, byte[]? Packet);
}
