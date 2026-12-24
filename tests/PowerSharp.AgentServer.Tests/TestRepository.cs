// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.AgentServer.Tests;

/// <summary>Finds the sources that belong to the build which is tested.</summary>
internal static class TestRepository
{
    internal static string Root { get; } = Find();

    private static string Find()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new AssertFailedException("The tests do not run below the repository.");
    }
}
