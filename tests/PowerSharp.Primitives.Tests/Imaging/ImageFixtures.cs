// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Primitives.Tests;

/// <summary>Builds tiny synthetic image headers in code, so the tests need no binary fixture files.</summary>
internal static partial class ImageFixtures
{
    internal const string SvgText = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><rect width=\"10\" height=\"10\"/></svg>";

    /// <summary>One valid signature fixture per detectable format (every format of the enum except Unknown and Dib), with the expected format.</summary>
    internal static IEnumerable<(string Name, byte[] Bytes, ImageFormat Format)> Valid()
    {
        yield return ("png", Png(), ImageFormat.Png);
        yield return ("jpeg", Jpeg(), ImageFormat.Jpeg);
        yield return ("gif87a", Gif("GIF87a"), ImageFormat.Gif);
        yield return ("gif89a", Gif("GIF89a"), ImageFormat.Gif);
        yield return ("bmp-core", Bmp(12), ImageFormat.Bmp);
        yield return ("bmp-info", Bmp(40), ImageFormat.Bmp);
        yield return ("bmp-v5", Bmp(124), ImageFormat.Bmp);
        yield return ("tiff-le", [0x49, 0x49, 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00], ImageFormat.Tiff);
        yield return ("tiff-be", [0x4D, 0x4D, 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08, 0x00, 0x00], ImageFormat.Tiff);
        yield return ("bigtiff-le", [0x49, 0x49, 0x2B, 0x00, 0x08, 0x00, 0x00, 0x00, 0x10, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00], ImageFormat.Tiff);
        yield return ("bigtiff-be", [0x4D, 0x4D, 0x00, 0x2B, 0x00, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x10], ImageFormat.Tiff);
        yield return ("ico", Icon(1, 1), ImageFormat.Icon);
        yield return ("ico-3-entries", Icon(1, 3), ImageFormat.Icon);
        yield return ("cur", Icon(2, 1), ImageFormat.Cursor);
        yield return ("emf", Emf(), ImageFormat.Emf);
        yield return ("wmf-placeable", WmfPlaceable(), ImageFormat.Wmf);
        yield return ("wmf-standard-v3", WmfStandard(1, 0x0300), ImageFormat.Wmf);
        yield return ("wmf-standard-v1-disk", WmfStandard(2, 0x0100), ImageFormat.Wmf);
        yield return ("svg", Encoding.UTF8.GetBytes(SvgText), ImageFormat.Svg);
        yield return ("svgz", Gzip(SvgText), ImageFormat.Svg);
        yield return ("webp", WebP("VP8 "), ImageFormat.WebP);
        yield return ("avif", Ftyp("avif", "avif", "mif1", "miaf"), ImageFormat.Avif);
        yield return ("avis", Ftyp("avis", "avis", "msf1"), ImageFormat.Avif);
        yield return ("avif-mif1-major", Ftyp("mif1", "mif1", "avif", "miaf"), ImageFormat.Avif);
        yield return ("heic", Ftyp("heic", "heic", "mif1"), ImageFormat.Heic);
        yield return ("heix", Ftyp("heix", "heix"), ImageFormat.Heic);
        yield return ("heic-mif1-major", Ftyp("mif1", "mif1", "heic"), ImageFormat.Heic);
        yield return ("heic-compat-only", Ftyp("msf1", "msf1", "heic"), ImageFormat.Heic);
        yield return ("jxl-codestream", [0xFF, 0x0A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00], ImageFormat.JpegXl);
        yield return ("jxl-container", [0x00, 0x00, 0x00, 0x0C, 0x4A, 0x58, 0x4C, 0x20, 0x0D, 0x0A, 0x87, 0x0A, 0x00, 0x00, 0x00, 0x14], ImageFormat.JpegXl);
        yield return ("jxr", [0x49, 0x49, 0xBC, 0x01, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00], ImageFormat.JpegXr);
        yield return ("pict-headerless", Pict(0), ImageFormat.Pict);
        yield return ("pict-spec-offset-512", PictAt512(), ImageFormat.Pict);
        yield return ("pict-file", Pict(512), ImageFormat.Pict);
    }

