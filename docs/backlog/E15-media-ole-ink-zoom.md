# E15 — Media, OLE, ActiveX, ink and zoom

- Status: todo
- Milestones: M4, M6, M7
- Priority: P1
- Spec: [15-media-ole-ink-zoom.md](../spec/15-media-ole-ink-zoom.md)
- Depends on: E06, E07, E09, E14, E18, E21, E38
- Goal: Audio, video, captions, OLE objects, ActiveX controls, legacy diagrams, zoom objects, ink, 3D models, camera feeds and recordings are modeled, round-trip losslessly, render with posters, previews or placeholders, and are fully operable by agents, without ever decoding media or executing embedded content.

## Scope

Media assets and frames with trim, fade, bookmarks, captions and a playback facade; OLE objects and their embedded data; ActiveX controls; legacy diagrams with conversions; slide, section and summary zooms; InkML ink; glTF 3D models; camera feeds and slide recordings; their PPTX mapping, rendering contribution, operations, `DeckView` fields and lint; and the Enhancements of chapter 15 (media probing, SubRip import, caption generation hook, zoom previews, recordings listing). Media timing nodes are E20, which implements this epic's `IMediaTimingService` and depends on E15, so E20 is not listed above and no E15 item depends on E20. E24 composes the scenes these objects contribute to; the rendering stories depend on its stories directly. PPT and ODP mappings are E22 and E23; security scanning and sanitization are chapter 40 (E40).

## Exit criteria

1. Every P0 requirement of chapter 15 sections 4, 5, 7, 8 and 12 is implemented with tests passing on Tier 1 RIDs.
2. The media and objects corpus round-trips with no semantic diffs, and objects created by PowerSharp work in PowerPoint (media plays, OLE objects activate, zooms navigate).
3. Loading never reads media, OLE or model payloads (NFR-MED-001).
4. Every operation of chapter 15 §12.3 has a published schema and tests; every lint rule has fixtures.

## Stories

### S15.01 — Media assets and frames

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S09.01, S14.01, S01.07, S07.01
- Spec: IR-MED-001, IR-MED-004..006, FR-MED-001..008, FR-MED-020..029
- Story: As a document-generation developer, I want to add audio and video with trims, fades and bookmarks to slides, so that generated decks contain playable media.
- Acceptance criteria:
  1. Media assets are deduplicated by hash and never loaded into memory unless read.
  2. Audio and video frames expose every media property of chapter 15 §3.2.

#### T15.01.01 — Media assets and the media collection

- Status: done
- Estimate: S
- Depends on: T01.07.02, S07.01
- Spec: FR-MED-001, FR-MED-002, FR-MED-005, FR-MED-007, FR-MED-008, IR-MED-004
- Files: src/PowerSharp/Media/MediaAsset.cs, src/PowerSharp/Media/MediaAssetCollection.cs, src/PowerSharp/PublicAPI.Unshipped.txt
- Done when: `Presentation.Media` holds blob-backed assets deduplicated by content hash, `OpenRead` streams without copying, `RemoveUnused` drops unreferenced assets, and transition and hyperlink sounds can reference the same assets.
- Tests: tests/PowerSharp.Tests/Media/MediaAssetCollectionTests.cs checks deduplication, streaming (blob read counters) and unused removal.

#### T15.01.02 — Media signature detection

- Status: done
- Estimate: S
- Depends on: T15.01.01
- Spec: FR-MED-003, FR-MED-004
- Files: src/PowerSharp/Media/MediaSniffer.cs
- Done when: The signatures of chapter 15 §6.1 set kind, content type and extension; unrecognized data is rejected unless a content type is supplied.
- Tests: tests/PowerSharp.Tests/Media/MediaSnifferTests.cs uses header fixtures for every container.

#### T15.01.03 — Media frame classes

- Status: done
- Estimate: M
- Depends on: T15.01.01, S14.01
- Spec: IR-MED-001, IR-MED-005, IR-MED-006
- Files: src/PowerSharp/Media/MediaFrame.cs, src/PowerSharp/Media/AudioFrame.cs, src/PowerSharp/Media/VideoFrame.cs, src/PowerSharp/Media/MediaValues.cs
- Done when: `MediaFrame` derives from the chapter 14 picture frame, `AudioFrame` and `VideoFrame` are sealed, and the value records use `TimeSpan`, `Ratio` and `Length`.
- Tests: tests/PowerSharp.Tests/Media/MediaFrameTests.cs.

#### T15.01.04 — Media sources

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.01.03
- Spec: FR-MED-020, FR-MED-021, FR-MED-022, FR-MED-028, FR-MED-029
- Files: src/PowerSharp/Media/MediaSource.cs
- Done when: Embedded, linked, CD and embedded-wave sources work, switching between embedded and linked updates the frame, and linked targets are stored as written without resolution.
- Tests: tests/PowerSharp.Tests/Media/MediaSourceTests.cs.

#### T15.01.05 — Trim, fade and bookmarks

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.01.03
- Spec: FR-MED-023, FR-MED-024, FR-MED-025
- Files: src/PowerSharp/Media/MediaFrame.Timing.cs
- Done when: Trim and fade values validate as non-negative and within known durations; bookmarks stay sorted by time and unique by name.
- Tests: tests/PowerSharp.Tests/Media/MediaTimingValuesTests.cs.

#### T15.01.06 — Posters and media replacement

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.01.04
- Spec: FR-MED-026, FR-MED-027
- Files: src/PowerSharp/Media/MediaFrame.Replace.cs
- Done when: Poster and icon changes go through the picture fill; replacing media keeps frame, poster, playback and captions, clamps trims and drops bookmarks beyond the new duration.
- Tests: tests/PowerSharp.Tests/Media/MediaReplaceTests.cs.

### S15.02 — Media PPTX mapping

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S15.01, S09.02, S21.01, S21.02
- Spec: FR-MED-006, FR-MED-031, FR-MED-032, SR-MED-001..012, IR-MED-003
- Story: As a server developer, I want media read and written exactly as PowerPoint stores it, so that media survives a round trip and new media plays in PowerPoint.
- Acceptance criteria:
  1. Every media form in the corpus round-trips with no semantic diff.
  2. Media frames created by PowerSharp play in PowerPoint.

#### T15.02.01 — Legacy media element reader

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.01.04, T09.02.04
- Spec: SR-MED-001, SR-MED-002, SR-MED-003, SR-MED-004, SR-MED-005
- Files: src/PowerSharp/Formats/Pptx/Media/MediaElementReader.cs
- Done when: `a:videoFile`, `a:audioFile`, `a:quickTimeFile`, `a:wavAudioFile` and `a:audioCd` map to sources through internal and external relationships.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Media/MediaElementReaderTests.cs.

#### T15.02.02 — p14:media reader

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.02.01, T15.01.05
- Spec: SR-MED-006, SR-MED-007, SR-MED-008, SR-MED-009
- Files: src/PowerSharp/Formats/Pptx/Media/Office2010MediaReader.cs
- Done when: `p14:media` embed or link, trim, fade and bookmarks map; disagreements with the legacy element prefer `p14:media` and report `PS1502`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Media/Office2010MediaReaderTests.cs.

#### T15.02.03 — Media writer

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T15.02.02, S21.02
- Spec: SR-MED-010, SR-MED-011, SR-MED-012, FR-MED-006
- Files: src/PowerSharp/Formats/Pptx/Media/MediaWriter.cs
- Done when: Media frames are written with both relationships to one part per asset, content types and part names per SR-MED-011, and the media hyperlink action.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Media/MediaWriterTests.cs compares XML with PowerPoint-authored fixtures.

#### T15.02.04 — New media frame markup

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.02.03
- Spec: FR-MED-031, IR-MED-003
- Files: src/PowerSharp/Shapes/ShapeCollection.Media.cs
- Done when: `AddVideo` and `AddAudio` create frames with PowerPoint's markup (legacy element, `p14:media`, media action, poster or icon).
- Tests: tests/PowerSharp.Tests/Media/AddMediaTests.cs and a manual PowerPoint playback check recorded in the corpus.

#### T15.02.05 — Missing media parts

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T15.02.02
- Spec: FR-MED-032
- Files: src/PowerSharp/Formats/Pptx/Media/MediaElementReader.cs
- Done when: Frames whose media part or relationship is missing load with their picture and `PS1501`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Media/MissingMediaTests.cs.

### S15.03 — Playback facade

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S15.01
- Spec: IR-MED-007, FR-MED-040..045, SR-MED-014, TR-MED-010
- Story: As a developer, I want simple playback settings on media frames that PowerPoint stores in the timing tree, so that I can set autoplay, volume and looping without learning timing XML.
- Acceptance criteria:
  1. The facade works against any registered `IMediaTimingService` and degrades predictably without one.
  2. Operations and the typed API share the same path.

#### T15.03.01 — Playback value types

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T15.01.03
- Spec: FR-MED-042, FR-MED-043, FR-MED-044
- Files: src/PowerSharp/Media/MediaPlayback.cs, src/PowerSharp/Media/MediaVolume.cs
- Done when: `MediaPlayback`, `MediaStart` and `MediaVolume` (with presets) exist; full screen is rejected for audio.
- Tests: tests/PowerSharp.Tests/Media/MediaPlaybackValueTests.cs.

