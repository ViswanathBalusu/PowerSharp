// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering;
using PowerSharp.Samples.DistributedRenderCache;

namespace PowerSharp.Samples.Tests;

/// <summary>The store of the sample over a folder, with the pages that a session builds instead of pictures (T24.22.02).</summary>
[TestClass]
public sealed class FileRenderCacheSampleTests
{
    [TestMethod]
    public void AnotherProcess_FindsThePagesInTheFolder()
    {
        string folder = Path.Combine(Path.GetTempPath(), "powersharp-page-cache-" + Path.GetRandomFileName());
        try
        {
            byte[] deck = Workers.CreateDeck();
            var first = new SharedRenderCacheStore(new FolderByteCache(folder));
            var second = new SharedRenderCacheStore(new FolderByteCache(folder));

            List<string> built = Build(deck, first);
            List<string> taken = Build(deck, second);

            Assert.AreEqual(0, first.Hits);
            Assert.AreEqual((3, 0), (second.Hits, second.Misses));
            Assert.IsNotEmpty(Directory.GetFiles(folder));
            CollectionAssert.AreEqual(built, taken);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    // What a page looks like in the store of a second session; the pages of the same slides are equal.
    private static List<string> Build(byte[] deck, SharedRenderCacheStore store)
    {
        using var presentation = Presentation.Load(new MemoryStream(deck));
        using var session = RenderSession.Create(presentation, new RenderOptions { Cache = store });
        return [.. session.BuildPages(PageSelection.AllSlides).Select(static page => FormattableString.Invariant(
            $"{page.DisplayList.CommandCount} {string.Join(' ', page.Metrics.Elements.Select(static element => element.Ref + " " + element.VisualBounds))}"))];
    }
}
