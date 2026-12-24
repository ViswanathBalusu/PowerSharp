// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Animation;
using PowerSharp.Export.Web;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;
using PowerSharp.Smoke.Scenarios;
using PowerSharp.Transitions;

namespace PowerSharp.Aot.Smoke;

/// <summary>The web exports of the published app (T30.28.03, NFR-WEB-007): HTML with a template of the app, HTML5 with an animation, Markdown, GIF and XAML.</summary>
internal static class WebSmoke
{
    public static bool Run(ISmokeHost host)
    {
        const string Text = "Web from a NativeAOT app";
        using var presentation = Presentation.Create();
        for (int i = 0; i < 2; i++)
        {
            Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
            var box = new Rect2D(Length.FromPoints(40), Length.FromPoints(40), Length.FromPoints(300), Length.FromPoints(60));
            AutoShape shape = slide.Shapes.Shapes.AddTextBox(box, Text);
            slide.GetOrCreateTransition().Set(TransitionKind.Push);
            _ = slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(EffectType.Fade, effectClass: EffectClass.Entrance), EffectTrigger.OnClick);
        }

        using var html = new MemoryStream();
        _ = presentation.SaveAsHtml(html, new HtmlExportOptions { Templates = HtmlTemplateSet.Default.With(HtmlTemplateSet.Header, "<header>{{slideCount}} slides</header>") });
        using var html5 = new MemoryStream();
        _ = presentation.SaveAsHtml5(html5);
        string markdown = presentation.ToMarkdown();
        using var gif = new MemoryStream();
        GifExportResult animation = presentation.SaveAsGif(gif, new GifExportOptions { FrameSize = new PixelSize(160, 90), TransitionFramesPerSecond = 5, AnimateShapes = true });
        var xaml = new MemoryExportOutput();
        int files = presentation.SaveAsXaml(xaml).Files.Count;
        host.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"html {html.Length} bytes, html5 {html5.Length} bytes, markdown {markdown.Length} characters, gif {gif.Length} bytes in {animation.FrameCount} frames, xaml {files} files"));
        return Contains(html, "2 slides") && Contains(html5, "ps-timeline") && markdown.Contains(Text, StringComparison.Ordinal) && animation.FrameCount > 4 && files >= 2;
    }

    private static bool Contains(MemoryStream page, string text)
    {
        return System.Text.Encoding.UTF8.GetString(page.ToArray()).Contains(text, StringComparison.Ordinal);
    }
}
