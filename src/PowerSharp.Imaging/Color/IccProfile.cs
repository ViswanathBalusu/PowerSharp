// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Security.Cryptography;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Imaging;

/// <summary>
/// A version 2 or version 4 ICC profile (ICC.1:2022 and ICC.1:2001-04; spec 14 FR-IMG-610, FR-IMG-618, FR-IMG-622). Instances are
/// immutable and safe to share between threads.
/// </summary>
/// <remarks>
/// A profile is read within <see cref="ImageLimits.MaxIccBytes"/> of <see cref="ImageLimits.Default"/>. The header and the tag table
/// are checked against the size of the profile; the colour tags (<c>XYZ</c> colorants and white point, tone curves, <c>chad</c>) must
/// be well formed, while a damaged description or copyright reads as empty. Bytes after the size that the header states are ignored.
/// </remarks>
public sealed class IccProfile
{
    private const int HeaderSize = 128;
    private const uint FileSignature = 0x61637370; // 'acsp'

    private static readonly Lazy<IccProfile> s_srgb = new(static () => Load("sRGB-v4.icc"));
    private static readonly Lazy<IccProfile> s_srgbV2 = new(static () => Load("sRGB-v2.icc"));

    private readonly Lazy<bool> _isSrgb;
    private readonly Lazy<string> _contentHash;

    private IccProfile(byte[] data)
    {
        Data = data;
        _isSrgb = new Lazy<bool>(() => SrgbDetector.IsSrgb(this));
        _contentHash = new Lazy<string>(() => Convert.ToHexString(SHA256.HashData(data)));
    }

    /// <summary>Gets the version 4 sRGB profile of the library, made from IEC 61966-2-1, for embedding in outputs.</summary>
    public static IccProfile Srgb => s_srgb.Value;

    /// <summary>Gets the version 2 sRGB profile of the library, for outputs that cannot hold version 4, such as PDF/A-1.</summary>
    public static IccProfile SrgbV2 => s_srgbV2.Value;

    /// <summary>Gets the version of the profile.</summary>
    public IccVersion Version { get; private init; }

    /// <summary>Gets the profile or device class.</summary>
    public IccProfileClass Class { get; private init; }

    /// <summary>Gets the data colour space, which is the device side of the transforms.</summary>
    public IccColorSpace ColorSpace { get; private init; }

    /// <summary>Gets the profile connection space: <see cref="IccColorSpace.Xyz"/> or <see cref="IccColorSpace.Lab"/>, except for a DeviceLink profile.</summary>
    public IccColorSpace ConnectionSpace { get; private init; }

    /// <summary>Gets the number of components of the data colour space, or 0 for a space that is not known.</summary>
    public int ComponentCount { get; private init; }

    /// <summary>Gets the rendering intent of the header.</summary>
    public IccRenderingIntent DefaultIntent { get; private init; }

    /// <summary>
    /// Gets the intents that the profile can transform for: those of its AToB and BToA tags (1 serves both colorimetric intents), or
    /// all four for a matrix/TRC or gray TRC profile without such tags.
    /// </summary>
    public IReadOnlyList<IccRenderingIntent> SupportedIntents { get; private set; } = [];

    /// <summary>Gets the description of the profile, empty when it has none that can be read.</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>Gets the profile ID of the header (an MD5 of the profile), or an empty value when the header states none.</summary>
    public ReadOnlyMemory<byte> Id { get; private init; }

    /// <summary>
    /// Gets a value that tells whether the profile is an RGB matrix/TRC profile whose primaries, white point and tone curves are within
    /// 0.5% of those of sRGB, so that its colours need no conversion.
    /// </summary>
    public bool IsSrgbEquivalent => _isSrgb.Value;

    /// <summary>Gets the bytes of the profile, as many as its header states.</summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>Gets the SHA-256 of <see cref="Data"/> in hexadecimal digits.</summary>
    internal string ContentHash => _contentHash.Value;

    /// <summary>Gets the copyright text, empty when it has none that can be read.</summary>
    internal string Copyright { get; private set; } = string.Empty;

