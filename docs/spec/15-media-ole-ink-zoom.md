# 15. Media, OLE, ActiveX, ink and zoom objects

Status: Draft 0.1 · Area code: MED · Epic: [E15](../backlog/E15-media-ole-ink-zoom.md) · Depends on: [01](01-architecture.md), [03](03-display-list.md), [05](05-diagnostics-limits-resources.md), [06](06-packaging.md), [07](07-document-model.md), [09](09-shapes-geometry.md), [10](10-fill-line-effects-3d.md), [14](14-pictures-imaging.md), [18](18-smartart.md), [20](20-animation-transitions.md), [21](21-pptx-io.md), [24](24-scene-construction.md), [38](38-ai-agent-interface.md), [39](39-ai-services-mcp.md)

## 1. Scope

In scope:

- Audio and video: the presentation's media collection, audio and video frames (`p:pic` with media), embedded and linked media, Office media embedding (`p14:media`) with trim, fade and bookmarks, the legacy media elements (`a:audioFile`, `a:videoFile`, `a:quickTimeFile`, `a:wavAudioFile`, `a:audioCd`), poster frames and audio icons, a playback facade (start mode, volume, loop, rewind, hide when not playing, play across slides, full screen) over the timing tree of [20](20-animation-transitions.md), narration and slide-recording media, closed captions in WebVTT, a caption-generation hook implemented by [39](39-ai-services-mcp.md), and (Enhancement) media probing from container headers.
- OLE objects (`p:oleObj`): embedded and linked objects, compound-file storages per [MS-OLEDS] (`\1Ole`, `\1CompObj`, `\1Ole10Native`), the `Package` ProgID, OOXML package embeddings, icon versus content display, preview images, extraction and replacement of embedded data, creation from files, packages and links, and the VML compatibility form.
- ActiveX controls (`p:controls`): control parts, the four persistence kinds, property-bag editing, preservation of binary persistence with read-only [MS-OFORMS] property decoding, and creation of the Windows Media Player control.
- Legacy diagrams (Office 2003 diagram objects): preservation, rendering through conversion of their legacy drawing, and conversion to groups and to SmartArt.
- Zoom objects: slide zoom, section zoom and summary zoom with images, return behaviour, background, transition duration, layouts and fallbacks.
- Ink: content parts with W3C InkML traces, brushes (color, size, tip, transparency, highlighter, pressure), Microsoft 365 ink effects (bronze, galaxy, gold, lava, ocean, rainbow glitter, rose gold, silver), ink actions, and rendering rules.
- Embedded 3D models (`am3d` with glTF 2.0 binary): model, validation, view parameters, poster and fallback rendering, preservation; true 3D rasterization is P3.
- Camera-feed (Cameo) objects: preservation and placeholder rendering.
- The AI surface for all of the above.

Out of scope:

- The timing tree, media timing nodes, triggers and recorded timings: [20](20-animation-transitions.md). This chapter defines the playback facade and the service contract that chapter 20 implements.
- Picture-frame members (cropping, image collection): [14](14-pictures-imaging.md); shape identity and transforms: [09](09-shapes-geometry.md).
- Decoding, transcoding or playing audio and video, extracting video frames, activating OLE servers and running ActiveX controls ([00](00-overview.md) §3).
- Security scanning and sanitization of OLE packages, ActiveX controls and links: chapter 40.
- Speech-to-text for caption generation: [39](39-ai-services-mcp.md).
- Media and OLE embedding in exported formats: [27](27-pdf-export.md), [30](30-web-exports.md); PPT and ODP mappings: [22](22-ppt-binary-io.md), [23](23-odp-io.md).

## 2. Normative references

Per [ADR-0008](adr/0008-latest-standards-policy.md) the newest edition or revision is normative; `docs/standards/README.md` records the revision used.

| Reference | Used for |
|---|---|
| ECMA-376-1:2016, PresentationML | `p:pic` with `p:nvPr` media children `a:audioCd` (`a:st`, `a:end` with `track`, `time`), `a:wavAudioFile`, `a:audioFile`, `a:videoFile`, `a:quickTimeFile`; `p:oleObj`, `p:embed`, `p:link`; `p:controls`, `p:control`; `p:contentPart`; timing elements `p:audio`, `p:video`, `p:cMediaNode` (via [20](20-animation-transitions.md)); relationship types for audio, video, OLE objects, packages and controls |
| ECMA-376-1:2016, DrawingML compatibility | `com:legacyDrawing` inside `a:graphicData` (`http://schemas.openxmlformats.org/drawingml/2006/compatibility`) |
| ECMA-376-4:2016 (transitional features) | VML drawing parts (`v:`, `o:` namespaces) referenced by OLE objects, controls and legacy diagrams |
| [MS-PPTX], latest revision | `p14:media` (`p14:trim`, `p14:fade`, `p14:bmkLst`, `p14:bmk`), `p14:contentPart`, slide zoom (`pslz`), section zoom (`psez`), summary zoom (`psuz`), caption tracks, camera-feed and recording extensions |
| [MS-ODRAWXML], latest revision | 3D models (`am3d`), content-part locks (`a14:cpLocks`), Office drawing extensions |
| [MS-OLEDS], latest revision | OLE compound objects: `\1Ole`, `\1CompObj`, OLE 1.0 native data (`\1Ole10Native`) |
| [MS-CFB], latest revision | Compound files holding OLE objects and ActiveX persistence ([06](06-packaging.md)) |
| [MS-OFFMACRO], latest revision | ActiveX control parts (`ax:ocx`, `ax:ocxPr`, `ax:font`, `ax:picture`) |
| [MS-OFORMS], latest revision | Persisted properties of Microsoft Forms 2.0 controls |
| [MS-ODRAW], latest revision | Diagram properties and shape types of legacy diagrams (with [22](22-ppt-binary-io.md)) |
| W3C Ink Markup Language (InkML), Recommendation | Ink traces, trace formats, channels, brushes, contexts, canvases and transforms |
| W3C WebVTT, current publication | Caption files: header, cues, timings, settings, cue text |
| glTF 2.0 (ISO/IEC 12113:2022), including the GLB binary container | Embedded 3D models |
| ISO/IEC 14496-12:2022 (ISO base media file format) and RIFF (WAVE, AVI), ASF container headers | Media probing Enhancement (container headers only) |
| ETSI EN 300 401 V1.4.1 clause 7.2.1.3 and tables 18, 19, 20, 22, 23; WHATWG MIME Sniffing Standard section 6.2.3; id3.org ID3v2.4.0 structure and ID3v1 | MPEG audio frame headers and tags in media probing. ISO/IEC 11172-3 and 13818-3 are not at hand |
| IETF BCP 47 | Caption track languages |
| WCAG 2.2 §1.1.1, §1.2.2 | Text alternatives and captions for prerecorded media |

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Media asset | One embedded audio or video part in the presentation, deduplicated by content hash. |
| Media frame | A picture frame that presents an audio or video source; its picture is the poster frame (video) or icon (audio). |
| Linked media | Media referenced by an external relationship; the presentation stores only the target. |
| Trim, fade, bookmark | Playback start and end offsets, fade-in and fade-out durations, and named time points stored in `p14:media`. |
| Playback facade | `MediaPlayback`: the user-level playback settings, stored by PowerPoint in the slide's timing tree. |
| Caption track | A WebVTT text track attached to a video frame. |
| OLE object | An object embedded or linked through an OLE server, identified by its ProgID and displayed through a preview image. |
| Native data | The original file inside an OLE object (for `Package` objects, the embedded file; for OOXML embeddings, the package). |
| ActiveX control | A control instance stored in a control part with property-bag or binary persistence. |
| Legacy diagram | An Office 2003 diagram object (organization chart, cycle, radial, pyramid, Venn, target) stored in a legacy drawing. |
| Zoom object | A frame that navigates to a slide or section and returns, showing a preview or cover image. |
| Ink trace | One pen stroke: a sequence of points with optional pressure and time, drawn with a brush. |
| 3D model | An embedded glTF 2.0 binary scene shown through a poster image with view parameters. |

### 3.2 Model (C# sketch)

