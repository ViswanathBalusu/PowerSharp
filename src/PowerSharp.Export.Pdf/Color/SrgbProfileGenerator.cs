// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Export.Pdf.Color;

/// <summary>
/// Generates the sRGB ICC profile that every PDF/A output intent points to (spec 27 FR-PDF-301, section 6.13). The profile is an ICC
/// version 2.1 display profile (ICC.1:2001-04) with the sRGB parameters of IEC 61966-2-1: the D65 white point, the primaries adapted to the
/// D50 profile connection space with the Bradford transform, and one 1,024-entry <c>curv</c> table of the sRGB transfer function that the
/// red, green and blue tone curves share. The bytes are built from constants and cached; no profile file is shipped.
/// </summary>
/// <remarks>
/// The output is byte-stable on every platform: the creation date is fixed, the profile ID is zero (an ICC 2.x profile need not carry
/// one), the colorant and white-point values are converted from ten-thousandths to s15Fixed16 with integer arithmetic, and the curve is
/// evaluated with <see cref="SrgbTransfer"/>, whose power function is <c>DeterministicMath.Pow</c>. The profile is 2,524 bytes long.
/// </remarks>
internal static class SrgbProfileGenerator
{
    /// <summary>The text of the profile description, of the output intent <c>/OutputConditionIdentifier</c> and of its <c>/Info</c> entry.</summary>
    public const string Description = "sRGB IEC61966-2.1";

    /// <summary>The number of colour components of the profile, the <c>/N</c> entry of the <c>ICCBased</c> stream and of the output intent.</summary>
    public const int ComponentCount = 3;

    /// <summary>The number of entries of the shared transfer-function table.</summary>
    public const int CurveEntryCount = 1024;

    /// <summary>The length of the profile header in bytes (ICC.1 section 7.2).</summary>
    public const int HeaderLength = 128;

    /// <summary>The largest size in bytes the profile may have; spec 27 FR-PDF-301 asks for less than 4 KiB.</summary>
    public const int MaxLength = 4096;

    private const string Copyright = "No copyright, use freely";

    private const int TagCount = 9;
    private const int TagTableLength = 4 + (TagCount * 12);

    // The date of the profile is fixed for determinism (spec 27 section 6.13).
    private const ushort CreationYear = 2026;
    private const ushort CreationMonth = 1;
    private const ushort CreationDay = 1;

    // ICC.1 section 7.2: the profile connection space illuminant D50 as s15Fixed16 (0.9642, 1.0, 0.8249).
    private const int IlluminantX = 0x0000F6D6;
    private const int IlluminantY = 0x00010000;
    private const int IlluminantZ = 0x0000D32D;

    // Spec 27 section 6.13, in ten-thousandths: the white point D65 and the Bradford-adapted colorants.
    private static ReadOnlySpan<int> WhitePoint => [9505, 10000, 10891];

    private static ReadOnlySpan<int> RedColorant => [4361, 2225, 139];

    private static ReadOnlySpan<int> GreenColorant => [3851, 7169, 971];

    private static ReadOnlySpan<int> BlueColorant => [1431, 606, 7141];

    private static readonly byte[] s_profile = Build();

    /// <summary>Gets the generated profile. The same array is returned every time; callers must not change it.</summary>
    public static ReadOnlyMemory<byte> Profile => s_profile;

    private static byte[] Build()
    {
        // desc (ICC.1 section 6.5.17): signature, reserved, ASCII count with the terminator, the text, an empty Unicode
        // part (language code, count) and an empty ScriptCode part (code, count, 67 bytes).
        int descriptionSize = 12 + (Description.Length + 1) + 4 + 4 + 2 + 1 + 67;
        int copyrightSize = 8 + (Copyright.Length + 1);
        const int XyzSize = 20;
        int curveSize = 12 + (CurveEntryCount * 2);

        int descriptionOffset = HeaderLength + TagTableLength;
        int copyrightOffset = descriptionOffset + Align(descriptionSize);
        int whitePointOffset = copyrightOffset + Align(copyrightSize);
        int redOffset = whitePointOffset + Align(XyzSize);
        int greenOffset = redOffset + Align(XyzSize);
        int blueOffset = greenOffset + Align(XyzSize);
        int curveOffset = blueOffset + Align(XyzSize);
        int total = curveOffset + Align(curveSize);

        byte[] profile = new byte[total];
        Span<byte> bytes = profile;

        WriteHeader(bytes, total);

        // The tag table (ICC.1 section 7.3): the count, then signature, offset and size of every tag. The three tone curves share one element.
        BinaryPrimitives.WriteUInt32BigEndian(bytes[128..], TagCount);
        Span<byte> table = bytes[132..];
        WriteTagEntry(table, 0, "desc"u8, descriptionOffset, descriptionSize);
        WriteTagEntry(table, 1, "cprt"u8, copyrightOffset, copyrightSize);
        WriteTagEntry(table, 2, "wtpt"u8, whitePointOffset, XyzSize);
        WriteTagEntry(table, 3, "rXYZ"u8, redOffset, XyzSize);
        WriteTagEntry(table, 4, "gXYZ"u8, greenOffset, XyzSize);
        WriteTagEntry(table, 5, "bXYZ"u8, blueOffset, XyzSize);
        WriteTagEntry(table, 6, "rTRC"u8, curveOffset, curveSize);
        WriteTagEntry(table, 7, "gTRC"u8, curveOffset, curveSize);
        WriteTagEntry(table, 8, "bTRC"u8, curveOffset, curveSize);

        WriteDescription(bytes[descriptionOffset..]);
        WriteText(bytes[copyrightOffset..]);
        WriteXyz(bytes[whitePointOffset..], WhitePoint);
        WriteXyz(bytes[redOffset..], RedColorant);
        WriteXyz(bytes[greenOffset..], GreenColorant);
        WriteXyz(bytes[blueOffset..], BlueColorant);
        WriteCurve(bytes[curveOffset..]);
        return profile;
    }

