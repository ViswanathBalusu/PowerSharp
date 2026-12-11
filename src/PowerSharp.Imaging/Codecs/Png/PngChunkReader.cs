// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>The type codes of the PNG chunks that the decoder knows (W3C PNG Third Edition, section 11 and the registry of chunks), as big-endian numbers of the four ASCII letters.</summary>
internal static class PngChunkType
{
    /// <summary>Image header.</summary>
    internal const uint Ihdr = 0x49484452;

    /// <summary>Palette.</summary>
    internal const uint Plte = 0x504C5445;

    /// <summary>Image data.</summary>
    internal const uint Idat = 0x49444154;

    /// <summary>Image trailer.</summary>
    internal const uint Iend = 0x49454E44;

    /// <summary>Transparency.</summary>
    internal const uint Trns = 0x74524E53;

    /// <summary>Coding-independent code points (cICP).</summary>
    internal const uint Cicp = 0x63494350;

    /// <summary>Embedded ICC profile (iCCP).</summary>
    internal const uint Iccp = 0x69434350;

    /// <summary>Standard RGB colour space (sRGB).</summary>
    internal const uint Srgb = 0x73524742;

    /// <summary>Image gamma (gAMA).</summary>
    internal const uint Gama = 0x67414D41;

    /// <summary>Primary chromaticities and white point (cHRM).</summary>
    internal const uint Chrm = 0x6348524D;

    /// <summary>Mastering display colour volume (mDCV).</summary>
    internal const uint Mdcv = 0x6D444356;

    /// <summary>Content light level information (cLLI).</summary>
    internal const uint Clli = 0x634C4C49;

    /// <summary>Exchangeable image file profile (eXIf).</summary>
    internal const uint Exif = 0x65584966;

    /// <summary>Physical pixel dimensions (pHYs).</summary>
    internal const uint Phys = 0x70485973;

    /// <summary>Textual data (tEXt).</summary>
    internal const uint Text = 0x74455874;

    /// <summary>Compressed textual data (zTXt).</summary>
    internal const uint Ztxt = 0x7A545874;

    /// <summary>International textual data (iTXt).</summary>
    internal const uint Itxt = 0x69545874;

    /// <summary>Animation control (acTL, APNG).</summary>
    internal const uint Actl = 0x6163544C;

    /// <summary>Frame control (fcTL, APNG).</summary>
    internal const uint Fctl = 0x6663544C;

    /// <summary>Frame data (fdAT, APNG).</summary>
    internal const uint Fdat = 0x66644154;

    private const uint Sbit = 0x73424954;
    private const uint Bkgd = 0x624B4744;
    private const uint Hist = 0x68495354;
    private const uint Splt = 0x73504C54;
    private const uint Time = 0x74494D45;
    private const uint Offs = 0x6F464673;
    private const uint Pcal = 0x7043414C;
    private const uint Scal = 0x7343414C;

    /// <summary>Tells whether a chunk is critical: bit 5 of the first letter is clear, so the letter is upper case (PNG section 5.4).</summary>
    /// <param name="type">The chunk type.</param>
    /// <returns><see langword="true"/> for a critical chunk.</returns>
    internal static bool IsCritical(uint type)
    {
        return (type & 0x20000000u) == 0;
    }

