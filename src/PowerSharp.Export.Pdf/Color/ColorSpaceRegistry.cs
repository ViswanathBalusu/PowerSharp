// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Color;

/// <summary>The family of a color space that the PDF writer names (ISO 32000-2 section 8.6).</summary>
internal enum PdfColorSpaceKind
{
    /// <summary><c>/DeviceGray</c>, one component.</summary>
    DeviceGray,

    /// <summary><c>/DeviceRGB</c>, three components.</summary>
    DeviceRgb,

    /// <summary><c>/DeviceCMYK</c>, four components.</summary>
    DeviceCmyk,

    /// <summary><c>[/ICCBased stream]</c>, with the component count of the profile.</summary>
    IccBased,

    /// <summary><c>[/Indexed base hival lookup]</c>, one component: the index.</summary>
    Indexed,
}

/// <summary>
/// A color space as the PDF writer refers to it: a device space, which has no object, or an <c>ICCBased</c> or <c>Indexed</c> space, which is
/// an indirect object that holds the color space array.
/// </summary>
/// <param name="Kind">The family of the space.</param>
/// <param name="ComponentCount">The number of components per sample: 1, 3 or 4 for the device and <c>ICCBased</c> spaces, and 1 for <c>Indexed</c>.</param>
/// <param name="ObjectNumber">The object number of the array <c>[/ICCBased n 0 R]</c> or <c>[/Indexed ...]</c>, or 0 for a device space.</param>
/// <param name="DataObjectNumber">The object number of the ICC profile stream or of the lookup table stream, or 0 for a device space.</param>
internal readonly record struct PdfColorSpace(PdfColorSpaceKind Kind, int ComponentCount, int ObjectNumber, int DataObjectNumber)
{
    /// <summary>Gets <c>/DeviceGray</c>.</summary>
    public static PdfColorSpace DeviceGray => new(PdfColorSpaceKind.DeviceGray, 1, 0, 0);

    /// <summary>Gets <c>/DeviceRGB</c>.</summary>
    public static PdfColorSpace DeviceRgb => new(PdfColorSpaceKind.DeviceRgb, 3, 0, 0);

    /// <summary>Gets <c>/DeviceCMYK</c>.</summary>
    public static PdfColorSpace DeviceCmyk => new(PdfColorSpaceKind.DeviceCmyk, 4, 0, 0);

    /// <summary>Gets a value that tells whether this is a device space, which needs no object.</summary>
    public bool IsDevice => Kind is PdfColorSpaceKind.DeviceGray or PdfColorSpaceKind.DeviceRgb or PdfColorSpaceKind.DeviceCmyk;

    /// <summary>Gets the device space that has a number of components.</summary>
    /// <param name="componentCount">1, 3 or 4.</param>
    /// <returns>Gray, RGB or CMYK.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="componentCount"/> is not 1, 3 or 4.</exception>
    public static PdfColorSpace ForComponents(int componentCount)
    {
        return componentCount switch
        {
            1 => DeviceGray,
            3 => DeviceRgb,
            4 => DeviceCmyk,
            _ => throw new ArgumentOutOfRangeException(nameof(componentCount), componentCount, "A color space has 1, 3 or 4 components."),
        };
    }

    /// <summary>
    /// Gets the name under which a content stream selects the space with <c>cs</c> or <c>CS</c>: the name of the device space, which needs no
    /// resource entry, or a <c>CS</c> name that lists the space in the <c>/ColorSpace</c> dictionary of the scope (FR-PDF-085).
    /// </summary>
    /// <param name="resources">The resource scope of the content stream.</param>
    /// <returns>The name without the solidus, such as <c>DeviceRGB</c> or <c>CS1</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resources"/> is <see langword="null"/>.</exception>
    public string GetResourceName(PdfResourceScope resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        return Kind switch
        {
            PdfColorSpaceKind.DeviceGray => "DeviceGray",
            PdfColorSpaceKind.DeviceRgb => "DeviceRGB",
            PdfColorSpaceKind.DeviceCmyk => "DeviceCMYK",
            _ => resources.Use(PdfResourceKind.ColorSpace, ObjectNumber),
        };
    }

    /// <summary>
    /// Writes the space as the value of a <c>/ColorSpace</c> entry, for example of an image: the name of a device space, or a reference to
    /// the array object of the other spaces.
    /// </summary>
    /// <param name="writer">The value writer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public void WriteValue(PdfValueWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        switch (Kind)
        {
            case PdfColorSpaceKind.DeviceGray:
                writer.WriteName("DeviceGray"u8);
                break;
            case PdfColorSpaceKind.DeviceRgb:
                writer.WriteName("DeviceRGB"u8);
                break;
            case PdfColorSpaceKind.DeviceCmyk:
                writer.WriteName("DeviceCMYK"u8);
                break;
            default:
                writer.WriteReference(ObjectNumber);
                break;
        }
    }

    // The base of an Indexed space is written in place: the device name, or the ICCBased array with a reference to the profile stream.
    internal void WriteInline(PdfValueWriter writer)
    {
        if (Kind == PdfColorSpaceKind.IccBased)
        {
            writer.BeginArray();
            writer.WriteName("ICCBased"u8);
            writer.WriteReference(DataObjectNumber);
            writer.EndArray();
        }
        else
        {
            WriteValue(writer);
        }
    }
}

