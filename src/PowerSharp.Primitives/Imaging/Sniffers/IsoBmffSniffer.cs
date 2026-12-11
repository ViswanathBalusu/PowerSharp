// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// Reads AVIF and HEIC headers (spec 14 section 6.6): the properties that the <c>ipma</c> box associates with the primary
/// item (<c>pitm</c>) in <c>meta/iprp/ipco</c>: <c>ispe</c> (size), <c>pixi</c> (bit depth), <c>colr</c> (HDR, ICC),
/// <c>irot</c> and <c>imir</c> (orientation). Without a usable association the largest <c>ispe</c> is taken.
/// </summary>
internal static class IsoBmffSniffer
{
    // Boxes visited in one container, and properties examined in <c>ipco</c>: real files have a handful.
    private const int MaxBoxes = 256;
    private const int MaxProperties = 256;
    private const int MaxAssociationEntries = 4096;
    private const int MaxAssociations = 32;

    // Box types as big-endian four-character codes.
    private const uint Ftyp = 0x66747970;
    private const uint Meta = 0x6D657461;
    private const uint Pitm = 0x7069746D;
    private const uint Iprp = 0x69707270;
    private const uint Ipco = 0x6970636F;
    private const uint Ipma = 0x69706D61;
    private const uint Ispe = 0x69737065;
    private const uint Pixi = 0x70697869;
    private const uint Colr = 0x636F6C72;
    private const uint Irot = 0x69726F74;
    private const uint Imir = 0x696D6972;
    private const uint AuxC = 0x61757843;
    private const uint Nclx = 0x6E636C78;
    private const uint Prof = 0x70726F66;
    private const uint RIcc = 0x72494343;
    private const uint Avis = 0x61766973;

    private const ushort TransferPq = 16;
    private const ushort TransferHlg = 18;

    internal static bool TryRead(ref SniffReader reader, ref SniffedImage image)
    {
        reader.ReadAhead = 0;
        long limit = reader.PositionLimit;
        if (!TryReadBox(ref reader, 0, limit, out IsoBox ftyp) || ftyp.Type != Ftyp)
        {
            return false;
        }

        bool sequence = HasBrand(ref reader, ftyp, Avis);
        if (!TryFindChild(ref reader, ftyp.End, limit, Meta, out IsoBox meta))
        {
            return false;
        }

        // meta is a full box: version and flags precede the child boxes.
        if (!TryFindItemProperties(ref reader, meta, out uint primary, out IsoBox ipco, out IsoBox iprp))
        {
            return false;
        }

        PropertyState state = new() { Matrix = -1 };
        Associations associations = default;
        int associated = primary != 0 ? FindAssociations(ref reader, iprp, primary, ref associations) : 0;
        if (associated > 0)
        {
            for (int i = 0; i < associated; i++)
            {
                if (TryGetChild(ref reader, ipco, associations[i], out IsoBox property))
                {
                    Apply(ref reader, property, preferLargest: false, ref state);
                }
            }
        }
        else
        {
            ApplyAll(ref reader, ipco, ref state);
        }

        if (state.Width == 0 || state.Height == 0)
        {
            return false;
        }

        bool alpha = HasAlphaPlane(ref reader, ipco);
        image.PixelWidth = (int)Math.Min(state.Width, int.MaxValue);
        image.PixelHeight = (int)Math.Min(state.Height, int.MaxValue);
        image.HasAlpha = alpha;
        image.HasIccProfile = state.HasIcc;
        image.IsHdr = state.Transfer is TransferPq or TransferHlg;
        image.Orientation = state.Orientation;
        image.IsAnimated = sequence;
        image.FrameCount = sequence ? 0 : 1;
        SetColor(alpha, ref state, ref image);
        return true;
    }

    private static void SetColor(bool alpha, ref PropertyState state, ref SniffedImage image)
    {
        if (state.Channels == 0)
        {
            return;
        }

        image.BitsPerSample = state.Bits;
        image.SamplesPerPixel = state.Channels + (alpha ? 1 : 0);
        switch (state.Channels)
        {
            case 1:
                image.ColorType = alpha ? ImageColorType.GrayAlpha : ImageColorType.Gray;
                break;
            case 3:
                // Identity matrix coefficients mean the planes are red, green and blue; anything else is luma and chroma.
                if (state.Matrix == 0)
                {
                    image.ColorType = alpha ? ImageColorType.Rgba : ImageColorType.Rgb;
                }
                else
                {
                    image.ColorType = ImageColorType.YCbCr;
                }

                break;
            default:
                break;
        }
    }

