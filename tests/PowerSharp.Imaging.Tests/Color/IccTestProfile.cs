// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Imaging.Tests.Color;

/// <summary>Builds synthetic profiles after the layout of ICC.1:2022 clause 7, so that no profile of a third party is needed.</summary>
internal static class IccTestProfile
{
    internal static readonly double[] WideGamut = [0.60974, 0.31111, 0.01947, 0.20528, 0.62567, 0.06087, 0.14919, 0.06322, 0.74457];

    internal static readonly double[] SecondGamut = [0.51512, 0.24120, -0.00105, 0.29198, 0.69225, 0.04189, 0.15710, 0.06657, 0.78407];

    internal static byte[] Build(string space, string pcs, int major, params (string Signature, byte[] Data)[] tags)
    {
        int offset = 128 + 4 + (tags.Length * 12);
        var table = new List<byte>();
        var body = new List<byte>();
        table.AddRange(U32((uint)tags.Length));
        foreach ((string signature, byte[] data) in tags)
        {
            table.AddRange(Encoding.ASCII.GetBytes(signature));
            table.AddRange(U32((uint)(offset + body.Count)));
            table.AddRange(U32((uint)data.Length));
            body.AddRange(data);
            while (body.Count % 4 != 0)
            {
                body.Add(0);
            }
        }

        byte[] profile = [.. new byte[128], .. table, .. body];
        U32((uint)profile.Length).CopyTo(profile, 0);
        profile[8] = (byte)major;
        profile[9] = 0x20;
        Encoding.ASCII.GetBytes("mntr").CopyTo(profile, 12);
        Encoding.ASCII.GetBytes(space).CopyTo(profile, 16);
        Encoding.ASCII.GetBytes(pcs).CopyTo(profile, 20);
        Encoding.ASCII.GetBytes("acsp").CopyTo(profile, 36);
        Fixed(0.9642).CopyTo(profile, 68);
        Fixed(1).CopyTo(profile, 72);
        Fixed(0.8249).CopyTo(profile, 76);
        return profile;
    }

    internal static byte[] Rgb(double[] colorants, byte[] curve, int major = 4, params (string Signature, byte[] Data)[] more)
    {
        return Build(
            "RGB ",
            "XYZ ",
            major,
            [
                ("desc", major == 4 ? Localized(("enUS", "Test RGB")) : Description("Test RGB")),
                ("cprt", major == 4 ? Localized(("enUS", "No copyright")) : Text("No copyright")),
                ("wtpt", Xyz(0.9642, 1, 0.8249)),
                ("rXYZ", Xyz(colorants[0], colorants[1], colorants[2])),
                ("gXYZ", Xyz(colorants[3], colorants[4], colorants[5])),
                ("bXYZ", Xyz(colorants[6], colorants[7], colorants[8])),
                ("rTRC", curve),
                ("gTRC", curve),
                ("bTRC", curve),
                .. more,
            ]);
    }

    internal static byte[] Gray(byte[] curve, string pcs = "XYZ ", int major = 4)
    {
        return Build(
            "GRAY",
            pcs,
            major,
            ("desc", major == 4 ? Localized(("enUS", "Test gray")) : Description("Test gray")),
            ("cprt", major == 4 ? Localized(("enUS", "No copyright")) : Text("No copyright")),
            ("wtpt", Xyz(0.9642, 1, 0.8249)),
            ("kTRC", curve));
    }

    internal static byte[] Xyz(double x, double y, double z)
    {
        return [.. "XYZ "u8, 0, 0, 0, 0, .. Fixed(x), .. Fixed(y), .. Fixed(z)];
    }

    internal static byte[] Curve(params ushort[] values)
    {
        var data = new List<byte>([.. "curv"u8, 0, 0, 0, 0, .. U32((uint)values.Length)]);
        foreach (ushort value in values)
        {
            data.Add((byte)(value >> 8));
            data.Add((byte)value);
        }

        return [.. data];
    }

    internal static byte[] Parametric(int function, params double[] parameters)
    {
        var data = new List<byte>([.. "para"u8, 0, 0, 0, 0, 0, (byte)function, 0, 0]);
        foreach (double parameter in parameters)
        {
            data.AddRange(Fixed(parameter));
        }

        return [.. data];
    }

    internal static byte[] Text(string text)
    {
        return [.. "text"u8, 0, 0, 0, 0, .. Encoding.ASCII.GetBytes(text), 0];
    }

    internal static byte[] Description(string text)
    {
        // ASCII count with its NUL, then an empty Unicode and ScriptCode part.
        return [.. "desc"u8, 0, 0, 0, 0, .. U32((uint)text.Length + 1), .. Encoding.ASCII.GetBytes(text), 0, .. new byte[8 + 3 + 67]];
    }

    internal static byte[] Localized(params (string Locale, string Text)[] records)
    {
        var data = new List<byte>([.. "mluc"u8, 0, 0, 0, 0, .. U32((uint)records.Length), .. U32(12)]);
        var strings = new List<byte>();
        foreach ((string locale, string text) in records)
        {
            byte[] encoded = Encoding.BigEndianUnicode.GetBytes(text);
            data.AddRange(Encoding.ASCII.GetBytes(locale));
            data.AddRange(U32((uint)encoded.Length));
            data.AddRange(U32((uint)(16 + (records.Length * 12) + strings.Count)));
            strings.AddRange(encoded);
        }

        return [.. data, .. strings];
    }

    internal static byte[] U32(uint value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] Fixed(double value)
    {
        return U32(unchecked((uint)(int)Math.Round(value * 65536)));
    }

    /// <summary>The profiles whose reference colours <see cref="MatrixTrcTests"/> records.</summary>
    internal static IReadOnlyList<(string Name, byte[] Data)> Corpus()
    {
        ushort[] table = new ushort[33];
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = (ushort)(i * i * 65535 / 1024);
        }

        return
        [
            ("v2-gamma", Rgb(WideGamut, Curve(563), 2)),
            ("v2-table", Rgb(SecondGamut, Curve(table), 2)),
            ("v4-para0", Rgb(WideGamut, Parametric(0, 2.2))),
            ("v4-para1", Rgb(WideGamut, Parametric(1, 2.2, 1.1, -0.1))),
            ("v4-para2", Rgb(SecondGamut, Parametric(2, 2.0, 1.05, -0.08, 0.02))),
            ("v4-para3", Rgb(SecondGamut, Parametric(3, 2.4, 1 / 1.055, 0.055 / 1.055, 1 / 12.92, 0.04045))),
            ("v4-para4", Rgb(WideGamut, Parametric(4, 2.0, 0.9, 0.08, 0.3, 0.1, 0.02, 0.005))),
            ("gray-v2", Gray(Curve(461), "XYZ ", 2)),
            ("gray-v4", Gray(Parametric(3, 2.4, 1 / 1.055, 0.055 / 1.055, 1 / 12.92, 0.04045))),
        ];
    }
}
