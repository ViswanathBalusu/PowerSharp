# E14 — Pictures and imaging

- Status: todo
- Milestones: M1, M2, M3, M6, M7
- Priority: P0
- Spec: [14-pictures-imaging.md](../spec/14-pictures-imaging.md)
- Depends on: E01, E03, E04, E05, E06, E07, E09, E10, E12, E21, E38
- Goal: Pictures load, edit and save losslessly in PPTX at M1, and every image PowerPoint can show (PNG, JPEG, GIF, BMP, TIFF, ICO, WebP, EMF/WMF/EMF+, SVG) decodes or interprets safely into the display list at M2, with colour management, image processing kernels, picture compression and the agent operations and lint of chapter 14.

## Scope

Picture frames, picture locks, the image collection, image handles used by chapter 10 `Blip` records, linked and SVG images, picture placeholders, crop/fit/size editing, compression and save-time image services; header sniffing in `PowerSharp.Primitives`; raster codecs, the container-independent CCITT codec, metafile and SVG interpreters, image processing, ICC colour management and the image materializer in `PowerSharp.Imaging`; the Rendering-side services (SVG fallback, compression, SVG conversion); the picture operations, DeckView fields and lint rules. Picture-fill semantics and image-effect models are E10; scene emission of pictures is S24.05; raster output files are E25; PPT and ODP picture mappings are E22 and E23.

## Exit criteria

1. The PPTX picture corpus round-trips with no semantic XML diff (TR-IMG-014), and API-inserted pictures open in PowerPoint without repair (TR-IMG-022).
2. PngSuite, the JPEG, GIF, BMP and TIFF corpora, and the raw CCITT fixtures decode to their golden images (TR-IMG-001..007, TR-IMG-025).
3. The EMF/WMF/EMF+ and SVG corpora reach SSIM ≥ 0.98 against reference renders (TR-IMG-010..012).
4. Every decoder, interpreter, the sniffer and the ICC parser pass nightly fuzzing with no crash, hang or limit violation (TR-IMG-017).
5. Encoders are deterministic across Tier 1 RIDs and SIMD widths (TR-IMG-018, TR-IMG-021).
6. Picture operations and lint rules have the chapter 38 test set (TR-IMG-023), and all P0 requirements of chapter 14 are done.

## Stories

### S14.01 — Picture frame and image collection model and PPTX mapping

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.01, S10.01, S07.01, S01.07, S21.01, S21.02, S21.03, S14.07
- Spec: FR-IMG-001..009, FR-IMG-020..023, FR-IMG-040..052, FR-IMG-070..078, FR-IMG-090..096, FR-IMG-132, IR-IMG-001, IR-IMG-007, SR-IMG-001..009, SR-IMG-010..019, SR-IMG-020..027, SR-IMG-030..032, SR-IMG-040..043
- Story: As a document-generation developer, I want picture frames and a deduplicated image collection that read and write PPTX exactly, so that decks with pictures, linked images and SVG round-trip without loss.
- Acceptance criteria:
  1. `PictureFrame`, `PictureLocks`, `ImageCollection`, `PresentationImage` and the `ImageReference` handle exist as in spec §3.3, with `PictureFrame` unsealed and marked `[ModelHierarchy]`.
  2. `p:pic`, its locks, blip relationships, linked images, `asvg:svgBlip` and `a14:imgLayer` images read and write per §5 with no semantic diff on the M1 corpus.
  3. Identical image parts of equal size are merged at load, new images deduplicate by SHA-256, and unused images are not written.
  4. Save-time compression and SVG fallback hooks exist on `SaveOptions.Layout` and are no-ops (with PS1420/PS1413) when `PowerSharp.Rendering` is absent.

#### T14.01.01 — Picture model types

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-001..009, FR-IMG-020..021, IR-IMG-001
- Files: src/PowerSharp/Pictures/PictureFrame.cs, src/PowerSharp/Pictures/PictureLocks.cs, src/PowerSharp/Pictures/CropInsets.cs, src/PowerSharp/Pictures/FocalPoint.cs, src/PowerSharp/Pictures/ScaleFactors.cs
- Done when: `PictureFrame` is an unsealed `[ModelHierarchy]` shape kind holding a chapter 10 `PictureFill` (never null), `Locks` (eleven booleans), `PreferRelativeResize` (default true), `IsPhoto` (default false), `IsCameo` (true for the chapter 15 `CameraFeedFrame`), `Image`, `NaturalSize` and `RelativeScale` computed by spec §6.1 and FR-IMG-006; new frames get `NoChangeAspect`, `rect` geometry, stretch mode and the name "Picture N" (FR-IMG-009); public API is baselined.
- Tests: tests/PowerSharp.Tests/Pictures/PictureFrameModelTests.cs asserts defaults, lock round-trip through `with`, `RelativeScale` for cropped and uncropped frames, `NaturalSize` null without an image, and that the PSR001 analyzer accepts the `[ModelHierarchy]` opt-in.

#### T14.01.02 — Image collection, PresentationImage and ImageReference handle

- Status: done
- Estimate: M
- Depends on: T14.01.01
- Spec: FR-IMG-040..052, IR-IMG-007
- Files: src/PowerSharp/Pictures/ImageCollection.cs, src/PowerSharp/Pictures/PresentationImage.cs, src/PowerSharp/Pictures/ImageReference.cs, src/PowerSharp/Pictures/ImageUsage.cs, src/PowerSharp/Pictures/AddImageOptions.cs
- Done when: `Add` (memory, stream, file) stores bytes in the blob store, sniffs the format with `ImageSniffer` and rejects `Unknown` with `UnsupportedFormatException`, returns the existing image for equal SHA-256, and honours `SourceAccess`; `Ref` uses the shortest unique prefix of at least 8 hex digits; `Find` accepts hex, `image:` refs and `BlobId`; `Usages` tracks model nodes and preserved relationships; `Remove`, `RemoveUnused` and `ReplaceEverywhere` (one version increment) behave per FR-IMG-048..049; `ImageReference.Resolve` and `TryResolve` work.
- Tests: tests/PowerSharp.Tests/Pictures/ImageCollectionTests.cs covers deduplication, unknown-format rejection, file-name hints ignored, ref prefix extension on a forced collision, usage counts after adding and deleting frames, replace-everywhere version count and stale-handle `TryResolve` false.

#### T14.01.03 — p:pic and non-visual picture properties reader

- Status: done
- Estimate: M
- Depends on: T14.01.01
- Spec: SR-IMG-001..005, SR-IMG-009, FR-IMG-022..023
- Files: src/PowerSharp/Formats/Pptx/Pictures/PicReader.cs (the locks go through src/PowerSharp/Formats/Pptx/Shapes/LockReader.cs)
- Done when: `p:pic` maps to `PictureFrame` (or the chapter 15 media/camera-feed kinds when `p:nvPr` says so), `preferRelativeResize`, the eleven `a:picLocks` attributes and `isPhoto` map with their defaults, a missing `p:blipFill` yields an empty fill with `PS1423`, and `p:cNvPicPr`/`a:picLocks` extension lists are preserved.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Pictures/PicReaderTests.cs with fixture XML for every lock attribute, absent and present defaults, missing blipFill (PS1423 recorded), and an unknown `a:extLst` child preserved.

#### T14.01.04 — p:pic writer

- Status: done
- Estimate: M
- Depends on: T14.01.03
- Spec: SR-IMG-001..008, FR-IMG-020
- Files: src/PowerSharp/Formats/Pptx/Pictures/PicWriter.cs
- Done when: The writer emits `p:nvPicPr`, `p:blipFill`, `p:spPr`, optional `p:style` and `p:extLst` in schema order, writes only true lock attributes (and the element when any lock is true or it was loaded), omits `preferRelativeResize` when true unless loaded, writes `<a:stretch><a:fillRect/></a:stretch>` for new pictures, and writes `p:spPr` without `a:xfrm` for placeholder pictures whose bounds equal the inherited ones.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Pictures/PicWriterTests.cs compares written XML for a new picture, a locked picture and a placeholder picture with golden snippets; schema validation through S36.05 passes.

#### T14.01.05 — Image parts, relationships and content types

- Status: done
- Estimate: M
- Depends on: T14.01.02, T14.01.03
- Spec: SR-IMG-010..013, SR-IMG-020..027, FR-IMG-051, FR-IMG-070..072, FR-IMG-076
- Files: src/PowerSharp/Formats/Pptx/Pictures/ImagePartReader.cs, src/PowerSharp/Formats/Pptx/Pictures/ImagePartWriter.cs, src/PowerSharp/Formats/Pptx/Pictures/ImageDeduplication.cs
- Done when: `r:embed` relationships (transitional and strict types) resolve to `PresentationImage` handles in `Blip.Image`; dangling or empty targets keep the attribute and report PS1401; `r:link` targets reach `Blip.Link` unchanged and are written back with `TargetMode="External"`; parts of equal uncompressed size are hashed and merged at load (spec §6.2.1) while others are not read; `PreserveParts` keeps loaded part names and `Full` writes one part per `BlobId` (PS1419); new parts are named `/ppt/media/imageN.ext`; `Default` content types are declared; content-type disagreements report PS1414; unused images are not written.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Pictures/ImagePartTests.cs covers dangling relationships, linked targets (relative, `file:`, `https:`), the blob-store read counters proving unread payloads (NFR-IMG-013), duplicate parts in both deduplication modes, and a PNG stored with a JPEG content type.

#### T14.01.06 — SVG blips, image layers and blip extensions

- Status: done
- Estimate: S
- Depends on: T14.01.05
- Spec: SR-IMG-014..019, FR-IMG-077..078, FR-IMG-090
- Files: src/PowerSharp/Formats/Pptx/Pictures/SvgBlipMapping.cs, src/PowerSharp/Formats/Pptx/Pictures/ImageLayerMapping.cs
- Done when: `asvg:svgBlip@r:embed` resolves to an `image/svg+xml` part in `Blip.SvgImage` with `Blip.Image` as the fallback; `a14:imgLayer` images count as usages and are remapped on clone; `DiscardImageEditingData` drops `Blip.ImageLayer` and its image; new blips write `useLocalDpi` (`val="0"`) before `svgBlip`; relationships inside preserved blip extensions are remapped.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Pictures/SvgBlipTests.cs round-trips a PowerPoint-authored SVG picture and an artistic-effect picture with its HD Photo layer, and checks extension order on new blips and the discard option.

#### T14.01.07 — Presentation image settings mapping

- Status: done
- Estimate: XS
- Depends on: T14.01.02
- Spec: SR-IMG-030..032
- Files: src/PowerSharp/Pictures/ImageSettings.cs, src/PowerSharp/Formats/Pptx/Pictures/ImageSettingsMapping.cs
- Done when: `p:presentation@autoCompressPictures`, `p14:defaultImageDpi` and `p14:discardImageEditData` map to `ImageSettings` and are written only when declared or non-default.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Pictures/ImageSettingsTests.cs reads and writes each value and checks that defaults emit nothing.

#### T14.01.08 — Save-time image service hooks

- Status: done
- Estimate: S
- Depends on: T14.01.05
- Spec: FR-IMG-091, FR-IMG-093, FR-IMG-132, IR-IMG-007
- Files: src/PowerSharp/Pictures/Services/IImageProcessingService.cs, src/PowerSharp/Formats/LayoutServices.cs, src/PowerSharp/Pictures/PictureCompressionOptions.cs
- Done when: `IImageProcessingService` and `PictureCompressionOptions` exist; `SaveOptions.Layout.Images` is optional; with `PptxSaveOptions.PictureCompression` set and no service, saving skips compression with PS1420; `AddSvg` without fallback and without the service writes a 1×1 transparent PNG fallback with PS1413; with a fake service both paths call it exactly once per image.
- Tests: tests/PowerSharp.Tests/Pictures/ImageServiceHookTests.cs with a recording fake service and a recording diagnostics sink.

### S14.02 — Codec framework and PNG

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S14.07, S05.02, T05.01.01, S01.08
- Spec: FR-IMG-190..197, FR-IMG-210..225, FR-IMG-230..233, IR-IMG-003..006, NFR-IMG-010
- Story: As a rendering developer, I want a bounded, deterministic codec framework with a complete PNG 3rd edition codec, so that every PNG decodes safely and outputs are byte-stable.
- Acceptance criteria:
  1. `RasterImage`, `PixelFormat`, `DecodeOptions`, `EncoderOptions` and the static codec table exist; decoders enforce limits before allocating and honour cancellation.
  2. PngSuite decodes to golden RGBA hashes, including Adam7, all colour types and bit depths, tRNS, gAMA, iCCP and cICP HDR samples.
  3. The PNG encoder picks the smallest lossless mode, writes chunks in the fixed order and produces identical bytes on every Tier 1 RID for one runtime version.

#### T14.02.01 — RasterImage, pixel formats and pooled buffers

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-192, FR-IMG-195, IR-IMG-003
- Files: src/PowerSharp.Imaging/RasterImage.cs, src/PowerSharp.Imaging/PixelFormat.cs, src/PowerSharp.Imaging/ImageMetadata.cs, src/PowerSharp.Imaging/Internal/PixelBufferPool.cs
- Done when: `RasterImage` allocates rows from the chapter 05 pooled allocator under the session budget, exposes `Width`, `Height`, `PixelFormat`, `Stride`, DPI, `Profile`, `Metadata` and `GetRowSpan`, and returns buffers on `Dispose`; all `PixelFormat` values have defined bytes per pixel.
- Tests: tests/PowerSharp.Imaging.Tests/RasterImageTests.cs asserts stride alignment, row isolation, budget exhaustion raising `ResourceLimitExceededException`, and buffer return on dispose (pool counters).

#### T14.02.02 — Codec table, decode options and limits

- Status: done
- Estimate: M
- Depends on: T14.02.01
- Spec: FR-IMG-190..191, FR-IMG-194, FR-IMG-197, FR-IMG-700..702, IR-IMG-005..006
- Files: src/PowerSharp.Imaging/Codecs/ImageCodecs.cs, src/PowerSharp.Imaging/Codecs/IImageDecoder.cs, src/PowerSharp.Imaging/Codecs/IImageEncoder.cs, src/PowerSharp.Imaging/DecodeOptions.cs, src/PowerSharp.Imaging/ImageLimits.cs, src/PowerSharp.Imaging/ImageDecodeException.cs
- Done when: A static table lists one entry per format with `CanDecode`/`CanEncode`; `RasterImage.Decode` dispatches by sniffed format only; `DecodeOptions` validate; width × height × bytes per pixel is computed with checked 64-bit arithmetic against `MaxImagePixels` and `MaxImageDimension` before allocation; `ImageDecodeException` carries format, offset and reason.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/CodecTableTests.cs asserts dispatch by bytes despite a wrong extension, limit refusal of a 70,000-pixel-wide header with PS1416, and exception fields.

#### T14.02.03 — Truncation, corruption and partial-decode policy

- Status: done
- Estimate: S
- Depends on: T14.02.02
- Spec: FR-IMG-193, FR-IMG-701, FR-IMG-704
- Files: src/PowerSharp.Imaging/Codecs/PartialDecodePolicy.cs, src/PowerSharp.Imaging/Codecs/DecodeContext.cs
- Done when: Decoders share a context that records decoded rows, fills the rest transparent (or mid-gray for JPEG) on truncation with PS1402, throws `ImageDecodeException` when no row decoded, stops decompressors at the header-implied size, and checks cancellation at least every 64 rows.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/PartialDecodeTests.cs truncates fixtures at several offsets and asserts row counts, fill values, the diagnostic and cancellation latency under 100 ms.

#### T14.02.04 — PNG chunk reader, IHDR, PLTE, tRNS and CRC

- Status: done
- Estimate: M
- Depends on: T14.02.03
- Spec: FR-IMG-210..212, FR-IMG-216..217, FR-IMG-224
- Files: src/PowerSharp.Imaging/Codecs/Png/PngChunkReader.cs, src/PowerSharp.Imaging/Codecs/Png/PngHeader.cs
- Done when: The reader validates the signature and IHDR combinations, verifies CRC-32 (`System.IO.Hashing`) with PS1403 handling for critical and ancillary chunks, applies PLTE and tRNS rules per colour type (PS1404 for misplaced chunks), fails on unknown critical chunks and skips unknown ancillary ones.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Png/PngChunkTests.cs uses PngSuite x*/ files for expected failures and crafted files for CRC and tRNS cases.

#### T14.02.05 — PNG inflate, unfiltering, Adam7 and sample scaling

- Status: done
- Estimate: M
- Depends on: T14.02.04
- Spec: FR-IMG-211, FR-IMG-213..215, FR-IMG-225
- Files: src/PowerSharp.Imaging/Codecs/Png/PngDecoder.cs, src/PowerSharp.Imaging/Codecs/Png/PngUnfilter.cs, src/PowerSharp.Imaging/Codecs/Png/Adam7.cs
- Done when: IDAT data is inflated with `ZLibStream` up to the IHDR-implied size, the five filters (Paeth per PNG §9) are reversed with SIMD for Sub/Up/Average where possible, Adam7 passes are reassembled with empty passes skipped, and samples are scaled (bit replication up, rounding 16 to 8) into the nearest `PixelFormat`.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Png/PngSuiteTests.cs compares every valid PngSuite image with golden RGBA hashes.

#### T14.02.06 — PNG colour chunks, metadata, eXIf and APNG frames

- Status: done
- Estimate: M
- Depends on: T14.02.05
- Spec: FR-IMG-218..223
- Files: src/PowerSharp.Imaging/Codecs/Png/PngColorInfo.cs, src/PowerSharp.Imaging/Codecs/Png/PngMetadata.cs, src/PowerSharp.Imaging/Codecs/Png/ApngReader.cs
- Done when: Colour precedence cICP > iCCP > sRGB > gAMA/cHRM is applied, gAMA beyond 1% of 45455 is applied (spec §6.4.3), cICP PQ/HLG content is tone-mapped with the BT.2390 EETF using mDCV/cLLI, pHYs sets DPI, text chunks are exposed within `MaxImageTextBytes`, eXIf gives orientation, and APNG frames decode by `FrameIndex` with dispose and blend operations (spec §6.4.5).
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Png/PngColorTests.cs and ApngTests.cs with the W3C 3rd edition samples (TR-IMG-002) and APNG fixtures for each dispose/blend combination.

#### T14.02.07 — PNG encoder