    /// <summary>Inputs that look like a signature but must be <see cref="ImageFormat.Unknown"/>.</summary>
    internal static IEnumerable<(string Name, byte[] Bytes)> NearMisses()
    {
        yield return ("empty", []);
        yield return ("one-byte", [0x89]);
        yield return ("zeros-64", new byte[64]);
        yield return ("ones-64", Filled(64, 0xFF));
        yield return ("png-truncated", Png()[..7]);
        yield return ("png-last-byte", Mutate(Png(), 7, 0x0B));
        yield return ("png-first-byte", Mutate(Png(), 0, 0x88));
        yield return ("jpeg-two-bytes", [0xFF, 0xD8]);
        yield return ("jpeg-bad-third", [0xFF, 0xD8, 0xFE, 0xE0]);
        yield return ("gif-version", Gif("GIF88a"));
        yield return ("gif-suffix", Gif("GIF89b"));
        yield return ("gif-lowercase", Gif("gif89a"));
        yield return ("gif-truncated", Gif("GIF89a")[..5]);
        yield return ("bmp-header-size-41", Bmp(41));
        yield return ("bmp-header-size-0", Bmp(0));
        yield return ("bmp-header-size-123", Bmp(123));
        yield return ("bmp-two-bytes", [0x42, 0x4D]);
        yield return ("bmp-17-bytes", Bmp(40)[..17]);
        yield return ("tiff-bad-version", [0x49, 0x49, 0x2C, 0x00, 0x08, 0x00, 0x00, 0x00]);
        yield return ("tiff-bad-fourth", [0x49, 0x49, 0x2A, 0x01, 0x08, 0x00, 0x00, 0x00]);
        yield return ("tiff-swapped-order", [0x4D, 0x4D, 0x2A, 0x00, 0x00, 0x00, 0x00, 0x08]);
        yield return ("tiff-mixed-order", [0x49, 0x4D, 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00]);
        yield return ("tiff-three-bytes", [0x49, 0x49, 0x2A]);
        yield return ("ico-count-zero", Mutate(Mutate(Icon(1, 1), 4, 0), 5, 0));
        yield return ("ico-type-3", Mutate(Icon(1, 1), 2, 3));
        yield return ("ico-reserved-nonzero", Mutate(Icon(1, 1), 3, 1));
        yield return ("ico-header-only", Icon(1, 1)[..6]);
        yield return ("ico-truncated-entry", Icon(1, 1)[..21]);
        yield return ("ico-offset-inside-directory", WithU32(Icon(1, 1), 6 + 12, 6));
        yield return ("ico-size-zero", WithU32(Icon(1, 1), 6 + 8, 0));
        yield return ("ico-planes-2", Mutate(Icon(1, 1), 6 + 4, 2));
        yield return ("ico-bit-count-33", Mutate(Icon(1, 1), 6 + 6, 33));
        yield return ("ico-second-entry-bad", WithU32(Icon(1, 3), 6 + 16 + 12, 0));
        yield return ("emf-wrong-record-type", Mutate(Emf(), 0, 2));
        yield return ("emf-signature-shifted", Mutate(Emf(), 40, 0x00));
        yield return ("emf-43-bytes", Emf()[..43]);
        yield return ("wmf-type-3", Mutate(WmfStandard(1, 0x0300), 0, 3));
        yield return ("wmf-header-size-8", Mutate(WmfStandard(1, 0x0300), 2, 8));
        yield return ("wmf-version-0200", Mutate(WmfStandard(1, 0x0300), 5, 0x02));
        yield return ("wmf-placeable-truncated", [0xD7, 0xCD, 0xC6]);
        yield return ("wmf-placeable-wrong-last", [0xD7, 0xCD, 0xC6, 0x9B, 0x00, 0x00]);
        yield return ("webp-riffx", Mutate(WebP("VP8 "), 3, (byte)'X'));
        yield return ("webp-webx", Mutate(WebP("VP8 "), 11, (byte)'X'));
        yield return ("riff-wave", Mutate(Mutate(Mutate(Mutate(WebP("VP8 "), 8, (byte)'W'), 9, (byte)'A'), 10, (byte)'V'), 11, (byte)'E'));
        yield return ("webp-11-bytes", WebP("VP8 ")[..11]);
        yield return ("mp4-isom", Ftyp("isom", "isom", "mp41"));
        yield return ("ftyp-box-too-small", WithU32Be(Ftyp("avif", "avif"), 0, 12));
        yield return ("ftyp-truncated", Ftyp("avif", "avif")[..11]);
        yield return ("ftyp-wrong-tag", Mutate(Ftyp("avif", "avif"), 7, (byte)'q'));
        yield return ("ftyp-compat-beyond-box", WithU32Be(Ftyp("isom", "isom", "avif"), 0, 16));
        yield return ("jxl-wrong-second", [0xFF, 0x0B, 0x00]);
        yield return ("jxl-container-altered", [0x00, 0x00, 0x00, 0x0C, 0x4A, 0x58, 0x4C, 0x20, 0x0D, 0x0A, 0x87, 0x0B]);
        yield return ("jxl-container-truncated", [0x00, 0x00, 0x00, 0x0C, 0x4A, 0x58, 0x4C, 0x20, 0x0D, 0x0A, 0x87]);
        yield return ("jxr-wrong-third", [0x49, 0x49, 0xBD, 0x01]);
        yield return ("pict-wrong-version", Mutate(Pict(0), 13, 0xFE));
        yield return ("pict-file-truncated", Pict(512)[..525]);
        yield return ("svg-name-prefix", Encoding.UTF8.GetBytes("<svgx width=\"1\"/>"));
        yield return ("svg-wrong-case", Encoding.UTF8.GetBytes("<SVG width=\"1\"/>"));
        yield return ("svg-html-root", Encoding.UTF8.GetBytes("<html><body><svg/></body></html>"));
        yield return ("svg-prefix-with-two-colons", Encoding.UTF8.GetBytes("<a:b:svg/>"));
        yield return ("svg-empty-prefix", Encoding.UTF8.GetBytes("<:svg/>"));
        yield return ("svg-text-before-root", Encoding.UTF8.GetBytes("hello <svg/>"));
        yield return ("svg-only-declaration", Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?>\n"));
        yield return ("svg-only-comment", Encoding.UTF8.GetBytes("<!-- <svg/> -->"));
        yield return ("svg-unterminated-comment", Encoding.UTF8.GetBytes("<!-- <svg/>"));
        yield return ("svg-unterminated-pi", Encoding.UTF8.GetBytes("<?xml <svg/>"));
        yield return ("svg-unterminated-doctype", Encoding.UTF8.GetBytes("<!DOCTYPE svg [ <svg/>"));
        yield return ("svg-doctype-only", Encoding.UTF8.GetBytes("<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"x.dtd\">"));
        yield return ("svg-other-declaration", Encoding.UTF8.GetBytes("<!ELEMENT svg ANY><svg/>"));
        yield return ("svg-name-at-end-of-input", Encoding.UTF8.GetBytes("<svg"));
        yield return ("svg-lone-bracket", Encoding.UTF8.GetBytes("<"));
        yield return ("svg-text", Encoding.UTF8.GetBytes("just some text"));
        yield return ("gzip-of-text", Gzip("hello world, this is not an image"));
        yield return ("gzip-of-non-svg-xml", Gzip("<html><svg/></html>"));
        yield return ("gzip-header-only", Gzip(SvgText)[..10]);
        yield return ("gzip-wrong-method", Mutate(Gzip(SvgText), 2, 7));
        yield return ("gzip-reserved-flags", Mutate(Gzip(SvgText), 3, 0x20));
        yield return ("gzip-two-bytes", [0x1F, 0x8B]);
    }

    internal static byte[] Png()
    {
        byte[] bytes = new byte[33];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(16), 640);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(20), 480);
        bytes[24] = 8;
        bytes[25] = 6;
        return bytes;
    }

    internal static byte[] Jpeg()
    {
        byte[] bytes = new byte[40];
        byte[] start = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];
        start.CopyTo(bytes, 0);
        "JFIF\0"u8.CopyTo(bytes.AsSpan(6));
        bytes[11] = 1;
        bytes[12] = 1;
        return bytes;
    }

    internal static byte[] Gif(string signature)
    {
        byte[] bytes = new byte[13];
        Encoding.ASCII.GetBytes(signature).CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6), 32);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), 16);
        return bytes;
    }

    internal static byte[] Bmp(uint headerSize)
    {
        byte[] bytes = new byte[54];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(2), 54);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(10), 54);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(14), headerSize);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18), 8);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(22), 8);
        return bytes;
    }

    // An icon (type 1) or cursor (type 2) directory with count entries whose images follow the directory.
    internal static byte[] Icon(byte type, int count)
    {
        byte[] bytes = new byte[6 + (16 * count)];
        bytes[2] = type;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), (ushort)count);
        for (int i = 0; i < count; i++)
        {
            Span<byte> entry = bytes.AsSpan(6 + (16 * i), 16);
            entry[0] = (byte)(16 << i);
            entry[1] = (byte)(16 << i);
            BinaryPrimitives.WriteUInt16LittleEndian(entry.Slice(4), type == 1 ? (ushort)1 : (ushort)3);
            BinaryPrimitives.WriteUInt16LittleEndian(entry.Slice(6), type == 1 ? (ushort)32 : (ushort)5);
            BinaryPrimitives.WriteUInt32LittleEndian(entry.Slice(8), 120);
            BinaryPrimitives.WriteUInt32LittleEndian(entry.Slice(12), (uint)(bytes.Length + (120 * i)));
        }

        return bytes;
    }

    internal static byte[] Emf()
    {
        byte[] bytes = new byte[100];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 88);
        " EMF"u8.CopyTo(bytes.AsSpan(40));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(44), 0x00010000);
        return bytes;
    }

    internal static byte[] WmfPlaceable()
    {
        byte[] bytes = new byte[40];
        byte[] key = [0xD7, 0xCD, 0xC6, 0x9A];
        key.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(10), 200);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(12), 100);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(14), 1440);
        return bytes;
    }

    internal static byte[] WmfStandard(ushort type, ushort version)
    {
        byte[] bytes = new byte[18];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, type);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 9);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), version);
        return bytes;
    }

    internal static byte[] WebP(string chunk)
    {
        byte[] bytes = new byte[30];
        "RIFF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 22);
        "WEBP"u8.CopyTo(bytes.AsSpan(8));
        Encoding.ASCII.GetBytes(chunk).CopyTo(bytes, 12);
        return bytes;
    }

    // An ISO BMFF file type box with the given major brand and compatible brands.
    internal static byte[] Ftyp(string major, params string[] brands)
    {
        // The first entry of brands repeats the major brand in typical files; keep it as the first compatible brand.
        byte[] bytes = new byte[16 + (4 * brands.Length)];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)bytes.Length);
        "ftyp"u8.CopyTo(bytes.AsSpan(4));
        Encoding.ASCII.GetBytes(major).CopyTo(bytes, 8);
        for (int i = 0; i < brands.Length; i++)
        {
            Encoding.ASCII.GetBytes(brands[i]).CopyTo(bytes, 16 + (4 * i));
        }

        return bytes;
    }

    // A PICT 2 picture: an optional zeroed application header, the size and frame, then the version opcode.
    internal static byte[] Pict(int applicationHeader)
    {
        byte[] bytes = new byte[applicationHeader + 40];
        int start = applicationHeader;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(start), 40);
        BinaryPrimitives.WriteInt16BigEndian(bytes.AsSpan(start + 6), 100);
        BinaryPrimitives.WriteInt16BigEndian(bytes.AsSpan(start + 8), 200);
        byte[] version = [0x00, 0x11, 0x02, 0xFF];
        version.CopyTo(bytes, start + 10);
        return bytes;
    }

    // The literal reading of the chapter: the version opcode at offset 512.
    internal static byte[] PictAt512()
    {
        byte[] bytes = new byte[600];
        byte[] version = [0x00, 0x11, 0x02, 0xFF];
        version.CopyTo(bytes, 512);
        return bytes;
    }

    internal static byte[] Gzip(string text)
    {
        return GzipBytes(Encoding.UTF8.GetBytes(text), CompressionLevel.Optimal);
    }

    internal static byte[] GzipBytes(byte[] data, CompressionLevel level)
    {
        using MemoryStream output = new();
        using (GZipStream gzip = new(output, level, leaveOpen: true))
        {
            gzip.Write(data, 0, data.Length);
        }

        return output.ToArray();
    }

    internal static byte[] Filled(int length, byte value)
    {
        byte[] bytes = new byte[length];
        Array.Fill(bytes, value);
        return bytes;
    }

    internal static byte[] Mutate(byte[] bytes, int index, byte value)
    {
        byte[] copy = (byte[])bytes.Clone();
        copy[index] = value;
        return copy;
    }

    internal static byte[] WithU32(byte[] bytes, int index, uint value)
    {
        byte[] copy = (byte[])bytes.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(index), value);
        return copy;
    }

    internal static byte[] WithU32Be(byte[] bytes, int index, uint value)
    {
        byte[] copy = (byte[])bytes.Clone();
        BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan(index), value);
        return copy;
    }
}
