// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.Eng;

/// <summary>Entry point of <c>powersharp-eng</c>.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        // Findings contain "→" (reference chains); write UTF-8 without a byte-order mark whatever the console code page is.
        UTF8Encoding utf8 = new(encoderShouldEmitUTF8Identifier: false);
        using StreamWriter output = new(Console.OpenStandardOutput(), utf8) { AutoFlush = true };
        using StreamWriter error = new(Console.OpenStandardError(), utf8) { AutoFlush = true };
        return CommandDispatcher.CreateDefault().Run(args, output, error);
    }
}
