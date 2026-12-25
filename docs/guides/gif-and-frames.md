# GIF and video frames

A show can be written as an animated GIF, or as numbered pictures with their times for a video encoder. PowerSharp writes no video file itself and starts no encoder.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Export.Web;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Export;
static Presentation presentation = null!;
static Stream output = null!;
static string folder = null!;
-->

## GIF

```csharp
_ = presentation.SaveAsGif(output, new GifExportOptions
{
    FrameSize = new(640, 360),
    DefaultSlideDuration = TimeSpan.FromSeconds(2),
    AnimateShapes = true,
});
```

- `FrameSize`: by default the slide at 96 DPI, at most 1,280 pixels on the longest side.
- `TransitionFramesPerSecond` (25), `DefaultSlideDuration` and `ClickStepDuration` (1 s), `LoopCount` (0 means forever).
- `Palette` (per frame by default), `Dither`, `OptimizeFrames`, `IncludeHiddenSlides`, `Pages`.

A GIF has 256 colors per frame, so gradients and photos band, and it has no sound.

## Frames

```csharp
_ = presentation.SaveAsFrames(new DirectoryExportOutput(folder), new FrameGenerationOptions { FramesPerSecond = 30 });
```

The files are `frames/frame-<index>.png` and `frames.json`, which has the time and duration of each frame. A frame that looks like the one before is not written again, so read the times from the manifest. Video and audio of slides are not mixed in. `frames.json` is written last: a folder without it is not complete.

Samples: [Gif](../../samples/WebExport/Gif/Program.cs) and [ExportFrames](../../samples/Animation/ExportFrames/Program.cs).
