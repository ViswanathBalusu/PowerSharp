#!/usr/bin/env dotnet
// Fetches the archives of tests/external-suites.json (FR-TST-195, FR-TST-373, SR-TST-009) into the standards cache.
//
//   dotnet run tools/suites/FetchSuites.cs -- [--only <suite>] [--root <dir>] [--cache <dir>]
//
// A download is kept only when it has the recorded SHA-256. When an entry names a 'member', that file is taken out of the archive,
// checked against 'memberSha256' and kept in place of the archive. A cached file with the right hash is not downloaded again, and one that the corpus store
// (corpus/.cache) has is taken from there. An entry with 'repositoryPath' instead of 'cachePath' is a committed file, which is only checked. An entry whose
// 'sha256' is null was registered before anybody fetched it: --only <suite> downloads it, keeps nothing and prints the hash to record.
//
//   --only <suite>  one suite
//   --root <dir>    repository root (default: the nearest directory from the current one upwards that holds tests/external-suites.json)
//   --cache <dir>   cache directory (default: docs/standards/cache of the repository)
//
// Exit codes: 0 success, 1 failed download or hash mismatch, 2 usage error.
#:property PublishAot=false
#:include SuiteFetcher.cs

using PowerSharp.Tools.Suites;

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
return await new SuiteFetcher(root, cache, url => client.GetByteArrayAsync(url), Console.Out, Console.Error).RunAsync(only);
