# Media and objects

Video and audio, embedded OLE objects, ActiveX controls, zooms, ink and 3D models (spec 15). `tests/PowerSharp.Tests/Docs/MediaGuideSnippetTests.cs` compiles and runs the code of this page.

PowerSharp never runs, activates or opens what a deck embeds or links: no macro, no OLE object, no control, no player. It reads the markup and the parts, and a link is followed only through a resource resolver that you give it.

## Video, audio and captions

A video is added from bytes, a stream or a `MediaSource`. The content type is detected; give it when the data does not say. A poster picture is what is drawn on the slide.

```csharp
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(3.5));
VideoFrame video = slide.Shapes.Shapes.AddVideo(mp4, bounds, "video/mp4");
_ = video.Captions.AddWebVtt(new MemoryStream(captions), "English", "en");
```

## Playback

The playback settings are one record; change it with `with`. Trim and bookmarks are times in the media. These are settings of the slide show: PowerSharp does not play media.

```csharp
video.Playback = video.Playback with { Loop = true, FullScreen = false };
video.Trim = new MediaTrim(TimeSpan.FromSeconds(1), TimeSpan.Zero);
_ = video.AddBookmark("intro", TimeSpan.FromSeconds(2));
AudioFrame sound = slide.Shapes.Shapes.AddAudio(wav, bounds, "audio/wav");
```

## Embed and extract an OLE object

`AddOleObject` embeds a file with a name; the name chooses the program ID. The data is read back as a stream, without loading it whole. Treat extracted files as untrusted: do not open them without checking them. Set `presentation.OleIconRenderer = OleIconRenderer.Instance` of `PowerSharp.Rendering` first, and the icon shows the name below the page.

```csharp
OleObjectFrame sheet = slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(workbook, "budget.xlsx"), bounds);
using Stream data = ((EmbeddedOle)sheet.Source).Data.OpenNativeData();
using var copy = new MemoryStream();
data.CopyTo(copy);
```

## ActiveX controls

A control is kept as its markup and parts; its property bag can be edited. Nothing is instantiated.

```csharp
ActiveXControl player = slide.Controls.AddWindowsMediaPlayer(bounds, new Uri("media/film.mp4", UriKind.Relative));
player.Name = "Player";
```

## Zooms

A zoom navigates to a slide or a section in the slide show. A summary zoom holds one item per section, at most 1,000.

```csharp
Slide target = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
_ = slide.Shapes.Shapes.AddSlideZoom(target, bounds);
Section section = presentation.Sections.Add("Details", target);
_ = slide.Shapes.Shapes.AddSectionZoom(section, bounds);
_ = slide.Shapes.Shapes.AddSummaryZoom([section], bounds);
```

## Ink

Ink is a list of traces; each has a brush and points. It is written as InkML.

```csharp
var pen = new InkBrush(null, ColorSpec.FromHex("C00000"), new Length(18_000), new Length(18_000), InkTip.Ellipse, new Ratio(0), false, false, false, true, InkEffect.None, null);
var stroke = new InkTrace(null, pen, [new InkPoint(Length.FromInches(1), Length.FromInches(1), null, null), new InkPoint(Length.FromInches(3), Length.FromInches(2), null, null)], null, null);
_ = slide.Shapes.Shapes.AddInk([stroke]);
```

## 3D models

A 3D model is a binary glTF 2.0 file. PowerSharp reads its description and draws the poster picture; give one, or a placeholder is drawn.

```csharp
Model3DFrame model = slide.Shapes.Shapes.AddModel3D(new MemoryStream(glb), bounds);
int meshes = model.Info.Meshes;
```
