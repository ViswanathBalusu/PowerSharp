// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng;

/// <summary>Entry point of <c>powersharp-eng</c>.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        return CommandDispatcher.CreateDefault().Run(args, Console.Out, Console.Error);
    }
}
