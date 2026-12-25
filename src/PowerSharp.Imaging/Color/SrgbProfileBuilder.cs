// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Imaging;

/// <summary>
/// Builds the sRGB profiles that the library embeds (spec 14 FR-IMG-621) from the primaries, white point and transfer function of
/// IEC 61966-2-1, after the layout of ICC.1:2022 (version 4.4) and ICC.1:2001-04 (version 2.4). The files under <c>Resources</c> are its
/// output; the tests compare them with it and write them anew when <c>POWERSHARP_UPDATE_GOLDEN</c> is 1.
/// </summary>
internal static class SrgbProfileBuilder
{
    private const int HeaderSize = 128;
    private const int CurveEntries = 1024;
    private const string Copyright = "Copyright (c) PowerSharp contributors. Licensed under the MIT license.";

    /// <summary>Returns the bytes of the version 4 or version 2 profile; the same on every call and platform.</summary>
    internal static byte[] Build(int majorVersion)
    {
        bool v4 = majorVersion == 4;
        double[] columns = MatrixTrcTransform.SrgbToConnectionSpace();
        double[] adaptation = Bradford.Adaptation(new IccXyz(0.3127 / 0.3290, 1, (1 - 0.3127 - 0.3290) / 0.3290), MatrixTrcTransform.D50);
        byte[] white = Xyz(MatrixTrcTransform.D50.X, MatrixTrcTransform.D50.Y, MatrixTrcTransform.D50.Z);
        byte[] curve = v4 ? ParametricCurve() : TableCurve();
        (string Signature, byte[] Data)[] tags =
        [
            ("desc", v4 ? Localized("PowerSharp sRGB v4") : Description("PowerSharp sRGB v2")),
            ("cprt", v4 ? Localized(Copyright) : Tag("text", [.. Encoding.ASCII.GetBytes(Copyright), 0])),
            ("wtpt", white),
            ("chad", Tag("sf32", Fixed(adaptation))),
            ("rXYZ", Xyz(columns[0], columns[3], columns[6])),
            ("gXYZ", Xyz(columns[1], columns[4], columns[7])),
            ("bXYZ", Xyz(columns[2], columns[5], columns[8])),
            ("rTRC", curve),
            ("gTRC", curve),
            ("bTRC", curve),
        ];

        // Tags with the same data share it; every tag starts at a multiple of 4.
        var table = new List<byte>(U32((uint)tags.Length));
        var body = new List<byte>();
        var offsets = new Dictionary<byte[], int>(ReferenceEqualityComparer.Instance);
        int start = HeaderSize + 4 + (tags.Length * 12);
        foreach ((string signature, byte[] data) in tags)
        {
            if (!offsets.TryGetValue(data, out int offset))
            {
                offset = start + body.Count;
                offsets.Add(data, offset);
                body.AddRange(data);
                body.AddRange(new byte[-data.Length & 3]);
            }

            table.AddRange([.. Encoding.ASCII.GetBytes(signature), .. U32((uint)offset), .. U32((uint)data.Length)]);
        }

        byte[] profile = [.. Header(v4, start + body.Count), .. table, .. body];
        if (v4)
        {
            Identify(profile);
        }

        return profile;
    }

    private static byte[] Header(bool v4, int size)
    {
        byte[] header = new byte[HeaderSize];
        U32((uint)size).CopyTo(header, 0);
        U32(v4 ? 0x04400000u : 0x02400000u).CopyTo(header, 8);
        "mntrRGB XYZ "u8.CopyTo(header.AsSpan(12));

        // The date and time of the profile: 2026-01-01, 00:00:00.
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(24), 2026);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(26), 1);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(28), 1);
        "acsp"u8.CopyTo(header.AsSpan(36));

        // The illuminant of the connection space, D50. The intent (64) is 0, perceptual.
        Fixed([MatrixTrcTransform.D50.X, MatrixTrcTransform.D50.Y, MatrixTrcTransform.D50.Z]).CopyTo(header, 68);
        return header;
    }

    // The profile ID (ICC.1:2022 section 7.2.18): MD5 with the flags, the intent and the ID itself zero, which they are here.
    [SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "ICC.1:2022 defines the profile ID as an MD5; it protects nothing.")]
    private static void Identify(byte[] profile)
    {
        MD5.HashData(profile).CopyTo(profile, 84);
    }

    // Function type 3 with g, a, b, c, d of IEC 61966-2-1.
    private static byte[] ParametricCurve()
    {
        return Tag("para", [0, 3, 0, 0, .. Fixed([2.4, 1 / 1.055, 0.055 / 1.055, 1 / 12.92, 0.04045])]);
    }

    private static byte[] TableCurve()
    {
        byte[] data = new byte[4 + (CurveEntries * 2)];
        BinaryPrimitives.WriteUInt32BigEndian(data, CurveEntries);
        for (int i = 0; i < CurveEntries; i++)
        {
            double value = SrgbTransfer.Decode(i / (double)(CurveEntries - 1));
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(4 + (i * 2)), (ushort)((value * 65535) + 0.5));
        }

        return Tag("curv", data);
    }

    private static byte[] Localized(string text)
    {
        byte[] encoded = Encoding.BigEndianUnicode.GetBytes(text);
        return Tag("mluc", [.. U32(1), .. U32(12), .. "enUS"u8, .. U32((uint)encoded.Length), .. U32(28), .. encoded]);
    }

    // textDescriptionType: the ASCII text with its count and a zero, then an empty Unicode and an empty ScriptCode text.
    private static byte[] Description(string text)
    {
        return Tag("desc", [.. U32((uint)text.Length + 1), .. Encoding.ASCII.GetBytes(text), 0, .. new byte[4 + 4 + 2 + 1 + 67]]);
    }

    private static byte[] Xyz(double x, double y, double z)
    {
        return Tag("XYZ ", Fixed([x, y, z]));
    }

    private static byte[] Tag(string type, ReadOnlySpan<byte> data)
    {
        return [.. Encoding.ASCII.GetBytes(type), 0, 0, 0, 0, .. data];
    }

    private static byte[] Fixed(ReadOnlySpan<double> values)
    {
        byte[] data = new byte[values.Length * 4];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(i * 4), (int)Math.Round(values[i] * 65536, MidpointRounding.AwayFromZero));
        }

        return data;
    }

    private static byte[] U32(uint value)
    {
        byte[] data = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(data, value);
        return data;
    }
}
