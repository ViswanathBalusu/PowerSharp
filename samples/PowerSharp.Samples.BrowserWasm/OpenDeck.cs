// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering;

namespace PowerSharp.Samples.BrowserWasm;

/// <summary>The deck that the page shows. There is one at a time.</summary>
internal static class OpenDeck
{
    private const string Family = "Noto Sans";

    // Every font that a deck names and the page does not have is replaced by the one that the sample brings.
    private static readonly FontOptions s_fonts = new()
    {
        Sources = new FontSources { MemoryFonts = [ReadResource("NotoSans-Regular.ttf")], IncludeSystemFonts = false },
        DefaultRegularFont = Family,
        DefaultEastAsianFont = Family,
        DefaultSymbolFont = Family,
    };

    private static Presentation? s_current;

    public static Presentation Current => s_current ?? throw new InvalidOperationException("No deck is open.");

    public static RenderOptions Rendering { get; } = new() { Fonts = s_fonts };

    /// <summary>Opens a deck in place of the one before. When that fails, the one before stays open.</summary>
    public static void Open(string path)
    {
        using var file = new MemoryStream(File.ReadAllBytes(path));
        var opened = Presentation.Load(file, new LoadOptions { Fonts = s_fonts });
        s_current?.Dispose();
        s_current = opened;
    }

    public static byte[] ReadResource(string name)
    {
        using Stream resource = typeof(OpenDeck).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException("The sample was built without this file.", name);
        using var copy = new MemoryStream();
        resource.CopyTo(copy);
        return copy.ToArray();
    }
}
