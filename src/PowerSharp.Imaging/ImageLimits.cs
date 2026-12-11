// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging;

/// <summary>
/// The limits of image decoding and interpretation: the imaging view of the limits of chapter 05 (spec 14 section 3.5 and
/// section 8.2, FR-IMG-700). Every value is positive.
/// </summary>
/// <remarks>
/// <para>
/// Decoders compare the size that a header states with <see cref="MaxPixels"/> and <see cref="MaxDimension"/> before they allocate a
/// pixel (FR-IMG-700). <see cref="Action"/> says what happens to an image above one of them: it is decoded at a reduced size
/// (<see cref="LimitAction.Clamp"/>, PS0510) or refused (<see cref="LimitAction.Fail"/>, PS1416 and
/// <see cref="ResourceLimitExceededException"/>). <see cref="From(ResourceLimits)"/> takes the values of an operation's limits.
/// </para>
/// </remarks>
/// <param name="MaxPixels">The most pixels (width times height) of one decoded image; the catalog limit <c>MaxImagePixels</c>.</param>
/// <param name="MaxDimension">The largest width or height of one decoded image; the catalog limit <c>MaxImageDimension</c>.</param>
/// <param name="MaxFrames">The most frames of an animation (GIF, APNG, WebP) that a decoder reads; <c>MaxImageFrames</c>.</param>
/// <param name="MaxTiffPages">The most TIFF pages (image file directories) that a decoder walks; <c>MaxTiffPages</c>.</param>
/// <param name="MaxIfdEntries">The most entries that one TIFF directory may declare; <c>MaxTiffIfdEntries</c>.</param>
/// <param name="MaxIccBytes">The largest ICC profile in bytes; <c>MaxIccProfileBytes</c>.</param>
/// <param name="MaxMetafileRecords">The most records of one metafile; the catalog limit <c>MaxMetafileRecords</c>.</param>
/// <param name="MaxMetafileObjects">The most graphics objects that a metafile may hold at once; <c>MaxMetafileObjects</c>.</param>
/// <param name="MaxStateDepth">The deepest nesting of saved device-context states of a metafile; <c>MaxMetafileStateDepth</c>.</param>
/// <param name="MaxSvgElements">The most elements of one SVG; the catalog limit <c>MaxSvgElements</c>.</param>
/// <param name="MaxSvgDepth">The deepest element nesting of an SVG; <c>MaxSvgDepth</c>.</param>
/// <param name="MaxSvgUseExpansions">The most <c>use</c> expansions of an SVG; <c>MaxSvgUseExpansions</c>.</param>
/// <param name="MaxEntityCharacters">The most characters that entity expansion may produce; <c>MaxSvgEntityCharacters</c>.</param>
/// <param name="MaxNestedImages">The deepest nesting of metafiles and SVG images inside each other.</param>
/// <param name="MaxDecodedTextBytes">The most bytes of text entries that a decoder keeps; <c>MaxImageTextBytes</c>.</param>
public sealed record ImageLimits(
    long MaxPixels = 268_435_456,
    int MaxDimension = 32_768,
    int MaxFrames = 1_000,
    int MaxTiffPages = 10_000,
    int MaxIfdEntries = 4_096,
    int MaxIccBytes = 4 * 1024 * 1024,
    long MaxMetafileRecords = 10_000_000,
    int MaxMetafileObjects = 65_535,
    int MaxStateDepth = 1_024,
    int MaxSvgElements = 1_000_000,
    int MaxSvgDepth = 256,
    int MaxSvgUseExpansions = 100_000,
    int MaxEntityCharacters = 1_000_000,
    int MaxNestedImages = 8,
    long MaxDecodedTextBytes = 1024 * 1024)
{
    private readonly long _maxPixels = Positive(MaxPixels, nameof(MaxPixels));
    private readonly int _maxDimension = Positive(MaxDimension, nameof(MaxDimension));
    private readonly int _maxFrames = Positive(MaxFrames, nameof(MaxFrames));
    private readonly int _maxTiffPages = Positive(MaxTiffPages, nameof(MaxTiffPages));
    private readonly int _maxIfdEntries = Positive(MaxIfdEntries, nameof(MaxIfdEntries));
    private readonly int _maxIccBytes = Positive(MaxIccBytes, nameof(MaxIccBytes));
    private readonly long _maxMetafileRecords = Positive(MaxMetafileRecords, nameof(MaxMetafileRecords));
    private readonly int _maxMetafileObjects = Positive(MaxMetafileObjects, nameof(MaxMetafileObjects));
    private readonly int _maxStateDepth = Positive(MaxStateDepth, nameof(MaxStateDepth));
    private readonly int _maxSvgElements = Positive(MaxSvgElements, nameof(MaxSvgElements));
    private readonly int _maxSvgDepth = Positive(MaxSvgDepth, nameof(MaxSvgDepth));
    private readonly int _maxSvgUseExpansions = Positive(MaxSvgUseExpansions, nameof(MaxSvgUseExpansions));
    private readonly int _maxEntityCharacters = Positive(MaxEntityCharacters, nameof(MaxEntityCharacters));
    private readonly int _maxNestedImages = Positive(MaxNestedImages, nameof(MaxNestedImages));
    private readonly long _maxDecodedTextBytes = Positive(MaxDecodedTextBytes, nameof(MaxDecodedTextBytes));
    private LimitAction _action = LimitAction.Clamp;

    /// <summary>Gets the limits with every value at its default (the <c>Server</c> preset of chapter 05 and the defaults of spec 14 section 8.2).</summary>
    public static ImageLimits Default { get; } = new();

    /// <summary>Gets the most pixels (width times height) of one decoded image. The default is 268,435,456 (256 Mi).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public long MaxPixels
    {
        get => _maxPixels;
        init => _maxPixels = Positive(value, nameof(MaxPixels));
    }

    /// <summary>Gets the largest width or height of one decoded image. The default is 32,768.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public int MaxDimension
    {
        get => _maxDimension;
        init => _maxDimension = Positive(value, nameof(MaxDimension));
    }

    /// <summary>Gets the most frames of an animation that a decoder reads. The default is 1,000.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public int MaxFrames
    {
        get => _maxFrames;
        init => _maxFrames = Positive(value, nameof(MaxFrames));
    }

    /// <summary>Gets the most TIFF pages that a decoder walks. The default is 10,000.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public int MaxTiffPages
    {
        get => _maxTiffPages;
        init => _maxTiffPages = Positive(value, nameof(MaxTiffPages));
    }

    /// <summary>Gets the most entries that one TIFF directory may declare. The default is 4,096.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public int MaxIfdEntries
    {
        get => _maxIfdEntries;
        init => _maxIfdEntries = Positive(value, nameof(MaxIfdEntries));
    }

    /// <summary>Gets the largest ICC profile in bytes. The default is 4 MiB.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public int MaxIccBytes
    {
        get => _maxIccBytes;
        init => _maxIccBytes = Positive(value, nameof(MaxIccBytes));
    }

    /// <summary>Gets the most records of one metafile. The default is 10,000,000.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public long MaxMetafileRecords
    {
        get => _maxMetafileRecords;
        init => _maxMetafileRecords = Positive(value, nameof(MaxMetafileRecords));
    }

    /// <summary>Gets the most graphics objects that a metafile may hold at once. The default is 65,535.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public int MaxMetafileObjects
    {
        get => _maxMetafileObjects;
        init => _maxMetafileObjects = Positive(value, nameof(MaxMetafileObjects));
    }

    /// <summary>Gets the deepest nesting of saved device-context states of a metafile. The default is 1,024.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public int MaxStateDepth
    {
        get => _maxStateDepth;
        init => _maxStateDepth = Positive(value, nameof(MaxStateDepth));
    }

    /// <summary>Gets the most elements of one SVG. The default is 1,000,000.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public int MaxSvgElements
    {
        get => _maxSvgElements;
        init => _maxSvgElements = Positive(value, nameof(MaxSvgElements));
    }

    /// <summary>Gets the deepest element nesting of an SVG. The default is 256.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public int MaxSvgDepth
    {
        get => _maxSvgDepth;
        init => _maxSvgDepth = Positive(value, nameof(MaxSvgDepth));
    }

    /// <summary>Gets the most <c>use</c> expansions of an SVG. The default is 100,000.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public int MaxSvgUseExpansions
    {
        get => _maxSvgUseExpansions;
        init => _maxSvgUseExpansions = Positive(value, nameof(MaxSvgUseExpansions));
    }

    /// <summary>Gets the most characters that entity expansion may produce. The default is 1,000,000.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public int MaxEntityCharacters
    {
        get => _maxEntityCharacters;
        init => _maxEntityCharacters = Positive(value, nameof(MaxEntityCharacters));
    }

    /// <summary>Gets the deepest nesting of metafiles and SVG images inside each other. The default is 8.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public int MaxNestedImages
    {
        get => _maxNestedImages;
        init => _maxNestedImages = Positive(value, nameof(MaxNestedImages));
    }

    /// <summary>Gets the most bytes of text entries that a decoder keeps. The default is 1 MiB.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public long MaxDecodedTextBytes
    {
        get => _maxDecodedTextBytes;
        init => _maxDecodedTextBytes = Positive(value, nameof(MaxDecodedTextBytes));
    }

    /// <summary>
    /// Gets what a decoder does with an image that exceeds <see cref="MaxPixels"/> or <see cref="MaxDimension"/>: reduce it to the
    /// limits (<see cref="LimitAction.Clamp"/>, the default of both catalog limits) or refuse it (<see cref="LimitAction.Fail"/>,
    /// the strict setting of FR-IMG-700).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a defined <see cref="LimitAction"/>.</exception>
    public LimitAction Action
    {
        get => _action;
        init
        {
            if (value is not (LimitAction.Fail or LimitAction.Clamp))
            {
                throw new ArgumentOutOfRangeException(nameof(Action), value, "The value is not a defined LimitAction.");
            }

            _action = value;
        }
    }

    /// <summary>
    /// Takes the image limits of an operation's resource limits (spec 14 section 8.2): the pixel and dimension limits, the metafile and
    /// SVG element limits, and the nesting limit; the other values keep their defaults. <see cref="Action"/> is
    /// <see cref="LimitAction.Fail"/> when either image limit fails, otherwise <see cref="LimitAction.Clamp"/>.
    /// </summary>
    /// <param name="limits">The limits of the operation, for example <see cref="ResourceLimits.Untrusted"/>.</param>
    /// <returns>The image limits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
    public static ImageLimits From(ResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        bool strict = limits.GetAction(LimitIds.MaxImagePixels) == LimitAction.Fail || limits.GetAction(LimitIds.MaxImageDimension) == LimitAction.Fail;
        return new ImageLimits
        {
            MaxPixels = limits.MaxImagePixels,
            MaxDimension = ToInt(limits.MaxImageDimension),
            MaxMetafileRecords = limits.MaxMetafileRecords,
            MaxSvgElements = ToInt(limits.MaxSvgElements),
            MaxNestedImages = limits.MaxMetafileNesting,
            Action = strict ? LimitAction.Fail : LimitAction.Clamp,
        };
    }

    /// <summary>The operation limits that the decoders of one request run under: these image limits on top of the <c>Server</c> preset, without a time limit.</summary>
    internal ResourceLimits ToResourceLimits()
    {
        return ResourceLimits.Server with
        {
            MaxDuration = null,
            MaxImagePixels = MaxPixels,
            MaxImageDimension = MaxDimension,
            MaxMetafileRecords = MaxMetafileRecords,
            MaxSvgElements = MaxSvgElements,
            ActionOverrides = new Dictionary<LimitId, LimitAction>
            {
                [LimitIds.MaxImagePixels] = Action,
                [LimitIds.MaxImageDimension] = Action,
            },
        };
    }

    private static int ToInt(long value)
    {
        return value > int.MaxValue ? int.MaxValue : (int)value;
    }

    private static int Positive(int value, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, name);
        return value;
    }

    private static long Positive(long value, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, name);
        return value;
    }
}
