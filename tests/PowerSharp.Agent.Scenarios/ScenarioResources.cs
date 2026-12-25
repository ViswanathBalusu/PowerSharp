// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Resources;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Testing.Imaging;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Agent.Scenarios;

/// <summary>The fonts of the scenarios: every character is half as wide as the font size and a line is 1.2 times as high, so that what fits can be worked out by hand.</summary>
internal static class ScenarioFonts
{
    // The families that the built-in themes and the scenarios use. A family that is not here is reported as substituted.
    private static readonly string[] s_families = ["Aptos", "Aptos Display", "Arial", "Calibri", "Calibri Light"];

    private static readonly Lazy<FontProvider> s_provider = new(static () => FontProvider.Create(Options));

    internal static FontOptions Options { get; } = Create();

    internal static LayoutServices Layout { get; } = RenderingLayoutServices.Create(s_provider.Value);

    /// <summary>Makes a font.</summary>
    /// <param name="family">Its name.</param>
    internal static byte[] Create(string family)
    {
        return FitTestDeck.CreateFont(family, ranges: [(0xA0, 0xFF), (0x2010, 0x2026)]);
    }

    private static FontOptions Create()
    {
        var options = new FontOptions();
        ReadOnlyMemory<byte>[] fonts = [.. s_families.Select(static family => (ReadOnlyMemory<byte>)Create(family)), Bold(Create("Arial"))];
        return options with { Sources = options.Sources with { MemoryFonts = [.. fonts], IncludeSystemFonts = false } };
    }

    // The same font marked as the bold one of its family: the weight and the style bits of OS/2 and head.
    private static byte[] Bold(byte[] font)
    {
        int metrics = TableOf(font, "OS/2");
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(metrics + 4), 700);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(metrics + 62), 0x20);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(TableOf(font, "head") + 44), 1);
        return font;
    }

    private static int TableOf(byte[] font, string tag)
    {
        int record = 12;
        while (Encoding.ASCII.GetString(font, record, 4) != tag)
        {
            record += 16;
        }

        return BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(record + 8));
    }
}

/// <summary>
/// The images that a script names by path, such as <c>photo-400x300.png</c> or <c>drawing-200x100.svg</c>: made on demand with that many pixels. Nothing is read from a disk or a network.
/// </summary>
internal static class ScenarioImages
{
    internal static IResourceResolver Resolver { get; } = ResourceResolvers.Callback(static (request, _) => ValueTask.FromResult<ResourceResolution>(
        Read(request.Target) is { } bytes
            ? new ResourceResolution.Provided(ResourceContent.FromBytes(bytes, request.Target.EndsWith(".svg", StringComparison.Ordinal) ? "image/svg+xml" : "image/png"))
            : new ResourceResolution.NotFound()));

    /// <summary>Makes a square image whose pixels do not compress, so that its bytes follow its size. The pixels are the same every time.</summary>
    /// <param name="size">The width and the height in pixels.</param>
    internal static byte[] Noise(int size)
    {
        byte[] pixels = new byte[size * size * 4];
        uint state = 12345;
        for (int i = 0; i < pixels.Length; i++)
        {
            state = (state * 1103515245) + 12345;
            pixels[i] = i % 4 == 3 ? (byte)255 : (byte)(state >> 24);
        }

        return TestPng.Write(new RgbaImage(size, size, pixels));
    }

    internal static ReadOnlyMemory<byte>? Read(string name)
    {
        string file = name[(name.LastIndexOf('/') + 1)..];
        bool isPhoto = file.StartsWith("photo-", StringComparison.Ordinal) && file.EndsWith(".png", StringComparison.Ordinal);
        if (!isPhoto && !(file.StartsWith("drawing-", StringComparison.Ordinal) && file.EndsWith(".svg", StringComparison.Ordinal)))
        {
            return null;
        }

        string[] size = file[(file.IndexOf('-', StringComparison.Ordinal) + 1)..^4].Split('x');
        if (size.Length != 2 || !int.TryParse(size[0], NumberStyles.None, CultureInfo.InvariantCulture, out int width) || !int.TryParse(size[1], NumberStyles.None, CultureInfo.InvariantCulture, out int height))
        {
            return null;
        }

        if (!isPhoto)
        {
            return Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\"><rect width=\"50%\" height=\"100%\" fill=\"#1E3C6E\"/></svg>"));
        }

        // Stripes, so that the picture is neither of one color nor small enough to look like a solid fill.
        byte[] pixels = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            bool light = (i % width / 8 % 2) == 0;
            (pixels[i * 4], pixels[(i * 4) + 1], pixels[(i * 4) + 2], pixels[(i * 4) + 3]) = light ? ((byte)90, (byte)140, (byte)190, (byte)255) : ((byte)30, (byte)60, (byte)110, (byte)255);
        }

        return TestPng.Write(new RgbaImage(width, height, pixels));
    }
}
