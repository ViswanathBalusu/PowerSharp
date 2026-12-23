// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Caching;

namespace PowerSharp.Samples.DistributedRenderCache;

/// <summary>A cache of bytes that several processes share: a key-value server, a database table or a shared folder of the application.</summary>
internal interface IByteCache
{
    Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken);

    Task SetAsync(string key, byte[] value, CancellationToken cancellationToken);
}

/// <summary>Keeps the pictures that PowerSharp renders in a shared byte cache.</summary>
/// <param name="cache">The cache of the application.</param>
internal sealed class SharedRenderCacheStore(IByteCache cache) : IRenderCacheStore
{
    private int _hits;
    private int _misses;

    internal int Hits => Volatile.Read(ref _hits);

    internal int Misses => Volatile.Read(ref _misses);

    public async ValueTask<ReadOnlyMemory<byte>?> GetAsync(RenderCacheKey key, CancellationToken cancellationToken)
    {
        byte[]? value = null;
        try
        {
            value = await cache.GetAsync("render/" + key, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException)
        {
            // A cache that cannot be reached costs a rendering, not the request.
        }

        _ = Interlocked.Increment(ref value is null ? ref _misses : ref _hits);
        return value is null ? null : value;
    }

    public async ValueTask SetAsync(RenderCacheKey key, ReadOnlyMemory<byte> value, CancellationToken cancellationToken)
    {
        try
        {
            await cache.SetAsync("render/" + key, value.ToArray(), cancellationToken).ConfigureAwait(false);
        }
        catch (IOException)
        {
            // The picture is already rendered; the next process renders it again.
        }
    }
}

/// <summary>A byte cache in a folder, which processes of one machine or of a network share can share.</summary>
/// <param name="folder">The folder. It is created when it does not exist.</param>
internal sealed class FolderByteCache(string folder) : IByteCache
{
    public async Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken)
    {
        string path = PathOf(key);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false) : null;
    }

    public async Task SetAsync(string key, byte[] value, CancellationToken cancellationToken)
    {
        _ = Directory.CreateDirectory(folder);

        // Written aside and renamed, so that no process reads half a value.
        string temporary = Path.Combine(folder, Path.GetRandomFileName());
        await File.WriteAllBytesAsync(temporary, value, cancellationToken).ConfigureAwait(false);
        File.Move(temporary, PathOf(key), overwrite: true);
    }

    private string PathOf(string key)
    {
        return Path.Combine(folder, key.Replace('/', '-'));
    }
}
