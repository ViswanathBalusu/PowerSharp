// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The frames of an animation as PNG files. The first argument is the folder of the files; without it a temporary folder is used.

using System;
using System.Globalization;
using System.IO;
using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-frames-").FullName;
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
AutoShape box = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromInches(4), Length.FromInches(2), Length.FromInches(3), Length.FromInches(2)));
box.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(47, 111, 178));
AnimationEffect effect = slide.GetOrCreateTiming().MainSequence.AddEffect(box, EffectPresets.Resolve(EffectType.Fly, EffectSubtype.Left), EffectTrigger.AfterPrevious);
effect.Timing.Duration = TimeSpan.FromSeconds(1);

int files = 0;
long same = 0;
foreach (AnimationFrame frame in SlideTimeline.Compile(slide).EnumerateFrames(new FrameEnumerationOptions { FramesPerSecond = 10, IncludeTransition = false }))
{
    if (frame.SameAsPrevious)
    {
        // Nothing has changed, so the last picture is shown for longer.
        same++;
        continue;
    }

    using RenderedImage image = slide.RenderToImage(render: new RenderOptions { AnimationState = frame.State });
    image.Save(Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"frame-{frame.Index:D4}.png")));
    files++;
}

Console.WriteLine(files > 5 ? "the box moves" : "the box does not move");
Console.WriteLine(files == Directory.GetFiles(folder, "*.png").Length ? "every frame is a file" : "files are missing");