#### T15.03.02 — Timing service contract

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.03.01
- Spec: IR-MED-007, FR-MED-040, SR-MED-014
- Files: src/PowerSharp/Media/IMediaTimingService.cs, src/PowerSharp/Media/MediaServices.cs
- Done when: The service interface exists with registration on the presentation (set by E20's implementation), and `MediaFrame.Playback` delegates to it.
- Tests: tests/PowerSharp.Tests/Media/MediaTimingServiceTests.cs with a recording fake.

#### T15.03.03 — Defaults without a service

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T15.03.02
- Spec: FR-MED-041
- Files: src/PowerSharp/Media/MediaFrame.Playback.cs
- Done when: Reads return the documented defaults and writes throw `InvalidOperationException` naming the missing service.
- Tests: tests/PowerSharp.Tests/Media/PlaybackDefaultsTests.cs.

#### T15.03.04 — Shared path for operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.03.02
- Spec: FR-MED-045, TR-MED-010
- Files: src/PowerSharp/Agents/Operations/Media/MediaPlaybackApplier.cs
- Done when: The `setMediaPlayback` applier and `MediaFrame.Playback` use one code path through the service.
- Tests: tests/PowerSharp.Tests/Media/PlaybackSharedPathTests.cs asserts identical service calls from both entry points.

### S15.04 — Captions

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S15.02
- Spec: FR-MED-060..064, FR-MED-066, FR-MED-067, SR-MED-013, TR-MED-003
- Story: As an accessibility-minded author, I want closed captions on videos in WebVTT, validated and searchable, so that media meets WCAG 2.2 and agents can read what is said.
- Acceptance criteria:
  1. Invalid WebVTT is rejected with line numbers; caption tracks read from files are preserved even when invalid.
  2. Caption text appears in search and `DeckView`.

#### T15.04.01 — WebVTT parser

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-MED-061, FR-MED-062, TR-MED-003
- Files: src/PowerSharp/Media/Captions/WebVttParser.cs, src/PowerSharp/Media/Captions/WebVttDocument.cs
- Done when: The parser implements the rules of chapter 15 §6.4 (signature, blocks, timings, settings, NOTE, STYLE, REGION, cue text markup and character references) with line-numbered errors.
- Tests: tests/PowerSharp.Tests/Media/Captions/WebVttParserTests.cs covers each rule and error.

#### T15.04.02 — Caption track model

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.04.01, T15.01.03
- Spec: FR-MED-060, FR-MED-067
- Files: src/PowerSharp/Media/Captions/CaptionTrack.cs, src/PowerSharp/Media/Captions/CaptionTrackCollection.cs
- Done when: Tracks hold identifier, label, BCP 47 language and blob data; adding validates WebVTT; removing drops the part.
- Tests: tests/PowerSharp.Tests/Media/Captions/CaptionTrackCollectionTests.cs.

#### T15.04.03 — Caption PPTX mapping

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T15.04.02, T15.02.03
- Spec: SR-MED-013, FR-MED-063
- Files: src/PowerSharp/Formats/Pptx/Media/CaptionTrackMapping.cs, corpus/media/captions/README.md
- Done when: Caption tracks map to the [MS-PPTX] caption markup confirmed against Microsoft 365 files (chapter 15 §13 item 1), with unmodeled markup and invalid files preserved and `PS1503` reported.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Media/CaptionTrackMappingTests.cs round-trips Microsoft 365 fixtures.

#### T15.04.04 — SubRip import

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.04.02
- Spec: FR-MED-064, TR-MED-003
- Files: src/PowerSharp/Media/Captions/SrtConverter.cs
- Done when: SubRip files convert to valid WebVTT per chapter 15 §6.4.
- Tests: tests/PowerSharp.Tests/Media/Captions/SrtConverterTests.cs converts representative files, including malformed numbering and comma or period millisecond separators.

#### T15.04.05 — Caption text for search and agents

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.04.02
- Spec: FR-MED-066
- Files: src/PowerSharp/Media/Captions/CaptionText.cs, src/PowerSharp/Search/CaptionTextSource.cs
- Done when: Plain caption text is exposed to the text search and to `DeckView` as untrusted document text.
- Tests: tests/PowerSharp.Tests/Media/Captions/CaptionTextTests.cs.

### S15.05 — Caption generation hook

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S15.04
- Spec: IR-MED-007, FR-MED-065
- Story: As an AI developer, I want PowerSharp to call my speech-to-text generator and attach validated captions, so that every video can get captions automatically.
- Acceptance criteria:
  1. Generated WebVTT is validated before it is attached.
  2. The contract is provider-neutral and implemented in `PowerSharp.Ai` (chapter 39).

#### T15.05.01 — Generator contract

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T15.04.02
- Spec: IR-MED-007
- Files: src/PowerSharp/Media/Captions/ICaptionGenerator.cs, src/PowerSharp/Media/Captions/CaptionGenerationRequest.cs
- Done when: The interface and request record (language hint, label, maximum cue length) exist in the core package.
- Tests: Compile-only plus the fake generator of T15.05.03.

#### T15.05.02 — GenerateAsync flow

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.05.01
- Spec: FR-MED-065
- Files: src/PowerSharp/Media/Captions/CaptionTrackCollection.Generate.cs
- Done when: The media stream and content type are passed to the generator, the result is validated, and a track is added; cancellation and generator exceptions propagate without changing the deck.
- Tests: tests/PowerSharp.Tests/Media/Captions/CaptionGenerationTests.cs.

#### T15.05.03 — Fake generator tests

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T15.05.02
- Spec: FR-MED-065
- Files: tests/PowerSharp.Tests/Media/Captions/FakeCaptionGenerator.cs
- Done when: A scripted generator covers valid output, invalid output (rejected) and cancellation.
- Tests: tests/PowerSharp.Tests/Media/Captions/CaptionGenerationTests.cs uses it.

### S15.06 — Media probing and posters

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S15.01
- Spec: FR-MED-080..083, NFR-MED-002
- Story: As an AI agent, I want to know media durations and sizes without decoding, and to supply posters, so that I can describe and fix media slides.
- Acceptance criteria:
  1. Probing reports duration and size for every container with a licensed sample.
  2. Probing reads at most 4 MiB and never decodes.

#### T15.06.01 — ISO base media probing

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T15.01.02
- Spec: FR-MED-080, FR-MED-081
- Files: src/PowerSharp/Media/Probing/IsoBmffProbe.cs, src/PowerSharp/Media/Probing/MediaProbeInfo.cs
- Done when: `mvhd`, `tkhd` and `stsd` give duration, dimensions, frame rate hints and codec identifiers, seeking to a trailing `moov`, within the read budget.
- Tests: tests/PowerSharp.Tests/Media/Probing/IsoBmffProbeTests.cs with front and trailing `moov` fixtures and truncated files.

#### T15.06.02 — RIFF and ASF probing

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.06.01
- Spec: FR-MED-080
- Files: src/PowerSharp/Media/Probing/RiffProbe.cs, src/PowerSharp/Media/Probing/AsfProbe.cs
- Done when: WAVE, AVI and ASF headers give duration, dimensions, channels, sample rates and codecs.
- Tests: tests/PowerSharp.Tests/Media/Probing/RiffAsfProbeTests.cs.

#### T15.06.03 — MPEG audio probing

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.06.01
- Spec: FR-MED-080
- Files: src/PowerSharp/Media/Probing/MpegAudioProbe.cs
- Done when: MP3 duration comes from Xing or VBRI headers, else from size and bitrate after skipping ID3 tags.
- Tests: tests/PowerSharp.Tests/Media/Probing/MpegAudioProbeTests.cs.

#### T15.06.04 — Poster helpers

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T15.01.06
- Spec: FR-MED-082, FR-MED-083
- Files: src/PowerSharp/Media/MediaFrame.Poster.cs
- Done when: `SetPoster` accepts an image and frames without a poster report that the placeholder will render.
- Tests: tests/PowerSharp.Tests/Media/PosterTests.cs.

### S15.07 — OLE object model and PPTX mapping

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S09.02, S14.01, S06.04
- Spec: FR-MED-090..093, FR-MED-099, SR-MED-020..026, IR-MED-002
- Story: As a server developer, I want embedded and linked OLE objects read and written in both PowerPoint forms with their previews, so that workbooks and documents embedded in decks survive editing.
- Acceptance criteria:
  1. Both OLE forms in the corpus round-trip with no semantic diff.
  2. Previews render through the picture pipeline.

#### T15.07.01 — OLE object frame model

- Status: done
- Estimate: S
- Depends on: T09.01.08
- Spec: FR-MED-090, IR-MED-002
- Files: src/PowerSharp/Objects/OleObjectFrame.cs, src/PowerSharp/Objects/OleObjectSource.cs
- Done when: The sealed `GraphicFrame` subclass exposes ProgID, name, display-as-icon, source, preview, preview title and color-scheme following.
- Tests: tests/PowerSharp.Tests/Objects/OleObjectFrameTests.cs.

#### T15.07.02 — Office 2010 form reader

- Status: done
- Estimate: M
- Depends on: T15.07.01, T09.02.03
- Spec: SR-MED-020, SR-MED-021, SR-MED-022, SR-MED-023, SR-MED-024
- Files: src/PowerSharp/Formats/Pptx/Objects/OleObjectReader.cs
- Done when: `p:oleObj` attributes, `p:embed`/`p:link`, the `p:pic` preview and the embedded or linked relationship map to the model.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Objects/OleObjectReaderTests.cs.

#### T15.07.03 — VML form

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T15.07.02, T09.02.06
- Spec: FR-MED-091, SR-MED-025
- Files: src/PowerSharp/Formats/Pptx/Objects/OleVmlForm.cs, src/PowerSharp/Formats/Pptx/Vml/VmlDrawingPart.cs
- Done when: The VML choice and its VML drawing shape are preserved; frame changes update the VML shape's position and size.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Objects/OleVmlFormTests.cs.

#### T15.07.04 — OLE writer

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.07.02
- Spec: SR-MED-026, FR-MED-091
- Files: src/PowerSharp/Formats/Pptx/Objects/OleObjectWriter.cs
- Done when: Objects are written in the Office 2010 form with parts named per SR-MED-026, keeping a VML choice that was read.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Objects/OleObjectWriterTests.cs.

#### T15.07.05 — Linked objects

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T15.07.02
- Spec: FR-MED-092
- Files: src/PowerSharp/Objects/OleObjectFrame.Link.cs
- Done when: External targets and update flags round-trip and resolve only through `IResourceResolver`.
- Tests: tests/PowerSharp.Tests/Objects/LinkedOleTests.cs.

#### T15.07.06 — Display as icon

- Status: done
- Estimate: S
- Depends on: T15.07.01
- Spec: FR-MED-093, FR-MED-099
- Files: src/PowerSharp/Objects/OleObjectFrame.Display.cs, src/PowerSharp/Objects/IOleIconRenderer.cs
- Done when: Toggling icon display keeps the preview unless one is supplied, uses a registered icon renderer when switching to icon, and otherwise marks the preview stale.
- Tests: tests/PowerSharp.Tests/Objects/OleDisplayTests.cs.

### S15.08 — OLE embedded data

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S15.07, S06.04
- Spec: FR-MED-094..096, FR-MED-110..117, SR-MED-027, SR-MED-028, IR-MED-003
- Story: As a content-processing developer, I want to extract, replace and create embedded files, workbooks and documents, so that I can update or audit the data behind OLE objects.
- Acceptance criteria:
  1. Extraction returns the original file for packages and OOXML embeddings.
  2. Objects created by PowerSharp activate the right application in PowerPoint.

#### T15.08.01 — Classification and CompObj parsing

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: S06.04, T15.07.02
- Spec: FR-MED-110, FR-MED-111
- Files: src/PowerSharp/Objects/Ole/OleEmbeddedData.cs, src/PowerSharp/Objects/Ole/CompObjStream.cs
- Done when: Data is classified by signature and relationship type, and `\1CompObj` and the root CLSID are read without loading other streams.
- Tests: tests/PowerSharp.Tests/Objects/Ole/CompObjStreamTests.cs.

#### T15.08.02 — Package native data

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.08.01
- Spec: FR-MED-112
- Files: src/PowerSharp/Objects/Ole/Ole10NativeStream.cs
- Done when: The package layout of chapter 15 §6.6 is parsed with and without Unicode variants, exposing label, paths and data.
- Tests: tests/PowerSharp.Tests/Objects/Ole/Ole10NativeStreamTests.cs with team-made package fixtures.

#### T15.08.03 — Native data extraction

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.08.02
- Spec: FR-MED-113
- Files: src/PowerSharp/Objects/Ole/NativeDataExtractor.cs, src/PowerSharp/Objects/Ole/NativeStreamTable.data.cs
- Done when: `OpenNativeData` follows the table of chapter 15 §6.7, streaming from the blob store.
- Tests: tests/PowerSharp.Tests/Objects/Ole/NativeDataExtractorTests.cs covers each table row.

#### T15.08.04 — Package object writer

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T15.08.02, T15.07.04
- Spec: FR-MED-094, FR-MED-115, SR-MED-027
- Files: src/PowerSharp/Objects/Ole/PackageObjectWriter.cs
- Done when: Any file embeds as a deterministic compound file with `\1Ole`, `\1CompObj`, `\1Ole10Native` and the Package CLSID, with an icon preview and the file name as label.
- Tests: tests/PowerSharp.Tests/Objects/Ole/PackageObjectWriterTests.cs checks byte determinism and read-back; manual PowerPoint activation recorded in the corpus.

#### T15.08.05 — OOXML and linked embedding

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.08.04
- Spec: FR-MED-095, FR-MED-096, SR-MED-028, IR-MED-003
- Files: src/PowerSharp/Objects/Ole/OoxmlEmbedding.cs, src/PowerSharp/Shapes/ShapeCollection.Ole.cs
- Done when: `ShapeCollection.AddOleObject` embeds workbooks, documents and presentations as package parts with the ProgIDs of SR-MED-028 (other files through the Package writer) and creates linked objects with a ProgID and optional preview.
- Tests: tests/PowerSharp.Tests/Objects/Ole/OoxmlEmbeddingTests.cs.

#### T15.08.06 — Replacement and invalid storages

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.08.04
- Spec: FR-MED-114, FR-MED-116, FR-MED-117
- Files: src/PowerSharp/Objects/OleObjectFrame.Replace.cs
- Done when: `ReplaceData` swaps the part and ProgID under the preview policy; invalid compound files are preserved with `PS1504`; no code path activates embedded content.
- Tests: tests/PowerSharp.Tests/Objects/OleReplaceTests.cs.

### S15.09 — ActiveX controls

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S09.02, S06.04, S14.01
- Spec: FR-MED-130..136, SR-MED-040..043, IR-MED-003
- Story: As a server developer, I want ActiveX controls preserved and their property bags editable, so that interactive decks survive processing.
- Acceptance criteria:
  1. All four persistence kinds round-trip byte for byte.
  2. Property-bag edits round-trip and open in PowerPoint.

#### T15.09.01 — Control model

- Status: done
- Estimate: S
- Depends on: S07.01
- Spec: FR-MED-130, IR-MED-003
- Files: src/PowerSharp/Objects/ActiveXControl.cs, src/PowerSharp/Objects/ActiveXControlCollection.cs
- Done when: `Slide.Controls` holds controls with name, class ID, persistence, properties, binary data, frame and fallback.
- Tests: tests/PowerSharp.Tests/Objects/ActiveXControlTests.cs.

#### T15.09.02 — Control part mapping

- Status: done
- Estimate: M
- Depends on: T15.09.01, S21.01
- Spec: SR-MED-040, SR-MED-041, SR-MED-042
- Files: src/PowerSharp/Formats/Pptx/Objects/ActiveXControlMapping.cs
- Done when: `p:control`, the control part and binary parts map both ways with their relationships and content types.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Objects/ActiveXControlMappingTests.cs.

#### T15.09.03 — Property-bag editing

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.09.02
- Spec: FR-MED-131
- Files: src/PowerSharp/Objects/ActiveXControl.Properties.cs
- Done when: `ax:ocxPr` pairs are editable in order with font and picture properties preserved read-only.
- Tests: tests/PowerSharp.Tests/Objects/ActiveXPropertyBagTests.cs.

#### T15.09.04 — Binary persistence and Forms 2.0 decoding

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T15.09.02
- Spec: FR-MED-132
- Files: src/PowerSharp/Objects/Forms/FormsControlDecoder.cs
- Done when: Binary persistence is preserved byte for byte, and Forms 2.0 controls (command button, text box, label, check box, option button, combo box, list box, toggle button, scroll bar, spin button, image) expose decoded properties read-only per [MS-OFORMS].
- Tests: tests/PowerSharp.Tests/Objects/Forms/FormsControlDecoderTests.cs with team-made fixtures.

#### T15.09.05 — Frames, VML shapes and removal

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.09.02, T15.07.03
- Spec: FR-MED-133, FR-MED-135, SR-MED-043
- Files: src/PowerSharp/Objects/ActiveXControl.Frame.cs
- Done when: Frames come from the fallback picture or VML shape and update both; removal deletes parts, relationships and the VML shape.
- Tests: tests/PowerSharp.Tests/Objects/ActiveXFrameTests.cs.

#### T15.09.06 — Windows Media Player control

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.09.03
- Spec: FR-MED-134
- Files: src/PowerSharp/Objects/WindowsMediaPlayerTemplate.data.cs
- Done when: `AddWindowsMediaPlayer` creates the control from the team-authored property template recorded from PowerPoint output.
- Tests: tests/PowerSharp.Tests/Objects/WindowsMediaPlayerTests.cs.

### S15.10 — Legacy diagrams

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S09.02, S18.01
- Spec: FR-MED-150..153, SR-MED-050, IR-MED-002
- Story: As a user with old decks, I want Office 2003 diagrams preserved and convertible to shapes or SmartArt, so that old content stays usable.
- Acceptance criteria:
  1. Legacy diagrams round-trip byte for byte.
  2. Conversion to a group keeps all text and approximate geometry.

#### T15.10.01 — Recognition and preservation

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T15.07.03
- Spec: FR-MED-150, FR-MED-151, SR-MED-050, IR-MED-002
- Files: src/PowerSharp/Objects/LegacyDiagramFrame.cs, src/PowerSharp/Formats/Pptx/Objects/LegacyDiagramMapping.cs, corpus/objects/legacy-diagrams/README.md
- Done when: Compatibility graphic frames pointing at VML diagram shapes become sealed `LegacyDiagramFrame` instances with their kind, confirmed on PowerPoint-converted files, and every related part is preserved.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Objects/LegacyDiagramMappingTests.cs.

#### T15.10.02 — VML subset converter

- Status: in-progress (claude, 2026-12-22)
- Estimate: L
- Depends on: T15.10.01
- Spec: FR-MED-152
- Files: src/PowerSharp/Objects/Vml/VmlToDrawingMl.cs, src/PowerSharp/Objects/Vml/VmlShapeTypeTable.data.cs
- Done when: The VML subset of chapter 15 §6.9 converts to DrawingML shapes with a team-authored shape-type table; other VML reports `PS1507`.
- Tests: tests/PowerSharp.Tests/Objects/Vml/VmlToDrawingMlTests.cs.

#### T15.10.03 — ConvertToGroup

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.10.02
- Spec: FR-MED-152
- Files: src/PowerSharp/Objects/LegacyDiagramFrame.Convert.cs
- Done when: The frame is replaced by a group of converted shapes at the same z position with text kept.
- Tests: tests/PowerSharp.Tests/Objects/LegacyDiagramConvertTests.cs.

#### T15.10.04 — ConvertToSmartArt

- Status: todo
- Estimate: M
- Depends on: T15.10.02, S18.01
- Spec: FR-MED-153
- Files: src/PowerSharp/Objects/LegacyDiagramToSmartArt.cs
- Done when: The six diagram kinds map to the team-chosen SmartArt layouts with node text and hierarchy.
- Tests: tests/PowerSharp.Tests/Objects/LegacyDiagramToSmartArtTests.cs.

### S15.11 — Zoom objects

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S09.02, S07.03, S14.01
- Spec: FR-MED-160..165, FR-MED-168, FR-MED-169, SR-MED-060..064, IR-MED-002, IR-MED-003
- Story: As a presenter, I want slide, section and summary zooms created and edited, so that non-linear navigation works in generated decks.
- Acceptance criteria:
  1. Zooms created by PowerSharp navigate correctly in PowerPoint.
  2. Stale targets are reported and still render.

#### T15.11.01 — Zoom model

- Status: done
- Estimate: M
- Depends on: T09.01.08, S07.03
- Spec: FR-MED-160, FR-MED-161, FR-MED-162, IR-MED-002, IR-MED-003
- Files: src/PowerSharp/Objects/Zoom/ZoomFrame.cs, src/PowerSharp/Objects/Zoom/SlideZoomFrame.cs, src/PowerSharp/Objects/Zoom/SectionZoomFrame.cs, src/PowerSharp/Objects/Zoom/SummaryZoomFrame.cs, src/PowerSharp/Objects/Zoom/SummaryZoomItem.cs
- Done when: The zoom classes of chapter 15 §3.2 exist as sealed `GraphicFrame` subclasses with targets, options, images, layouts and items, created by `AddSlideZoom`, `AddSectionZoom` and `AddSummaryZoom` on `ShapeCollection`.
- Tests: tests/PowerSharp.Tests/Objects/Zoom/ZoomModelTests.cs.

#### T15.11.02 — Slide and section zoom mapping

- Status: done
- Estimate: M
- Depends on: T15.11.01, T09.02.06
- Spec: SR-MED-060, SR-MED-061
- Files: src/PowerSharp/Formats/Pptx/Objects/ZoomMapping.cs, corpus/objects/zoom/README.md
- Done when: Slide and section zoom extensions map both ways with names confirmed against the latest [MS-PPTX] (chapter 15 §13 item 5).
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Objects/ZoomMappingTests.cs with Microsoft 365 fixtures.

#### T15.11.03 — Summary zoom mapping

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.11.02
- Spec: SR-MED-062
- Files: src/PowerSharp/Formats/Pptx/Objects/SummaryZoomMapping.cs
- Done when: Layout and items with bounds, titles, descriptions and options map both ways.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Objects/SummaryZoomMappingTests.cs.

#### T15.11.04 — AlternateContent and fallbacks

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.11.02, T09.02.08
- Spec: FR-MED-163, SR-MED-063, SR-MED-064
- Files: src/PowerSharp/Formats/Pptx/Objects/ZoomFallbackGenerator.cs
- Done when: New zooms are written in AlternateContent with a fallback picture that jumps to the target, deterministic identifiers, and a fallback generator registered for edited zooms.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Objects/ZoomFallbackTests.cs and a manual PowerPoint navigation check.

#### T15.11.05 — Target maintenance

- Status: done
- Estimate: S
- Depends on: T15.11.01
- Spec: FR-MED-164, FR-MED-165
- Files: src/PowerSharp/Objects/Zoom/ZoomTargetTracker.cs
- Done when: Deleted targets mark zooms stale with `PS1508`, and section zooms follow sections by identity when slides move.
- Tests: tests/PowerSharp.Tests/Objects/Zoom/ZoomTargetTrackerTests.cs.

#### T15.11.06 — Summary grid layout and frame formatting

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.11.03, S10.01
- Spec: FR-MED-168, FR-MED-169
- Files: src/PowerSharp/Objects/Zoom/SummaryZoomLayoutEngine.cs
- Done when: Items lay out by the grid rule of chapter 15 §6.10 and zoom outlines and effects use the chapter 10 formatting model.
- Tests: tests/PowerSharp.Tests/Objects/Zoom/SummaryZoomLayoutTests.cs.

### S15.12 — Ink model and InkML

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S09.02
- Spec: FR-MED-180..187, FR-MED-189, SR-MED-070..074, IR-MED-002, IR-MED-003
- Story: As a user of pen input, I want ink read, edited and written as InkML with brushes and Microsoft 365 effects, so that handwritten annotations survive processing.
- Acceptance criteria:
  1. Ink from Microsoft 365 round-trips with unedited traces byte-stable.
  2. Traces added through the API render and open in PowerPoint.

#### T15.12.01 — Ink model

- Status: done
- Estimate: S
- Depends on: T09.01.08
- Spec: FR-MED-180, FR-MED-184, IR-MED-002
- Files: src/PowerSharp/Objects/Ink/InkShape.cs, src/PowerSharp/Objects/Ink/InkActionsShape.cs, src/PowerSharp/Objects/Ink/InkTrace.cs, src/PowerSharp/Objects/Ink/InkBrush.cs
- Done when: Ink shapes and ink-actions shapes (sealed `ContentPart` subclasses), traces, points and brushes exist; content parts without traces become ink-actions shapes.
- Tests: tests/PowerSharp.Tests/Objects/Ink/InkModelTests.cs.

#### T15.12.02 — InkML definitions reader

- Status: done
- Estimate: M
- Depends on: T15.12.01
- Spec: FR-MED-181, SR-MED-071
- Files: src/PowerSharp/Formats/InkML/InkMLReader.cs, src/PowerSharp/Formats/InkML/InkContext.cs
- Done when: Contexts, canvases, canvas transforms, trace formats with channels, channel properties, brushes, trace groups and annotations are read with `XmlReader`.
- Tests: tests/PowerSharp.Tests/Formats/InkML/InkMLReaderTests.cs.

#### T15.12.03 — Trace data decoding

- Status: done
- Estimate: M
- Depends on: T15.12.02
- Spec: FR-MED-182
- Files: src/PowerSharp/Formats/InkML/TraceDataDecoder.cs
- Done when: Explicit, first-difference and second-difference values, missing channel values and per-trace state decode as InkML specifies, span-based and allocation-light.
- Tests: tests/PowerSharp.Tests/Formats/InkML/TraceDataDecoderTests.cs with the encoding examples of the InkML recommendation rewritten by the team.

#### T15.12.04 — Coordinate mapping

- Status: done
- Estimate: S
- Depends on: T15.12.03
- Spec: FR-MED-183
- Files: src/PowerSharp/Objects/Ink/InkCoordinateMapper.cs
- Done when: Channel units, resolutions and canvas transforms convert to EMU and map onto the content part's box per chapter 15 §6.11, confirmed against PowerPoint 2019 (Microsoft 365 stays in open question 6 of the chapter).
- Tests: tests/PowerSharp.Tests/Objects/Ink/InkCoordinateMapperTests.cs.

#### T15.12.05 — Brushes and ink effects

- Status: done
- Estimate: S
- Depends on: T15.12.02
- Spec: FR-MED-184, FR-MED-185, SR-MED-072
- Files: src/PowerSharp/Formats/InkML/BrushPropertyMapper.cs
- Done when: Standard brush properties and Office ink-effect properties map to `InkBrush` and `InkEffect`, unknown tokens kept raw.
- Tests: tests/PowerSharp.Tests/Formats/InkML/BrushPropertyMapperTests.cs with a fixture per ink effect.

#### T15.12.06 — InkML writer and editing

- Status: done
- Estimate: M
- Depends on: T15.12.03, T15.12.05
- Spec: FR-MED-187, SR-MED-070, SR-MED-073, IR-MED-003
- Files: src/PowerSharp/Formats/InkML/InkMLWriter.cs, src/PowerSharp/Objects/Ink/InkShape.Editing.cs
- Done when: `ShapeCollection.AddInk` creates ink shapes; adding traces and changing brushes write valid InkML in PowerPoint's channel layout while unedited traces stay byte-stable; new ink parts use the confirmed relationship type.
- Tests: tests/PowerSharp.Tests/Formats/InkML/InkMLWriterTests.cs.

#### T15.12.07 — Annotations, ink actions and recordings

- Status: done
- Estimate: S
- Depends on: T15.12.02
- Spec: FR-MED-186, FR-MED-189, SR-MED-074
- Files: src/PowerSharp/Formats/InkML/InkMLReader.cs, src/PowerSharp/Formats/Pptx/Objects/InkContentPartMapping.cs
- Done when: Annotations and Office metadata are preserved, ink actions keep their content, recorded ink keeps its timing references, and ink content parts keep their AlternateContent fallback.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Objects/InkContentPartMappingTests.cs.

### S15.13 — 3D models

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S09.02, S14.01
- Spec: FR-MED-200..206, FR-MED-208, SR-MED-080, SR-MED-081, IR-MED-002, IR-MED-003
- Story: As a deck author, I want embedded 3D models preserved, validated and described, with posters kept consistent, so that Microsoft 365 3D content survives processing and renders as an image.
- Acceptance criteria:
  1. 3D models from Microsoft 365 round-trip with no semantic diff and render their posters.
  2. Invalid GLB data is rejected in operations and preserved on read.

#### T15.13.01 — GLB validator

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-MED-201
- Files: src/PowerSharp/Media/Models/GlbValidator.cs
- Done when: The header and chunk checks of chapter 15 §6.12 run on a stream without loading the BIN chunk, with precise failure reasons.
- Tests: tests/PowerSharp.Tests/Media/Models/GlbValidatorTests.cs with valid models of redistributable license and crafted invalid files.

#### T15.13.02 — Model information

- Status: done
- Estimate: S
- Depends on: T15.13.01
- Spec: FR-MED-202
- Files: src/PowerSharp/Media/Models/Model3DInfoReader.cs
- Done when: Generator, counts, extensions and default-scene bounds come from the JSON chunk with System.Text.Json under depth and size limits.
- Tests: tests/PowerSharp.Tests/Media/Models/Model3DInfoReaderTests.cs.

#### T15.13.03 — 3D model frame and mapping

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T15.13.02, T09.02.06
- Spec: FR-MED-200, SR-MED-080, SR-MED-081, IR-MED-002
- Files: src/PowerSharp/Media/Models/Model3DFrame.cs, src/PowerSharp/Formats/Pptx/Media/Model3DMapping.cs, corpus/media/model3d/README.md
- Done when: `Model3DFrame` is a sealed `GraphicFrame` subclass; the 3D-model extension maps view parameters, lights, poster and part with names confirmed against the latest [MS-ODRAWXML] (chapter 15 §13 item 5), preserving unmodeled elements and the AlternateContent fallback.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Media/Model3DMappingTests.cs with Microsoft 365 fixtures.

#### T15.13.04 — View changes and model replacement

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.13.03
- Spec: FR-MED-204, FR-MED-205
- Files: src/PowerSharp/Media/Models/Model3DFrame.Editing.cs
- Done when: View changes and model replacement keep the GLB or validate the new one, mark the poster stale, and report `PS1510`.
- Tests: tests/PowerSharp.Tests/Media/Models/Model3DEditingTests.cs.

#### T15.13.05 — New models and animations

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.13.03
- Spec: FR-MED-206, FR-MED-208, IR-MED-003
- Files: src/PowerSharp/Shapes/ShapeCollection.Models.cs
- Done when: `AddModel3D` writes AlternateContent with a fallback picture (poster or placeholder), and 3D-model animations are preserved.
- Tests: tests/PowerSharp.Tests/Media/Models/AddModel3DTests.cs.

### S15.14 — Camera feeds and recordings

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S15.02, S14.01
- Spec: FR-MED-030, FR-MED-220..223, SR-MED-090, SR-MED-091
- Story: As a deck author using Microsoft 365, I want Cameo objects and slide recordings preserved and listed, so that recorded presentations survive processing and agents can review them.
- Acceptance criteria:
  1. Decks with Cameo objects and slide recordings round-trip with no semantic diff.
  2. Recordings are listed per slide with durations.

#### T15.14.01 — Camera feed recognition

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T09.02.04, S14.01
- Spec: FR-MED-220, SR-MED-090
- Files: src/PowerSharp/Media/CameraFeedFrame.cs, src/PowerSharp/Formats/Pptx/Media/CameraFeedMapping.cs, corpus/media/cameo/README.md
- Done when: Camera-feed objects are recognized from their extension (confirmed on Microsoft 365 files), modeled as `CameraFeedFrame` and preserved verbatim.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Media/CameraFeedMappingTests.cs.

#### T15.14.02 — Narration and recording identification

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.02.02, T15.03.02
- Spec: FR-MED-030, SR-MED-091
- Files: src/PowerSharp/Media/MediaOriginDetector.cs
- Done when: `IsNarration` comes from the timing service and `Origin` from recording markup confirmed on Microsoft 365 files.
- Tests: tests/PowerSharp.Tests/Media/MediaOriginDetectorTests.cs.

#### T15.14.03 — Recording round-trip

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.14.02
- Spec: FR-MED-222
- Files: tests/PowerSharp.Conformance/Media/RecordingRoundTripTests.cs, corpus/media/recordings/README.md
- Done when: Decks recorded with narration, presenter video and ink round-trip with media, timing and extensions unchanged.
- Tests: The conformance test itself.

#### T15.14.04 — Recordings listing

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.14.02, T15.06.01
- Spec: FR-MED-223
- Files: src/PowerSharp/Media/RecordingCatalog.cs
- Done when: `Presentation.Recordings` lists per slide the narration, presenter video and ink with probed durations.
- Tests: tests/PowerSharp.Tests/Media/RecordingCatalogTests.cs.

### S15.15 — Rendering contribution

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S15.01, S15.07, S15.11, S15.12, S24.01, S24.05
- Spec: FR-MED-082, FR-MED-098, FR-MED-136, FR-MED-154, FR-MED-188, FR-MED-203, FR-MED-221, RR-MED-001..008, RR-MED-010..017
- Story: As a rendering developer, I want media, OLE objects, controls, zooms, ink, 3D models and camera feeds drawn with their images or deterministic placeholders, so that exports never show holes.
- Acceptance criteria:
  1. Display-list snapshots exist for every object kind and fallback path.
  2. Plain ink and zoom frames meet RR-MED-018 against PowerPoint references.

#### T15.15.01 — Placeholders

- Status: todo
- Estimate: S
- Depends on: T24.07.01
- Spec: RR-MED-002, FR-MED-082
- Files: src/PowerSharp.Rendering/Scene/Objects/ObjectPlaceholders.cs
- Done when: The six team-authored placeholder drawings of chapter 15 §6.13 render as vector content scaled to the frame.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Objects/ObjectPlaceholderTests.cs snapshots each placeholder.

#### T15.15.02 — Media frames

- Status: todo
- Estimate: S
- Depends on: T15.15.01, S24.05
- Spec: RR-MED-001, RR-MED-003
- Files: src/PowerSharp.Rendering/Scene/Objects/MediaFrameRenderer.cs
- Done when: Posters and icons render as pictures, placeholders replace missing images, and hide-when-not-playing media are omitted only with slide-show semantics.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Objects/MediaFrameRendererTests.cs.

#### T15.15.03 — OLE, ActiveX, 3D and camera-feed frames

- Status: todo
- Estimate: S
- Depends on: T15.15.01, S24.05, S14.05
- Spec: RR-MED-004, RR-MED-005, RR-MED-014, RR-MED-015, FR-MED-098, FR-MED-136, FR-MED-203, FR-MED-221
- Files: src/PowerSharp.Rendering/Scene/Objects/ObjectFrameRenderer.cs
- Done when: Previews, fallback pictures and posters render (EMF and WMF through chapter 14), with placeholders and diagnostics for missing images.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Objects/ObjectFrameRendererTests.cs.

#### T15.15.04 — Zoom frames and links

- Status: todo
- Estimate: S
- Depends on: T15.11.01, S24.05
- Spec: RR-MED-007, RR-MED-008, RR-MED-017
- Files: src/PowerSharp.Rendering/Scene/Objects/ZoomRenderer.cs
- Done when: Zoom images render clipped to the zoom geometry with frame formatting, summary items at their bounds, and link regions to target pages.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Objects/ZoomRendererTests.cs.

#### T15.15.05 — Ink strokes

- Status: todo
- Estimate: M
- Depends on: T15.12.04, S03.03
- Spec: RR-MED-010, RR-MED-011, RR-MED-013, FR-MED-188
- Files: src/PowerSharp.Rendering/Scene/Objects/InkRenderer.cs, src/PowerSharp.Rendering/Scene/Objects/InkStrokeBuilder.cs
- Done when: Traces become smoothed variable-width outlines per chapter 15 §6.11 with tips, transparency and multiply-blended highlighters; invalid ink renders its fallback.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Objects/InkRendererTests.cs.

#### T15.15.06 — Ink effect textures

- Status: todo
- Priority: P2
- Estimate: M
- Depends on: T15.15.05
- Spec: RR-MED-012
- Files: src/PowerSharp.Rendering/Scene/Objects/InkEffectTextures.cs, src/PowerSharp.Rendering/Scene/Objects/InkEffectBaseColors.data.cs
- Done when: Each of the eight ink effects renders with a team-authored procedural texture, with base colors used until then.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Objects/InkEffectTextureTests.cs checks determinism and visual similarity with Microsoft 365 renders (SSIM ≥ 0.85).

#### T15.15.07 — Legacy diagram rendering

- Status: todo
- Estimate: S
- Depends on: T15.10.02
- Spec: RR-MED-006, FR-MED-154
- Files: src/PowerSharp.Rendering/Scene/Objects/LegacyDiagramRenderer.cs
- Done when: Legacy diagrams render their converted group, cached per render session, or nothing with `PS1507`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Objects/LegacyDiagramRendererTests.cs.

#### T15.15.08 — Structure tags

- Status: todo
- Estimate: XS
- Depends on: T15.15.03
- Spec: RR-MED-016
- Files: src/PowerSharp.Rendering/Scene/Objects/ObjectStructureTagger.cs
- Done when: Media, OLE objects, 3D models, ink and zooms are wrapped in `Figure` tags with their alternative text.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Objects/ObjectStructureTaggerTests.cs.

### S15.16 — Zoom image refresh and live previews

- Status: todo
- Milestone: M4
- Priority: P2
- Depends on: S15.11, S15.15
- Spec: FR-MED-097, FR-MED-166, FR-MED-167, RR-MED-009
- Story: As an AI agent editing slides, I want zoom previews and embedded-presentation previews regenerated from current content, so that navigation images never go stale.
- Acceptance criteria:
  1. Refreshed zoom images match a render of the target slide.
  2. Live previews are opt-in through render options.

#### T15.16.01 — Zoom image renderer

- Status: todo
- Estimate: S
- Depends on: T15.15.04
- Spec: FR-MED-166
- Files: src/PowerSharp.Rendering/Objects/ZoomImageRenderer.cs
- Done when: `RefreshImage` renders the target slide (or section's first slide) at the frame's aspect, without background when `ShowBackground` is false, and stores it as the zoom image.
- Tests: tests/PowerSharp.Rendering.Tests/Objects/ZoomImageRendererTests.cs.

#### T15.16.02 — Live preview option

- Status: todo
- Estimate: S
- Depends on: T15.16.01
- Spec: FR-MED-167, RR-MED-009
- Files: src/PowerSharp.Rendering/Scene/Objects/ZoomRenderer.cs, src/PowerSharp.Rendering/RenderOptions.Objects.cs
- Done when: With live previews enabled, zooms render their target's current content as a nested display list.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Objects/ZoomLivePreviewTests.cs.

#### T15.16.03 — Embedded presentation previews

- Status: todo
- Estimate: S
- Depends on: T15.08.05, T15.16.01
- Spec: FR-MED-097
- Files: src/PowerSharp.Rendering/Objects/EmbeddedPresentationPreview.cs
- Done when: Embedding a presentation can produce a content preview from its first slide rendered by PowerSharp.
- Tests: tests/PowerSharp.Rendering.Tests/Objects/EmbeddedPresentationPreviewTests.cs.

### S15.17 — AI operations: media and captions

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S15.03, S15.04, S38.01, S38.03
- Spec: FR-MED-400, FR-MED-401, FR-MED-410..413, TR-MED-011
- Story: As an AI agent, I want to add and configure audio and video, trims, bookmarks and captions through operations, so that I can build media slides end to end.
- Acceptance criteria:
  1. Each operation passes valid-apply, error, dry-run and rollback tests.

#### T15.17.01 — Media value types and error catalog

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: S38.03
- Spec: FR-MED-401
- Files: src/PowerSharp/Agents/Operations/Values/MediaSourceSpecJson.cs, src/PowerSharp/Agents/Operations/Media/MediaOperationErrors.cs, docs/agents/codes/PSA15xx.md
- Done when: `MediaSourceSpec` parses blob, data URI, caller-resolved path and link forms; `PSA1501`–`PSA1516` exist with hints and catalog entries.
- Tests: tests/PowerSharp.Tests/Agents/Operations/MediaSourceSpecJsonTests.cs and MediaErrorCatalogTests.cs.

#### T15.17.02 — addMedia, replaceMedia and setPosterFrame

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T15.17.01, T15.02.04
- Spec: FR-MED-410, TR-MED-011
- Files: src/PowerSharp/Agents/Operations/Media/AddMediaOperation.cs, src/PowerSharp/Agents/Operations/Media/ReplaceMediaOperation.cs, src/PowerSharp/Agents/Operations/Media/SetPosterFrameOperation.cs
- Done when: Media frames are created and updated with posters, playback, trims, fades, names and alternative text, enforcing the link policy (`PSA1506`).
- Tests: tests/PowerSharp.Tests/Agents/Operations/Media/MediaOperationTests.cs.

#### T15.17.03 — setMediaPlayback

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.03.04
- Spec: FR-MED-411, TR-MED-011
- Files: src/PowerSharp/Agents/Operations/Media/SetMediaPlaybackOperation.cs
- Done when: Parameters map onto `MediaPlayback` through the shared path; audio frames reject `fullScreen` with `PSA1514`.
- Tests: tests/PowerSharp.Tests/Agents/Operations/Media/SetMediaPlaybackOperationTests.cs with a fake timing service.

#### T15.17.04 — setMediaTrim and setMediaBookmarks

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.01.05, T15.17.01
- Spec: FR-MED-412, TR-MED-011
- Files: src/PowerSharp/Agents/Operations/Media/SetMediaTrimOperation.cs, src/PowerSharp/Agents/Operations/Media/SetMediaBookmarksOperation.cs
- Done when: Times validate against probed durations with `PSA1503`.
- Tests: tests/PowerSharp.Tests/Agents/Operations/Media/TrimBookmarkOperationTests.cs.

#### T15.17.05 — Caption operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.04.04, T15.17.01
- Spec: FR-MED-413, TR-MED-011
- Files: src/PowerSharp/Agents/Operations/Media/AddCaptionsOperation.cs, src/PowerSharp/Agents/Operations/Media/RemoveCaptionsOperation.cs, src/PowerSharp/Agents/Operations/Media/GenerateCaptionsOperation.cs
- Done when: `addCaptions` (WebVTT and SubRip) and `removeCaptions` work; `generateCaptions` uses a registered generator or returns `PSA1512`.
- Tests: tests/PowerSharp.Tests/Agents/Operations/Media/CaptionOperationTests.cs.

### S15.18 — AI operations: OLE, zoom, ink, ActiveX, legacy diagrams and 3D

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S15.17, S15.08, S15.09, S15.10, S15.11, S15.12, S15.13
- Spec: FR-MED-305, FR-MED-414..420, TR-MED-011
- Story: As an AI agent, I want to create and edit embedded objects, zooms, ink, controls and 3D models through operations, so that every object kind is reachable without the typed API.
- Acceptance criteria:
  1. Each operation passes valid-apply, error, dry-run and rollback tests.
  2. ActiveX creation is impossible without `allowActiveX: true`.

#### T15.18.01 — OLE operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T15.08.05, T15.08.06
- Spec: FR-MED-414, TR-MED-011
- Files: src/PowerSharp/Agents/Operations/Objects/AddOleObjectOperation.cs, src/PowerSharp/Agents/Operations/Objects/ReplaceOleDataOperation.cs, src/PowerSharp/Agents/Operations/Objects/SetOleDisplayOperation.cs
- Done when: Objects are created from files, documents and links, data is replaced under preview policies, and display changes warn `PSA1516` when no preview can be produced.
- Tests: tests/PowerSharp.Tests/Agents/Operations/Objects/OleOperationTests.cs.

#### T15.18.02 — Zoom operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T15.11.06
- Spec: FR-MED-415, TR-MED-011
- Files: src/PowerSharp/Agents/Operations/Objects/AddZoomOperation.cs, src/PowerSharp/Agents/Operations/Objects/SetZoomOptionsOperation.cs, src/PowerSharp/Agents/Operations/Objects/SetZoomTargetOperation.cs, src/PowerSharp/Agents/Operations/Objects/SetSummaryZoomSectionsOperation.cs
- Done when: The four zoom operations work with `PSA1507`, `PSA1508` and `PSA1516` where required.
- Tests: tests/PowerSharp.Tests/Agents/Operations/Objects/ZoomOperationTests.cs.

#### T15.18.03 — Ink operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T15.12.06
- Spec: FR-MED-416, TR-MED-011
- Files: src/PowerSharp/Agents/Operations/Objects/AddInkOperation.cs, src/PowerSharp/Agents/Operations/Objects/SetInkBrushOperation.cs
- Done when: Traces in any length unit create ink shapes and brushes change per trace or for all traces, with `PSA1509`.
- Tests: tests/PowerSharp.Tests/Agents/Operations/Objects/InkOperationTests.cs.

#### T15.18.04 — ActiveX operations

- Status: todo
- Estimate: S
- Depends on: T15.09.06
- Spec: FR-MED-417, FR-MED-305, TR-MED-011
- Files: src/PowerSharp/Agents/Operations/Objects/AddActiveXControlOperation.cs, src/PowerSharp/Agents/Operations/Objects/SetActiveXPropertiesOperation.cs
- Done when: Windows Media Player controls are created only with `allowActiveX: true` (`PSA1510`), and property-bag properties are edited (`PSA1511` otherwise).
- Tests: tests/PowerSharp.Tests/Agents/Operations/Objects/ActiveXOperationTests.cs.

#### T15.18.05 — convertLegacyDiagram

- Status: todo
- Estimate: XS
- Depends on: T15.10.04
- Spec: FR-MED-418, TR-MED-011
- Files: src/PowerSharp/Agents/Operations/Objects/ConvertLegacyDiagramOperation.cs
- Done when: Conversions to group and SmartArt run, with `PSA1515` for unsupported kinds.
- Tests: tests/PowerSharp.Tests/Agents/Operations/Objects/ConvertLegacyDiagramOperationTests.cs.

#### T15.18.06 — 3D model operations

- Status: todo
- Estimate: S
- Depends on: T15.13.05
- Spec: FR-MED-419, TR-MED-011
- Files: src/PowerSharp/Agents/Operations/Objects/AddModel3DOperation.cs, src/PowerSharp/Agents/Operations/Objects/SetModel3DViewOperation.cs
- Done when: Models are added with GLB validation (`PSA1513`) and views updated with a stale-poster warning.
- Tests: tests/PowerSharp.Tests/Agents/Operations/Objects/Model3DOperationTests.cs.

#### T15.18.07 — Deleting controls and zoom items

- Status: todo
- Estimate: XS
- Depends on: T15.09.05, T15.11.03, T09.13.05
- Spec: FR-MED-420, TR-MED-011
- Files: src/PowerSharp/Agents/Operations/Objects/DeleteObjectApplier.cs
- Done when: `deleteElement` removes ActiveX controls and summary zoom items with their parts.
- Tests: tests/PowerSharp.Tests/Agents/Operations/Objects/DeleteObjectTests.cs.

### S15.19 — DeckView fields and lint

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S15.18, S38.02, S38.04
- Spec: FR-MED-304, FR-MED-440..442, FR-MED-450, TR-MED-013, TR-MED-012
- Story: As an AI agent, I want media and objects described with their key facts and checked for accessibility and portability problems, so that I can fix captions, links and previews.
- Acceptance criteria:
  1. Snapshot tests cover every field of chapter 15 §12.1.
  2. PSL1501–PSL1510 have positive and negative fixtures whose fixes clear them.

#### T15.19.01 — Content fields

- Status: todo
- Estimate: S
- Depends on: S38.02, T15.04.05
- Spec: FR-MED-440, FR-MED-442, FR-MED-304, TR-MED-012
- Files: src/PowerSharp/Agents/DeckView/Objects/MediaObjectDescriber.cs
- Done when: Media, OLE, control, zoom, ink, 3D, legacy-diagram and camera-feed content fields are emitted, with linked targets, labels and caption text escaped as untrusted data.
- Tests: tests/PowerSharp.Tests/Agents/DeckView/MediaObjectDescriberTests.cs.

#### T15.19.02 — Style and Full fields

- Status: todo
- Estimate: S
- Depends on: T15.19.01
- Spec: FR-MED-441, TR-MED-012
- Files: src/PowerSharp/Agents/DeckView/Objects/MediaObjectDescriber.cs
- Done when: Image refs and full-level details of chapter 15 §12.1 are emitted.
- Tests: tests/PowerSharp.Tests/Agents/DeckView/MediaObjectFullTests.cs.

#### T15.19.03 — Media lint rules

- Status: todo
- Estimate: S
- Depends on: S38.04, T15.06.01
- Spec: FR-MED-450
- Files: src/PowerSharp/Lint/Media/MissingCaptionsRule.cs, src/PowerSharp/Lint/Media/LocalLinkRule.cs, src/PowerSharp/Lint/Media/LimitedFormatRule.cs, src/PowerSharp/Lint/Media/MissingPosterRule.cs, src/PowerSharp/Lint/Media/LargeMediaRule.cs
- Done when: PSL1501–PSL1505 report with their suggested operations and thresholds.
- Tests: tests/PowerSharp.Tests/Lint/Media/MediaRulesTests.cs.

#### T15.19.04 — Object lint rules

- Status: todo
- Estimate: S
- Depends on: S38.04
- Spec: FR-MED-450
- Files: src/PowerSharp/Lint/Media/ActiveXPresentRule.cs, src/PowerSharp/Lint/Media/OlePreviewRule.cs, src/PowerSharp/Lint/Media/StaleZoomRule.cs, src/PowerSharp/Lint/Media/Model3DPosterRule.cs, src/PowerSharp/Lint/Media/TrimBookmarkRule.cs
- Done when: PSL1506–PSL1510 report with their suggested operations.
- Tests: tests/PowerSharp.Tests/Lint/Media/ObjectRulesTests.cs.

#### T15.19.05 — Fixture verification

- Status: todo
- Estimate: S
- Depends on: T15.19.03, T15.19.04
- Spec: TR-MED-013
- Files: tests/PowerSharp.Tests/Lint/Media/MediaLintFixVerificationTests.cs
- Done when: Every rule with a suggested operation has it cleared by applying the fix.
- Tests: The verification test itself.

### S15.20 — Limits, security and fuzzing

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S15.04, S15.08, S15.12, S15.13, S05.01, S05.02, S36.06
- Spec: FR-MED-300..303, TR-MED-014
- Story: As a server operator, I want media and object parsing bounded, fuzzed and incapable of executing content or reaching the network, so that hostile decks are safe to process.
- Acceptance criteria:
  1. Every limit of chapter 15 §8 is enforced with the stated outcome.
  2. Fuzz targets run nightly without crash, hang or unbounded allocation.

#### T15.20.01 — Limits

- Status: todo
- Estimate: S
- Depends on: S05.02
- Spec: FR-MED-300
- Files: src/PowerSharp/Media/MediaLimits.cs
- Done when: The ten limits exist with defaults and outcomes in readers, probes and operations, honouring cancellation.
- Tests: tests/PowerSharp.Tests/Media/MediaLimitTests.cs.

#### T15.20.02 — Diagnostic registration

- Status: todo
- Estimate: XS
- Depends on: T05.01.01
- Spec: FR-MED-301
- Files: src/PowerSharp/Media/MediaDiagnostics.cs, docs/diagnostics/PS15xx.md
- Done when: `PS1501`–`PS1512` are registered with severities and remediation text.
- Tests: tests/PowerSharp.Tests/Media/MediaDiagnosticsTests.cs.

#### T15.20.03 — Execution and network guards

- Status: todo
- Estimate: S
- Depends on: T15.08.06
- Spec: FR-MED-302, FR-MED-303
- Files: tests/PowerSharp.Architecture.Tests/MediaObjectSafetyTests.cs
- Done when: Architecture tests prove the media and objects namespaces use no process, network or dynamic-loading APIs, and extraction streams payloads without full buffering (blob read counters).
- Tests: The architecture test itself.

#### T15.20.04 — Fuzz targets

- Status: todo
- Estimate: M
- Depends on: S36.06, T15.04.01, T15.08.02, T15.09.02, T15.12.03, T15.13.01, T15.06.01
- Spec: TR-MED-014
- Files: fuzz/PowerSharp.Fuzz/Targets/InkMLTarget.cs, fuzz/PowerSharp.Fuzz/Targets/WebVttTarget.cs, fuzz/PowerSharp.Fuzz/Targets/OleStreamTarget.cs, fuzz/PowerSharp.Fuzz/Targets/ActiveXTarget.cs, fuzz/PowerSharp.Fuzz/Targets/GlbTarget.cs, fuzz/PowerSharp.Fuzz/Targets/MediaProbeTarget.cs
- Done when: Six fuzz targets with seed corpora run in the harness within time and allocation budgets.
- Tests: The fuzz harness smoke run in CI.

### S15.21 — Round-trip and interoperability tests

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S15.02, S15.08, S15.09, S15.11, S15.12, S15.13, S36.02, S36.03, S36.05
- Spec: TR-MED-001, TR-MED-002, TR-MED-004, TR-MED-005, TR-MED-006, TR-MED-008, TR-MED-015
- Story: As the project owner, I want media and objects proven lossless and working in PowerPoint, so that G1 holds for rich content.
- Acceptance criteria:
  1. The corpus round-trips with no semantic diff and validates against the schemas.
  2. Created media, OLE objects and zooms work in PowerPoint (manual checks recorded).

#### T15.21.01 — Media and objects corpus

- Status: todo
- Estimate: M
- Depends on: S36.02
- Spec: TR-MED-001, TR-MED-002, TR-MED-008
- Files: corpus/media/manifest.json, corpus/objects/manifest.json, corpus/media/README.md
- Done when: Licensed files cover every case of TR-MED-001, plus container samples and redistributable GLB models, tagged in the manifests.
- Tests: tests/PowerSharp.Conformance/Media/MediaCorpusManifestTests.cs.

#### T15.21.02 — Round-trip assertions

- Status: todo
- Estimate: S
- Depends on: T15.21.01, S36.03
- Spec: TR-MED-001
- Files: tests/PowerSharp.Conformance/Media/MediaObjectRoundTripTests.cs
- Done when: Every corpus file round-trips with no semantic diff in media, OLE, control, zoom, ink and 3D markup.
- Tests: The conformance test itself.

#### T15.21.03 — Schema validation

- Status: todo
- Estimate: XS
- Depends on: T15.21.02, S36.05
- Spec: TR-MED-015
- Files: tests/PowerSharp.Conformance/Media/MediaObjectSchemaTests.cs
- Done when: Written markup validates against the ECMA-376 and Office extension schemas.
- Tests: The conformance test itself.

#### T15.21.04 — PowerPoint interoperability checks

- Status: todo
- Estimate: M
- Depends on: T15.21.02
- Spec: TR-MED-004, TR-MED-005, TR-MED-006
- Files: tests/PowerSharp.Conformance/Media/PowerPointInteropChecklist.md
- Done when: On the Windows reference runner, PowerSharp-created video and audio play, Package and OOXML OLE objects open their applications, property-bag controls load, and zooms navigate and return; results are recorded per build.
- Tests: Manual checklist run on the reference runner with results committed.

### S15.22 — Visual tests and performance

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S15.15, S36.04
- Spec: RR-MED-018, TR-MED-007, TR-MED-009, TR-MED-016, NFR-MED-001..007
- Story: As the project owner, I want object renders compared with PowerPoint and media handling within budget, so that G3 and G6 hold for rich content.
- Acceptance criteria:
  1. Ink and zoom renders meet RR-MED-018.
  2. NFR-MED-001..007 pass in the benchmark suite.

#### T15.22.01 — Visual reference decks

- Status: todo
- Estimate: M
- Depends on: S36.02
- Spec: TR-MED-009
- Files: corpus/visual/objects/media-ole.pptx, corpus/visual/objects/ink.pptx, corpus/visual/objects/zoom.pptx, corpus/visual/objects/README.md
- Done when: Team-made decks with posters, previews, placeholders, zooms, pens, highlighters and legacy diagrams have PowerPoint reference renders.
- Tests: tests/PowerSharp.Visual/Objects/ObjectReferenceManifestTests.cs.

#### T15.22.02 — Ink visual suite

- Status: todo
- Estimate: S
- Depends on: T15.22.01, T15.15.05
- Spec: TR-MED-007, RR-MED-018
- Files: tests/PowerSharp.Visual/Objects/InkVisualTests.cs
- Done when: Pen and highlighter ink meets SSIM ≥ 0.95.
- Tests: The visual test itself.

#### T15.22.03 — Media, OLE and zoom visual suite

- Status: todo
- Estimate: S
- Depends on: T15.22.01, T15.15.04
- Spec: TR-MED-009, RR-MED-018
- Files: tests/PowerSharp.Visual/Objects/MediaOleZoomVisualTests.cs
- Done when: Posters, previews and zoom frames meet SSIM ≥ 0.98, and placeholders match their snapshots exactly.
- Tests: The visual test itself.

#### T15.22.04 — Benchmarks

- Status: todo
- Estimate: S
- Depends on: T15.06.01, T15.12.03, T15.04.01, T15.13.02, T15.08.01
- Spec: TR-MED-016, NFR-MED-001, NFR-MED-002, NFR-MED-003, NFR-MED-004, NFR-MED-005, NFR-MED-006
- Files: benchmarks/PowerSharp.Benchmarks/Media/MediaObjectBenchmarks.cs
- Done when: Load with 1 GB of media, probing, InkML parsing and ink scenes, WebVTT parsing, GLB info and OLE info are measured with budget assertions.
- Tests: The benchmark job output.

#### T15.22.05 — Concurrency test

- Status: todo
- Estimate: XS
- Depends on: T15.22.04
- Spec: NFR-MED-007
- Files: tests/PowerSharp.Tests/Media/MediaConcurrencyTests.cs
- Done when: Eight threads read media, OLE, ink, zoom and 3D information of one unmodified deck with identical results.
- Tests: The concurrency test itself.

### S15.23 — Documentation and samples

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S15.18, S15.15
- Spec: IR-MED-008, FR-MED-400, FR-AIX-092
- Story: As a new user, I want guides and samples for media, captions, OLE objects, zooms, ink and 3D models, so that I can use them correctly and safely.
- Acceptance criteria:
  1. Every public type of chapter 15 has XML documentation citing its specification.
  2. Samples build and run in CI.

#### T15.23.01 — API documentation remarks

- Status: todo
- Estimate: S
- Depends on: T15.13.05
- Spec: IR-MED-008
- Files: src/PowerSharp/Media/**/*.cs, src/PowerSharp/Objects/**/*.cs
- Done when: Every public member of the media and objects namespaces has a summary and standards remarks.
- Tests: A documentation analyzer check in CI fails on missing summaries in these namespaces.

#### T15.23.02 — Guide

- Status: todo
- Estimate: S
- Depends on: T15.23.01
- Spec: IR-MED-008
- Files: docs/guide/media-and-objects.md
- Done when: The guide covers media and captions, the playback facade, OLE embedding and extraction, controls, zooms, ink and 3D models, with the safety notes and compiling examples.
- Tests: Code snippets are extracted and compiled by the docs build.

#### T15.23.03 — Samples

- Status: todo
- Estimate: S
- Depends on: T15.23.02
- Spec: FR-MED-410, FR-MED-414
- Files: samples/Media/VideoWithCaptionsSample/Program.cs, samples/Media/EmbedWorkbookSample/Program.cs
- Done when: One sample adds a video with a poster and captions, another embeds and later extracts a workbook; both run in CI.
- Tests: CI runs both samples and validates their output with the round-trip harness.

#### T15.23.04 — Agent documentation

- Status: todo
- Estimate: XS
- Depends on: T15.18.07
- Spec: FR-MED-400, FR-AIX-092
- Files: docs/agents/operations/media-and-objects.md
- Done when: Every operation, value type, error code and lint rule of chapter 15 is documented for agents with examples and included in `llms-full.txt`.
- Tests: The docs build checks that every operation schema has a documentation section.

### S15.24 — True 3D rasterization

- Status: todo
- Milestone: M7
- Priority: P3
- Depends on: S15.13, S25.06
- Spec: FR-MED-207
- Story: As a deck author, I want 3D models rendered from their geometry when posters are stale, so that exports always show the current view.
- Acceptance criteria:
  1. Simple untextured models render recognizably from their current view.

#### T15.24.01 — Mesh loading

- Status: todo
- Estimate: M
- Depends on: T15.13.02
- Spec: FR-MED-207
- Files: src/PowerSharp.Rendering/Models/GltfMeshLoader.cs
- Done when: Positions, normals and indices of triangle primitives load from the BIN chunk with node transforms, within limits.
- Tests: tests/PowerSharp.Rendering.Tests/Models/GltfMeshLoaderTests.cs.

#### T15.24.02 — Software rasterizer

- Status: todo
- Estimate: L
- Depends on: T15.24.01, S25.06
- Spec: FR-MED-207
- Files: src/PowerSharp.Rendering/Models/MeshRasterizer.cs
- Done when: Meshes render with a depth buffer and Lambert shading into a raster island for the frame using the model view.
- Tests: tests/PowerSharp.Rendering.Tests/Models/MeshRasterizerTests.cs with golden images.

#### T15.24.03 — Poster regeneration

- Status: todo
- Estimate: S
- Depends on: T15.24.02, T15.13.04
- Spec: FR-MED-207
- Files: src/PowerSharp.Rendering/Models/Model3DPosterService.cs
- Done when: Stale posters are regenerated at save when the rendering services are registered.
- Tests: tests/PowerSharp.Rendering.Tests/Models/Model3DPosterServiceTests.cs.
