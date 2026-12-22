// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;

namespace PowerSharp.Export.Pdf;

/// <summary>The image settings of a PDF export (spec 27 section 3.4).</summary>
public sealed record PdfImageOptions
{
    /// <summary>Gets the quality of images that are encoded as JPEG, 1 to 100. The default is 95.</summary>
    public int JpegQuality { get; init; } = 95;

    /// <summary>
    /// Gets the resolution in dots per inch above which images are reduced at the size they are shown in, 36 to 2,400, or
    /// <see langword="null"/> to keep the resolution of the source. The default is 300.
    /// </summary>
    public float? SufficientResolution { get; init; } = 300f;

    /// <summary>Gets how images are encoded. The default is <see cref="PdfImageCompression.Auto"/>.</summary>
    public PdfImageCompression Compression { get; init; } = PdfImageCompression.Auto;

    /// <summary>Gets a value that tells whether JPEG files are embedded unchanged when nothing has to be done to them. The default is <see langword="true"/>.</summary>
    public bool PassThroughJpeg { get; init; } = true;

    /// <summary>Gets the color that is transparent in images without transparency of their own, or <see langword="null"/> (the default) for none.</summary>
    public ColorKeyMask? TransparentColor { get; init; }

    /// <summary>Gets a value that tells whether EMF and WMF images are drawn as pixels instead of vectors. The default is <see langword="false"/>.</summary>
    public bool MetafilesAsPng { get; init; }

    /// <summary>Gets the resolution of metafiles that are drawn as pixels, 72 to 1,200 dots per inch. The default is 300.</summary>
    public float MetafileRasterDpi { get; init; } = 300f;

    /// <summary>
    /// Gets the resolution of the parts of a page that PDF cannot express as vectors, such as soft shadows, 72 to 1,200 dots per inch. The
    /// default is 300. A limit on the pixels can reduce it (<c>PS2710</c>).
    /// </summary>
    public float RasterIslandDpi { get; init; } = 300f;

    /// <summary>Gets a value that tells whether text in such parts is also written invisibly, so that it can be searched. The default is <see langword="true"/>.</summary>
    public bool InvisibleTextOverIslands { get; init; } = true;

    internal void Validate()
    {
        PdfOptionChecks.Range(JpegQuality, 1, 100, nameof(JpegQuality));
        if (SufficientResolution is { } resolution)
        {
            PdfOptionChecks.Range(resolution, 36f, 2400f, nameof(SufficientResolution));
        }

        PdfOptionChecks.Defined(Compression, nameof(Compression));
        PdfOptionChecks.Range(MetafileRasterDpi, 72f, 1200f, nameof(MetafileRasterDpi));
        PdfOptionChecks.Range(RasterIslandDpi, 72f, 1200f, nameof(RasterIslandDpi));
        if (TransparentColor is { } key)
        {
            PdfOptionChecks.Range(key.Tolerance, 0, 64, nameof(ColorKeyMask.Tolerance));
        }
    }
}

/// <summary>How images are encoded (spec 27 FR-PDF-146 to FR-PDF-148).</summary>
public enum PdfImageCompression
{
    /// <summary>JPEG sources stay JPEG; every other image is encoded without loss.</summary>
    Auto = 0,

    /// <summary>Images that are not embedded unchanged are encoded without loss.</summary>
    Lossless = 1,

    /// <summary>Opaque images that are not embedded unchanged are encoded as JPEG.</summary>
    Jpeg = 2,

    /// <summary>The smallest of the encodings is used.</summary>
    Smallest = 3,
}

/// <summary>A color that is transparent in images (spec 27 FR-PDF-151).</summary>
/// <param name="Color">The color.</param>
/// <param name="Tolerance">How far each 8-bit channel may differ from the color, 0 to 64.</param>
public sealed record ColorKeyMask(ColorF Color, int Tolerance = 0);
