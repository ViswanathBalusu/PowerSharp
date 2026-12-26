namespace PowerSharp.SchemaGen.Tests;

/// <summary>The schemas under <c>schemas/agent</c> of this repository. Every file but the three hand-written ones is generated.</summary>
internal static class CheckedInSchemas
{
    /// <summary>The number of generated documents that are checked in; a fresh generation must give as many.</summary>
    internal static int GeneratedCount { get; } = Count() - 3;

    private static int Count()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return Directory.EnumerateFiles(Path.Combine(directory.FullName, "schemas", "agent"), "*.schema.json", SearchOption.AllDirectories).Count();
            }
        }

        throw new InvalidOperationException("The repository root was not found above " + AppContext.BaseDirectory + ".");
    }
}
