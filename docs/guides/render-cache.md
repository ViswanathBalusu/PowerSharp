# Sharing rendered pictures

Drawing a slide takes time. When several processes or servers draw the same decks, they can share the results through a cache that you provide.

The code of this guide is the program [samples/PowerSharp.Samples.DistributedRenderCache](../../samples/PowerSharp.Samples.DistributedRenderCache/Program.cs). It shares a folder; a key-value server or a database table works the same way.

```bash
dotnet run --project samples/PowerSharp.Samples.DistributedRenderCache -c Release
```

## Give the renderer a store

Implement `IRenderCacheStore` with two methods, `GetAsync` and `SetAsync`, and set it in the options:

<!-- snippet-context
using PowerSharp;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Raster;
static Presentation presentation = null!;
static IRenderCacheStore store = null!;
-->

```csharp
var options = new RenderOptions { Cache = store };
var pictures = new List<byte[]>();
foreach (Slide slide in presentation.Slides)
{
    using RenderedImage image = slide.RenderToImage(new RasterOptions { Width = 320 }, options);
    pictures.Add(image.Encode().ToArray());
}
```

The key of a picture comes from what is drawn and from the options, so a changed slide gets a new key and you do not have to remove old entries for it.

## When the cache cannot be reached

A failing cache should cost a new drawing and not the request. Catch the errors of your cache inside the store:

<!-- snippet: fragment -->
```csharp
try
{
    value = await cache.GetAsync("render/" + key, cancellationToken).ConfigureAwait(false);
}
catch (IOException)
{
    // A cache that cannot be reached costs a rendering, not the request.
}
```

Treat the cache as part of your application: whoever can write to it decides what your users see. Keep pictures of different customers apart if they must not see each other's decks.
