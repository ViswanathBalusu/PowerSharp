// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;

namespace PowerSharp.Cli.Tests;

/// <summary>Damages packages in ways that a load repairs.</summary>
internal static class Repairs
{
    /// <summary>Gives a deck a value in its first slide that is not a number, and returns its path.</summary>
    internal static string Damage(string path)
    {
        return Change(path, "ppt/slides/slide1.xml", static xml => xml.Replace("x=\"1000000\"", "x=\"wrong\"", StringComparison.Ordinal));
    }

    /// <summary>Changes a part.</summary>
    internal static string Change(string path, string part, Func<string, string> change)
    {
        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Update);
        ZipArchiveEntry entry = zip.GetEntry(part) ?? throw new InvalidOperationException("The deck has no part " + part + ".");
        string before;
        using (var reader = new StreamReader(entry.Open()))
        {
            before = reader.ReadToEnd();
        }

        string after = change(before);
        Assert.AreNotEqual(before, after, "The part does not have what is to be changed.");
        entry.Delete();
        using var writer = new StreamWriter(zip.CreateEntry(part).Open());
        writer.Write(after);
        return path;
    }
}