    /// <summary>Gets the media white point (<c>wtpt</c>).</summary>
    internal IccXyz? MediaWhitePoint { get; private set; }

    /// <summary>Gets the chromatic adaptation matrix (<c>chad</c>), row by row.</summary>
    internal double[]? ChromaticAdaptation { get; private set; }

    /// <summary>Gets the matrix columns <c>rXYZ</c>, <c>gXYZ</c> and <c>bXYZ</c>, or <see langword="null"/> unless all are present.</summary>
    internal IccXyz[]? Colorants { get; private set; }

    /// <summary>Gets <c>rTRC</c>, <c>gTRC</c> and <c>bTRC</c>, or <see langword="null"/> unless all are present.</summary>
    internal IccCurve[]? ColorCurves { get; private set; }

    /// <summary>Gets <c>kTRC</c>.</summary>
    internal IccCurve? GrayCurve { get; private set; }

    /// <summary>Gets a value that tells whether the profile converts through three colorants and three tone curves.</summary>
    internal bool IsMatrixTrc => HasDeviceToPcs && ColorSpace == IccColorSpace.Rgb && ConnectionSpace == IccColorSpace.Xyz && Colorants is not null && ColorCurves is not null;

    /// <summary>Gets a value that tells whether the profile converts through a gray tone curve.</summary>
    internal bool IsGrayTrc => HasDeviceToPcs && ColorSpace == IccColorSpace.Gray && ConnectionSpace is IccColorSpace.Xyz or IccColorSpace.Lab && GrayCurve is not null;

    /// <summary>Gets the elements 'A2B0', 'A2B1' and 'A2B2', of which one that the profile does not have is empty. They are read when a transform is built.</summary>
    internal ReadOnlyMemory<byte>[] DeviceToConnection { get; } = new ReadOnlyMemory<byte>[3];

    /// <summary>Gets a value that tells whether the profile describes a device or a colour space, and not a link, an effect or named colours.</summary>
    internal bool HasDeviceToPcs => Class is not (IccProfileClass.DeviceLink or IccProfileClass.Abstract or IccProfileClass.NamedColor);

