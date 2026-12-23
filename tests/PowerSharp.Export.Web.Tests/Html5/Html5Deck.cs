// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Export.Web.Tests.Html5;

/// <summary>Decks with animations, and what the tests read from a page with a player.</summary>
internal static partial class Html5Deck
{
    public static readonly EffectPresetKey s_appear = EffectPresets.Resolve(EffectType.Appear, effectClass: EffectClass.Entrance);
    public static readonly EffectPresetKey s_fadeIn = EffectPresets.Resolve(EffectType.Fade, effectClass: EffectClass.Entrance);
    public static readonly EffectPresetKey s_fadeOut = EffectPresets.Resolve(EffectType.Fade, effectClass: EffectClass.Exit);
    public static readonly EffectPresetKey s_flyIn = EffectPresets.Resolve(EffectType.Fly, EffectSubtype.Bottom, EffectClass.Entrance);
    public static readonly EffectPresetKey s_spin = EffectPresets.Resolve(EffectType.Spin, effectClass: EffectClass.Emphasis);

    /// <summary>Creates a deck whose slides have rectangles of 100 x 60 points at x = 100, 300, 500 and y = 100.</summary>
    public static Presentation Create(params int[] shapes)
    {
        Presentation deck = HtmlDeck.Create([.. shapes.Select(static _ => Array.Empty<string>())]);
        for (int i = 0; i < shapes.Length; i++)
        {
            for (int k = 0; k < shapes[i]; k++)
            {
                AutoShape shape = deck.Slides[i].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, HtmlDeck.Box(100 + (200 * k), 100, 100, 60));
                shape.Name = "Box " + (k + 1);
                shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb((byte)(40 * k), 90, 200));
            }
        }

        return deck;
    }

    public static AnimationEffect Add(Presentation deck, int slide, int shape, EffectPresetKey preset, EffectTrigger trigger = EffectTrigger.OnClick, double ms = 500, double delay = 0)
    {
        return deck.Slides[slide].GetOrCreateTiming().MainSequence.AddEffect(
            deck.Slides[slide].Shapes.Shapes[shape], preset, trigger, new EffectOptions { Duration = TimeSpan.FromMilliseconds(ms), Delay = TimeSpan.FromMilliseconds(delay) });
    }

    public static string Export(Presentation deck, Html5ExportOptions? options = null)
    {
        return Export(deck, options, out _);
    }

    public static string Export(Presentation deck, Html5ExportOptions? options, out WebExportResult result)
    {
        using var page = new MemoryStream();
        result = deck.SaveAsHtml5(page, (options ?? new Html5ExportOptions()) with { Rendering = HtmlDeck.Hermetic() });
        return Encoding.UTF8.GetString(page.ToArray());
    }

    /// <summary>Gets the text of the data of the player as it is in the page.</summary>
    public static string GetData(string page)
    {
        return DataPattern().Match(page).Groups[1].Value;
    }

    public static JsonNode ReadData(string page)
    {
        return JsonNode.Parse(GetData(page))!;
    }

    /// <summary>Gets an effect: that with a number in a step of a slide.</summary>
    public static JsonNode EffectOf(JsonNode data, int slide, int step, int effect = 0)
    {
        return data["slides"]![slide]!["steps"]![step]!["effects"]![effect]!;
    }

    /// <summary>Gets the keyframes of a property as <c>time:value</c>.</summary>
    public static string TrackOf(JsonNode effect, string property)
    {
        JsonNode? track = effect["tracks"]!.AsArray().SingleOrDefault(item => item!["property"]!.GetValue<string>() == property);
        return track is null ? string.Empty : string.Join(" ", track["keyframes"]!.AsArray().Select(static frame => frame!["t"]!.ToJsonString() + ":" + frame["v"]!.GetValue<string>()));
    }

    /// <summary>Gets the pixels of a decoded PNG file or of a drawn page.</summary>
    public static RgbaImage ToRgba(RasterImage image)
    {
        byte[] pixels = new byte[image.Width * image.Height * 4];
        int bytes = image.PixelFormat == PixelFormat.Rgb24 ? 3 : 4;
        Assert.IsTrue(image.PixelFormat is PixelFormat.Rgb24 or PixelFormat.Rgba32 or PixelFormat.Rgba32Premultiplied, image.PixelFormat.ToString());
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width; x++)
            {
                Span<byte> pixel = pixels.AsSpan(((y * image.Width) + x) * 4, 4);
                pixel[3] = 255;
                row.Slice(x * bytes, bytes).CopyTo(pixel);
            }
        }

        return image.PixelFormat == PixelFormat.Rgba32Premultiplied ? RgbaImage.FromPremultiplied(image.Width, image.Height, pixels) : new RgbaImage(image.Width, image.Height, pixels);
    }

    [GeneratedRegex("<script id=\"ps-timeline\" type=\"application/json\">(.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex DataPattern();
}

/// <summary>Ends the browser after the last test.</summary>
[TestClass]
public static class BrowserCleanup
{
    [AssemblyCleanup]
    public static void Close()
    {
        BrowserPage.Shutdown();
    }
}