```csharp
namespace PowerSharp.Media;

public sealed class MediaAsset : ModelNode                   // Presentation.Media item
{
    public BlobId Data { get; }
    public string ContentType { get; }                        // video/mp4, audio/mpeg, …
    public MediaKind Kind { get; }                            // Audio, Video
    public long Length { get; }
    public string? FileExtension { get; }
    public MediaProbeInfo? Probe { get; }                     // Enhancement: duration, size, codecs
    public Stream OpenRead();
}
public sealed class MediaAssetCollection : IReadOnlyList<MediaAsset>
{
    public MediaAsset Add(Stream data, string? contentType = null, string? fileExtension = null);
    public MediaAsset Add(ReadOnlyMemory<byte> data, string? contentType = null, string? fileExtension = null);
    public int RemoveUnused();
}

public abstract class MediaFrame : PictureFrame               // chapter 14 picture frame
{
    public MediaKind Kind { get; }
    public MediaSource Source { get; set; }
    public MediaTrim Trim { get; set; }
    public MediaFade Fade { get; set; }
    public IReadOnlyList<MediaBookmark> Bookmarks { get; }
    public MediaBookmark AddBookmark(string name, TimeSpan time);
    public void RemoveBookmark(MediaBookmark bookmark);
    public MediaPlayback Playback { get; set; }               // through IMediaTimingService (chapter 20)
    public bool IsNarration { get; }
    public MediaOrigin Origin { get; }                        // Inserted, SlideRecording, ScreenRecording
    public CaptionTrackCollection Captions { get; }
}
public sealed class AudioFrame : MediaFrame { public AudioCdRange? CdRange { get; set; } }
public sealed class VideoFrame : MediaFrame { }
public sealed class CameraFeedFrame : PictureFrame { public PreservedPayload Extension { get; } }

public abstract record MediaSource;
public sealed record EmbeddedMedia(MediaAsset Asset) : MediaSource;
public sealed record LinkedMedia(Uri Target) : MediaSource;
public sealed record CdAudio(AudioCdRange Range) : MediaSource;
public sealed record EmbeddedWave(MediaAsset Asset, string? Name) : MediaSource;     // a:wavAudioFile
public sealed record MissingMedia(string? Target) : MediaSource;      // only read: the part or relationship is missing (PS1501)
public readonly record struct AudioCdRange(int StartTrack, TimeSpan StartTime, int EndTrack, TimeSpan EndTime);
public readonly record struct MediaTrim(TimeSpan Start, TimeSpan End);              // End: amount trimmed from the end
public readonly record struct MediaFade(TimeSpan In, TimeSpan Out);
public sealed record MediaBookmark(string Name, TimeSpan Time);
public sealed record MediaPlayback(MediaStart Start, MediaVolume Volume, bool Loop, bool Rewind,
    bool HideWhenNotPlaying, int PlayAcrossSlides /* 1 = this slide; int.MaxValue = until end */, bool FullScreen);
public enum MediaStart { InClickSequence, Automatically, WhenClicked, Custom }
public readonly record struct MediaVolume(Ratio Level, bool Muted)
{
    public static MediaVolume Mute { get; }   public static MediaVolume Low { get; }
    public static MediaVolume Medium { get; } public static MediaVolume Loud { get; }
    public MediaVolumePreset NearestPreset { get; }           // Mute, Low, Medium, Loud; for display only
}

public interface IMediaTimingService                          // implemented by chapter 20, registered on the presentation
{
    MediaPlayback GetPlayback(MediaFrame frame);
    void SetPlayback(MediaFrame frame, MediaPlayback playback);
    bool IsNarration(MediaFrame frame);
}

public sealed class CaptionTrackCollection : IReadOnlyList<CaptionTrack>
{
    public CaptionTrack AddWebVtt(Stream webVtt, string label, string? language = null);
    public CaptionTrack AddSrt(Stream srt, string label, string? language = null);          // Enhancement: converted to WebVTT
    public ValueTask<CaptionTrack> GenerateAsync(ICaptionGenerator generator, CaptionGenerationRequest request, CancellationToken ct = default);
    public void Remove(CaptionTrack track);
}
public sealed class CaptionTrack : ModelNode
{
    public Guid Id { get; }
    public string Label { get; set; }
    public string? Language { get; set; }                     // BCP 47
    public BlobId Data { get; }
    public WebVttDocument Parse();
    public string GetPlainText();                             // cue text for search, DeckView and accessibility
}
public interface ICaptionGenerator                            // implemented in PowerSharp.Ai (chapter 39)
{
    ValueTask<string> GenerateWebVttAsync(Stream media, string contentType, CaptionGenerationRequest request, CancellationToken ct);
}

namespace PowerSharp.Objects;

public sealed class OleObjectFrame : GraphicFrame             // graphicData uri …/presentationml/2006/ole
{
    public string? ProgId { get; set; }
    public string? ObjectName { get; set; }                   // oleObj@name
    public bool DisplayAsIcon { get; set; }                   // showAsIcon
    public OleObjectSource Source { get; }
    public PictureFill? Preview { get; set; }                 // fallback picture
    public string? PreviewTitle { get; set; }
    public OleColorScheme FollowColorScheme { get; set; }     // p:embed@followColorScheme
    public void ReplaceData(OleEmbeddingRequest request, OlePreviewPolicy preview = OlePreviewPolicy.Keep);
    public void ChangeToLink(Uri target, bool updateAutomatically);
    public ValueTask<LinkedOleResult> ResolveLinkAsync(…);    // asks the resource resolver of the caller; reports PS1512
}
public abstract record OleObjectSource;
public sealed record EmbeddedOle(OleEmbeddedData Data) : OleObjectSource;
public sealed record LinkedOle(Uri Target, bool UpdateAutomatically) : OleObjectSource;
public sealed class OleEmbeddedData                           // read-only view of the embedded part
{
    public BlobId Data { get; }
    public OleDataKind Kind { get; }                          // CompoundFile, OoxmlPackage, Unknown
    public Guid? ClassId { get; }                             // compound-file root CLSID
    public string? UserType { get; }                          // \1CompObj user type
    public OlePackageInfo? Package { get; }                   // \1Ole10Native Package layout
    public string? FileName { get; }
    public string? FileExtension { get; }
    public Stream OpenNativeData();                           // original file where known, else the storage
}
public sealed record OlePackageInfo(string Label, string? SourcePath, string? TempPath, long DataLength);
public sealed record OleEmbeddingRequest(ReadOnlyMemory<byte> Data, string FileName, string? ProgId = null, string? ContentType = null);

public sealed class ActiveXControl : ModelNode                // Slide.Controls item
{
    public string Name { get; set; }
    public Guid ClassId { get; }
    public ActiveXPersistence Persistence { get; }            // PropertyBag, Stream, StreamInit, Storage, Unknown
    public IReadOnlyList<ActiveXProperty> Properties { get; }
    public void SetProperty(string name, string? value);      // property-bag controls only
    public BlobId? BinaryData { get; }
    public ShapeFrame Frame { get; set; }
    public PictureFill? Fallback { get; set; }
}
public sealed record ActiveXProperty(string Name, string? Value, bool IsReadOnly)
{
    public ActiveXPropertyKind Kind { get; init; }            // Text, Font, Picture
    public string? Summary { get; init; }                     // what a font or picture holds, in words
}
public static class ActiveXClassIds { public static Guid WindowsMediaPlayer { get; } /* {6BF52A52-394A-11D3-B153-00C04F79FAA6} */ }

public sealed class LegacyDiagramFrame : GraphicFrame
{
    public LegacyDiagramKind DiagramKind { get; }             // OrganizationChart, Cycle, Radial, Pyramid, Venn, Target, Unknown
    public GroupShape ConvertToGroup();                       // replaces the frame
    public SmartArtFrame ConvertToSmartArt();                 // chapter 18
}

public abstract class ZoomFrame : GraphicFrame
{
    public ZoomImageKind ImageKind { get; set; }              // Preview, Cover
    public bool ReturnToParent { get; set; }
    public bool ShowBackground { get; set; }
    public TimeSpan TransitionDuration { get; set; }
    public PictureFill? Image { get; set; }
    public ShapeFormat FrameFormat { get; }                   // outline and effects of the zoom (chapter 10)
    public void RefreshImage(IZoomImageRenderer renderer);    // Enhancement: regenerate the preview
}
public sealed class SlideZoomFrame : ZoomFrame { public Slide Target { get; set; } }
public sealed class SectionZoomFrame : ZoomFrame { public Section Target { get; set; } }
public sealed class SummaryZoomFrame : GraphicFrame
{
    public SummaryZoomLayout Layout { get; set; }             // Grid, Fixed
    public IReadOnlyList<SummaryZoomItem> Items { get; }
    public SummaryZoomItem AddItem(Section section);
    public void RemoveItem(SummaryZoomItem item);
    public SummaryZoomItem? Find(Section section);
}
public sealed class SummaryZoomItem : ModelNode
{
    public Section Target { get; set; }
    public string? Title { get; set; }
    public string? Description { get; set; }
    public ZoomImageKind ImageKind { get; set; }
    public bool ReturnToParent { get; set; }
    public bool ShowBackground { get; set; }
    public TimeSpan TransitionDuration { get; set; }
    public PictureFill? Image { get; set; }
    public LengthRect Bounds { get; set; }                    // inside the summary frame
}

public sealed class InkShape : ContentPart                    // InkML content part
{
    public IReadOnlyList<InkTrace> Traces { get; }
    public IReadOnlyList<InkBrush> Brushes { get; }
    public InkTrace AddTrace(IReadOnlyList<InkPoint> points, InkBrush brush);
    public void RemoveTrace(InkTrace trace);
    public void SetBrush(InkTrace trace, InkBrush brush);
}
public sealed class InkActionsShape : ContentPart { public PreservedPayload Content { get; } }
public sealed record InkTrace(string? Id, InkBrush Brush, IReadOnlyList<InkPoint> Points, TimeSpan? Start, TimeSpan? Duration);
public readonly record struct InkPoint(Length X, Length Y, float? Pressure, TimeSpan? Time);   // content-part local coordinates
public sealed record InkBrush(string? Id, ColorSpec Color, Length Width, Length Height, InkTip Tip, Ratio Transparency,
    bool IsHighlighter, bool IgnorePressure, bool FitToCurve, bool AntiAliased, InkEffect Effect, string? RawEffect);
public enum InkTip { Ellipse, Rectangle }
public enum InkEffect { None, Bronze, Galaxy, Gold, Lava, Ocean, RainbowGlitter, RoseGold, Silver, Unknown }

public sealed class Model3DFrame : GraphicFrame               // graphicData uri …/drawing/2017/model3d
{
    public BlobId Model { get; }                              // GLB part
    public Model3DInfo Info { get; }                          // validated container and scene facts
    public Model3DView View { get; set; }                     // camera, model transform, units
    public PictureFill? Poster { get; set; }                  // am3d raster image
    public string? PosterRenderer { get; }                    // raster@rName and @rVer
    public IReadOnlyList<Model3DLight> Lights { get; }        // ambient, point, spot, directional, unknown
    public Length? ViewportSize { get; }                      // objViewport@viewportSz
    public bool IsPosterStale { get; }
    public void ReplaceModel(Stream glb);
}
public sealed record Model3DInfo(string? Generator, int Meshes, int Nodes, int Materials, int Animations, int Images,
    IReadOnlyList<string> ExtensionsUsed, IReadOnlyList<string> ExtensionsRequired, Box3D? Bounds);
public sealed record Model3DView(Point3D CameraPosition, Vector3D CameraUp, Point3D LookAt, Angle? FieldOfView,
    Rotation3D ModelRotation, Scale3D ModelScale, Vector3D PreTranslation, Vector3D PostTranslation, double MetersPerModelUnit)
{
    public double OrthographicSize { get; init; }             // used when FieldOfView is null (orthographic camera)
}
public readonly record struct Scale3D(double X, double Y, double Z);  // plain factors, not lengths
```

### 3.3 Invariants

1. A media frame's source is exactly one of embedded, linked, CD audio or embedded wave; embedded assets live in `Presentation.Media` and are shared by content hash.
2. Trim start plus trim end never exceeds the probed duration when the duration is known; bookmark times lie within the untrimmed duration.
3. An OLE object is either embedded (with data) or linked (with a target), never both.
4. ActiveX properties are editable only for property-bag persistence; other persistence kinds are preserved byte for byte.
5. A summary zoom has at least one item; every zoom target exists or is reported as stale.
6. Ink coordinates are stored in the content part's local space; moving or resizing the frame never rewrites trace data.
7. A 3D model's GLB data is never modified by view changes; only view parameters and the poster change.

## 4. Functional requirements

### 4.1 Public API shape

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-MED-001 | `AudioFrame`, `VideoFrame` and `CameraFeedFrame` MUST derive from the picture frame of [14](14-pictures-imaging.md) (through `MediaFrame` for audio and video) so cropping, poster images and shape formatting behave like pictures. | P0 | M4 | A |
| IR-MED-002 | `OleObjectFrame`, `LegacyDiagramFrame`, the zoom frames and `Model3DFrame` MUST be sealed `GraphicFrame` subclasses; `InkShape` and `InkActionsShape` MUST be sealed `ContentPart` subclasses ([09](09-shapes-geometry.md)). | P0 | M4 | A |
| IR-MED-003 | Factories (`AddAudio`, `AddVideo`, `AddOleObject`, `AddSlideZoom`, `AddSectionZoom`, `AddSummaryZoom`, `AddInk`, `AddModel3D`) MUST be members of `ShapeCollection`; ActiveX controls MUST be created through `Slide.Controls`. | P0 | M4 | A |
| IR-MED-004 | Binary inputs MUST accept `Stream` and `ReadOnlyMemory<byte>`, and binary outputs MUST be streams over blob-store data (API7, FR-ARC-040). | P0 | M4 | A |
| IR-MED-005 | Times MUST be `TimeSpan`, volumes `Ratio`, coordinates `Length`; no float milliseconds or points in public API. | P0 | M4 | A |
| IR-MED-006 | Value types (`MediaTrim`, `MediaFade`, `MediaBookmark`, `MediaPlayback`, `InkPoint`, `InkBrush`, `Model3DView`) MUST be immutable records. | P0 | M4 | A |
| IR-MED-007 | `IMediaTimingService` and `ICaptionGenerator` MUST be public, provider-neutral contracts in the `PowerSharp` package. | P0 | M4 | A |
| IR-MED-008 | Every public type and member of this chapter MUST carry XML documentation citing the element or specification it maps to. | P1 | M4 | A |

### 4.2 Media assets

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MED-001 | `Presentation.Media` MUST list every embedded audio and video part once, deduplicated by content hash. | P0 | M4 | U |
| FR-MED-002 | Media data MUST stay in the blob store and MUST NOT be read during load (NFR-ARC-002). | P0 | M4 | B |
| FR-MED-003 | Adding media MUST detect the container from its signature (MP4/MOV, M4A, MP3, WAV, AVI, WMV/WMA/ASF, MPEG, OGG, FLAC, AIFF, MIDI) and set the content type and extension, or use the caller's content type when the signature is unknown. | P0 | M4 | U |
| FR-MED-004 | Data that is not a recognized audio or video container MUST be rejected unless the caller supplies a content type. | P1 | M4 | U |
| FR-MED-005 | `MediaAsset.OpenRead` MUST stream the data without copying it into memory. | P0 | M4 | U |
| FR-MED-006 | Saving MUST write each media part once with its content type, even when several frames reference it. WAVE bytes that are both media of `p14:media` and a sound of `a:wavAudioFile` or of a hyperlink MUST get one part for each use: PowerPoint 16.0 (build 20625, measured) does not open a file in which one part has both. | P0 | M4 | R |
| FR-MED-007 | `RemoveUnused` MUST drop assets no frame, transition or hyperlink sound references. | P1 | M4 | U |
| FR-MED-008 | Media used by transition and hyperlink sounds ([20](20-animation-transitions.md), [07](07-document-model.md)) MUST be the same `MediaAsset` instances. | P1 | M4 | U |