    private static int Align(int size)
    {
        return (size + 3) & ~3;
    }

    private static void WriteHeader(Span<byte> bytes, int total)
    {
        BinaryPrimitives.WriteUInt32BigEndian(bytes[0..], (uint)total);

        // Bytes 4..7 (preferred CMM) stay zero: the profile prefers no colour management module.
        BinaryPrimitives.WriteUInt32BigEndian(bytes[8..], 0x02100000); // version 2.1.0
        "mntr"u8.CopyTo(bytes[12..]); // display device profile
        "RGB "u8.CopyTo(bytes[16..]); // data colour space
        "XYZ "u8.CopyTo(bytes[20..]); // profile connection space
        BinaryPrimitives.WriteUInt16BigEndian(bytes[24..], CreationYear);
        BinaryPrimitives.WriteUInt16BigEndian(bytes[26..], CreationMonth);
        BinaryPrimitives.WriteUInt16BigEndian(bytes[28..], CreationDay);

        // Hour, minute and second (bytes 30..35) are zero.
        "acsp"u8.CopyTo(bytes[36..]);

        // Bytes 40..63 (platform, flags, manufacturer, model, attributes) stay zero: reflective, glossy, positive, colour.
        // Bytes 64..67: rendering intent 0, perceptual.
        BinaryPrimitives.WriteInt32BigEndian(bytes[68..], IlluminantX);
        BinaryPrimitives.WriteInt32BigEndian(bytes[72..], IlluminantY);
        BinaryPrimitives.WriteInt32BigEndian(bytes[76..], IlluminantZ);
        "PSHP"u8.CopyTo(bytes[80..]); // creator
    }

    private static void WriteTagEntry(Span<byte> table, int index, ReadOnlySpan<byte> signature, int offset, int size)
    {
        Span<byte> entry = table.Slice(index * 12, 12);
        signature.CopyTo(entry);
        BinaryPrimitives.WriteUInt32BigEndian(entry[4..], (uint)offset);
        BinaryPrimitives.WriteUInt32BigEndian(entry[8..], (uint)size);
    }

    private static void WriteDescription(Span<byte> destination)
    {
        "desc"u8.CopyTo(destination);
        BinaryPrimitives.WriteUInt32BigEndian(destination[8..], (uint)(Description.Length + 1));
        WriteAscii(destination[12..], Description);

        // The Unicode and ScriptCode parts are empty: language code 0, count 0, script code 0, count 0 and a 67-byte zero text; the bytes are
        // already zero.
    }

    private static void WriteText(Span<byte> destination)
    {
        "text"u8.CopyTo(destination);
        WriteAscii(destination[8..], Copyright);
    }

    private static void WriteAscii(Span<byte> destination, string text)
    {
        for (int index = 0; index < text.Length; index++)
        {
            destination[index] = (byte)text[index];
        }
    }

    private static void WriteXyz(Span<byte> destination, ReadOnlySpan<int> tenThousandths)
    {
        "XYZ "u8.CopyTo(destination);
        for (int index = 0; index < 3; index++)
        {
            BinaryPrimitives.WriteInt32BigEndian(destination[(8 + (index * 4))..], ToFixed(tenThousandths[index]));
        }
    }

    // value / 10,000 as s15Fixed16, rounded half up, in integer arithmetic.
    private static int ToFixed(int tenThousandths)
    {
        return (int)((((long)tenThousandths * 65536) + 5000) / 10000);
    }

    private static void WriteCurve(Span<byte> destination)
    {
        "curv"u8.CopyTo(destination);
        BinaryPrimitives.WriteUInt32BigEndian(destination[8..], CurveEntryCount);
        for (int index = 0; index < CurveEntryCount; index++)
        {
            double linear = SrgbTransfer.Decode(index / (double)(CurveEntryCount - 1));
            BinaryPrimitives.WriteUInt16BigEndian(destination[(12 + (index * 2))..], (ushort)((linear * 65535.0) + 0.5));
        }
    }
}