- Status: done
- Estimate: M
- Depends on: T14.02.05
- Spec: FR-IMG-196, FR-IMG-230..233, NFR-IMG-010
- Files: src/PowerSharp.Imaging/Codecs/Png/PngEncoder.cs, src/PowerSharp.Imaging/Codecs/Png/PngEncoderOptions.cs, src/PowerSharp.Imaging/Codecs/Png/PngFilterSelector.cs
- Done when: `Auto` selects palette, gray, gray+alpha, RGB or RGBA losslessly; the adaptive filter heuristic picks per row; chunks are written in the order IHDR, sRGB/iCCP, pHYs, PLTE, tRNS, IDAT (256 KiB), IEND with no time or text chunks; output is byte-identical across runs.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Png/PngEncoderTests.cs round-trips PngSuite through encode and decode, asserts chosen modes for synthetic images, chunk order, and golden byte hashes per runtime version.

#### T14.02.08 — Imaging isolation architecture test

- Status: done
- Estimate: XS
- Depends on: T14.02.02
- Spec: FR-IMG-705, NFR-NFR-175
- Files: tests/PowerSharp.Architecture.Tests/ImagingIsolationTests.cs
- Done when: A test fails when any imaging assembly (`PowerSharp.Imaging` and the codec and interpreter code under it) references file, socket, HTTP or process APIs; external content reaches imaging code only through `IResourceResolver`.
- Tests: tests/PowerSharp.Architecture.Tests/ImagingIsolationTests.cs scans the referenced members of the imaging assemblies against a deny list (`File`, `FileStream`, `Directory`, `System.Net.*`, `Process`) and includes a fixture assembly with one violation to prove that the test can fail.

### S14.03 — JPEG codec

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S14.02
- Spec: FR-IMG-250..263, FR-IMG-270..274, NFR-IMG-002..003
- Story: As a server developer, I want a fast, exact JPEG decoder and a deterministic baseline encoder, so that photos render correctly and JPEG outputs are reproducible.
- Acceptance criteria:
  1. Baseline, extended and progressive JPEGs with any sampling factors, restart intervals, RGB, YCbCr, CMYK and YCCK decode within 1/255 of reference decodes (TR-IMG-003).
  2. ICC, Exif (3.0 and earlier) and JFIF density are exposed; DCT scaling serves reduced target sizes.
  3. The encoder writes baseline JFIF with Annex K tables scaled by quality, byte-identical across RIDs.

#### T14.03.01 — JPEG marker parser and Huffman tables

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-250, FR-IMG-260..262
- Files: src/PowerSharp.Imaging/Codecs/Jpeg/JpegMarkerReader.cs, src/PowerSharp.Imaging/Codecs/Jpeg/HuffmanTable.cs, src/PowerSharp.Imaging/Codecs/Jpeg/JpegMetadata.cs
- Done when: The parser walks Annex B markers with fill bytes and stuffing, reads DQT (8/16-bit), DHT (validated per Annex C, fast lookup tables), DRI, SOF, SOS and DNL, skips unknown markers by length, reassembles APP2 ICC segments (PS1407 on inconsistent counts), parses Exif APP1 (both byte orders) for orientation and resolution, exposes XMP, and derives DPI from JFIF then Exif.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Jpeg/JpegMarkerTests.cs with crafted streams for each marker, an over-full Huffman table rejection, split ICC profiles and Exif in both byte orders.

#### T14.03.02 — Baseline and extended sequential decoding

- Status: done
- Estimate: L
- Depends on: T14.03.01
- Spec: FR-IMG-251, FR-IMG-254, FR-IMG-258, FR-IMG-263
- Files: src/PowerSharp.Imaging/Codecs/Jpeg/JpegScanDecoder.cs, src/PowerSharp.Imaging/Codecs/Jpeg/IntegerIdct.cs, src/PowerSharp.Imaging/Codecs/Jpeg/RestartHandler.cs
- Done when: SOF0 and 8-bit SOF1 frames with 1, 3 or 4 components decode MCU by MCU through an integer IDCT meeting IEEE 1180-1990 (bit-identical scalar and SIMD), restart intervals reset predictors and resynchronize on bad markers with PS1402, and corrupt entropy data leaves affected blocks at decoded coefficients.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Jpeg/JpegBaselineTests.cs compares the corpus with reference decodes (within 1/255), runs the IDCT accuracy test of IEEE 1180-1990, and checks a stream with a missing RST marker.

#### T14.03.03 — Progressive decoding

- Status: done
- Estimate: L
- Depends on: T14.03.02
- Spec: FR-IMG-251, FR-IMG-253
- Files: src/PowerSharp.Imaging/Codecs/Jpeg/JpegProgressiveDecoder.cs, src/PowerSharp.Imaging/Codecs/Jpeg/CoefficientBuffer.cs
- Done when: SOF2 frames decode DC first and refinement scans, AC first scans with spectral selection and EOB runs, and AC refinement scans with correction bits into a pooled coefficient buffer, then run the IDCT once per block.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Jpeg/JpegProgressiveTests.cs decodes progressive versions of the baseline corpus and asserts identical pixels to their baseline twins encoded from the same coefficients.

#### T14.03.04 — Upsampling and colour transforms

- Status: done
- Estimate: M
- Depends on: T14.03.02
- Spec: FR-IMG-252, FR-IMG-255..257
- Files: src/PowerSharp.Imaging/Codecs/Jpeg/JpegUpsampler.cs, src/PowerSharp.Imaging/Codecs/Jpeg/JpegColorConverter.cs
- Done when: Sampling factors 1–4 are supported with triangular upsampling for 2:1 ratios and replication otherwise; the transform is chosen from APP14, JFIF, component IDs or component count; YCbCr uses the fixed-point formulas of spec §6.4.6; CMYK and YCCK use the naive conversion of §6.4.7 with the Adobe inversion rule (ICC-based conversion when S14.21 is present).
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Jpeg/JpegColorTests.cs covers 4:4:4, 4:2:2, 4:2:0, 4:1:1 and 3×1 images, RGB-by-ID files, Adobe CMYK and YCCK samples against golden pixels.

#### T14.03.05 — DCT scaling

- Status: done
- Estimate: S
- Depends on: T14.03.04
- Spec: FR-IMG-259
- Files: src/PowerSharp.Imaging/Codecs/Jpeg/ScaledIdct.cs
- Done when: With `TargetSize`, the decoder picks the smallest of 1/1, 1/2, 1/4, 1/8 that stays at least the target in both dimensions and uses the 4×4, 2×2 or DC-only reduced IDCT.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Jpeg/DctScalingTests.cs asserts the chosen scale for several targets and PSNR ≥ 35 dB of scaled decodes against box-downscaled full decodes.

#### T14.03.06 — Baseline JPEG encoder

- Status: done
- Estimate: M
- Depends on: T14.03.04
- Spec: FR-IMG-270..274, NFR-IMG-010
- Files: src/PowerSharp.Imaging/Codecs/Jpeg/JpegEncoder.cs, src/PowerSharp.Imaging/Codecs/Jpeg/JpegEncoderOptions.cs, src/PowerSharp.Imaging/Codecs/Jpeg/ForwardDct.cs, src/PowerSharp.Imaging/Codecs/Jpeg/HuffmanEncoder.cs
- Done when: The encoder writes SOI, JFIF 1.02 APP0 with density, APP2 ICC for non-sRGB profiles, Annex K.1 tables scaled per FR-IMG-271, SOF0, Annex K.3 Huffman tables (or optimal K.2 tables), entropy data with byte stuffing and EOI; supports 4:4:4, 4:2:2, 4:2:0 and gray; flattens alpha onto the background with PS1421.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Jpeg/JpegEncoderTests.cs asserts table values at qualities 1, 50, 75 and 100, PSNR ≥ 40 dB at quality 90 on the photo set, golden byte hashes, and decodability by the decoder of this story.

### S14.04 — GIF, BMP, TIFF and ICO/CUR codecs

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S14.02, S14.03, S14.13, S14.21
- Spec: FR-IMG-290..297, FR-IMG-300..301, FR-IMG-310..318, FR-IMG-320, FR-IMG-330..337, FR-IMG-339..342, FR-IMG-350, FR-IMG-370..372
- Story: As a rendering developer, I want GIF, BMP, TIFF (with every common compression, including CCITT through the S14.21 codec) and ICO/CUR codecs, so that legacy pictures and fax images decode and the raster outputs of chapter 25 can be encoded.
- Acceptance criteria:
  1. The GIF, BMP and TIFF corpora match their golden images (TR-IMG-005..007), including multi-page TIFF and BigTIFF.
  2. CCITT-compressed TIFF pages (compressions 2, 3 and 4, both fill orders) decode and encode through the S14.21 codec.
  3. GIF, BMP and TIFF encoders round-trip losslessly and are deterministic.

#### T14.04.01 — GIF decoder

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-290..297
- Files: src/PowerSharp.Imaging/Codecs/Gif/GifDecoder.cs, src/PowerSharp.Imaging/Codecs/Gif/LzwDecoder.cs, src/PowerSharp.Imaging/Codecs/Gif/GifFrameComposer.cs
- Done when: GIF87a/89a parse with global and local palettes, LZW decodes with deferred clear and growth to 12 bits, interlaced frames are reordered, frames composite on a transparent canvas with disposals 0–3 (4–7 as 1), loop counts and delays (0–1 cs reported as 10 cs) are exposed, frame 0 decodes alone, and the frame count is found without decoding.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Gif/GifDecoderTests.cs compares composited frames of the GIF corpus with golden frames and checks truncated LZW data (PS1402).

#### T14.04.02 — GIF encoder and GifWriter

- Status: done
- Estimate: M
- Depends on: T14.04.01
- Spec: FR-IMG-300..301
- Files: src/PowerSharp.Imaging/Codecs/Gif/GifEncoder.cs, src/PowerSharp.Imaging/Codecs/Gif/GifWriter.cs, src/PowerSharp.Imaging/Codecs/Gif/LzwEncoder.cs
- Done when: Frames are quantized with the S14.13 quantizer and dither, transparent pixels below `AlphaThreshold` get a transparent index, LZW emits a clear code when the table reaches 4,096 entries, and `GifWriter` writes Graphic Control Extensions and the `NETSCAPE2.0` loop extension.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Gif/GifEncoderTests.cs round-trips palette images losslessly, checks the clear-code cadence on a noisy image, and pins golden bytes.

#### T14.04.03 — BMP and DIB decoder

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-310..318
- Files: src/PowerSharp.Imaging/Codecs/Bmp/BmpDecoder.cs, src/PowerSharp.Imaging/Codecs/Bmp/DibHeader.cs, src/PowerSharp.Imaging/Codecs/Bmp/BmpRleDecoder.cs
- Done when: Files and headerless DIBs with core, info, V2–V5 headers decode at 1–32 bits with BI_RGB, RLE8, RLE4, BITFIELDS and ALPHABITFIELDS; BI_JPEG and BI_PNG delegate; RLE skipped pixels are transparent; V5 embedded profiles are attached and linked ones ignored with PS1412; DPI comes from pels per metre.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Bmp/BmpDecoderTests.cs runs the BMP corpus (all header versions, RLE, bit fields, top-down) against golden images.

#### T14.04.04 — BMP encoder

- Status: done
- Estimate: S
- Depends on: T14.04.03
- Spec: FR-IMG-320
- Files: src/PowerSharp.Imaging/Codecs/Bmp/BmpEncoder.cs, src/PowerSharp.Imaging/Codecs/Bmp/BmpEncoderOptions.cs
- Done when: 1-, 4-, 8- and 24-bit images are written with BitmapInfoHeader and palettes, 32-bit with BitmapV5Header BI_BITFIELDS masks, bottom-up, with resolution from `Dpi`.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Bmp/BmpEncoderTests.cs round-trips every bit depth and checks header fields.

#### T14.04.05 — TIFF container, IFDs and strip/tile layout

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-330..332, FR-IMG-336..339
- Files: src/PowerSharp.Imaging/Codecs/Tiff/TiffReader.cs, src/PowerSharp.Imaging/Codecs/Tiff/TiffIfd.cs, src/PowerSharp.Imaging/Codecs/Tiff/TiffLayout.cs, src/PowerSharp.Imaging/Codecs/Tiff/TiffPhotometric.cs
- Done when: Classic and BigTIFF in both byte orders parse with IFD-loop detection, all field types, inline values and bounds checks (PS1402); strips, tiles and planar configurations assemble pixels; photometric 0, 1, 2, 3, 5, 6 decode at their bit depths; extra samples map to associated or unassociated alpha; reduced-resolution pages are excluded from the page count; ICC, resolution and orientation are exposed.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Tiff/TiffContainerTests.cs with uncompressed corpus files for each photometric × layout combination, an IFD loop and a BigTIFF file.

#### T14.04.06 — TIFF PackBits, LZW, Deflate and JPEG compression

- Status: done
- Estimate: M
- Depends on: T14.04.05
- Spec: FR-IMG-333, FR-IMG-335
- Files: src/PowerSharp.Imaging/Codecs/Tiff/PackBits.cs, src/PowerSharp.Imaging/Codecs/Tiff/TiffLzw.cs, src/PowerSharp.Imaging/Codecs/Tiff/TiffDeflate.cs, src/PowerSharp.Imaging/Codecs/Tiff/TiffJpeg.cs, src/PowerSharp.Imaging/Codecs/Tiff/HorizontalPredictor.cs
- Done when: PackBits (spec §6.4.12), MSB-first LZW with early change (§6.4.10), Deflate (8 and 32946) and predictor 2 for 8- and 16-bit samples decode; JPEG compression 7 decodes strips and tiles with JPEGTables and YCbCr subsampling through S14.03.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Tiff/TiffCompressionTests.cs compares each compression of the corpus with the uncompressed twin.

#### T14.04.07 — TIFF encoder and TiffWriter

- Status: done
- Estimate: M
- Depends on: T14.04.06, S14.21
- Spec: FR-IMG-334, FR-IMG-340..342, FR-IMG-350
- Files: src/PowerSharp.Imaging/Codecs/Tiff/TiffEncoder.cs, src/PowerSharp.Imaging/Codecs/Tiff/TiffWriter.cs, src/PowerSharp.Imaging/Codecs/Tiff/TiffEncoderOptions.cs, src/PowerSharp.Imaging/Codecs/Tiff/TiffCcittBridge.cs
- Done when: Classic little-endian TIFF is written with none, PackBits, LZW (+ predictor), Deflate, CCITT RLE, Group 3 1-D and Group 4 compressions (CCITT only for 1-bit images, else `ArgumentException` naming the pixel format), photometric gray, RGB, RGBA and palette, strips of about `StripTargetBytes` and tags sorted by number; `TiffWriter` writes one IFD per page with NewSubfileType 2 and PageNumber totals at `Complete`; compressions 2, 3 and 4 decode and encode through the S14.21 `CcittFax` codec with the parameter mapping of FR-IMG-350 (T4Options bits, FillOrder).
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Tiff/TiffWriterTests.cs writes three-page files in every compression, decodes them back losslessly, dumps tags against a golden list, checks the CCITT pixel-format guard, and decodes the CCITT TIFF corpus (both fill orders, Group 3 1-D and 2-D, Group 4) against golden bitmaps.

#### T14.04.08 — ICO and CUR decoder

- Status: done
- Estimate: S
- Priority: P1
- Depends on: T14.04.03
- Spec: FR-IMG-370..372
- Files: src/PowerSharp.Imaging/Codecs/Icon/IconDecoder.cs
- Done when: ICONDIR entries are parsed (0 means 256), PNG and DIB payloads decode with AND masks unless a 32-bit entry carries non-zero alpha, and entry selection follows FR-IMG-372.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Icon/IconDecoderTests.cs with multi-size icons, a cursor, PNG-in-ICO and an AND-mask-only icon.

### S14.05 — WMF, EMF and EMF+ interpreter

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S14.04, S03.02, S03.03, S03.04, S03.05, S03.06, S03.07, S12.02, S12.04
- Spec: FR-IMG-390..408, FR-IMG-450..457, FR-IMG-459..462, FR-IMG-480..484, RR-IMG-001..009, RR-IMG-030, RR-IMG-032
- Story: As a rendering developer, I want EMF, EMF+ (dual and only) and WMF pictures played into display-list sub-lists with GDI-faithful mapping, clipping, pens, brushes, bitmaps and text, so that OLE previews, pasted charts and clip art render like PowerPoint.
- Acceptance criteria:
  1. The EMF/WMF corpus reaches SSIM ≥ 0.98 at 150 DPI against GDI reference renders (TR-IMG-010).
  2. EMF+ dual files render from EMF+ records with GetDC sections, and a forced EMF+ failure falls back to EMF with PS1418 (TR-IMG-011).
  3. Text in metafiles is emitted as glyph runs with cluster maps; hairlines stay hairlines.
  4. Malformed records never stop playback of the rest of the file (PS1408).

#### T14.05.01 — Record reader, header, frame mapping, mapping modes and device-context state

- Status: done
- Estimate: L
- Depends on: none
- Spec: FR-IMG-390..395, FR-IMG-407, RR-IMG-001..002
- Files: src/PowerSharp.Imaging/Metafiles/MetafileInterpreter.cs, src/PowerSharp.Imaging/Metafiles/Emf/EmfRecordReader.cs, src/PowerSharp.Imaging/Metafiles/Emf/EmfHeader.cs, src/PowerSharp.Imaging/Metafiles/DeviceContext.cs, src/PowerSharp.Imaging/Metafiles/ObjectTable.cs, src/PowerSharp.Imaging/Metafiles/StockObjects.cs, src/PowerSharp.Imaging/Metafiles/MappingTransform.cs, src/PowerSharp.Imaging/VectorImage.cs
- Done when: Records are validated (size ≥ 8, multiple of 4, within data; PS1408 when skipped) up to EMR_EOF; the header frame maps to points per spec §6.7.1 using `szlMicrometers` when present; the device context holds every member of FR-IMG-392 with SaveDC/RestoreDC (relative and absolute); the object table enforces `nHandles` and `MaxMetafileObjects`, maps stock objects and ignores empty selections; no-op records are ignored and EMR_EXTFLOODFILL reports PS1409; all eight mapping modes produce the window/viewport transform of spec §6.7.2 (isotropic reduction, y-up metric modes) composed with SETWORLDTRANSFORM/MODIFYWORLDTRANSFORM in their four modes; output is a `VectorImage` whose debug serialization is stable.
- Tests: tests/PowerSharp.Imaging.Tests/Metafiles/Emf/EmfReaderTests.cs with hand-built record streams for size errors, SaveDC/RestoreDC nesting, stock objects and a frame-mapping golden; MappingModeTests.cs asserts device coordinates of known points for every mapping mode and world-transform operation.

#### T14.05.02 — Pens and brushes