    // True when the file type box lists the brand as major or compatible brand.
    private static bool HasBrand(ref SniffReader reader, IsoBox ftyp, uint brand)
    {
        long length = Math.Min(ftyp.End - ftyp.Payload, 64);
        if (length < 8 || !reader.TryRead(ftyp.Payload, (int)length, out ReadOnlySpan<byte> data))
        {
            return false;
        }

        if (BinaryPrimitives.ReadUInt32BigEndian(data) == brand)
        {
            return true;
        }

        for (int offset = 8; offset + 4 <= data.Length; offset += 4)
        {
            if (BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset)) == brand)
            {
                return true;
            }
        }

        return false;
    }

    // One pass over the children of meta: the primary item id and the property container box iprp, then its ipco child.
    private static bool TryFindItemProperties(ref SniffReader reader, IsoBox meta, out uint primary, out IsoBox ipco, out IsoBox iprp)
    {
        primary = 0;
        ipco = default;
        iprp = default;
        bool haveIprp = false;
        long position = meta.Payload + 4;
        for (int i = 0; i < MaxBoxes && TryReadBox(ref reader, position, meta.End, out IsoBox child); i++)
        {
            if (child.Type == Pitm)
            {
                primary = ReadPrimaryItem(ref reader, child);
            }
            else if (child.Type == Iprp)
            {
                iprp = child;
                haveIprp = true;
            }

            position = child.End;
        }

        return haveIprp && TryFindChild(ref reader, iprp.Payload, iprp.End, Ipco, out ipco);
    }

    // pitm: version and flags, then the item id (16 bits in version 0, 32 bits later).
    private static uint ReadPrimaryItem(ref SniffReader reader, IsoBox pitm)
    {
        if (!reader.TryReadByte(pitm.Payload, out byte version))
        {
            return 0;
        }

        if (version == 0)
        {
            return reader.TryReadUInt16(pitm.Payload + 4, bigEndian: true, out ushort small) ? small : 0u;
        }

        return reader.TryReadUInt32(pitm.Payload + 4, bigEndian: true, out uint large) ? large : 0u;
    }

    // ipma: version, flags, entry count, then per item: item id, association count, associations (7 or 15 bit index).
    private static int FindAssociations(ref SniffReader reader, IsoBox iprp, uint primary, ref Associations buffer)
    {
        Span<ushort> associations = buffer;
        long position = iprp.Payload;
        for (int box = 0; box < MaxBoxes && TryReadBox(ref reader, position, iprp.End, out IsoBox child); box++)
        {
            position = child.End;
            if (child.Type != Ipma || !reader.TryRead(child.Payload, 8, out ReadOnlySpan<byte> header))
            {
                continue;
            }

            int version = header[0];
            bool wide = (header[3] & 1) != 0;
            uint entries = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(4));
            int idSize = version < 1 ? 2 : 4;
            int indexSize = wide ? 2 : 1;
            long cursor = child.Payload + 8;
            for (long entry = 0; entry < Math.Min(entries, MaxAssociationEntries) && cursor < child.End; entry++)
            {
                if (!reader.TryRead(cursor, idSize + 1, out ReadOnlySpan<byte> item))
                {
                    break;
                }

                uint id = idSize == 2 ? BinaryPrimitives.ReadUInt16BigEndian(item) : BinaryPrimitives.ReadUInt32BigEndian(item);
                int count = item[idSize];
                cursor += idSize + 1;
                if (id != primary)
                {
                    cursor += (long)count * indexSize;
                    continue;
                }

                int found = 0;
                for (int k = 0; k < count && found < associations.Length; k++)
                {
                    if (!reader.TryRead(cursor + ((long)k * indexSize), indexSize, out ReadOnlySpan<byte> index))
                    {
                        break;
                    }

                    associations[found++] = wide ? (ushort)(BinaryPrimitives.ReadUInt16BigEndian(index) & 0x7FFF) : (ushort)(index[0] & 0x7F);
                }

                return found;
            }
        }

        return 0;
    }

    // Applies one property box to the state. With preferLargest, a later ispe replaces an earlier one only when it is larger.
    private static void Apply(ref SniffReader reader, IsoBox property, bool preferLargest, ref PropertyState state)
    {
        switch (property.Type)
        {
            case Ispe:
                if (property.Length >= 12 && reader.TryRead(property.Payload + 4, 8, out ReadOnlySpan<byte> size))
                {
                    uint width = BinaryPrimitives.ReadUInt32BigEndian(size);
                    uint height = BinaryPrimitives.ReadUInt32BigEndian(size.Slice(4));
                    if (width != 0 && height != 0 && (!preferLargest || (ulong)width * height > (ulong)state.Width * state.Height))
                    {
                        state.Width = width;
                        state.Height = height;
                    }
                }

                break;
            case Pixi:
                if (state.Channels == 0 && property.Length >= 6 && reader.TryRead(property.Payload + 4, 2, out ReadOnlySpan<byte> pixel) && pixel[0] > 0 && pixel[0] <= 4)
                {
                    state.Channels = pixel[0];
                    state.Bits = pixel[1];
                }

                break;
            case Colr:
                ApplyColor(ref reader, property, ref state);
                break;
            case Irot:
                if (property.Length >= 1 && reader.TryReadByte(property.Payload, out byte angle))
                {
                    // The angle counts anticlockwise quarter turns.
                    ExifOrientation rotation = (angle & 3) switch
                    {
                        1 => ExifOrientation.Rotate270,
                        2 => ExifOrientation.Rotate180,
                        3 => ExifOrientation.Rotate90,
                        _ => ExifOrientation.Normal,
                    };

                    state.Orientation = Compose(state.Orientation, rotation);
                }

                break;
            case Imir:
                if (property.Length >= 1 && reader.TryReadByte(property.Payload, out byte axis))
                {
                    // Axis 0 mirrors about a vertical axis (left and right swap), axis 1 about a horizontal axis.
                    state.Orientation = Compose(state.Orientation, (axis & 1) == 0 ? ExifOrientation.FlipHorizontal : ExifOrientation.FlipVertical);
                }

                break;
            default:
                break;
        }
    }

    // colr: 'nclx' (primaries, transfer, matrix, range) or an ICC profile ('prof', 'rICC').
    private static void ApplyColor(ref SniffReader reader, IsoBox property, ref PropertyState state)
    {
        if (property.Length < 4 || !reader.TryReadUInt32(property.Payload, bigEndian: true, out uint kind))
        {
            return;
        }

        if (kind is Prof or RIcc)
        {
            state.HasIcc = true;
        }
        else if (kind == Nclx && state.Transfer == 0 && property.Length >= 10 && reader.TryRead(property.Payload + 4, 6, out ReadOnlySpan<byte> nclx))
        {
            state.Transfer = BinaryPrimitives.ReadUInt16BigEndian(nclx.Slice(2));
            state.Matrix = BinaryPrimitives.ReadUInt16BigEndian(nclx.Slice(4));
        }
    }

    // Without an association for the primary item, every property is considered and the largest ispe wins.
    private static void ApplyAll(ref SniffReader reader, IsoBox ipco, ref PropertyState state)
    {
        long position = ipco.Payload;
        for (int i = 0; i < MaxProperties && TryReadBox(ref reader, position, ipco.End, out IsoBox property); i++)
        {
            Apply(ref reader, property, preferLargest: true, ref state);
            position = property.End;
        }
    }

    // An auxiliary-type property naming an alpha plane (the MPEG and HEVC URNs) means the image has transparency.
    private static bool HasAlphaPlane(ref SniffReader reader, IsoBox ipco)
    {
        long position = ipco.Payload;
        for (int i = 0; i < MaxProperties && TryReadBox(ref reader, position, ipco.End, out IsoBox property); i++)
        {
            position = property.End;
            if (property.Type != AuxC)
            {
                continue;
            }

            long length = Math.Min(property.End - (property.Payload + 4), 96);
            if (length > 0 && reader.TryRead(property.Payload + 4, (int)length, out ReadOnlySpan<byte> urn)
                && (urn.IndexOf("auxiliary:alpha"u8) >= 0 || urn.IndexOf("hevc:2015:auxid:1"u8) >= 0))
            {
                return true;
            }
        }

        return false;
    }

    // The property at a 1-based index of a property container.
    private static bool TryGetChild(ref SniffReader reader, IsoBox container, int index, out IsoBox child)
    {
        child = default;
        if (index < 1 || index > MaxProperties)
        {
            return false;
        }

        long position = container.Payload;
        for (int i = 1; i <= index; i++)
        {
            if (!TryReadBox(ref reader, position, container.End, out child))
            {
                return false;
            }

            position = child.End;
        }

        return true;
    }

    private static bool TryFindChild(ref SniffReader reader, long start, long end, uint type, out IsoBox box)
    {
        long position = start;
        for (int i = 0; i < MaxBoxes && TryReadBox(ref reader, position, end, out box); i++)
        {
            if (box.Type == type)
            {
                return true;
            }

            position = box.End;
        }

        box = default;
        return false;
    }

    // A box header: 32-bit size (1 = a 64-bit size follows, 0 = to the end of the container) and the type. A box that
    // claims to extend past its container is cut at the container's end.
    private static bool TryReadBox(ref SniffReader reader, long position, long limit, out IsoBox box)
    {
        box = default;
        if (position < 0 || position + 8 > limit || !reader.TryRead(position, 8, out ReadOnlySpan<byte> header))
        {
            return false;
        }

        uint size32 = BinaryPrimitives.ReadUInt32BigEndian(header);
        uint type = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(4));
        long headerLength = 8;
        long size;
        if (size32 == 1)
        {
            if (!reader.TryReadUInt64(position + 8, bigEndian: true, out ulong large) || large < 16 || large > long.MaxValue)
            {
                return false;
            }

            size = (long)large;
            headerLength = 16;
        }
        else if (size32 == 0)
        {
            size = limit - position;
        }
        else if (size32 < 8)
        {
            return false;
        }
        else
        {
            size = size32;
        }

        long end = size > limit - position ? limit : position + size;
        if (end < position + headerLength)
        {
            return false;
        }

        box = new IsoBox(type, position + headerLength, end);
        return true;
    }

    // The orientation a transform produces when applied after the one already present, as the product of the 2 x 2
    // matrices of the eight Exif orientations.
    private static ExifOrientation Compose(ExifOrientation first, ExifOrientation then)
    {
        (int a, int b, int c, int d) = MatrixOf(first);
        (int p, int q, int r, int s) = MatrixOf(then);
        int ra = (p * a) + (q * c);
        int rb = (p * b) + (q * d);
        int rc = (r * a) + (s * c);
        int rd = (r * b) + (s * d);
        for (int value = 1; value <= 8; value++)
        {
            if (MatrixOf((ExifOrientation)value) == (ra, rb, rc, rd))
            {
                return (ExifOrientation)value;
            }
        }

        return ExifOrientation.Unspecified;
    }

    // The matrix that maps a stored pixel position to its displayed position (x to the right, y downwards).
    private static (int A, int B, int C, int D) MatrixOf(ExifOrientation orientation)
    {
        switch (orientation)
        {
            case ExifOrientation.FlipHorizontal:
                return (-1, 0, 0, 1);
            case ExifOrientation.Rotate180:
                return (-1, 0, 0, -1);
            case ExifOrientation.FlipVertical:
                return (1, 0, 0, -1);
            case ExifOrientation.Transpose:
                return (0, 1, 1, 0);
            case ExifOrientation.Rotate90:
                return (0, -1, 1, 0);
            case ExifOrientation.Transverse:
                return (0, -1, -1, 0);
            case ExifOrientation.Rotate270:
                return (0, 1, -1, 0);
            default:
                return (1, 0, 0, 1);
        }
    }

    private readonly struct IsoBox
    {
        internal IsoBox(uint type, long payload, long end)
        {
            Type = type;
            Payload = payload;
            End = end;
        }

        internal uint Type { get; }

        internal long Payload { get; }

        internal long End { get; }

        internal long Length => End - Payload;
    }

    [InlineArray(MaxAssociations)]
    private struct Associations
    {
        private ushort _element;
    }

    private struct PropertyState
    {
        internal uint Width;
        internal uint Height;
        internal int Channels;
        internal int Bits;
        internal ushort Transfer;

        // The matrix coefficients of an nclx colour box; -1 when none was seen.
        internal int Matrix;
        internal bool HasIcc;
        internal ExifOrientation Orientation;
    }
}
