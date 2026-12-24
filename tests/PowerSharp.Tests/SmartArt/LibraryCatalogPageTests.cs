// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Text;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.SmartArt;

/// <summary><c>docs/smartart/library.md</c> lists what the built-in library holds (T18.30.04, FR-SMA-101). <c>POWERSHARP_UPDATE_GOLDEN=1</c> writes the page.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-101")]
public sealed class LibraryCatalogPageTests
{
    private static string Page()
    {
        SmartArtLibrary library = SmartArtLibrary.BuiltIn;
        var text = new StringBuilder("# SmartArt library\n\nWhat `SmartArtLibrary.BuiltIn` holds. A layout or style that is not available has no definition of PowerSharp yet; a diagram of a file that uses it is read and kept. `LibraryCatalogPageTests` makes this page, `SmartArtLibraryThumbnailTests` its pictures: each layout with empty nodes, and each style on Basic Process.\n\n");
        text.Append("## Layouts\n\n| Layout | Title | Category | Priority | Available | Thumbnail |\n|---|---|---|---|---|---|\n");
        foreach (SmartArtLayoutInfo layout in library.Layouts)
        {
            text.Append(CultureInfo.InvariantCulture, $"| {layout.Layout} | {layout.Title} | {layout.Category} | {layout.Priority} | {Availability(layout.IsAvailable, "layout", layout.Layout.ToString())} |\n");
        }

        Styles("Color styles", "colors", library.ColorStyles);
        Styles("Quick styles", "style", library.QuickStyles);
        return text.ToString();

        void Styles(string title, string kind, System.Collections.Generic.IReadOnlyList<SmartArtStyleInfo> styles)
        {
            text.Append(CultureInfo.InvariantCulture, $"\n## {title}\n\n| Style | Title | Category | Available | Thumbnail |\n|---|---|---|---|---|\n");
            foreach (SmartArtStyleInfo style in styles)
            {
                text.Append(CultureInfo.InvariantCulture, $"| {style.Name} | {style.Title} | {style.Category} | {Availability(style.IsAvailable, kind, style.Name)} |\n");
            }
        }
    }

    private static string Availability(bool isAvailable, string kind, string name)
    {
        return isAvailable ? $"yes | ![{name}](thumbnails/{kind}-{name}.png)" : "no | ";
    }

    [TestMethod]
    public void TheCommittedPage_IsThePageOfTheLibrary()
    {
        string path = RepositoryFiles.Path("docs/smartart/library.md");
        if (Environment.GetEnvironmentVariable("POWERSHARP_UPDATE_GOLDEN") == "1")
        {
            File.WriteAllText(path, Page());
        }

        Assert.AreEqual(Page(), File.ReadAllText(path).ReplaceLineEndings("\n"));
    }
}
