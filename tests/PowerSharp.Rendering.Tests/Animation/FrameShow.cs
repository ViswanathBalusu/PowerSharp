// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>Shows for the tests of the frame generator, at 10 frames per second in small pictures without fonts.</summary>
internal static class FrameShow
{
    public static FrameGenerationOptions Options { get; } = new()
    {
        FramesPerSecond = 10,
        FrameSize = new PixelSize(96, 54),
        Rendering = new RenderOptions { Fonts = new FontOptions { Sources = new FontSources { IncludeSystemFonts = false } } },
    };

    public static FrameGenerationOptions Lists { get; } = Options with { Content = FrameContent.DisplayLists };

    /// <summary>
    /// Three slides. The first one shows a red box. The second one fades in for half a second, and a click fades a green box in for a second. The third one shows a blue box and advances after 3 s.
    /// </summary>
    public static TestSceneEnvironment Create()
    {
        var scene = new TestSceneEnvironment(slides: 3);
        SlideCollection slides = scene.Presentation.Slides;
        _ = AnimatedSceneProbe.AddFilled(slides[0].Shapes.Shapes, 0, 0, 480, 540);
        AutoShape green = AnimatedSceneProbe.AddFilled(slides[1].Shapes.Shapes, 480, 0, 480, 540, 0, 255);
        Animate(slides[1], green, EffectType.Fade);
        Come(slides[1], TransitionKind.Fade, 500);
        _ = AnimatedSceneProbe.AddFilled(slides[2].Shapes.Shapes, 0, 270, 960, 270, 0, 0, 255);
        slides[2].GetOrCreateTransition().AdvanceAfter = TimeSpan.FromSeconds(3);
        return scene;
    }

    /// <summary>Animates a shape for a second after a click.</summary>
    public static void Animate(Slide slide, Shape shape, EffectType type, EffectClass effectClass = EffectClass.Entrance)
    {
        _ = slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type, effectClass: effectClass), EffectTrigger.OnClick, new EffectOptions { Duration = TimeSpan.FromSeconds(1) });
    }

    public static void Come(Slide slide, TransitionKind kind, int milliseconds, TransitionOptions? options = null)
    {
        SlideTransition transition = slide.GetOrCreateTransition();
        transition.Set(kind, options);
        transition.Duration = TimeSpan.FromMilliseconds(milliseconds);
    }

    /// <summary>Copies the pixels of a picture.</summary>
    public static byte[] Pixels(this RasterImage image)
    {
        var pixels = new List<byte>();
        for (int y = 0; y < image.Height; y++)
        {
            pixels.AddRange(image.GetRowSpan(y));
        }

        return [.. pixels];
    }
}
