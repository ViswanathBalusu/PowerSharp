// Fetches the archives of tests/external-suites.json (FR-TST-195, FR-TST-373, SR-TST-009) into the standards cache.
//
//   dotnet run tools/suites/FetchSuites.cs -- [--only <suite>] [--root <dir>] [--cache <dir>]
//
// A download is kept only when it has the recorded SHA-256. When an entry names a 'member', that file is taken out of the archive,
// checked against 'memberSha256' and kept in place of the archive. A cached file with the right hash is not downloaded again.
//
//   --only <suite>  one suite
//   --root <dir>    repository root (default: the nearest directory from the current one upwards that holds tests/external-suites.json)
//   --cache <dir>   cache directory (default: docs/standards/cache of the repository)
//
// Exit codes: 0 success, 1 failed download or hash mismatch, 2 usage error.
#:property PublishAot=false
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

string? only = null;
string? root = null;
string? cache = null;
for (int i = 0; i < args.Length; i++)
{
    string? value = i + 1 < args.Length ? args[i + 1] : null;
    switch (args[i])
    {
        case "--only" when value is not null:
            only = value;
            break;
        case "--root" when value is not null:
            root = value;
            break;
        case "--cache" when value is not null:
            cache = value;
            break;
        default:
            Console.Error.WriteLine("Usage: dotnet run tools/suites/FetchSuites.cs -- [--only <suite>] [--root <dir>] [--cache <dir>]");
            return 2;
    }

    i++;
}

for (DirectoryInfo? directory = new(Directory.GetCurrentDirectory()); root is null && directory is not null; directory = directory.Parent)
{
    root = File.Exists(Path.Combine(directory.FullName, "tests", "external-suites.json")) ? directory.FullName : null;
}

if (root is null)
{
    Console.Error.WriteLine("fetch-suites: tests/external-suites.json not found (use --root)");
    return 2;
}

cache ??= Path.Combine(root, "docs", "standards", "cache");
using HttpClient client = new() { Timeout = TimeSpan.FromMinutes(10) };
client.DefaultRequestHeaders.UserAgent.ParseAdd("fetch-suites/1.0");
using var registry = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "tests", "external-suites.json")));
bool failed = false;
bool found = false;
foreach (JsonElement suite in registry.RootElement.GetProperty("suites").EnumerateArray())
{
    string name = suite.GetProperty("name").GetString()!;
    if (only is not null && only != name)
    {
        continue;
    }

    found = true;
    foreach (JsonElement archive in suite.GetProperty("archives").EnumerateArray())
    {
        string relative = archive.GetProperty("cachePath").GetString()!;
        string target = Path.GetFullPath(Path.Combine(cache, relative));
        string? member = archive.TryGetProperty("member", out JsonElement memberElement) ? memberElement.GetString() : null;
        string archiveHash = archive.GetProperty("sha256").GetString()!;
        string keptHash = member is null ? archiveHash : archive.GetProperty("memberSha256").GetString()!;
        if (!target.StartsWith(Path.GetFullPath(cache) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            Console.Error.WriteLine($"{name}: the cache path '{relative}' leaves the cache");
            return 2;
        }

        if (File.Exists(target) && Hash(File.ReadAllBytes(target)) == keptHash)
        {
            Console.WriteLine($"{name}: cached");
            continue;
        }

        try
        {
            byte[] content = await client.GetByteArrayAsync(archive.GetProperty("url").GetString());
            Check(name, content, archiveHash);
            if (member is not null)
            {
                using ZipArchive zip = new(new MemoryStream(content), ZipArchiveMode.Read);
                ZipArchiveEntry entry = zip.GetEntry(member) ?? throw new InvalidDataException($"the archive has no '{member}'");
                using MemoryStream copy = new();
                using (Stream stream = entry.Open())
                {
                    stream.CopyTo(copy);
                }

                content = copy.ToArray();
                Check(name + "/" + member, content, keptHash);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            string temporary = target + ".tmp";
            File.WriteAllBytes(temporary, content);
            File.Move(temporary, target, overwrite: true);
            Console.WriteLine($"{name}: fetched {relative}");
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidDataException or IOException)
        {
            Console.Error.WriteLine($"{name}: {exception.Message}");
            failed = true;
        }
    }
}

if (!found)
{
    Console.Error.WriteLine($"fetch-suites: there is no suite '{only}'");
    return 2;
}

return failed ? 1 : 0;

static string Hash(byte[] content)
{
    return Convert.ToHexStringLower(SHA256.HashData(content));
}

static void Check(string name, byte[] content, string expected)
{
    string actual = Hash(content);
    if (actual != expected)
    {
        throw new InvalidDataException($"hash mismatch: {name} has the SHA-256 {actual}, recorded is {expected}; nothing was kept");
    }
}
