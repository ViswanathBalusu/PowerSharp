// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.SmartArt;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Docs;

/// <summary>
/// Keeps the thumbnails of <c>docs/smartart/library.md</c> (T18.30.04), which are rewritten only with <c>POWERSHARP_UPDATE_SNAPSHOTS=1</c>. They have no text, so they need no font.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-101")]
public sealed partial class SmartArtLibraryThumbnailTests
{
    // The frame has 480 by 320 points, so a thumbnail has 120 by 80 pixels.
    private const float Dpi = 18;

    public static IEnumerable<string> Names()
    {
        return Entry().Matches(File.ReadAllText(RepositoryFiles.Path("docs/smartart/library.md"))).Select(static match => match.Groups[1].Value);
    }

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void TheThumbnail_IsWhatTheLibraryDraws(string name)
    {
        string path = RepositoryFiles.Path("docs/smartart") + "/thumbnails/" + name + ".png";
        using SmartArtTestDeck deck = Create(name);
        using RenderedImage image = deck.Frame.RenderToImage(new ShapeImageOptions(Raster: new RasterOptions { Dpi = Dpi, Backend = RasterBackendKind.Managed }));
        byte[] drawn = image.Encode(RasterFormat.Png).ToArray();
        if (SnapshotMode.IsUpdateMode())
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, drawn);
        }

        // Compared as pixels: the bytes of a PNG depend on the zlib of the runtime.
        using var expected = RasterImage.Decode(File.ReadAllBytes(path));
        using var actual = RasterImage.Decode(drawn);
        Assert.AreEqual((expected.Width, expected.Height, expected.PixelFormat), (actual.Width, actual.Height, actual.PixelFormat));
        for (int y = 0; y < expected.Height; y++)
        {
            Assert.IsTrue(expected.GetRowSpan(y).SequenceEqual(actual.GetRowSpan(y)), $"row {y}");
        }
    }

    [TestMethod]
    public void EveryAvailableEntry_HasAThumbnail_AndNoOtherFileIsThere()
    {
        SmartArtLibrary library = SmartArtLibrary.BuiltIn;
        int available = library.Layouts.Count(static one => one.IsAvailable) + library.ColorStyles.Count(static one => one.IsAvailable) + library.QuickStyles.Count(static one => one.IsAvailable);
        string[] names = [.. Names().Order(StringComparer.Ordinal)];

        Assert.HasCount(available, names);
        CollectionAssert.AreEqual(names, Directory.GetFiles(RepositoryFiles.Path("docs/smartart") + "/thumbnails").Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal).ToArray());
    }

    // An organization chart has a tree; the others have three nodes, the first of which has a child where the layout is one with details.
    private static SmartArtTestDeck Create(string name)
    {
        string entry = name[(name.IndexOf('-', StringComparison.Ordinal) + 1)..];
        var options = new SmartArtCreateOptions { Nodes = [new(string.Empty), new(string.Empty), new(string.Empty)] };
        SmartArtLayout layout = SmartArtLayout.BasicProcess;
        if (name.StartsWith("layout-", StringComparison.Ordinal))
        {
            layout = Enum.Parse<SmartArtLayout>(entry);
            if (layout == SmartArtLayout.OrganizationChart)
            {
                options = new SmartArtCreateOptions { Nodes = [new(string.Empty) { Children = [new(string.Empty), new(string.Empty), new(string.Empty)] }] };
            }
        }
        else
        {
            options = name.StartsWith("colors-", StringComparison.Ordinal)
                ? options with { ColorStyle = Enum.Parse<SmartArtColorStyle>(entry) }
                : options with { QuickStyle = Enum.Parse<SmartArtQuickStyle>(entry) };
        }

        return new SmartArtTestDeck(layout, options);
    }

    [GeneratedRegex(@"\(thumbnails/([\w-]+)\.png\)")]
    private static partial Regex Entry();
}
