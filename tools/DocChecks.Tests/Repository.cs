// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;

namespace PowerSharp.DocChecks.Tests;

/// <summary>The repository of the tests and small repositories written for one test.</summary>
internal static class Repository
{
    public static string Root { get; } = FindRoot();

    public static string Read(string relative)
    {
        return File.ReadAllText(Path.Combine(Root, relative));
    }

    private static string FindRoot([CallerFilePath] string here = "")
    {
        for (string? folder = Path.GetDirectoryName(here); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            if (File.Exists(Path.Combine(folder, "PowerSharp.slnx")))
            {
                return folder;
            }
        }

        for (string? folder = AppContext.BaseDirectory; folder is not null; folder = Path.GetDirectoryName(folder))
        {
            if (File.Exists(Path.Combine(folder, "PowerSharp.slnx")))
            {
                return folder;
            }
        }

        throw new InvalidOperationException("PowerSharp.slnx was not found.");
    }
}

/// <summary>A temporary folder with the files of a test.</summary>
internal sealed class TempRepository : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("powersharp-docchecks-").FullName;

    public TempRepository Write(string relative, string text)
    {
        string path = Path.Combine(Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return this;
    }

    public void Dispose()
    {
        Directory.Delete(Root, recursive: true);
    }
}