- Status: done
- Estimate: M
- Depends on: T14.05.01
- Spec: FR-IMG-396..397, RR-IMG-003, RR-IMG-005..006
- Files: src/PowerSharp.Imaging/Metafiles/GdiPen.cs, src/PowerSharp.Imaging/Metafiles/GdiBrush.cs, src/PowerSharp.Imaging/Metafiles/HatchTiles.cs
- Done when: CREATEPEN and EXTCREATEPEN pens map to strokes per spec §6.7.3 (cosmetic and width-0 pens as hairlines, geometric pens stroked in page space, inside-frame insets, the dash tables, caps and joins, brush-based pens); solid, null, hatched (six HS_* 8×8 tiles with OPAQUE background), pattern and DIB pattern brushes map to paints tiled from the brush origin.
- Tests: tests/PowerSharp.Imaging.Tests/Metafiles/PenBrushTests.cs with display-list snapshots for each pen style and hatch in both background modes.

#### T14.05.03 — Drawing and path-bracket records

- Status: done
- Estimate: M
- Depends on: T14.05.02
- Spec: FR-IMG-398..399, RR-IMG-007..008
- Files: src/PowerSharp.Imaging/Metafiles/Emf/EmfDrawing.cs, src/PowerSharp.Imaging/Metafiles/PathBracket.cs, src/PowerSharp.Imaging/Metafiles/GdiArcs.cs
- Done when: Every drawing record of FR-IMG-398 (32- and 16-bit point variants, PolyDraw, arcs with the device-space arc direction, AngleArc, region fills) emits fills and strokes with the current pen, brush and fill mode; path brackets accumulate device-space figures and implement Fill/Stroke/StrokeAndFill/Flatten/Widen/SelectClip/AbortPath per spec §6.7.4.
- Tests: tests/PowerSharp.Imaging.Tests/Metafiles/EmfDrawingTests.cs with one fixture per record and arc-direction cases under mirrored transforms, compared with golden snapshots.

#### T14.05.04 — Clipping and regions

- Status: done
- Estimate: M
- Depends on: T14.05.03
- Spec: FR-IMG-400
- Files: src/PowerSharp.Imaging/Metafiles/ClipRegion.cs, src/PowerSharp.Imaging/Metafiles/RegionData.cs
- Done when: IntersectClipRect, ExcludeClipRect, OffsetClipRgn, ExtSelectClipRgn (AND, OR, XOR, DIFF, COPY with empty-region reset), SelectClipPath and SetMetaRgn produce the clips of spec §6.7.5: intersections as nested clips, differences as even-odd complements, OR and XOR as soft-mask layers (no dependency on `PathGeometry` union), rectangle-only regions by exact rectangle arithmetic, restored by RestoreDC.
- Tests: tests/PowerSharp.Imaging.Tests/Metafiles/ClipRegionTests.cs rasterizes each combination with a reference rasterizer fake and compares coverage masks with analytically computed regions.

#### T14.05.05 — Text records through the layout engine

- Status: done
- Estimate: L
- Depends on: T14.05.01
- Spec: FR-IMG-401, RR-IMG-004
- Files: src/PowerSharp.Imaging/Metafiles/MetafileText.cs, src/PowerSharp.Imaging/Metafiles/LogFontResolver.cs, src/PowerSharp.Imaging/Metafiles/CharsetEncoding.cs
- Done when: ExtTextOutW/A, PolyTextOutW/A and SmallTextOut become glyph runs per spec §6.7.6: LOGFONT height, width, weight, italic, escapement and charset resolved through the chapter 12 font provider with substitution, ANSI code pages from `System.Text.Encoding.CodePages`, symbol-font PUA mapping, glyph-index mode, shaping with dx/ETO_PDY placement, alignment and update-CP, opaque and clipped rectangles, RTL reading, and underline/strikeout paths.
- Tests: tests/PowerSharp.Imaging.Tests/Metafiles/MetafileTextTests.cs covers each alignment, dx arrays, Wingdings PUA mapping, Shift-JIS text and an Arabic string, checking glyph positions and cluster maps.

#### T14.05.06 — Bitmap, alpha-blend, gradient and palette records

- Status: done
- Estimate: M
- Depends on: T14.05.03
- Spec: FR-IMG-402..405, FR-IMG-408, RR-IMG-009
- Files: src/PowerSharp.Imaging/Metafiles/Emf/EmfBitmaps.cs, src/PowerSharp.Imaging/Metafiles/RasterOperations.cs, src/PowerSharp.Imaging/Metafiles/GouraudTriangles.cs, src/PowerSharp.Imaging/Metafiles/LogicalPalette.cs
- Done when: BitBlt, StretchBlt, StretchDIBits, SetDIBitsToDevice, MaskBlt, PlgBlt, AlphaBlend and TransparentBlt decode DIBs (RGB and palette colours) into content-hashed image resources mapped with the ROP3 table of spec §6.7.7 and stretch modes; GRADIENTFILL rectangles become linear gradients and triangles Gouraud-shaded images; palette records maintain the logical palette; ROP2 modes follow FR-IMG-408.
- Tests: tests/PowerSharp.Imaging.Tests/Metafiles/EmfBitmapTests.cs with fixtures per ROP, premultiplied and constant-alpha blends, a transparent-key blit and both gradient modes.

#### T14.05.07 — EMF+ playback and dual-mode handling

- Status: done
- Estimate: L
- Depends on: T14.05.04, T14.05.05, T14.05.06
- Spec: FR-IMG-406, FR-IMG-450..457, FR-IMG-459..462, RR-IMG-030, RR-IMG-032
- Files: src/PowerSharp.Imaging/Metafiles/EmfPlus/EmfPlusReader.cs, src/PowerSharp.Imaging/Metafiles/EmfPlus/EmfPlusObjects.cs, src/PowerSharp.Imaging/Metafiles/EmfPlus/EmfPlusPlayer.cs, src/PowerSharp.Imaging/Metafiles/EmfPlus/EmfPlusPaints.cs, src/PowerSharp.Imaging/Metafiles/Emf/EmfComments.cs
- Done when: EMF+ records are read from comments with continued objects assembled; with an EmfPlusHeader, EMF+ renders and EMF drawing records are skipped except after EmfPlusGetDC; a fatal EMF+ failure replays the EMF records with PS1418; brushes (solid, 53 team-authored hatch tiles, texture, linear and single-colour path gradients per §6.8.2), pens, paths (float, compressed, relative), images (raw, compressed, nested metafiles up to `MaxMetafileNesting`), the drawing records of FR-IMG-457 with cardinal splines (§6.8.3) and DrawDriverString, transforms, state, clipping with all combine modes and property records work; MULTIFORMATS and WINDOWS_METAFILE comments render their embedded metafile.
- Tests: tests/PowerSharp.Imaging.Tests/Metafiles/EmfPlus/EmfPlusTests.cs with the dual corpus (TR-IMG-011), a corrupted EMF+ object forcing fallback, and snapshots of each brush and pen kind.

#### T14.05.08 — WMF interpreter

- Status: done
- Estimate: M
- Depends on: T14.05.02, T14.05.05
- Spec: FR-IMG-480..484
- Files: src/PowerSharp.Imaging/Metafiles/Wmf/WmfReader.cs, src/PowerSharp.Imaging/Metafiles/Wmf/WmfPlayer.cs
- Done when: Placeable and standard headers are read (checksum mismatch tolerated with a diagnostic), records are validated by word size and played through the shared device context with 16-bit coordinates and lowest-free-slot object allocation, the records of FR-IMG-483 work, and an embedded ESCAPE_ENHANCED_METAFILE EMF is rendered instead of the WMF records.
- Tests: tests/PowerSharp.Imaging.Tests/Metafiles/Wmf/WmfTests.cs with the WMF corpus, object-slot reuse fixtures and a WMF carrying an embedded EMF.

### S14.06 — SVG interpreter

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S03.02, S03.03, S03.04, S03.05, S03.06, S05.04, S14.02
- Spec: FR-IMG-500..515, FR-IMG-518..520, FR-IMG-522..526, RR-IMG-010..013, RR-IMG-042
- Story: As a document-generation developer, I want SVG pictures interpreted safely into display lists with the SVG 1.1 static feature set and common SVG 2 input features, so that icons and diagrams render sharply at any size.
- Acceptance criteria:
  1. The static W3C SVG 1.1 suite subset and the icon corpus reach SSIM ≥ 0.98 against browser references (TR-IMG-012).
  2. Entity bombs, `use` bombs, external entities and references, deep nesting and reference cycles stop within the limits (TR-IMG-013).
  3. No network or file access happens except through the resolver.

#### T14.06.01 — Secure loading, SVGZ and the element tree

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-500..501, FR-IMG-523, FR-IMG-525
- Files: src/PowerSharp.Imaging/Svg/SvgDocument.cs, src/PowerSharp.Imaging/Svg/SvgLoader.cs, src/PowerSharp.Imaging/Svg/SvgElement.cs, src/PowerSharp.Imaging/Svg/SvgLimits.cs
- Done when: Documents load through `XmlReader` with `DtdProcessing.Parse`, null resolver, `MaxSvgEntityCharacters` and a size limit; SVGZ inflates; elements are recognized by SVG-namespace local name (missing root namespace accepted with PS1410, foreign namespaces skipped); scripts, events, animation, `foreignObject` (PS1410 once), `cursor`, `view` and SVG fonts are dropped; `href` without namespace takes precedence over `xlink:href`; IDs map first occurrence wins.
- Tests: tests/PowerSharp.Imaging.Tests/Svg/SvgLoaderTests.cs with entity bomb, external entity, Illustrator-style internal entities, SVGZ and duplicate-ID fixtures.

#### T14.06.02 — CSS subset parser and cascade

- Status: done
- Estimate: M
- Depends on: T14.06.01
- Spec: FR-IMG-503, FR-IMG-510
- Files: src/PowerSharp.Imaging/Svg/Css/CssParser.cs, src/PowerSharp.Imaging/Svg/Css/SelectorMatcher.cs, src/PowerSharp.Imaging/Svg/Css/Cascade.cs, src/PowerSharp.Imaging/Svg/Css/CssColor.cs
- Done when: `style` elements and attributes parse; the selectors of spec §6.9.2 match; specificity, `!important`, presentation-attribute precedence, inheritance per the SVG 1.1 property index and `inherit` follow §6.9.2; colours parse CSS Color 4 syntax (named, 3/4/6/8-digit hex, `rgb`, `rgba`, `hsl`, `hsla`, `transparent`, `currentColor`).
- Tests: tests/PowerSharp.Imaging.Tests/Svg/CssCascadeTests.cs with table-driven specificity, cascade-order and inheritance cases and colour parsing cases.

#### T14.06.03 — Units, viewports and transforms

- Status: done
- Estimate: S
- Depends on: T14.06.02
- Spec: FR-IMG-502, FR-IMG-504..506
- Files: src/PowerSharp.Imaging/Svg/SvgUnits.cs, src/PowerSharp.Imaging/Svg/SvgViewport.cs, src/PowerSharp.Imaging/Svg/SvgTransformParser.cs
- Done when: Lengths resolve per spec §6.9.3, `viewBox`/`preserveAspectRatio` produce the §6.9.4 transform for `svg`, `symbol`, `image`, `marker` and `pattern`, nested viewports clip unless `overflow` is visible, and transform lists (including `transform-origin`) parse.
- Tests: tests/PowerSharp.Imaging.Tests/Svg/SvgViewportTests.cs asserts matrices for all alignments with meet and slice, percentage resolution and malformed transform lists.

#### T14.06.04 — Shapes, path grammar and arcs

- Status: done
- Estimate: M
- Depends on: T14.06.03
- Spec: FR-IMG-507..508
- Files: src/PowerSharp.Imaging/Svg/SvgShapes.cs, src/PowerSharp.Imaging/Svg/SvgPathParser.cs, src/PowerSharp.Imaging/Svg/SvgArc.cs
- Done when: `rect` (rx/ry rules), `circle`, `ellipse`, `line`, `polyline`, `polygon` and `path` produce geometry, zero or negative sizes disable rendering, path data follows the §8.3.9 grammar with compact numbers and flags, errors render the valid prefix with PS1410, and arcs convert per §F.6 into cubic segments of at most 90°.
- Tests: tests/PowerSharp.Imaging.Tests/Svg/SvgPathTests.cs with grammar edge cases (`M0,0L.5.5`, `a1 1 0 00 1 1`), error prefixes and arc conversion error under 0.03% of the radius.

#### T14.06.05 — Painting, opacity, blend modes and SVG 2 painting features

- Status: done
- Estimate: M
- Depends on: T14.06.04
- Spec: FR-IMG-509..510, FR-IMG-524, FR-IMG-526, RR-IMG-010
- Files: src/PowerSharp.Imaging/Svg/SvgPainter.cs, src/PowerSharp.Imaging/Svg/SvgRenderTree.cs
- Done when: Fill and stroke properties follow SVG 1.1 defaults (dash normalization, opacity folding into paint alpha for single-paint elements, layers otherwise), `mix-blend-mode` and `isolation` create layers, `paint-order` reorders fill, stroke and markers, `non-scaling-stroke` strokes in viewport space, and groups become layers only when needed.
- Tests: tests/PowerSharp.Imaging.Tests/Svg/SvgPaintTests.cs with display-list snapshots for each property and paint-order permutation.

#### T14.06.06 — Gradients and patterns

- Status: done
- Estimate: M
- Depends on: T14.06.05
- Spec: FR-IMG-511..512, RR-IMG-011
- Files: src/PowerSharp.Imaging/Svg/SvgGradients.cs, src/PowerSharp.Imaging/Svg/SvgPatterns.cs, src/PowerSharp.Imaging/Svg/SvgHrefChain.cs
- Done when: Linear and radial gradients support units, transforms, spread methods, stop clamping and monotonic correction, `fr`, focal correction (§6.9.7) and `href` inheritance with cycle detection (PS1411); zero-size bounding boxes give `none`; patterns produce tile sub-lists with units, viewBox, transform and inheritance; `linearRGB` interpolation maps to `LinearSrgb`.
- Tests: tests/PowerSharp.Imaging.Tests/Svg/SvgGradientTests.cs covers inheritance chains, cycles and every spread method against browser-rendered goldens.

#### T14.06.07 — Clipping and masking

- Status: done
- Estimate: M
- Depends on: T14.06.05
- Spec: FR-IMG-513..514
- Files: src/PowerSharp.Imaging/Svg/SvgClipping.cs, src/PowerSharp.Imaging/Svg/SvgMasking.cs
- Done when: `clipPath` (units, `clip-rule`, child transforms, `use` children, nested `clip-path`, text) and `mask` (units, region, luminance with the §6.9.8 coefficients, `mask-type: alpha`) map to clips and soft masks per §6.9.8, combining several clip children into one path only for rectangles or disjoint bounds and into a soft mask otherwise.
- Tests: tests/PowerSharp.Imaging.Tests/Svg/SvgClipMaskTests.cs with overlapping clip children, text clips and luminance and alpha masks compared with goldens.

#### T14.06.08 — use, symbol, switch and image

- Status: done
- Estimate: M
- Depends on: T14.06.03
- Spec: FR-IMG-502, FR-IMG-518..520, FR-IMG-522, RR-IMG-012..013, RR-IMG-042
- Files: src/PowerSharp.Imaging/Svg/SvgUse.cs, src/PowerSharp.Imaging/Svg/SvgSwitch.cs, src/PowerSharp.Imaging/Svg/SvgImageElement.cs
- Done when: `use` instantiates targets with the `use` element as inheritance parent, sizes `symbol` and `svg` targets, rejects cycles (PS1411) and counts against `MaxSvgUseExpansions`; `switch` evaluates `requiredFeatures`, `requiredExtensions` and `systemLanguage`; `image` renders base64 and percent-encoded data URIs of raster formats and SVG, other references only through the resolver (PS1412 otherwise), nested up to `MaxMetafileNesting`; a fatal error before content falls back to the reference's raster fallback.
- Tests: tests/PowerSharp.Imaging.Tests/Svg/SvgUseImageTests.cs with a `use` bomb, a cycle, language switches and data-URI images.

### S14.07 — Image header sniffing

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S04.02
- Spec: FR-IMG-170..176, IR-IMG-002, NFR-IMG-008
- Story: As a document-core developer, I want to identify image formats, sizes and DPI from headers without decoding, so that the core can add and describe images without a dependency on the imaging package.
- Acceptance criteria:
  1. Every signature of spec §6.6 is detected from at most 64 bytes (SVG 64 KiB).
  2. `TryIdentify` returns size, DPI, depth, colour type, alpha, frames, orientation, ICC and HDR flags from bounded reads.
  3. Malformed inputs never throw, and span inputs allocate only the result.

#### T14.07.01 — Format detection and content types

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-IMG-170, FR-IMG-175..176, IR-IMG-002
- Files: src/PowerSharp.Primitives/Imaging/ImageFormat.cs, src/PowerSharp.Primitives/Imaging/ImageSniffer.cs, src/PowerSharp.Primitives/Imaging/ImageContentTypes.cs
- Done when: `DetectFormat` recognizes the 18 formats of the `ImageFormat` enum by the signatures of spec §6.6 and `GetContentType`/`GetFileExtension` return the FR-IMG-175 tables.
- Tests: tests/PowerSharp.Primitives.Tests/Imaging/FormatDetectionTests.cs with a signature fixture per format, near-miss signatures and empty input.

#### T14.07.02 — Raster header readers

- Status: done
- Estimate: M
- Depends on: T14.07.01
- Spec: FR-IMG-171..172
- Files: src/PowerSharp.Primitives/Imaging/ImageInfo.cs, src/PowerSharp.Primitives/Imaging/Sniffers/PngSniffer.cs, src/PowerSharp.Primitives/Imaging/Sniffers/JpegSniffer.cs, src/PowerSharp.Primitives/Imaging/Sniffers/GifSniffer.cs, src/PowerSharp.Primitives/Imaging/Sniffers/BmpSniffer.cs, src/PowerSharp.Primitives/Imaging/Sniffers/TiffSniffer.cs, src/PowerSharp.Primitives/Imaging/Sniffers/IconSniffer.cs, src/PowerSharp.Primitives/Imaging/Sniffers/WebPSniffer.cs, src/PowerSharp.Primitives/Imaging/Sniffers/IsoBmffSniffer.cs
- Done when: Each reader fills `ImageInfo` from headers only: PNG IHDR/pHYs/acTL/cICP, JPEG SOFn reached by skipping segments by length (seeking streams, 16 MiB cap) with density, Exif orientation and ICC presence, GIF screen and frame count by skipping sub-blocks (capped by `MaxImageFrames`), BMP header fields, TIFF first IFD and page count (capped by `MaxTiffPages`), ICO largest entry, WebP chunk headers, AVIF/HEIC `ispe`, JPEG XL size header.
- Tests: tests/PowerSharp.Primitives.Tests/Imaging/RasterSnifferTests.cs compares `ImageInfo` with decoder results on the codec corpora and asserts read-byte counts on a counting stream.