### 4.3 Audio and video frames

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MED-020 | Video frames MUST model embedded and linked video, with `a:videoFile` and `p14:media` pointing at the same source. | P0 | M4 | R |
| FR-MED-021 | Audio frames MUST model embedded and linked audio (`a:audioFile` with `p14:media`), embedded wave sounds (`a:wavAudioFile`) and CD audio ranges (`a:audioCd`). | P0 | M4 | R |
| FR-MED-022 | QuickTime media (`a:quickTimeFile`) MUST be modeled as linked video and preserved. | P2 | M4 | R |
| FR-MED-023 | `Trim` MUST map to `p14:trim` (start offset and amount trimmed from the end). | P0 | M4 | R |
| FR-MED-024 | `Fade` MUST map to `p14:fade` (fade-in and fade-out durations). | P0 | M4 | R |
| FR-MED-025 | Bookmarks MUST map to `p14:bmkLst/p14:bmk` with name and time, kept sorted by time, and MUST stay valid targets for media-bookmark animation triggers ([20](20-animation-transitions.md)). | P1 | M4 | R |
| FR-MED-026 | The poster frame of a video and the icon of an audio frame MUST be the frame's picture fill ([14](14-pictures-imaging.md)); replacing it MUST not touch the media. | P0 | M4 | U |
| FR-MED-027 | Replacing a frame's media MUST keep the frame, poster, playback, trim (clamped to the new duration when known) and captions, and drop bookmarks beyond the new duration. Setting `MediaFrame.Source` is the replacement. | P1 | M4 | U |
| FR-MED-028 | Switching between embedded and linked sources MUST update both the legacy media element and `p14:media` relationships. | P1 | M4 | U |
| FR-MED-029 | Linked media targets MUST be stored as written, resolved only through `IResourceResolver`, and never fetched implicitly (constraint C3). | P0 | M4 | U |
| FR-MED-030 | `IsNarration` and `Origin` MUST identify narration audio and slide-recording or screen-recording media from their markup (section 13), and the recordings MUST be preserved with their timing ([20](20-animation-transitions.md)). | P1 | M4 | R |
| FR-MED-031 | New media frames MUST be created with PowerPoint's markup: the legacy media element, `p14:media` in the extension list, an `a:hlinkClick` with action `ppaction://media`, and a poster or icon picture. | P0 | M4 | R |
| FR-MED-032 | A media frame whose media part is missing MUST load, render its picture, and report `PS1501`. | P0 | M4 | U |

### 4.4 Playback

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MED-040 | `MediaFrame.Playback` MUST read and write start mode, volume, loop, rewind, hide-when-not-playing, play-across-slides and full screen through `IMediaTimingService`, which [20](20-animation-transitions.md) implements over the timing tree. | P0 | M4 | U |
| FR-MED-041 | A presentation MUST have the timing service of chapter 20 from the start; the host can replace it, and `null` turns it off. Without a timing service, and for a frame that the timing does not mention, reading `Playback` MUST return the documented defaults (in click sequence, medium volume, no loop, no rewind, shown, this slide only, windowed). Without a service, setting it MUST throw `InvalidOperationException` naming the missing service. | P0 | M4 | U |
| FR-MED-042 | `MediaStart` MUST cover the inventoried play modes: in click sequence, automatically, when clicked, across all slides (via `PlayAcrossSlides`), and `Custom` for timing that matches no preset. | P0 | M4 | U |
| FR-MED-043 | `MediaVolume` MUST map to `p:cMediaNode@vol` and `@mute` and expose the presets mute, low (25%), medium (50%) and loud (100%), classifying other levels to the nearest preset only for display (section 13). | P0 | M4 | U |
| FR-MED-044 | `FullScreen` MUST apply to video frames only. | P1 | M4 | U |
| FR-MED-045 | Playback changes through operations and the typed API MUST use the same service, so both paths produce identical timing trees (FR-ARC-090). | P0 | M4 | U |

### 4.5 Captions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MED-060 | Video frames MUST model caption tracks with identifier, label, language and WebVTT data, mapped to the caption-track markup of [MS-PPTX] (section 13). | P0 | M4 | R |
| FR-MED-061 | Adding a caption track MUST validate the data as WebVTT (signature, cue timings, settings syntax) and reject invalid files with line numbers. | P0 | M4 | U |
| FR-MED-062 | `CaptionTrack.Parse` MUST return cues with identifiers, start and end times, settings and text; `GetPlainText` MUST return cue text without markup. | P0 | M4 | U |
| FR-MED-063 | Caption files read from presentations MUST be preserved byte for byte even when invalid, reporting `PS1503`. | P0 | M4 | R |
| FR-MED-064 | Enhancement: `AddSrt` MUST convert SubRip files to WebVTT (timestamps, cue numbers and basic markup). | P2 | M4 | U |
| FR-MED-065 | Enhancement: `GenerateAsync` MUST call an `ICaptionGenerator` (implemented in [39](39-ai-services-mcp.md) with a speech-to-text client) with the media stream, validate the returned WebVTT and add it as a track. | P1 | M6 | U |
| FR-MED-066 | Enhancement: caption text MUST feed text search, `DeckView` and accessibility exports, so captions are as visible to agents as slide text. | P1 | M4 | U |
| FR-MED-067 | Caption languages MUST be valid BCP 47 tags. | P1 | M4 | U |

### 4.6 Media probing and placeholders

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MED-080 | Enhancement: `MediaProbeInfo` MUST report duration, video width and height, frame rate, audio channels and sample rate, and codec identifiers by reading container headers only (ISO base media file format boxes, RIFF chunks, ASF header objects, MPEG audio frame headers). For MPEG audio only what the permitted sources of section 1 give is reported: the codec, channels and sampling rate of the first frame; the duration for Layer III and for Layer II at 48 and 24 kHz. The MIME Sniffing Standard gives the bit rates of Layer III of MPEG-2 and 2.5 in its table `mp2.5-rates` with the scale 72; its conditions name the wrong half of the versions, and the names of the tables are right. For Layer I and for Layer II at other rates the duration (and where not given, the sampling rate) stays empty and the result is partial, because no permitted source gives their bit rate or rate tables. | P1 | M4 | U |
| FR-MED-081 | Probing MUST read at most 4 MiB of the blob (seeking allowed), never decode media, and return partial information for truncated or unknown containers. | P0 | M4 | U |
| FR-MED-082 | Videos without a poster image MUST render the team-authored video placeholder and audio frames without an icon the team-authored speaker icon (section 7). | P0 | M4 | V |
| FR-MED-083 | Enhancement: `MediaFrame.SetPoster` MUST accept an image and the `addMedia` operation MUST accept a poster, because PowerSharp does not extract video frames. | P0 | M4 | U |

### 4.7 OLE objects

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MED-090 | `OleObjectFrame` MUST model ProgID, object name, display-as-icon, embedded or linked source, color-scheme following, image size and preview picture from `p:oleObj` and its children. | P0 | M4 | R |
| FR-MED-091 | Both PowerPoint forms MUST be read: the Office 2010 form (`p:oleObj` with a `p:pic` preview) and the VML form (`mc:AlternateContent` whose choice uses a VML shape for the preview); the writer MUST emit the Office 2010 form and keep the VML choice when it was read. | P0 | M4 | R |
| FR-MED-092 | Linked objects MUST keep their external target and update-automatically flag; targets MUST resolve only through `IResourceResolver`. | P0 | M4 | R |
| FR-MED-093 | `DisplayAsIcon` changes MUST keep the current preview unless a new one is supplied; switching to icon MUST generate a team-authored icon with the object label when a rendering service is available, otherwise keep the preview and report it as stale. | P1 | M4 | U |
| FR-MED-094 | `AddOleObject` from any file MUST embed it as a `Package` object (section 6.6) with an icon preview and the file name as label. The label is drawn when `Presentation.OleIconRenderer` is set, for example to `OleIconRenderer.Instance` of PowerSharp.Rendering; without it the default icon has no label, because the core library cannot draw text. | P0 | M4 | R |
| FR-MED-095 | `AddOleObject` from an OOXML document (workbook, document, presentation, including macro-enabled variants) MUST embed it as a package part with the matching ProgID. | P0 | M4 | R |
| FR-MED-096 | `AddOleObject` with a link MUST create a linked object with the given ProgID and optional preview. | P1 | M4 | R |
| FR-MED-097 | Enhancement: embedding a PowerPoint presentation MUST be able to generate its content preview by rendering its first slide when the rendering services are available. | P2 | M4 | V |
| FR-MED-098 | The preview picture MUST render through [14](14-pictures-imaging.md) (typically EMF or WMF); a missing preview MUST render the team-authored OLE placeholder and report `PS1505`. | P0 | M4 | V |
| FR-MED-099 | `PreviewTitle` MUST map to the preview picture's title, covering the inventoried substitute-picture title. | P2 | M4 | R |

### 4.8 OLE embedded data

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MED-110 | `OleEmbeddedData.Kind` MUST distinguish compound-file storages, OOXML packages and unknown data by signature and relationship type. | P0 | M4 | U |
| FR-MED-111 | For compound files, the reader MUST parse `\1CompObj` (user type, clipboard format, ProgID strings, Unicode variants) and the root CLSID ([MS-OLEDS], [MS-CFB]) without loading other streams. | P0 | M4 | U |
| FR-MED-112 | For `Package` objects, the reader MUST parse `\1Ole10Native` into label, source path, temporary path and data (section 6.6) and expose the embedded file name and extension. | P0 | M4 | U |
| FR-MED-113 | `OpenNativeData` MUST return the embedded file for packages, the package for OOXML embeddings, the content stream for ProgIDs listed in the team-authored native-stream table (for example `CONTENTS` of PDF objects), the compound file itself for storage-based documents (legacy Office formats), and the whole compound file otherwise. | P0 | M4 | U |
| FR-MED-114 | `ReplaceData` MUST replace the embedded part (new blob, ProgID and, for packages, a rebuilt `\1Ole10Native`), keep the frame, and keep or replace the preview per `OlePreviewPolicy`. | P0 | M4 | U |
| FR-MED-115 | Compound files written for new `Package` objects MUST contain `\1Ole`, `\1CompObj` and `\1Ole10Native` streams and the Package CLSID, deterministic for the same input (constraint C8). | P0 | M4 | U |
| FR-MED-116 | Invalid compound files MUST be preserved, report `PS1504`, and expose `Kind = Unknown` with the raw bytes as native data. | P0 | M4 | U |
| FR-MED-117 | Extraction and replacement MUST never activate or execute embedded content. | P0 | M4 | A |

### 4.9 ActiveX controls

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MED-130 | `Slide.Controls` MUST model every `p:control` with name, class ID, persistence kind, properties, binary data, frame and fallback picture. | P0 | M4 | R |
| FR-MED-131 | Property-bag controls MUST expose their `ax:ocxPr` name/value pairs (including font and picture properties) as editable properties. | P0 | M4 | R |
| FR-MED-132 | Stream, stream-init and storage persistence MUST be preserved byte for byte; for Microsoft Forms 2.0 class IDs the persisted properties MUST be decoded read-only per [MS-OFORMS]. | P1 | M4 | U |
| FR-MED-133 | The control frame MUST come from the fallback picture, else the VML shape referenced by `spid`; changing it MUST update both. | P0 | M4 | R |
| FR-MED-134 | `Controls.AddWindowsMediaPlayer(bounds, url)` MUST create the Windows Media Player control with property-bag persistence and a team-authored default property set recorded from PowerPoint output, covering the inventoried control type. | P1 | M4 | R |
| FR-MED-135 | Removing a control MUST remove its parts, relationships and VML shape. | P0 | M4 | R |
| FR-MED-136 | Controls MUST render their fallback picture, else the team-authored control placeholder with the control name. | P0 | M4 | V |

### 4.10 Legacy diagrams

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MED-150 | A `p:graphicFrame` whose compatibility `com:legacyDrawing` refers to a VML shape carrying Office diagram properties MUST be modeled as `LegacyDiagramFrame` with its diagram kind (section 13). | P1 | M4 | R |
| FR-MED-151 | Legacy diagrams MUST be preserved with their VML shapes and legacy diagram text part byte for byte. | P0 | M4 | R |
| FR-MED-152 | `ConvertToGroup` MUST replace the frame by a group of DrawingML shapes converted from the VML shapes (team-authored VML subset of section 6.9), keeping text. | P1 | M4 | V |
| FR-MED-153 | `ConvertToSmartArt` MUST map organization chart, cycle, radial, pyramid, Venn and target diagrams to the team-chosen SmartArt layouts of [18](18-smartart.md) with node text and hierarchy. | P2 | M4 | V |
| FR-MED-154 | Rendering MUST draw the converted group computed on demand and cached; when conversion fails nothing is drawn and `PS1507` is reported. | P2 | M4 | V |

