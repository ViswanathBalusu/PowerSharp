// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace PowerSharp.Tools.Suites;

/// <summary>
/// Puts the archives of <c>tests/external-suites.json</c> into the cache of the standards and checks their hashes (T36.17.01, FR-TST-373). An archive comes from the
/// cache itself, from the corpus store, which is addressed by hash, or from its address; the committed files of a suite are only checked.
/// </summary>
/// <param name="root">The root of the repository.</param>
/// <param name="cache">The cache directory.</param>
/// <param name="download">Downloads an address.</param>
/// <param name="output">Where to write what was done.</param>
/// <param name="error">Where to write what failed.</param>
internal sealed class SuiteFetcher(string root, string cache, Func<string, Task<byte[]>> download, TextWriter output, TextWriter error)
{
    /// <summary>Fetches the suites.</summary>
    /// <param name="only">The name of one suite, or <see langword="null"/> for all that have hashes.</param>
    /// <returns>The exit code: 0 success, 1 a failed download, a hash mismatch or an archive without a hash, 2 no such suite or a path that leaves its directory.</returns>
    public async Task<int> RunAsync(string? only)
    {
        using var registry = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(root, "tests", "external-suites.json")).ConfigureAwait(false));
        JsonElement[] suites = [.. registry.RootElement.GetProperty("suites").EnumerateArray().Where(suite => only is null || suite.GetProperty("name").GetString() == only)];
        if (suites.Length == 0)
        {
            await error.WriteLineAsync($"fetch-suites: there is no suite '{only}'").ConfigureAwait(false);
            return 2;
        }

        int result = 0;
        foreach (JsonElement suite in suites)
        {
            string name = suite.GetProperty("name").GetString()!;
            foreach (JsonElement archive in suite.GetProperty("archives").EnumerateArray())
            {
                try
                {
                    await FetchAsync(name, archive, only is not null).ConfigureAwait(false);
                }
                catch (UnauthorizedAccessException exception)
                {
                    await error.WriteLineAsync($"{name}: {exception.Message}").ConfigureAwait(false);
                    return 2;
                }
                catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidDataException or IOException)
                {
                    await error.WriteLineAsync($"{name}: {exception.Message}").ConfigureAwait(false);
                    result = 1;
                }
            }
        }

        return result;
    }

    private static string Hash(byte[] content)
    {
        return Convert.ToHexStringLower(SHA256.HashData(content));
    }

    private static void Check(string name, byte[] content, string expected)
    {
        string actual = Hash(content);
        if (actual != expected)
        {
            throw new InvalidDataException($"hash mismatch: {name} has the SHA-256 {actual}, recorded is {expected}; nothing was kept");
        }
    }

    private static string Resolve(string directory, string relative)
    {
        string full = Path.GetFullPath(Path.Combine(directory, relative));
        return full.StartsWith(Path.GetFullPath(directory) + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? full
            : throw new UnauthorizedAccessException($"the path '{relative}' leaves {directory}");
    }

    private static byte[] Extract(byte[] archive, string member)
    {
        using ZipArchive zip = new(new MemoryStream(archive), ZipArchiveMode.Read);
        ZipArchiveEntry entry = zip.GetEntry(member) ?? throw new InvalidDataException($"the archive has no '{member}'");
        using Stream stream = entry.Open();
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private async Task FetchAsync(string name, JsonElement archive, bool isAskedFor)
    {
        string? archiveHash = archive.GetProperty("sha256").GetString();
        if (archive.TryGetProperty("repositoryPath", out JsonElement repositoryPath))
        {
            string committed = repositoryPath.GetString()!;
            Check(name + "/" + Path.GetFileName(committed), await File.ReadAllBytesAsync(Resolve(root, committed)).ConfigureAwait(false), archiveHash!);
            await output.WriteLineAsync($"{name}: {committed} is in the repository").ConfigureAwait(false);
            return;
        }

        string relative = archive.GetProperty("cachePath").GetString()!;
        string target = Resolve(cache, relative);
        string url = archive.GetProperty("url").GetString()!;
        if (archiveHash is null)
        {
            // Nobody has seen the file yet: a run for this suite tells what to record, a run for all suites leaves it out.
            await output.WriteLineAsync($"{name}: {relative} has no recorded SHA-256 yet").ConfigureAwait(false);
            if (isAskedFor)
            {
                byte[] unknown = await download(url).ConfigureAwait(false);
                throw new InvalidDataException($"{url} has {unknown.Length} bytes and the SHA-256 {Hash(unknown)}; look at it, record the hash in tests/external-suites.json and run this again");
            }

            return;
        }

        string? member = archive.TryGetProperty("member", out JsonElement memberElement) ? memberElement.GetString() : null;
        string keptHash = member is null ? archiveHash : archive.GetProperty("memberSha256").GetString()!;
        if (File.Exists(target) && Hash(await File.ReadAllBytesAsync(target).ConfigureAwait(false)) == keptHash)
        {
            await output.WriteLineAsync($"{name}: cached").ConfigureAwait(false);
            return;
        }

        // The corpus store holds files under their hashes, so a suite that is a corpus file too is not downloaded twice.
        string stored = Path.Combine(root, "corpus", ".cache", archiveHash[..2], archiveHash);
        byte[] content = File.Exists(stored) ? await File.ReadAllBytesAsync(stored).ConfigureAwait(false) : await download(url).ConfigureAwait(false);
        Check(name, content, archiveHash);
        if (member is not null)
        {
            content = Extract(content, member);
            Check(name + "/" + member, content, keptHash);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string temporary = target + ".tmp";
        await File.WriteAllBytesAsync(temporary, content).ConfigureAwait(false);
        File.Move(temporary, target, overwrite: true);
        await output.WriteLineAsync($"{name}: fetched {relative}").ConfigureAwait(false);
    }
}