#### T14.07.03 — Vector header readers

- Status: done
- Estimate: S
- Depends on: T14.07.01
- Spec: FR-IMG-171, FR-IMG-173..174
- Files: src/PowerSharp.Primitives/Imaging/Sniffers/EmfSniffer.cs, src/PowerSharp.Primitives/Imaging/Sniffers/WmfSniffer.cs, src/PowerSharp.Primitives/Imaging/Sniffers/SvgSniffer.cs
- Done when: EMF bounds, frame and device size, WMF placeable boxes and units, and SVG `width`/`height`/`viewBox` (after BOM, declaration, comments, PIs and DOCTYPE; SVGZ inflated to at most 64 KiB) give `VectorSizePoints` by spec §6.1.7–6.1.9.
- Tests: tests/PowerSharp.Primitives.Tests/Imaging/VectorSnifferTests.cs with EMF, placeable and standard WMF, SVG with each size form and SVGZ.

#### T14.07.04 — Robustness and allocation checks

- Status: done
- Estimate: S
- Depends on: T14.07.02, T14.07.03
- Spec: FR-IMG-176, NFR-IMG-008
- Files: src/PowerSharp.Primitives/Imaging/Sniffers/SniffReader.cs, benchmarks/PowerSharp.Benchmarks/Imaging/SniffBenchmarks.cs
- Done when: All readers use a bounds-checked span reader, return false for malformed data, and allocate only the `ImageInfo`; a sniff takes under 20 µs per image.
- Tests: tests/PowerSharp.Primitives.Tests/Imaging/SnifferRobustnessTests.cs runs truncated and mutated corpus prefixes asserting no exceptions, and an allocation test with `GC.GetAllocatedBytesForCurrentThread`.

### S14.08 — Picture effective values and placeholders

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S14.01, S07.02, S01.06
- Spec: FR-IMG-150..154, FR-IMG-005..006, FR-IMG-150, FR-IMG-152
- Story: As a rendering developer, I want effective picture values resolved through the placeholder chain, so that placeholder pictures render at the layout's position and geometry.
- Acceptance criteria:
  1. A slide picture without `a:xfrm` or geometry inherits them from the layout, then the master placeholder.
  2. Picture-specific properties never inherit.
  3. Every effective value reports its source level.

#### T14.08.01 — EffectivePicture and transform/geometry chains

- Status: done
- Estimate: M
- Depends on: T10.26.01
- Spec: FR-IMG-150..153
- Files: src/PowerSharp/Pictures/EffectivePicture.cs, src/PowerSharp/Pictures/EffectivePictureResolver.cs
- Done when: `GetEffective()` returns image, crop, fill mode, geometry, transform, outline and effects, with transform and geometry resolved slide → layout → master placeholder and the zero-size fallback reporting PS1415, and picture-specific groups resolved from the slide only, each with its `SourceLevel`.
- Tests: tests/PowerSharp.Tests/Pictures/EffectivePictureTests.cs with three-level placeholder fixtures (circular picture placeholder geometry, missing xfrm) asserting values and source levels.

#### T14.08.02 — Natural size and effective resolution

- Status: done
- Estimate: S
- Depends on: T14.08.01
- Spec: FR-IMG-005..006, FR-IMG-150
- Files: src/PowerSharp/Pictures/NaturalSize.cs, src/PowerSharp/Pictures/EffectiveResolution.cs
- Done when: Natural sizes follow spec §6.1 for every format from `ImageInfo`, and effective PPI and distortion follow §6.1 (fill rectangle and tile cases included).
- Tests: tests/PowerSharp.Tests/Pictures/NaturalSizeTests.cs is table-driven over formats, DPI edge cases (missing, one axis, out of range) and crops.

#### T14.08.03 — Empty picture placeholders as targets

- Status: done
- Estimate: S
- Depends on: T14.08.01
- Spec: FR-IMG-154
- Files: src/PowerSharp/Pictures/PicturePlaceholders.cs
- Done when: Empty `ph type="pic"` placeholders on slides, layouts and masters are found by the picture APIs with their prompt text and inherited bounds.
- Tests: tests/PowerSharp.Tests/Pictures/PicturePlaceholderTests.cs locates placeholders in a template deck and asserts bounds and prompts.

#### T14.08.04 — Inherited outline and effects of pictures

- Status: done
- Estimate: S
- Depends on: T14.08.01, T10.05.03, T10.05.04, T10.05.05
- Spec: FR-IMG-150, FR-IMG-152
- Files: src/PowerSharp/Pictures/EffectivePictureResolver.cs
- Done when: `Outline` and `Effects` of `EffectivePicture` resolve through the placeholder chain, the style reference and the theme as section 6.3 says, each with its source level.
- Tests: tests/PowerSharp.Tests/Pictures/EffectivePictureTests.cs has three-level placeholders and a style reference; the case that pins the values of the picture alone is replaced.

### S14.09 — Picture editing operations

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S14.08, S09.01
- Spec: FR-IMG-110..121
- Story: As a document-generation developer, I want to add, replace, crop, fit and resize pictures with PowerPoint's semantics, so that generated decks place images exactly.
- Acceptance criteria:
  1. Crop, fit, aspect, reset and relative-scale computations match spec §6.4.1–6.4.2 exactly (TR-IMG-015).
  2. Inserting into picture placeholders crops to fill; content placeholders contain.
  3. Every editing method is one version increment and undoable.

#### T14.09.01 — Crop math

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-IMG-110..112, TR-IMG-015
- Files: src/PowerSharp/Pictures/CropMath.cs, src/PowerSharp/Pictures/PictureFrame.Crop.cs
- Done when: `SetCrop` validates sums below 1 and values from −1; `CropToFill` and `CropToFit` follow spec §6.4.1–6.4.2 with rounding to 1/100,000 and zero fill-rectangle insets.
- Tests: tests/PowerSharp.Tests/Pictures/CropMathTests.cs with table-driven exact expectations for wide, tall and square images and focal points at the edges.

#### T14.09.02 — Aspect crop, crop to shape and reset

- Status: done
- Estimate: S
- Depends on: T14.09.01
- Spec: FR-IMG-113..115
- Files: src/PowerSharp/Pictures/PictureFrame.Shape.cs
- Done when: `CropToAspectRatio` resizes about the centre keeping width (or height) and crops to fill; `CropToShape` replaces the geometry with a preset and keeps the crop; `ResetCrop` and the four `ResetSize` modes work, `NaturalSizeFitToSlide` scaling down uniformly.
- Tests: tests/PowerSharp.Tests/Pictures/PictureShapeTests.cs asserts frames and crops for each mode.

#### T14.09.03 — Relative scale and replace image

- Status: done
- Estimate: S
- Depends on: T14.09.01
- Spec: FR-IMG-116..117
- Files: src/PowerSharp/Pictures/PictureFrame.Replace.cs
- Done when: `SetRelativeScale` keeps the top-left corner; `ReplaceImage` keeps bounds, geometry, outline and effects with `Cover` (recropped around the focal point), `KeepCrop` and `Stretch`.
- Tests: tests/PowerSharp.Tests/Pictures/ReplaceImageTests.cs with images of different aspect ratios in each mode.

#### T14.09.04 — AddPicture with fit modes

- Status: done
- Estimate: M
- Depends on: T14.09.02
- Spec: FR-IMG-118, FR-IMG-121
- Files: src/PowerSharp/Shapes/ShapeCollection.Pictures.cs, src/PowerSharp/Pictures/AddPictureOptions.cs
- Done when: `AddPicture` implements `Natural` (fit to slide, centred when no bounds), `Contain`, `Cover` and `Stretch`, applies `AddPictureOptions.Orientation` for oriented JPEGs (`BakeIntoFrame` default, spec §6.4.9), and records one change.
- Tests: tests/PowerSharp.Tests/Pictures/AddPictureTests.cs covers each fit mode, an oversized image, an Exif orientation 6 photo in each orientation mode and the version increment.

#### T14.09.05 — Placeholder insertion

- Status: done
- Estimate: M
- Depends on: T14.09.04
- Spec: FR-IMG-119, FR-IMG-121
- Files: src/PowerSharp/Pictures/PlaceholderInsertion.cs
- Done when: Inserting into an empty picture placeholder replaces the `p:sp` with a `p:pic` keeping placeholder reference, ID and name, inheriting bounds and geometry, cropped to fill around the centre; content and body placeholders contain the image.
- Tests: tests/PowerSharp.Tests/Pictures/PlaceholderInsertionTests.cs saves the result and checks the XML against PowerPoint-authored references.

#### T14.09.06 — History integration

- Status: done
- Estimate: XS
- Depends on: T14.09.03, T14.09.05
- Spec: FR-IMG-121
- Files: src/PowerSharp/Pictures/PictureChangeRecords.cs
- Done when: Every editing method produces one change record that History undoes and redoes exactly.
- Tests: tests/PowerSharp.Tests/Pictures/PictureHistoryTests.cs applies, undoes and redoes each method and compares serialized slides.

### S14.10 — Image collection management, import and linked images

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S14.01, S05.04
- Spec: FR-IMG-040, FR-IMG-047..050, FR-IMG-052, FR-IMG-071..072, FR-IMG-074..075, FR-IMG-047, FR-IMG-049, FR-TXT-063
- Story: As a content-processing developer, I want to list, extract, replace and import images across decks and to control linked pictures, so that I can audit and reuse pictures without duplicates and nothing is fetched behind my back.
- Acceptance criteria:
  1. `Presentation.Images` order is deterministic and stable across saves.
  2. Extraction returns the stored bytes exactly.
  3. Cloning slides into another deck reuses identical images.
  4. Loading never resolves links, and `EmbedLinkedImages` embeds through the given resolver and reports failures per image (render-time resolution is T24.05.05).

#### T14.10.01 — Deterministic ordering and usage tracking

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-IMG-040, FR-IMG-047
- Files: src/PowerSharp/Pictures/ImageUsageTracker.cs
- Done when: Images are ordered by first reference in the document order of FR-IMG-040, and usages are updated on every insert, delete, move and clone of image-bearing nodes and preserved payloads.
- Tests: tests/PowerSharp.Tests/Pictures/ImageOrderTests.cs reorders slides and asserts the new order and usage lists.

#### T14.10.02 — Extraction and replacement APIs

- Status: done
- Estimate: S
- Depends on: T14.10.01
- Spec: FR-IMG-048..050
- Files: src/PowerSharp/Pictures/ImageCollection.Maintenance.cs
- Done when: `OpenRead`/`ReadAllBytes` return stored bytes, `Remove` refuses used images, `RemoveUnused` counts removals, and `ReplaceEverywhere` retargets all usages in one change.
- Tests: tests/PowerSharp.Tests/Pictures/ImageMaintenanceTests.cs hashes extracted bytes against source parts and checks replacement across fills, bullets and backgrounds.

#### T14.10.03 — Cross-presentation import

- Status: done
- Estimate: S
- Depends on: T14.10.01
- Spec: FR-IMG-052
- Files: src/PowerSharp/Pictures/ImageImporter.cs
- Done when: The 01 §6.1 importer copies referenced images by `BlobId`, reusing images already present and remapping `ImageReference` handles in copied `Blip` records and preserved payloads.
- Tests: tests/PowerSharp.Tests/Pictures/ImageImportTests.cs clones slides between decks sharing an image and asserts one stored copy and correct references after save and reload.

#### T14.10.04 — Link editing

- Status: done
- Estimate: S
- Priority: P1
- Depends on: T14.10.01
- Spec: FR-IMG-072, FR-IMG-075
- Files: src/PowerSharp/Pictures/PictureFrame.Links.cs
- Done when: `SetLink` sets or clears `Blip.Link` without touching `Blip.Image`, preserving relative targets verbatim.
- Tests: tests/PowerSharp.Tests/Pictures/LinkEditingTests.cs round-trips relative, `file:` and `https:` links.

#### T14.10.05 — Embedding linked images

- Status: done
- Estimate: M
- Priority: P1
- Depends on: T14.10.04
- Spec: FR-IMG-071, FR-IMG-074
- Files: src/PowerSharp/Pictures/LinkedImageEmbedder.cs
- Done when: `EmbedLinkedImage` and `EmbedLinkedImages` resolve through the chapter 05 resolver with the presentation location as base URI, sniff and add the bytes, set `Blip.Image`, keep or clear the link, and return per-image results with PS1405 for failures.
- Tests: tests/PowerSharp.Tests/Pictures/LinkedImageEmbedderTests.cs with a fake resolver (success, denial, not found) and `keepLink` both ways.

#### T14.10.06 — Bullet images in the image usages

- Status: done
- Estimate: S
- Depends on: T14.10.01, T11.29.01
- Spec: FR-IMG-047, FR-IMG-049, FR-TXT-063
- Files: src/PowerSharp/Pictures/ImageUsageTracker.cs, src/PowerSharp/Pictures/ImageUsageKind.cs, src/PowerSharp/RichText/BulletImages.cs
- Done when: Images of picture bullets in shapes, placeholders, table cells, master text styles and the default text style are listed as usages, are replaced by `ReplaceEverywhere`, and are never removed as unused.
- Tests: tests/PowerSharp.Tests/Pictures/BulletImageUsageTests.cs has a case for each owner, with replacing, removing and undo.

### S14.11 — Later-priority decoders (AVIF, JPEG XL, HEIC, JPEG XR, PICT)

- Status: todo
- Milestone: M7
- Priority: P3
- Depends on: S14.02, S14.14
- Spec: FR-IMG-382, FR-IMG-384
- Story: As a content-processing developer, I want newer and legacy image formats decoded when they appear, so that pictures from cameras, browsers and old Mac files show instead of placeholders.
- Acceptance criteria:
  1. AVIF 1.1, JPEG XL and HEIC stills decode with HDR content tone-mapped to SDR.
  2. JPEG XR (HD Photo) originals of `a14:imgLayer` and PICT blips decode or keep rendering as placeholders with PS1404.
  3. Every new decoder is fuzzed and bounded by the image limits.

#### T14.11.01 — AVIF decoder

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-IMG-382
- Files: src/PowerSharp.Imaging/Codecs/Avif/AvifDecoder.cs, src/PowerSharp.Imaging/Codecs/Avif/Av1IntraDecoder.cs, src/PowerSharp.Imaging/Codecs/IsoBmff/IsoBmffReader.cs
- Done when: Still AVIF images (ISO BMFF items, `ispe`, `colr`, `pixi`, alpha auxiliary images) decode through an AV1 intra-frame decoder, `nclx` HDR transfer functions tone-map with FR-IMG-220 semantics, and unsupported AV1 tools report PS1404.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Avif/AvifDecoderTests.cs with conformance stills (8- and 10-bit, alpha, HDR PQ) compared to reference decodes within 2/255.

#### T14.11.02 — JPEG XL decoder

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-IMG-382
- Files: src/PowerSharp.Imaging/Codecs/JpegXl/JxlDecoder.cs, src/PowerSharp.Imaging/Codecs/JpegXl/JxlModular.cs, src/PowerSharp.Imaging/Codecs/JpegXl/JxlVarDct.cs
- Done when: JPEG XL codestreams and containers (ISO/IEC 18181-1:2024) decode in modular and VarDCT modes, including losslessly recompressed JPEGs, with HDR tone mapping.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/JpegXl/JxlDecoderTests.cs with conformance samples compared to reference decodes.

#### T14.11.03 — HEIC decoder

- Status: todo
- Estimate: L
- Depends on: T14.11.01
- Spec: FR-IMG-382
- Files: src/PowerSharp.Imaging/Codecs/Heic/HeicDecoder.cs, src/PowerSharp.Imaging/Codecs/Heic/HevcIntraDecoder.cs
- Done when: HEIF still images with HEVC intra coding (grid items, alpha, `irot`/`imir` transforms) decode, with transforms applied as metadata like Exif orientation.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Heic/HeicDecoderTests.cs with phone-camera samples created by the team and grid-tiled images.

#### T14.11.04 — JPEG XR decoder

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-IMG-384
- Files: src/PowerSharp.Imaging/Codecs/JpegXr/JpegXrDecoder.cs
- Done when: JPEG XR images decode (all tiles and bands). It needs the tables of ITU-T T.832.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/JpegXr/JpegXrTests.cs with `a14:imgLayer` originals from team-made decks.

#### T14.11.05 — PICT interpreter

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-384
- Files: src/PowerSharp.Imaging/Codecs/Pict/PictInterpreter.cs
- Done when: PICT version 2 pictures interpret their common opcodes (rectangles, polygons, text, PackBits bitmaps, embedded JPEG QuickTime opcodes) into sub-lists; other opcodes report PS1404.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Pict/PictTests.cs with PICT blips from PPT files.

### S14.12 — Pixel formats, conversions and resampling kernels

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S14.02
- Spec: FR-IMG-580..584, FR-IMG-597, NFR-IMG-005, NFR-IMG-015
- Story: As a rendering developer, I want exact, SIMD-accelerated pixel conversions and resampling that give identical bytes on every machine, so that thumbnails, materialized images and compression are fast and deterministic.
- Acceptance criteria:
  1. Conversions and resampling follow spec §6.11.1–6.11.2 exactly, with scalar and SIMD paths byte-identical (TR-IMG-018).
  2. Lanczos3 4K → 1080p takes under 25 ms with `Vector256`.
  3. Colour-vision-deficiency simulation is available for vision renders.

#### T14.12.01 — Pixel-format conversions and premultiplication

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-580, FR-IMG-584
- Files: src/PowerSharp.Imaging/Processing/PixelConverter.cs, src/PowerSharp.Imaging/Processing/Premultiply.cs, src/PowerSharp.Imaging/Processing/AlphaFlatten.cs
- Done when: Every `PixelFormat` pair converts with the integer formulas of spec §6.11.1 (BT.601 gray, div255 premultiply, rounded unpremultiply, 16/8-bit scaling, naive CMYK, palette lookup), and flattening composites onto a background with source-over in gamma-encoded sRGB.
- Tests: tests/PowerSharp.Imaging.Tests/Processing/PixelConverterTests.cs is exhaustive over all 8-bit values for premultiply round trips and table-driven for each format pair.

#### T14.12.02 — Crop, orientation, rotation and flips

- Status: done
- Estimate: S
- Depends on: T14.12.01
- Spec: FR-IMG-583
- Files: src/PowerSharp.Imaging/Processing/Geometry.cs
- Done when: `Crop`, `Orient` (eight Exif orientations), right-angle rotations and flips are lossless and allocate only the result.
- Tests: tests/PowerSharp.Imaging.Tests/Processing/OrientationTests.cs uses the eight-orientation fixture set (TR-IMG-004) and compares with upright goldens.