### 4.11 Zoom objects

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MED-160 | Slide zoom frames MUST model target slide, image kind, image, return-to-parent, show-background and transition duration from the slide-zoom extension. | P1 | M4 | R |
| FR-MED-161 | Section zoom frames MUST model the target section with the same options. | P1 | M4 | R |
| FR-MED-162 | Summary zoom frames MUST model their layout and one item per section with title, description, options, image and bounds. | P1 | M4 | R |
| FR-MED-163 | New zoom frames MUST be written in `mc:AlternateContent` with a fallback picture carrying a hyperlink to the target (slide jump or first slide of the section), as PowerPoint does. | P1 | M4 | R |
| FR-MED-164 | Deleting a target slide or section MUST keep the zoom, report it stale (`PS1508`) and render its stored image. | P1 | M4 | U |
| FR-MED-165 | Moving slides between sections MUST keep section zoom targets by section identity. | P1 | M4 | U |
| FR-MED-166 | Enhancement: `RefreshImage` MUST regenerate a zoom's preview image by rendering its target (without the background when `ShowBackground` is false) through a renderer registered by the rendering package (`Presentation.ZoomImageRenderer`, `ZoomImageRenderer.Instance`). | P2 | M4 | V |
| FR-MED-167 | Enhancement: render options MUST allow live previews (rendering the target at render time) instead of the stored image. | P2 | M4 | V |
| FR-MED-168 | Adding or removing summary zoom items MUST lay out items for the grid layout by the team-authored grid rule (section 6.10). | P2 | M4 | U |
| FR-MED-169 | Zoom frame outlines and effects MUST use the formatting model of [10](10-fill-line-effects-3d.md). | P1 | M4 | R |