    /// <summary>Reads a profile.</summary>
    /// <param name="data">The profile.</param>
    /// <returns>The profile, which holds a copy of its bytes.</returns>
    /// <exception cref="IccProfileException">The bytes are not a version 2 or 4 profile, are damaged or are larger than the limit.</exception>
    public static IccProfile Parse(ReadOnlySpan<byte> data)
    {
        if (TryParse(data, out IccProfile? profile, out string? error))
        {
            return profile;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.IccProfileIgnored;
        new DiagnosticsReporter(DiagnosticsSinks.Null).ReportAndThrow(descriptor, new IccProfileException(descriptor.Code, error));
        return null!;
    }

    /// <summary>Reads a profile; never throws.</summary>
    /// <param name="data">The profile.</param>
    /// <param name="profile">Receives the profile, or <see langword="null"/>.</param>
    /// <param name="error">Receives what is wrong, or <see langword="null"/>.</param>
    /// <returns>Whether the profile was read.</returns>
    public static bool TryParse(ReadOnlySpan<byte> data, [NotNullWhen(true)] out IccProfile? profile, [NotNullWhen(false)] out string? error)
    {
        profile = null;
        if (data.Length < HeaderSize + 4)
        {
            error = "It is shorter than a header and a tag table.";
            return false;
        }

        uint declared = U32(data, 0);
        if (declared < HeaderSize + 4 || declared > (uint)data.Length)
        {
            error = "The size in its header does not fit the data.";
            return false;
        }

        if (declared > (uint)ImageLimits.Default.MaxIccBytes)
        {
            error = "It is larger than the MaxIccProfileBytes limit.";
            return false;
        }

        if (U32(data, 36) != FileSignature)
        {
            error = "It has no 'acsp' signature.";
            return false;
        }

        if (data[8] is not (2 or 4))
        {
            error = "Its major version is neither 2 nor 4.";
            return false;
        }

        uint count = U32(data, HeaderSize);
        if (count > (declared - HeaderSize - 4) / 12)
        {
            error = "Its tag table does not fit the profile.";
            return false;
        }

        byte[] bytes = data[..(int)declared].ToArray();
        var tags = new Dictionary<uint, ReadOnlyMemory<byte>>();
        for (int i = 0; i < (int)count; i++)
        {
            int entry = HeaderSize + 4 + (i * 12);
            uint offset = U32(bytes, entry + 4);
            uint size = U32(bytes, entry + 8);
            if (offset > declared || size > declared - offset)
            {
                error = "A tag lies outside the profile.";
                return false;
            }

            // The first of two entries with one signature counts.
            tags.TryAdd(U32(bytes, entry), bytes.AsMemory((int)offset, (int)size));
        }

        (IccColorSpace space, int components) = Space(U32(bytes, 16));
        uint intent = U32(bytes, 64) & 0xFFFF;
        ReadOnlyMemory<byte> id = bytes.AsMemory(84, 16);
        var result = new IccProfile(bytes)
        {
            Version = new IccVersion(bytes[8], bytes[9] >> 4, bytes[9] & 15),
            Class = ClassOf(U32(bytes, 12)),
            ColorSpace = space,
            ComponentCount = components,
            ConnectionSpace = Space(U32(bytes, 20)).Space,
            DefaultIntent = intent <= 3 ? (IccRenderingIntent)intent : IccRenderingIntent.Perceptual,
            Id = id.Span.IndexOfAnyExcept((byte)0) < 0 ? default : id,
        };

        if (!result.ReadTags(tags))
        {
            error = "A colour tag is damaged.";
            return false;
        }

        profile = result;
        error = null;
        return true;
    }

    private static IccProfile Load(string name)
    {
        using Stream stream = typeof(IccProfile).Assembly.GetManifestResourceStream("PowerSharp.Imaging.Color." + name)!;
        byte[] data = new byte[stream.Length];
        stream.ReadExactly(data);
        return Parse(data);
    }

    private bool ReadTags(Dictionary<uint, ReadOnlyMemory<byte>> tags)
    {
        if (tags.TryGetValue(0x64657363, out ReadOnlyMemory<byte> tag) && IccTagReader.TryReadText(tag.Span, out string description)) // 'desc'
        {
            Description = description;
        }

        if (tags.TryGetValue(0x63707274, out tag) && IccTagReader.TryReadText(tag.Span, out string copyright)) // 'cprt'
        {
            Copyright = copyright;
        }

        if (tags.TryGetValue(0x77747074, out tag)) // 'wtpt'
        {
            if (!IccTagReader.TryReadXyz(tag.Span, out IccXyz white))
            {
                return false;
            }

            MediaWhitePoint = white;
        }

        if (tags.TryGetValue(0x63686164, out tag)) // 'chad'
        {
            if (!IccTagReader.TryReadMatrix(tag.Span, out double[]? matrix))
            {
                return false;
            }

            ChromaticAdaptation = matrix;
        }

        var colorants = new List<IccXyz>(3);
        foreach (uint signature in (ReadOnlySpan<uint>)[0x7258595A, 0x6758595A, 0x6258595A]) // 'rXYZ', 'gXYZ', 'bXYZ'
        {
            if (tags.TryGetValue(signature, out tag))
            {
                if (!IccTagReader.TryReadXyz(tag.Span, out IccXyz colorant))
                {
                    return false;
                }

                colorants.Add(colorant);
            }
        }

        var curves = new List<IccCurve>(3);
        foreach (uint signature in (ReadOnlySpan<uint>)[0x72545243, 0x67545243, 0x62545243]) // 'rTRC', 'gTRC', 'bTRC'
        {
            if (tags.TryGetValue(signature, out tag))
            {
                if (!IccTagReader.TryReadCurve(tag.Span, out IccCurve? curve))
                {
                    return false;
                }

                curves.Add(curve!);
            }
        }

        if (tags.TryGetValue(0x6B545243, out tag)) // 'kTRC'
        {
            if (!IccTagReader.TryReadCurve(tag.Span, out IccCurve? curve))
            {
                return false;
            }

            GrayCurve = curve;
        }

        Colorants = colorants.Count == 3 ? [.. colorants] : null;
        ColorCurves = curves.Count == 3 ? [.. curves] : null;
        for (uint i = 0; i < 3; i++)
        {
            DeviceToConnection[i] = tags.GetValueOrDefault(0x41324230 + i); // 'A2B0' to 'A2B2'
        }

        SupportedIntents = Intents(tags);
        return true;
    }

    private List<IccRenderingIntent> Intents(Dictionary<uint, ReadOnlyMemory<byte>> tags)
    {
        // 'A2B0' and 'B2A0' are perceptual, 1 colorimetric, 2 saturation.
        var intents = new List<IccRenderingIntent>(4);
        if (tags.ContainsKey(0x41324230) || tags.ContainsKey(0x42324130))
        {
            intents.Add(IccRenderingIntent.Perceptual);
        }

        bool colorimetric = tags.ContainsKey(0x41324231) || tags.ContainsKey(0x42324131);
        if (colorimetric)
        {
            intents.Add(IccRenderingIntent.MediaRelativeColorimetric);
        }

        if (tags.ContainsKey(0x41324232) || tags.ContainsKey(0x42324132))
        {
            intents.Add(IccRenderingIntent.Saturation);
        }

        if (colorimetric)
        {
            intents.Add(IccRenderingIntent.IccAbsoluteColorimetric);
        }

        if (intents.Count == 0 && (IsMatrixTrc || IsGrayTrc))
        {
            intents.AddRange([IccRenderingIntent.Perceptual, IccRenderingIntent.MediaRelativeColorimetric, IccRenderingIntent.Saturation, IccRenderingIntent.IccAbsoluteColorimetric]);
        }

        return intents;
    }

    private static uint U32(ReadOnlySpan<byte> data, int offset)
    {
        return BinaryPrimitives.ReadUInt32BigEndian(data[offset..]);
    }

    private static IccProfileClass ClassOf(uint signature)
    {
        return signature switch
        {
            0x73636E72 => IccProfileClass.Input, // 'scnr'
            0x6D6E7472 => IccProfileClass.Display, // 'mntr'
            0x70727472 => IccProfileClass.Output, // 'prtr'
            0x6C696E6B => IccProfileClass.DeviceLink, // 'link'
            0x73706163 => IccProfileClass.ColorSpace, // 'spac'
            0x61627374 => IccProfileClass.Abstract, // 'abst'
            0x6E6D636C => IccProfileClass.NamedColor, // 'nmcl'
            _ => IccProfileClass.Other,
        };
    }

    private static (IccColorSpace Space, int Components) Space(uint signature)
    {
        // '2CLR' to '9CLR' and 'ACLR' to 'FCLR'.
        if ((signature & 0x00FFFFFF) == 0x00434C52)
        {
            uint digit = signature >> 24;
            if (digit is >= '2' and <= '9')
            {
                return (IccColorSpace.NColor, (int)digit - '0');
            }

            if (digit is >= 'A' and <= 'F')
            {
                return (IccColorSpace.NColor, (int)digit - 'A' + 10);
            }
        }

        return signature switch
        {
            0x47524159 => (IccColorSpace.Gray, 1), // 'GRAY'
            0x52474220 => (IccColorSpace.Rgb, 3), // 'RGB '
            0x434D594B => (IccColorSpace.Cmyk, 4), // 'CMYK'
            0x4C616220 => (IccColorSpace.Lab, 3), // 'Lab '
            0x58595A20 => (IccColorSpace.Xyz, 3), // 'XYZ '
            0x59436272 => (IccColorSpace.Ycc, 3), // 'YCbr'
            0x4C757620 or 0x59787920 or 0x48535620 or 0x484C5320 or 0x434D5920 => (IccColorSpace.Other, 3), // 'Luv ', 'Yxy ', 'HSV ', 'HLS ', 'CMY '
            _ => (IccColorSpace.Other, 0),
        };
    }
}
