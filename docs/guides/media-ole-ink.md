# Media, embedded objects and ink

Video, audio, embedded files (OLE objects) and ink are shapes. PowerSharp stores and returns their bytes; it never plays or runs them.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
static Slide slide = null!;
static byte[] mp4 = null!;
static byte[] workbook = null!;
static Stream captions = null!;
static Rect2D bounds;
-->

## Video with captions

```csharp
VideoFrame video = slide.Shapes.Shapes.AddVideo(mp4, bounds, "video/mp4");
_ = video.Captions.AddWebVtt(captions, "English", "en");
```

## An embedded file

```csharp
OleObjectFrame frame = slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(workbook, "budget.xlsx"), bounds);
```

See the samples [VideoWithCaptionsSample](../../samples/Media/VideoWithCaptionsSample/Program.cs) and [EmbedWorkbookSample](../../samples/Media/EmbedWorkbookSample/Program.cs), which also reads the embedded file back.