/// <summary>
/// Writes the <c>ICCBased</c> and <c>Indexed</c> color spaces of a document once each (spec 27 FR-PDF-082, FR-PDF-083, FR-PDF-085,
/// FR-PDF-086, section 4.5): an embedded ICC profile becomes a Flate-compressed stream <c>&lt;&lt; /N n /Alternate /DeviceX &gt;&gt;</c> plus the
/// array object <c>[/ICCBased s 0 R]</c>, and a palette becomes a lookup stream plus the array object <c>[/Indexed base hival s 0 R]</c>. A
/// profile or palette that is asked for again, by content and not by array instance, gets the objects of the first request.
/// </summary>
/// <remarks>
/// <para>
/// <b>Validation.</b> The profile is checked before anything is written, with bounded reads only: the header (declared size, <c>acsp</c>
/// signature, version 2 or 4, an input, display, output or color-space class, a <c>GRAY</c>, <c>RGB </c> or <c>CMYK</c> data space, an
/// <c>XYZ </c> or <c>Lab </c> connection space, a rendering intent from 0 to 3), the tag table (every tag inside the profile and behind the
/// table) and the tags that the transform needs (<c>kTRC</c> or <c>A2B0</c> for gray, the three colorants and three curves or <c>A2B0</c> for
/// RGB, <c>A2B0</c> for CMYK). The component count of the profile must equal the component count of the image. A profile that fails any
/// check is dropped: the caller gets the device space for its component count and <c>PS2709</c> is reported, once for each profile and
/// component count (FR-PDF-086). Bytes after the size that the header declares are not part of the profile and are not written.
/// </para>
/// <para>
/// <b>Writing.</b> The objects are written at the first request, as top-level objects, so no other object may be open when
/// <see cref="GetIccBased"/> or <see cref="GetIndexed"/> is called, which holds when the image XObjects are prepared before they are written. An
/// instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class ColorSpaceRegistry
{
    /// <summary>The default limit of the size of an embedded profile in bytes; it equals the default <c>MaxIccBytes</c> of the image limits.</summary>
    public const int DefaultMaxProfileBytes = 4 * 1024 * 1024;

    /// <summary>The most entries an <c>Indexed</c> lookup table has (ISO 32000-2 section 8.6.6.3: <c>hival</c> is at most 255).</summary>
    public const int MaxIndexedEntries = 256;

    private const int HeaderLength = 128;
    private const int TagTableStart = 132;
    private const int TagEntryLength = 12;
    private const ulong FnvOffset = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;

    private readonly PdfObjectWriter _objects;
    private readonly PdfStreamWriter _streams;
    private readonly DiagnosticsReporter? _diagnostics;
    private readonly PdfStreamFilter _lookupFilter;
    private readonly int _maxProfileBytes;
    private readonly Dictionary<ulong, List<ProfileEntry>> _profiles = [];
    private readonly Dictionary<ulong, List<PaletteEntry>> _palettes = [];
    private readonly HashSet<string> _dropped = [];

    /// <summary>Creates a registry.</summary>
    /// <param name="objects">The object layer that numbers and frames the objects.</param>
    /// <param name="streams">The stream writer that writes the profile and lookup streams.</param>
    /// <param name="diagnostics">Receives <c>PS2709</c>; <see langword="null"/> to drop profiles silently.</param>
    /// <param name="lookupFilter">The filter of the <c>Indexed</c> lookup streams, as for page content; ICC profiles are always compressed (FR-PDF-042).</param>
    /// <param name="maxProfileBytes">The largest profile that is embedded; a larger one is dropped.</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> or <paramref name="streams"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxProfileBytes"/> is below 1.</exception>
    public ColorSpaceRegistry(
        PdfObjectWriter objects,
        PdfStreamWriter streams,
        DiagnosticsReporter? diagnostics = null,
        PdfStreamFilter lookupFilter = PdfStreamFilter.Flate,
        int maxProfileBytes = DefaultMaxProfileBytes)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxProfileBytes, 1);
        _objects = objects;
        _streams = streams;
        _diagnostics = diagnostics;
        _lookupFilter = lookupFilter;
        _maxProfileBytes = maxProfileBytes;
    }

    /// <summary>Gets the number of ICC profile streams written.</summary>
    public int IccProfileCount { get; private set; }

    /// <summary>Gets the number of <c>Indexed</c> lookup streams written.</summary>
    public int IndexedCount { get; private set; }

    /// <summary>Gets the number of <c>PS2709</c> drops, once for each profile and component count.</summary>
    public int DroppedProfileCount { get; private set; }

    /// <summary>Gets the <c>ICCBased</c> space of an embedded profile, writing it on the first request, or the device space when the profile is invalid.</summary>
    /// <param name="profile">The bytes of the ICC profile as the image carried them.</param>
    /// <param name="componentCount">The number of components of the image samples: 1, 3 or 4.</param>
    /// <param name="location">Where the image is, for <c>PS2709</c>, or <see langword="null"/>.</param>
    /// <returns>The <c>ICCBased</c> space with <c>/N</c> equal to <paramref name="componentCount"/>; the device space for that count when the profile is dropped.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="componentCount"/> is not 1, 3 or 4.</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public PdfColorSpace GetIccBased(ReadOnlySpan<byte> profile, int componentCount, DiagnosticLocation? location = null)
    {
        var fallback = PdfColorSpace.ForComponents(componentCount);
        ulong hash = Hash(profile, FnvOffset);
        if (profile.Length > _maxProfileBytes)
        {
            Drop("the profile is larger than the limit", hash, componentCount, location);
            return fallback;
        }

        ProfileEntry? entry = FindProfile(hash, profile);
        if (entry is null)
        {
            string? problem = Validate(profile, out int declaredLength, out int components);
            entry = new ProfileEntry(profile.ToArray(), problem, declaredLength, components);
            if (!_profiles.TryGetValue(hash, out List<ProfileEntry>? bucket))
            {
                _profiles.Add(hash, bucket = []);
            }

            bucket.Add(entry);
        }

        if (entry.Problem is not null)
        {
            Drop(entry.Problem, hash, componentCount, location);
            return fallback;
        }

        if (entry.Components != componentCount)
        {
            Drop("the profile has " + entry.Components.ToString(CultureInfo.InvariantCulture) + " components and the image has " + componentCount.ToString(CultureInfo.InvariantCulture), hash, componentCount, location);
            return fallback;
        }

        if (entry.ArrayObject == 0)
        {
            WriteProfile(entry);
        }

        return new PdfColorSpace(PdfColorSpaceKind.IccBased, entry.Components, entry.ArrayObject, entry.StreamObject);
    }

    /// <summary>Gets the <c>Indexed</c> space of a palette over a base space, writing it on the first request.</summary>
    /// <param name="baseSpace">A device or <c>ICCBased</c> space; the lookup entries are samples of this space.</param>
    /// <param name="lookup">The palette: <c>baseSpace.ComponentCount</c> bytes per entry, 1 to 256 entries, one byte per component.</param>
    /// <returns>The <c>Indexed</c> space; <c>hival</c> is the entry count minus 1.</returns>
    /// <exception cref="ArgumentException"><paramref name="baseSpace"/> is not a device or <c>ICCBased</c> space, or the length of <paramref name="lookup"/> is not a positive multiple of the component count of the base.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="lookup"/> has more than 256 entries.</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public PdfColorSpace GetIndexed(PdfColorSpace baseSpace, ReadOnlySpan<byte> lookup)
    {
        if (baseSpace.Kind is not (PdfColorSpaceKind.DeviceGray or PdfColorSpaceKind.DeviceRgb or PdfColorSpaceKind.DeviceCmyk or PdfColorSpaceKind.IccBased)
            || baseSpace.ComponentCount is not (1 or 3 or 4))
        {
            throw new ArgumentException("The base of an Indexed space is a device or ICCBased space.", nameof(baseSpace));
        }

        int components = baseSpace.ComponentCount;
        if (lookup.IsEmpty || lookup.Length % components != 0)
        {
            throw new ArgumentException("The lookup table is not a whole number of entries.", nameof(lookup));
        }

        int entries = lookup.Length / components;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(entries, MaxIndexedEntries, nameof(lookup));

        ulong hash = Hash(lookup, FnvOffset ^ (((ulong)baseSpace.Kind << 32) | (uint)baseSpace.ObjectNumber));
        if (_palettes.TryGetValue(hash, out List<PaletteEntry>? bucket))
        {
            foreach (PaletteEntry candidate in bucket)
            {
                if (candidate.Base == baseSpace && lookup.SequenceEqual(candidate.Lookup))
                {
                    return candidate.Space;
                }
            }
        }

        RequireNoOpenObject();
        int array = _objects.AllocateObjectNumber();
        int stream = _objects.AllocateObjectNumber();
        _ = _streams.Write(stream, lookup, _lookupFilter);
        _objects.WriteObject(array, (Base: baseSpace, Hival: entries - 1, Stream: stream), static (values, state) =>
        {
            values.BeginArray();
            values.WriteName("Indexed"u8);
            state.Base.WriteInline(values);
            values.WriteInteger(state.Hival);
            values.WriteReference(state.Stream);
            values.EndArray();
        });
        IndexedCount++;

        PdfColorSpace space = new(PdfColorSpaceKind.Indexed, 1, array, stream);
        if (bucket is null)
        {
            _palettes.Add(hash, bucket = []);
        }

        bucket.Add(new PaletteEntry(baseSpace, lookup.ToArray(), space));
        return space;
    }

    /// <summary>Gets the <c>[/Indexed /DeviceRGB hival lookup]</c> space of an RGB palette (FR-PDF-083).</summary>
    /// <param name="palette">Three bytes per entry, red, green and blue, 1 to 256 entries.</param>
    /// <returns>The <c>Indexed</c> space.</returns>
    /// <exception cref="ArgumentException">The length of <paramref name="palette"/> is not a positive multiple of 3.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="palette"/> has more than 256 entries.</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public PdfColorSpace GetIndexedRgb(ReadOnlySpan<byte> palette)
    {
        return GetIndexed(PdfColorSpace.DeviceRgb, palette);
    }

    // The checks of the class remarks; returns the reason for a drop or null.
    private static string? Validate(ReadOnlySpan<byte> profile, out int declaredLength, out int components)
    {
        declaredLength = 0;
        components = 0;
        if (profile.Length < TagTableStart)
        {
            return "the profile is shorter than the header and the tag count";
        }

        uint declared = BinaryPrimitives.ReadUInt32BigEndian(profile);
        if (declared < TagTableStart || declared > (uint)profile.Length)
        {
            return "the size in the header is not the size of the profile";
        }

        declaredLength = (int)declared;
        if (!profile.Slice(36, 4).SequenceEqual("acsp"u8))
        {
            return "the header has no acsp signature";
        }

        if (profile[8] is not (2 or 4))
        {
            return "the profile version is not 2 or 4";
        }

        ReadOnlySpan<byte> profileClass = profile.Slice(12, 4);
        if (!(profileClass.SequenceEqual("scnr"u8) || profileClass.SequenceEqual("mntr"u8) || profileClass.SequenceEqual("prtr"u8) || profileClass.SequenceEqual("spac"u8)))
        {
            return "the profile class is not input, display, output or color space";
        }

        ReadOnlySpan<byte> dataSpace = profile.Slice(16, 4);
        if (dataSpace.SequenceEqual("GRAY"u8))
        {
            components = 1;
        }
        else if (dataSpace.SequenceEqual("RGB "u8))
        {
            components = 3;
        }
        else if (dataSpace.SequenceEqual("CMYK"u8))
        {
            components = 4;
        }
        else
        {
            return "the data color space is not gray, RGB or CMYK";
        }

        ReadOnlySpan<byte> connection = profile.Slice(20, 4);
        if (!(connection.SequenceEqual("XYZ "u8) || connection.SequenceEqual("Lab "u8)))
        {
            return "the connection space is not XYZ or Lab";
        }

        if (BinaryPrimitives.ReadUInt32BigEndian(profile[64..]) > 3)
        {
            return "the rendering intent is not 0 to 3";
        }

        uint count = BinaryPrimitives.ReadUInt32BigEndian(profile[HeaderLength..]);
        long tableEnd = TagTableStart + ((long)count * TagEntryLength);
        if (count == 0 || tableEnd > declared)
        {
            return "the tag table does not fit in the profile";
        }

        Tags found = Tags.None;
        for (int index = 0; index < count; index++)
        {
            ReadOnlySpan<byte> entry = profile.Slice(TagTableStart + (index * TagEntryLength), TagEntryLength);
            uint offset = BinaryPrimitives.ReadUInt32BigEndian(entry[4..]);
            uint size = BinaryPrimitives.ReadUInt32BigEndian(entry[8..]);
            if (offset < tableEnd || size < 8 || (long)offset + size > declared)
            {
                return "a tag lies outside the profile or inside the tag table";
            }

            found |= Classify(entry[..4]);
        }

        bool transform = (found & Tags.A2B0) != 0;
        const Tags Matrix = Tags.RedColorant | Tags.GreenColorant | Tags.BlueColorant | Tags.RedCurve | Tags.GreenCurve | Tags.BlueCurve;
        bool usable = components switch
        {
            1 => transform || (found & Tags.GrayCurve) != 0,
            3 => transform || (found & Matrix) == Matrix,
            _ => transform,
        };
        return usable ? null : "the tags that transform to the connection space are missing";
    }

    private static Tags Classify(ReadOnlySpan<byte> signature)
    {
        if (signature.SequenceEqual("A2B0"u8))
        {
            return Tags.A2B0;
        }

        if (signature.SequenceEqual("kTRC"u8))
        {
            return Tags.GrayCurve;
        }

        if (signature.SequenceEqual("rXYZ"u8))
        {
            return Tags.RedColorant;
        }

        if (signature.SequenceEqual("gXYZ"u8))
        {
            return Tags.GreenColorant;
        }

        if (signature.SequenceEqual("bXYZ"u8))
        {
            return Tags.BlueColorant;
        }

        if (signature.SequenceEqual("rTRC"u8))
        {
            return Tags.RedCurve;
        }

        if (signature.SequenceEqual("gTRC"u8))
        {
            return Tags.GreenCurve;
        }

        return signature.SequenceEqual("bTRC"u8) ? Tags.BlueCurve : Tags.None;
    }

    // 64-bit FNV-1a: only the bucket of a lookup, every hit is confirmed by comparing the bytes.
    private static ulong Hash(ReadOnlySpan<byte> data, ulong seed)
    {
        ulong hash = seed;
        foreach (byte value in data)
        {
            hash = (hash ^ value) * FnvPrime;
        }

        return hash;
    }

    private ProfileEntry? FindProfile(ulong hash, ReadOnlySpan<byte> profile)
    {
        if (_profiles.TryGetValue(hash, out List<ProfileEntry>? bucket))
        {
            foreach (ProfileEntry candidate in bucket)
            {
                if (profile.SequenceEqual(candidate.Input))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private void RequireNoOpenObject()
    {
        if (_objects.OpenObjectNumber != 0)
        {
            throw new InvalidOperationException("Object " + _objects.OpenObjectNumber.ToString(CultureInfo.InvariantCulture) + " is open; color spaces are written between objects.");
        }
    }

    private void WriteProfile(ProfileEntry entry)
    {
        RequireNoOpenObject();

        // The array is what the caller names first, so it is numbered first (FR-PDF-022); it refers to the stream.
        int array = _objects.AllocateObjectNumber();
        int stream = _objects.AllocateObjectNumber();
        _ = _streams.Write(
            stream,
            entry.Input.AsSpan(0, entry.DeclaredLength),
            PdfStreamFilter.Flate,
            entry.Components,
            static (values, components) =>
            {
                values.WriteName("N"u8);
                values.WriteInteger(components);
                values.WriteName("Alternate"u8);
                values.WriteName(components switch
                {
                    1 => "DeviceGray"u8,
                    3 => "DeviceRGB"u8,
                    _ => "DeviceCMYK"u8,
                });
            });
        _objects.WriteObject(array, stream, static (values, profileStream) =>
        {
            values.BeginArray();
            values.WriteName("ICCBased"u8);
            values.WriteReference(profileStream);
            values.EndArray();
        });
        entry.ArrayObject = array;
        entry.StreamObject = stream;
        IccProfileCount++;
    }

    // FR-PDF-086: PS2709 for the profile and the component count; the reporter keeps the first of the repeats.
    private void Drop(string reason, ulong hash, int componentCount, DiagnosticLocation? location)
    {
        string key = "PS2709|" + hash.ToString("x16", CultureInfo.InvariantCulture) + "|" + componentCount.ToString(CultureInfo.InvariantCulture);
        if (!_dropped.Add(key))
        {
            return;
        }

        DroppedProfileCount++;
        DiagnosticsReporter? reporter = _diagnostics;
        if (reporter is null)
        {
            return;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.InvalidEmbeddedICCProfileDropped;
        if (reporter.IsEnabled(descriptor))
        {
            ReadOnlySpan<KeyValuePair<string, string>> arguments =
            [
                new KeyValuePair<string, string>("reason", reason),
                new KeyValuePair<string, string>("components", componentCount.ToString(CultureInfo.InvariantCulture)),
            ];
            reporter.Report(descriptor, location, arguments, key);
        }

        reporter.ThrowIfAborted();
    }

    [Flags]
    private enum Tags
    {
        None = 0,
        A2B0 = 1,
        GrayCurve = 2,
        RedColorant = 4,
        GreenColorant = 8,
        BlueColorant = 16,
        RedCurve = 32,
        GreenCurve = 64,
        BlueCurve = 128,
    }

    private sealed class ProfileEntry(byte[] input, string? problem, int declaredLength, int components)
    {
        public byte[] Input { get; } = input;

        public string? Problem { get; } = problem;

        public int DeclaredLength { get; } = declaredLength;

        public int Components { get; } = components;

        public int ArrayObject { get; set; }

        public int StreamObject { get; set; }
    }

    private sealed class PaletteEntry(PdfColorSpace baseSpace, byte[] lookup, PdfColorSpace space)
    {
        public PdfColorSpace Base { get; } = baseSpace;

        public byte[] Lookup { get; } = lookup;

        public PdfColorSpace Space { get; } = space;
    }
}