#### T14.12.03 — Separable resampling with fixed-point weights

- Status: done
- Estimate: M
- Depends on: T14.12.01
- Spec: FR-IMG-581
- Files: src/PowerSharp.Imaging/Processing/Resampler.cs, src/PowerSharp.Imaging/Processing/ResampleKernels.cs, src/PowerSharp.Imaging/Processing/ContributionTable.cs
- Done when: Nearest, Box, Triangle, Catmull–Rom, Mitchell–Netravali and Lanczos3 build contribution tables per spec §6.11.2 (support widened when downsampling, 14-bit weights summing to 16,384, edge clamping), run horizontally into 16-bit intermediates then vertically, on premultiplied data.
- Tests: tests/PowerSharp.Imaging.Tests/Processing/ResamplerTests.cs checks weight sums, identity at scale 1, constant-image preservation, and golden outputs for each filter on a test chart.

#### T14.12.04 — SIMD kernels and equivalence harness

- Status: done
- Estimate: M
- Depends on: T14.12.03
- Spec: FR-IMG-582, NFR-IMG-005, TR-IMG-018
- Files: src/PowerSharp.Imaging/Processing/Simd/ResampleSimd.cs, src/PowerSharp.Imaging/Processing/Simd/ConvertSimd.cs, src/PowerSharp.Imaging/Processing/Simd/SimdLevel.cs
- Done when: `Vector128`, `Vector256` and `Vector512` paths (selected by `IsHardwareAccelerated`) and `TensorPrimitives` bulk float conversions exist for conversions and resampling, and an internal switch forces each level so tests can compare outputs byte for byte with the scalar path.
- Tests: tests/PowerSharp.Imaging.Tests/Processing/SimdEquivalenceTests.cs forces each level on random images and asserts byte equality; a benchmark in benchmarks/PowerSharp.Benchmarks/Imaging/ResampleBenchmarks.cs checks NFR-IMG-005.

#### T14.12.05 — WebAssembly path

- Status: done
- Estimate: S
- Depends on: T14.12.04
- Spec: NFR-IMG-015
- Files: src/PowerSharp.Imaging/Processing/Simd/SimdLevel.cs
- Done when: On browser-wasm the kernels use `PackedSimd` when available and scalar otherwise, single-threaded, with identical results.
- Tests: tests/PowerSharp.Imaging.Tests/Processing/WasmPathTests.cs runs in the browser-wasm test host and compares hashes with the x64 outputs.

#### T14.12.06 — Colour-vision-deficiency simulation

- Status: done
- Estimate: S
- Priority: P1
- Depends on: T14.12.01
- Spec: FR-IMG-597
- Files: src/PowerSharp.Imaging/Processing/ColorVisionSimulator.cs
- Done when: `SimulateColorVision` applies the Machado, Oliveira and Fernandes (2009) matrices for protanopia, deuteranopia and tritanopia at a severity in [0, 1] (interpolating the published 0.1 steps) in linear sRGB through `DeterministicMath` transfer functions, and achromatopsia as BT.709 luminance.
- Tests: tests/PowerSharp.Imaging.Tests/Processing/ColorVisionTests.cs checks published reference colours per kind and severity and identity at severity 0.

### S14.13 — Quantization, dithering and thresholding kernels

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T14.12.03
- Spec: FR-IMG-590..595
- Story: As a raster-output developer, I want deterministic palette quantization, dithering and black-and-white thresholding, so that GIF, indexed PNG and 1-bit TIFF outputs look good and never vary between machines.
- Acceptance criteria:
  1. Wu quantization, fixed palettes, Floyd–Steinberg, Bayer and Otsu follow spec §6.11.3 exactly.
  2. Outputs are identical across RIDs and SIMD widths.

#### T14.13.01 — Wu quantizer

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-590
- Files: src/PowerSharp.Imaging/Processing/Quantization/WuQuantizer.cs, src/PowerSharp.Imaging/Processing/Quantization/IndexedImage.cs
- Done when: Cumulative moments over a 33×33×33 histogram split boxes by variance reduction to at most `MaxColors`, palette entries are box means in creation order, alpha is binarized at `AlphaThreshold` or kept per entry, and mapping uses nearest squared distance with ties to the lower index.
- Tests: tests/PowerSharp.Imaging.Tests/Processing/Quantization/WuQuantizerTests.cs checks images with at most N colours map losslessly, golden palettes for photos, and alpha handling in both modes.

#### T14.13.02 — Fixed palettes

- Status: done
- Estimate: XS
- Depends on: T14.13.01
- Spec: FR-IMG-591
- Files: src/PowerSharp.Imaging/Processing/Quantization/FixedPalette.cs
- Done when: Caller palettes and the 216-colour web palette plus 40 grays map by nearest Euclidean distance with ties to the lower index.
- Tests: tests/PowerSharp.Imaging.Tests/Processing/Quantization/FixedPaletteTests.cs asserts mappings of boundary colours.

#### T14.13.03 — Error diffusion and ordered dithering

- Status: done
- Estimate: S
- Depends on: T14.13.01
- Spec: FR-IMG-592..593
- Files: src/PowerSharp.Imaging/Processing/Dithering/FloydSteinberg.cs, src/PowerSharp.Imaging/Processing/Dithering/BayerDither.cs
- Done when: Floyd–Steinberg diffuses 7/16, 3/16, 5/16, 1/16 left to right on every row in 16-bit fixed point with clamping; Bayer uses the 8×8 matrix thresholds of FR-IMG-593 scaled to the palette step.
- Tests: tests/PowerSharp.Imaging.Tests/Processing/Dithering/DitherTests.cs with golden outputs for gradients and photos and mean-preservation checks.

#### T14.13.04 — Bilevel thresholding and Otsu

- Status: done
- Estimate: S
- Depends on: T14.13.03
- Spec: FR-IMG-594
- Files: src/PowerSharp.Imaging/Processing/Bilevel.cs
- Done when: `Threshold` produces 1-bit images by fixed luminance threshold, Otsu's threshold (ties to the lower value) or either dither reduced to two levels.
- Tests: tests/PowerSharp.Imaging.Tests/Processing/BilevelTests.cs checks Otsu thresholds on bimodal histograms and golden 1-bit outputs for each mode.

#### T14.13.05 — Determinism checks

- Status: done
- Estimate: XS
- Depends on: T14.13.04
- Spec: FR-IMG-595
- Files: tests/PowerSharp.Imaging.Tests/Processing/QuantizationDeterminismTests.cs
- Done when: Quantization, dithering and thresholding outputs are hashed under every forced SIMD level and in the cross-RID job, with no differences.
- Tests: tests/PowerSharp.Imaging.Tests/Processing/QuantizationDeterminismTests.cs asserts identical hashes per level and records them for the TR-IMG-021 cross-RID comparison.

### S14.14 — ICC colour management (matrix/TRC)

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S14.12
- Spec: FR-IMG-610..614, FR-IMG-616..622
- Story: As a PDF import and export developer, I want public ICC v2/v4 parsing and conversion to sRGB, so that embedded profiles in images and PDF `ICCBased` colour spaces render correctly and outputs can embed a proper sRGB profile.
- Acceptance criteria:
  1. `IccProfile` and `IccTransform` exist as public API with the members of spec §3.5.
  2. Matrix/TRC and gray profiles convert within ΔE2000 ≤ 1 of reference CMM values (TR-IMG-009).
  3. Invalid profiles never throw from `TryParse` and are ignored by decoders with PS1407.

#### T14.14.01 — Profile parser

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-610, FR-IMG-622
- Files: src/PowerSharp.Imaging/Color/IccProfile.cs, src/PowerSharp.Imaging/Color/IccTagReader.cs, src/PowerSharp.Imaging/Color/IccProfileException.cs
- Done when: Headers, the tag table and the `XYZ `, `curv`, `para`, `chad`, `desc`/`mluc` and `cprt` tags parse for v2 and v4 with bounds checks within `MaxIccProfileBytes`; `TryParse` never throws; colour space, connection space, component count, header intent, supported intents, description and ID are exposed.
- Tests: tests/PowerSharp.Imaging.Tests/Color/IccParserTests.cs with the profile corpus (TR-IMG-026 fields) and truncated or overlapping-tag profiles.

#### T14.14.02 — Curves and matrix/TRC transform

- Status: done
- Estimate: M
- Depends on: T14.14.01
- Spec: FR-IMG-611..612
- Files: src/PowerSharp.Imaging/Color/IccCurves.cs, src/PowerSharp.Imaging/Color/MatrixTrcTransform.cs, src/PowerSharp.Imaging/Color/Bradford.cs
- Done when: `curv` (identity, gamma, table) and `para` types 0–4 evaluate in float and tabulate to 4,096 entries; RGB matrix/TRC and gray TRC profiles convert through D50 with Bradford adaptation to sRGB per spec §6.12 with a fixed operation order and no fused multiply-add.
- Tests: tests/PowerSharp.Imaging.Tests/Color/MatrixTrcTests.cs compares converted colours with reference CMM values (ΔE2000 ≤ 1) and checks bit-identical results across SIMD levels.

#### T14.14.03 — sRGB detection and transform cache

- Status: done
- Estimate: S
- Depends on: T14.14.02
- Spec: FR-IMG-613..614
- Files: src/PowerSharp.Imaging/Color/SrgbDetector.cs, src/PowerSharp.Imaging/Color/IccTransformCache.cs
- Done when: Profiles within 0.5% of sRGB primaries, white point and TRC skip conversion (`IsIdentity`), and transforms are cached per session by profile ID or SHA-256 with thread-safe publication.
- Tests: tests/PowerSharp.Imaging.Tests/Color/SrgbDetectionTests.cs with common sRGB variants and near-misses, and a concurrency test building one transform once.

#### T14.14.04 — Public IccTransform API

- Status: done
- Estimate: M
- Depends on: T14.14.03
- Spec: FR-IMG-618..620
- Files: src/PowerSharp.Imaging/Color/IccTransform.cs, src/PowerSharp.Imaging/Color/IccRenderingIntent.cs
- Done when: `IccTransform.ToSrgb(profile, intent)` and `TryToSrgb` return transforms for supported profiles (gray and RGB matrix/TRC; LUT kinds after S14.29), `ConvertColor` maps components to `ColorF`, and `ConvertPixels`/`ConvertPixels16` convert interleaved buffers within 1/255 of `ConvertColor`; unsupported profiles raise `IccProfileException`.
- Tests: tests/PowerSharp.Imaging.Tests/Color/IccTransformApiTests.cs checks single colours, bulk conversions against single conversions, intent fallback and the unsupported-profile path.

#### T14.14.05 — Team-generated sRGB profiles

- Status: done
- Estimate: S
- Depends on: T14.14.01
- Spec: FR-IMG-621
- Files: src/PowerSharp.Imaging/Color/SrgbProfileBuilder.cs, src/PowerSharp.Imaging/Color/Resources/sRGB-v4.icc, src/PowerSharp.Imaging/Color/Resources/sRGB-v2.icc
- Done when: A build-time tool generates v4 and v2 sRGB profiles from the IEC 61966-2-1 primaries, white point and transfer function (with `chad`, profile ID, team copyright text), embedded as resources and exposed as `IccProfile.Srgb` and `SrgbV2`.
- Tests: tests/PowerSharp.Imaging.Tests/Color/SrgbProfileTests.cs parses both, checks identity conversion and verifies the profile IDs (MD5) and a byte hash of the generated files.

#### T14.14.06 — Decoder integration

- Status: done
- Estimate: S
- Depends on: T14.14.04
- Spec: FR-IMG-616..617
- Files: src/PowerSharp.Imaging/Color/DecoderColorManagement.cs
- Done when: PNG, JPEG, TIFF, BMP and WebP decoders convert through the profile when `ColorConversion.ToSrgb` is set, keep pixels and attach the profile with `KeepProfile`, and ignore invalid profiles with PS1407.
- Tests: tests/PowerSharp.Imaging.Tests/Color/DecoderColorTests.cs decodes images with Adobe RGB, Display P3 and broken profiles in each mode.

### S14.15 — Image materializer and image-effect kernels

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S14.02, S14.03, S14.04, S14.05, S14.06, S14.12, S14.14, S03.06
- Spec: FR-IMG-630..637, RR-IMG-020..023, RR-IMG-040..041, RR-IMG-043
- Story: As a backend developer, I want one materializer that decodes, crops, applies picture effects and resamples images at the size I need, so that every backend gets correct pixels once per size bucket.
- Acceptance criteria:
  1. `ImageMaterializer` implements `IImageMaterializer` with the steps and cache keys of spec §6.13.
  2. Every chapter 10 image effect has a kernel with the formulas of §6.13.3, visually checked against PowerPoint (TR-IMG-019).
  3. Undecodable images give the language-neutral placeholder with PS1406, and concurrent requests decode once.

#### T14.15.01 — Materialization pipeline and size buckets

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-630, FR-IMG-632, FR-IMG-634, RR-IMG-020
- Files: src/PowerSharp.Imaging/Materialization/ImageMaterializer.cs, src/PowerSharp.Imaging/Materialization/SizeBucket.cs, src/PowerSharp.Graphics/Images/MaterializedImage.cs
- Done when: Materialization decodes frame 0 with `TargetSize` divided by the visible fraction, converts to sRGB with tone mapping, crops (outward rounding, negative crops as transparent padding), applies effects on straight RGBA, resamples to the bucket of FR-IMG-632 with Lanczos3 and returns premultiplied RGBA8.
- Tests: tests/PowerSharp.Imaging.Tests/Materialization/MaterializerPipelineTests.cs checks bucket sizes for many targets, padding for negative crops and identical output to a manual pipeline.

#### T14.15.02 — Cache and concurrency

- Status: done
- Estimate: S
- Depends on: T14.15.01
- Spec: FR-IMG-631, FR-IMG-637
- Files: src/PowerSharp.Graphics/Images/MaterializationCache.cs (the cache lives beside `MaterializedImage`, which scene and backends share)
- Done when: Results are cached by (BlobId, crop, effect-chain hash, bucket) in an LRU bounded by the session image budget; concurrent requests for one key share one in-flight decode; hits return in under 50 µs.
- Tests: tests/PowerSharp.Graphics.Tests/Images/MaterializationCacheTests.cs with a counting decoder fake under 16 parallel requests and an eviction test at a small budget.

#### T14.15.03 — Alpha and bi-level effect kernels

- Status: done
- Estimate: S
- Depends on: T14.15.01
- Spec: FR-IMG-633
- Files: src/PowerSharp.Imaging/Materialization/Effects/AlphaKernels.cs
- Done when: alphaBiLevel, alphaCeiling, alphaFloor, alphaInv, alphaModFix, alphaRepl and biLevel follow spec §6.13.3; alphaMod evaluates its container's effects (P2 behaviour behind the same kernel interface).
- Tests: tests/PowerSharp.Imaging.Tests/Materialization/Effects/AlphaKernelTests.cs with exact per-pixel expectations.

#### T14.15.04 — Colour effect kernels

- Status: done
- Estimate: M
- Depends on: T14.15.01
- Spec: FR-IMG-633
- Files: src/PowerSharp.Imaging/Materialization/Effects/ColorKernels.cs, src/PowerSharp.Imaging/Materialization/Effects/HslMath.cs
- Done when: clrChange (with tolerance), clrRepl, duotone, grayscl, hsl, lum and tint follow spec §6.13.3 with colours supplied already resolved by scene construction.
- Tests: tests/PowerSharp.Imaging.Tests/Materialization/Effects/ColorKernelTests.cs with exact expectations and PowerPoint-rendered reference swatches (TR-IMG-019 subset).

#### T14.15.05 — Blur and fill-overlay kernels

- Status: done
- Estimate: S
- Depends on: T14.15.01
- Spec: FR-IMG-633..634
- Files: src/PowerSharp.Imaging/Materialization/Effects/BlurKernel.cs, src/PowerSharp.Imaging/Materialization/Effects/FillOverlayKernel.cs
- Done when: The blur image effect runs a 16-bit Gaussian with σ = radius ÷ 2 on premultiplied data, `grow` extends the image, and fill overlay blends a supplied paint image with the blend mode inside the image alpha.
- Tests: tests/PowerSharp.Imaging.Tests/Materialization/Effects/BlurOverlayTests.cs compares with a double-precision reference.

#### T14.15.06 — Placeholder, vector and animated images