    /// <summary>Tells whether the four bytes of a type are ASCII letters, which is all that PNG permits.</summary>
    /// <param name="type">The chunk type.</param>
    /// <returns><see langword="true"/> for a well-formed type.</returns>
    internal static bool IsWellFormed(uint type)
    {
        for (int shift = 0; shift < 32; shift += 8)
        {
            uint value = (type >> shift) & 0xFF;
            uint lower = value | 0x20;
            if (lower is < 'a' or > 'z')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tells whether the decoder knows the chunk: it either uses it or skips it for rendering on purpose (FR-IMG-224).</summary>
    /// <param name="type">The chunk type.</param>
    /// <returns><see langword="true"/> for a known chunk.</returns>
    internal static bool IsKnown(uint type)
    {
        return type is Ihdr or Plte or Idat or Iend or Trns or Cicp or Iccp or Srgb or Gama or Chrm or Mdcv or Clli or Exif or Phys
            or Text or Ztxt or Itxt or Actl or Fctl or Fdat or Sbit or Bkgd or Hist or Splt or Time or Offs or Pcal or Scal;
    }

    /// <summary>Gets the four letters of a well-formed type.</summary>
    /// <param name="type">The chunk type; <see cref="IsWellFormed"/> holds for it.</param>
    /// <returns>The letters, for example <c>IDAT</c>.</returns>
    internal static string ToText(uint type)
    {
        return string.Create(4, type, static (span, value) =>
        {
            span[0] = (char)(value >> 24);
            span[1] = (char)((value >> 16) & 0xFF);
            span[2] = (char)((value >> 8) & 0xFF);
            span[3] = (char)(value & 0xFF);
        });
    }
}

/// <summary>Why a <see cref="PngChunkReader"/> stopped delivering chunks.</summary>
internal enum PngReadEnd
{
    /// <summary>The reader still has chunks to deliver.</summary>
    None,

    /// <summary>The IEND chunk was read; whatever follows it is ignored.</summary>
    Complete,

    /// <summary>The data ends before IEND, inside a chunk or between two chunks.</summary>
    Truncated,

    /// <summary>The chunk structure is invalid: a length above 2^31 - 1 or a type that is not four letters. The rest of the data cannot be trusted.</summary>
    Corrupt,
}

/// <summary>
/// One chunk that <see cref="PngChunkReader.TryRead"/> delivers. The data is a slice of the input; <see cref="PngChunkReader.GetData"/> returns it.
/// </summary>
/// <param name="Type">The chunk type, as <see cref="PngChunkType"/> names it.</param>
/// <param name="Offset">The byte offset of the length field of the chunk in the input.</param>
/// <param name="DataOffset">The byte offset of the first data byte.</param>
/// <param name="Length">The number of data bytes that are present: the declared length, or less for a truncated chunk.</param>
/// <param name="IsTruncated">Whether the data ends before the declared length and the CRC. Only image data chunks (IDAT, fdAT) are delivered like this.</param>
/// <param name="HasValidCrc">Whether the CRC of the chunk matched. A critical chunk whose CRC did not match is delivered anyway (FR-IMG-212); a truncated one has no CRC to check, so this is <see langword="false"/>.</param>
internal readonly record struct PngChunk(uint Type, long Offset, int DataOffset, int Length, bool IsTruncated, bool HasValidCrc);

/// <summary>The one transparent colour of a gray or RGB image (tRNS for colour types 0 and 2, FR-IMG-217).</summary>
/// <param name="Red">The red sample, or the gray sample, as a value of the bit depth of the image (the least significant bits of the 16-bit field).</param>
/// <param name="Green">The green sample; equal to <paramref name="Red"/> for gray images.</param>
/// <param name="Blue">The blue sample; equal to <paramref name="Red"/> for gray images.</param>
internal readonly record struct PngTransparentColor(ushort Red, ushort Green, ushort Blue);

/// <summary>
/// Reads the chunks of a PNG file held in memory (W3C PNG Third Edition, section 5): checks the signature, reads and validates IHDR,
/// verifies every CRC-32, applies the PLTE and tRNS rules of the colour type, and delivers the chunks that the decoder acts on
/// (FR-IMG-210, FR-IMG-212, FR-IMG-216, FR-IMG-217, FR-IMG-224).
/// </summary>
/// <remarks>
/// <para>
/// The constructor fails with <see cref="ImageDecodeException"/> (PS1402) when the signature is wrong or the first chunk is not a valid
/// IHDR. After that <see cref="TryRead"/> delivers IDAT and the other known chunks in file order, until IEND, the end of the data or a
/// structure that cannot be followed (<see cref="End"/>).
/// </para>
/// <para>
/// CRC: a mismatch reports PS1403 once per chunk type. A critical chunk (IHDR, PLTE, IDAT, IEND) is used as it is; an ancillary chunk
/// is skipped. Unknown chunks: an unknown critical chunk fails the decode with PS1404 (<see cref="ImageDecodeException"/>); an unknown
/// ancillary chunk is skipped without a report.
/// </para>
/// <para>
/// PLTE and tRNS do not reach the caller as chunks. The reader keeps them in <see cref="Palette"/>, <see cref="PaletteAlpha"/> and
/// <see cref="TransparentColor"/>: PLTE is required for colour type 3 before the first IDAT (the decode fails otherwise), is accepted
/// and ignored for types 2 and 6, and is ignored with PS1404 for types 0 and 4; tRNS applies to types 0, 2 and 3, and is ignored with
/// PS1404 for types 4 and 6. A PLTE or tRNS chunk that is misplaced (after the first IDAT, repeated, tRNS before PLTE of a palette
/// image) or malformed (wrong length for the colour type) is ignored with PS1404.
/// </para>
/// <para>
/// The reader never throws on a truncated file: it stops, and <see cref="End"/>, <see cref="EndReason"/> and <see cref="EndOffset"/>
/// say where and why, so the decoder can keep the rows it decoded and call <see cref="DecodeContext.Damaged"/>. A truncated IDAT or
/// fdAT chunk is delivered with the bytes that are present (<see cref="PngChunk.IsTruncated"/>). It is a <see langword="ref struct"/>
/// over the input: it allocates nothing and its spans are slices of the input.
/// </para>
/// </remarks>
internal ref struct PngChunkReader
{
    private const int SignatureLength = 8;

    // A chunk is the length (4), the type (4), the data and the CRC (4).
    private const int ChunkHeaderLength = 8;
    private const int CrcLength = 4;

    // Where the IDAT chunks are: none yet, the current consecutive run, or the run is over (PNG section 5.6).
    private const int ImageDataNone = 0;
    private const int ImageDataRunning = 1;
    private const int ImageDataOver = 2;

    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly ReadOnlySpan<byte> _data;
    private readonly DecodeRequest _request;
    private int _position;
    private int _imageData;
    private bool _paletteSeen;
    private bool _transparencySeen;

    /// <summary>
    /// Checks the signature and reads the IHDR chunk, which must come first (FR-IMG-210).
    /// </summary>
    /// <param name="data">The whole file.</param>
    /// <param name="request">The request of the decode, which reports diagnostics and failures.</param>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="ImageDecodeException">The signature is wrong, the first chunk is not IHDR or the header is invalid (PS1402).</exception>
    internal PngChunkReader(ReadOnlySpan<byte> data, DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _data = data;
        _request = request;
        _position = 0;
        _imageData = ImageDataNone;
        _paletteSeen = false;
        _transparencySeen = false;
        Header = default;
        Palette = default;
        PaletteAlpha = default;
        TransparentColor = null;
        End = PngReadEnd.None;
        EndReason = null;
        EndOffset = null;

        if (data.Length < SignatureLength || !data[..SignatureLength].SequenceEqual(Signature))
        {
            request.Fail(ImageFormat.Png, "The data does not start with the PNG signature.", 0);
        }

        if (data.Length < SignatureLength + ChunkHeaderLength)
        {
            request.Fail(ImageFormat.Png, "The data ends before the IHDR chunk.", data.Length);
        }

        uint length = BinaryPrimitives.ReadUInt32BigEndian(data[SignatureLength..]);
        uint type = BinaryPrimitives.ReadUInt32BigEndian(data[(SignatureLength + 4)..]);
        if (type != PngChunkType.Ihdr)
        {
            request.Fail(ImageFormat.Png, "The first chunk is not IHDR.", SignatureLength);
        }

        if (length != PngHeader.DataLength)
        {
            request.Fail(ImageFormat.Png, "The IHDR chunk does not have 13 bytes of data.", SignatureLength);
        }

        int dataOffset = SignatureLength + ChunkHeaderLength;
        if (data.Length - dataOffset < PngHeader.DataLength + CrcLength)
        {
            request.Fail(ImageFormat.Png, "The data ends inside the IHDR chunk.", data.Length);
        }

        Header = PngHeader.Read(request, data.Slice(dataOffset, PngHeader.DataLength), dataOffset);
        if (!CrcMatches(SignatureLength, PngHeader.DataLength))
        {
            ReportCrcMismatch(PngChunkType.Ihdr, SignatureLength);
        }

        _position = dataOffset + PngHeader.DataLength + CrcLength;
    }

    /// <summary>Gets the validated IHDR.</summary>
    internal PngHeader Header { get; }

    /// <summary>
    /// Gets the palette of a colour type 3 image as red, green and blue bytes of every entry, once its PLTE chunk was read; empty
    /// otherwise, and always empty for the other colour types (FR-IMG-216). Its length is three times <see cref="PaletteEntryCount"/>.
    /// </summary>
    internal ReadOnlySpan<byte> Palette { get; private set; }

    /// <summary>Gets the number of palette entries; 0 when <see cref="Palette"/> is empty.</summary>
    internal int PaletteEntryCount => Palette.Length / 3;

    /// <summary>
    /// Gets the alpha value of the first entries of the palette of a colour type 3 image, from tRNS; entries beyond its length are
    /// opaque (FR-IMG-217). Empty without a valid tRNS chunk.
    /// </summary>
    internal ReadOnlySpan<byte> PaletteAlpha { get; private set; }

    /// <summary>Gets the transparent colour of a colour type 0 or 2 image, from tRNS; <see langword="null"/> without a valid tRNS chunk (FR-IMG-217).</summary>
    internal PngTransparentColor? TransparentColor { get; private set; }

    /// <summary>Gets why <see cref="TryRead"/> stopped delivering chunks; <see cref="PngReadEnd.None"/> while it has not.</summary>
    internal PngReadEnd End { get; private set; }

    /// <summary>Gets what was wrong when <see cref="End"/> is <see cref="PngReadEnd.Truncated"/> or <see cref="PngReadEnd.Corrupt"/>, in one sentence; otherwise <see langword="null"/>.</summary>
    internal string? EndReason { get; private set; }

    /// <summary>Gets the byte offset where the reader stopped when <see cref="End"/> is <see cref="PngReadEnd.Truncated"/> or <see cref="PngReadEnd.Corrupt"/>; otherwise <see langword="null"/>.</summary>
    internal long? EndOffset { get; private set; }

    /// <summary>Gets the byte offset of the next chunk to read.</summary>
    internal readonly int Position => _position;

    /// <summary>Gets a value that tells whether an IDAT chunk was delivered.</summary>
    internal readonly bool HasImageData => _imageData != ImageDataNone;

    /// <summary>Gets the data of a chunk that this reader delivered.</summary>
    /// <param name="chunk">The chunk.</param>
    /// <returns>The slice of the input that holds the data bytes that are present.</returns>
    internal readonly ReadOnlySpan<byte> GetData(PngChunk chunk)
    {
        return _data.Slice(chunk.DataOffset, chunk.Length);
    }

    /// <summary>
    /// Reads up to the next chunk that the decoder acts on: IDAT or another known chunk other than IHDR, PLTE, tRNS and IEND, which the
    /// reader consumes itself. Chunks that are skipped or ignored on the way are reported as the class remarks say.
    /// </summary>
    /// <param name="chunk">The chunk, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> with a chunk; <see langword="false"/> when the reader stopped, and <see cref="End"/> says why.</returns>
    /// <exception cref="ImageDecodeException">
    /// A critical chunk that the decoder does not know is met (PS1404), PLTE is invalid for a palette image, or the first IDAT comes
    /// before the PLTE chunk of a palette image (PS1402).
    /// </exception>
    internal bool TryRead(out PngChunk chunk)
    {
        chunk = default;
        while (End == PngReadEnd.None)
        {
            int remaining = _data.Length - _position;
            if (remaining < ChunkHeaderLength)
            {
                Stop(PngReadEnd.Truncated, remaining == 0 ? "The data ends before the IEND chunk." : "The data ends inside a chunk header.", _position);
                break;
            }

            int start = _position;
            uint length = BinaryPrimitives.ReadUInt32BigEndian(_data[start..]);
            uint type = BinaryPrimitives.ReadUInt32BigEndian(_data[(start + 4)..]);
            if (length > int.MaxValue)
            {
                Stop(PngReadEnd.Corrupt, "A chunk declares a length above 2147483647.", start);
                break;
            }

            if (!PngChunkType.IsWellFormed(type))
            {
                Stop(PngReadEnd.Corrupt, "A chunk type is not four ASCII letters.", start + 4);
                break;
            }

            if (type != PngChunkType.Idat && _imageData == ImageDataRunning)
            {
                _imageData = ImageDataOver;
            }

            bool known = PngChunkType.IsKnown(type);
            bool critical = PngChunkType.IsCritical(type);
            if (!known && critical)
            {
                _request.FailUnsupported(ImageFormat.Png, "The file has a critical chunk that is not known: " + PngChunkType.ToText(type) + ".", start + 4);
            }

            int dataOffset = start + ChunkHeaderLength;
            long available = _data.Length - dataOffset;
            bool complete = available >= (long)length + CrcLength;
            if (!complete)
            {
                bool imageData = type is PngChunkType.Idat or PngChunkType.Fdat;
                if (!known || !imageData || available == 0)
                {
                    Stop(PngReadEnd.Truncated, "The data ends inside a chunk.", _data.Length);
                    break;
                }

                if (!AcceptImageData(type, start))
                {
                    _position = _data.Length;
                    continue;
                }

                // The bytes of image data that are present are worth decoding; the chunk after them is the end of the data.
                _position = _data.Length;
                chunk = new PngChunk(type, start, dataOffset, (int)Math.Min(length, available), IsTruncated: true, HasValidCrc: false);
                return true;
            }

            int dataLength = (int)length;
            _position = dataOffset + dataLength + CrcLength;
            bool crcValid = CrcMatches(start, dataLength);
            if (!crcValid)
            {
                ReportCrcMismatch(type, start);
                if (!critical)
                {
                    continue;
                }
            }

            if (!known)
            {
                continue;
            }

            ReadOnlySpan<byte> data = _data.Slice(dataOffset, dataLength);
            switch (type)
            {
                case PngChunkType.Ihdr:
                    Ignore(type, start);
                    continue;
                case PngChunkType.Plte:
                    ReadPalette(data, start);
                    continue;
                case PngChunkType.Trns:
                    ReadTransparency(data, start);
                    continue;
                case PngChunkType.Iend:
                    End = PngReadEnd.Complete;
                    return false;
                case PngChunkType.Idat:
                    if (!AcceptImageData(type, start))
                    {
                        continue;
                    }

                    break;
                default:
                    break;
            }

            chunk = new PngChunk(type, start, dataOffset, dataLength, IsTruncated: false, HasValidCrc: crcValid);
            return true;
        }

        return false;
    }

    private bool AcceptImageData(uint type, int start)
    {
        if (type != PngChunkType.Idat)
        {
            return true;
        }

        if (_imageData == ImageDataOver)
        {
            // An IDAT chunk after another chunk is not part of the image data stream (PNG section 5.6).
            Ignore(type, start);
            return false;
        }

        if (_imageData == ImageDataNone && Header.ColorType == PngColorType.Indexed && Palette.IsEmpty)
        {
            _request.Fail(ImageFormat.Png, "The image data of a palette image comes before its PLTE chunk, or the PLTE chunk is missing.", start);
        }

        _imageData = ImageDataRunning;
        return true;
    }

    private void ReadPalette(ReadOnlySpan<byte> data, int start)
    {
        bool misplaced = _imageData != ImageDataNone || _paletteSeen;
        if (misplaced || Header.ColorType is PngColorType.Grayscale or PngColorType.GrayscaleAlpha)
        {
            Ignore(PngChunkType.Plte, start);
            return;
        }

        _paletteSeen = true;
        if (Header.ColorType != PngColorType.Indexed)
        {
            // A suggested palette of a colour image: accepted and not used (FR-IMG-216).
            return;
        }

        if (data.Length == 0 || data.Length % 3 != 0 || data.Length > 3 * 256)
        {
            _request.Fail(ImageFormat.Png, "The PLTE chunk does not hold 1 to 256 entries of three bytes.", start);
        }

        Palette = data;
    }

    private void ReadTransparency(ReadOnlySpan<byte> data, int start)
    {
        bool misplaced = _imageData != ImageDataNone || _transparencySeen;
        if (misplaced || Header.HasAlphaChannel)
        {
            Ignore(PngChunkType.Trns, start);
            return;
        }

        switch (Header.ColorType)
        {
            case PngColorType.Grayscale when data.Length == 2:
                ushort gray = Mask(BinaryPrimitives.ReadUInt16BigEndian(data));
                TransparentColor = new PngTransparentColor(gray, gray, gray);
                break;
            case PngColorType.Truecolor when data.Length == 6:
                TransparentColor = new PngTransparentColor(
                    Mask(BinaryPrimitives.ReadUInt16BigEndian(data)),
                    Mask(BinaryPrimitives.ReadUInt16BigEndian(data[2..])),
                    Mask(BinaryPrimitives.ReadUInt16BigEndian(data[4..])));
                break;
            case PngColorType.Indexed when !Palette.IsEmpty && data.Length >= 1 && data.Length <= PaletteEntryCount:
                PaletteAlpha = data;
                break;
            default:
                // A tRNS chunk of the wrong length, or one of a palette image that has no palette yet.
                Ignore(PngChunkType.Trns, start);
                return;
        }

        _transparencySeen = true;
    }

    private readonly ushort Mask(ushort sample)
    {
        // For bit depths below 16 the least significant bits of the 16-bit field hold the value (PNG section 11.3.2.1).
        return Header.BitDepth == 16 ? sample : (ushort)(sample & ((1 << Header.BitDepth) - 1));
    }

    private readonly bool CrcMatches(int start, int dataLength)
    {
        ReadOnlySpan<byte> typeAndData = _data.Slice(start + 4, 4 + dataLength);
        uint stored = BinaryPrimitives.ReadUInt32BigEndian(_data[(start + ChunkHeaderLength + dataLength)..]);
        return PngCrc32.Finish(PngCrc32.Update(PngCrc32.Start, typeAndData)) == stored;
    }

    private readonly void ReportCrcMismatch(uint type, int start)
    {
        _request.Reporter.Report(
            DiagnosticDescriptors.PngCrcMismatch,
            new DiagnosticLocation(PartName: ImageFormat.Png.ToString(), ByteOffset: start),
            deduplicationKey: PngChunkType.ToText(type));
    }

    private readonly void Ignore(uint type, int start)
    {
        _request.Reporter.Report(
            DiagnosticDescriptors.ImageFeatureUnsupported,
            new DiagnosticLocation(PartName: ImageFormat.Png.ToString(), ByteOffset: start),
            deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"ignored:{PngChunkType.ToText(type)}"));
    }

    private void Stop(PngReadEnd end, string reason, long offset)
    {
        End = end;
        EndReason = reason;
        EndOffset = offset;
    }
}
