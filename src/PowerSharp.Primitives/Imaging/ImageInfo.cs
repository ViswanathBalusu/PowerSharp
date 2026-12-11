// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Primitives.Imaging;

/// <summary>
/// What the header of an encoded image states, read without decoding it (spec 14 section 3.4, FR-IMG-171).
/// </summary>
/// <remarks>
/// A value the header does not state is <c>0</c>, <see langword="null"/>, <see cref="ImageColorType.Unknown"/> or
/// <see cref="ExifOrientation.Unspecified"/>; the sniffer never invents a default (the 96 DPI default of spec 14
/// section 6.1 is applied by consumers).
/// </remarks>
/// <param name="Format">The format the bytes were identified as.</param>
/// <param name="PixelWidth">The width in pixels; 0 when the format has no pixel size (SVG, WMF).</param>
/// <param name="PixelHeight">The height in pixels; 0 when the format has no pixel size (SVG, WMF).</param>
/// <param name="DpiX">The horizontal resolution in dots per inch; 0 when unspecified or outside 1 to 100,000.</param>
/// <param name="DpiY">The vertical resolution in dots per inch; 0 when unspecified or outside 1 to 100,000.</param>
/// <param name="BitsPerSample">The bits per colour sample; 0 when the header does not state it.</param>
/// <param name="SamplesPerPixel">The samples per pixel, alpha included when it is stored in the pixel; 0 when unstated.</param>
/// <param name="ColorType">The colour model.</param>
/// <param name="HasAlpha">Whether the image has transparency; <see langword="null"/> when the header does not say.</param>
/// <param name="FrameCount">
/// The number of images or frames, at least 1; icon directories count their entries. 0 when the header says the image is
/// animated without stating the number of frames.
/// </param>
/// <param name="IsAnimated">Whether the image is an animation.</param>
/// <param name="IsInterlacedOrProgressive">Whether the pixel data is interlaced (PNG, GIF) or progressive (JPEG).</param>
/// <param name="Orientation">The Exif or container orientation.</param>
/// <param name="HasIccProfile">Whether an embedded ICC profile is present.</param>
/// <param name="IsHdr">Whether the header marks high-dynamic-range content (PQ or HLG transfer).</param>
/// <param name="VectorSizePoints">The intrinsic size in points of a vector image (EMF frame, WMF box, SVG, PICT frame); <see langword="null"/> when none.</param>
public sealed record ImageInfo(
    ImageFormat Format,
    int PixelWidth,
    int PixelHeight,
    double DpiX,
    double DpiY,
    int BitsPerSample,
    int SamplesPerPixel,
    ImageColorType ColorType,
    bool? HasAlpha,
    int FrameCount,
    bool IsAnimated,
    bool IsInterlacedOrProgressive,
    ExifOrientation Orientation,
    bool HasIccProfile,
    bool IsHdr,
    SizeF? VectorSizePoints);
