// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Two workers render the same deck through one shared cache. Each loads the deck itself, as two processes would.

using System.Globalization;
using PowerSharp.Samples.DistributedRenderCache;

string folder = Path.Combine(Path.GetTempPath(), "powersharp-render-cache-" + Path.GetRandomFileName());
try
{
    var cache = new FolderByteCache(folder);
    byte[] deck = Workers.CreateDeck();
    foreach (string name in new[] { "First", "Second" })
    {
        var store = new SharedRenderCacheStore(cache);
        int pictures = Workers.Render(deck, store).Count;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name} worker: {pictures} pictures, {store.Misses} rendered, {store.Hits} from the cache."));
    }
}
finally
{
    if (Directory.Exists(folder))
    {
        Directory.Delete(folder, recursive: true);
    }
}