### 4.12 Ink

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MED-180 | Content parts whose target is an InkML part MUST be modeled as `InkShape` (traces present) or `InkActionsShape` (no traces) and the part preserved. | P0 | M4 | R |
| FR-MED-181 | The InkML reader MUST support contexts, trace formats with channels (X, Y, F, T and others), channel properties (resolution, units), canvas transforms, brushes and brush properties, traces, trace groups and annotations (W3C InkML). | P0 | M4 | U |
| FR-MED-182 | Trace data MUST decode explicit (`!`), first-difference (`'`) and second-difference (`"`) values, missing channel values, and per-trace encoding state as InkML specifies. | P0 | M4 | U |
| FR-MED-183 | Coordinates MUST convert to EMU through channel units and resolutions and map onto the content part's frame by section 6.11. | P0 | M4 | V |
| FR-MED-184 | Brushes MUST model color, width, height, tip, transparency, highlighter raster operation, ignore-pressure, fit-to-curve and anti-aliasing. | P0 | M4 | R |
| FR-MED-185 | Office ink-effect brush properties MUST map to `InkEffect` (bronze, galaxy, gold, lava, ocean, rainbow glitter, rose gold, silver), keeping unknown tokens raw (section 13). | P1 | M4 | R |
| FR-MED-186 | Annotations and Office ink metadata (`inkml:annotationXML` and other namespaces) MUST be preserved. | P0 | M4 | R |
| FR-MED-187 | Adding and editing traces and brushes MUST write valid InkML (explicit values, PowerPoint's channel layout) while keeping unedited traces byte-stable. | P1 | M4 | R |
| FR-MED-188 | Ink without parseable InkML MUST render its fallback picture and report `PS1509`. | P0 | M4 | V |
| FR-MED-189 | Ink in slide recordings (traces with timing used by ink replay) MUST be preserved with their timing nodes ([20](20-animation-transitions.md)). | P1 | M4 | R |

### 4.13 3D models

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MED-200 | `Model3DFrame` MUST model the GLB part, view parameters (camera, model transform, units), lights and the poster image from the 3D-model extension, preserving every element it does not model. | P1 | M4 | R |
| FR-MED-201 | GLB data MUST be validated per the glTF 2.0 binary container (magic, version 2, total length, JSON chunk first, optional BIN chunk, 4-byte alignment) and the JSON chunk's `asset.version` MUST be 2.0. | P1 | M4 | U |
| FR-MED-202 | `Model3DInfo` MUST report generator, mesh, node, material, animation and image counts, used and required extensions, and scene bounds from accessor minimum and maximum values. | P1 | M4 | U |
| FR-MED-203 | 3D models MUST render their poster image, else the fallback picture of their AlternateContent, else the team-authored 3D placeholder. | P1 | M4 | V |
| FR-MED-204 | Changing `View` without a 3D renderer MUST keep the old poster, mark it stale and report `PS1510` at info level. | P1 | M4 | U |
| FR-MED-205 | `ReplaceModel` MUST validate the new GLB, keep the frame and view, and mark the poster stale. | P1 | M4 | U |
| FR-MED-206 | New 3D models MUST be written with a fallback picture in `mc:AlternateContent`, as PowerPoint does. | P1 | M4 | R |
| FR-MED-207 | `Model3DPosterRenderer` draws glTF meshes with a depth buffer and Lambert shading. It is used at a save when `Presentation.Model3DPosterRenderer` is set and the poster is out of date or a placeholder, and by the renderer for a poster that is out of date. Models with textures, skins, morph targets, sparse or compressed accessors, or more than 2,000,000 vertices, indices or triangles MUST keep their poster. | P3 | M7 | V |
| FR-MED-208 | Animated 3D models and their animations MUST be preserved ([20](20-animation-transitions.md)). | P1 | M4 | R |

### 4.14 Camera feeds and recordings

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MED-220 | Camera-feed (Cameo) objects MUST be recognized from their Office extension, modeled as `CameraFeedFrame`, and preserved. | P1 | M4 | R |
| FR-MED-221 | Camera feeds MUST render their stored picture, else the team-authored camera placeholder. | P1 | M4 | V |
| FR-MED-222 | Slide recordings (narration audio, recorded presenter video, recorded ink) MUST round-trip with their media, timing and extensions unchanged. | P1 | M4 | R |
| FR-MED-223 | Enhancement: `Presentation.Recordings` MUST list, per slide, the recorded narration, presenter video and ink with durations from probing, so agents can review or remove recordings. | P2 | M4 | U |

## 5. Serialization mapping

PPTX mapping only; PPT and ODP mappings are in [22](22-ppt-binary-io.md) and [23](23-odp-io.md). Office extension elements whose exact names this chapter could not confirm are listed in section 13 and MUST be checked against the cited specification before implementation; unknown content is always preserved.

### 5.1 Audio and video

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-MED-001 | `a:videoFile@r:link` MUST map through a relationship of type `http://schemas.openxmlformats.org/officeDocument/2006/relationships/video`: an internal target is embedded media, `TargetMode="External"` is linked media. | P0 | M4 | R |
| SR-MED-002 | `a:audioFile@r:link` MUST map the same way through the `…/relationships/audio` type. | P0 | M4 | R |
| SR-MED-003 | `a:quickTimeFile@r:link` MUST map to linked video and be preserved. | P2 | M4 | R |
| SR-MED-004 | `a:wavAudioFile` MUST map `r:embed` (audio relationship) and `name` to `EmbeddedWave`. It MUST NOT be written next to `p14:media`, which PowerPoint 16.0 (build 20625, measured) does not open: an `EmbeddedWave` with trim, fade, bookmarks or captions is written as `a:audioFile` with `p14:media`, and a name that is lost is reported (`PS0102`). | P0 | M4 | R |
| SR-MED-005 | `a:audioCd` MUST map `a:st` and `a:end` (`track`, `time`) to `AudioCdRange`. | P1 | M4 | R |
| SR-MED-006 | `p14:media` in the `p:nvPr` extension list (URI `{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}`) MUST map `r:embed` or `r:link` (relationship type `http://schemas.microsoft.com/office/2007/relationships/media`) to the frame's source; when it disagrees with the legacy element, `p14:media` wins and `PS1502` is reported. | P0 | M4 | R |
| SR-MED-007 | `p14:trim@st` and `@end` (milliseconds) MUST map to `Trim`. | P0 | M4 | R |
| SR-MED-008 | `p14:fade@in` and `@out` (milliseconds) MUST map to `Fade`. | P0 | M4 | R |
| SR-MED-009 | `p14:bmkLst/p14:bmk@name` and `@time` (milliseconds) MUST map to `Bookmarks`. | P1 | M4 | R |
| SR-MED-010 | The media frame's `p:blipFill` MUST map to the poster or icon through [14](14-pictures-imaging.md); new frames MUST carry `a:hlinkClick` with `action="ppaction://media"` and an empty `r:id`. | P0 | M4 | R |
| SR-MED-011 | Media parts MUST be written as `/ppt/media/media{n}.{ext}` with content types by container (`video/mp4`, `video/quicktime`, `video/x-ms-wmv`, `video/avi`, `video/mpeg`, `audio/mpeg`, `audio/mp4`, `audio/wav`, `audio/x-ms-wma`, `audio/midi`, `audio/aiff`), keeping the content type read from the file for existing parts. | P0 | M4 | R |
| SR-MED-012 | New media frames MUST reference the same part through both the legacy element relationship and the `p14:media` relationship. PowerPoint 16.0 (build 20625, measured) does so for audio; for embedded video it writes a legacy relationship with the external target `NULL`, which readers MUST NOT take for a disagreement (SR-MED-006) or a missing part. | P0 | M4 | R |
| SR-MED-013 | Caption tracks MUST map to the caption-track markup of [MS-PPTX] with WebVTT parts (content type `text/vtt`), preserving markup this chapter does not model. | P1 | M4 | R |
| SR-MED-014 | Timing-tree elements of media (`p:audio`, `p:video`, `p:cMediaNode`) MUST be read and written only by [20](20-animation-transitions.md); this chapter's facade goes through `IMediaTimingService`. | P0 | M4 | A |

### 5.2 OLE objects

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-MED-020 | A `p:graphicFrame` with `a:graphicData@uri="http://schemas.openxmlformats.org/presentationml/2006/ole"` containing `p:oleObj` (directly or in `mc:AlternateContent` branches) MUST map to `OleObjectFrame`. | P0 | M4 | R |
| SR-MED-021 | `p:oleObj` MUST map `spid`, `name`, `showAsIcon` (default false), `r:id`, `imgW`, `imgH` and `progId`. | P0 | M4 | R |
| SR-MED-022 | `p:embed@followColorScheme` (`full`, `textAndBackground`, `none`) or `p:link@updateAutomatic` (default false) MUST map to the source and color-scheme members. | P0 | M4 | R |
| SR-MED-023 | `p:oleObj/p:pic` MUST map to `Preview` (and its title to `PreviewTitle`) through the picture mapping of [14](14-pictures-imaging.md). | P0 | M4 | R |
| SR-MED-024 | Embedded data MUST map through relationship types `http://schemas.openxmlformats.org/officeDocument/2006/relationships/oleObject` (compound file, content type `application/vnd.openxmlformats-officedocument.oleObject`) and `…/relationships/package` (OOXML package with its own content type); linked objects use an external `oleObject` relationship. | P0 | M4 | R |
| SR-MED-025 | The VML form (an `mc:Choice` requiring `v` whose `p:oleObj@spid` names a shape in the slide's VML drawing part, relationship type `…/relationships/vmlDrawing`) MUST be preserved; frame edits MUST update the VML shape's position and size. | P1 | M4 | R |
| SR-MED-026 | New objects MUST be written in the Office 2010 form (`p:oleObj` with `p:embed` or `p:link` and `p:pic`) in parts named `/ppt/embeddings/oleObject{n}.bin` or `/ppt/embeddings/{document name}{n}.{ext}` for packages. | P0 | M4 | R |
| SR-MED-027 | Compound files for new `Package` objects MUST contain `\1Ole` (version 0x02000001, no link), `\1CompObj` (user type, clipboard format and ProgID `Package`, Unicode marker and strings) and `\1Ole10Native` (section 6.6), with root CLSID `{0003000C-0000-0000-C000-000000000046}`. | P0 | M4 | U |
| SR-MED-028 | OOXML embeddings MUST use the team-verified ProgIDs `Excel.Sheet.12`, `Excel.SheetMacroEnabled.12`, `Word.Document.12`, `Word.DocumentMacroEnabled.12`, `PowerPoint.Show.12` and `PowerPoint.ShowMacroEnabled.12` by content type. | P0 | M4 | R |

### 5.3 ActiveX controls

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-MED-040 | `p:controls/p:control` MUST map `spid`, `name`, `r:id`, `imgW` and `imgH`, and its Office 2010 `p:pic` fallback inside `mc:AlternateContent`. | P0 | M4 | R |
| SR-MED-041 | The control part (relationship type `http://schemas.openxmlformats.org/officeDocument/2006/relationships/control`, content type `application/vnd.ms-office.activeX+xml`) MUST map `ax:ocx@ax:classid`, `@ax:persistence` (`persistPropertyBag`, `persistStream`, `persistStreamInit`, `persistStorage`), `@ax:license`, `@r:id`, and `ax:ocxPr` (`ax:name`, `ax:value`, nested `ax:font` and `ax:picture`) ([MS-OFFMACRO]). | P0 | M4 | R |
| SR-MED-042 | Binary persistence parts (relationship type `http://schemas.microsoft.com/office/2006/relationships/activeXControlBinary`, content type `application/vnd.ms-office.activeX`) MUST be preserved byte for byte. | P0 | M4 | R |
| SR-MED-043 | The control's VML shape MUST be preserved and its position updated when the frame changes. | P1 | M4 | R |

### 5.4 Legacy diagrams and zoom objects

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-MED-050 | A `p:graphicFrame` with `a:graphicData@uri="http://schemas.openxmlformats.org/drawingml/2006/compatibility"` whose `com:legacyDrawing@spid` names a VML shape carrying Office diagram markup MUST map to `LegacyDiagramFrame`; the VML shapes and the legacy diagram text part MUST be preserved. | P1 | M4 | R |
| SR-MED-060 | Slide zooms (`a:graphicData@uri="http://schemas.microsoft.com/office/powerpoint/2016/slidezoom"`) MUST map the zoom object's target slide ID and the zoom properties (identifier, image type `preview` or `cover`, return to parent, show background, transition duration in milliseconds) plus the zoom's picture fill and shape properties ([MS-PPTX]). | P1 | M4 | R |
| SR-MED-061 | Section zooms (`…/powerpoint/2016/sectionzoom`) MUST map the target section identifier and the same zoom properties. | P1 | M4 | R |
| SR-MED-062 | Summary zooms (`…/powerpoint/2016/summaryzoom`) MUST map the layout and one zoom object per section with bounds, title, description and zoom properties. | P1 | M4 | R |
| SR-MED-063 | Zoom frames MUST be written inside `mc:AlternateContent` requiring the zoom namespace, with a fallback `p:pic` whose `a:hlinkClick` uses `ppaction://hlinksldjump` to the target slide (the first slide of a section for a section zoom). The fallback of a summary zoom MUST be a `p:grpSp` with one such picture for each section ([MS-PPTX] section 2.2.15; PowerPoint 16.0 build 20625 writes the same). | P1 | M4 | R |
| SR-MED-064 | New zoom identifiers MUST be GUIDs derived deterministically from the presentation ID seed (constraint C8). | P1 | M4 | U |

### 5.5 Ink

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-MED-070 | A content part (`p:contentPart` or `p14:contentPart`) whose target has content type `application/inkml+xml` MUST map to an ink shape; its relationship type MUST be kept as read, and new ink parts MUST use the type PowerPoint writes (section 13). | P0 | M4 | R |
| SR-MED-071 | InkML MUST map `inkml:ink`, `inkml:definitions`, `inkml:context` (`xml:id`, `inkml:canvas`, `inkml:canvasTransform`, `inkml:traceFormat`, `inkml:inkSource`, `inkml:timestamp`), `inkml:channel` (`name`, `type`, `units`, `min`, `max`), `inkml:channelProperty` (`channel`, `name`, `value`, `units`), `inkml:brush` with `inkml:brushProperty` (`name`, `value`, `units`), `inkml:trace` (`xml:id`, `contextRef`, `brushRef`, `timeOffset`, `duration`, `type`), `inkml:traceGroup`, `inkml:annotation` and `inkml:annotationXML`, preserving unknown elements. | P0 | M4 | R |
| SR-MED-072 | Brush properties `width`, `height`, `color` (`#RRGGBB`), `transparency` (0–255), `tip` (`ellipse`, `rectangle`), `rasterOp` (`copyPen`, `maskPen`), `ignorePressure`, `antiAliased` and `fitToCurve` MUST map to `InkBrush`; Office ink-effect properties MUST map to `InkEffect` (section 13). | P0 | M4 | R |
| SR-MED-073 | The writer MUST keep unedited traces byte-stable and write new traces with explicit values in the context's trace format. | P1 | M4 | R |
| SR-MED-074 | Ink content parts MUST be written inside `mc:AlternateContent` requiring `p14` with a fallback picture when a rendering service can produce one, otherwise keeping the read fallback (FR-SHP-009 handling, `PS0905`). | P1 | M4 | R |

### 5.6 3D models, camera feeds and recordings

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-MED-080 | 3D models (`a:graphicData@uri="http://schemas.microsoft.com/office/drawing/2017/model3d"`) MUST map the model element's `r:embed` (relationship type `http://schemas.microsoft.com/office/2017/06/relationships/model3d`, glTF binary part), shape properties, camera (position, up vector, look-at point, perspective field of view), model transform (meters per model unit, pre-translation, scale, rotation, post-translation), raster poster (renderer name and version, blip), viewport and lights ([MS-ODRAWXML]), preserving unmodeled elements. | P1 | M4 | R |
| SR-MED-081 | 3D-model frames MUST be read from and written to `mc:AlternateContent` requiring the `am3d` namespace with a fallback picture. | P1 | M4 | R |
| SR-MED-090 | Camera-feed objects MUST be recognized from their [MS-PPTX] extension in the frame's non-visual properties and preserved verbatim. | P1 | M4 | R |
| SR-MED-091 | Recording markup (narration flags, recorded media and their timing) MUST be preserved verbatim. | P1 | M4 | R |

## 6. Behaviour and algorithms

### 6.1 Media signatures

| Container | Signature | Kind |
|---|---|---|
| ISO base media (MP4, M4V, M4A, MOV) | `ftyp` box at offset 4 (brand decides audio or video; `qt  ` for QuickTime) | Video, or audio for audio-only brands |
| WAVE | `RIFF` … `WAVE` | Audio |
| AVI | `RIFF` … `AVI ` | Video |
| ASF (WMV, WMA) | ASF header object GUID `30 26 B2 75 8E 66 CF 11 A6 D9 00 AA 00 62 CE 6C` | By stream properties |
| MPEG audio (MP3) | `ID3` tag or frame sync (11 set bits) | Audio |
| MPEG program stream | `00 00 01 BA` | Video |
| Ogg | `OggS` | By codec page |
| FLAC | `fLaC` | Audio |
| AIFF | `FORM` … `AIFF` or `AIFC` | Audio |
| MIDI | `MThd` | Audio |

### 6.2 Probing (Enhancement)

ISO base media files read `moov/mvhd` (duration, timescale), each `trak/tkhd` (width, height) and `stsd` sample entries (codec four-character code), following `moov` at the end of the file by seeking. WAVE reads `fmt ` and `data` chunk sizes. AVI reads `avih` and `strh`/`strf`. ASF reads the file properties and stream properties objects. MPEG audio skips ID3 tags, reads the first frame header and walks the frames for the duration (which covers variable bit rates); when the walk cannot reach the end it estimates from size and bit rate only if the frames read have one bit rate. Xing and VBRI headers are not read: no permitted source describes them. Every read is bounded by the 4 MiB budget and cancellation; failures produce partial results and `PS1511`.

### 6.3 Playback facade mapping (informative)

[20](20-animation-transitions.md) implements `IMediaTimingService`; the mapping it follows:

| `MediaPlayback` member | Timing-tree representation |
|---|---|
| `Start` | Media effect in the main sequence on click (`InClickSequence`), with or after the previous effect at slide start (`Automatically`), or an interactive sequence triggered by the frame (`WhenClicked`); anything else is `Custom` |
| `Volume` | `p:cMediaNode@vol` and `@mute` |
| `Loop` | Repeat count `indefinite` on the media node's common time node |
| `Rewind` | Fill behaviour of the media node's time node (section 13) |
| `HideWhenNotPlaying` | `p:cMediaNode@showWhenStopped="0"` |
| `PlayAcrossSlides` | `p:cMediaNode@numSld` |
| `FullScreen` | `p:video@fullScrn` |

### 6.4 WebVTT

Validation follows the W3C WebVTT parsing rules: the `WEBVTT` signature (optionally after a byte-order mark), blocks separated by blank lines, cue timings `hh:mm:ss.ttt --> hh:mm:ss.ttt` (hours optional) with start ≤ end, optional settings (`vertical`, `line`, `position`, `size`, `align`, `region`), and NOTE, STYLE and REGION blocks. Errors give the line number. `GetPlainText` strips cue markup (`<b>`, `<i>`, `<u>`, `<c>`, `<v>`, `<lang>`, `<ruby>`, timestamps) and decodes character references.

SubRip conversion (Enhancement) maps cue numbers to identifiers, `,` to `.` in timestamps, and `<b>`, `<i>`, `<u>` markup unchanged; other markup is stripped.

### 6.5 Volume presets

Mute is `mute="1"`; low, medium and loud are 25%, 50% and 100% of `vol`; levels between presets are kept exactly and only classified to the nearest preset for display (section 13).

### 6.6 OLE Package layout

`\1Ole10Native` starts with a 4-byte little-endian size of the native data that follows. For `Package` objects the native data is the layout recorded by the team from objects created with Windows' packager: a 2-byte type (2), the label and the source path as NUL-terminated ANSI strings, a 4-byte value (0x00030000), the temporary path as a 4-byte length plus NUL-terminated ANSI string, the 4-byte data length and the file data, then optional Unicode variants (4-byte character count plus UTF-16) of the temporary path, label and source path. Readers accept missing Unicode variants; writers emit both forms with the file name as label and as paths.

### 6.7 Native data extraction

| Embedded data | Native data | File name |
|---|---|---|
| OOXML package | The package bytes | `{object name}.{extension from content type}` |
| Compound file with `\1Ole10Native` (Package) | The file data | The label |
| Compound file with a ProgID in the team-authored native-stream table (for example `AcroExch.Document` → `CONTENTS`) | That stream | `{object name}.{table extension}` |
| Compound file of a legacy Office document (`Excel.Sheet.8`, `Word.Document.8`, `PowerPoint.Show.8`) | The compound file itself | `{object name}.xls`, `.doc`, `.ppt` |
| Anything else | The whole compound file | `{object name}.bin` |

### 6.8 ActiveX property bags

Property-bag controls expose `ax:ocxPr` pairs in document order; `SetProperty` adds, replaces or (with `null`) removes a pair; font and picture properties are exposed as read-only summaries and preserved. The Windows Media Player template is a team-authored list of properties (for example `URL`, `autoStart`, `uiMode`, `stretchToFit`) recorded from a control PowerPoint created.

### 6.9 Legacy diagram conversion

The VML subset converted to DrawingML for rendering and `ConvertToGroup`: `v:group` (coordinate origin and size map to group child offset and extent), `v:shape` with an `o:spt` shape type (mapped to presets by a team-authored table derived from [MS-ODRAW] shape types) or a path, `v:rect`, `v:roundrect`, `v:oval`, `v:line`, `v:polyline`, fill and stroke colors and weights, and `v:textbox` text with basic paragraph formatting. Other VML is ignored with `PS1507`. `ConvertToSmartArt` maps the diagram kind to a SmartArt layout chosen by the team (organization chart → hierarchy, cycle → basic cycle, radial → basic radial, pyramid → basic pyramid, Venn → basic Venn, target → target list) and builds nodes from the diagram's text in hierarchy order.

### 6.10 Summary zoom grid layout

Items have the aspect of the slide (a = slide width / slide height). For n items in a frame of width W and height H, each column count c from 1 to n has r = ceil(n / c) rows and an item width w = min(0.9 W / c, 0.9 H a / r); the smallest c with the largest w is used, h = w / a, and the gap between items is h / 15 in both directions. The block of items is centred in the frame and filled row by row, the last row aligned to the left. The fixed layout keeps the bounds the caller or file sets. (Measured with PowerPoint 16.0 build 20625, which lays a grid layout out again when it opens the file.)

### 6.11 Ink coordinates and strokes

1. Channel values convert to centimetres using `units` and `resolution` channel properties (default: the trace format's units), then to EMU (1 cm = 360,000 EMU); the context's canvas transform applies first.
2. The box of all points (without the pen) maps onto the content part's frame by scale and translation (section 13): the leftmost and highest points lie on the left and top edges. The size of the box on an axis is the distance between its outermost points plus one whole number of the channel (360 EMU at 1,000 per cm), and the scale is the frame's extent divided by that size; an axis on which the points have no extent has scale 1. Both scales are 1 when an extent of the frame is 0, or, for channels of 1,000 per cm, when on both axes the extent differs from the size of the box by at most the smallest width of the brushes in use; a rotation then turns around the center of the box instead of the frame. The pen is not scaled, and flips of the frame do not apply. Frame moves and resizes change only the content part's transform. Written frames have the size of the box times the scale. (Measured with PowerPoint 16.0 build 20625.)
3. Each trace becomes a path: a polyline, or with `fitToCurve` a centripetal Catmull–Rom spline converted to cubic Béziers.
4. Width: the brush width, scaled per point by pressure when the trace has pressure values and `ignorePressure` is false (scale = 0.244 + 1.511 × p, with p the pressure normalized to 0 to 1 over the range of its channel, so half pressure draws the brush width; measured with PowerPoint 16.0 build 20625 and a 180,000 EMU pen); variable widths produce a filled outline from offset curves; ellipse tips use round caps and joins, rectangle tips square caps and miter joins.
5. Color alpha = 1 − transparency/255. Highlighter traces (`maskPen`) are drawn into an isolated layer at full opacity and composited with the multiply blend mode.

### 6.12 GLB validation

The 12-byte header holds magic `glTF` (0x46546C67), version 2 and the total length, which must equal the data length. The first chunk must be JSON (type 0x4E4F534A) with a length that is a multiple of 4; an optional second chunk is BIN (type 0x004E4942); further chunks are ignored. The JSON (System.Text.Json, depth ≤ 64) must contain `asset.version` "2.0"; counts and extensions come from the top-level arrays; bounds combine the `min` and `max` of `POSITION` accessors transformed by node matrices of the default scene.

### 6.13 Placeholders

All placeholders are team-authored vector drawings scaled to the frame: video (dark rectangle with a centred play triangle at 20% of the short side), speaker icon, OLE object (light rectangle with a document glyph and the label or ProgID), ActiveX control (outlined rectangle with the control name), 3D model (cube glyph), camera feed (camera glyph on a dark background).

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-MED-001 | Video frames MUST render their poster image with the picture rules of [14](14-pictures-imaging.md); playback controls are never drawn. | P0 | M4 | V |
| RR-MED-002 | Video frames without a poster and audio frames without an icon MUST render the placeholders of section 6.13. | P0 | M4 | V |
| RR-MED-003 | Media with `HideWhenNotPlaying` MUST be omitted only when rendering with slide-show semantics (`RenderOptions.SlideShowSemantics`, [24](24-scene-construction.md)); other renders show them. | P1 | M4 | V |
| RR-MED-004 | OLE frames MUST render their preview stretched to the frame, else the OLE placeholder. | P0 | M4 | V |
| RR-MED-005 | ActiveX controls MUST render their fallback picture, else the control placeholder. | P0 | M4 | V |
| RR-MED-006 | Legacy diagrams MUST render their converted group (section 6.9). | P2 | M4 | V |
| RR-MED-007 | Slide and section zooms MUST render their image stretched to the frame, clipped to the zoom geometry, with the frame's outline and effects ([10](10-fill-line-effects-3d.md)). | P1 | M4 | V |
| RR-MED-008 | Summary zooms MUST render each item's image at its bounds. | P1 | M4 | V |
| RR-MED-009 | Enhancement: with live previews enabled, zooms MUST render their target's current content instead of the stored image. | P2 | M4 | V |
| RR-MED-010 | Ink traces MUST render by section 6.11 in document order. | P0 | M4 | V |
| RR-MED-011 | Highlighter traces MUST composite with multiply blending from an isolated layer. | P0 | M4 | V |
| RR-MED-012 | Ink effects MUST render with team-authored procedural textures; until they exist each effect MUST render as a solid stroke in a team-authored base color. | P2 | M4 | V |
| RR-MED-013 | Brushes with `antiAliased` false MAY render without antialiasing on raster backends. | P3 | M4 | V |
| RR-MED-014 | A model whose poster is out of date is drawn from its mesh when that is possible (FR-MED-207). Other 3D models MUST render their poster, else their fallback picture, else the 3D placeholder. | P1 | M4 | V |
| RR-MED-015 | Camera feeds MUST render their stored picture, else the camera placeholder. | P1 | M4 | V |
| RR-MED-016 | Media, OLE objects, 3D models, ink and zooms MUST emit `Figure` structure tags with their alternative text ([03](03-display-list.md) §4.8). | P0 | M4 | C |
| RR-MED-017 | Zoom frames and summary items MUST emit `Link` regions to their target pages (slide zoom: target slide; section and summary items: the section's first slide). | P1 | M4 | U |
| RR-MED-018 | Plain-pen and highlighter ink MUST reach SSIM ≥ 0.95 and zoom frames ≥ 0.98 against PowerPoint references. | P1 | M4 | V |

## 8. Errors, limits and security

| Limit | Default | On excess |
|---|---|---|
| `MaxMediaProbeBytes` | 4 MiB | Probing stops with partial results |
| `MaxCaptionBytes` | 10 MiB | Operations reject (`PSA1504`); files preserve |
| `MaxCaptionCues` | 100,000 | As above |
| `MaxInkTraces` | 100,000 per part | Ink preserved, rendered from fallback (`PS1509`) |
| `MaxInkPointsPerTrace` | 1,000,000 | As above |
| `MaxInkPoints` | 10,000,000 per part | As above |
| `MaxGlbJsonBytes` | 64 MiB | Model preserved, info empty (`PS1510`) |
| `MaxGlbObjects` | 100,000 per array | As above |
| `MaxActiveXProperties` | 10,000 | Control preserved, properties read-only |
| `MaxSummaryZoomItems` | 1,000 | Operations reject; files preserve |

| Code | Severity | Meaning |
|---|---|---|
| PS1501 | Warning | Media part missing or relationship broken |
| PS1502 | Warning | Legacy media element and `p14:media` disagree; `p14:media` used |
| PS1503 | Warning | Invalid caption track preserved |
| PS1504 | Warning | Invalid OLE compound file preserved |
| PS1505 | Warning | OLE preview missing; placeholder rendered |
| PS1506 | Warning | ActiveX control part missing or invalid |
| PS1507 | Warning | Legacy diagram could not be converted for rendering |
| PS1508 | Warning | Zoom target missing; stored image rendered |
| PS1509 | Warning | InkML invalid or over limits; fallback rendered |
| PS1510 | Info | 3D model invalid or poster stale; poster or placeholder rendered |
| PS1511 | Info | Media probing incomplete (unknown or truncated container) |
| PS1512 | Info | Linked media or object not resolved |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MED-300 | Readers, probes and operations MUST enforce the limits above with the stated outcomes and honour cancellation. | P0 | M4 | U |
| FR-MED-301 | Every diagnostic code above MUST be registered (T05.01.01) with severity and remediation text. | P0 | M4 | C |
| FR-MED-302 | No code in this chapter MAY execute, activate or load embedded content, start processes or access the network; linked targets resolve only through `IResourceResolver` (constraint C3). | P0 | M4 | A |
| FR-MED-303 | OLE native data, media and models MUST be streamed from the blob store; extraction MUST NOT buffer whole payloads in memory. | P0 | M4 | B |
| FR-MED-304 | Linked paths, OLE labels and source paths MUST be treated as untrusted, possibly personal data in agent representations (FR-AIX-014); removing them is the sanitization of chapter 40. | P0 | M4 | U |
| FR-MED-305 | Creating ActiveX controls through operations MUST require the explicit `allowActiveX: true` parameter. | P0 | M4 | U |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-MED-001 | Loading a deck with 1 GB of embedded media MUST read no media bytes and add ≤ 1 MB of memory for the media model. | P0 | M4 | B |
| NFR-MED-002 | Probing one media asset MUST take ≤ 10 ms on a Tier 1 x64 runner. | P2 | M4 | B |
| NFR-MED-003 | Parsing InkML with 100,000 points MUST take ≤ 50 ms and building its scene ≤ 20 ms. | P1 | M4 | B |
| NFR-MED-004 | WebVTT parsing MUST take ≤ 20 ms per MiB. | P2 | M4 | B |
| NFR-MED-005 | Validating a 20 MB GLB and extracting its info MUST take ≤ 30 ms, reading only the header and JSON chunk. | P2 | M4 | B |
| NFR-MED-006 | Reading OLE object info (`\1CompObj`, package header) MUST take ≤ 2 ms per object without reading the native data. | P2 | M4 | B |
| NFR-MED-007 | Read-only access to media, OLE, ink, zoom and 3D models of an unmodified presentation MUST be safe for concurrent readers (FR-ARC-070). | P0 | M4 | U |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-MED-001 | The round-trip corpus MUST cover embedded, linked, CD and wave media with trims, fades, bookmarks and captions; every OLE form, packages, OOXML embeddings, links and icons; all four ActiveX persistence kinds; legacy diagrams; the three zoom kinds; pens, highlighters, effects and ink actions; 3D models; camera feeds; and slide recordings, with no semantic XML diff (S36.03). | P0 | M4 | R |
| TR-MED-002 | Signature detection and probing MUST be tested on a licensed sample per container of section 6.1, including truncated files. | P1 | M4 | U |
| TR-MED-003 | The WebVTT parser MUST pass team fixtures for every rule of section 6.4, and SubRip conversion MUST be tested on representative files. | P0 | M4 | U |
| TR-MED-004 | OLE tests MUST cover `\1CompObj` and package parsing, the extraction table, replacement, creation, and opening created objects in PowerPoint (manual check recorded in the corpus). | P0 | M4 | U |
| TR-MED-005 | ActiveX tests MUST cover property-bag edits, byte identity of binary persistence and [MS-OFORMS] decoding of common controls. | P1 | M4 | U |
| TR-MED-006 | Zoom tests MUST cover creation, retargeting, stale targets, image refresh and navigation in PowerPoint (manual check). | P1 | M4 | U |
| TR-MED-007 | InkML tests MUST cover value encodings, channels, units, canvas transforms and brushes, and ink renders MUST meet RR-MED-018. | P0 | M4 | V |
| TR-MED-008 | GLB tests MUST cover valid and invalid containers using sample models whose licenses allow redistribution. | P1 | M4 | U |
| TR-MED-009 | Visual tests MUST cover placeholders, posters, OLE previews, zoom images, ink and legacy-diagram conversion against PowerPoint references. | P1 | M4 | V |
| TR-MED-010 | Playback-facade tests MUST use a fake timing service; integration with the timing tree is tested by [20](20-animation-transitions.md). | P0 | M4 | U |
| TR-MED-011 | Every operation of section 12.3 MUST have tests for valid apply, each error code, dry run and rollback (TR-AIX-002). | P0 | M4 | U |
| TR-MED-012 | `DeckView` snapshot tests MUST cover the fields of section 12.1 (TR-AIX-001). | P0 | M4 | U |
| TR-MED-013 | Every lint rule of section 12.5 MUST have positive and negative fixtures (TR-AIX-004). | P0 | M4 | U |
| TR-MED-014 | Fuzz targets MUST cover InkML, WebVTT, OLE streams, ActiveX parts, GLB containers and media probing (S36.06). | P0 | M4 | F |
| TR-MED-015 | Written media, OLE, control, zoom, ink and 3D markup MUST validate against the ECMA-376 and Office extension schemas (S36.05). | P0 | M4 | C |
| TR-MED-016 | The performance suite MUST measure NFR-MED-001..007. | P1 | M4 | B |

Exit criteria for E15:

1. All P0 requirements of sections 4, 5, 7, 8 and 12 implemented with tests passing on Tier 1 RIDs.
2. The media and objects round-trip corpus has no semantic diffs, and objects created by PowerSharp open and work in PowerPoint (media play, OLE objects activate, zooms navigate).
3. Loading never reads media, OLE or model payloads (NFR-MED-001).
4. Every operation of section 12.3 has a published schema and tests; every lint rule has fixtures.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| Audio, IAudio | `MediaAsset` with `Kind = Audio` | FR-MED-001..008 | P0 | Data streamed from the blob store |
| AudioCollection, IAudioCollection | `Presentation.Media` (`MediaAssetCollection`) | FR-MED-001, FR-MED-007 | P0 | One collection for audio and video |
| AudioFrame, IAudioFrame | `AudioFrame` with `MediaFrame` members (source, CD range, trim, fade, bookmarks, playback, captions) | FR-MED-020..032, FR-MED-040..045 | P0 | Playback through the chapter 20 timing service |
| AudioPlayModePreset | `MediaStart` and `MediaPlayback.PlayAcrossSlides` | FR-MED-042 | P0 | "Mixed" is `Custom` |
| AudioVolumeMode | `MediaVolume` presets (mute, low, medium, loud) | FR-MED-043 | P0 | |
| Captions, ICaptions | `CaptionTrack` | FR-MED-060..067 | P0 | WebVTT with plain-text extraction |
| CaptionsCollection, ICaptionsCollection | `CaptionTrackCollection` | FR-MED-060..065 | P0 | SRT import and generation are Enhancements |
| Control, IControl | `ActiveXControl` | FR-MED-130..136 | P1 | |
| ControlCollection, IControlCollection | `Slide.Controls` | FR-MED-130, FR-MED-134, FR-MED-135 | P1 | |
| ControlPropertiesCollection, IControlPropertiesCollection | `ActiveXControl.Properties` and `SetProperty` | FR-MED-131, FR-MED-132 | P1 | Binary persistence is read-only |
| ControlType | `ActiveXClassIds` and `Controls.AddWindowsMediaPlayer` | FR-MED-134 | P1 | |
| PersistenceType | `ActiveXPersistence` | FR-MED-130, SR-MED-041 | P1 | |
| DOM.Ole.OleEmbeddedDataInfo, IOleEmbeddedDataInfo | `OleEmbeddedData` (read) and `OleEmbeddingRequest` (write) | FR-MED-110..117 | P0 | |
| IOleObjectFrame, OleObjectFrame | `OleObjectFrame` | FR-MED-090..099 | P0 | |
| ILegacyDiagram, LegacyDiagram | `LegacyDiagramFrame` with `ConvertToGroup` and `ConvertToSmartArt` | FR-MED-150..154 | P1 | |
| ISectionZoomFrame, SectionZoomFrame | `SectionZoomFrame` | FR-MED-161 | P1 | |
| ISummaryZoomFrame, SummaryZoomFrame | `SummaryZoomFrame` | FR-MED-162, FR-MED-168 | P1 | |
| ISummaryZoomSection, SummaryZoomSection | `SummaryZoomItem` | FR-MED-162 | P1 | |
| ISummaryZoomSectionCollection, SummaryZoomSectionCollection | `SummaryZoomFrame.Items`, `AddItem`, `RemoveItem`, `Find` | FR-MED-162, FR-MED-168 | P1 | |
| IVideo, Video | `MediaAsset` with `Kind = Video` | FR-MED-001..008 | P0 | |
| IVideoCollection, VideoCollection | `Presentation.Media` | FR-MED-001 | P0 | |
| IVideoFrame, VideoFrame | `VideoFrame` with `MediaFrame` members | FR-MED-020..032 | P0 | |
| IZoomFrame, ZoomFrame | `SlideZoomFrame` | FR-MED-160 | P1 | |
| IZoomObject, ZoomObject | `ZoomFrame` (abstract base) | FR-MED-160..169 | P1 | |
| Ink.IInk, Ink.Ink | `InkShape` | FR-MED-180..189 | P1 | |
| Ink.IInkActions, Ink.InkActions | `InkActionsShape` | FR-MED-180 | P2 | Preserved and rendered from its fallback |
| Ink.IInkBrush, Ink.InkBrush | `InkBrush` | FR-MED-184, FR-MED-185 | P1 | |
| Ink.IInkTrace, Ink.InkTrace | `InkTrace` and `InkPoint` | FR-MED-181..183 | P1 | Pressure and time per point |
| Ink.InkEffectType | `InkEffect` | FR-MED-185, RR-MED-012 | P2 | |
| VideoPlayModePreset | `MediaStart` | FR-MED-042 | P0 | |
| ZoomImageType | `ZoomImageKind` | FR-MED-160 | P1 | |
| ZoomLayout | `SummaryZoomLayout` | FR-MED-162 | P1 | |

## 12. AI surface

### 12.1 `DeckView` fields

| Detail level | Fields contributed by this chapter |
|---|---|
| `Outline` | None |
| `Content` | Media: `media` {kind, source (`embedded` with content type and size, `linked` with target, `cd`), duration (when probed), captions [{label, language}], bookmark names}; OLE: `ole` {progId, kind (only what a `.ppt` file states, FR-PPT-238; missing after the data was replaced), displayAsIcon, fileName, linked target}; ActiveX: `control` {name, classId}; zoom: `zoom` {kind, target refs, items}; ink: `ink` {traces, colors, highlighter}; 3D: `model3d` {generator, meshes, size}; legacy diagram: `diagram` {kind}; camera feed: `cameraFeed`. Caption text appears in `text` fields when `IncludeNotes`-style options request media text |
| `Layout` | Frame fields of [09](09-shapes-geometry.md) |
| `Style` | Poster, preview and zoom images as `image:` refs |
| `Full` | Playback settings, trim, fade, bookmark times, narration and recording origin, OLE class and package details, ActiveX properties, zoom options, ink brush details, 3D view parameters |

### 12.2 Element addressing

Frames are shapes (`shape:` steps). This chapter proposes these steps for [38](38-ai-agent-interface.md) §4.1: `control:` id (ActiveX controls, by their position on the slide, from 1; the model keeps no shape ID of the fallback picture), `caption:` index, `bookmark:` index, `trace:` index and `zoomItem:` index. Until the grammar includes them, operations take these items as positional parameters.

### 12.3 Operations

`MediaSourceSpec` is {`blob`: `image:`-style blob ref} \| {`dataUri`} \| {`path`: caller-resolved path} \| {`link`: URI}. `ImageSource` is as in `addPicture` ([38](38-ai-agent-interface.md) §6.1). Times are milliseconds. `poster` and `image` of the media operations take a `MediaSourceSpec` without `link`. A path is read by `ApplyOptions.Resources`; without it `PSA1502`. `end` of `trim` and `setMediaTrim` is the time left out at the end, as `MediaTrim.End`.

| Operation | Parameters | Validation and errors |
|---|---|---|
| `addMedia` | `parent`; `kind`: `audio` \| `video`; `source`: `MediaSourceSpec`; `bounds`; `poster`: `ImageSource`; `playback`; `trim` {start, end}; `fade` {in, out}; `name`; `altText`; `allowLocalLink` | `PSA1501`; `PSA1502`; `PSA1506` |
| `setMediaPlayback` | `target`; `start`: `inClickSequence` \| `automatically` \| `whenClicked`; `volume`: 0–1 or `mute` \| `low` \| `medium` \| `loud`; `loop`; `rewind`; `hideWhenNotPlaying`; `playAcrossSlides` (≥ 1 or `"all"`); `fullScreen` (video) | `PSA1514`; `PSA3806` |
| `setMediaTrim` | `target`; `start`; `end`; `fadeIn`; `fadeOut` | `PSA1503`; `PSA1514` |
| `setMediaBookmarks` | `target`; `bookmarks` [{name, time}] (replaces the list) | `PSA1503`; `PSA1514` |
| `setPosterFrame` | `target`; `image`: `ImageSource` | `PSA1514`; picture errors of [14](14-pictures-imaging.md) |
| `replaceMedia` | `target`; `source`: `MediaSourceSpec`; `allowLocalLink` | `PSA1501`; `PSA1502`; `PSA1506` |
| `addCaptions` | `target` (video); `source`; `format`: `vtt` \| `srt`; `label`; `language` (BCP 47) | `PSA1504`; `PSA1514` |
| `removeCaptions` | `target`; `caption` (index or label) | `PSA3803` |
| `generateCaptions` | `target`; `language`; `label` | `PSA1512` without a registered generator (`Presentation.CaptionGenerator`); generator errors from [39](39-ai-services-mcp.md). A dry run MUST NOT call the generator (its service may cost money, take long or send audio out): it checks everything else and reports the warning `PSA1517` |
| `addOleObject` | `parent`; `bounds`; `source`: {`file`, `fileName`} \| {`document`, `contentType`} \| {`link`, `progId`}; `displayAsIcon`; `label`; `icon`; `preview` | `PSA1505`; `PSA1502`; `PSA1506` |
| `replaceOleData` | `target`; `source`; `preview`: `keep` \| `icon` \| `image`; `image` | `PSA1505`; warning `PSA1516` |
| `setOleDisplay` | `target`; `displayAsIcon`; `label`; `icon` | Warning `PSA1516` when a content preview cannot be produced |
| `addZoom` | `parent`; `kind`: `slide` \| `section` \| `summary`; `target` (slide ref, section ref, or section refs for summary); `bounds`; `imageKind`: `preview` \| `cover`; `image`; `returnToParent`; `showBackground`; `transitionDuration`; `layout`: `grid` \| `fixed` (summary) | `PSA1507`; `PSA1508` |
| `setZoomOptions` | `target` (zoom, or zoom plus `item` index); `imageKind`; `image`; `returnToParent`; `showBackground`; `transitionDuration`; `refreshImage` | `PSA1514`; `PSA1516` when refresh needs rendering services |
| `setZoomTarget` | `target`; `slide` or `section` | `PSA1507`; `PSA1514` |
| `setSummaryZoomSections` | `target`; `sections` (refs, in order) | `PSA1507`; `PSA1508` |
| `addInk` | `parent`; `traces` [{`points` [[x, y, pressure?]], `brush`}]; `units` (Length unit for points); `bounds` | `PSA1509` |
| `setInkBrush` | `target` (ink); `trace` (index, or all); `brush` {color, width, height, tip, transparency, highlighter, effect} | `PSA1509`; `PSA1514` |
| `addActiveXControl` | `parent` (slide); `kind`: `windowsMediaPlayer`; `bounds`; `properties`; `allowActiveX`: must be true | `PSA1510`; `PSA1511` |
| `setActiveXProperties` | `target` (control); `properties` {name: value or null} | `PSA1511` |
| `convertLegacyDiagram` | `target`; `to`: `group` \| `smartArt` | `PSA1515`; `PSA1514` |
| `addModel3D` | `parent`; `source` (GLB); `bounds`; `poster`; `view` | `PSA1513`; `PSA1502` |
| `setModel3DView` | `target`; `view` {cameraPosition, lookAt, up, fieldOfView, rotation {x, y, z}, scale} | `PSA1514`; warning that the poster is stale without a 3D renderer |

### 12.4 Operation error codes

| Code | Meaning | Hint pattern |
|---|---|---|
| PSA1501 | Unsupported or unrecognized media data | Lists recognized containers; suggests giving a content type |
| PSA1502 | Media or file source not found or not allowed | Names the source |
| PSA1503 | Time out of range (trim, fade or bookmark) | Gives the media duration when known |
| PSA1504 | Invalid caption data | Gives the line number and expected syntax |
| PSA1505 | Invalid OLE source | Names the problem (empty data, unsupported document type) |
| PSA1506 | Linked target not allowed (absolute local or UNC path) | Suggests embedding, or the option that allows local links |
| PSA1507 | Zoom target not found | Lists nearby slides or sections |
| PSA1508 | Summary zoom needs at least one section | |
| PSA1509 | Invalid ink data | Points at the trace and point |
| PSA1510 | ActiveX creation requires `allowActiveX: true` | |
| PSA1511 | ActiveX control not editable or property unknown | Names the persistence kind |
| PSA1512 | No caption generator configured | Names the `PowerSharp.Ai` registration |
| PSA1513 | Invalid glTF binary model | Names the failed check |
| PSA1514 | Target kind does not support the operation | Names the kind |
| PSA1515 | Legacy diagram kind cannot be converted to SmartArt | Suggests `to: "group"` |
| PSA1516 | A preview image cannot be generated; supply one (warning) | |
| PSA1517 | Captions are not generated in a dry run (warning) | Apply without `dryRun` |

### 12.5 Lint rules

| Rule | Severity | Package | Checks | Suggested fix |
|---|---|---|---|---|
| PSL1501 | warning | core | Video without captions (WCAG 2.2 §1.2.2) | `addCaptions`, or `generateCaptions` when available |
| PSL1502 | warning | core | Linked media or OLE object with an absolute local or UNC path (breaks when shared, may reveal user names) | `replaceMedia` with embedded data; chapter 40 sanitization |
| PSL1503 | info | core | Media format with limited PowerPoint support across platforms (WMV, WMA, AVI, MIDI, QuickTime) | No mechanical fix |
| PSL1504 | info | core | Video without a poster image | `setPosterFrame` |
| PSL1505 | info | core | Embedded media larger than the threshold (default 100 MB) | No mechanical fix |
| PSL1506 | warning | core | ActiveX control present (unsupported in PowerPoint for the web and macOS) | `deleteElement` |
| PSL1507 | warning | core | OLE object shown as content without a preview image | `replaceOleData` with a preview, or `setOleDisplay` as icon |
| PSL1508 | warning | core | Zoom whose target is missing or hidden | `setZoomTarget` |
| PSL1509 | info | core | 3D model without a poster or with a stale poster | No mechanical fix without a 3D renderer |
| PSL1510 | info | core | Media trimmed below 1 second, or bookmarks outside the trimmed range | `setMediaTrim`, `setMediaBookmarks` |

The generic rule PSL3810 (non-decorative graphics without alternative text) applies to media, OLE objects, ink, zooms and 3D models.

### 12.6 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MED-400 | Every operation of section 12.3 MUST have a JSON schema, a validator and an applier in the shared engine (FR-AIX-030), used by the typed APIs too (FR-ARC-090). | P0 | M4 | U |
| FR-MED-401 | Operation errors MUST use the codes of section 12.4 with expected, found and hint fields. | P0 | M4 | U |
| FR-MED-410 | `addMedia`, `replaceMedia` and `setPosterFrame` MUST create and update media frames as specified. | P0 | M4 | U |
| FR-MED-411 | `setMediaPlayback` MUST map its parameters onto `MediaPlayback` through the timing service. | P0 | M4 | U |
| FR-MED-412 | `setMediaTrim` and `setMediaBookmarks` MUST validate times against known durations. | P0 | M4 | U |
| FR-MED-413 | `addCaptions` and `removeCaptions` MUST manage caption tracks; `generateCaptions` MUST use the registered generator (Enhancement). | P1 | M4 | U |
| FR-MED-414 | `addOleObject`, `replaceOleData` and `setOleDisplay` MUST create and update OLE objects as specified. | P0 | M4 | U |
| FR-MED-415 | `addZoom`, `setZoomOptions`, `setZoomTarget` and `setSummaryZoomSections` MUST create and update zoom objects as specified. | P1 | M4 | U |
| FR-MED-416 | `addInk` and `setInkBrush` MUST create and restyle ink. | P1 | M4 | U |
| FR-MED-417 | `addActiveXControl` and `setActiveXProperties` MUST create and edit property-bag controls behind the `allowActiveX` gate. | P2 | M4 | U |
| FR-MED-418 | `convertLegacyDiagram` MUST run the conversions of section 6.9. | P2 | M4 | U |
| FR-MED-419 | `addModel3D` and `setModel3DView` MUST create and update 3D models with GLB validation. | P2 | M4 | U |
| FR-MED-420 | `deleteElement` ([09](09-shapes-geometry.md)) MUST also delete ActiveX controls and summary zoom items, removing their parts. | P0 | M4 | U |
| FR-MED-440 | `Describe` MUST add the `Content` fields of section 12.1. | P0 | M4 | U |
| FR-MED-441 | `Describe` MUST add the `Style` and `Full` fields of section 12.1. | P1 | M4 | U |
| FR-MED-442 | Linked targets, OLE labels and caption text MUST appear only in data fields with the escaping of [38](38-ai-agent-interface.md) §5.4. | P0 | M4 | U |
| FR-MED-450 | The lint rules of section 12.5 MUST run in the core package with configurable thresholds and the listed suggested operations. | P1 | M4 | U |

## 13. Open questions

1. Exact [MS-PPTX] markup of caption tracks (SR-MED-013). Proposed: implement from the latest [MS-PPTX] revision and confirm with files saved by Microsoft 365. Decides: E15.
2. Markup identifying narration, slide-recording and screen-recording media and camera feeds (FR-MED-030, SR-MED-090). Proposed: confirm with Microsoft 365 files; preserve everything meanwhile. Decides: E15.
3. Volume preset levels (section 6.5). Proposed: 25%, 50% and 100%. Decides: E15 by test.
4. Timing representation of rewind and loop (section 6.3). Proposed: decided by E20 with PowerPoint files. Decides: E20.
5. Attribute names of the zoom extensions (SR-MED-060..062) and of the 3D-model extension (SR-MED-080). Resolved (T15.11.03, T15.13.03): taken from [MS-PPTX] and [MS-ODRAWXML] sections 2.31 and 5.29. The 3D-model names were checked against a file made in PowerPoint 16.0 build 20625, and zooms written by PowerSharp open there and are saved with the same markup. A turn that PowerPoint reports as RotationX, RotationY and RotationZ is `am3d:rot@ax`, `@ay` and `@az`. Still open: `offsetFactorX/Y` and `scaleFactorX/Y` of a summary zoom are kept but not recomputed, because [MS-PPTX] does not define the layout that they are relative to.
6. Ink: relationship type for new ink parts, mapping of ink coordinates onto the frame (section 6.11), pressure-to-width rule, and the brush properties carrying Office ink effects. PowerPoint 2019 (16.0 build 20625) writes relationship type `customXml` and drops the shape with `inkAnnotation`; the frame and pressure rules of section 6.11 are measured with it. It draws elliptical tips round with the larger of width and height, draws no single-point stroke without pressure and with an elliptical tip, and refused each file tried with X and Y in `mm` or `himetric`. Canvas transforms, channels of different units in one part and whole-number channels without a resolution were not measured. Proposed: confirm with Microsoft 365 files. Decides: E15.
7. Recognition of legacy diagrams in PPTX and the legacy diagram text part (FR-MED-150). Proposed: confirm with files converted by PowerPoint from PowerPoint 2003 decks. Decides: E15 with E22. Implemented meanwhile (T15.10.01): a VML group whose `editas` is orgchart, cycle, radial, stacked (pyramid), venn or bullseye (target), as ECMA-376 Part 4 `ST_EditAs` names them, and a group with `o:diagram` children of an unknown kind; `editas="canvas"` is no diagram. No PowerPoint-made deck confirms it: PowerPoint 16.0 build 20625 cannot create a legacy diagram (`Shapes.AddDiagram` is not implemented).
8. Whether new OLE objects and controls should also get the VML form for PowerPoint 2007 compatibility (SR-MED-026). Proposed: no. Decides: owner. Tracked as D-036.
9. Whether hide-when-not-playing media appear in PDF and image exports (RR-MED-003). Proposed: shown. Decides: E24 with E27.
10. Adding the proposed ref steps (section 12.2) to [38](38-ai-agent-interface.md). Proposed: yes. Decides: lead. Resolved (lead, 2026-11-07): added to [38](38-ai-agent-interface.md) §4.1 (FR-AIX-210).
11. Which ActiveX reference document applies to the control parts ([MS-OFFMACRO] or its successor) for the standards index. Proposed: the latest revision PowerPoint documents. Decides: E00 standards index owner.
12. Ink model, found by T15.12.01. The spec gives only signatures, so Brushes is read as the context brushes plus trace brushes, unique by value and kept when unused; InkActionsShape.Content is the ink-actions part as read; pressure is checked only as finite and not negative, since its channel is device-defined; and no default brush is defined. The ink limits are left to the reader, which reports PS1509.
13. InkML definitions, found by T15.12.02. The chapter does not say which trace format a context uses when only its inkSource has one, as Microsoft 365 writes; the ink source's is used, then X,Y. §8 limits only traces, so nodes (1,000,000), channels per format (256) and mapping values (1,000,000) got team limits outside ResourceLimits. Dangling references have no code; they fall back to the default and are counted. Unknown attributes are not kept. A group's brushRef applies to its traces unless they override it.
14. Ink brushes, found by T15.12.05; question 6 stays open. The inkEffects name and its lower-case tokens come from [MS-ODRAWXML] and are not confirmed against a file from Microsoft 365. Its pencil effect has no InkEffect member and reads as Unknown with its token. InkML defaults the height to the width but [MS-ODRAWXML] to 0.001 cm; the latter is used. The W3C text gives a pica as 1/22 pt, taken as a misprint for 12 pt. InkBrush cannot hold the effect texture, raster operations other than maskPen or the drop tip; they stay in the definition for the writer (T15.12.06).
15. Trace data, found by T15.12.03. §8 does not say whether one malformed trace fails the whole ink; the points before the fault are kept, the other traces are decoded and PS1509 is reported once, while ink over a limit falls back. A team limit of 64,000,000 values bounds points that leave out many intermittent channels. The W3C text does not define * before a channel has a value (the channel's default, or 0, is used) or what ? does to the state (nothing).
16. Ink content parts, found by T15.12.07. The chapter does not define the form of ink actions; any InkML part without traces is taken as ink actions. New ink is written as p:contentPart with p14 children, unconfirmed against Microsoft 365. p14 is an understood namespace, and the mapping is registered with the page mappers. New ink is written in `mc:AlternateContent` with Requires="p14" and an empty `mc:Fallback`, since no renderer can draw a fallback picture yet (SR-MED-074); PowerPoint 16.0 build 20625 opens that ink, draws it and keeps the empty fallback when it saves. An edited block keeps its old picture and reports PS0905. Ink timestamps and the time channel's respectTo are not modelled. Found by T15.12.04 and T15.12.06: the chapter gives no default units (mm is used), no pressure range and no signature for AddInk. Ink that was stretched can move by up to the smallest pen width when an edit brings its frame into the range in which PowerPoint does not stretch; a frame cannot express that case. Edited ink in alternate content keeps its old fallback picture in the new frame without a PS0905.
17. GLB models, found by T15.13.01: the JSON chunk is held to `MaxGlbJsonBytes` (64 MiB, T15.20.01); an unknown second chunk is ignored, as glTF 2.0 requires, while section 6.12 reads as if only BIN may be second; failures have no diagnostic code yet.
18. Models, found by T15.01.01 to T15.11.01. RemoveUnused keeps every media part of a loaded file, since kept timing, transitions or pictures can refer to it. Adding media needs a content type or a known extension until T15.01.02. The factories are AddSlideZoom, AddSectionZoom and AddSummaryZoom; the defaults of a zoom (preview image, no return, background shown, one second) are not confirmed against PowerPoint. SummaryZoomItem.Bounds is a Rect2D. OleObjectFrame.ImageSize is added for FR-MED-090.
19. OLE objects, controls and 3D models, found by T15.07.03 to T15.13.03. New OLE objects without a preview get a `p:pic` with an empty blip; PowerPoint 16.0 build 20625 opens embedded and linked ones and shows nothing for them. The decoded properties of Forms 2.0 controls have the names of [MS-OFORMS] section 2.5 and the text form of a property bag; the fields of `VariousPropertyBits` are listed one by one, defaults are listed where the stream leaves a property out, and all are read-only. Data that is damaged or over a team limit of 64 MiB decodes to no properties. The part table of [21](21-pptx-reader-writer.md) has no row for 3D models, so the model part is kept as any other part and enters the blob store on first use. A changed view keeps the fallback picture and reports PS0905 and PS1510 (T15.13.04); the stale mark is not saved. A model added by PowerSharp gets the view and lights that PowerPoint 16.0 build 20625 gives a new model (camera on the z axis at r / sin 22.5 degrees of the fitted model, 45 degree field of view, one ambient and three point lights) and a gray placeholder poster. PowerPoint does not open a model whose camera has no `am3d:lookAt`, and writes the model part as `model/gltf.binary`, PowerSharp as `model/gltf-binary`; both open (T15.13.05).
20. Media captions, camera feeds and recordings, found by T15.04.03 to T15.17.05. (a) [MS-PPTX] section 2.22 marks a camera feed only as a placeholder of type `p232:cameo` and gives no extension URI; a camera feed outside a placeholder is not recognized, and nothing is confirmed against Microsoft 365. (b) No published markup marks a screen recording, so `Origin` never reports `ScreenRecording`. (c) Slide recordings, presenter video and recorded ink are listed only when `p15:isNarration` marks them; no file recorded in PowerPoint is in the corpus. (d) The public text search of chapter 12 does not exist yet; caption text is available to search through the internal caption text source and in the DeckView `media` field. (e) Xing and VBRI headers, MPEG-2 and 2.5 bit rates and Layer I tables need a permitted source.