- Status: done
- Estimate: M
- Depends on: T14.15.02
- Spec: FR-IMG-635..636, RR-IMG-021..023, RR-IMG-040..041, RR-IMG-043
- Files: src/PowerSharp.Imaging/Materialization/MissingImagePlaceholder.cs, src/PowerSharp.Imaging/Materialization/VectorMaterializer.cs (the icon is a table of C# polygons in MissingImagePlaceholder.cs, shared with the renderer)
- Done when: Undecodable images return the team-authored placeholder (fill #F2F2F2, hairline #A6A6A6, centred icon at a quarter of the shorter side) with PS1406; vector resources rasterize only on request through the injected `IDisplayListRasterizer`; animated images give frame 0 or the frame for a supplied time; orientation follows the render policy; CMYK JPEGs use the naive conversion; nearest-neighbour requests are honoured.
- Tests: tests/PowerSharp.Imaging.Tests/Materialization/PlaceholderAndVectorTests.cs snapshots the placeholder at several sizes and checks the rasterizer is called only for explicit vector requests.

### S14.16 — Save-time image services

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S14.01, S14.02, S14.06, S14.15, S25.05
- Spec: FR-IMG-054, FR-IMG-091..092, FR-IMG-095, FR-IMG-383, IR-IMG-007
- Story: As a document-generation developer, I want `PowerSharp.Rendering` to provide the image services the core needs, so that SVG pictures get real fallbacks, new images are validated and incompatible formats are transcoded.
- Acceptance criteria:
  1. `RenderingLayoutServices.Default` supplies `IImageProcessingService`.
  2. `AddSvg` produces a PNG fallback per spec §6.2.5 and regenerates it when the SVG changes.
  3. WebP, AVIF, JPEG XL and HEIC inputs are transcoded on insertion when decodable (PS1422), else stored with PS1417.

#### T14.16.01 — ImageProcessingService and validation

- Status: done
- Estimate: M
- Depends on: none
- Spec: IR-IMG-007, FR-IMG-091
- Files: src/PowerSharp.Rendering/Images/ImageProcessingService.cs, src/PowerSharp.Rendering/RenderingLayoutServices.cs
- Done when: The service implements `ValidateDecodable` (full decode with limits), `CropAndRecode` and `Downsample` on top of the chapter 14 codecs and kernels, and `RenderingLayoutServices.Default` exposes it on `SaveOptions.Layout.Images`.
- Tests: tests/PowerSharp.Rendering.Tests/Images/ImageProcessingServiceTests.cs validates good and corrupt images, and recodes a JPEG crop with the expected pixel size.

#### T14.16.02 — SVG fallback rendering

- Status: done
- Estimate: M
- Depends on: T14.16.01
- Spec: FR-IMG-091..092, FR-IMG-095
- Files: src/PowerSharp.Rendering/Images/SvgFallbackRenderer.cs
- Done when: `RenderSvgFallback` interprets the SVG, rasterizes it with the managed backend at the intrinsic size × `FallbackScale` (each side clamped to [1, 4096], aspect kept, transparent background), encodes PNG `Auto`, and fallbacks are regenerated whenever the SVG of a reference is replaced.
- Tests: tests/PowerSharp.Rendering.Tests/Images/SvgFallbackRendererTests.cs checks sizes for large, tiny and size-less SVGs and pixel equality with a direct rasterization.

#### T14.16.03 — Compatibility transcoding on insertion

- Status: done
- Estimate: S
- Depends on: T14.16.01, T14.22.01, T14.22.02
- Spec: FR-IMG-383
- Files: src/PowerSharp.Rendering/Images/CompatibilityTranscoder.cs
- Done when: With `TranscodeForCompatibility`, WebP, AVIF, JPEG XL and HEIC inputs to `Add` decode through the service and are stored as PNG (alpha or lossless sources) or JPEG quality 92 (opaque lossy sources) with HDR tone mapping and PS1422; formats without a decoder are stored unchanged with PS1417.
- Tests: tests/PowerSharp.Rendering.Tests/Images/CompatibilityTranscoderTests.cs adds lossless and lossy WebP and an undecodable HEIC and checks stored formats and diagnostics.

#### T14.16.04 — Dominant colours

- Status: done
- Estimate: S
- Priority: P1
- Depends on: T14.16.01
- Spec: FR-IMG-054
- Files: src/PowerSharp.Rendering/Images/DominantColors.cs
- Done when: `GetDominantColors(count)` reduces the image to 64 × 64, quantizes with Wu and returns up to `count` colours ordered by coverage with their fractions, deterministically.
- Tests: tests/PowerSharp.Rendering.Tests/Images/DominantColorsTests.cs with flag-like images of known proportions.

### S14.17 — Picture compression engine

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S14.16, S14.09
- Spec: FR-IMG-130..136, FR-IMG-077
- Story: As a server developer, I want PowerPoint-style picture compression with predictable output, so that decks shrink without visible quality loss.
- Acceptance criteria:
  1. Downsampling follows the required-size rule of spec §6.5.1 across shared images.
  2. Cropped areas are deleted per frame without affecting other usages.
  3. Formats, quality and `cstate` follow §6.5.3, and vector, animated and `NoCrop` images are left alone.

#### T14.17.01 — Required-size computation

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-IMG-130..131
- Files: src/PowerSharp/Pictures/Compression/RequiredSize.cs, src/PowerSharp/Pictures/Compression/CompressionPlanner.cs (in the core, because a save without a second path uses them; `CompressImages` of `PowerSharp.Rendering` calls the same)
- Done when: For each image the required width and height are the maxima over usages of ⌈T × displayed size ÷ visible fraction⌉, with T from the resolution option (Document = `DefaultTargetPpi` or 220) and `ThresholdFactor`.
- Tests: tests/PowerSharp.Rendering.Tests/Images/Compression/RequiredSizeTests.cs with shared images at different sizes and crops.

#### T14.17.02 — Deleting cropped areas

- Status: done
- Estimate: M
- Depends on: T14.17.01
- Spec: FR-IMG-133..134
- Files: src/PowerSharp.Rendering/Images/Compression/CroppedAreaRemover.cs, src/PowerSharp/Pictures/Compression/CroppedAreas.cs
- Done when: `DeleteCroppedAreas` recodes only the positively cropped visible region into a new image per (image, crop), resets positive crop parts and keeps negative ones, leaves other usages unchanged, and skips vector, animated and `NoCrop` frames.
- Tests: tests/PowerSharp.Rendering.Tests/Images/Compression/CroppedAreaTests.cs asserts identical rendered pixels before and after on a cropped frame and untouched shared usages.

#### T14.17.03 — Recompression rules and cstate

- Status: done
- Estimate: S
- Depends on: T14.17.02
- Spec: FR-IMG-134..135, FR-IMG-077
- Files: src/PowerSharp.Rendering/Images/Compression/PictureCompressor.cs
- Done when: Images are downsampled with Lanczos3 only when needed, JPEG stays JPEG at `JpegQuality`, PNG stays PNG, BMP and uncompressed TIFF become PNG when asked, alpha images never become JPEG, unchanged images keep their bytes, and `Blip.Compression` follows spec §6.5.3.
- Tests: tests/PowerSharp.Rendering.Tests/Images/Compression/PictureCompressorTests.cs covers each format rule and the `cstate` mapping for every resolution.

#### T14.17.04 — CompressImages API and save-time path

- Status: done
- Estimate: S
- Depends on: T14.17.03
- Spec: FR-IMG-130, FR-IMG-132, FR-IMG-136
- Files: src/PowerSharp.Rendering/Images/Compression/CompressImagesExtensions.cs, src/PowerSharp.Rendering/Images/Compression/CompressionReport.cs
- Done when: `Presentation.CompressImages(options, scope)` applies compression and returns per-image byte and pixel-size reports; `PptxSaveOptions.PictureCompression` applies it to the output only; without the service the API throws `FeatureNotSupportedException` and saving reports PS1420.
- Tests: tests/PowerSharp.Rendering.Tests/Images/Compression/CompressImagesTests.cs checks reports, that the in-memory model is unchanged after a compressed save, and the absent-service paths (TR-IMG-016).

### S14.18 — Metafile advanced records

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S14.05, S12.05
- Spec: FR-IMG-402, FR-IMG-408..409, FR-IMG-454..455, FR-IMG-458, FR-IMG-463, FR-IMG-485
- Story: As a rendering developer, I want the long tail of EMF, EMF+ and WMF features, so that charts and diagrams pasted from other applications render without approximations.
- Acceptance criteria:
  1. EMF+ DrawString lays out text in its rectangle with the string format.
  2. ROP mask idioms, RTL layout and monochrome Bitmap16 sources render correctly.
  3. Unsupported EMF+ image effects are ignored with PS1409.

#### T14.18.01 — EMF+ DrawString layout

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-458
- Files: src/PowerSharp.Imaging/Metafiles/EmfPlus/EmfPlusStringLayout.cs
- Done when: DrawString lays out through chapter 12 with alignment, line alignment, wrapping, NoWrap, NoClip, LineLimit, right-to-left and vertical directions, tab stops and hotkey-prefix handling.
- Tests: tests/PowerSharp.Imaging.Tests/Metafiles/EmfPlus/DrawStringTests.cs with one fixture per string-format flag against GDI+ reference renders.

#### T14.18.02 — Multi-colour path gradients and custom line caps

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-454..455
- Files: src/PowerSharp.Imaging/Metafiles/EmfPlus/PathGradientRasterizer.cs (custom and adjustable-arrow caps are in EmfPlusStrokes.cs)
- Done when: Path gradients with several surround colours become images by barycentric interpolation on the boundary fan (spec §6.8.2), and custom and adjustable-arrow line caps become cap geometry.
- Tests: tests/PowerSharp.Imaging.Tests/Metafiles/EmfPlus/PathGradientTests.cs compares sample colours with values measured from GDI+ (no reference pictures in git).

#### T14.18.03 — ROP idioms, MaskBlt and PlgBlt refinements

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-402, FR-IMG-408
- Files: src/PowerSharp.Imaging/Metafiles/RopIdiomDetector.cs
- Done when: The SRCINVERT, SRCAND, SRCINVERT transparency idiom on one destination becomes a masked image draw, MaskBlt background ROPs are honoured, and PlgBlt with masks maps correctly.
- Tests: tests/PowerSharp.Imaging.Tests/Metafiles/RopIdiomTests.cs with clip-art fixtures using the idiom.

#### T14.18.04 — RTL layout and monochrome Bitmap16

- Status: done
- Estimate: S
- Priority: P2
- Depends on: none
- Spec: FR-IMG-409, FR-IMG-485
- Files: src/PowerSharp.Imaging/Metafiles/RtlLayout.cs, src/PowerSharp.Imaging/Metafiles/Wmf/DeviceBitmap.cs
- Done when: LAYOUT_RTL mirrors the logical x-axis (bitmaps excluded with LAYOUT_BITMAPORIENTATIONPRESERVED) and monochrome Bitmap16 sources decode in WMF blits; other depths are skipped with PS1409.
- Tests: tests/PowerSharp.Imaging.Tests/Metafiles/RtlAndBitmap16Tests.cs with Arabic-locale EMFs and old WMF clip art.

#### T14.18.05 — EMF+ serializable image effects

- Status: done
- Estimate: XS
- Milestone: M7
- Priority: P3
- Depends on: T14.18.02
- Spec: FR-IMG-463
- Files: src/PowerSharp.Imaging/Metafiles/EmfPlus/EmfPlusEffects.cs
- Done when: EmfPlusSerializableObject effects are parsed and ignored with one PS1409 per metafile, leaving the image drawn unaffected.
- Tests: tests/PowerSharp.Imaging.Tests/Metafiles/EmfPlus/EmfPlusEffectsTests.cs with a blur-effect fixture.

### S14.19 — SVG text, markers and filters

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S14.06, S12.04, S25.05
- Spec: FR-IMG-515..517, FR-IMG-520..521, FR-IMG-527
- Story: As a document-generation developer, I want SVG text, markers and the common filter effects, so that charts, diagrams and icons exported from design tools render faithfully.
- Acceptance criteria:
  1. SVG text renders through chapter 12 with per-character positioning and anchors.
  2. Markers render on path vertices with orientation rules.
  3. Recognized filter chains map to display-list effects, others evaluate through the injected rasterizer, and unsupported primitives drop the filter with PS1410.

#### T14.19.01 — SVG text

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-516
- Files: src/PowerSharp.Imaging/Svg/SvgText.cs, src/PowerSharp.Imaging/Svg/SvgWhitespace.cs
- Done when: `text` and `tspan` render with x/y/dx/dy/rotate lists, `text-anchor` per chunk, font properties with generic families, letter and word spacing, decorations and the whitespace rules of spec §6.9.9, with bidi and shaping through chapter 12.
- Tests: tests/PowerSharp.Imaging.Tests/Svg/SvgTextTests.cs with per-character position lists, anchors, `xml:space` cases and Arabic text against browser goldens.

#### T14.19.02 — Markers

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-IMG-515
- Files: src/PowerSharp.Imaging/Svg/SvgMarkers.cs
- Done when: Start, mid and end markers (and the shorthand) render on vertices of paths, lines, polylines and polygons with markerUnits, size, ref point, viewBox, `orient` (`auto`, `auto-start-reverse`, angles) and overflow clipping.
- Tests: tests/PowerSharp.Imaging.Tests/Svg/SvgMarkerTests.cs with arrow markers on curved paths compared with browser goldens.

#### T14.19.03 — Filter graph evaluation

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-520
- Files: src/PowerSharp.Imaging/Svg/Filters/SvgFilterGraph.cs, src/PowerSharp.Imaging/Svg/Filters/FilterPrimitives.cs
- Done when: Filter regions and subregions follow spec §6.9.10; `feGaussianBlur` (three-box above σ = 2), `feOffset`, `feFlood`, `feMerge`, `feColorMatrix`, `feComposite`, `feBlend`, `feDropShadow` and `feComponentTransfer` evaluate in premultiplied float RGBA in linearRGB or sRGB through the injected `IDisplayListRasterizer`; without a rasterizer the element renders unfiltered with PS1410.
- Tests: tests/PowerSharp.Imaging.Tests/Svg/SvgFilterTests.cs compares each primitive with browser goldens using the Rendering rasterizer in an integration fixture.

#### T14.19.04 — Filter-to-effect mapping

- Status: done
- Estimate: S
- Depends on: T14.19.03
- Spec: FR-IMG-520
- Files: src/PowerSharp.Imaging/Svg/Filters/FilterEffectMapper.cs
- Done when: Blur of `SourceGraphic` maps to the display-list `Blur` effect and drop-shadow chains (and `feDropShadow`) map to `OuterShadow`, keeping them vector-resolution-independent.
- Tests: tests/PowerSharp.Imaging.Tests/Svg/FilterMappingTests.cs asserts the emitted effect stacks for recognized chains and raster evaluation for others.

#### T14.19.05 — Advanced text and filters

- Status: done
- Estimate: M
- Milestone: M6
- Priority: P2
- Depends on: T14.19.01, T14.19.03
- Spec: FR-IMG-517, FR-IMG-521
- Files: src/PowerSharp.Imaging/Svg/SvgTextPath.cs, src/PowerSharp.Imaging/Svg/Filters/MorphologyImageTile.cs
- Done when: `textPath`, `textLength`/`lengthAdjust`, `baseline-shift` and vertical writing modes render, and `feMorphology`, `feImage` and `feTile` evaluate.
- Tests: tests/PowerSharp.Imaging.Tests/Svg/SvgAdvancedTests.cs against browser goldens.

#### T14.19.06 — Rendering hints

- Status: done
- Estimate: XS
- Milestone: M3
- Priority: P2
- Depends on: none
- Spec: FR-IMG-527
- Files: src/PowerSharp.Imaging/Svg/SvgRenderingHints.cs
- Done when: `shape-rendering: crispEdges` turns off antialiasing for clips where the display list allows it, and `image-rendering: pixelated` selects nearest-neighbour sampling.
- Tests: tests/PowerSharp.Imaging.Tests/Svg/SvgRenderingHintTests.cs asserts the emitted flags.

### S14.20 — SVG conversion to shapes and EMF

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S14.19, S09.04, S10.01, S11.01, S25.05, S29.13, S29.14
- Spec: FR-IMG-570..572
- Story: As a document-generation developer, I want to turn an SVG into editable PowerPoint shapes or an EMF, so that users can recolour icons and older consumers can read them.
- Acceptance criteria:
  1. `SvgConversion.ToShapes` produces a group whose rendering matches the SVG within the visual tolerance.
  2. Content DrawingML cannot express becomes rasterized picture pieces.
  3. `WriteAsEmf` writes EMF+ dual output through the chapter 29 writer.

#### T14.20.01 — Geometry and group mapping

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-570
- Files: src/PowerSharp.Rendering/SvgConversion/SvgConversion.cs, src/PowerSharp.Rendering/SvgConversion/SvgToShapes.cs, src/PowerSharp.Rendering/SvgConversion/GeometryMapper.cs, src/PowerSharp.Imaging/Svg/SvgRenderTree.cs (element scopes)
- Done when: Groups become group shapes with child offsets and extents that keep positions, paths and basic shapes become `a:custGeom` with user units scaled to EMU through the target bounds, arcs as cubic segments (spec §6.10).
- Tests: tests/PowerSharp.Rendering.Tests/SvgConversion/GeometryMapperTests.cs checks geometry of converted icons against the SVG outlines.

#### T14.20.02 — Paint and stroke mapping

- Status: done
- Estimate: S
- Depends on: T14.20.01
- Spec: FR-IMG-570
- Files: src/PowerSharp.Rendering/SvgConversion/PaintMapper.cs
- Done when: Solid fills and strokes with opacity, pad linear gradients and centred pad radial gradients map to chapter 10 fills and lines per spec §6.10.
- Tests: tests/PowerSharp.Rendering.Tests/SvgConversion/PaintMapperTests.cs asserts the produced fill and line records.

#### T14.20.03 — Text mapping

- Status: done
- Estimate: S
- Depends on: T14.20.01
- Spec: FR-IMG-570
- Files: src/PowerSharp.Rendering/SvgConversion/TextMapper.cs
- Done when: Text becomes text boxes positioned by the first baseline with font, size, colour, bold and italic, or outlined paths when `TextAsShapes` is set.
- Tests: tests/PowerSharp.Rendering.Tests/SvgConversion/TextMapperTests.cs with labels in both modes.

#### T14.20.04 — Raster pieces for unsupported content

- Status: done
- Estimate: M
- Depends on: T14.20.02
- Spec: FR-IMG-571
- Files: src/PowerSharp.Rendering/SvgConversion/RasterFallbackPieces.cs, src/PowerSharp.Rendering/SvgConversion/LayerOverlap.cs
- Done when: Masks, filters, pattern paints, reflect or repeat spreads, non-rectangular clips and blend modes become picture shapes holding renderings of just that element at `RasterScale`, and the whole conversion renders within SSIM ≥ 0.97 of the SVG.
- Tests: tests/PowerSharp.Rendering.Tests/SvgConversion/RasterFallbackTests.cs and SvgPictureTests.cs render original and converted versions of ten pictures of the team and compare.

#### T14.20.05 — SVG to EMF

- Status: done
- Estimate: S
- Priority: P2
- Depends on: T14.20.01
- Spec: FR-IMG-572
- Files: src/PowerSharp.Export.Svg/SvgImageEmfExtensions.cs
- Done when: `SvgImage.WriteAsEmf(stream)` interprets the SVG and writes it with the chapter 29 EMF writer as EMF+ dual records.
- Tests: tests/PowerSharp.Export.Svg.Tests/SvgImageEmfTests.cs writes EMFs of ten pictures of the team and re-interprets them with S14.05 for SSIM ≥ 0.97.

### S14.21 — Container-independent CCITT fax codec

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S14.02
- Spec: FR-IMG-345..349, FR-IMG-351..352, TR-IMG-025
- Story: As a PDF import developer, I want a CCITT Group 3/4 codec that works on bare streams with PDF-style parameters, so that `CCITTFaxDecode` images and TIFF fax pages share one tested implementation.
- Acceptance criteria:
  1. `CcittFax.Decode` handles every K mode with `Columns`, `Rows`, `EncodedByteAlign`, `EndOfLine`, `EndOfBlock`, `BlackIs1` and `DamagedRowsBeforeError` exactly as ISO 32000-2 §7.4.6 defines.
  2. `Encode` output decodes back identically.
  3. The TR-IMG-025 fixture matrix passes and the codec is fuzzed.

#### T14.21.01 — Code tables and bit reader

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-IMG-345
- Files: src/PowerSharp.Imaging/Codecs/Ccitt/CcittCodes.cs, src/PowerSharp.Imaging/Codecs/Ccitt/CcittBitReader.cs
- Done when: White and black terminating, make-up and extended make-up code tables, mode codes and EOL are decoded through table lookups from a bit reader supporting MSB-first and LSB-first fill orders and byte alignment.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Ccitt/CcittCodeTests.cs decodes every code of the T.4 tables from crafted bit strings.

#### T14.21.02 — One-dimensional decoding, EOL, RTC and byte alignment

- Status: done
- Estimate: M
- Depends on: T14.21.01
- Spec: FR-IMG-345..347
- Files: src/PowerSharp.Imaging/Codecs/Ccitt/CcittDecoder.cs
- Done when: K = 0 streams decode run lengths into rows of `Columns` pixels with EOLs (and fill bits) required when `EndOfLine` is set, RTC ending the block when `EndOfBlock` is set, `EncodedByteAlign`, modified Huffman rows without EOL, and `Rows` limiting or 0 meaning until end.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Ccitt/OneDimensionalTests.cs with fixtures for each parameter combination against golden bitmaps.

#### T14.21.03 — Two-dimensional decoding (MR and MMR)

- Status: done
- Estimate: M
- Depends on: T14.21.02
- Spec: FR-IMG-345, FR-IMG-347
- Files: src/PowerSharp.Imaging/Codecs/Ccitt/CcittTwoDimensional.cs
- Done when: K > 0 rows switch on the tag bit after each EOL and K < 0 decodes Group 4 with the imaginary white reference line and EOFB, using pass, horizontal and vertical modes per spec §6.4.11; uncompressed-mode extensions report PS1404.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Ccitt/TwoDimensionalTests.cs with Group 3 2-D and Group 4 fixtures from team-made PDF and TIFF files.

#### T14.21.04 — Parameters, damaged rows, polarity and limits

- Status: done
- Estimate: S
- Depends on: T14.21.03
- Spec: FR-IMG-348..349, FR-IMG-352
- Files: src/PowerSharp.Imaging/Codecs/Ccitt/CcittFax.cs, src/PowerSharp.Imaging/Codecs/Ccitt/CcittFaxParameters.cs, src/PowerSharp.Imaging/Codecs/Ccitt/Bitonal.cs
- Done when: `CcittFax.Decode` validates parameters (`Columns` 1 to `MaxImageDimension`), repairs up to `DamagedRowsBeforeError` damaged rows from the previous row with PS1402 and a count, stops at `Columns × Rows` or `MaxImagePixels`, checks cancellation every 64 rows, and `Bitonal.CopyRows` writes either polarity.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Ccitt/CcittParameterTests.cs with damaged-row fixtures, both `BlackIs1` values and an oversized `Columns` value.

#### T14.21.05 — Encoder

- Status: done
- Estimate: M
- Depends on: T14.21.03
- Spec: FR-IMG-351
- Files: src/PowerSharp.Imaging/Codecs/Ccitt/CcittEncoder.cs
- Done when: `Encode` writes Group 4 (mode selection per spec §6.4.11), Group 3 1-D with EOLs and optional byte alignment, and modified Huffman rows without EOL, so `Decode` with the same parameters returns identical rows.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Ccitt/CcittEncoderTests.cs round-trips scanned-page fixtures and random bilevel images in every mode.

### S14.22 — WebP and later-priority codec features

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S14.02, S14.03, S14.04
- Spec: FR-IMG-380..381, FR-IMG-234, FR-IMG-264, FR-IMG-302, FR-IMG-333, FR-IMG-338, FR-IMG-343
- Story: As a content-processing developer, I want WebP decoding now and the remaining later-priority codec features as they are scheduled, so that modern web images show and advanced outputs follow without destabilizing the core codecs.
- Acceptance criteria:
  1. Lossless, lossy, alpha and animated WebP files decode per RFC 9649 (M2).
  2. WebP and APNG writers, arithmetic and 12-bit JPEG, GIF delta frames and the extended TIFF features land at M6 without changing existing outputs.

#### T14.22.01 — WebP lossless (VP8L)

- Status: done
- Estimate: L
- Depends on: none
- Spec: FR-IMG-380
- Files: src/PowerSharp.Imaging/Codecs/WebP/WebPContainer.cs, src/PowerSharp.Imaging/Codecs/WebP/Vp8LDecoder.cs
- Done when: RIFF/WEBP containers parse (VP8, VP8L, VP8X with ALPH, ICCP, EXIF, ANIM, ANMF chunks), and VP8L bitstreams decode with prefix codes, colour cache, LZ77 backward references and the four transforms.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/WebP/Vp8LTests.cs compares the WebP lossless conformance set with golden decodes.

#### T14.22.02 — WebP lossy, alpha and animation

- Status: done
- Estimate: L
- Depends on: T14.22.01
- Spec: FR-IMG-380
- Files: src/PowerSharp.Imaging/Codecs/WebP/Vp8Decoder.cs, src/PowerSharp.Imaging/Codecs/WebP/WebPAnimation.cs
- Done when: VP8 key frames decode (boolean decoder, intra prediction, inverse transforms, loop filters) bit-exactly with the RFC 9649 reference behaviour, ALPH alpha planes (including filtering and lossless compression) apply, and animated files decode frame by frame with blending and disposal, frame 0 for static use.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/WebP/Vp8Tests.cs compares lossy conformance files and animated samples with golden frames.

#### T14.22.03 — WebP encoder

- Status: done
- Estimate: L
- Milestone: M6
- Priority: P2
- Depends on: T14.22.02
- Spec: FR-IMG-381
- Files: src/PowerSharp.Imaging/Codecs/WebP/WebPEncoder.cs
- Done when: Lossless VP8L encoding and lossy VP8 with VP8X/ALPH alpha are written deterministically and decode with the decoders of this story.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/WebP/WebPEncoderTests.cs round-trips losslessly, reaches PSNR ≥ 38 dB lossy at quality 85 and pins golden bytes.

#### T14.22.04 — APNG writer

- Status: done
- Estimate: S
- Milestone: M6
- Priority: P2
- Depends on: none
- Spec: FR-IMG-234
- Files: src/PowerSharp.Imaging/Codecs/Png/ApngWriter.cs
- Done when: `ApngWriter` writes acTL, fcTL and fdAT with per-frame delays, dispose and blend operations and sequence numbers, readable by the S14.02 APNG reader.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Png/ApngWriterTests.cs writes a three-frame animation and decodes every frame back identically.

#### T14.22.05 — Arithmetic-coded and 12-bit JPEG

- Status: done
- Estimate: L
- Milestone: M6
- Priority: P2
- Depends on: none
- Spec: FR-IMG-264
- Files: src/PowerSharp.Imaging/Codecs/Jpeg/ArithmeticDecoder.cs, src/PowerSharp.Imaging/Codecs/Jpeg/Jpeg12BitPath.cs
- Done when: SOF9 and SOF10 frames decode with the Annex D arithmetic decoder and DAC conditioning, 12-bit SOF1 frames decode to 16-bit pixels, and lossless or hierarchical frames report PS1404 and materialize as the placeholder.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Jpeg/JpegArithmeticTests.cs with arithmetic-coded and 12-bit fixtures compared to golden decodes, and a lossless file asserting PS1404.

#### T14.22.06 — Extended GIF and TIFF features

- Status: done
- Estimate: M
- Milestone: M6
- Priority: P2
- Depends on: none
- Spec: FR-IMG-302, FR-IMG-333, FR-IMG-338, FR-IMG-343
- Files: src/PowerSharp.Imaging/Codecs/Gif/GifFrameDiffer.cs, src/PowerSharp.Imaging/Codecs/Tiff/TiffFloatSamples.cs, src/PowerSharp.Imaging/Codecs/Tiff/BigTiffWriter.cs, src/PowerSharp.Imaging/Codecs/Tiff/OldStyleLzw.cs
- Done when: `GifWriter` encodes minimal changed rectangles with transparent unchanged pixels; signed and float TIFF samples decode with linear range mapping; `TiffWriter` switches to BigTIFF past 4 GiB offsets; old-style LSB-first TIFF LZW (first bytes 0x00 0x01) decodes.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Tiff/TiffExtendedTests.cs and Gif/GifDeltaFrameTests.cs assert smaller frames with identical composited output, float fixtures against goldens, and a large-offset writer test on a sparse seekable stream.

### S14.23 — AI surface: picture operations and DeckView fields

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S14.09, S14.10, S38.01, S38.02, S38.03
- Spec: FR-IMG-650..653, FR-IMG-660..663, FR-IMG-665, FR-IMG-668..670, FR-IMG-021
- Story: As an AI agent, I want to add, replace, crop, scale and lock pictures through validated operations and to see picture data in DeckView, so that I can build and fix decks with images reliably.
- Acceptance criteria:
  1. `image:` refs resolve and DeckView carries the picture fields of spec §12.1 at each detail level, without image bytes.
  2. `addPicture`, `replaceImage`, `cropImage`, `scalePicture`, `setPictureLocks`, `embedLinkedImages`, `setImageLink` and `removeUnusedImages` validate with the PSA14xx codes and apply through the shared engine.
  3. Every operation has valid-apply, per-error, dry-run and rollback tests (TR-IMG-023).

#### T14.23.01 — image: ref resolution

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-IMG-650
- Files: src/PowerSharp/Agent/Refs/ImageScopeResolver.cs
- Done when: `image:` scopes resolve by unique hex prefix to a `PresentationImage`, and unknown or ambiguous prefixes return `RefError` with the closest refs.
- Tests: tests/PowerSharp.Tests/Agent/Refs/ImageRefTests.cs with prefixes of 8, 10 and 64 digits and a forced collision.

#### T14.23.02 — DeckView picture fields

- Status: done
- Estimate: M
- Depends on: T14.23.01
- Spec: FR-IMG-651..653
- Files: src/PowerSharp/Agent/View/PictureViewContributor.cs, src/PowerSharp/Agent/View/ImageCatalogContributor.cs
- Done when: Content, Layout, Style and Full levels contain the fields of spec §12.1 (alt text, image ref, linked and SVG flags, crop, fill rectangle, geometry, effects summary, natural size, effective PPI, distortion, locks, compression state, image catalog with `usedBy`), in deterministic order, with no image bytes.
- Tests: tests/PowerSharp.Tests/Agent/View/PictureViewTests.cs snapshots each level for a golden picture deck (TR-AIX-001 style).

#### T14.23.03 — Operation sources and shared validation

- Status: done
- Estimate: S
- Depends on: T14.23.01, T38.16.01
- Spec: FR-IMG-668..669
- Files: src/PowerSharp/Agent/Operations/Pictures/ImageSourceResolver.cs, src/PowerSharp/Agent/Operations/Pictures/PictureLockGuard.cs
- Done when: Sources accept exactly one of `image`, `dataUri` (≤ `MaxImageDataUriBytes`, PSA1411 when malformed), `path` (session resolver and sandbox only, PSA1402) or `svg` (≤ 8 MiB), reuse existing images by hash, check headers (PSA1401) and limits (PSA1403), and lock checks report PSA1409 with the lock name unless `overrideLocks`.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Pictures/ImageSourceTests.cs covers each source kind and each error code with expected, found and hint fields.

#### T14.23.04 — addPicture

- Status: done
- Estimate: M
- Depends on: T14.23.03, T38.16.01
- Spec: FR-IMG-660, FR-IMG-668
- Files: src/PowerSharp/Agent/Operations/Pictures/AddPictureOperation.cs
- Done when: `addPicture` implements the parameters and validation of spec §12.3 (target or placeholder, fit modes, focal point, alt text, title, decorative, name, SVG fallback, link, lock aspect, z-index, orientation) using the typed APIs of S14.09, returning created picture and image refs.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Pictures/AddPictureOperationTests.cs runs the chapter 38 test set (valid, each error, dry run, rollback).

#### T14.23.05 — replaceImage and cropImage

- Status: done
- Estimate: M
- Depends on: T14.23.03, T38.16.01
- Spec: FR-IMG-661..662
- Files: src/PowerSharp/Agent/Operations/Pictures/ReplaceImageOperation.cs, src/PowerSharp/Agent/Operations/Pictures/CropImageOperation.cs
- Done when: `replaceImage` targets pictures, picture-filled shapes, background owners or an `image:` ref (all usages) with the fit options; `cropImage` accepts exactly one of `crop`, `mode` or `aspectRatio` plus optional `shape`, validates sums (PSA1405), forms (PSA1407) and aspect ranges (PSA1415), and rejects `deleteCroppedAreas` without the service (PSA1413).
- Tests: tests/PowerSharp.Tests/Agent/Operations/Pictures/ReplaceCropOperationTests.cs with the chapter 38 test set for both operations.

#### T14.23.06 — scalePicture, setPictureLocks and link operations

- Status: done
- Estimate: M
- Depends on: T14.23.03, T38.16.01
- Spec: FR-IMG-663, FR-IMG-665
- Files: src/PowerSharp/Agent/Operations/Pictures/ScalePictureOperation.cs, src/PowerSharp/Agent/Operations/Pictures/SetPictureLocksOperation.cs, src/PowerSharp/Agent/Operations/Pictures/LinkOperations.cs
- Done when: `scalePicture` (scale 1–10,000% or reset modes), `setPictureLocks` (unknown names PSA3805), `embedLinkedImages` (per-image PSA1402 results), `setImageLink` (allowed schemes, PSA1414) and `removeUnusedImages` behave per spec §12.3.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Pictures/PictureMaintenanceOperationTests.cs with the chapter 38 test set.

#### T14.23.07 — Schemas and typed-API routing

- Status: done
- Estimate: S
- Depends on: T14.23.04, T14.23.05, T14.23.06, T38.16.01
- Spec: FR-IMG-670, FR-IMG-021
- Files: src/PowerSharp/Agent/Operations/Pictures/PictureOperationContracts.cs, src/PowerSharp/Pictures/PictureFrame.Operations.cs
- Done when: Source-generated JSON contracts and schemas exist for every picture operation, and typed convenience APIs that mirror them call the shared operations engine (FR-ARC-090), while plain editing methods keep ignoring locks.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Pictures/PictureSchemaTests.cs validates sample operations against the exported schemas and checks typed and operation paths give identical saved bytes.

### S14.24 — AI surface: picture lint and maintenance operations

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S14.23, S14.17, S14.15, S14.16, S38.04, S38.05
- Spec: FR-IMG-664, FR-IMG-666, FR-IMG-680..682
- Story: As an AI agent, I want lint findings about broken, linked, oversized, distorted and low-resolution pictures with ready-to-apply fixes, so that I can repair image problems without guessing.
- Acceptance criteria:
  1. PSL1401–PSL1407 fire on positive fixtures and not on negative ones, with configurable thresholds.
  2. PSL3826 and PSL3827 use the measurements of spec §6.1 and suggest the operations of FR-IMG-682.
  3. Applying each suggested operation clears or reduces its finding (TR-IMG-023).

#### T14.24.01 — compressImages operation

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-IMG-664
- Files: src/PowerSharp/Agent/Operations/Pictures/CompressImagesOperation.cs (in the core Pictures module; the service comes from the layout services)
- Done when: `compressImages` validates scope, target PPI, quality and flags (PSA1412), requires the service (PSA1413), applies the S14.17 engine and reports bytes before and after per image.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/CompressImagesOperationTests.cs with the chapter 38 test set.

#### T14.24.02 — refreshSvgFallbacks operation

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-IMG-666
- Files: src/PowerSharp/Agent/Operations/Pictures/RefreshSvgFallbacksOperation.cs (in the core Pictures module; the service comes from the layout services)
- Done when: `refreshSvgFallbacks` regenerates fallbacks at the given scale (0.5–4) for SVG pictures in scope, rejecting targets without SVG (PSA1410).
- Tests: tests/PowerSharp.Rendering.Tests/Agent/RefreshSvgFallbacksTests.cs checks regenerated fallback sizes and errors.

#### T14.24.03 — Core picture lint rules

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-680..681
- Files: src/PowerSharp/Agent/Lint/Pictures/MissingImageRule.cs, src/PowerSharp/Agent/Lint/Pictures/LinkedImageRule.cs, src/PowerSharp/Agent/Lint/Pictures/OversizedImageRule.cs, src/PowerSharp/Agent/Lint/Pictures/SvgFallbackRule.cs, src/PowerSharp/Agent/Lint/Pictures/CroppedDataRule.cs, src/PowerSharp/Agent/Lint/Pictures/LimitedFormatRule.cs
- Done when: PSL1401, PSL1402, PSL1403, PSL1404, PSL1405 and PSL1407 run in the core package with the thresholds of spec §12.4 configurable through `LintOptions`, each with its suggested operation.
- Tests: tests/PowerSharp.Tests/Agent/Lint/PictureLintTests.cs has positive and negative fixtures per rule and applies each suggestion to verify the finding clears.

#### T14.24.04 — Rendering picture lint and measurements

- Status: done
- Estimate: M
- Depends on: T14.24.03
- Spec: FR-IMG-680, FR-IMG-682
- Files: src/PowerSharp.Rendering/Agent/Lint/UndecodableImageRule.cs, src/PowerSharp.Rendering/Agent/Lint/PictureDistortionMeasure.cs, src/PowerSharp.Rendering/Agent/Lint/PictureResolutionMeasure.cs
- Done when: PSL1406 reports undecodable images found by the materializer; PSL3826 uses the distortion measure of spec §6.1 and suggests `cropImage` mode `fill`; PSL3827 uses the effective resolution and reports the PPI and the pixel size needed for 150 PPI.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/PictureRenderingLintTests.cs with corrupt, stretched and low-resolution fixtures, verifying the PSL3826 fix removes the distortion.

### S14.25 — Picture round-trip tests

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S14.01, S14.10, S36.03, T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-IMG-014, TR-IMG-022, TR-IMG-024, SR-IMG-009
- Story: As a maintainer, I want a picture round-trip corpus with PowerPoint-authored files, so that regressions in picture mapping are caught before release.
- Acceptance criteria:
  1. The picture corpus round-trips with no semantic XML diff.
  2. [MS-OI29500] picture deviations are documented with fixtures.
  3. API-inserted pictures open in PowerPoint without repair (M2).

#### T14.25.01 — Picture corpus

- Status: todo
- Estimate: M
- Depends on: none
- Spec: TR-IMG-014
- Files: corpus/pictures/README.md, corpus/pictures/manifest.json
- Done when: Team-made PowerPoint and LibreOffice decks covering crops, negative crops, fill rectangles, locks, linked images with and without embedded copies, SVG pictures, artistic effects, `useLocalDpi`, picture placeholders, duplicate parts and media posters are added through the S36.02 pipeline with licenses recorded.
- Tests: The corpus manifest validation of S36.02 passes for every file.

#### T14.25.02 — Round-trip suite

- Status: done
- Estimate: S
- Depends on: S36.03
- Spec: TR-IMG-014
- Files: tests/PowerSharp.Conformance/Pictures/PictureRoundTripTests.cs
- Done when: Each corpus deck loads and saves with the S36.03 harness with no semantic diff outside documented normalizations, and image parts are byte-identical under `PreserveParts`.
- Tests: tests/PowerSharp.Conformance/Pictures/PictureRoundTripTests.cs runs per corpus file.

#### T14.25.03 — MS-OI29500 picture deviations

- Status: done
- Estimate: S
- Depends on: S36.03
- Spec: TR-IMG-024, SR-IMG-009
- Files: docs/conformance/pictures.md, tests/PowerSharp.Conformance/Pictures/Oi29500PictureTests.cs
- Done when: Every [MS-OI29500] note on `p:pic`, `a:blip` and image relationships is listed with the reader and writer behaviour and one fixture each.
- Tests: tests/PowerSharp.Conformance/Pictures/Oi29500PictureTests.cs asserts the documented behaviour per fixture.

#### T14.25.04 — PowerPoint open test

- Status: todo
- Estimate: S
- Milestone: M2
- Depends on: T14.25.02
- Spec: TR-IMG-022
- Files: tests/PowerSharp.Integration.Tests/Pictures/PowerPointOpenTests.cs
- Done when: Decks with API-inserted raster, SVG (generated fallback), linked and placeholder pictures open in PowerPoint on the Windows reference runner without a repair prompt.
- Tests: tests/PowerSharp.Integration.Tests/Pictures/PowerPointOpenTests.cs, run manually or by the Windows runner job, records the result.

#### T14.25.05 — Undecodable images survive a round trip

- Status: done
- Estimate: S
- Depends on: T14.25.02
- Spec: FR-IMG-706, TR-IMG-014
- Files: tests/PowerSharp.Conformance/Pictures/UndecodableImageRoundTripTests.cs
- Done when: Pictures whose bytes no registered decoder accepts (unknown format, truncated, corrupt, a codec that is not built in) load without failing the document, are reported with a diagnostic, and are written back with their original bytes and content type unchanged.
- Tests: tests/PowerSharp.Conformance/Pictures/UndecodableImageRoundTripTests.cs with decks that hold an unknown binary blob, a truncated PNG and a JPEG with a corrupt scan; each image part is byte-identical after a load and save, and an edit elsewhere in the deck does not touch it.

### S14.26 — Imaging visual and conformance tests

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S14.15, S14.21, S36.04, T36.02.04, T36.02.06, T36.02.07, T36.02.09, S24.05
- Spec: TR-IMG-001..013, TR-IMG-019, TR-IMG-025..026
- Story: As a maintainer, I want golden and visual test suites for every codec, interpreter and effect, so that imaging quality is measured, not assumed.
- Acceptance criteria:
  1. Codec golden suites, metafile and SVG visual suites, ICC and CCITT suites run in CI.
  2. Image-effect slides match PowerPoint references (SSIM ≥ 0.97 per picture region).

#### T14.26.01 — Codec golden suites

- Status: in-progress (125 files made by code; 27 open; the public suites are missing)
- Estimate: M
- Depends on: none
- Spec: TR-IMG-001..008
- Files: tests/PowerSharp.Imaging.Tests/Conformance/CodecGoldenTests.cs, tests/fixtures/imaging/codecs/manifest.json
- Done when: PngSuite, PNG 3rd edition samples, the JPEG, Exif-orientation, GIF, BMP and TIFF corpora and the encoder round-trip set are registered with licenses and golden hashes generated once from reference decoders and committed.
- Tests: tests/PowerSharp.Imaging.Tests/Conformance/CodecGoldenTests.cs compares every file with its golden.

#### T14.26.02 — Metafile visual suite

- Status: todo
- Estimate: M
- Depends on: none
- Spec: TR-IMG-010..011
- Files: tests/PowerSharp.Rendering.Tests/Visual/Imaging/MetafileVisualTests.cs, tests/fixtures/imaging/metafiles/manifest.json
- Done when: The EMF/WMF/EMF+ corpus has GDI reference renders at 150 DPI captured on the Windows runner, display-list snapshots, and SSIM ≥ 0.98 checks, including the dual and fallback fixtures.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Imaging/MetafileVisualTests.cs runs in the S36.04 harness.

#### T14.26.03 — SVG visual and security suites

- Status: in-progress (26 hostile files pass; 3 of 38 SVG files open; the W3C suite is missing)
- Estimate: M
- Depends on: none
- Spec: TR-IMG-012..013
- Files: tests/PowerSharp.Rendering.Tests/Visual/Imaging/SvgVisualTests.cs, tests/PowerSharp.Imaging.Tests/Svg/SvgSecurityTests.cs, tests/fixtures/imaging/svg/manifest.json
- Done when: The static W3C SVG 1.1 subset and the icon corpus have browser references at 2× and SSIM ≥ 0.98 checks; the security fixtures assert limit diagnostics without other exceptions.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Imaging/SvgVisualTests.cs and tests/PowerSharp.Imaging.Tests/Svg/SvgSecurityTests.cs.

#### T14.26.04 — ICC and CCITT suites

- Status: done
- Estimate: S
- Depends on: none
- Spec: TR-IMG-009, TR-IMG-025..026
- Files: tests/PowerSharp.Imaging.Tests/Conformance/IccConformanceTests.cs, tests/PowerSharp.Imaging.Tests/Conformance/CcittConformanceTests.cs, tests/fixtures/imaging/icc/manifest.json
- Done when: The ICC profile corpus with reference CMM values and the CCITT parameter matrix fixtures run in CI with the TR-IMG-009, TR-IMG-025 and TR-IMG-026 checks.
- Tests: the two test files above.

#### T14.26.05 — Image-effect visual tests

- Status: in-progress (deck and comparison are there; the PowerPoint reference is missing)
- Estimate: M
- Depends on: none
- Spec: TR-IMG-019
- Files: tests/PowerSharp.Rendering.Tests/Visual/Imaging/ImageEffectVisualTests.cs, tests/fixtures/imaging/effects/manifest.json
- Done when: Team-made slides with every image effect at several parameters have PowerPoint reference renders, and per-picture-region SSIM ≥ 0.97 is checked; deviations feed open question 5 of chapter 14.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Imaging/ImageEffectVisualTests.cs in the S36.04 harness.

### S14.27 — Decoder and interpreter fuzzing

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S36.06, S14.02, S14.03, S14.04, S14.05, S14.06, S14.07, S14.14, S14.21
- Spec: TR-IMG-017, FR-IMG-700..704
- Story: As a security reviewer, I want every image parser fuzzed nightly, so that hostile pictures cannot crash or exhaust a server.
- Acceptance criteria:
  1. Fuzz targets exist for every decoder, both metafile interpreters, the SVG loader, the sniffer, the ICC parser and the CCITT codec.
  2. Nightly runs of at least one CPU hour per target show no crash, hang over 10 s or allocation over the limits.

#### T14.27.01 — Raster codec fuzz targets

- Status: done
- Estimate: M
- Depends on: none
- Spec: TR-IMG-017, FR-IMG-700..702
- Files: fuzz/PowerSharp.Fuzz/Targets/CodecTargets.cs (the dictionaries of png, jpeg and tiff are in code)
- Done when: Structure-aware targets (chunk, marker and IFD mutators with dictionaries) cover PNG, JPEG, GIF, BMP, TIFF, ICO and WebP decoding with limits set to the `Untrusted` preset.
- Tests: The S36.06 harness runs each target for a smoke duration in CI and fails on crashes.

#### T14.27.02 — Metafile and SVG fuzz targets

- Status: done
- Estimate: M
- Depends on: none
- Spec: TR-IMG-017, FR-IMG-703
- Files: fuzz/PowerSharp.Fuzz/Targets/MetafileTargets.cs, fuzz/PowerSharp.Fuzz/Targets/SvgTargets.cs, fuzz/PowerSharp.Fuzz/Mutators/MetafileMutator.cs
- Done when: Record-level mutators for EMF, EMF+ and WMF and an XML-aware mutator for SVG drive interpretation to display lists under the `Untrusted` limits, with recursion and nesting depths checked.
- Tests: The S36.06 harness smoke run in CI.

#### T14.27.03 — Sniffer, ICC and CCITT fuzz targets

- Status: done
- Estimate: S
- Depends on: none
- Spec: TR-IMG-017
- Files: fuzz/PowerSharp.Fuzz/Targets/SnifferTargets.cs, fuzz/PowerSharp.Fuzz/Targets/IccTargets.cs, fuzz/PowerSharp.Fuzz/Targets/CcittTargets.cs
- Done when: Targets cover `TryIdentify` (span and stream), `IccProfile.TryParse` and transforms, and `CcittFax.Decode` with random parameters.
- Tests: The S36.06 harness smoke run in CI.

#### T14.27.04 — Nightly job and triage

- Status: todo
- Estimate: S
- Depends on: T14.27.01, T14.27.02, T14.27.03
- Spec: TR-IMG-017, FR-IMG-704
- Files: .github/workflows/nightly.yml, fuzz/PowerSharp.Fuzz.Imaging/README.md
- Done when: The nightly workflow runs every imaging target for one CPU hour, stores new corpus entries, files issues for crashes with minimized inputs, and checks cancellation latency under 100 ms on slow inputs.
- Tests: A planted crashing input in a test branch produces an issue with the minimized reproducer.

### S14.28 — Imaging performance and SIMD validation

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S14.03, S14.05, S14.06, T14.12.03, T14.12.05, S14.15
- Spec: NFR-IMG-001..007, NFR-IMG-009..012, NFR-IMG-014, TR-IMG-020..021
- Story: As a server developer, I want measured codec and imaging performance and proven determinism, so that batch rendering stays fast and reproducible.
- Acceptance criteria:
  1. Benchmarks for NFR-IMG-001..009 and NFR-IMG-014 run nightly with trend storage.
  2. Encoded outputs hash identically on every Tier 1 RID.
  3. Imaging code is NativeAOT clean and concurrency-safe.

#### T14.28.01 — Codec benchmarks

- Status: done
- Estimate: M
- Depends on: none
- Spec: NFR-IMG-001..004, NFR-IMG-007, NFR-IMG-014, TR-IMG-020
- Files: benchmarks/PowerSharp.Benchmarks/Imaging/CodecBenchmarks.cs
- Done when: PNG and JPEG decode and encode benchmarks at 1080p and 12 MP report time, peak memory and managed allocations against the NFR targets.
- Tests: The nightly performance suite records results and flags regressions over 10%.

#### T14.28.02 — Processing, materializer and interpreter benchmarks

- Status: in-progress (EMF and SVG are within budget; the materializer was not measured since its benchmark uses the cache)
- Estimate: S
- Depends on: none
- Spec: NFR-IMG-005..006, NFR-IMG-009, TR-IMG-020
- Files: benchmarks/PowerSharp.Benchmarks/Imaging/ProcessingBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Imaging/InterpreterBenchmarks.cs
- Done when: Resampling, materializer cache hits, a 100,000-record EMF and a 1 MB SVG are benchmarked against their targets.
- Tests: The nightly performance suite records results.

#### T14.28.03 — Cross-RID determinism job

- Status: todo
- Estimate: S
- Depends on: none
- Spec: NFR-IMG-010, TR-IMG-021
- Files: tests/PowerSharp.Imaging.Tests/Determinism/EncoderHashTests.cs, .github/workflows/ci.yml
- Done when: CI encodes a fixed image set with every encoder on each Tier 1 RID and compares hashes, allowing Deflate differences only across runtime versions.
- Tests: tests/PowerSharp.Imaging.Tests/Determinism/EncoderHashTests.cs and the CI comparison step.

#### T14.28.04 — AOT, trimming and concurrency checks

- Status: done
- Estimate: S
- Depends on: none
- Spec: NFR-IMG-011..012
- Files: tests/PowerSharp.Aot.Smoke/ImagingSmoke.cs, tests/PowerSharp.Imaging.Tests/Concurrency/ParallelDecodeTests.cs
- Done when: The AOT smoke app decodes, processes and encodes images with zero AOT or trim warnings, and parallel decoding of different images in 16 threads matches sequential results.
- Tests: the two files above.

### S14.29 — Imaging enhancements and LUT colour profiles

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S14.17, S14.24, S14.14
- Spec: FR-IMG-053, FR-IMG-120, FR-IMG-137..138, FR-IMG-275, FR-IMG-596, FR-IMG-615
- Story: As an AI agent developer, I want perceptual hashes, saliency-based focal points, content-aware compression, lossless JPEG cropping, progressive JPEG output and LUT-based colour profiles, so that agents can deduplicate and crop images well and outputs are smaller and more accurate than the parity baseline.
- Acceptance criteria:
  1. Near-duplicate images are grouped and reported by PSL1408 with a mechanical fix.
  2. Saliency focal points and content-aware compression follow spec §6.4.4 and §6.5.4.
  3. Lossless JPEG cropping keeps visible pixels identical, and LUT profiles convert within ΔE2000 ≤ 1.

#### T14.29.01 — Difference hash, near duplicates and PSL1408

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-053, FR-IMG-596, FR-IMG-680
- Files: src/PowerSharp.Imaging/Processing/DifferenceHash.cs, src/PowerSharp.Rendering/Images/NearDuplicateFinder.cs, src/PowerSharp.Rendering/Agent/Lint/NearDuplicateImageRule.cs
- Done when: `ComputeDifferenceHash` follows spec §6.11.4, `FindNearDuplicates(maxDistance)` groups images, and PSL1408 suggests `replaceImage` of the later image ref with the earlier one.
- Tests: tests/PowerSharp.Rendering.Tests/Images/NearDuplicateTests.cs with recompressed and resized copies, and the lint fix-verification test.

#### T14.29.02 — Saliency focal point

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-IMG-120, FR-IMG-596
- Files: src/PowerSharp.Imaging/Processing/Saliency.cs, src/PowerSharp.Rendering/Images/AutoFocalPoint.cs
- Done when: `EstimateSaliency` follows spec §6.4.4 deterministically and `FocalPointMode.Auto` uses it for cover crops (centre without the service).
- Tests: tests/PowerSharp.Imaging.Tests/Processing/SaliencyTests.cs checks focal points on images with off-centre subjects and determinism.

#### T14.29.03 — Content-aware compression

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-IMG-137
- Files: src/PowerSharp.Rendering/Images/Compression/ContentClassifier.cs
- Done when: With `ContentAware`, opaque photos become JPEG and opaque graphics PNG by the §6.5.4 classifier when that saves at least 10% of bytes.
- Tests: tests/PowerSharp.Rendering.Tests/Images/Compression/ContentClassifierTests.cs with screenshot and photo fixtures.

#### T14.29.04 — Lossless JPEG cropping and progressive JPEG

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-IMG-138, FR-IMG-275
- Files: src/PowerSharp.Imaging/Codecs/Jpeg/JpegLosslessCrop.cs, src/PowerSharp.Imaging/Codecs/Jpeg/JpegProgressiveEncoder.cs
- Done when: Deleting cropped areas of JPEGs crops in the DCT domain at MCU boundaries with residual crop fractions so visible pixels stay identical, and the encoder can write the progressive scan script of §6.4.8.
- Tests: tests/PowerSharp.Imaging.Tests/Codecs/Jpeg/LosslessCropTests.cs compares rendered pixels before and after, and progressive outputs decode to the same pixels as baseline encodes of the same coefficients.

#### T14.29.05 — LUT-based ICC profiles

- Status: done
- Estimate: L
- Depends on: none
- Spec: FR-IMG-615
- Files: src/PowerSharp.Imaging/Color/LutTransform.cs, src/PowerSharp.Imaging/Color/IccLutTags.cs
- Done when: `mft1`, `mft2`, `mAB ` and `mBA ` tags evaluate with tetrahedral interpolation for the requested intent, enabling CMYK, Lab and n-colour sources in `IccTransform` and the ICC path of FR-IMG-257.
- Tests: tests/PowerSharp.Imaging.Tests/Color/LutProfileTests.cs converts with CMYK printer and Lab profiles within ΔE2000 ≤ 1 of reference CMM values.

### S14.30 — Docs and samples

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S14.09, S14.16, S14.21
- Spec: FR-IMG-118..119, FR-IMG-130, FR-IMG-345, FR-IMG-618
- Story: As a new user, I want guides and samples for pictures and imaging, so that I can insert, crop, compress and convert images correctly the first time.
- Acceptance criteria:
  1. Guides cover pictures, SVG, linked images, compression, codecs, colour management, CCITT and limits.
  2. Samples run in CI.
  3. Every public imaging member has XML documentation citing its standard clause.

#### T14.30.01 — Pictures guide

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-IMG-118..119, FR-IMG-130
- Files: docs/guides/pictures.md
- Done when: The guide explains adding pictures with fit modes and focal points, placeholders, crops, SVG with fallbacks, linked images, compression and the picture operations, with runnable snippets.
- Tests: Snippets compile and run in tests/PowerSharp.Rendering.Tests/Docs/PicturesGuideSnippets.cs (PowerSharp.Docs.Tests does not exist).

#### T14.30.02 — Imaging guide

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-IMG-345, FR-IMG-618
- Files: docs/guides/imaging.md
- Done when: The guide covers `RasterImage` decoding and encoding, limits and diagnostics, ICC profiles and transforms, the CCITT codec with PDF-style parameters, metafile and SVG interpretation, and determinism caveats (Deflate).
- Tests: Snippets compile and run in tests/PowerSharp.Rendering.Tests/Docs/ImagingGuideSnippets.cs (PowerSharp.Docs.Tests does not exist).

#### T14.30.03 — Samples

- Status: done
- Estimate: S
- Depends on: T14.30.01
- Spec: FR-IMG-118, FR-IMG-130
- Files: samples/Pictures/InsertAndCrop/Program.cs, samples/Pictures/ExtractImages/Program.cs, samples/Pictures/CompressDeck/Program.cs
- Done when: Three samples (insert and crop into placeholders, extract all images, compress a deck) run in CI and produce the documented outputs.
- Tests: CI runs the samples and checks their output files exist and open.

#### T14.30.04 — XML documentation review

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-IMG-618, IR-IMG-004
- Files: src/PowerSharp/Pictures/*.cs, src/PowerSharp.Imaging/**/*.cs, src/PowerSharp.Primitives/Imaging/*.cs
- Done when: Every public member in the picture and imaging namespaces has a summary and, where behaviour follows a standard, remarks citing the clause, and the docs build has no warnings.
- Tests: The documentation build check in CI passes with warnings as errors.
