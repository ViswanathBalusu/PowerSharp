# 14. Pictures and imaging: codecs, metafiles, SVG

Status: Draft 0.1 · Area code: IMG · Epic: [E14](../backlog/E14-pictures-imaging.md) · Depends on: [01](01-architecture.md), [03](03-display-list.md), [04](04-core-primitives.md), [05](05-diagnostics-limits-resources.md), [06](06-packaging.md), [07](07-document-model.md), [09](09-shapes-geometry.md), [10](10-fill-line-effects-3d.md), [12](12-fonts-text-layout.md), [21](21-pptx-io.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- **Picture model** (document core, `PowerSharp`): the picture frame shape kind (`p:pic`), picture locks, picture non-visual properties, the presentation-wide image collection, image references from every DrawingML blip (embedded, linked, SVG with raster fallback), deduplication by content hash, replace and remove, picture placeholders, crop/fit/size editing, picture compression (on demand and on save), and save-time image services (SVG fallback generation, compression) reached through interfaces the rendering package implements (01 §3.2 pattern).
- **Image header sniffing** (`PowerSharp.Primitives`): format detection and size/DPI/metadata extraction without decoding, used by the document core.
- **Raster codecs** (`PowerSharp.Imaging`), following the latest-standards policy (ADR-0008): PNG 3rd edition (including APNG, `cICP`, `eXIf` and HDR metadata, tone-mapped to SDR), JPEG (T.81/JFIF, Exif 3.0), GIF89a, BMP/DIB, TIFF 6.0 and BigTIFF (including CCITT Group 3/4), ICO/CUR decode and encode as listed; WebP (RFC 9649) decode P1 and encode P2; AVIF 1.1, JPEG XL and HEIC decode P3, transcoded to PNG or JPEG when embedded for compatibility; JPEG XR and PICT decode P3.
- **Metafile interpreters**: WMF, EMF and EMF+ played back into display-list sub-lists ([03](03-display-list.md)), text through the layout engine ([12](12-fonts-text-layout.md)).
- **SVG interpreter**: SVG 1.1 Second Edition static content plus the widely implemented SVG 2 input features listed in section 6.9, into display-list sub-lists; conversion of SVG to native shapes and to EMF.
- **Enhancements beyond parity** (marked "Enhancement:" in requirement rows): content-aware compression (photo versus graphic format choice), lossless DCT-domain JPEG cropping, saliency-based focal points for cover crops, dominant colours and perceptual hashes exposed to agents, near-duplicate image detection, HDR-aware decoding. Image metadata sanitization (Exif GPS and similar) and C2PA provenance on images belong to the document-wide features of chapter 40, which call the primitives defined here.
- **Image processing**: pixel formats and conversions, resampling with SIMD and `TensorPrimitives`, rotation/flip, colour quantization, dithering and thresholding kernels, and the pixel kernels for the DrawingML image effects modelled in [10](10-fill-line-effects-3d.md).
- **Colour management**: ICC v2/v4 parsing, matrix/TRC and gray transforms to sRGB (P1), LUT-based profiles (P2).
- **Image materialization**: the `IImageMaterializer` implementation of [03](03-display-list.md) §4.6.
- **AI surface**: picture operations, image refs, DeckView fields and picture lint, including the measurements behind PSL3826 and PSL3827 of [38](38-ai-agent-interface.md).

Out of scope (and where it lives):

- Picture fill properties (`a:srcRect`, `a:stretch`/`a:fillRect`, `a:tile`, `@dpi`, `@rotWithShape`) and the image-effect model (`a:alphaBiLevel` … `a:tint`): [10](10-fill-line-effects-3d.md). This chapter references the image through `ImageReference` and supplies the pixel kernels.
- Common shape members of `p:pic` (`cNvPr`, `xfrm`, geometry, outline, effects, hyperlinks, placeholder reference): [09](09-shapes-geometry.md), [07](07-document-model.md).
- How picture frames become display-list commands (geometry clip, crop placement, borders, effects): [24](24-scene-construction.md) §S24.05 rules. Raster output files of rendered pages (`RasterOptions`, `TiffOptions`, pixel formats): [25](25-raster-backend.md), which uses the encoders defined here.
- Media posters, OLE preview images, ink and zoom images: [15](15-media-ole-ink-zoom.md) (they reuse `ImageReference`).
- PPT BLIP store and ODP `draw:image` mapping: [22](22-ppt-binary-io.md), [23](23-odp-io.md).
- SVG and EMF export of slides: [29](29-svg-emf-export.md). PDF image embedding: [27](27-pdf-export.md).
- Resource resolution policy and limits framework: [05](05-diagnostics-limits-resources.md). This chapter names its limits and defaults.

## 2. Normative references

| Reference | Clauses used |
|---|---|
| ECMA-376-1:2016 (PresentationML) | elements `p:pic`, `p:nvPicPr`, `p:cNvPicPr`, `p:nvPr`, `p:blipFill`, `p:ph`; attribute `p:presentation@autoCompressPictures` |
| ECMA-376-1:2016 (DrawingML) | elements `a:blip`, `a:picLocks`, `a:extLst`, simple types `ST_BlipCompression`, `ST_Percentage`; §20.1.2.1 (EMU) |
| ECMA-376-2:2021 (OPC) | relationships with `TargetMode="External"`, content types `Default`/`Override` |
| [MS-PPTX] | `p14:defaultImageDpi`, `p14:discardImageEditData` (presentation properties extensions) |
| [MS-ODRAWXML] | `asvg:svgBlip` (namespace `http://schemas.microsoft.com/office/drawing/2016/SVG/main`), `a14:imgProps`, `a14:useLocalDpi` blip extensions |
| [MS-OI29500] | PowerPoint notes on `a:blip`, `p:pic` and image relationships |
| W3C PNG Specification (Third Edition, 2025); ISO/IEC 15948:2004 for reading older files | chunk layout, IHDR, PLTE, tRNS, gAMA, cHRM, sRGB, iCCP, cICP, mDCV, cLLI, eXIf, pHYs, text chunks, filtering (§9), Adam7 interlacing (§8), APNG chunks (acTL, fcTL, fdAT) |
| ITU-R BT.2100; Report ITU-R BT.2390; SMPTE ST 2086; CTA-861.3 | PQ and HLG transfer functions, reference tone mapping (EETF), mastering display and content light level metadata |
| RFC 9649 (WebP) | RIFF container, VP8 (lossy), VP8L (lossless), VP8X extended features, ALPH, ANIM/ANMF |
| AVIF 1.1 (AOMedia); ISO/IEC 18181-1:2024 (JPEG XL); ISO/IEC 23008-12 (HEIF) with ITU-T H.265 | P3 decoders, transcoded on embedding |
| RFC 1950, RFC 1951, RFC 1952 | zlib, Deflate, gzip (via `System.IO.Compression`) |
| ITU-T T.81 / ISO/IEC 10918-1 | JPEG syntax (Annex B), Huffman tables (Annex C), arithmetic coding (Annex D), sequential (Annex F), progressive (Annex G), example tables (Annex K) |
| ITU-T T.871 / ISO/IEC 10918-5 (JFIF) | APP0, YCbCr conversion, density |
| Adobe Technical Note #5116 | APP14 `Adobe` marker transform flag |
| CIPA DC-008-2023 (Exif 3.0); Exif 2.32 and earlier for reading | APP1 Exif, Orientation (tag 0x0112), resolution tags, UTF-8 text tags |
| ICC.1:2022 (v4.4), ICC.1:2001-04 (v2.4) | profile header, tag table, `XYZ `, `curv`, `para`, `mft1`, `mft2`, `mAB `, `mBA `, `chad`; embedding in JPEG APP2 (Annex B) |
| IEC 61966-2-1 | sRGB transfer function and primaries |
| GIF89a Specification (CompuServe, 1990) | blocks, LZW, Graphic Control Extension, interlace; Netscape application extension `NETSCAPE2.0` (loop count; not part of GIF89a; observed with PowerPoint 16.0 build 20625 on 2026-12-22: data sub-block 3, 1, little-endian count; 0 plays for ever, n plays n+1 times, no extension plays once; PowerPoint ignores `ANIMEXTS1.0`) |
| [MS-WMF] | BitmapCoreHeader, BitmapInfoHeader, BitmapV4Header, BitmapV5Header, DeviceIndependentBitmap objects; WMF records (§2.3) |
| TIFF Revision 6.0 (Adobe, 1992); BigTIFF extension (version 43, 64-bit offsets) | baseline, Section 9 (PackBits), Section 13 (LZW), Section 14 (predictor), Section 15 (tiles), Sections 16–22 (CMYK, YCbCr, CIELab) |
| Adobe TIFF Technical Note 2 (2002), Adobe PageMaker 6.0 TIFF Technical Notes | JPEG compression 7, Deflate compression 8 |
| ITU-T T.4, ITU-T T.6 | CCITT Group 3 (MH, MR) and Group 4 (MMR) coding |
| ISO 32000-2:2020 §7.4.6 | `CCITTFaxDecode` filter parameters (K, EndOfLine, EncodedByteAlign, Columns, Rows, EndOfBlock, BlackIs1, DamagedRowsBeforeError) for the container-independent codec |
| Microsoft ICO/CUR container (ICONDIR, ICONDIRENTRY) | icon and cursor files |
| [MS-EMF] | §2.1 enumerations, §2.2 objects, §2.3 records (bitmap, clipping, comment, control, drawing, object creation and manipulation, path bracket, state, transform) |
| [MS-EMFPLUS] | §2.1 enumerations, §2.2 objects, §2.3 records (clipping, comment, control, drawing, object, property, state, transform) |
| SVG 1.1 (Second Edition), W3C 2011 | ch. 5 (structure), 6 (styling), 7 (coordinates, §7.8 preserveAspectRatio, §7.10 units), 8 (paths, §8.3 path data), 9 (shapes), 10 (text), 11 (painting, markers), 13 (gradients, patterns), 14 (clipping, masking), 15 (filters), App. F (§F.2 error processing, §F.6 elliptical arcs) |
| SVG 2 (W3C Candidate Recommendation), informative | only the input features listed in section 6.9.12 that browsers implement (`href` without xlink, `paint-order`, `vector-effect`, `fr`, `auto-start-reverse`, `transform-origin`) |
| CSS 2.1 §6.4.3; Selectors Level 3; CSS Color Module Level 4; CSS Masking Level 1 | specificity, selectors, colour syntax, `mask-type` |
| W3C Filter Effects Module Level 1 | `feGaussianBlur` box-blur approximation, `feDropShadow` |
| W3C Compositing and Blending Level 1 | blend formulas used by SVG `feBlend` and EMF+ |
| Floyd and Steinberg (1976); Bayer (1973); Wu, "Efficient Statistical Computations for Optimal Color Quantization", Graphics Gems II (1991); Otsu (1979) | dithering, quantization, automatic threshold |
| Keys (1981); Mitchell and Netravali (1988) | cubic resampling kernels |

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Image | Encoded bytes stored once in the blob store, identified by `BlobId` (SHA-256), with a sniffed `ImageFormat` |
| Raster image | Decoded pixel grid (`RasterImage`) produced by a codec |
| Vector image | EMF, WMF or SVG image; rendered by interpretation into a display-list sub-list, never rasterized before the backend asks |
| Picture frame | The `p:pic` shape kind that shows one image with a crop, a geometry mask, an outline and effects |
| Image reference | Link from a model node to an image: embedded (`r:embed`), linked (`r:link`, external), or SVG with an embedded raster fallback |
| Natural size | Size of the image at its own resolution: pixels ÷ DPI (96 DPI when unspecified) for raster, frame or `viewBox` for vector |
| Crop | `a:srcRect` insets as fractions of the image; positive crops inward, negative pads outward ([10](10-fill-line-effects-3d.md)) |
| Effective resolution | Visible source pixels ÷ displayed size in inches, per axis; the smaller axis is reported |
| Usage | One model node or preserved payload that references an image |

### 3.2 Invariants

1. Every image used by the model is in exactly one `ImageCollection` (per `Presentation`) and is addressed by its content hash; two usages of byte-identical images share one `PresentationImage`.
2. The core never decodes pixels. It sniffs headers (format, pixel size, DPI) through `PowerSharp.Primitives`. Decoding, rendering and re-encoding happen only through services implemented in `PowerSharp.Imaging` and `PowerSharp.Rendering`.
3. Loading never resolves linked images and never fetches anything. External content is reached only through a caller-supplied `IResourceResolver` ([05](05-diagnostics-limits-resources.md)).
4. Vector images keep their source bytes; their display-list sub-list is produced on demand and cached per render session.
5. Decoders are total: any input either decodes (possibly partially, with a diagnostic) or fails with a typed error; no input causes unbounded memory, time or recursion.
6. Codec output is deterministic: identical pixels and options produce identical bytes on every RID (constraint C8, see NFR-IMG-010 for the Deflate caveat).

### 3.3 Document-core model (`PowerSharp`)

Namespaces are illustrative; E01 fixes the namespace table.

```csharp
namespace PowerSharp.Pictures;

[ModelHierarchy]                                           // open: chapter 15 MediaFrame and CameraFeedFrame derive from it (analyzer rule PSR001)
public class PictureFrame : Shape                          // p:pic; common members from chapter 09
{
    public PictureFill Fill { get; set; }                  // chapter 10 record (blipFill); Fill.Blip holds the image handles
    public PictureLocks Locks { get; set; }                // a:picLocks
    public bool PreferRelativeResize { get; set; }         // p:cNvPicPr@preferRelativeResize, default true
    public bool IsPhoto { get; set; }                      // p:nvPr@isPhoto, default false
    public bool IsCameo => this is CameraFeedFrame;        // chapter 15 camera-feed frame
    public ImageReference? Image => Fill.Blip.Image;       // convenience: the raster (or fallback) image
    public Size? NaturalSize { get; }                      // null when the image is missing or unsized
    public ScaleFactors RelativeScale { get; }             // frame size / natural size of the visible region
    public EffectivePicture GetEffective();                // section 6.3

    public void ReplaceImage(ImageReference image, ReplaceImageOptions? options = null);
    public void SetCrop(CropInsets crop);                  // fractions, may be negative
    public void CropToFill(FocalPoint? focus = null);      // cover the frame
    public void CropToFit();                               // contain within the frame (negative crop)
    public void CropToAspectRatio(double aspect, FocalPoint? focus = null);
    public void CropToShape(ShapeKind preset);             // replaces the frame geometry (chapter 09)
    public void ResetCrop();
    public void ResetSize(ResetSizeMode mode = ResetSizeMode.NaturalSize);
    public void SetRelativeScale(ScaleFactors scale);      // keeps the top-left corner
}

public readonly record struct PictureLocks(
    bool NoGrouping = false, bool NoSelect = false, bool NoRotation = false, bool NoChangeAspect = false,
    bool NoMove = false, bool NoResize = false, bool NoEditPoints = false, bool NoAdjustHandles = false,
    bool NoChangeArrowheads = false, bool NoChangeShapeType = false, bool NoCrop = false);

public readonly record struct CropInsets(Ratio Left, Ratio Top, Ratio Right, Ratio Bottom);   // 1/100,000 units
public readonly record struct FocalPoint(double X, double Y);     // [0,1] in image space, (0.5, 0.5) = centre
public readonly record struct ScaleFactors(Ratio Width, Ratio Height);
public enum ResetSizeMode { NaturalSize, NaturalSizeFitToSlide, KeepWidth, KeepHeight }

// Blip-level data (r:embed, r:link, cstate, effects, svgBlip, imgProps, useLocalDpi) is the chapter 10 `Blip` record:
//   Blip(ImageReference? Image, Uri? Link, BlipCompression? Compression, IReadOnlyList<ImageEffect> Effects,
//        ImageReference? SvgImage, ImageLayerInfo? ImageLayer, bool? UseLocalDpi)
// This chapter defines the handle type it uses.

public readonly record struct ImageReference(BlobId Id)   // handle to one image of Presentation.Images
{
    public PresentationImage Resolve(Presentation presentation);   // throws KeyNotFoundException for a stale handle
    public bool TryResolve(Presentation presentation, out PresentationImage image);
}

public sealed class PresentationImage                      // one unique image
{
    public BlobId Id { get; }                               // SHA-256 of the bytes
    public ImageReference Reference => new(Id);             // handle stored in chapter 10 Blip records
    public string Ref { get; }                              // "image:" + first 8 hex digits (chapter 38 §4.1)
    public ImageFormat Format { get; }
    public string ContentType { get; }                      // MIME type written to [Content_Types].xml
    public long ByteLength { get; }
    public ImageInfo Info { get; }                          // sniffed header data (section 3.4)
    public Size? NaturalSize { get; }
    public IReadOnlyList<ImageUsage> Usages { get; }        // model nodes and preserved payloads
    public Stream OpenRead();
    public ReadOnlyMemory<byte> ReadAllBytes();
}

public sealed class ImageCollection : IReadOnlyList<PresentationImage>   // Presentation.Images
{
    public PresentationImage Add(ReadOnlyMemory<byte> data, AddImageOptions? options = null);
    public PresentationImage Add(Stream data, AddImageOptions? options = null);
    public PresentationImage AddFile(string path, AddImageOptions? options = null);
    public SvgImagePair AddSvg(SvgImage svg, AddSvgOptions? options = null);       // SVG image plus its raster fallback
    public Blip CreateBlip(PresentationImage image);        // Blip with Image set (and SvgImage when image is an SVG pair's SVG)
    public PresentationImage? Find(BlobId id);
    public PresentationImage? Find(string imageRef);        // "image:1a2b3c4d" or full hex
    public void ReplaceEverywhere(PresentationImage oldImage, PresentationImage newImage);
    public bool Remove(PresentationImage image);            // false when still used
    public int RemoveUnused();
}

public sealed record AddImageOptions(
    bool ValidateHeader = true,                             // reject data the sniffer cannot identify
    SourceAccess Access = SourceAccess.LoadIntoMemory,      // chapter 05 (replaces LoadingStreamBehavior)
    string? FileNameHint = null,                            // used for format hints only, never trusted over bytes
    bool TranscodeForCompatibility = true)                  // WebP, AVIF, JPEG XL, HEIC become PNG or JPEG (section 6.2.7)
{
    public IImageTranscoder? Transcoder { get; init; }      // without one the bytes are stored unchanged (FR-IMG-383)
    public IDiagnosticsSink? Diagnostics { get; init; }     // receives PS1417 and PS1422
}

public sealed record SvgImagePair(PresentationImage Svg, PresentationImage Fallback);  // Blip.SvgImage and Blip.Image

public sealed record AddSvgOptions(
    ReadOnlyMemory<byte>? Fallback = null,                  // caller-supplied PNG fallback
    SvgFallbackPolicy Policy = SvgFallbackPolicy.GenerateIfServiceAvailable,
    double FallbackScale = 2.0);                            // fallback pixels = natural size at 96 DPI × scale

public sealed class SvgImage                                // SVG source with its resolution context
{
    public static SvgImage FromBytes(ReadOnlyMemory<byte> data, SvgSourceOptions? options = null);
    public static SvgImage FromText(string svg, SvgSourceOptions? options = null);
    public static SvgImage FromStream(Stream stream, SvgSourceOptions? options = null);
    public ReadOnlyMemory<byte> Data { get; }               // UTF-8 (svgz is decompressed)
    public string Text { get; }
    public Uri? BaseUri { get; }
    public IResourceResolver? Resolver { get; }
    public Size? IntrinsicSize { get; }                     // section 6.1.9
}

public sealed record ImageSettings                          // Presentation.ImageSettings
{
    public bool AutoCompressPictures { get; init; } = true; // p:presentation@autoCompressPictures
    public int? DefaultTargetPpi { get; init; }             // p14:defaultImageDpi
    public bool DiscardEditingData { get; init; }           // p14:discardImageEditData
}

public sealed record PictureCompressionOptions(
    PictureResolution Resolution = PictureResolution.Ppi220,   // 330, 220, 150, 96, 72, Document, Custom
    int? CustomPpi = null,
    bool DeleteCroppedAreas = true,
    int JpegQuality = 90,
    bool ConvertUncompressedToPng = true,                    // BMP and uncompressed TIFF become PNG
    double ThresholdFactor = 1.0);                           // downsample only above target × factor
public enum PictureResolution { Ppi330, Ppi220, Ppi150, Ppi96, Ppi72, Document, Custom }
```

Save-time services (pattern of 01 §3.2), defined in the core and implemented by `PowerSharp.Rendering` (`RenderingLayoutServices.Default`):

```csharp
public interface IImageProcessingService
{
    ReadOnlyMemory<byte> RenderSvgFallback(PresentationImage svg, int pixelWidth, int pixelHeight, CancellationToken ct);
    ImageInfo ValidateDecodable(ReadOnlyMemory<byte> data, CancellationToken ct);         // full decode with limits
    ReadOnlyMemory<byte> CropAndRecode(PresentationImage image, PixelRect visible, RecodeOptions options, CancellationToken ct);
    ReadOnlyMemory<byte> Downsample(PresentationImage image, int pixelWidth, int pixelHeight, RecodeOptions options, CancellationToken ct);
    // CropLossless, ComputeDifferenceHash and EstimateSaliency have a default body that returns null, so that other implementations keep compiling.
}
// SaveOptions.Layout.Images (null when PowerSharp.Rendering is not referenced)
```

### 3.4 Primitives (`PowerSharp.Primitives`)

```csharp
namespace PowerSharp.Primitives.Imaging;   // types live in PowerSharp.Primitives so the core can use them; PowerSharp.Imaging has one owner, the Imaging assembly

public enum ImageFormat { Unknown, Png, Jpeg, Gif, Bmp, Dib, Tiff, Icon, Cursor, Emf, Wmf, Svg, WebP, Avif, JpegXl, Heic, JpegXr, Pict }

public sealed record ImageInfo(
    ImageFormat Format, int PixelWidth, int PixelHeight,      // 0 when not applicable (vector without pixel size)
    double DpiX, double DpiY,                                 // 0 = unspecified
    int BitsPerSample, int SamplesPerPixel, ImageColorType ColorType,
    bool? HasAlpha, int FrameCount, bool IsAnimated, bool IsInterlacedOrProgressive,
    ExifOrientation Orientation, bool HasIccProfile,
    bool IsHdr,                                               // PNG cICP/mDCV with PQ or HLG, AVIF/JPEG XL HDR
    SizeF? VectorSizePoints);                                 // EMF frame, WMF bounds, SVG intrinsic size

public enum ImageColorType { Unknown, Gray, GrayAlpha, Rgb, Rgba, Palette, Cmyk, Ycck, YCbCr, Lab, Bilevel }
public enum ExifOrientation { Unspecified = 0, Normal = 1, FlipHorizontal, Rotate180, FlipVertical, Transpose, Rotate90, Transverse, Rotate270 }

public static class ImageSniffer
{
    public static ImageFormat DetectFormat(ReadOnlySpan<byte> head);                   // first bytes only
    public static bool TryIdentify(ReadOnlySpan<byte> data, out ImageInfo info);       // whole buffer available
    public static bool TryIdentify(Stream data, out ImageInfo info, SniffOptions? options = null); // bounded reads
    public static string GetContentType(ImageFormat format);
    public static string GetFileExtension(ImageFormat format);
}
```

### 3.5 Imaging (`PowerSharp.Imaging`)

```csharp
namespace PowerSharp.Imaging;

public sealed class RasterImage : IDisposable                     // pooled pixel buffer
{
    public int Width { get; } public int Height { get; }
    public PixelFormat PixelFormat { get; }
    public int Stride { get; }
    public double DpiX { get; } public double DpiY { get; }
    public IccProfile? Profile { get; }                            // null = sRGB
    public ImageMetadata Metadata { get; }                         // orientation, text, frame timing
    public Span<byte> GetRowSpan(int y);
    public static RasterImage Decode(ReadOnlySpan<byte> data, DecodeOptions? options = null, CancellationToken ct = default);
    public static RasterImage Decode(Stream data, DecodeOptions? options = null, CancellationToken ct = default);
    public static RasterImage Create(int width, int height, PixelFormat format);
    public void Encode(Stream output, EncoderOptions options, CancellationToken ct = default);
}

public enum PixelFormat { Gray8, Gray16, GrayAlpha16, Rgb24, Rgb48, Rgba32, Rgba64, Rgba32Premultiplied, Bgra32Premultiplied, Cmyk32, Indexed1, Indexed2, Indexed4, Indexed8 }

public sealed record DecodeOptions
{
    public int FrameIndex { get; init; }                           // GIF frame, TIFF page, ICO entry (−1 = best)
    public PixelSize? TargetSize { get; init; }                    // hint: JPEG DCT scaling, ICO entry choice
    public bool ApplyOrientation { get; init; }                    // EXIF/TIFF orientation, default false (section 6.4.9)
    public ColorConversion Color { get; init; } = ColorConversion.ToSrgb;   // ToSrgb, KeepProfile, None
    public bool ApplyPngGamma { get; init; } = true;               // section 6.4.3
    public HdrToneMapping ToneMapping { get; init; } = HdrToneMapping.Bt2390;   // HDR sources to SDR sRGB
    public PixelFormat? PreferredFormat { get; init; }
    public ImageLimits Limits { get; init; } = ImageLimits.Default;
    public IDiagnosticsSink? Diagnostics { get; init; }
}

public abstract record EncoderOptions;                             // one subtype per format
public sealed record PngEncoderOptions(PngColorMode ColorMode = PngColorMode.Auto, int BitDepth = 8,
    CompressionLevel Level = CompressionLevel.Optimal, PngFilterStrategy Filter = PngFilterStrategy.Adaptive,
    bool WriteSrgbChunk = true, double? Dpi = null) : EncoderOptions;
public sealed record JpegEncoderOptions(int Quality = 90, ChromaSubsampling Subsampling = ChromaSubsampling.Yuv420,
    bool OptimizeHuffman = false, int RestartInterval = 0, double? Dpi = null, bool EmbedProfile = true) : EncoderOptions;
public sealed record GifEncoderOptions(int MaxColors = 256, QuantizerKind Quantizer = QuantizerKind.Wu,
    DitherKind Dither = DitherKind.FloydSteinberg, byte AlphaThreshold = 128, int LoopCount = 0) : EncoderOptions;
public sealed record BmpEncoderOptions(BmpBitsPerPixel BitsPerPixel = BmpBitsPerPixel.Bpp24, double? Dpi = null) : EncoderOptions;
public sealed record TiffEncoderOptions(TiffCompression Compression = TiffCompression.Lzw, bool HorizontalPredictor = true,
    int StripTargetBytes = 65536, double? Dpi = null) : EncoderOptions;   // init: ReadOnlyMemory<byte> Palette (RGBA)
public sealed record WebPEncoderOptions : EncoderOptions { public bool Lossless { get; init; } = true; public int Quality { get; init; } = 85; }   // P2; Quality is for lossy files
public enum TiffCompression { None, PackBits, Lzw, Deflate, CcittRle, CcittGroup3, CcittGroup4, Jpeg }

public sealed class TiffWriter : IDisposable                       // multi-page writer used by chapter 25
{
    public TiffWriter(Stream output, bool bigEndian = false);
    public void AddPage(RasterImage page, TiffEncoderOptions options, TiffPageInfo? info = null);
    public void Complete();                                        // writes the IFD chain and PageNumber tags
}

public sealed class GifWriter : IDisposable                        // animated GIF writer used by chapter 30
{
    public GifWriter(Stream output, PixelSize canvas, GifEncoderOptions options);
    public void AddFrame(RasterImage frame, TimeSpan delay, GifDisposal disposal = GifDisposal.None, PixelPoint offset = default);
    public void Complete();
}

public static class MetafileInterpreter
{
    public static VectorImage Interpret(ReadOnlySpan<byte> data, MetafileOptions options, CancellationToken ct = default);
}
public sealed record MetafileOptions
{
    public IFontProvider? Fonts { get; init; }                     // null: text is left out with PS1409
    public BlobStore? Blobs { get; init; }                         // holds the bitmaps of the records; null: they are left out with PS1409
    public ImageLimits Limits { get; init; }
    public IDiagnosticsSink? Diagnostics { get; init; }
    public SizeF PixelSize { get; init; }                          // points; cells of hatches and thin dashes, default 0.75 x 0.75 (RR-IMG-005)
    public MetafileRecordPreference Preference { get; init; }      // EmfPlusWhenPresent (default) or Emf
}

public sealed class SvgDocument
{
    public static SvgDocument Load(ReadOnlySpan<byte> data, SvgLoadOptions options, CancellationToken ct = default);
    public SizeF IntrinsicSize { get; }                            // points
    public VectorImage Interpret(SvgInterpretOptions options, CancellationToken ct = default);
}
public sealed record SvgInterpretOptions   // init-only; Resolver, BaseUri, Rasterizer and FilterResolution come with images and raster filters
{
    public IFontProvider? Fonts { get; init; }
    public IReadOnlyList<string>? SystemLanguages { get; init; }
    public ImageLimits Limits { get; init; }
    public IDiagnosticsSink? Diagnostics { get; init; }
}

public sealed record VectorImage(DisplayList Content, SizeF Size, RectangleF Bounds);   // sub-list in points

public interface IDisplayListRasterizer                            // implemented by PowerSharp.Rendering, injected
{
    RasterImage Rasterize(DisplayList list, PixelSize size, CancellationToken ct);
}

public static class ImageProcessor
{
    public static RasterImage Resample(RasterImage source, PixelSize size, ResampleFilter filter = ResampleFilter.Lanczos3);
    public static RasterImage Crop(RasterImage source, PixelRect rect);
    public static RasterImage Orient(RasterImage source, ExifOrientation orientation);
    public static RasterImage Convert(RasterImage source, PixelFormat format, ConversionOptions? options = null);
    public static IndexedImage Quantize(RasterImage source, QuantizeOptions options);
    public static RasterImage Threshold(RasterImage source, BilevelOptions options);
}
public enum ResampleFilter { Nearest, Box, Triangle, CatmullRom, MitchellNetravali, Lanczos3 }
public sealed record QuantizeOptions { QuantizerKind Quantizer; int MaxColors = 256; DitherKind Dither; IReadOnlyList<Rgba32>? Palette; byte? AlphaThreshold; }
public sealed record BilevelOptions { BilevelMethod Method; byte Threshold = 128; }
public enum BilevelMethod { FixedThreshold, Otsu, FloydSteinberg, Bayer8x8 }
public enum QuantizerKind { Wu, Fixed }
public enum DitherKind { None, FloydSteinberg, Bayer8x8 }

public sealed class IccProfile                                    // public API (also used by chapters 27 and 31)
{
    public static IccProfile Parse(ReadOnlySpan<byte> data);      // v2 and v4; throws IccProfileException
    public static bool TryParse(ReadOnlySpan<byte> data, out IccProfile? profile, out string? error);
    public static IccProfile Srgb { get; }                         // team-generated from IEC 61966-2-1 (v4; SrgbV2 for PDF/A-1)
    public static IccProfile SrgbV2 { get; }
    public IccVersion Version { get; } public IccProfileClass Class { get; }
    public IccColorSpace ColorSpace { get; }                       // data colour space: Gray, Rgb, Cmyk, Lab, Xyz, Ycc, NColor(n), Other
    public IccColorSpace ConnectionSpace { get; }                  // PCS: Xyz or Lab
    public int ComponentCount { get; }
    public IccRenderingIntent DefaultIntent { get; }               // header rendering intent
    public IReadOnlyList<IccRenderingIntent> SupportedIntents { get; }   // from A2Bn/B2An tags, or all four for matrix/TRC
    public string Description { get; }
    public ReadOnlyMemory<byte> Id { get; }                        // profile ID (MD5) or empty
    public bool IsSrgbEquivalent { get; }
    public ReadOnlyMemory<byte> Data { get; }
}
public enum IccRenderingIntent { Perceptual = 0, MediaRelativeColorimetric = 1, Saturation = 2, IccAbsoluteColorimetric = 3 }

public sealed class IccTransform                                  // source profile → sRGB, thread-safe, cached per profile and intent
{
    public static IccTransform ToSrgb(IccProfile source, IccRenderingIntent? intent = null);
    public bool IsIdentity { get; }
    public ColorF ConvertColor(ReadOnlySpan<float> components);    // components in [0,1] (Lab in its PCS encoding ranges)
    public void ConvertPixels(ReadOnlySpan<byte> source, PixelFormat sourceFormat, Span<byte> destination, PixelFormat destinationFormat, int pixelCount);
    public void ConvertPixels16(ReadOnlySpan<ushort> source, int componentsPerPixel, Span<byte> destinationRgba, int pixelCount);
}

public static class CcittFax                                       // raw Group 3/4 codec, independent of TIFF (PDF CCITTFaxDecode, TIFF)
{
    public static Bitonal Decode(ReadOnlySpan<byte> data, CcittFaxParameters parameters, CancellationToken ct = default);
    public static void Encode(Bitonal image, CcittFaxParameters parameters, Stream output);
}
public sealed record CcittFaxParameters(
    int K = 0,                         // < 0 Group 4 (T.6); 0 Group 3 1-D (MH); > 0 Group 3 mixed 1-D/2-D (MR)
    int Columns = 1728,
    int Rows = 0,                      // 0 = until end of data or end-of-block
    bool EncodedByteAlign = false,
    bool BlackIs1 = false,
    bool EndOfBlock = true,
    bool EndOfLine = false,
    int DamagedRowsBeforeError = 0,
    bool ByteAlignedRowsWithoutEol = false,   // TIFF compression 2 (modified Huffman RLE)
    bool LeastSignificantBitFirst = false);    // TIFF FillOrder 2
public sealed class Bitonal { public int Width { get; } public int Height { get; } public int Stride { get; }
    public ReadOnlySpan<byte> Rows { get; } /* 1 = black, MSB first */ public int DamagedRows { get; }
    public void CopyRows(Span<byte> destination, bool blackIs1); }

public sealed class ImageMaterializer : IImageMaterializer        // chapter 03 §4.6
{
    public ImageMaterializer(ImageMaterializerOptions options);   // blob access, fonts, cache budget, limits
}

public sealed record ImageLimits(                                  // views of the chapter 05 ResourceLimits (section 8.2)
    long MaxPixels = 268_435_456, int MaxDimension = 32_768, int MaxFrames = 1_000, int MaxTiffPages = 10_000,
    int MaxIfdEntries = 4_096, int MaxIccBytes = 4 * 1024 * 1024, long MaxMetafileRecords = 10_000_000,
    int MaxMetafileObjects = 65_535, int MaxStateDepth = 1_024, int MaxSvgElements = 1_000_000,
    int MaxSvgDepth = 256, int MaxSvgUseExpansions = 100_000, int MaxEntityCharacters = 1_000_000,
    int MaxNestedImages = 8, long MaxDecodedTextBytes = 1024 * 1024)
{ public static ImageLimits Default { get; } = new(); }
```

## 4. Functional requirements

### 4.1 Picture frame model

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-001 | `PictureFrame` MUST be the shape kind of the chapter 09 shape tree representing `p:pic`, exposing the picture-specific members of section 3.3; it MUST be an unsealed class marked `[ModelHierarchy]` (analyzer rule PSR001) because the chapter 15 `MediaFrame` and `CameraFeedFrame` derive from it, and no other subclass MAY exist. | P0 | M1 | U, A |
| FR-IMG-002 | `PictureFrame.Fill` MUST always exist (a picture without `p:blipFill` gets a `PictureFill` whose `Blip.Image` is null) and MUST be the chapter 10 `PictureFill` record with its `Blip`, the same types shape picture fills use. | P0 | M1 | U |
| FR-IMG-003 | A picture frame whose blip has no image or a stale `ImageReference` MUST remain a valid model node: it is preserved on save, reports `Image == null` or a failing `TryResolve`, and renders as the missing-image placeholder (RR-IMG-040). | P0 | M1 | U, R |
| FR-IMG-004 | `PreferRelativeResize` MUST default to true and `IsPhoto` to false when the attributes are absent. | P0 | M1 | U |
| FR-IMG-005 | `NaturalSize` MUST be computed from the embedded image, or from the SVG intrinsic size when only SVG is present, by the rules of section 6.1, and MUST be null when no size is known. | P0 | M1 | U |
| FR-IMG-006 | `RelativeScale` MUST equal frame width ÷ (natural width × (1 − left − right)) and frame height ÷ (natural height × (1 − top − bottom)) using the crop fractions, and MUST be 100% on both axes when the natural size is unknown. | P1 | M1 | U |
| FR-IMG-007 | `IsCameo` MUST be true exactly for the chapter 15 `CameraFeedFrame` (pictures carrying the PowerPoint camera-feed extension, section 6.2.6), whose extension chapter 15 preserves verbatim. | P2 | M1 | R |
| FR-IMG-008 | Picture frames MUST support every common shape capability of chapter 09 that PowerPoint allows on pictures: preset or custom geometry (crop to shape), outline, effects, 3D, rotation, flips, hyperlinks, alt text, decorative flag, hidden flag and placeholder reference. | P0 | M1 | U |
| FR-IMG-009 | A picture frame created through the API MUST get `Locks.NoChangeAspect = true`, `PreferRelativeResize = true`, `rect` preset geometry, stretch mode with zero fill-rectangle insets, and the name "Picture N" (N = shape ID − 1), matching what PowerPoint writes for inserted pictures (observed with PowerPoint 16.0 build 20625). | P1 | M1 | U |

### 4.2 Picture locks and non-visual properties

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-020 | `PictureLocks` MUST carry all eleven `a:picLocks` attributes, default false, and round-trip them unchanged. | P0 | M1 | R |
| FR-IMG-021 | Typed editing APIs MUST NOT enforce picture locks (they are user-interface hints); agent operations MUST honour `NoCrop`, `NoChangeAspect`, `NoMove`, `NoResize` and `NoRotation` unless `overrideLocks` is set (section 12.3). | P1 | M1 | U |
| FR-IMG-022 | `p:cNvPicPr/a:extLst`, `a:picLocks/a:extLst` and `p:nvPr` extension content MUST be preserved. | P0 | M1 | R |
| FR-IMG-023 | Pictures whose `p:nvPr` contains `a:videoFile`, `a:audioFile`, `a:quickTimeFile`, `a:wavAudioFile`, `a:audioCd` or a `p14:media` extension MUST be exposed as the chapter 15 media frame kinds, which derive from `PictureFrame` and use its `Fill.Blip` as the poster frame. | P0 | M1 | U |

### 4.3 Image collection

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-040 | `Presentation.Images` MUST list every `PresentationImage` referenced by the model or by preserved content, in first-reference document order (slides in order, then layouts, masters, notes slides, notes master, handout master), stable across saves. | P0 | M1 | U |
| FR-IMG-041 | `ImageCollection.Add` MUST store the bytes in the blob store, compute the SHA-256 `BlobId`, and return the existing `PresentationImage` when one with that `BlobId` exists, otherwise create one. | P0 | M1 | U |
| FR-IMG-042 | `Add` MUST sniff the format from the bytes (FR-IMG-170) and, when `ValidateHeader` is true, MUST reject data whose format is `Unknown` with `UnsupportedFormatException`; the file-name hint MUST NOT override the sniffed format. | P0 | M1 | U |
| FR-IMG-043 | `Add(Stream)` MUST honour `AddImageOptions.Access` (keep open, copy to temporary storage, load into memory) as chapter 05 defines it. | P1 | M1 | U |
| FR-IMG-044 | `AddFile` MUST read the file through the local file system only (no resolver) and MUST let `FileNotFoundException` and `UnauthorizedAccessException` propagate unchanged. | P1 | M1 | U |
| FR-IMG-045 | `PresentationImage.Ref` MUST be `image:` followed by the first 8 lowercase hex digits of the `BlobId`; when two images share that prefix, both refs MUST extend to the shortest unique prefix of at least 8 digits. | P0 | M1 | U |
| FR-IMG-046 | `Find` MUST accept a 64-digit hex ID, an `image:` ref with any unique prefix of at least 8 digits, or a `BlobId`, and return null when nothing matches. | P0 | M1 | U |
| FR-IMG-047 | `Usages` MUST list every referencing node (picture frames, shape and table-cell picture fills, backgrounds, picture bullets, media posters, OLE previews, SmartArt and chart pictures) and every preserved payload relationship that targets the image. The usage of a chart picture names the chart frame, with `ShapeFill`. | P0 | M1 | U |
| FR-IMG-048 | `Remove` MUST return false and change nothing while `Usages` is non-empty; `RemoveUnused` MUST remove every image without usages and return the count. | P1 | M1 | U |
| FR-IMG-049 | `ReplaceEverywhere(old, new)` MUST retarget every usage of `old` to `new` as one change (one version increment), keep crops and effects, and leave `old` without usages. | P0 | M1 | U |
| FR-IMG-050 | `PresentationImage.OpenRead` and `ReadAllBytes` MUST return the stored bytes exactly, without re-encoding. | P0 | M1 | U |
| FR-IMG-051 | Loading MUST NOT read image payloads except to deduplicate parts of equal uncompressed size (section 6.2.1); `Info` and `Id` MUST be computed lazily from at most the bytes they need (NFR-ARC-002). | P0 | M1 | B |
| FR-IMG-052 | Importing nodes from another presentation (01 §6.1) MUST copy referenced images into the target collection by `BlobId`, reusing images already present. | P0 | M1 | U |
| FR-IMG-053 | Enhancement: `PresentationImage.GetPerceptualHash()` MUST return the 64-bit difference hash of section 6.11.4 through the image processing service, and `ImageCollection.FindNearDuplicates(maxDistance)` MUST group images whose hashes differ in at most `maxDistance` bits (default 6). Both are extension methods of `PowerSharp.Rendering.Images.NearDuplicateFinder`, because the core has no decoder. A group has the images within `maxDistance` of its first image, in the order of the collection. Vector images are left out, because their raster fallback would always look like them, and so are images that cannot be decoded. | P2 | M6 | U |
| FR-IMG-054 | Enhancement: `PresentationImage.GetDominantColors(count)` MUST return up to `count` (default 5) dominant sRGB colours with coverage fractions, computed by Wu quantization of a 64×64 thumbnail, so agents can choose contrasting text colours. | P1 | M2 | U |

### 4.4 Image references and linked images

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-070 | Every DrawingML blip in the model MUST be the chapter 10 `Blip` record, whose `Image` and `SvgImage` members are the `ImageReference` handles of this chapter; chapters 07, 10, 11, 13, 15, 16 and 18 MUST hold images only through `Blip` or `ImageReference`. | P0 | M1 | A |
| FR-IMG-071 | A blip with both `r:embed` and `r:link` MUST keep both: the embedded image is the cached copy used for rendering and the link is the update source (chapter 10 FR-FMT-059). | P0 | M1 | R |
| FR-IMG-072 | Loading MUST NOT resolve `r:link` targets; `Blip.Link` MUST hold the relationship `Target` exactly (relative, absolute, `file:`, `http:` or `https:`). | P0 | M1 | U |
| FR-IMG-073 | A linked-only blip MUST be rendered by resolving the link through the render options' `IResourceResolver` (chapter 05); with no resolver, or when resolution fails or is denied, the missing-image placeholder MUST be drawn and `PS1405` reported once per link. | P0 | M2 | U |
| FR-IMG-074 | `PictureFrame.EmbedLinkedImage(resolver, keepLink)` and `ImageCollection.EmbedLinkedImages(resolver, keepLink)` MUST resolve links through the given resolver, add the bytes to the collection, set `Blip.Image`, and clear `Blip.Link` unless `keepLink` is true. | P1 | M1 | U |
| FR-IMG-075 | `PictureFrame.SetLink(Uri? link)` MUST set or clear `Blip.Link` without touching the embedded copy; relative links MUST be resolved only by the resolver, never by the core. | P1 | M1 | U |
| FR-IMG-076 | Linked images MUST be written as relationships with `TargetMode="External"` and the stored target, and MUST NOT create a part. | P0 | M1 | R |
| FR-IMG-077 | Images that PowerSharp recompresses MUST get `Blip.Compression` set per section 6.5.3; other blips MUST keep their loaded `cstate` (mapped by chapter 10 SR-FMT-031). | P1 | M1 | R |
| FR-IMG-078 | Images PowerSharp inserts MUST get `Blip.UseLocalDpi = false` (written as `a14:useLocalDpi val="0"`), as PowerPoint does. | P2 | M1 | R |

### 4.5 SVG images

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-090 | `Blip.SvgImage` MUST reference the SVG image named by `asvg:svgBlip@r:embed`, with `Blip.Image` referencing the raster fallback named by the enclosing `a:blip` (chapter 10 FR-FMT-053). | P0 | M1 | R |
| FR-IMG-091 | `ImageCollection.AddSvg` MUST store the SVG bytes (decompressing SVGZ), attach a caller-supplied fallback when given, otherwise generate one through `IImageProcessingService.RenderSvgFallback` when the policy allows and the service is present, and return both images as an `SvgImagePair`. | P0 | M2 | U |
| FR-IMG-092 | A generated fallback MUST be a PNG of the SVG intrinsic size at 96 DPI times `FallbackScale` (default 2), each dimension clamped to [1, 4096] pixels with the aspect ratio preserved, on a transparent background. | P1 | M2 | U |
| FR-IMG-093 | When no fallback can be produced (policy `Placeholder`, or no service), the fallback MUST be a 1×1 transparent PNG and `PS1413` MUST be reported, so the file stays valid for PowerPoint versions without SVG support. | P1 | M1 | U |
| FR-IMG-094 | `SvgImage` MUST expose the bytes, the decoded text (UTF-8, UTF-16 with BOM, or the XML declaration's encoding), the base URI, the resolver and the intrinsic size of section 6.1.9. | P0 | M1 | U |
| FR-IMG-095 | Replacing the SVG of a reference MUST replace or regenerate the fallback in the same change; replacing only the fallback MUST keep the SVG. | P1 | M2 | U |
| FR-IMG-096 | Rendering MUST prefer the SVG over the fallback when it interprets without a fatal error (`RenderOptions.PreferSvg`, default true), and use the fallback otherwise. | P0 | M2 | V |

### 4.6 Picture editing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-110 | `SetCrop` MUST set the crop fractions on `Fill` (`a:srcRect`), accept values from −1 (100% padding) upward, and reject crops with `left + right ≥ 1` or `top + bottom ≥ 1` with `ArgumentException`. | P0 | M1 | U |
| FR-IMG-111 | `CropToFill(focus)` MUST compute the crop that makes the visible region cover the frame without distortion, centred on the focal point and clamped inside the image (section 6.4.1), with zero fill-rectangle insets. | P0 | M1 | U |
| FR-IMG-112 | `CropToFit()` MUST compute the negative crop that shows the whole image inside the frame without distortion, centred (section 6.4.2). | P1 | M1 | U |
| FR-IMG-113 | `CropToAspectRatio(aspect, focus)` MUST resize the frame to the aspect keeping its centre and its width (or its height when the new aspect is narrower), then apply `CropToFill(focus)`. | P1 | M1 | U |
| FR-IMG-114 | `CropToShape(preset)` MUST replace the frame geometry with the preset (chapter 09) and keep the crop, as PowerPoint's "Crop to Shape" does. | P1 | M1 | U |
| FR-IMG-115 | `ResetCrop` MUST clear the crop and fill-rectangle insets; `ResetSize(NaturalSize)` MUST set the frame to the natural size of the visible region keeping the top-left corner; `NaturalSizeFitToSlide` MUST also scale down uniformly to fit the slide. | P1 | M1 | U |
| FR-IMG-116 | `SetRelativeScale` MUST resize the frame relative to the natural size of the visible region, keeping the top-left corner. | P1 | M1 | U |
| FR-IMG-117 | `ReplaceImage` MUST keep frame bounds, geometry, outline and effects; with `Fit = Cover` (default) it MUST recompute the crop for the new image around the focal point (default centre), with `KeepCrop` it MUST keep the crop fractions, and with `Stretch` it MUST clear the crop. | P0 | M1 | U |
| FR-IMG-118 | `ShapeCollection.AddPicture(image, bounds, fit, focus)` MUST create a picture frame: `Natural` uses the natural size (scaled down to fit the slide when larger) centred on the slide when bounds are null; `Contain` sizes the frame to the image aspect inside the bounds, centred; `Cover` uses the bounds and `CropToFill`; `Stretch` uses the bounds without crop. | P0 | M1 | U |
| FR-IMG-119 | Inserting a picture into an empty picture placeholder MUST replace the placeholder `p:sp` with a `p:pic` that keeps the placeholder reference, shape ID and name, inherits bounds and geometry from the layout, and is cropped to fill around the centre; inserting into a content (`obj`) or body placeholder MUST give the frame the natural size of the image, reduced in proportion only when it does not fit the placeholder bounds, and centre it in them, so that a small image is never enlarged (measured with PowerPoint 16.0 build 20625 through `Shapes.AddPicture` on a slide with an empty content placeholder, PNG images of 96 DPI from 4 x 4 to 3000 x 500 pixels; body placeholders were not measured and follow the content placeholder). | P0 | M1 | U |
| FR-IMG-120 | Enhancement: with `FocalPointMode.Auto`, cover crops MUST take the focal point from the saliency estimate of section 6.4.4 through the image processing service, and the centre when the service is absent. | P2 | M6 | U |
| FR-IMG-121 | Each editing method MUST be one model change (one version increment) and MUST be undoable through History (chapter 38). | P0 | M1 | U |

### 4.7 Compression and cropped-area deletion

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-130 | `Presentation.CompressImages(options, scope)` MUST downsample raster images whose effective resolution exceeds the target (section 6.5), delete cropped areas when requested, and report per image the bytes and pixel size before and after. | P1 | M2 | U |
| FR-IMG-131 | The target MUST be 330, 220, 150, 96 or 72 PPI, `CustomPpi` (36 to 1200), or `Document`, which uses `ImageSettings.DefaultTargetPpi` and 220 when unset. | P1 | M2 | U |
| FR-IMG-132 | `PptxSaveOptions.PictureCompression` (null by default) MUST apply the same compression to the saved output without changing the in-memory model; when null, saving MUST NOT recompress any image regardless of `AutoCompressPictures`. | P1 | M2 | U |
| FR-IMG-133 | `PictureFrame.DeleteCroppedAreas()` MUST replace the frame's image with a new image of only the positively cropped visible region, set the positive crop components to zero (for a JPEG that is cut without encoding it again, to the rest of FR-IMG-138), keep negative components, and leave other usages of the original image unchanged. | P1 | M2 | U |
| FR-IMG-134 | Compression MUST NOT modify vector images (EMF, WMF, SVG), animated GIF, APNG or WebP images, or crop images of frames with `Locks.NoCrop`. | P1 | M2 | U |
| FR-IMG-135 | Re-encoding MUST keep the format (JPEG at `JpegQuality`, PNG losslessly) except that BMP and uncompressed TIFF MUST become PNG when `ConvertUncompressedToPng` is true; images with non-opaque alpha MUST never become JPEG. | P1 | M2 | U |
| FR-IMG-136 | Without the image processing service, `CompressImages` and `DeleteCroppedAreas` MUST throw `FeatureNotSupportedException` naming `PowerSharp.Rendering`, and save-time compression MUST be skipped with `PS1420`. | P1 | M2 | U |
| FR-IMG-137 | Enhancement: with `PictureCompressionOptions.ContentAware = true`, compression MUST re-encode opaque photographic images as JPEG and opaque graphics as PNG using the classifier of section 6.5.4, when that saves at least 10% of the bytes. An image that is not scaled is converted only when the format changes; it is never encoded again in the format that it has. | P2 | M6 | U |
| FR-IMG-138 | Enhancement: deleting cropped areas of a JPEG MUST crop in the DCT domain without re-encoding when the visible region, expanded outward to MCU boundaries, stays inside the image, and MUST set the residual crop fractions so the visible pixels are unchanged. Where the chroma is upsampled from its neighbours, one more MCU is kept on each side that has one. Exif data are dropped, because their thumbnail shows the whole picture. When the kept region is the whole image, nothing is changed. | P2 | M6 | U |

### 4.8 Effective values and placeholders

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-150 | `PictureFrame.GetEffective()` MUST return the effective image reference, crop, fill mode, geometry, transform, outline and effects, resolving the chapter 07 placeholder chain for each property group independently. | P0 | M1 | U |
| FR-IMG-151 | A slide picture with a placeholder reference and no `a:xfrm` MUST take position and size from the layout placeholder, then the master placeholder; with no `a:prstGeom` or `a:custGeom` it MUST take the geometry from the same chain. | P0 | M1 | U |
| FR-IMG-152 | `Fill`, `Locks`, `PreferRelativeResize` and `IsPhoto` MUST NOT inherit from placeholders; only common shape properties do. | P0 | M1 | U |
| FR-IMG-153 | `EffectivePicture` MUST report the source level of each value (01 §6.3). | P1 | M1 | U |
| FR-IMG-154 | Empty picture placeholders (`p:sp` with `ph type="pic"`) on slides, layouts and masters MUST be valid targets for FR-IMG-119 and expose their prompt text and bounds through chapter 07. | P0 | M1 | U |

### 4.9 Header sniffing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-170 | `ImageSniffer.DetectFormat` MUST identify PNG, JPEG, GIF, BMP, TIFF/BigTIFF, ICO, CUR, EMF, WMF (placeable and standard), SVG and SVGZ, WebP, AVIF, HEIC, JPEG XL (codestream and container), JPEG XR and PICT from the signatures in section 6.6, reading at most the first 64 bytes (SVG: 64 KiB), and return `Unknown` otherwise. | P0 | M1 | U |
| FR-IMG-171 | `TryIdentify` MUST return pixel size, DPI, bit depth, colour type, alpha flag where the header states it, frame count, animation, interlace/progressive, Exif orientation, ICC presence, HDR flag and vector size, using only bounded header reads (section 6.6). | P0 | M1 | U |
| FR-IMG-172 | The sniffer MUST read at most 64 KiB, except that JPEG MUST skip segment bodies by length (seeking when possible) up to the first SOF marker or 16 MiB, and GIF frame counting and TIFF page counting MUST stop at `MaxFrames` and `MaxTiffPages`. | P0 | M1 | U, F |
| FR-IMG-173 | SVG identification MUST accept a UTF-8 or UTF-16 BOM, an XML declaration, comments, processing instructions and a DOCTYPE before the root, MUST require the root local name `svg`, and MUST read the intrinsic size only from the root `width`, `height` and `viewBox` attributes. | P0 | M1 | U |
| FR-IMG-174 | SVGZ MUST be detected by the gzip signature followed by an SVG root within the first 64 KiB of decompressed data. | P1 | M1 | U |
| FR-IMG-175 | `GetContentType` MUST map formats to `image/png`, `image/jpeg`, `image/gif`, `image/bmp`, `image/tiff`, `image/x-icon`, `image/x-emf`, `image/x-wmf`, `image/svg+xml`, `image/webp`, `image/avif`, `image/heic`, `image/jxl`, `image/vnd.ms-photo` and `image/pict`, and `GetFileExtension` to `png`, `jpeg`, `gif`, `bmp`, `tiff`, `ico`, `emf`, `wmf`, `svg`, `webp`, `avif`, `heic`, `jxl`, `wdp` and `pict`. | P0 | M1 | U |
| FR-IMG-176 | Sniffing span inputs MUST not allocate except for the returned `ImageInfo`, and MUST never throw for malformed input (it returns false or `Unknown`). | P0 | M1 | U, F |

### 4.10 Codec framework

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-190 | `PowerSharp.Imaging` MUST expose decoders and encoders through an explicit static codec table (no reflection, no load-time registration) with one entry per format and `CanDecode`/`CanEncode` flags. | P0 | M2 | U |
| FR-IMG-191 | Decoders MUST accept `ReadOnlySpan<byte>` and `Stream`, check the `CancellationToken` at least every 64 rows or per scan, strip or tile, and enforce `ImageLimits` before allocating pixel buffers. | P0 | M2 | U |
| FR-IMG-192 | Decoders MUST produce the `PixelFormat` nearest the source (`Gray8` for 8-bit gray, `Rgba64` for 16-bit RGBA, `Indexed8` only when `PreferredFormat` asks) unless `PreferredFormat` says otherwise. | P0 | M2 | U |
| FR-IMG-193 | Truncated or corrupt data MUST yield the rows decoded so far, with remaining pixels transparent (formats with alpha or palettes) or mid-gray (JPEG), plus `PS1402`; when no row was decoded, `ImageDecodeException` MUST be thrown. | P0 | M2 | U, F |
| FR-IMG-194 | Decoders MUST expose `ImageMetadata` (DPI, orientation, ICC bytes, text entries, frame delays, loop count) without applying it unless the options request it. | P1 | M2 | U |
| FR-IMG-195 | Pixel buffers MUST come from the pooled allocator under the session budget of chapter 05, and `RasterImage.Dispose` MUST return them. | P0 | M2 | U |
| FR-IMG-196 | Encoders MUST write to a non-seekable `Stream` (`TiffWriter` and `GifWriter` MAY buffer one page or frame) and MUST produce byte-identical output for identical pixels and options on every RID (see NFR-IMG-010). | P0 | M2 | U |
| FR-IMG-197 | `RasterImage.Decode` MUST select the decoder by sniffed format, never by file extension or content type. | P0 | M2 | U |

### 4.11 PNG

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-210 | The PNG decoder MUST validate the 8-byte signature and the IHDR constraints (width and height 1 to 2^31−1 and within limits, permitted bit depth per colour type, compression 0, filter method 0, interlace 0 or 1) and reject violations with `ImageDecodeException`. | P0 | M2 | U |
| FR-IMG-211 | The decoder MUST support colour types 0, 2, 3, 4 and 6 at every bit depth PNG permits for each type. | P0 | M2 | U |
| FR-IMG-212 | The decoder MUST verify chunk CRCs; a mismatch on a critical chunk MUST report `PS1403` and continue, and on an ancillary chunk MUST skip that chunk and report `PS1403`. | P0 | M2 | U |
| FR-IMG-213 | The decoder MUST concatenate all IDAT chunks, inflate them with `System.IO.Compression.ZLibStream`, stop at the byte count implied by IHDR, and report `PS1402` for short data. | P0 | M2 | U, F |
| FR-IMG-214 | The decoder MUST reverse filter types 0–4 per scanline exactly as PNG §9 defines (including the Paeth predictor) and treat other filter types as corrupt data. | P0 | M2 | U |
| FR-IMG-215 | The decoder MUST de-interlace Adam7 with the seven-pass layout of PNG §8, skipping empty passes. | P0 | M2 | U |
| FR-IMG-216 | PLTE MUST be required for colour type 3, accepted and ignored for types 2 and 6, and ignored with `PS1404` for types 0 and 4; out-of-range palette indices MUST decode as opaque black. | P0 | M2 | U |
| FR-IMG-217 | tRNS MUST apply to colour types 0 and 2 (one transparent colour) and 3 (alpha per palette entry, missing entries opaque), and be ignored with `PS1404` for types 4 and 6. | P0 | M2 | U |
| FR-IMG-218 | Colour precedence MUST follow PNG 3rd edition: cICP over iCCP over sRGB over gAMA/cHRM; iCCP profiles MUST be inflated within `MaxIccBytes`. | P0 | M2 | U |
| FR-IMG-219 | gAMA without cICP, iCCP or sRGB MUST be applied when `ApplyPngGamma` is true and the value differs from 45455 by more than 1% (section 6.4.3). | P1 | M2 | U |
| FR-IMG-220 | cICP with BT.709 primaries and sRGB or BT.709 transfer MUST decode as sRGB; PQ or HLG transfer (BT.2100) MUST be tone-mapped to SDR sRGB with `ToneMapping` (default BT.2390 EETF, using mDCV and cLLI when present). | P1 | M2 | U |
| FR-IMG-221 | pHYs with unit 1 (metre) MUST set DPI = pixels per metre × 0.0254; unit 0 MUST leave DPI unspecified. | P0 | M2 | U |
| FR-IMG-222 | tEXt, zTXt and iTXt MUST be exposed as metadata (Latin-1 or UTF-8), compressed text inflated within `MaxDecodedTextBytes`; eXIf MUST be parsed for orientation and resolution like JPEG Exif. | P1 | M2 | U |
| FR-IMG-223 | APNG MUST decode the default image (IDAT) as frame 0 for static use; frames from fcTL/fdAT MUST be decodable by `FrameIndex` with dispose and blend operations applied (section 6.4.5), and frame count, delays and play count MUST be reported. | P1 | M2 | U |
| FR-IMG-224 | Unknown critical chunks MUST fail decoding with `PS1404`; unknown ancillary chunks MUST be skipped silently; sBIT, bKGD, hIST, sPLT, tIME, oFFs and other known ancillary chunks MUST be skipped for rendering. | P0 | M2 | U |
| FR-IMG-225 | 16-bit samples MUST stay at 16 bits when colour conversion or the requested format needs them and otherwise reduce to 8 bits as round(v × 255 ÷ 65535); 1-, 2- and 4-bit samples MUST scale to 8 bits by bit replication. | P0 | M2 | U |
| FR-IMG-230 | The PNG encoder MUST support gray, gray+alpha, RGB, RGBA and palette (1, 2, 4, 8 bits) and in `Auto` mode MUST pick the smallest lossless mode: palette when at most 256 distinct RGBA values occur, gray when R = G = B everywhere, and an alpha channel only when some alpha is below 255. | P0 | M2 | U |
| FR-IMG-231 | The encoder MUST write IHDR, then sRGB or iCCP, pHYs (when DPI is set), PLTE, tRNS, IDAT chunks of at most 256 KiB and IEND, and MUST NOT write tIME or text chunks unless asked. | P0 | M2 | U |
| FR-IMG-232 | `PngFilterStrategy.Adaptive` MUST pick per row the filter with the smallest sum of absolute signed byte values (PNG §12.8 heuristic); the fixed strategies MUST force their filter; palette and sub-8-bit images MUST use filter 0. | P0 | M2 | U |
| FR-IMG-233 | The encoder MUST compress with `ZLibStream` at the requested `CompressionLevel`. | P0 | M2 | U |
| FR-IMG-234 | `ApngWriter` MUST write acTL, fcTL and fdAT with per-frame delay, dispose and blend operations, for animated outputs (chapter 30). | P2 | M6 | U |

### 4.12 JPEG

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-250 | The JPEG decoder MUST parse the marker structure of T.81 Annex B, including fill bytes, byte stuffing, APPn, COM, DQT (8- and 16-bit), DHT, DRI, SOF, SOS, RSTn, DNL and EOI, and skip unknown markers by length. | P0 | M2 | U, F |
| FR-IMG-251 | The decoder MUST support baseline (SOF0), extended sequential Huffman 8-bit (SOF1) and progressive Huffman (SOF2) frames with 1, 3 or 4 components. | P0 | M2 | U |
| FR-IMG-252 | The decoder MUST support sampling factors 1 to 4 per component, including non-power-of-two ratios, with fancy (triangular) upsampling for 2:1 ratios and replication otherwise. | P0 | M2 | U |
| FR-IMG-253 | Progressive decoding MUST implement Annex G: DC first and refinement scans, AC first scans with spectral selection and EOB runs, and AC refinement scans with correction bits. | P0 | M2 | U |
| FR-IMG-254 | The decoder MUST honour restart intervals (resetting DC predictors and EOB runs at each RSTn) and resynchronize on missing or out-of-sequence restart markers with `PS1402`. | P0 | M2 | U, F |
| FR-IMG-255 | The colour transform MUST come from Adobe APP14 when present (0 = RGB or CMYK, 1 = YCbCr, 2 = YCCK), else JFIF APP0 (YCbCr), else component IDs `R`, `G`, `B` (RGB), else YCbCr for 3 components and CMYK for 4. | P0 | M2 | U |
| FR-IMG-256 | YCbCr to RGB MUST follow T.871 full-range BT.601 coefficients in 16-bit fixed point (section 6.4.6). | P0 | M2 | U |
| FR-IMG-257 | CMYK and YCCK MUST convert to RGB through the embedded ICC profile when LUT profiles are supported (FR-IMG-615), else with the naive conversion of section 6.4.7, honouring the Adobe inverted-value convention when APP14 is present. | P0 | M2 | U |
| FR-IMG-258 | The decoder MUST use an integer IDCT meeting IEEE 1180-1990 accuracy that is bit-identical on every RID and SIMD width. | P0 | M2 | U |
| FR-IMG-259 | With `TargetSize`, the decoder MUST use DCT scaling (1/2, 1/4, 1/8 with reduced IDCTs) to the smallest scale whose size is at least the target in both dimensions. | P1 | M2 | U, B |
| FR-IMG-260 | ICC profiles MUST be reassembled from APP2 `ICC_PROFILE` segments by sequence number; inconsistent counts MUST drop the profile with `PS1407`. | P0 | M2 | U |
| FR-IMG-261 | The decoder MUST parse Exif APP1 (Exif 3.0 and earlier, either byte order) for orientation, X/Y resolution and resolution unit, and expose XMP APP1 packets as metadata. | P0 | M2 | U |
| FR-IMG-262 | DPI MUST come from JFIF density (unit 1 = DPI, unit 2 = dots per cm × 2.54, unit 0 = unspecified), else from Exif resolution. | P0 | M2 | U |
| FR-IMG-263 | Corrupt entropy-coded data MUST leave affected blocks with the coefficients decoded so far (mid-gray when none) and report `PS1402` once per image. | P0 | M2 | U, F |
| FR-IMG-264 | Arithmetic-coded frames (SOF9, SOF10) and 12-bit precision MUST decode; lossless (SOF3, SOF11) and hierarchical frames MUST report `PS1404` and materialize as the placeholder. 12-bit frames give `Gray16` or `Rgb48`, or a format of 8 bits when the caller prefers it. | P2 | M6 | U |
| FR-IMG-270 | The JPEG encoder MUST write baseline sequential JFIF: SOI, APP0 (JFIF 1.02 with density from `Dpi`, else 1:1 aspect), APP2 ICC when the image has a non-sRGB profile and `EmbedProfile` is true, DQT, SOF0, DHT, SOS, entropy data and EOI. | P0 | M2 | U |
| FR-IMG-271 | Quantization tables MUST be the T.81 Annex K.1 tables scaled by quality q (1–100): scale = 5000 ÷ q for q < 50, else 200 − 2q; entry = clamp(⌊(base × scale + 50) ÷ 100⌋, 1, 255). | P0 | M2 | U |
| FR-IMG-272 | The encoder MUST use the Annex K.3 Huffman tables by default and optimal tables per Annex K.2 when `OptimizeHuffman` is true. | P0 | M2 | U |
| FR-IMG-273 | The encoder MUST support 4:4:4, 4:2:2 and 4:2:0 subsampling with box-filtered chroma, grayscale output for `Gray8` input, and optional restart intervals. | P0 | M2 | U |
| FR-IMG-274 | Inputs with alpha MUST be flattened onto `Background` (default white) before encoding, reporting `PS1421` when some alpha was below 255. | P0 | M2 | U |
| FR-IMG-275 | Enhancement: the encoder MUST be able to write progressive JPEG with the scan script of section 6.4.8, for web outputs. | P2 | M6 | U |

### 4.13 GIF

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-290 | The GIF decoder MUST accept GIF87a and GIF89a, parse the logical screen descriptor, global and local colour tables, image descriptors, extensions and trailer, and tolerate a missing trailer. | P0 | M2 | U, F |
| FR-IMG-291 | LZW decoding MUST support minimum code sizes 2 to 8 (1 treated as 2), clear and end codes, code widths growing to 12 bits, and deferred clear (no new entries once 4,096 exist); excess data MUST be ignored and missing data reported with `PS1402`. | P0 | M2 | U, F |
| FR-IMG-292 | Interlaced images MUST be de-interlaced with the four GIF89a passes. | P0 | M2 | U |
| FR-IMG-293 | The Graphic Control Extension MUST give the next image's transparent index, delay (centiseconds) and disposal (0–3); frames MUST be composited on a transparent canvas of the logical screen size, ignoring the background colour index as browsers do. | P0 | M2 | U |
| FR-IMG-294 | Disposal 2 MUST clear the frame rectangle to transparent, disposal 3 MUST restore the canvas to its state before the frame, and values 4–7 MUST behave as 1. | P0 | M2 | U |
| FR-IMG-295 | `NETSCAPE2.0` and `ANIMEXTS1.0` application extensions MUST give the loop count, the number of plays (0 = infinite): a field of 0 gives 0 and a field of n gives n+1; delays of 0 or 1 centisecond MUST be reported as 10 centiseconds for playback. | P1 | M2 | U |
| FR-IMG-296 | Frame 0 decoding MUST decode only the first image; the frame count MUST be computed by skipping image data without decoding it. | P0 | M2 | U, B |
| FR-IMG-297 | Frames outside the logical screen MUST be clipped to it; a 0×0 logical screen MUST take the first frame's size. | P0 | M2 | U |
| FR-IMG-300 | The GIF encoder MUST write GIF89a with a global palette (or local palettes per frame when frames differ), quantized by the configured quantizer and dither (FR-IMG-590..593), a transparent index for pixels with alpha below `AlphaThreshold`, and LZW codes with a clear code whenever the table reaches 4,096 entries. | P0 | M2 | U |
| FR-IMG-301 | `GifWriter` MUST write frames with Graphic Control Extensions (delay rounded to centiseconds, disposal, transparency) and a `NETSCAPE2.0` extension when `LoopCount` (0 to 65,536 plays) is not 1, holding 0 for 0 and `LoopCount`-1 otherwise. | P1 | M2 | U |
| FR-IMG-302 | Enhancement: `GifWriter` MUST encode each frame after the first as the minimal changed rectangle against the previous composited frame, with unchanged pixels mapped to the transparent index. | P2 | M6 | U |

### 4.14 BMP and DIB

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-310 | The BMP decoder MUST accept files with the `BM` file header and headerless DIBs (clipboard DIBs, [MS-ODRAW] DIB blips, metafile bitmaps) with BitmapCoreHeader (12), BitmapInfoHeader (40), V2 (52), V3 (56), V4 (108) and V5 (124) headers; OS/2 2.x headers (16 and 64) MUST decode as P2. | P0 | M2 | U |
| FR-IMG-311 | Bit counts 1, 2, 4, 8, 16, 24 and 32 MUST decode; 64-bit images MUST report `PS1404`. | P0 | M2 | U |
| FR-IMG-312 | Compression BI_RGB, BI_RLE8, BI_RLE4 and BI_BITFIELDS MUST decode; other values, 6 included, give PS1404 (BI_ALPHABITFIELDS is left out: the Windows CE BITMAPINFOHEADER page names it, but no Microsoft page or open specification found gives its number, section 13); BI_JPEG and BI_PNG payloads MUST be handed to the JPEG and PNG decoders. | P0 | M2 | U |
| FR-IMG-313 | Positive heights MUST decode bottom-up and negative heights top-down, with rows padded to 4 bytes; RLE images with negative height MUST be rejected with `PS1404`. | P0 | M2 | U |
| FR-IMG-314 | RLE decoding MUST implement encoded runs, word-aligned absolute runs, end-of-line, end-of-bitmap and delta escapes; pixels skipped by delta or end-of-line MUST be transparent. | P0 | M2 | U, F |
| FR-IMG-315 | Bit-field masks MUST be applied with each field scaled to 8 bits as round(v × 255 ÷ max); 16-bit BI_RGB MUST use 5-5-5; 32-bit BI_RGB MUST be opaque, ignoring the fourth byte. | P0 | M2 | U |
| FR-IMG-316 | Palettes MUST use `biClrUsed` entries when non-zero, else 2^bitcount, with RGBTRIPLE entries for core headers and RGBQUAD otherwise; indices beyond the palette MUST decode as black. | P0 | M2 | U |
| FR-IMG-317 | V5 headers with PROFILE_EMBEDDED MUST supply the ICC profile; PROFILE_LINKED MUST be ignored (no file access) with `PS1412`; LCS_sRGB and LCS_WINDOWS_COLOR_SPACE MUST be treated as sRGB. | P1 | M2 | U |
| FR-IMG-318 | DPI MUST come from `biXPelsPerMeter` and `biYPelsPerMeter` × 0.0254, unspecified when zero. | P0 | M2 | U |
| FR-IMG-320 | The BMP encoder MUST write 1-, 4- and 8-bit images with palettes and 24-bit images with BitmapInfoHeader, and 32-bit images with BitmapV5Header and BI_BITFIELDS masks (alpha mask 0xFF000000), bottom-up, with resolution fields from `Dpi`. | P0 | M2 | U |

### 4.15 TIFF

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-330 | The TIFF decoder MUST read little- and big-endian classic TIFF (42) and BigTIFF (43, 8-byte offsets), follow the IFD chain to enumerate pages, and detect IFD loops. | P0 | M2 | U, F |
| FR-IMG-331 | The decoder MUST support all TIFF 6.0 and BigTIFF field types, inline values (4 bytes, 8 for BigTIFF), and report `PS1402` for entries whose data lies outside the file. | P0 | M2 | U, F |
| FR-IMG-332 | Strips and tiles MUST decode, including short last strips, cropped edge tiles, and planar configurations 1 and 2. | P0 | M2 | U |
| FR-IMG-333 | Compression 1 (none), 32773 (PackBits), 5 (LZW with TIFF early change) and 8 and 32946 (Deflate) MUST decode, with predictor 2 for 8- and 16-bit samples; old-style LSB-first LZW MUST decode as P2. | P0 | M2 | U |
| FR-IMG-334 | Compression 2 (CCITT modified Huffman), 3 (T.4 1D and 2D, T4Options bit 0 and fill bits) and 4 (T.6) MUST decode bilevel images per section 6.4.11, honouring FillOrder 2. | P0 | M2 | U, F |
| FR-IMG-335 | Compression 7 (JPEG with JPEGTables) MUST decode strips and tiles through the JPEG decoder, including YCbCr photometric with its subsampling. | P1 | M2 | U |
| FR-IMG-336 | Photometric 0 and 1 (gray at 1, 2, 4, 8 and 16 bits), 2 (RGB at 8 and 16 bits), 3 (palette, 16-bit ColorMap entries scaled by ⌊v ÷ 257⌋), 5 (CMYK with InkSet 1) and 6 (YCbCr with YCbCrSubSampling) MUST decode; 8 (CIELab) MUST decode as P2. | P0 | M2 | U |
| FR-IMG-337 | ExtraSamples 1 (associated alpha) and 2 (unassociated alpha) MUST be honoured; 0 (unspecified) MUST be treated as unassociated alpha when it is the only extra sample of a gray or RGB image. | P0 | M2 | U |
| FR-IMG-338 | SampleFormat 2 (signed) and 3 (IEEE float, 16 and 32 bits) MUST decode by mapping the sample range linearly to [0, 1]. The range is that of SMinSampleValue and SMaxSampleValue when the file has them, else the range of the type for integers and 0 to 1 for floats; values outside are clamped and NaN gives 0. | P2 | M6 | U |
| FR-IMG-339 | Pages with NewSubfileType bit 0 (reduced resolution) MUST be excluded from the page count; ICC profile (34675), XResolution, YResolution, ResolutionUnit (1, 2, 3) and Orientation (274) MUST be exposed as metadata. | P0 | M2 | U |
| FR-IMG-340 | The TIFF encoder MUST write classic little-endian TIFF with compression none, PackBits, LZW (optionally with predictor 2, also on 16-bit samples), Deflate (8, optionally with predictor 2 on 8-bit samples), CCITT modified Huffman (2), Group 3 1D (3, T4Options 0) and Group 4 (4); photometric BlackIsZero, WhiteIsZero, RGB, RGBA (ExtraSamples 2) and palette; strips of about `StripTargetBytes`; and IFD entries sorted by tag. | P0 | M2 | U |
| FR-IMG-341 | CCITT compressions MUST be accepted only for 1-bit images; any other pixel format with a CCITT compression MUST fail with `ArgumentException` naming the format. | P0 | M2 | U |
| FR-IMG-342 | `TiffWriter` MUST write one IFD per page with NewSubfileType 2 (page) in a file of several pages and 0 in a file of one page (as the single-image encoder writes; chapter 25 SR-RAS-005 asks for this), PageNumber (index, total) completed in `Complete`, per-page resolution tags and Software "PowerSharp" with the package version without its build suffix, so that output stays deterministic. `Indexed4` and `Indexed8` pages are palette pages whose colours `TiffEncoderOptions.Palette` (RGBA, four bytes each; alpha is not written) gives. | P0 | M2 | U |
| FR-IMG-343 | `TiffWriter` MUST switch to BigTIFF automatically when an offset would exceed 4 GiB. | P2 | M6 | U |

### 4.15.1 CCITT fax codec (container-independent)

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-345 | `CcittFax.Decode` MUST decode a bare CCITT stream, without any container, from caller-supplied `CcittFaxParameters` with the semantics of the ISO 32000-2 §7.4.6 `CCITTFaxDecode` filter: K < 0 Group 4 (T.6), K = 0 Group 3 one-dimensional (T.4 MH), K > 0 Group 3 mixed one- and two-dimensional (T.4 MR, tag bit after each EOL). | P0 | M2 | U, F |
| FR-IMG-346 | `Columns` (default 1,728) MUST set the row width in pixels; `Rows` (default 0) MUST bound the row count, 0 meaning until end of data, RTC or EOFB. | P0 | M2 | U |
| FR-IMG-347 | `EncodedByteAlign` MUST byte-align each encoded row (Group 3: the data after each EOL; Group 4: each row); `EndOfLine` true MUST require an EOL before each row and accept fill bits before it; `EndOfBlock` true MUST stop at RTC (six EOLs) or EOFB, and false MUST decode exactly `Rows` rows. With K > 0, byte alignment and EOLs the decoder MUST accept both layouts: the fill bits before the EOL, which then ends on a byte boundary with the tag bit and the row directly after it, and the row aligned after the tag bit. With K < 0 and `EndOfLine` an EOL before each row MUST be accepted. With K > 0 and neither EOLs nor tag bits every K-th row is one-dimensional. | P0 | M2 | U |
| FR-IMG-348 | Decoded rows MUST be stored with 1 = black, most significant bit first; `Bitonal.CopyRows(destination, blackIs1)` MUST write them with the polarity the caller's `BlackIs1` asks for (false: 0 = black, the PDF default). | P0 | M2 | U |
| FR-IMG-349 | Up to `DamagedRowsBeforeError` damaged rows (invalid codes, resynchronized at the next EOL when EOLs are present) MUST be tolerated, each filled from the previous row (white for the first) and counted in `Bitonal.DamagedRows` with `PS1402`; one more MUST end decoding with the rows so far, or `ImageDecodeException` when there are none. | P1 | M2 | U, F |
| FR-IMG-350 | The TIFF decoder and encoder MUST use `CcittFax`: compression 2 as `ByteAlignedRowsWithoutEol`, compression 3 as K = 0 or 1 from T4Options bit 0 with `EncodedByteAlign` from T4Options bit 2, compression 4 as K = −1, and FillOrder 2 as `LeastSignificantBitFirst`. | P0 | M2 | U |
| FR-IMG-351 | `CcittFax.Encode` MUST write Group 4 (K < 0), Group 3 one-dimensional (K = 0) with EOLs and optional byte alignment, and modified Huffman rows without EOL, from `Bitonal` input, so that `Decode` with the same parameters returns identical rows. | P0 | M2 | U |
| FR-IMG-352 | Decoding MUST stop at `Columns × Rows` pixels (`MaxPixels` when `Rows` is 0), reject `Columns` outside 1 to `MaxDimension` with `ArgumentOutOfRangeException`, and check cancellation every 64 rows. | P0 | M2 | U, F |

### 4.16 ICO and CUR

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-370 | The ICO/CUR decoder MUST parse ICONDIR and ICONDIRENTRY records (0 meaning 256 for width and height) and decode each entry's PNG payload, or its DIB payload with XOR image and AND mask (DIB height doubled). | P1 | M2 | U, F |
| FR-IMG-371 | For DIB entries the AND mask MUST define transparency unless the entry is 32-bit with any non-zero alpha, in which case the alpha channel MUST be used. | P1 | M2 | U |
| FR-IMG-372 | With `FrameIndex = −1` the decoder MUST choose the smallest entry at least as large as `TargetSize` (else the largest), ties broken by higher bit depth; without a target it MUST choose the largest entry. | P1 | M2 | U |

### 4.17 Other formats

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-380 | The WebP decoder MUST decode lossy (VP8), lossless (VP8L) and extended (VP8X with ALPH, ICCP, EXIF) files per RFC 9649, and animated files (ANIM/ANMF) frame by frame with frame 0 for static use. Lossy pixels convert to RGB with the studio-range matrix of ITU-R BT.601 (the recommendation RFC 9649 names); how chroma is upsampled is left to the decoder. | P1 | M2 | U, F |
| FR-IMG-381 | The WebP encoder MUST write lossless VP8L, and lossy VP8 with alpha in VP8X/ALPH. | P2 | M6 | U |
| FR-IMG-382 | AVIF 1.1, JPEG XL (ISO/IEC 18181-1:2024) and HEIC decoders MAY be provided; when present they MUST report HDR content and tone-map it as FR-IMG-220 specifies. | P3 | M7 | U |
| FR-IMG-383 | When `TranscodeForCompatibility` is true and the image processing service is present, `ImageCollection.Add`, when `AddImageOptions.Transcoder` is given (the collection looks for no service of its own; the picture operations give `LayoutServices.ImageTranscoder`), MUST store WebP, AVIF, JPEG XL and HEIC inputs as PNG (sources with alpha or lossless coding) or JPEG at quality 92 (opaque lossy sources) and report `PS1422`; with no transcoder or no decoder for the format it MUST store the original bytes and report `PS1417` to `AddImageOptions.Diagnostics`. | P1 | M2 | U |
| FR-IMG-384 | JPEG XR (HD Photo, used for `a14:imgLayer` originals) and PICT decoders MAY be provided; without them such images MUST be preserved and materialize as the placeholder with `PS1404`. Version 2 PICT pictures are interpreted into a sub-list like EMF and WMF (T14.11.05); an opcode that is not drawn reports `PS1404`. | P3 | M7 | U |

### 4.18 EMF interpreter

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-390 | The metafile interpreter MUST play EMF records in order into a `VectorImage` whose sub-list is in points, mapping the header frame (`rclFrame`, 0.01 mm) to the image bounds (section 6.7.1). | P0 | M2 | U, V |
| FR-IMG-391 | Every record size MUST be validated (at least 8, a multiple of 4, within the remaining data); playback MUST stop at EMR_EOF or the end of data, reporting `PS1408` for skipped malformed records. | P0 | M2 | U, F |
| FR-IMG-392 | The device-context state MUST hold world transform, mapping mode, window and viewport origin and extent, current position, selected pen, brush, font and palette, background mode and colour, text colour and alignment, polygon fill mode, ROP2, stretch mode, miter limit, arc direction, clip region, meta region, brush origin and layout; SaveDC and RestoreDC (relative and absolute) MUST save and restore all of it. | P0 | M2 | U |
| FR-IMG-393 | All eight mapping modes MUST be supported with the scale factors of section 6.7.2, including isotropic extent adjustment. | P0 | M2 | U |
| FR-IMG-394 | EMR_SETWORLDTRANSFORM and EMR_MODIFYWORLDTRANSFORM (MWT_IDENTITY, MWT_LEFTMULTIPLY, MWT_RIGHTMULTIPLY, MWT_SET) MUST be supported. | P0 | M2 | U |
| FR-IMG-395 | The object table MUST hold up to `nHandles` objects (at most `MaxMetafileObjects`); stock objects (0x80000000 + index) MUST map to the GDI stock pens, brushes, fonts and palette; selecting an empty index MUST be ignored with `PS1408`. | P0 | M2 | U |
| FR-IMG-396 | Pens from EMR_CREATEPEN and EMR_EXTCREATEPEN MUST support solid, dash, dot, dash-dot, dash-dot-dot, null, inside-frame, user-style and alternate styles; cosmetic and geometric types; round, square and flat end caps; round, bevel and miter joins; and brush-based geometric pens (section 6.7.3). | P0 | M2 | U |
| FR-IMG-397 | Brushes MUST support solid, null, hatched (the six HS_* styles as 8×8 patterns of the cells of RR-IMG-005, honouring background mode and colour), pattern and DIB pattern brushes tiled from the brush origin. | P0 | M2 | U |
| FR-IMG-398 | Drawing records MUST be supported: MoveToEx, LineTo, Polyline, PolylineTo, PolyPolyline, Polygon, PolyPolygon, PolyBezier, PolyBezierTo, PolyDraw (32- and 16-bit point variants), Rectangle, RoundRect, Ellipse, Arc, ArcTo, Chord, Pie, AngleArc, SetArcDirection, SetPixelV, FillRgn, FrameRgn, PaintRgn and InvertRgn. | P0 | M2 | U |
| FR-IMG-399 | Path bracket records (BeginPath, EndPath, CloseFigure, AbortPath, FillPath, StrokePath, StrokeAndFillPath, FlattenPath, WidenPath, SelectClipPath) MUST accumulate figures while a path is open and apply them as section 6.7.4 defines. | P0 | M2 | U |
| FR-IMG-400 | Clipping records (IntersectClipRect, ExcludeClipRect, OffsetClipRgn, ExtSelectClipRgn with RGN_AND, RGN_OR, RGN_XOR, RGN_DIFF and RGN_COPY, SelectClipPath, SetMetaRgn) MUST produce the exact clip of section 6.7.5. | P0 | M2 | U, V |
| FR-IMG-401 | Text records (ExtTextOutW, ExtTextOutA, PolyTextOutW, PolyTextOutA, SmallTextOut) MUST render as glyph runs through chapter 12 per section 6.7.6, including dx spacing, glyph-index mode, escapement, alignment, opaque background, clipping and underline/strikeout. | P0 | M2 | U, V |
| FR-IMG-402 | Bitmap records (BitBlt, StretchBlt, StretchDIBits, SetDIBitsToDevice, MaskBlt, PlgBlt, AlphaBlend, TransparentBlt) MUST draw through image resources with the ROP mapping of section 6.7.7 and DIB colour usage RGB or palette indices. | P0 | M2 | U, V |
| FR-IMG-403 | EMR_ALPHABLEND MUST apply SourceConstantAlpha and, with AC_SRC_ALPHA, treat the source as premultiplied. | P0 | M2 | U |
| FR-IMG-404 | EMR_GRADIENTFILL MUST render rectangle modes as linear gradients and triangle mode as Gouraud-shaded images computed in `PowerSharp.Imaging`. | P1 | M2 | V |
| FR-IMG-405 | Palette records (CreatePalette, SelectPalette, RealizePalette, SetPaletteEntries, ResizePalette) MUST maintain the logical palette used by DIB_PAL_COLORS bitmaps and PALETTEINDEX colours. | P1 | M2 | U |
| FR-IMG-406 | EMR_COMMENT MUST be dispatched: EMF+ data (section 4.19), public BEGINGROUP/ENDGROUP (ignored), MULTIFORMATS (the embedded EMF rendered in place, else ignored), WINDOWS_METAFILE (the embedded WMF rendered in place); other comments ignored. | P1 | M2 | U |
| FR-IMG-407 | Records without visual effect (OpenGL, colour management, SETICMMODE, SETCOLORADJUSTMENT, FORCEUFIMAPPING, NAMEDESCAPE, EXTESCAPE, DRAWESCAPE) MUST be ignored; EMR_EXTFLOODFILL MUST be ignored with `PS1409`. | P0 | M2 | U |
| FR-IMG-408 | ROP2 modes R2_COPYPEN, R2_BLACK, R2_WHITE and R2_NOP MUST be exact; R2_NOT MUST be approximated by a difference blend with white; other modes MUST draw as R2_COPYPEN with `PS1409` once per metafile. | P1 | M2 | U |
| FR-IMG-409 | SetLayout with LAYOUT_RTL MUST mirror the logical x-axis as GDI does (measured: about the width of the reference device), excluding bit block transfers when LAYOUT_BITMAPORIENTATIONPRESERVED is set; StretchDIBits is mirrored even then, and glyphs stay upright in a mirrored box. | P2 | M3 | U |

### 4.19 EMF+

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-450 | EMF+ records MUST be read from EMR_COMMENT records with the `EMF+` identifier, assembling continued object records (TotalObjectSize) before use. In files of GDI+ TotalObjectSize follows DataSize and the last part has the continuation flag as well, unlike [MS-EMFPLUS] section 2.3.5.1, so an object is complete when TotalObjectSize bytes have arrived. | P0 | M2 | U, F |
| FR-IMG-451 | When an EmfPlusHeader is present, the interpreter MUST render EMF+ records and skip EMF drawing records, except EMF records that follow an EmfPlusGetDC record until the next EMF+ record, for both dual and EMF+-only metafiles. | P0 | M2 | U, V |
| FR-IMG-452 | If EMF+ playback fails fatally in a dual metafile (a damaged object), the interpreter MUST discard the partial result and play the EMF records instead, reporting `PS1418`. In an EMF+-only file the record MUST be left out with `PS1408` or `PS1409`. | P0 | M2 | U |
| FR-IMG-453 | The EMF+ object table (64 entries) MUST hold brushes, pens, paths, regions, images, fonts, string formats, image attributes and custom line caps, replacing an entry when an object with the same ID arrives. | P0 | M2 | U |
| FR-IMG-454 | Brushes MUST support solid colour, the 53 hatch styles, texture (transform, wrap mode), linear gradient (blend factors or preset colours, wrap mode, transform) and path gradient (centre colour, surround colours, focus scales, blend), mapped to display-list paints per section 6.8.2. | P0 | M2 | U, V |
| FR-IMG-455 | Pens MUST support width and unit, transform, start and end caps including anchor caps and custom or adjustable-arrow caps, joins including MiterClipped, miter limit, dash style, custom dash, dash offset, dash cap, compound arrays and inset alignment. | P0 | M2 | U, V |
| FR-IMG-456 | Paths MUST decode float, compressed 16-bit and relative point encodings with point types and markers. | P0 | M2 | U |
| FR-IMG-457 | Drawing records MUST be supported: Clear, FillRects, DrawRects, FillPolygon, DrawLines, FillEllipse, DrawEllipse, FillPie, DrawPie, DrawArc, FillRegion, FillPath, DrawPath, DrawBeziers, FillClosedCurve, DrawClosedCurve, DrawCurve (cardinal splines, section 6.8.3), DrawImage, DrawImagePoints and DrawDriverString, with inline ARGB colours when the S flag is set. | P0 | M2 | U, V |
| FR-IMG-458 | DrawString MUST lay out text in its layout rectangle with the string format's alignment, line alignment, wrapping, NoWrap, NoClip, LineLimit, DirectionRightToLeft, DirectionVertical, tab stops and hotkey-prefix handling through chapter 12. Measured in GDI+: a line is the line spacing of the font (typographic metrics when USE_TYPO_METRICS is set) and the block is one eighth of an em higher; the margins and the tracking factor come from the string format (generic default: one sixth of an em and 1.03); a tab without tab stops has no width; vertical text is turned 90 degrees clockwise. | P1 | M3 | U, V |
| FR-IMG-459 | Transform records (Set, Reset, Multiply, Translate, Scale and RotateWorldTransform; SetPageTransform with every unit) and state records (Save, Restore, BeginContainer, BeginContainerNoParams, EndContainer) MUST be supported up to `MaxStateDepth`. | P0 | M2 | U |
| FR-IMG-460 | Clipping records (SetClipRect, SetClipPath, SetClipRegion, ResetClip, OffsetClip) MUST support combine modes Replace, Intersect, Union, XOR, Exclude and Complement per section 6.7.5. | P0 | M2 | U |
| FR-IMG-461 | EmfPlusImage objects MUST decode raw bitmaps in every EMF+ pixel format and compressed bitmaps (PNG, JPEG, GIF, TIFF, BMP), and metafile images by recursive interpretation up to `MaxNestedImages`. | P0 | M2 | U |
| FR-IMG-462 | Property records (SetAntiAliasMode, SetTextRenderingHint, SetTextContrast, SetInterpolationMode, SetPixelOffsetMode, SetCompositingQuality, SetRenderingOrigin) MUST be tracked, interpolation mode MUST select image interpolation, and SetCompositingMode SourceCopy MUST be approximated as source-over with `PS1409`. | P1 | M2 | U |
| FR-IMG-463 | EmfPlusSerializableObject image effects (blur, sharpen, colour matrix, brightness/contrast, hue/saturation/lightness, levels, tint, colour balance, red-eye, colour curve, colour LUT) MUST be ignored with `PS1409`. | P3 | M7 | U |

### 4.20 WMF

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-480 | The WMF interpreter MUST read placeable files (key 0x9AC6CDD7, bounding box, units per inch, checksum mismatch reported but tolerated) and standard headers (memory and disk types, versions 0x0100 and 0x0300). | P0 | M2 | U, F |
| FR-IMG-481 | WMF records MUST be validated by their 32-bit word size and played through the same device-context model as EMF, with 16-bit coordinates. | P0 | M2 | U |
| FR-IMG-482 | Each created object MUST take the lowest free object-table index, as GDI does, and SelectObject and DeleteObject MUST use those indices. | P0 | M2 | U |
| FR-IMG-483 | The interpreter MUST support window and viewport origin, extent, offset and scale records; SetMapMode; SaveDC/RestoreDC; background, text, alignment, fill-mode and ROP2 state; CreatePenIndirect, CreateBrushIndirect, CreateFontIndirect, CreatePatternBrush, DIBCreatePatternBrush, CreatePalette, CreateRegion; MoveTo, LineTo, Polyline, Polygon, PolyPolygon, Rectangle, RoundRect, Ellipse, Arc, Chord, Pie, SetPixel; TextOut, ExtTextOut; BitBlt, StretchBlt, DIBBitBlt, DIBStretchBlt, StretchDIB, SetDIBToDev, PatBlt; IntersectClipRect, ExcludeClipRect, OffsetClipRgn, SelectClipRegion; FillRegion, FrameRegion, InvertRegion, PaintRegion; and Escape. | P0 | M2 | U |
| FR-IMG-484 | When a WMF carries a complete EMF in ESCAPE_ENHANCED_METAFILE records, the interpreter MUST render that EMF instead of the WMF records. | P1 | M2 | U |
| FR-IMG-485 | Device-dependent Bitmap16 sources in BitBlt and StretchBlt MUST decode when monochrome; other depths MUST be skipped with `PS1409`. | P2 | M3 | U |

### 4.21 SVG interpreter

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-500 | `SvgDocument.Load` MUST parse with `XmlReader` using `DtdProcessing.Parse`, a null `XmlResolver`, `MaxCharactersFromEntities = MaxEntityCharacters` and a document size limit, so internal entities work and nothing external is ever fetched. | P0 | M2 | U, F |
| FR-IMG-501 | Elements MUST be recognized by local name in the SVG namespace; a root `svg` without namespace MUST be accepted with `PS1410`; elements in other namespaces MUST be ignored with their subtrees. | P0 | M2 | U |
| FR-IMG-502 | `svg` (nested viewports), `g`, `defs`, `symbol`, `use`, `switch`, `a`, `title`, `desc` and `metadata` MUST behave as section 6.9.1 defines; `a` MUST render as `g` and MAY emit a display-list link. | P0 | M2 | U |
| FR-IMG-503 | `style` elements and `style` attributes MUST be applied with the CSS subset and cascade of section 6.9.2, including specificity, `!important`, inheritance and `inherit`. | P0 | M2 | U |
| FR-IMG-504 | Lengths MUST support px, pt, pc, mm, cm, in, em, ex, % and unitless numbers, with percentages resolved per SVG 1.1 §7.10. | P0 | M2 | U |
| FR-IMG-505 | `viewBox` and `preserveAspectRatio` (nine alignments, `none`, `meet`, `slice`) MUST produce the viewport transform of SVG 1.1 §7.8 for `svg`, `symbol`, `image`, `marker` and `pattern`. | P0 | M2 | U |
| FR-IMG-506 | `transform` lists MUST support matrix, translate, scale, rotate (with centre), skewX and skewY, plus `transform-origin` (SVG 2). | P0 | M2 | U |
| FR-IMG-507 | `rect` (with the rx/ry rules), `circle`, `ellipse`, `line`, `polyline`, `polygon` and `path` MUST produce geometry per SVG 1.1 chapters 8 and 9, with zero or negative dimensions disabling rendering as specified there. | P0 | M2 | U |
| FR-IMG-508 | Path data MUST parse per the SVG 1.1 §8.3.9 grammar (all commands, relative and implicit forms, compact flags and numbers), render up to the first error (§F.2) with `PS1410`, and convert arcs per §F.6 into cubic segments of at most 90°. | P0 | M2 | U, F |
| FR-IMG-509 | `fill`, `fill-rule`, `fill-opacity`, `stroke`, `stroke-width`, `stroke-linecap`, `stroke-linejoin`, `stroke-miterlimit`, `stroke-dasharray`, `stroke-dashoffset`, `stroke-opacity`, `opacity`, `color`, `visibility` and `display` MUST follow SVG 1.1 semantics and defaults. | P0 | M2 | U, V |
| FR-IMG-510 | Paint values `none`, colours, `currentColor` and `url(#id)` with fallback MUST be supported, with colours in CSS Color 4 syntax (named colours, 3/4/6/8-digit hex, `rgb()`, `rgba()`, `hsl()`, `hsla()`, `transparent`). | P0 | M2 | U |
| FR-IMG-511 | `linearGradient` and `radialGradient` MUST support units, transform, spread methods, stops with offset clamping and monotonic correction, `stop-color` and `stop-opacity`, `href` inheritance of attributes and stops with cycle detection, focal-point correction and `fr`. | P0 | M2 | U, V |
| FR-IMG-512 | `pattern` MUST support patternUnits, patternContentUnits, viewBox, patternTransform, `href` inheritance and overflow clipping, producing a `PatternPaint` with a tile sub-list. | P0 | M2 | U, V |
| FR-IMG-513 | `clipPath` MUST support clipPathUnits, `clip-rule`, child transforms, `use` children, nested `clip-path` and text children, producing clip paths, glyph clips, or a mask layer when the combination has no path equivalent. | P0 | M2 | U, V |
| FR-IMG-514 | `mask` MUST support maskUnits, maskContentUnits, the mask region, luminance masks and `mask-type: alpha`, producing a display-list soft mask. | P0 | M2 | U, V |
| FR-IMG-515 | `marker` MUST support `marker-start`, `marker-mid`, `marker-end` and the `marker` shorthand, markerUnits, markerWidth/Height, refX/refY, viewBox, `orient` (`auto`, `auto-start-reverse`, angles) and overflow clipping. | P1 | M2 | U, V |
| FR-IMG-516 | `text` and `tspan` MUST render with x/y/dx/dy/rotate lists, `text-anchor` per text chunk, font properties, `letter-spacing`, `word-spacing`, `text-decoration`, `xml:space` whitespace rules, bidi and shaping through chapter 12. | P1 | M2 | U, V |
| FR-IMG-517 | `textPath`, `textLength`, `lengthAdjust`, `baseline-shift` and vertical writing modes MUST render. | P2 | M6 | V |
| FR-IMG-518 | `image` MUST render `data:` URIs (base64 and percent-encoded) of supported raster formats and SVG, and other references only through the resolver, honouring `preserveAspectRatio` and `MaxNestedImages`. | P0 | M2 | U |
| FR-IMG-519 | `switch` MUST render the first child whose `requiredFeatures` (always true), `requiredExtensions` (true only when empty) and `systemLanguage` (matched against `SystemLanguages`, default the render culture's language and `en`) all evaluate true. | P1 | M2 | U |
| FR-IMG-520 | The filters `feGaussianBlur`, `feOffset`, `feFlood`, `feMerge`, `feColorMatrix`, `feComposite`, `feBlend`, `feDropShadow` and `feComponentTransfer` MUST be supported per section 6.9.10; any other primitive MUST disable the whole filter (element drawn unfiltered) with `PS1410`. | P1 | M2 | U, V |
| FR-IMG-521 | `feMorphology`, `feImage` and `feTile` MUST be supported. | P2 | M6 | V |
| FR-IMG-522 | `use` MUST instantiate the referenced element with the `use` element as inheritance parent, translate by x/y, size `symbol` and `svg` targets by width/height, reject self-references and cycles with `PS1411`, and count instances against `MaxSvgUseExpansions`. | P0 | M2 | U, F |
| FR-IMG-523 | `script`, event attributes, animation elements (`animate`, `animateTransform`, `animateMotion`, `animateColor`, `set`), `foreignObject`, `cursor`, `view` and SVG fonts MUST be ignored; `foreignObject` MUST report `PS1410` once. | P0 | M2 | U |
| FR-IMG-524 | Group opacity, `mix-blend-mode` and `isolation` MUST map to display-list layers with opacity, blend mode and isolation. | P1 | M2 | V |
| FR-IMG-525 | `href` without the xlink namespace (SVG 2) MUST be accepted wherever `xlink:href` is, taking precedence when both exist. | P0 | M2 | U |
| FR-IMG-526 | `paint-order` and `vector-effect: non-scaling-stroke` (SVG 2) MUST be honoured. | P1 | M2 | V |
| FR-IMG-527 | `shape-rendering: crispEdges` MUST turn off antialiasing where the display list allows it, and `image-rendering: pixelated` MUST select nearest-neighbour sampling. | P2 | M3 | V |

### 4.22 SVG conversion

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-570 | `SvgConversion.ToShapes(svg, shapes, bounds)` (in `PowerSharp.Rendering`) MUST add a group shape whose children reproduce the SVG with custom geometry, solid and gradient fills, outlines, text boxes or outlined text, and nested groups, per section 6.10. | P1 | M6 | U, V |
| FR-IMG-571 | Content DrawingML cannot express (masks, filters, non-pad spread methods, pattern paints, non-rectangular clips, translucent groups whose content overlaps) MUST become picture shapes holding rasterized renderings of just that content at `RasterScale` (default 2 at 96 DPI). | P1 | M6 | V |
| FR-IMG-572 | `SvgImage.WriteAsEmf(stream)` (in `PowerSharp.Export.Svg`) MUST write the interpreted SVG as EMF with EMF+ dual records through the chapter 29 EMF writer. | P2 | M6 | U |

### 4.23 Image processing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-580 | `ImageProcessor.Convert` MUST convert between all `PixelFormat` values with the formulas of section 6.11.1. | P0 | M2 | U |
| FR-IMG-581 | `Resample` MUST implement Nearest, Box, Triangle, CatmullRom, MitchellNetravali and Lanczos3 as separable filters with support widened for downsampling, normalized weights, premultiplied alpha and edge clamping (section 6.11.2). | P0 | M2 | U |
| FR-IMG-582 | Resampling and conversion kernels MUST use `Vector128`, `Vector256` and `Vector512` paths when hardware-accelerated and `TensorPrimitives` for bulk float work, with a scalar path producing bit-identical results. | P0 | M2 | U, B |
| FR-IMG-583 | `Crop`, `Orient` (all eight Exif orientations), right-angle rotations and flips MUST be lossless pixel operations. | P0 | M2 | U |
| FR-IMG-584 | Alpha flattening MUST composite onto the given background in gamma-encoded sRGB with source-over. | P0 | M2 | U |
| FR-IMG-590 | `Quantize` with `Wu` MUST implement Wu's quantizer on a 5-bit-per-channel histogram to at most `MaxColors` entries, with alpha either binarized at `AlphaThreshold` (GIF) or kept per palette entry (PNG), deterministically. | P0 | M2 | U |
| FR-IMG-591 | `QuantizerKind.Fixed` MUST map to the caller's palette, or the 216-colour web palette plus 40 grays when none is given, by nearest Euclidean RGB distance with ties to the lower index. The default palette is the web colours (levels 0, 51, ..., 255 per channel, red slowest) followed by the grays round(i × 255 ÷ 41), i = 1..40. An image with transparent pixels needs an entry of alpha 0: the default palette gives its last entry to it, a caller palette without one gets it appended, and a full caller palette without one maps by colour alone. | P1 | M2 | U |
| FR-IMG-592 | Floyd–Steinberg dithering MUST diffuse the error with weights 7/16, 3/16, 5/16 and 1/16 in raster order (left to right on every row), in 16-bit fixed point with clamping. | P0 | M2 | U |
| FR-IMG-593 | Ordered dithering MUST use the 8×8 Bayer matrix with thresholds (2m + 1) ÷ 128 − 0.5 times the palette step. | P0 | M2 | U |
| FR-IMG-594 | `Threshold` MUST produce 1-bit output from luminance with a fixed threshold, Otsu's threshold from the 256-bin histogram, or either dither reduced to two levels. | P0 | M2 | U |
| FR-IMG-595 | Quantization, dithering and thresholding MUST be deterministic and identical across RIDs and SIMD widths. | P0 | M2 | U |
| FR-IMG-596 | Enhancement: `ImageProcessor.ComputeDifferenceHash` and `EstimateSaliency` (section 6.4.4 and 6.11.4) MUST be reachable from the core through `IImageProcessingService`. | P2 | M6 | U |
| FR-IMG-597 | Enhancement: `ImageProcessor.SimulateColorVision(image, kind, severity)` MUST simulate protanopia, deuteranopia and tritanopia with the Machado, Oliveira and Fernandes (2009) matrices applied in linear sRGB, and achromatopsia as BT.709 luminance, for the accessibility renders of chapters 24 and 38. | P1 | M2 | U |

### 4.24 Colour management

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-610 | `IccProfile.Parse` MUST read v2 and v4 profiles (ICC.1:2022 normative): header fields, a bounds-checked tag table, and the tags `rXYZ`, `gXYZ`, `bXYZ`, `rTRC`, `gTRC`, `bTRC`, `kTRC`, `wtpt`, `chad`, `desc` (v2 text description or v4 `mluc`) and `cprt`. | P1 | M2 | U, F |
| FR-IMG-611 | `curv` (identity, gamma, table) and `para` (function types 0–4) curves MUST be evaluated in float and tabulated to 4,096 entries. | P1 | M2 | U |
| FR-IMG-612 | RGB matrix/TRC and gray TRC profiles MUST convert to sRGB through the D50 PCS with Bradford adaptation (section 6.12), clipping out-of-gamut values. | P1 | M2 | U |
| FR-IMG-613 | Profiles equivalent to sRGB (primaries, white point and TRC within 0.5%) MUST be detected and skip conversion: every XYZ value of the D50 colorants and of their sum within 0.005 of sRGB, and every tone curve, taken through the sRGB encoding, within 0.005 of the identity. The tone curve alone decides for gray profiles. | P1 | M2 | U, B |
| FR-IMG-614 | Transforms MUST be cached by the SHA-256 of the profile and the rendering intent, in one cache of the process that holds at most 32. The profile ID MUST NOT be a key: nothing checks it, so a file could replace the transform of the profile of another file. | P1 | M2 | U |
| FR-IMG-615 | LUT-based profiles (`mft1`, `mft2`, `mAB `, `mBA `) and CMYK and Lab sources MUST convert through the profile's A2B tag for the rendering intent with tetrahedral interpolation. A2B0 stands for a missing table of the intent, and any other table for a missing A2B0. A profile with tables and a matrix uses the tables. With more than three channels the last three take the tetrahedra and the ones before them are interpolated linearly. Black point compensation is not applied. TIFF files with inks give `Cmyk32`; only JPEG converts through the profile. | P2 | M6 | U |
| FR-IMG-616 | Invalid or unsupported profiles MUST be ignored (image treated as sRGB) with `PS1407`. | P1 | M2 | U, F |
| FR-IMG-617 | With `ColorConversion.KeepProfile`, decoders MUST leave pixels in the source space with the profile attached, so PDF export can pass the profile through. | P1 | M3 | U |
| FR-IMG-618 | `IccProfile` MUST be public API exposing version, class, data colour space, connection space, component count, header rendering intent, supported intents (intents with an A2B or B2A tag; all four for matrix/TRC and gray TRC profiles), description and profile ID, for chapters 27 (PDF ICC-based output) and 31 (PDF `ICCBased` colour spaces). | P1 | M2 | U, A |
| FR-IMG-619 | `IccTransform.ToSrgb(profile, intent)` MUST build a cached, thread-safe transform to sRGB for every profile kind the implementation supports (gray and RGB matrix/TRC at P1; LUT, CMYK and Lab at P2), using the requested intent when the profile supports it and the header intent otherwise (matrix/TRC profiles give the same colours for every intent, except that ICC-absolute scales XYZ by the media white over D50 unless the profile is for a display); unsupported profiles MUST raise `IccProfileException` (and `TryToSrgb` MUST return false). | P1 | M2 | U |
| FR-IMG-620 | `ConvertColor` MUST map one colour with components in [0, 1] (Lab as L in [0, 100] and a, b in [−128, 127]) to an sRGB `ColorF`, and `ConvertPixels`/`ConvertPixels16` MUST convert interleaved 8- and 16-bit buffers in bulk with results within 1/255 of `ConvertColor`. | P1 | M2 | U |
| FR-IMG-621 | `IccProfile.Srgb` (v4) and `IccProfile.SrgbV2` MUST be team-generated profiles built from the IEC 61966-2-1 primaries, white point and transfer function, for embedding in outputs (PDF/A output intents, PNG iCCP, JPEG APP2). Only the v4 profile states a profile ID; the v2 header reserves those bytes. | P1 | M2 | U |
| FR-IMG-622 | `IccProfile.TryParse` MUST never throw, and every profile MUST be parsed within `MaxIccProfileBytes` with bounds-checked tags. | P1 | M2 | U, F |

### 4.25 Image materializer and image-effect kernels

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-630 | `ImageMaterializer.Materialize(ImageResource, targetPixelSize)` MUST decode, crop, apply the effect chain and resample as section 6.13 defines, returning premultiplied sRGB RGBA8. | P0 | M2 | U |
| FR-IMG-631 | Results MUST be cached by (BlobId, crop, effect-chain hash, size bucket) in an LRU cache bounded by the session image budget; a cache hit MUST NOT decode again. | P0 | M2 | U, B |
| FR-IMG-632 | The size bucket MUST be the cropped source size divided by the largest power of two that keeps both dimensions at least the target size, and never larger than the source. | P0 | M2 | U |
| FR-IMG-633 | Kernels MUST implement the chapter 10 image effects alphaBiLevel, alphaCeiling, alphaFloor, alphaInv, alphaMod, alphaModFix, alphaRepl, biLevel, blur, clrChange, clrRepl, duotone, fillOverlay, grayscl, hsl, lum and tint with the formulas of chapter 10 §6.14, which are normative; section 6.13.3 of this chapter adds only kernel details (pixel formats, premultiplication and rounding) and MUST NOT redefine a formula. | P0 | M2 | U, V |
| FR-IMG-634 | Effects MUST apply in document order on straight 8-bit RGBA (blur at 16 bits) before resampling to the bucket size. | P0 | M2 | U |
| FR-IMG-635 | Undecodable images MUST materialize as the missing-image placeholder (RR-IMG-040) at the requested size, with `PS1406`. | P0 | M2 | U |
| FR-IMG-636 | Vector resources MUST be materialized only on explicit request, by rasterizing their sub-list through the injected `IDisplayListRasterizer`. | P0 | M2 | U |
| FR-IMG-637 | The materializer MUST be thread-safe and decode a given cache key at most once under concurrent requests. | P0 | M2 | U |

### 4.26 Public API shape

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-IMG-001 | The document-core types of section 3.3 MUST be sealed classes, records or record structs in the core assembly with no dependency on `PowerSharp.Imaging`, except `PictureFrame`, which is the `[ModelHierarchy]` base of the chapter 15 frames (FR-IMG-001). | P0 | M1 | A |
| IR-IMG-002 | `ImageSniffer`, `ImageFormat`, `ImageInfo` and `ExifOrientation` MUST live in the `PowerSharp.Primitives` assembly, in the namespace `PowerSharp.Primitives.Imaging`. | P0 | M1 | A |
| IR-IMG-003 | Codec, interpreter, processing and colour types of section 3.5 MUST live in `PowerSharp.Imaging` and depend only on Primitives, Graphics and Text. | P0 | M2 | A |
| IR-IMG-004 | Binary inputs MUST accept `ReadOnlySpan<byte>` or `ReadOnlyMemory<byte>`, `Stream` and file paths (API7); no public API MAY use `System.Drawing` types. | P0 | M1 | A |
| IR-IMG-005 | Option records MUST validate on construction: quality 1–100, PPI 36–1200, scales 0.25–8, limits positive. | P0 | M1 | U |
| IR-IMG-006 | `ImageDecodeException` MUST derive from `PowerSharpException` and carry the format, byte offset and reason. | P0 | M2 | U |
| IR-IMG-007 | `IImageProcessingService` MUST be optional; each requirement that needs it MUST state the behaviour without it, and its absence MUST never surface as `NullReferenceException`. | P0 | M1 | U |

## 5. Serialization mapping

Picture-fill children (`a:srcRect`, `a:stretch`, `a:fillRect`, `a:tile`) and blip effects are mapped in chapter 10; common shape elements (`p:cNvPr`, `p:spPr`, `p:style`) in chapter 09; placeholders in chapter 07; part naming and relationship IDs in chapter 21. PPT and ODP mappings are in chapters 22 and 23.

### 5.1 `p:pic`

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-IMG-001 | The reader MUST map `p:pic` to `PictureFrame` with children `p:nvPicPr`, `p:blipFill`, `p:spPr`, optional `p:style` and optional `p:extLst`; the writer MUST emit them in this schema order. | P0 | M1 | R, C |
| SR-IMG-002 | A `p:pic` without `p:blipFill` MUST be read with an empty fill and written back with `<p:blipFill/>` so the output is schema-valid, reporting `PS1423`. | P1 | M1 | R |
| SR-IMG-003 | `p:cNvPicPr@preferRelativeResize` (xsd:boolean, default true) MUST map to `PreferRelativeResize`; the writer MUST omit it when true unless it was present on load. | P0 | M1 | R |
| SR-IMG-004 | `a:picLocks` attributes `noGrp`, `noSelect`, `noRot`, `noChangeAspect`, `noMove`, `noResize`, `noEditPoints`, `noAdjustHandles`, `noChangeArrowheads`, `noChangeShapeType` and `noCrop` (xsd:boolean, default false) MUST map to the `PictureLocks` members of the same meaning; the writer MUST emit only true attributes, and MUST emit the element when any lock is true or it was present on load. | P0 | M1 | R |
| SR-IMG-005 | `p:nvPr@isPhoto` (xsd:boolean, default false) MUST map to `IsPhoto`; other `p:nvPr` content follows chapters 07, 09 and 15. | P0 | M1 | R |
| SR-IMG-006 | `p:blipFill` (CT_BlipFillProperties) MUST map to `PictureFrame.Fill` through the chapter 10 blip-fill mapping; this chapter maps its `a:blip` (section 5.2). | P0 | M1 | R |
| SR-IMG-007 | New pictures MUST be written with `<a:stretch><a:fillRect/></a:stretch>`, as PowerPoint writes. | P0 | M1 | R |
| SR-IMG-008 | A slide picture in a placeholder whose bounds equal the inherited bounds MUST be written with `p:spPr` lacking `a:xfrm` (PowerPoint form); otherwise `a:xfrm` MUST be written. | P1 | M1 | R |
| SR-IMG-009 | Where [MS-OI29500] records a PowerPoint deviation for `p:pic`, `a:blip` or image relationships, the reader MUST accept PowerPoint's form and the writer MUST produce it; E14 MUST list each such deviation in its conformance notes (TR-IMG-024). | P1 | M1 | R |

### 5.2 Blip relationships and blip extensions

Chapter 10 maps the `a:blip` element and its attributes to the `Blip` record (SR-FMT-031 and its neighbours). This chapter maps the relationships and parts those attributes point to.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-IMG-010 | The relationship named by `a:blip@r:embed`, of type `…/officeDocument/2006/relationships/image` (transitional) or `http://purl.oclc.org/ooxml/officeDocument/relationships/image` (strict), MUST resolve to an internal image part, which becomes a `PresentationImage` whose handle is stored in `Blip.Image`. | P0 | M1 | R |
| SR-IMG-011 | A missing relationship, missing part or empty part MUST leave `Blip.Image` null, keep the attribute value for re-emission, and report `PS1401`. | P0 | M1 | R |
| SR-IMG-012 | The relationship named by `a:blip@r:link` MUST be an image relationship with `TargetMode="External"`; its target string MUST reach `Blip.Link` unchanged. | P0 | M1 | R |
| SR-IMG-013 | The writer MUST create or reuse relationships for `Blip.Image`, `Blip.Link` and `Blip.SvgImage` in the part that contains the blip, with IDs from chapter 21. | P0 | M1 | R |
| SR-IMG-014 | The relationship named by `asvg:svgBlip@r:embed` (extension URI `{96DAC541-7B7A-43D3-8B79-37D633B846F1}`, namespace `http://schemas.microsoft.com/office/drawing/2016/SVG/main`) MUST resolve to an SVG part with content type `image/svg+xml`, referenced from `Blip.SvgImage`; an `r:link` on `asvg:svgBlip` MUST be preserved. | P0 | M1 | R |
| SR-IMG-015 | `a14:useLocalDpi` (extension URI `{28A0092B-C50C-407E-A947-70E740481C1C}`) MUST be written for blips of images PowerSharp inserts (FR-IMG-078), and as loaded otherwise. | P2 | M1 | R |
| SR-IMG-016 | The image referenced by `a14:imgProps/a14:imgLayer@r:embed` (extension URI `{BEBA8EAE-BF5A-486C-A8C5-ECC9F3942E4B}`, often HD Photo) MUST count as a usage and be remapped on clone; `PptxSaveOptions.DiscardImageEditingData` (or `ImageSettings.DiscardEditingData`) MUST drop `Blip.ImageLayer` and its image. | P1 | M1 | R |
| SR-IMG-017 | Relationships recorded inside preserved `a:blip/a:extLst` content MUST be kept and remapped like the blip's own. | P0 | M1 | R |
| SR-IMG-018 | New blips MUST write `useLocalDpi` before `svgBlip` in `a:extLst`, as PowerPoint does; loaded blips keep their order (chapter 10). | P2 | M1 | R |
| SR-IMG-019 | Image parts referenced only through `Blip.ImageLayer` MUST use the content type of their sniffed format (`image/vnd.ms-photo` for HD Photo). | P1 | M1 | R |

### 5.3 Image parts, content types and relationships

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-IMG-020 | New image parts MUST be named `/ppt/media/image{N}.{ext}` with N from the chapter 21 deterministic naming and `ext` from `GetFileExtension`; loaded parts MUST keep their names under `ImageDeduplication.PreserveParts`. | P0 | M1 | R |
| SR-IMG-021 | The writer MUST declare a `Default` content type per image extension with the MIME type from `GetContentType`; the reader MUST resolve the declared type through `Override` then `Default`. | P0 | M1 | R, C |
| SR-IMG-022 | When the declared content type disagrees with the sniffed format, the reader MUST use the sniffed format, keep the bytes, report `PS1414`, and the writer MUST keep the original declaration for unchanged loaded parts. | P1 | M1 | R |
| SR-IMG-023 | `PptxSaveOptions.ImageDeduplication = PreserveParts` (default) MUST write each loaded reference to its source part and deduplicate only images added or replaced in the session; `Full` MUST write one part per `BlobId` and report `PS1419` for each merge of loaded parts. | P0 | M1 | R |
| SR-IMG-024 | Images without usages MUST NOT be written. | P0 | M1 | R |
| SR-IMG-025 | Image relationships MUST be created from the part that contains the referencing element (slide, layout, master, notes, notes master, handout master, chart, chart user shapes, diagram data, diagram drawing). | P0 | M1 | R |
| SR-IMG-026 | An SVG reference MUST be written as two parts (fallback raster and SVG), each with its own relationship from the referencing part. | P0 | M1 | R |
| SR-IMG-027 | Linked references MUST be written as image relationships with `TargetMode="External"` and the stored target, sharing one relationship per distinct target within a part. | P0 | M1 | R |

### 5.4 Presentation-level image settings

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-IMG-030 | `p:presentation@autoCompressPictures` (xsd:boolean, default true) MUST map to `ImageSettings.AutoCompressPictures` and be written only when false or present on load. | P1 | M1 | R |
| SR-IMG-031 | The [MS-PPTX] presentation-properties extension element `p14:defaultImageDpi@val` MUST map to `ImageSettings.DefaultTargetPpi`. | P2 | M1 | R |
| SR-IMG-032 | The [MS-PPTX] extension element `p14:discardImageEditData@val` MUST map to `ImageSettings.DiscardEditingData`. | P2 | M1 | R |

### 5.5 Images outside picture frames

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-IMG-040 | `a:blipFill` in `p:spPr`, `a:spPr`, `p:bgPr`, `a:tcPr`, `a:grpSpPr` and `a:ln` fills MUST map their `a:blip` with the rules of section 5.2 (owner: chapter 10). | P0 | M1 | R |
| SR-IMG-041 | `a:buBlip/a:blip` (picture bullets, chapter 11) MUST map with the rules of section 5.2. | P0 | M1 | R |
| SR-IMG-042 | Images in chart parts (`c:spPr/a:blipFill`, user shapes), diagram data and drawing parts, media posters and OLE fallback pictures MUST map with the rules of section 5.2, relationships taken from their own parts (owners: chapters 15, 16, 18). | P0 | M1 | R |
| SR-IMG-043 | Images referenced only by preserved content (for example VML `v:imagedata` in legacy drawing parts) MUST be kept as usages through the recorded relationships (FR-IMG-047) and written with their payloads. | P0 | M1 | R |

## 6. Behaviour and algorithms

### 6.1 Natural size and DPI

DPI values below 1 or above 100,000 are treated as unspecified. When only one axis is specified, it applies to both. Unspecified DPI is 96.

| Format | Pixel size | DPI source | Natural size |
|---|---|---|---|
| 6.1.1 PNG | IHDR | pHYs (unit metre) | pixels ÷ DPI × 72 pt |
| 6.1.2 JPEG | SOF | JFIF density, else Exif resolution | same |
| 6.1.3 GIF | logical screen | none | pixels at 96 DPI |
| 6.1.4 BMP/DIB | header | pels per metre | pixels ÷ DPI |
| 6.1.5 TIFF | first page | XResolution/YResolution, ResolutionUnit (1 = none, 2 = inch, 3 = cm) | pixels ÷ DPI |
| 6.1.6 ICO/CUR, WebP, AVIF, HEIC, JPEG XL | chosen entry or header | Exif when present | pixels ÷ DPI |
| 6.1.7 EMF | `rclBounds` (device pixels) | `szlDevice` ÷ `szlMillimeters` (or `szlMicrometers` when the header has it) | `rclFrame` width (`right − left`) and height in 0.01 mm, converted to points; when the frame is empty, `rclBounds` at the device resolution |
| 6.1.8 WMF | — | placeable: `inch` field (logical units per inch) | placeable: bounding box ÷ `inch` × 72 pt; standard: the first SETWINDOWEXT extent at 1,440 units per inch for anisotropic/isotropic modes, the mode's physical unit for metric modes, 96 per inch for MM_TEXT (team-defined; no standard covers it) |
| 6.1.9 SVG | — | 96 px per inch | root `width`/`height` when absolute lengths; else the `viewBox` width/height in px; else 300 × 150 px |

Effective resolution for lint and compression: with crop fractions l, r, t, b, image pixel size w × h and displayed region size F_w × F_h inches (frame, or the chapter 10 fill rectangle when insets are set), PPI_x = (1 − l − r) × w ÷ F_w and PPI_y = (1 − t − b) × h ÷ F_h. The reported effective resolution is min(PPI_x, PPI_y). Tile mode uses the image DPI divided by the tile scale. Distortion is d = (F_w ÷ F_h) ÷ ((1 − l − r) × W_n ÷ ((1 − t − b) × H_n)) − 1 with W_n × H_n the natural size; PSL3826 fires when |d| > 2%.

### 6.2 References, parts and deduplication

**6.2.1 Loading.** For each blip the reader resolves relationships to parts and creates or reuses a `PresentationImage` per part. Image parts whose uncompressed sizes (from the ZIP central directory) are unique are not read. Parts sharing a size are hashed while loading; identical hashes become one `PresentationImage` that remembers every source part name. All other `Id` values are computed on first access by streaming the bytes through SHA-256.

**6.2.2 Saving.** Under `PreserveParts`, each usage loaded from a part is written to that part name, and the bytes are copied verbatim (01 §4.2). Usages created or retargeted in the session are written to one part per `BlobId`, reusing a loaded part with the same `BlobId` when one exists, else creating a new name. Under `Full`, every `BlobId` gets exactly one part: the first source part name in document order, or a new name.

**6.2.3 Replace.** `ReplaceEverywhere` retargets usages in document order within one change. `PictureFrame.ReplaceImage` retargets one usage. Neither deletes the old image; it disappears from the saved file when unused (SR-IMG-024).

**6.2.4 Linked images.** Resolution sends a chapter 05 resource request (kind `Image`, the stored URI, base URI = presentation source location when known). Results are cached per render session by URI. A denied or failed request is not retried within the session.

**6.2.5 SVG fallback generation.** Fallback size = round(intrinsic size in px × `FallbackScale`), each side clamped to [1, 4096] with the aspect ratio kept. The service renders the SVG on a transparent background with the managed rasterizer and encodes PNG (`Auto` colour mode). The fallback is regenerated whenever the SVG bytes change.

**6.2.6 Cameo.** PowerPoint marks camera-feed pictures with an extension in `p:nvPr/p:extLst`. E14 records its URI and element from files the team creates in PowerPoint (ADR-0006 §3); until then `IsCameo` is false and the extension is preserved as unknown content (open question 6).

**6.2.7 Compatibility transcoding.** WebP, AVIF, JPEG XL and HEIC inputs to `Add` are decoded through the service and re-encoded: PNG (`Auto`) when the source has alpha or lossless coding, else JPEG at quality 92 with the source ICC profile embedded. HDR sources are tone-mapped first (FR-IMG-220). The original bytes are discarded; chapter 40 may keep them as provenance.

### 6.3 Effective picture resolution

| Property group | Chain |
|---|---|
| Transform (`a:xfrm`) | slide picture → layout placeholder → master placeholder → none (zero size, `PS1415`) |
| Geometry | slide picture → layout placeholder → master placeholder → `rect` |
| Outline, effects, 3D | chapter 10 chains including placeholders and `p:style` |
| Image reference, crop, fill mode, locks, non-visual picture properties | slide picture only |

### 6.4 Algorithms: crop math and codecs

**6.4.1 Crop to fill.** Let A_f = F_w ÷ F_h (frame or fill rectangle) and A_i = W_n ÷ H_n (natural size). If A_i > A_f: v = A_f ÷ A_i, l = clamp(f_x − v ÷ 2, 0, 1 − v), r = 1 − v − l, t = b = 0. Otherwise v = A_i ÷ A_f, t = clamp(f_y − v ÷ 2, 0, 1 − v), b = 1 − v − t, l = r = 0. Results are rounded to the nearest 1/100,000.

**6.4.2 Crop to fit.** If A_i > A_f: k = A_i ÷ A_f, t = b = (1 − k) ÷ 2, l = r = 0. Otherwise k = A_f ÷ A_i, l = r = (1 − k) ÷ 2, t = b = 0.

**6.4.3 PNG gamma.** When gAMA applies (FR-IMG-219), g = value ÷ 100,000, linear = s^(1/g) for each normalized sample s, output = sRGB transfer(linear). cHRM without iCCP, sRGB or cICP is ignored (P2: build a matrix profile from it).

**6.4.4 Saliency focal point (Enhancement).** On a grayscale thumbnail with a 128-pixel long edge: Sobel gradient magnitude, Gaussian blur (σ = 4 px), multiplied by a centre-bias Gaussian (σ = 0.3 × the long edge); the focal point is the energy-weighted centroid of the pixels in the top 10% of energy. Deterministic for identical input.

**6.4.5 APNG composition.** For each frame: `dispose_op` 0 keeps the canvas, 1 clears the frame region to transparent, 2 restores the region to its previous content; `blend_op` 0 replaces the region, 1 composites with source-over. A `dispose_op` of 2 on the first frame behaves as 1.

**6.4.6 YCbCr to RGB.** With Cb' = Cb − 128 and Cr' = Cr − 128 and arithmetic right shifts: R = clamp(Y + ((91,881 Cr' + 32,768) >> 16)), G = clamp(Y + ((−22,554 Cb' − 46,802 Cr' + 32,768) >> 16)), B = clamp(Y + ((116,130 Cb' + 32,768) >> 16)), clamp to [0, 255]. The encoder uses Y = (19,595 R + 38,470 G + 7,471 B + 32,768) >> 16, Cb = ((−11,059 R − 21,709 G + 32,768 B + 32,768) >> 16) + 128, Cr = ((32,768 R − 27,439 G − 5,329 B + 32,768) >> 16) + 128.

**6.4.7 Naive CMYK.** With Adobe APP14 the stored values are inverted: R = round(C_s × K_s ÷ 255), G = round(M_s × K_s ÷ 255), B = round(Y_s × K_s ÷ 255). Without APP14: R = round((255 − C)(255 − K) ÷ 255), and likewise G and B. YCCK: apply 6.4.6 to (Y, Cb, Cr) giving (R', G', B'), set C_s = 255 − R', M_s = 255 − G', Y_s = 255 − B', K_s = K, then use the Adobe formula.

**6.4.8 Progressive JPEG scan script (Enhancement).** For three-component images: DC all components with Al = 1; Y AC 1–5 Al = 2; Cr AC 1–63 Al = 1; Cb AC 1–63 Al = 1; Y AC 6–63 Al = 2; Y AC 1–63 Ah = 2 Al = 1; DC refinement Ah = 1 Al = 0; Cr AC 1–63 Ah = 1 Al = 0; Cb AC 1–63 Ah = 1 Al = 0; Y AC 1–63 Ah = 1 Al = 0. Grayscale uses the Y scans only.

**6.4.9 Orientation policy.** Decoding for rendering does not apply Exif or TIFF orientation by default (`RenderOptions.ApplyImageOrientation = false`), because PowerPoint draws the stored pixel grid of pictures already in a file. `AddPicture` with an oriented JPEG applies `AddPictureOptions.Orientation`: `BakeIntoFrame` (default: frame rotation and flips that reproduce the orientation, lossless), `ReencodePixels` (lossless right-angle transform of the decoded pixels, re-encoded), or `Ignore`. Open question 3 tracks verification against PowerPoint.

**6.4.10 LZW variants.** GIF: LSB-first codes; width grows when the next code equals 2^width; at most 12 bits; deferred clear. TIFF 6.0: MSB-first; Clear = 256, EOI = 257; width grows when the next code equals 2^width − 1 ("early change"); at most 12 bits. Old-style TIFF LZW (P2) is detected when the strip starts with bytes 0x00 0x01 and decoded LSB-first without early change.

**6.4.11 CCITT.** Decoding keeps the reference line as a list of changing elements and decodes modes per T.4 §4.2 and T.6 §2.2: pass (0001), horizontal (001 + two run lengths of alternating colour), vertical V0 (1), VR1 (011), VR2 (000011), VR3 (0000011), VL1 (010), VL2 (000010), VL3 (0000010); run lengths use terminating codes 0–63 and make-up codes 64–2560 including the extended make-up codes 1792–2560; EOL is 000000000001. Group 3 2D rows are tagged by the bit after EOL; compression 2 rows are byte-aligned with no EOL; Group 4 uses an imaginary white reference line before row 0 and ends at EOFB. Uncompressed-mode extensions report `PS1404`. Encoding Group 4 chooses pass mode when b2 < a1, vertical mode when |a1 − b1| ≤ 3, else horizontal mode; Group 3 1D writes MH codes with an EOL before each row.

**6.4.12 PackBits.** Decoding: header n in 0–127 copies n + 1 literal bytes, n in −127 to −1 repeats the next byte 1 − n times, −128 is skipped. Encoding: runs of three or more equal bytes become repeat runs of at most 128, other bytes literal runs of at most 128, rows encoded independently.

### 6.5 Picture compression

**6.5.1 Required size.** For target T PPI and each usage u with displayed region F_w,u × F_h,u inches and crop fractions, required width R_w = max over u of ⌈T × F_w,u ÷ (1 − l_u − r_u)⌉ and required height R_h likewise. Scale s = max(R_w ÷ w, R_h ÷ h). The image is downsampled only when s × `ThresholdFactor` < 1, to ⌈s × w⌉ × ⌈s × h⌉ with Lanczos3 in premultiplied, gamma-encoded RGBA.

**6.5.2 Cropped areas.** When `DeleteCroppedAreas` is set, each frame with a positive crop gets its own cropped image first (frames sharing an image and crop share the result); the remaining crop fractions are recomputed so the visible region is unchanged; then 6.5.1 runs on the new images.

**6.5.3 Re-encoding.** Unchanged images keep their bytes. Changed images follow FR-IMG-135; `cstate` becomes `hqprint` for 330 PPI, `print` for 220, `screen` for 150 and `email` for 96 and 72 (custom: the nearest of these).

**6.5.4 Content classifier (Enhancement).** On a thumbnail with a 256-pixel long edge, quantized to 5 bits per channel: the image is a graphic when it has at most 4,096 distinct colours and the 16 most frequent colours cover at least 50% of the pixels; otherwise it is a photograph.

### 6.6 Sniffing signatures

| Format | Signature | Size fields |
|---|---|---|
| PNG | `89 50 4E 47 0D 0A 1A 0A` | IHDR width/height (big-endian), pHYs, acTL (frames), cICP/mDCV (HDR) |
| JPEG | `FF D8 FF` | first SOFn; APP0/APP1 density, APP1 orientation, APP2 ICC presence; SOF2 = progressive |
| GIF | `GIF87a` or `GIF89a` | logical screen (little-endian); frames counted by skipping sub-blocks |
| BMP | `BM` + header size 12, 16, 40, 52, 56, 64, 108 or 124 at offset 14 | header width/height, bit count, compression |
| TIFF | `II 2A 00`, `MM 00 2A` (classic), `II 2B 00`, `MM 00 2B` (BigTIFF) | first IFD tags 256, 257, 258, 277, 282, 283, 296; pages counted along the IFD chain |
| ICO/CUR | `00 00 01 00` / `00 00 02 00` with count ≥ 1 and plausible entries | largest entry |
| EMF | record type 1 (little-endian u32) and `20 45 4D 46` (" EMF") at offset 40 | `rclBounds`, `rclFrame`, device size |
| WMF | `D7 CD C6 9A` (placeable); or type 1 or 2, header size 9, version 0x0100 or 0x0300 | placeable bounding box and `inch` |
| SVG | optional BOM, XML declaration, comments, PIs, DOCTYPE, then root element `svg` | `width`, `height`, `viewBox` |
| SVGZ | `1F 8B` and SVG after inflating at most 64 KiB | as SVG |
| WebP | `RIFF` ???? `WEBP` | VP8/VP8L/VP8X headers |
| AVIF, HEIC | ISO BMFF `ftyp` with brand `avif`/`avis` or `heic`/`heix`/`mif1` | `ispe` property when found within 64 KiB |
| JPEG XL | `FF 0A` (codestream) or `00 00 00 0C 4A 58 4C 20 0D 0A 87 0A` (container) | size header |
| JPEG XR | `49 49 BC` | IFD tags |
| PICT | version 2 opcode `00 11 02 FF` at offset 10 (after the 2-byte size and 8-byte frame), or at offset 522 when a 512-byte application header precedes it; offset 512 is also accepted for files that drop the size word. Only offset 10 fits the 64-byte read of FR-IMG-170, so the longer offsets need the stream to have at least 526 bytes available (corrected by T14.07.01; the earlier text said offset 512 only) | picture frame |

### 6.7 EMF playback

**6.7.1 Frame mapping.** Device resolution d = `szlDevice` ÷ `szlMillimeters` pixels per mm (from `szlMicrometers` when present). The frame in device pixels is `rclFrame` × d ÷ 100. Playback output in points is (device − frame origin) × (natural size in points ÷ frame size in device pixels). Content is not clipped to the frame; scene construction clips to the picture geometry.

**6.7.2 Mapping modes.** Page space maps to device space as x_d = (x_p − WO_x) × VE_x ÷ WE_x + VO_x (likewise y). Fixed modes set the extents from the device resolution: MM_TEXT (1 unit = 1 device pixel, y down), MM_LOMETRIC (0.1 mm), MM_HIMETRIC (0.01 mm), MM_LOENGLISH (0.01 in), MM_HIENGLISH (0.001 in), MM_TWIPS (1/1440 in), all metric modes with y up. MM_ISOTROPIC reduces the larger of |VE_x ÷ WE_x| and |VE_y ÷ WE_y| to the smaller, keeping signs and the viewport origin. MM_ANISOTROPIC uses the extents as given. World space maps to page space by the world transform.

**6.7.3 Pens.** Cosmetic pens and pens of width 0 become hairlines (stroke width 0). Geometric pens are stroked in page space and the outline transformed to device space, so non-uniform scaling produces the correct elliptical pen. PS_INSIDEFRAME insets closed figures (Rectangle, RoundRect, Ellipse, Chord, Pie) by half the pen width where the file is drawn as GDI does, and not otherwise. PowerPoint draws a metafile in one of two ways (measured, PowerPoint 16.0 build 20625, slide export of EMF and WMF probes that differ in one record). It draws the whole file as GDI does when the file has text, a gradient fill, AlphaBlend, TransparentBlt, a bitmap whose raster operation uses the source and is not SRCCOPY, a binary raster operation other than R2_COPYPEN, or InvertRgn; PatBlt operations, clips, FillRgn, FrameRgn, paths and world transforms do not cause it. All other files follow the rules of GDI+. A pen of EMR_CREATEPEN then joins lines with miters; where GDI draws, only a Rectangle has mitred corners and the other joins are round. A pen of EMR_EXTCREATEPEN keeps its join in both. Cosmetic dash patterns are 18-6 (dash), 3-3 (dot), 9-6-3-6 (dash-dot) and 9-3-3-3-3-3 (dash-dot-dot) pixels where the file is drawn as GDI does, and 3-1, 1-1, 3-1-1-1 and 3-1-1-1-1-1 pixels otherwise. PowerPoint counts them in pixels of the output, at picture scales of 1, 2 and 4 and exports of 720, 1440 and 2880 pixels alike, so they do not grow with the picture; the display list uses the cell of RR-IMG-005; geometric patterns are 3-1, 1-1, 3-1-1-1 and 3-1-1-1-1-1 times the width, with the caps inside of these lengths; PS_ALTERNATE is 1-1 device pixel; PS_USERSTYLE uses its entries in logical units. Each dash gets the pen's end cap. These lengths follow observed GDI output and are verified by TR-IMG-010.

**6.7.4 Paths.** While a path bracket is open, drawing records append figures in device space instead of drawing. EndPath closes the bracket. FillPath fills with the current brush and fill mode; StrokePath strokes with the current pen; StrokeAndFillPath fills then strokes; FlattenPath converts curves to lines at 0.25 device-pixel tolerance; WidenPath replaces the path with its stroke outline, with the pen that was selected at BeginPath (measured with GDI); SelectClipPath combines the path with the clip; AbortPath discards it. Records that are invalid inside a bracket are ignored.

**6.7.5 Clipping.** The clip is a region in device space, initially unbounded. The region data of EMR_EXTSELECTCLIPRGN is in device units, although [MS-EMF] calls it logical; that of the region drawing records is logical (measured with GDI). RGN_AND intersects; RGN_COPY replaces (an empty region resets to unbounded); RGN_DIFF subtracts (intersection with the complement, expressed as an even-odd path of a bounding rectangle plus the subtracted region); RGN_OR, RGN_XOR and EMF+ Union and Complement use a soft-mask layer whose content draws the combined region, which is exact for any input. `PathGeometry` boolean union (S03.13, M4) MAY later replace the mask for RGN_OR and Union. Rectangle-only regions use exact rectangle arithmetic. Each clip change closes the current clip scope and opens one for the new region. The meta region intersects every clip. RestoreDC restores the clip.

**6.7.6 Text.** The font comes from LOGFONT through the chapter 12 font provider with substitution. Height h < 0 is the em height; h > 0 is the cell height, em = h × unitsPerEm ÷ (winAscent + winDescent); h = 0 means 12 pt. Width w ≠ 0 scales glyphs horizontally by w ÷ (xAvgCharWidth scaled to the em). Weight ≥ 600 selects bold (synthetic when no bold face exists); italic selects italic or synthetic oblique. Escapement rotates the baseline counterclockwise by escapement ÷ 10 degrees about the reference point. ANSI records decode through the code page of the font's charset (0: 1252, 128: 932, 129: 949, 134: 936, 136: 950, 161: 1253, 162: 1254, 177: 1255, 178: 1256, 186: 1257, 204: 1251, 222: 874, 238: 1250, 255: 437); SYMBOL_CHARSET (2) and symbol-encoded fonts map code points below 0x100 to U+F000 + code. With ETO_GLYPH_INDEX the string holds glyph IDs. Otherwise text is shaped by chapter 12; with a dx array, each cluster starts at the sum of the dx values of the characters before it (ETO_PDY gives dx, dy pairs). Alignment: TA_LEFT, TA_CENTER, TA_RIGHT against the advance sum; TA_TOP, TA_BASELINE, TA_BOTTOM against the font ascent and descent; TA_UPDATECP uses and advances the current position. ETO_OPAQUE fills the record rectangle with the background colour first; OPAQUE background mode fills the text cell box; ETO_CLIPPED clips to the rectangle; ETO_RTLREADING sets right-to-left base direction. Underline and strikeout are paths from the font's `post` and `OS/2` metrics.

**6.7.7 Bitmaps and raster operations.** DIBs decode through the BMP decoder (headerless) into image resources keyed by content hash. Destination rectangles map through the current transform; negative extents flip. Stretch modes COLORONCOLOR, DELETESCANS, BLACKONWHITE and WHITEONBLACK select nearest-neighbour sampling, HALFTONE bilinear.

| ROP3 | Code | Display-list mapping |
|---|---|---|
| SRCCOPY | 0x00CC0020 | DrawImage |
| NOTSRCCOPY | 0x00330008 | DrawImage of the inverted image |
| SRCAND | 0x008800C6 | DrawImage in a Multiply layer |
| SRCPAINT | 0x00EE0086 | DrawImage in a Lighten layer |
| SRCINVERT | 0x00660046 | DrawImage in a Difference layer |
| PATCOPY | 0x00F00021 | Fill the destination with the brush |
| PATINVERT | 0x005A0049 | Fill with the brush in a Difference layer |
| MERGECOPY | 0x00C000CA | DrawImage multiplied by the brush colour |
| DSTINVERT | 0x00550009 | Fill white in a Difference layer |
| BLACKNESS, WHITENESS | 0x00000042, 0x00FF0062 | Fill black or white |
| 0x00AA0029 (destination unchanged) | — | Nothing |
| Others | — | SRCCOPY with `PS1409` |

A DIB of one bit whose palette is exactly black and white takes the text colour for 0 bits and the background colour for 1 bits in META_DIBBITBLT, META_DIBSTRETCHBLT and a META_DIBCREATEPATTERNBRUSH of style BS_PATTERN, but not in META_STRETCHDIB (measured with GDI). MaskBlt uses the mask as alpha for the foreground operation. PlgBlt maps the unit square to the parallelogram given by its three points. TransparentBlt turns pixels equal to the key colour transparent.

### 6.8 EMF+ playback

**6.8.1 Units.** Page units convert to device pixels with the header's DpiX and DpiY: Pixel 1, Point Dpi ÷ 72, Inch Dpi, Document Dpi ÷ 300, Millimetre Dpi ÷ 25.4, Display as Pixel for video reference devices and Dpi ÷ 100 otherwise, World as the page unit. EMF+ device space is the EMF reference device space, so 6.7.1 maps it to points.

**6.8.2 Brushes to paints.** Solid → `SolidPaint`. Hatch → `PatternPaint` with an 8×8 tile of the cells of RR-IMG-005; the 53 tile bitmaps are authored by the team from the [MS-EMFPLUS] HatchStyle descriptions. Texture → `ImagePaint` (Tile, TileFlipX, TileFlipY, TileFlipXY; Clamp as no tiling) with the brush transform. Linear gradient → `LinearGradientPaint` from the left to the right edge of the rectangle, then the transform ([MS-EMFPLUS] describes a diagonal between corners; GDI+ draws and writes the horizontal line); blend factors become stops lerp(start, end, factor) at their positions, preset colours become stops; Tile → repeat, TileFlipXY → reflect, Clamp → pad; gamma correction selects `LinearSrgb` interpolation. Path gradient with one surround colour → `ShapeGradientPaint` on the boundary with the focus at the centre point scaled by the focus scales; with several surround colours → an image computed by barycentric interpolation on the boundary polygon's fan triangulation (measured in GDI+: the focus scales are ignored, and blend factors and preset positions apply to the share of the surround colour as with one surround colour). Without a blob store, and for pens, the mean surround colour is used and `PS1409` is reported.

**6.8.3 Cardinal splines.** With tension τ (default 0.5), segment P_i → P_i+1 becomes a cubic with controls P_i + (τ ÷ 3)(P_i+1 − P_i−1) and P_i+1 − (τ ÷ 3)(P_i+2 − P_i); open curves duplicate the end points, closed curves wrap. τ = 0.5 gives a Catmull–Rom spline.

### 6.9 SVG interpretation

**6.9.1 Structure.** The root `svg` establishes the image viewport (size from 6.1.9). Nested `svg` establishes a viewport at x, y, width, height with its own `viewBox` and clips to it unless `overflow` is `visible` or `auto`. `symbol` renders only through `use`. `defs` content is not rendered. `display: none` removes a subtree from rendering while its paint servers, clip paths and masks stay referenceable. `visibility: hidden` hides an element while children with `visibility: visible` still render.

**6.9.2 CSS subset.** Supported selectors: type, universal, class, ID, attribute presence and `=`, `~=`, `|=`, `^=`, `$=`, `*=`, descendant and child combinators, grouping; adjacent and general sibling combinators and `:first-child` as P2. Rules with other pseudo-classes or pseudo-elements are skipped. `@media` rules apply when the media list is empty or contains `all` or `screen`; `@import` and `@font-face` are ignored. Specificity follows CSS 2.1 §6.4.3. Cascade from lowest to highest: user-agent defaults; presentation attributes (specificity zero, before all author rules); author rules by specificity then order; the `style` attribute; author `!important` rules; `!important` in `style`. Inherited properties follow the SVG 1.1 property index; `inherit` takes the parent's computed value; `initial` (P2) takes the default.

**6.9.3 Units.** 1 px = 1 user unit; 1 in = 96 px; 1 cm = 96 ÷ 2.54 px; 1 mm = 96 ÷ 25.4 px; 1 pt = 4 ÷ 3 px; 1 pc = 16 px; 1 em = the element's font size; 1 ex = 0.5 em; percentages refer to the viewport width for x-like values, height for y-like values, and √((w² + h²) ÷ 2) otherwise.

**6.9.4 Viewport transform.** For viewBox (v_x, v_y, v_w, v_h) and viewport (e_x, e_y, e_w, e_h): s_x = e_w ÷ v_w, s_y = e_h ÷ v_h; unless the alignment is `none`, s_x = s_y = min (`meet`) or max (`slice`) of the two; t_x = e_x − v_x × s_x + k_x (e_w − v_w × s_x) with k_x = 0, 0.5, 1 for xMin, xMid, xMax (likewise y). A zero or negative viewBox width or height disables rendering of the element.

**6.9.5 Arcs.** Endpoint parameters convert to centre parameters per §F.6.5; radii are scaled up by √Λ when Λ = x1'² ÷ r_x² + y1'² ÷ r_y² > 1 (§F.6.6); zero radii make a straight line; identical end points omit the arc.

**6.9.6 Painting.** `stroke-dasharray` with an odd count repeats to even; negative values invalidate the property; all zeros mean solid. Fill paints before stroke, then markers, unless `paint-order` says otherwise. `opacity` below 1 on an element with both fill and stroke, or on a group, creates a layer; on an element with only one painted part it multiplies that paint's alpha. `vector-effect: non-scaling-stroke` strokes the path after transforming it to the nearest viewport space, with an identity transform.

**6.9.7 Gradients and patterns.** `href` chains are followed until a cycle or `MaxSvgDepth`; each attribute takes the first value along the chain; stops come from the first element in the chain that has any. `objectBoundingBox` units apply the transform [bbox.w, 0, 0, bbox.h, bbox.x, bbox.y] before `gradientTransform`; a zero-width or zero-height box makes that paint `none`. A focal point outside the end circle moves to the circle along the line from the centre, scaled by 0.999. Patterns render their content into a tile sub-list sized by width and height in pattern space and clipped to the tile.

**6.9.8 Clipping and masking.** A clip path is the union of its children's geometry (each with its own `clip-rule`), intersected with the clip path's own `clip-path`. One geometric child becomes `PushClip`; several become one `PushClip` path when they are axis-aligned rectangles or have pairwise disjoint bounds, and otherwise a soft mask (or a `PathGeometry` union once S03.13 provides it); text becomes `PushClipGlyphs`; mixtures of text and geometry become a soft mask. A mask renders its content into a soft mask; luminance = 0.2125 R + 0.7154 G + 0.0721 B computed in the space given by `color-interpolation` (default sRGB), multiplied by alpha; `mask-type: alpha` uses alpha alone.

**6.9.9 Text.** Whitespace with `xml:space="default"` removes newlines, turns tabs into spaces, collapses runs of spaces and trims leading and trailing spaces of the text element; `preserve` turns newlines and tabs into spaces and keeps the rest. Per-character x, y, dx, dy and rotate values apply in order of addressable characters. `text-anchor` shifts each text chunk (started by an absolute x or y) by 0, half or all of its advance. Generic families map through chapter 12 (`serif`, `sans-serif`, `monospace`, `cursive`, `fantasy`). Decorations are paths from the font metrics.

**6.9.10 Filters.** The filter region defaults to −10%, −10%, 120%, 120% of the bounding box (`filterUnits = objectBoundingBox`); primitives default to `userSpaceOnUse` subregions. Recognized chains map to display-list effects: `feGaussianBlur` of `SourceGraphic` → `Blur`; `feDropShadow`, and `SourceAlpha` → blur → offset → flood + composite `in` → merge with `SourceGraphic`, → `OuterShadow`. Other supported graphs are evaluated in a raster island through the injected `IDisplayListRasterizer` at `FilterResolution` pixels per user unit (capped by `MaxPixels`), in premultiplied float RGBA, in linearRGB unless `color-interpolation-filters` is `sRGB`; `feGaussianBlur` with σ ≥ 2 uses the three box blurs of the Filter Effects specification. Without a rasterizer the element renders unfiltered with `PS1410`.

**6.9.11 Security.** No scripts run. No network or file access happens except through the resolver, and only for `image` and external `use` references (P2). `data:` URIs are limited to `MaxPixels` after decoding. Entity expansion, element count, nesting depth, `use` expansions and nested images are bounded by `ImageLimits`; exceeding a limit stops interpretation with `PS1416` and keeps what was produced.

**6.9.12 SVG 2 input features.** `href` without namespace, `transform-origin`, `paint-order`, `vector-effect: non-scaling-stroke`, `fr`, `orient="auto-start-reverse"`, `mask-type`, `mix-blend-mode`, `isolation`, 4- and 8-digit hex colours. Other SVG 2 features are ignored with `PS1410`.

### 6.10 SVG to shapes

| SVG content | DrawingML result |
|---|---|
| `g` with transform | group shape with child offset and extents chosen so children keep their positions |
| Path, basic shape | shape with `a:custGeom`; coordinates scaled from user units to EMU through the target bounds; arcs as cubic segments. PowerPoint fills custom geometry by the even-odd rule, so a nonzero fill that covers more takes the outline of the filled area, and the stroke is then a second shape |
| Solid fill and stroke with opacity | `a:solidFill` with `a:alpha` |
| Opacity of a group | the opacity of each of its shapes when they do not cover each other; otherwise a picture of the group (FR-IMG-571). A stroke on its own fill counts as covering when it is wider than 2 px; a thinner one stays a shape, whose stroke is then a little darker on its inner half |
| Linear gradient, pad | `a:gradFill` with `a:lin` angle from the gradient vector; stops mapped |
| Radial gradient, pad, focal point at the centre | `a:gradFill` with `a:path path="circle"` and `a:fillToRect` |
| Stroke properties | `a:ln` width, `a:custDash`, cap, join, miter limit |
| Text | one text box for each line: glyph runs that follow each other on a baseline (gap from -0.25 to 0.6 font sizes) are runs of one paragraph (font, size, colour, bold, italic, underline, strikethrough); the box is placed by its baseline (chapter 12 section 6.11.2), aligned by `text-anchor` and turned with the text; letter and word spacing becomes `spc`, a raised or lowered run `baseline` at 1.5 times its size, because PowerPoint draws it at 2/3. Outlined paths when `TextAsShapes` is set, and for text that is stroked, skewed, mirrored, stretched by more than 3 %, filled with a gradient, right to left, or placed letter by letter as along a path |
| Image | picture shape. Open: the interpreter does not draw `image` elements yet, because a `VectorImage` carries no pixels (FR-IMG-518) |
| Mask, filter, pattern paint, reflect/repeat spread, non-rectangular clip, blend mode | picture shape with a rasterized rendering of the element (FR-IMG-571) |

### 6.11 Image processing

**6.11.1 Conversions.** Gray = (77 R + 150 G + 29 B + 128) >> 8. Premultiply c' = div255(c × a) with div255(x) = (x + 128 + ((x + 128) >> 8)) >> 8. Unpremultiply c = 0 when a = 0, else min(255, (c' × 255 + a ÷ 2) ÷ a). 16 to 8 bits: (v × 255 + 32,767) ÷ 65,535. 8 to 16 bits: v × 257. Gray to RGB replicates. Indexed formats look up the palette.

**6.11.2 Resampling.** For output index i and scale s = n_out ÷ n_in: centre c = (i + 0.5) ÷ s − 0.5, support R = r × max(1, 1 ÷ s) (r: Box 0.5, Triangle 1, cubic 2, Lanczos3 3), contributors j from ⌈c − R⌉ to ⌊c + R⌋ clamped to [0, n_in − 1], weight k((j − c) × min(1, s)) normalized to sum 1. Kernels: Box 1 for |x| < 0.5; Triangle 1 − |x|; Mitchell–Netravali cubic with (B, C) = (1/3, 1/3), Catmull–Rom (0, 0.5); Lanczos3 sinc(x) sinc(x ÷ 3) for |x| < 3. Weights are quantized to 14-bit fixed point with the rounding residue added to the largest weight so they sum to 16,384. The horizontal pass runs first into 16-bit intermediates (value × 128); the vertical pass rounds to 8 bits. Data is premultiplied throughout.

**6.11.3 Quantization and dithering.** Wu's method builds cumulative moments over a 33×33×33 RGB histogram (5 bits per channel), splits boxes by maximum variance reduction until `MaxColors` boxes exist, and uses box means as palette entries ordered by box creation. The box to split next is the one whose best cut reduces the variance the most (ties to the older box; between cuts red, green, blue, then the lower cut). An image with at most `MaxColors` distinct colours keeps them exactly, ascending by R, G, B, A, because the histogram cannot separate colours that differ only in their low 3 bits. With alpha binarized, the transparent pixels share one entry (0, 0, 0, 0), the last, which counts in `MaxColors`; with alpha kept, fully transparent pixels share that entry and each other entry has the mean alpha of its box, and mapping breaks equal RGB distances by alpha. Pixels map to the nearest palette entry (squared RGB distance, ties to the lower index). Floyd–Steinberg and Bayer follow FR-IMG-592 and FR-IMG-593. Floyd–Steinberg holds values and errors with 4 fraction bits, rounds the 7, 3 and 5 shares (halves up) and gives the rest to the 1/16 share; transparent pixels neither take nor give error. The Bayer matrix is M(2n) = [[4M, 4M+2], [4M+3, 4M+1]] and the palette step is 255 ÷ (L − 1), L being the number of opaque entries when all are grays, else its integer cube root, at least 2. `Threshold` composites over white, returns `Indexed1` with a set bit for white, and is white from the fixed threshold on, or above Otsu's threshold. Otsu's threshold maximizes between-class variance over the 256-bin luminance histogram, ties to the lower threshold.

**6.11.4 Difference hash (Enhancement).** Resize to 9×8 gray with the Box filter; bit (y × 8 + x) = gray(x + 1, y) > gray(x, y).

### 6.12 ICC transforms

1. Validate: header size equals data length or is smaller (trailing bytes ignored), signature `acsp`, tag offsets and sizes within the profile (overlapping tags allowed).
2. RGB matrix/TRC: linearize each channel through its TRC; XYZ_D50 = M × rgb with M's columns `rXYZ`, `gXYZ`, `bXYZ`; convert to linear sRGB with the inverse of the sRGB matrix adapted to D50 by Bradford; encode with the sRGB transfer function; clip to [0, 1].
3. Gray TRC: Y = kTRC(g); output gray = sRGB transfer(Y). With a PCSLAB connection space kTRC(g) is L* ÷ 100 and Y follows from the CIE lightness function. The D50 white is that of ICC.1:2022 §7.2.16; the sRGB matrix is that of CSS Color 4.
4. The per-pixel path uses 256-entry (8-bit input) or 4,096-entry (16-bit input, interpolated) float linearization tables, a float32 3×3 multiply in a fixed operation order without fused multiply-add, and a 4,096-entry output table, so results are identical on every RID.
5. LUT profiles (P2): evaluate A2B for the profile's rendering intent (perceptual default) with tetrahedral interpolation in float, then PCS → sRGB as in step 2.

### 6.13 Image materialization

**6.13.1 Steps.** (1) Cache lookup. (2) Decode with frame 0, `TargetSize` = target size ÷ visible fraction (for JPEG DCT scaling; none for an image with effects, which work at its native resolution, FR-FMT-168), colour conversion to sRGB, HDR tone mapping and the render orientation policy. (3) Crop to the crop rectangle in source pixels, rounding outward; negative crop regions become transparent padding. (4) Apply effect kernels in order on straight RGBA. (5) Resample with Lanczos3 to the size bucket. (6) Premultiply and return.

**6.13.2 Cache.** Keys are (BlobId, crop in 1/100,000, effect-chain hash, bucket width, bucket height). Entries are evicted least recently used when the session image budget (chapter 05) would be exceeded. In-flight decodes are shared through a per-key task.

**6.13.3 Effect kernels.** Chapter 10 section 6.14 is normative, and where PowerPoint draws otherwise its "PowerPoint" column applies by default (measured, TR-IMG-019). The table below is the plain formula of the kernels, in values of [0, 1] with L = 0.299 R + 0.587 G + 0.114 B. Kernel details of the PowerPoint behaviour: the colour effects work on 8-bit integers, and read a translucent pixel as it comes back from 8-bit premultiplication.

| Effect | Kernel |
|---|---|
| alphaBiLevel(θ) | a' = a ≥ θ ? 1 : 0 |
| alphaCeiling | a' = a > 0 ? 1 : 0 |
| alphaFloor | a' = a < 1 ? 0 : 1 |
| alphaInv | a' = 1 − a |
| alphaMod(container) | a' = a × alpha of the container's result (P2) |
| alphaModFix(amt) | a' = a × amt |
| alphaRepl(v) | a' = v |
| biLevel(θ) | RGB = L ≥ θ ? white : black |
| blur(rad, grow) | Gaussian with σ = rad ÷ 2 on premultiplied data; `grow` extends the image by rad on each side |
| clrChange(from, to, useA) | pixels within tolerance τ (default 0) of `from` (and with equal alpha when `useA`) become `to` including its alpha |
| clrRepl(c) | RGB = c, a' = a × c.alpha |
| duotone(c1, c2) | RGB = lerp(c1, c2, L) |
| fillOverlay(fill, blend) | `fill` blended over the pixel with `blend`, inside its alpha |
| grayscl | RGB = (L, L, L) |
| hsl(hue, sat, lum) | in HSL: h' = h + hue, s' = clamp(s + sat), l' = clamp(l + lum) |
| lum(bright, contrast) | v' = clamp((v − 0.5) × k + 0.5 + bright), k = 1 ÷ (1 − contrast) for contrast ≥ 0, else 1 + contrast |
| tint(hue, amt) | lerp(pixel, pixel recoloured to hue `hue` with its own saturation and lightness, amt) |

## 7. Rendering rules

These rules govern what the imaging components hand to scene construction and backends. How a picture frame composes crop, geometry clip, outline and effects is in [24](24-scene-construction.md).

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-IMG-001 | A vector image MUST be delivered as a `VectorImage` sub-list in points with its natural size and bounds; scene construction MUST draw it with `DrawList` scaled to the destination, never by rasterizing it first. | P0 | M2 | U |
| RR-IMG-002 | Interpreting the same bytes with the same options and fonts MUST produce structurally identical sub-lists (identical debug serialization, 03 §9). | P0 | M2 | U |
| RR-IMG-003 | Metafile hairlines (cosmetic pens, width 0) MUST be emitted as strokes of width 0 (one device pixel at any output resolution). An EMF+ pen that is one reference pixel wide or wider keeps its real width; only thinner ones are hairlines (measured in PowerPoint). | P0 | M2 | V |
| RR-IMG-004 | Metafile text MUST be emitted as glyph runs with font references and cluster maps, so fixed-layout exporters keep it searchable. | P0 | M2 | U |
| RR-IMG-005 | Hatched and pattern brushes MUST be emitted as `PatternPaint` tiles whose cells are 0.75 pt wide on the page whatever the size of the picture, as those of pattern fills (RR-FMT-010); `MetafileOptions.PixelSize` gives the cell in points of the image. PowerPoint uses one pixel of the output per cell (measured: a period of 8 pixels at picture scales of 1, 2 and 4 and exports of 720, 1440 and 2880 pixels), which a display list without a resolution cannot do; both agree at 96 DPI (measured there: SSIM 0.995 for the hatches, 0.999 for dithered pattern brushes). Where the file is not drawn as GDI does (section 6.7.3), the six HS_* styles use the first six tiles of EMF+, whose lines are in the first row and column, and the three diagonals are softened as in 10 section 6.8. Hatches have the background colour drawn under the hatch only in OPAQUE background mode. | P0 | M2 | V |
| RR-IMG-006 | OPAQUE background mode MUST also fill the gaps of dashed cosmetic pens and text cell boxes with the background colour. | P1 | M2 | V |
| RR-IMG-007 | ALTERNATE and WINDING polygon fill modes MUST map to `EvenOdd` and `NonZero`. | P0 | M2 | U |
| RR-IMG-008 | Arc, chord and pie directions MUST follow the arc direction (counterclockwise by default): in the logical space of an EMF, so that a mirrored transform mirrors the arc, and on the device for a WMF, whatever its mapping. Measured by playing both kinds with GDI under mirrored extents. | P0 | M2 | V |
| RR-IMG-009 | Metafile bitmaps MUST become image resources keyed by the SHA-256 of their decoded DIB bytes, so repeated bitmaps share one resource. | P1 | M2 | U |
| RR-IMG-010 | SVG elements MUST be emitted in document order; a group MUST become a layer only when it needs opacity below 1, a blend mode, isolation, a mask or a filter, and otherwise only its transform. | P0 | M2 | U |
| RR-IMG-011 | SVG gradients with `color-interpolation: linearRGB` MUST use `LinearSrgb` interpolation; all other gradients MUST use `Srgb`. | P1 | M2 | U |
| RR-IMG-012 | SVG `image` elements and EMF+ images MUST become `ImageResource`s (raster) or nested `DrawList`s (vector) with the interpolation the source asks for. | P0 | M2 | U |
| RR-IMG-013 | When an SVG has a fatal error before any content, rendering MUST fall back to the raster fallback image of the reference (FR-IMG-096). | P0 | M2 | U |
| RR-IMG-020 | Materialized raster images MUST be premultiplied sRGB RGBA8 (03 §6.2), with HDR content tone-mapped and wide-gamut content converted before quantization to 8 bits. | P0 | M2 | U |
| RR-IMG-021 | Animated images (GIF, APNG, WebP) MUST render frame 0 unless scene overrides supply an animation time (chapter 24), in which case the frame active at that time MUST be used. | P1 | M2 | V |
| RR-IMG-022 | Exif and TIFF orientation MUST NOT be applied when rendering pictures unless `RenderOptions.ApplyImageOrientation` is true (section 6.4.9). | P1 | M2 | V |
| RR-IMG-023 | CMYK and YCCK JPEGs without a usable profile MUST render with the naive conversion of section 6.4.7. | P0 | M2 | V |
| RR-IMG-030 | In metafiles with an EmfPlusHeader, EMF+ content MUST take precedence over EMF content as FR-IMG-451 defines. | P0 | M2 | V |
| RR-IMG-031 | EMF+ path gradients MUST render with the approximations of section 6.8.2, and the visual tolerance for them MUST be SSIM ≥ 0.95 against reference renders. | P1 | M2 | V |
| RR-IMG-032 | EMF+ DrawDriverString MUST place glyphs at the record's positions (with the realized-advance flag honoured) through chapter 12 font faces. | P0 | M2 | V |
| RR-IMG-040 | The missing-image placeholder MUST be drawn as a fill of #F2F2F2 with a 1-pixel #A6A6A6 hairline border and a centred broken-picture icon (team-authored vector paths) sized to a quarter of the shorter side, without text, so it is language-neutral. | P0 | M2 | V |
| RR-IMG-041 | The placeholder MUST be clipped to the picture geometry like an image would be. | P0 | M2 | V |
| RR-IMG-042 | SVG content outside the root viewport MUST be clipped unless the root `overflow` is `visible`. | P1 | M2 | V |
| RR-IMG-043 | Images drawn with `image-rendering: pixelated`, EMF+ nearest-neighbour interpolation or metafile COLORONCOLOR stretch mode MUST use `Nearest` interpolation; all others the backend default. | P1 | M2 | V |

## 8. Errors, limits and security

### 8.1 Diagnostics

| Code | Name | Severity | Meaning |
|---|---|---|---|
| PS1401 | ImageMissing | warning | Image relationship dangling or image part missing or empty |
| PS1402 | ImageDataCorrupt | warning | Image data truncated or corrupt; partial decode |
| PS1403 | PngCrcMismatch | warning | PNG chunk CRC mismatch |
| PS1404 | ImageFeatureUnsupported | warning | Unsupported codec feature, chunk or format; image preserved, placeholder rendered |
| PS1405 | LinkedImageUnresolved | warning | Linked image could not be resolved |
| PS1406 | ImageUndecodable | warning | Image could not be decoded at render time; placeholder drawn |
| PS1407 | IccProfileIgnored | info | ICC profile invalid or unsupported; treated as sRGB |
| PS1408 | MetafileRecordMalformed | warning | Malformed metafile record skipped |
| PS1409 | MetafileFeatureApproximated | info | Unsupported metafile feature approximated or skipped: {feature} (ROP, flood fill, compositing mode, effects) |
| PS1410 | SvgFeatureIgnored | info | Unsupported SVG feature ignored (filter primitive, foreignObject, missing namespace, SVG 2 feature) |
| PS1411 | SvgReferenceCycle | warning | SVG reference cycle or self-reference |
| PS1412 | ExternalImageResourceBlocked | info | External resource blocked (no resolver, policy denial, linked ICC profile) |
| PS1413 | SvgFallbackPlaceholder | warning | SVG fallback could not be generated; 1×1 placeholder written |
| PS1414 | ImageContentTypeMismatch | info | Declared content type disagrees with the image bytes |
| PS1415 | PictureValueClamped | info | Value clamped (crop, DPI, zero-size inherited transform) |
| PS1416 | ImageLimitReached | warning | Image limit reached; decode refused or interpretation truncated |
| PS1417 | ImageFormatLimitedSupport | info | Image format PowerPoint may not display, stored unchanged |
| PS1418 | EmfPlusFallbackToEmf | warning | EMF+ playback failed; EMF records used instead |
| PS1419 | DuplicateImagePartsMerged | info | Duplicate loaded image parts merged on save (`Full` deduplication) |
| PS1420 | PictureCompressionSkipped | warning | Save-time compression skipped: image processing service unavailable |
| PS1421 | JpegAlphaFlattened | info | Alpha flattened while encoding JPEG |
| PS1422 | ImageTranscoded | info | Image transcoded to PNG or JPEG on insertion for compatibility |
| PS1423 | PictureFillRepaired | warning | Picture without `p:blipFill` repaired |
| PS1424 | PictureRecompressed | info | `compressImages` replaced an image; the message gives the bytes before and after (FR-IMG-664) |
| PS1425 | PictureCropKept | info | Cropped areas of a picture stay in the file, because cropped copies of its shared image would not make it smaller; `CompressionReport.PicturesWithKeptCrop` names the pictures (FR-IMG-133) |

### 8.2 Limits

This chapter enforces the chapter 05 catalog limits `MaxImagePixels` (default 256 Mi pixels), `MaxImageDimension` (32,768), `MaxMetafileRecords` (10 M), `MaxMetafileNesting` (8) and `MaxSvgElements` (1,000,000), and registers the limits below in the chapter 05 limit registry; exceeding one reports `PS1416` or throws `ResourceLimitExceededException` naming the limit when the limit's action is `Fail`. `ImageLimits` (section 3.5) is the imaging view of these values. Pixel buffers also count against `MemoryBudgetBytes`.

| Limit | Default |
|---|---|
| `MaxImageFrames` | 1000 |
| `MaxTiffPages` | 10000 |
| `MaxTiffIfdEntries` | 4096 |
| `MaxIccProfileBytes` | 4 MiB |
| `MaxMetafileObjects` | 65535 |
| `MaxMetafileStateDepth` | 1024 |
| `MaxSvgDepth` | 256 |
| `MaxSvgUseExpansions` | 100000 |
| `MaxSvgEntityCharacters` | 1000000 |
| `MaxImageTextBytes` | 1 MiB |
| `MaxImageDataUriBytes` | 32 MiB |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-700 | Decoders MUST compute width × height × bytes per pixel with overflow-checked 64-bit arithmetic and refuse images above `MaxPixels` or `MaxDimension` before allocating, with `PS1416` and `ResourceLimitExceededException` when the caller asked for strict limits. | P0 | M2 | U, F |
| FR-IMG-701 | Decompression (zlib, LZW, PackBits, CCITT, RLE, Huffman) MUST stop at the size implied by the image header, so compressed bombs cannot exceed the expected output. | P0 | M2 | U, F |
| FR-IMG-702 | Every length, offset and count read from a file MUST be validated against the remaining data before use. | P0 | M2 | F |
| FR-IMG-703 | Recursion (nested metafiles, SVG `use`, nested SVG images, EMF+ containers, TIFF sub-IFDs) MUST be bounded by the limits and by an explicit depth counter, never by stack exhaustion. | P0 | M2 | U, F |
| FR-IMG-704 | Interpreters and decoders MUST honour cancellation and MUST return within 100 ms of cancellation for any input. | P1 | M2 | U |
| FR-IMG-705 | No imaging component MAY open files, sockets or processes; external content MUST come only through `IResourceResolver`. | P0 | M2 | A, U |
| FR-IMG-706 | Unknown or undecodable images MUST be preserved byte for byte on save. | P0 | M1 | R |

## 9. Non-functional requirements

Times are single-threaded on the reference Tier 1 x64 CI runner (AVX2) after warm-up unless stated.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-IMG-001 | Decoding a 1920×1080 RGBA8 non-interlaced PNG MUST take under 12 ms. | P1 | M2 | B |
| NFR-IMG-002 | Decoding a 4:2:0 baseline JPEG MUST take under 15 ms at 1920×1080 and under 90 ms at 12 MP; progressive JPEG MUST take at most 2× the baseline time. | P1 | M2 | B |
| NFR-IMG-003 | Encoding a 1920×1080 image as JPEG quality 90 4:2:0 MUST take under 20 ms. | P1 | M2 | B |
| NFR-IMG-004 | Encoding a 1920×1080 RGBA image as PNG MUST take under 80 ms at `Optimal` and under 25 ms at `Fastest`. | P1 | M2 | B |
| NFR-IMG-005 | Resampling 3840×2160 RGBA to 1920×1080 with Lanczos3 MUST take under 25 ms with `Vector256`, and the scalar path MUST be at most 4× slower. | P1 | M2 | B |
| NFR-IMG-006 | Interpreting an EMF of 100,000 records MUST take under 60 ms; loading and interpreting a 1 MB SVG MUST take under 40 ms (excluding filters). | P1 | M2 | B |
| NFR-IMG-007 | Peak memory for PNG, GIF, BMP and strip-based TIFF decoding MUST stay below the output buffer plus 2 MiB; progressive JPEG below the output plus its coefficient buffer plus 2 MiB. | P1 | M2 | B |
| NFR-IMG-008 | `TryIdentify` on a span MUST take under 20 µs per image and allocate only its result. | P1 | M1 | B |
| NFR-IMG-009 | A materializer cache hit MUST return in under 50 µs. | P1 | M2 | B |
| NFR-IMG-010 | Decoders and encoders MUST produce identical bytes on every RID and SIMD width, except that Deflate output (PNG, TIFF Deflate) MAY change between .NET runtime versions because it comes from the runtime's zlib; for one runtime version it MUST be identical. | P0 | M2 | U |
| NFR-IMG-011 | All imaging code MUST be NativeAOT and trimming compatible with zero warnings. | P0 | M2 | C |
| NFR-IMG-012 | Codecs and interpreters MUST be stateless and safe to run concurrently on different images. | P0 | M2 | U |
| NFR-IMG-013 | Loading a deck with 200 pictures MUST read no image payload bytes other than equal-size deduplication candidates (blob-store counters). | P0 | M1 | B |
| NFR-IMG-014 | A decode MUST allocate under 32 KB of managed objects excluding pooled pixel buffers. | P1 | M2 | B |
| NFR-IMG-015 | On browser-wasm, codecs MUST run single-threaded with scalar or `PackedSimd` paths and the same results. | P1 | M2 | U |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-IMG-001 | The PngSuite corpus MUST decode to golden RGBA hashes, and its corrupt files MUST produce the documented errors. | P0 | M2 | U |
| TR-IMG-002 | PNG 3rd edition samples (APNG, cICP with PQ and HLG, eXIf, mDCV, cLLI) MUST decode, with HDR samples within ΔE2000 ≤ 2 of reference tone-mapped values. | P1 | M2 | U |
| TR-IMG-003 | A JPEG corpus (baseline, progressive, restart intervals, every common subsampling, grayscale, RGB, CMYK, YCCK, Adobe and non-Adobe, truncated) MUST decode within 1/255 per channel of reference decodes using an IEEE 1180-conformant integer IDCT. | P0 | M2 | U |
| TR-IMG-004 | Eight Exif-orientation images MUST report the right orientation and `Orient` MUST produce the upright golden image for each. | P0 | M2 | U |
| TR-IMG-005 | A GIF corpus (interlace, local palettes, every disposal, transparency, loop extensions, truncated LZW) MUST match golden composited frames. | P0 | M2 | U |
| TR-IMG-006 | A BMP corpus covering every header version, bit depth, RLE mode, bit-field layout and top-down variant MUST match golden images. | P0 | M2 | U |
| TR-IMG-007 | A TIFF corpus covering each compression × photometric combination, planar layouts, tiles, 16-bit samples, CCITT Group 3 1D/2D and Group 4 with both fill orders, multi-page files and BigTIFF MUST match golden images. | P0 | M2 | U |
| TR-IMG-008 | Encoders MUST round-trip losslessly through the decoders (PNG, BMP, TIFF, GIF palettes), JPEG quality 90 MUST reach PSNR ≥ 40 dB on the photo set, and golden byte hashes MUST pin deterministic output. | P0 | M2 | U |
| TR-IMG-009 | ICC v2 and v4 test profiles (matrix/TRC, gray, `para` curves, LUT as P2) MUST convert colours within ΔE2000 ≤ 1 of reference CMM values recorded in the corpus. | P1 | M2 | U |
| TR-IMG-010 | An EMF/WMF corpus (team-created through PowerPoint "Save as Picture", Office copy and paste, LibreOffice and Inkscape exports, plus hand-built records) MUST have display-list snapshots and reach SSIM ≥ 0.98 at 150 DPI against reference renders produced by GDI on a Windows runner. | P0 | M2 | V |
| TR-IMG-011 | An EMF+ dual corpus (including GetDC sections and a forced EMF+ failure) MUST render as FR-IMG-451 and FR-IMG-452 require. | P0 | M2 | V |
| TR-IMG-012 | The static subset of the W3C SVG 1.1 test suite and a curated SVG icon corpus MUST reach SSIM ≥ 0.98 against browser reference renders at 2× size. | P0 | M2 | V |
| TR-IMG-013 | SVG security fixtures (entity expansion bombs, `use` bombs, external entities, external hrefs, deep nesting, huge path data, reference cycles) MUST stop within the limits without exceptions other than limit diagnostics. | P0 | M2 | U, F |
| TR-IMG-014 | A PPTX picture corpus (crops, negative crops, fill rectangles, locks, links with and without embedded copies, svgBlip, imgProps, useLocalDpi, picture placeholders, duplicate parts, media posters) MUST round-trip with no semantic XML diff. | P0 | M1 | R |
| TR-IMG-015 | Crop, fit, aspect, reset and relative-scale computations MUST have table-driven unit tests with exact expected fractions. | P0 | M1 | U |
| TR-IMG-016 | Compression tests MUST cover the required-size rule with shared images, per-usage crops, format rules, `cstate` values and the absent-service path. | P1 | M2 | U |
| TR-IMG-017 | Every decoder, the sniffer, both metafile interpreters, the SVG loader and the ICC parser MUST be fuzzed with the structure-aware fuzzer (S36.06), at least one CPU hour per target nightly, with no crash, hang over 10 s, or allocation over the limits. | P0 | M2 | F |
| TR-IMG-018 | SIMD equivalence tests MUST force scalar, `Vector128`, `Vector256` and `Vector512` paths and compare outputs byte for byte. | P0 | M2 | U |
| TR-IMG-019 | Slides exercising every image effect MUST be compared with PowerPoint reference renders (SSIM ≥ 0.97 per picture region). | P1 | M2 | V |
| TR-IMG-020 | Benchmarks MUST cover NFR-IMG-001..009 and NFR-IMG-013..014 and run in the nightly performance suite. | P1 | M2 | B |
| TR-IMG-021 | Encoded outputs MUST be hashed on every Tier 1 RID in CI and compared. | P0 | M2 | U |
| TR-IMG-022 | Decks with pictures inserted by the API (raster, SVG with generated fallback, linked, placeholder) MUST open in PowerPoint without repair on the Windows reference runner. | P0 | M2 | M |
| TR-IMG-023 | Every picture operation and lint rule of section 12 MUST have the tests chapter 38 requires (valid apply, each error, dry run, rollback; positive and negative lint fixtures; suggested fixes resolve findings). | P0 | M2 | U |
| TR-IMG-024 | The [MS-OI29500] deviations relevant to pictures MUST be listed in `docs/conformance/pictures.md` with a fixture each. | P1 | M1 | R |
| TR-IMG-025 | Raw CCITT tests MUST decode every combination of K (−1, 0, 1, 4), `EncodedByteAlign`, `EndOfLine`, `EndOfBlock`, `BlackIs1` and `Rows` = 0 on fixture streams extracted from team-made PDF and TIFF files, compare with golden bitmaps, and round-trip `Encode` → `Decode`. | P0 | M2 | U |
| TR-IMG-026 | ICC API tests MUST check the reported colour spaces, intents and IDs of the profile corpus, `ConvertColor` against reference CMM values, `ConvertPixels` against `ConvertColor`, and that the generated sRGB profiles parse and round-trip as identity. | P1 | M2 | U |

Exit criteria for E14: TR-IMG-001..017 and TR-IMG-021..024 pass; the M2 visual corpus pictures reach the M2 SSIM target; all P0 requirements are done.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `Export.PicturesCompression` | `PictureCompressionOptions.Resolution` (`PictureResolution`) | FR-IMG-130..138 | P1 | 330/220/150/96/72 PPI and document resolution map one to one; `Custom` and content-aware compression are additions |
| `IImage`, `Images` | `RasterImage` with `Decode` and `Encode` | FR-IMG-190..197, FR-IMG-580..584 | P0 | Decoded pixel images; colour management and limits explicit |
| `IImageCollection`, `ImageCollection` | `ImageCollection` (`Presentation.Images`) | FR-IMG-040..054 | P0 | Content-hash deduplication, usage tracking |
| `IImageWrapper`, `IImageWrapperFactory`, `ImageWrapper`, `ImageWrapperFactory` | Out of scope: APIs take `Stream`, `ReadOnlyMemory<byte>`, paths and `RasterImage` directly | IR-IMG-004 | P3 | Wrapper types exist only to bridge platform image types |
| `IPPImage`, `PPImage` | `PresentationImage` | FR-IMG-040..052 | P0 | `Replace` is `ImageCollection.ReplaceEverywhere` or `PictureFrame.ReplaceImage` |
| `IPictureEffectiveData` | `EffectivePicture` (image reference, link) | FR-IMG-150..153 | P0 | Image transforms are chapter 10 effective data |
| `IPictureFrame`, `PictureFrame` | `PictureFrame` | FR-IMG-001..009, FR-IMG-110..121 | P0 | `RelativeScaleWidth/Height` are `RelativeScale`; `IsCameo` kept |
| `IPictureFrameLock`, `PictureFrameLock` | `PictureLocks` | FR-IMG-020..021 | P0 | |
| `ISlidesPicture`, `Picture` | `ImageReference` inside chapter 10 `PictureFill` | FR-IMG-070..078 | P0 | `LinkPathLong` is `ImageReference.Link`; image transforms are chapter 10 effects |
| `IStreamWrapper`, `IStreamWrapperFactory`, `StreamWrapper`, `StreamWrapperFactory` | Out of scope: BCL `Stream` is used directly | IR-IMG-004 | P3 | |
| `ISvgImage`, `SvgImage` | `SvgImage`, `ImageCollection.AddSvg`, `SvgConversion.ToShapes`, `SvgImage.WriteAsEmf` | FR-IMG-090..096, FR-IMG-570..572 | P0 | External resources only through `IResourceResolver` |
| `ImageFormat`, `PPImageFormat` | `ImageFormat` (sniffed source format) and `EncoderOptions` subtypes (output encodings) | FR-IMG-170..176, FR-IMG-190..197 | P0 | `MemoryBmp` is a decoded `RasterImage`; `Exif` is JPEG with Exif; `Icon` is `Icon` |

## 12. AI surface

### 12.1 DeckView fields

| Detail level | Fields contributed |
|---|---|
| `Outline` | none |
| `Content` | per picture: `kind: "picture"`, `ref`, `name`, `altText`, `title`, `decorative`, `image` (image ref), `linked`, `svg`, `hyperlink`; picture fills, backgrounds and bullets carry `image` refs on their owners |
| `Layout` | `crop` (left, top, right, bottom fractions, only when non-zero), `fillRect` insets when non-zero, `geometry` preset when not `rect`, `placeholder` role |
| `Style` | `imageEffects` (effect names), `naturalSize`, `effectivePpi`, `distortion` (fraction, only when above 0.5%) |
| `Full` | `locks`, `preferRelativeResize`, `isPhoto`, `compressionState`, `useLocalDpi`; deck-level `images` catalog: `ref`, `format`, `contentType`, `pixelWidth`, `pixelHeight`, `dpi`, `byteLength`, `usedBy` refs, `svgFallback` ref, `animated`, `frameCount`, `dominantColors` (Enhancement) |

### 12.2 Refs

The `image:` scope of chapter 38 §4.1 resolves to a `PresentationImage` by unique hex prefix (FR-IMG-045, FR-IMG-046). This chapter adds no steps.

### 12.3 Operations

Common parameters: `target` (ref), `overrideLocks` (bool, default false). Sources are objects with exactly one of `image` (image ref), `dataUri` (`data:image/<type>;base64,…`, at most 32 MiB decoded), `path` (resolved through the session's resolver and sandbox, chapter 39) or `svg` (SVG text, at most 8 MiB).

| Operation | Parameters | Validation and errors |
|---|---|---|
| `addPicture` | `target` (slide, layout, master or group ref) or `placeholder` (placeholder shape ref); `source`; `bounds` (chapter 38 bounds); `fit` (`natural`, `contain`, `cover`, `stretch`; default `contain` with bounds, `natural` without); `focalPoint` ({x, y} in [0, 1], or `"auto"`); `altText` (≤ 4,000 chars); `title`; `decorative`; `name` (≤ 255 chars); `svgFallback` (data URI); `link` (bool, `path` sources only); `lockAspect` (default true); `zIndex`; `orientation` (`bakeIntoFrame`, `reencode`, `ignore`) | exactly one source and one of target/placeholder (PSA1407); decodable header (PSA1401); resolvable source (PSA1402); limits (PSA1403); placeholder empty and picture-capable (PSA1404); focal point range (PSA1406); malformed data URI (PSA1411); `"auto"` needs the service (PSA1413) |
| `replaceImage` | `target` (picture, picture-filled shape, background owner, or `image:` ref for all usages); `source`; `fit` (`cover`, `contain`, `stretch`, `keepCrop`; default `cover`); `focalPoint` | unknown image ref (PSA1408); wrong kind (PSA3804); source errors as above |
| `cropImage` | `target`; one of `crop` ({left, top, right, bottom} in [−1, 1)), `mode` (`fill`, `fit`, `reset`) or `aspectRatio` (`"W:H"` or number in [0.05, 20]); optional `shape` (preset geometry name); `focalPoint`; `deleteCroppedAreas` (default false) | sums below 1 (PSA1405); one crop form only (PSA1407); aspect range (PSA1415); `NoCrop` lock (PSA1409); deletion needs the service (PSA1413) |
| `scalePicture` | `target`; one of `scale` ({width, height} percent, 1–10,000) or `reset` (`natural`, `naturalFitToSlide`, `keepWidth`, `keepHeight`) | range (PSA3806); `NoResize` or, for unequal scales, `NoChangeAspect` (PSA1409) |
| `setPictureLocks` | `target`; `locks` object with any of the eleven lock booleans | unknown lock name (PSA3805) |
| `compressImages` | `scope` (refs; default deck); `targetPpi` (330, 220, 150, 96, 72, `"document"`, or 36–1200); `deleteCroppedAreas` (default true); `jpegQuality` (1–100, default 90); `convertUncompressed` (default true); `transcodeIncompatible` (default true); `contentAware` (default false) | ranges (PSA1412); service (PSA1413); result lists bytes before and after per image |
| `embedLinkedImages` | `scope`; `keepLink` (default false) | unresolvable links reported per image (PSA1402, operation continues for the others unless `Atomic`) |
| `setImageLink` | `target`; `link` (URI or null) | absolute `file`, `http`, `https` URI or relative reference only (PSA1414) |
| `removeUnusedImages` | none | none |
| `refreshSvgFallbacks` | `scope`; `scale` (0.5–4, default 2) | target without SVG (PSA1410); service (PSA1413) |
| `convertSvgToShapes` | `target` (picture with SVG); `keepPicture` (default false); `textAsShapes` (default false) | no SVG or conversion failure (PSA1410); service (PSA1413); result: created group ref |

Error codes: PSA1401 image data invalid or format unsupported; PSA1402 source not resolvable or denied; PSA1403 image over limits; PSA1404 placeholder not empty or cannot hold a picture; PSA1405 crop invalid; PSA1406 focal point out of range; PSA1407 conflicting or missing parameters; PSA1408 unknown image ref; PSA1409 picture lock prevents the change; PSA1410 SVG missing or conversion failed; PSA1411 malformed data URI; PSA1412 compression parameter out of range; PSA1413 image processing service unavailable; PSA1414 link not allowed; PSA1415 aspect ratio invalid. Each error carries `expected`, `found` and a `hint` per chapter 38 §6.3.

### 12.4 Lint rules

| Rule | Severity | Package | Checks | Suggested fix |
|---|---|---|---|---|
| PSL1401 | error | core | Picture or picture fill without image data (dangling relationship, empty part, unresolvable link with no embedded copy) | none (needs a new source) |
| PSL1402 | warning | core | Picture depends on a linked external image | `embedLinkedImages` on the picture |
| PSL1403 | info | core | Oversized image: effective PPI above 2× the target (default target 220) and more than 1 MiB, or any image above 10 MiB | `compressImages` with `targetPpi: 220` on the picture |
| PSL1404 | warning | core | SVG without a usable fallback (missing, 1×1, or smaller than half the displayed size at 96 DPI) | `refreshSvgFallbacks` on the picture |
| PSL1405 | info | core | Cropped-away data retained: visible area below 50% of the image and image above 1 MiB | `cropImage` with `deleteCroppedAreas: true` and the current crop |
| PSL1406 | error | rendering | Image cannot be decoded | none |
| PSL1407 | info | core | Image format with limited PowerPoint support (WebP, AVIF, HEIC, JPEG XL, JPEG XR, PICT) | `compressImages` with `transcodeIncompatible: true` |
| PSL1408 | info | rendering | Near-duplicate images stored separately (difference-hash distance ≤ 6 (`maxDistance`, 0 to 64), aspect ratios within 3% of each other, and mean colours of 8 × 8 fields within 6 of 255 on average and 32 at most, because the hash compares brightness only and all images of one colour have the hash 0) (Enhancement, P2) | `replaceImage` of the later image ref with the earlier one |

This chapter also defines the measurements of PSL3826 (distortion, section 6.1) and PSL3827 (effective resolution below 150 PPI, section 6.1) owned by chapter 38.

### 12.5 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-IMG-650 | `ElementRef` resolution of `image:` scopes MUST return the `PresentationImage` or a `RefError` listing the closest matching refs. | P0 | M1 | U |
| FR-IMG-651 | `DeckView` MUST include the picture fields of section 12.1 at each detail level. | P0 | M1 | U |
| FR-IMG-652 | The `Full` level MUST include the deck image catalog with `usedBy` refs, and the catalog MUST be deterministic in order (FR-IMG-040). | P0 | M1 | U |
| FR-IMG-653 | `DeckView` MUST NOT contain image bytes; agents obtain pixels through vision renders or the export tools of chapter 39. | P0 | M1 | U |
| FR-IMG-660 | `addPicture` MUST implement section 12.3 with the typed-API semantics of FR-IMG-118 and FR-IMG-119, returning the created picture and image refs. | P0 | M1 | U |
| FR-IMG-661 | `replaceImage` MUST implement section 12.3 with the semantics of FR-IMG-049 and FR-IMG-117. | P0 | M1 | U |
| FR-IMG-662 | `cropImage` MUST implement section 12.3 with the semantics of FR-IMG-110..114 and FR-IMG-133. | P0 | M1 | U |
| FR-IMG-663 | `scalePicture` and `setPictureLocks` MUST implement section 12.3 with the semantics of FR-IMG-115, FR-IMG-116 and FR-IMG-020. | P1 | M1 | U |
| FR-IMG-664 | `compressImages` MUST implement section 12.3 with the semantics of FR-IMG-130..137 and report bytes before and after per image. | P1 | M2 | U |
| FR-IMG-665 | `embedLinkedImages`, `setImageLink` and `removeUnusedImages` MUST implement section 12.3 with the semantics of FR-IMG-074, FR-IMG-075 and FR-IMG-048. | P1 | M1 | U |
| FR-IMG-666 | `refreshSvgFallbacks` MUST implement section 12.3 with the semantics of FR-IMG-092 and FR-IMG-095. | P1 | M2 | U |
| FR-IMG-667 | `convertSvgToShapes` MUST implement section 12.3 with the semantics of FR-IMG-570 and FR-IMG-571. | P1 | M6 | U |
| FR-IMG-668 | Operation sources MUST resolve `path` only through the session resolver and sandbox, enforce the data URI size limits, and reuse an existing image when the bytes hash to one. | P0 | M1 | U |
| FR-IMG-669 | Agent operations MUST honour picture locks as FR-IMG-021 states and report PSA1409 with the lock name in `found`. | P1 | M1 | U |
| FR-IMG-670 | The typed picture APIs that mirror these operations MUST go through the shared operations engine (FR-ARC-090). | P0 | M1 | U |
| FR-IMG-680 | Lint rules PSL1401..PSL1408 MUST implement section 12.4 with configurable thresholds through `LintOptions`, and their suggested operations MUST clear or reduce the finding. | P0 | M2 | U |
| FR-IMG-681 | PSL1401, PSL1402, PSL1403, PSL1404, PSL1405 and PSL1407 MUST run in the core package without rendering. | P0 | M1 | U |
| FR-IMG-682 | PSL3826 MUST use the distortion measure of section 6.1 and suggest `cropImage` with `mode: "fill"`; PSL3827 MUST use the effective resolution of section 6.1 and report the PPI and the pixel size needed for 150 PPI. | P0 | M2 | U |

## 13. Open questions

1. Apply PNG gAMA by default when no sRGB/iCCP/cICP chunk exists? Proposed: yes beyond 1% deviation (FR-IMG-219). E14 decides by comparing with PowerPoint renders.
2. Ship an in-house deterministic Deflate encoder so PNG bytes are stable across .NET runtime versions? Proposed: no for 1.0 (NFR-IMG-010). Owner decides. Tracked as D-034.
3. Does PowerPoint honour Exif orientation for pictures already in a file, and what does it do on insert? Proposed default per section 6.4.9. E14 verifies by observation.
4. Default `ImageDeduplication`: `PreserveParts` (fidelity) or `Full` (smaller files)? Proposed: `PreserveParts`. API review decides.
5. Image-effect formulas for `lum`, `hsl`, `tint` and the `clrChange` tolerance are not fixed by ECMA-376. Proposed: the table in section 6.13.3 until chapter 10 or PowerPoint observation fixes them. E10 and E14 decide together.
6. URI and element of the PowerPoint camera-feed (Cameo) extension. E14 records them from team-created files.
7. Transcode WebP on insertion (safe for every PowerPoint version) or keep it (Microsoft 365 displays it)? Proposed: transcode, keep loaded WebP parts unchanged. Owner decides. Tracked as D-035.
8. Should the display list gain a general filter-graph effect so SVG filters stay resolution-independent in PDF and SVG output? Proposed: no; raster islands (section 6.9.10). Lead decides in E03.
9. Bounds syntax shared by `addPicture` and chapter 38 `addShape` (EMU integers, unit strings, percentages). E38 API review decides. Resolved (lead, 2026-11-07): `Bounds` is defined once in [38](38-ai-agent-interface.md) §6.6 (FR-AIX-212), with lengths per [04](04-core-primitives.md) FR-CORE-322.
10. A read-only image-data tool for agents (`get_image`) in chapter 39. E39 decides.
11. Answered: cosmetic-pen dash lengths and hatch cells do not scale with the image. PowerPoint counts them in output pixels (section 6.7.3, RR-IMG-005).
12. The 53 EMF+ hatch tiles and the missing-image icon are team-authored assets; the owner confirms authorship records (ADR-0006 §4). Tracked as D-116.
13. SVG filters, found by T14.19.03. The spec does not say how a filter result reaches the display list; an internal image sink PNG-encodes it into the scene's blob store, and nothing supplies it yet (scene pipeline or T14.19.04). FilterResolution is read as pixels per viewport user unit. Graphics' blend functions and Rendering's blur are not reachable from Imaging's layer, so Imaging has its own blend, Porter-Duff and blur. Background and paint inputs are transparent black with PS1410, `color-interpolation-filters: auto` is treated as sRGB, and filter href inheritance is not supported. Found by T14.19.01 and T14.19.02: markers and text are caller-injected options that nothing turns on yet; `textLength`, `lengthAdjust`, per-character absolute positions inside right-to-left runs and joining across tspans with different fonts are not implemented; synthetic bold (1/32 em) and oblique (12 degrees), generic-family face lists, the orientation of `orient="auto"` at a full reversal and a text-specific character limit are not in the spec; Arabic browser goldens and real-font tests wait for corpus fonts.
14. Advanced SVG text and filters, found by T14.19.04 and T14.19.05. The tests use values computed by hand from SVG 2 and Filter Effects 1, not browser goldens. Glyphs past the end of a closed path are hidden, not wrapped; method="stretch", textPath in vertical text, sideways-lr, decorations on vertical or path text and textLength across several chunks report PS1410. Vertical advance is ascent plus descent because vmtx is not read, sub and super shift by 0.2 em and 1/3 em, and a baseline-shift percentage refers to font-size. Mapped effects ignore color-interpolation-filters and need a similarity transform. Nothing sets SvgFilterSettings.ImageSource yet, so feImage URLs stay PS1410.
15. Picture model, found by T14.01.01. Shape already has Locks and IsPhoto, so PictureFrame.Locks hides the former and IsPhoto is inherited, which §3.3 does not mention. The shape model has no transform or geometry yet, so RelativeScale reads an interim frame extent and loaded pictures report 100%, and the writer must emit rect geometry. NaturalSize is a Size2D in EMU, not the spec's Size, and reads the blob store directly until ImageCollection exists (T14.01.02). Where the spec is silent, an axis cropped to nothing or of zero extent reports 100%, scales outside Ratio clamp, and FocalPoint refuses values outside 0 to 1. p:pic is not yet read or written: the reader needs a picture factory seam and the writer an element seam, without which writing a PictureFrame throws.
16. Image collection, found by T14.01.02. Images of notes slides, table cells, picture bullets, posters, OLE previews, SmartArt and charts are not tracked until the model holds them. TranscodeForCompatibility is accepted but does nothing until processing is wired to insertion, and PS1417 is not reported. No code is named for an unknown image format; PS1404 is used. Spec 05 names StreamAccess where spec 14 names SourceAccess, and FR-DIA-295 refuses KeepOpen on a non-seekable stream where SourceAccess copies it; the latter is followed. Unused images are listed last, and adding or removing images does not change the version.
17. Picture reader, found by T14.01.03. Audio, video and camera-feed frames do not exist yet, so a media p:pic is a PictureFrame with its media kind set, and camera feeds are not detected (chapter 15 leaves the extension open). The text does not say how a streaming reader picks the class before reading the children; it reads first and swaps the frame after. The deviations of [MS-OI29500] (SR-IMG-009) are listed in docs/conformance/pictures.md, one fixture each, after revision 25.0; it differs from the notes in FR-FMT-156 and FR-FMT-159, which the page marks. The page mapper registers neither this reader nor the non-visual reader.
18. Picture writer, found by T14.01.04. SR-IMG-004 writes only true locks, but FR-IMG-020 and FR-SHP-040 need a lock the file declared false to come back, so it is written; the rows should agree. Nothing gives a placeholder picture's inherited bounds (SR-IMG-008) except a delegate passed to the writer; without it the transform is always written. When a writer for the spPr content is registered, it must write the rect geometry and the outline of pictures itself. The caller must create a PicWriter per part with that part's blip host.
19. Image parts, found by T14.01.05. PS1003 and PS1401 both describe a missing image; the picture reader reports PS1401. A content type that does not match (PS1414) is reported at load only for parts hashed then, otherwise when the format is first asked for, since FR-IMG-051 forbids reading the bytes. A Default content type is written only when all parts with the extension share it. ImageDeduplication is missing from the option list of chapter 21 section 3.4. The package must stay open after loading (D-155). SR-IMG-016, dropping the image layer, belongs to no task.
20. Image settings, found by T14.01.07. A value set back to its default is no longer written, even when the file declared it. A missing val reads as true for discardImageEditData and as undeclared for defaultImageDpi. The reader still reports PS0653 for both, since p14 is not understood until M4.
21. SVG pictures and image services, found by T14.01.06 and T14.01.08. SR-IMG-016 is done by these tasks. The chapter does not define RecodeOptions, SvgFallbackPolicy or SvgSourceOptions (minimal forms are used), nor how AddSvg gets a service (AddSvgOptions carries it). PowerPoint 16.0 build 20625, driven without a window, writes SVG pictures without a raster fallback. Images used at a size the model does not know, vector and animated images are not compressed. A link on svgBlip is lost when a picture is cloned, and layers in preserved effect graphs are not discarded. Spec 21 section 3.4 lacks ImageDeduplication, DiscardImageEditingData and PictureCompression.
22. Image usages, found by T14.10.01. Notes slides are not walked until a slide links to its notes (T07.11.01), and picture bullets, posters, previews and images of charts and SmartArt join with the tasks that put them on the model. A cloner must call ImageCollection.CopyPreservedUsages, because a copy does not inherit uses in preserved content, and the PPTX layer must copy what PicPreservation keeps for a frame.
23. Outline and effects of EffectivePicture, found by T14.08.01. Section 6.3 resolves them through placeholders and the style reference, but those chains belong to S10.05. Until a later task of S14.08 joins them, only what the picture itself declares is returned, and null means that the picture declares none, not that it shows none. Outline may change its type to EffectiveLine then.
24. Images, found by T14.10.02 to T14.10.06. Kept content is pointed to a replaced image for picture frames, shapes and connectors only; elsewhere the old image stays in use, and that change cannot be undone. Embedding of links takes a base URI, because a presentation does not remember where it was loaded from, and covers the image of a fill but not those inside effects or bullets. Master, notes and default text styles have no place in the model yet, so their bullet images are not counted. The operations setImageLink and embedLinkedImages of FR-IMG-665 do not exist yet.
25. Distortion, found by T14.08.02: section 6.1 gives no formula for a tiled picture; the code takes horizontal scale divided by vertical scale, minus 1.
26. BI_ALPHABITFIELDS, found by T14.04.04: the number of this compression value is in no permitted source read ([MS-WMF] 2.1.1.7 lists 0 to 5 and 11 to 13; the Windows CE BITMAPINFOHEADER page gives the name only), so such files are not decoded. Add it when a Microsoft page or open specification states the number.
27. The tolerance of TR-IMG-003. The reference decodes are compared in RGB, where one sample of chroma rounded the other way moves red or blue by 2 or 3: 25 of the JPEG files made by code differ from their references by up to 3/255. Either the rule is meant before the color conversion, or the decoder takes the arithmetic of the reference. Tracked as D-185.
