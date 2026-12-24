// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Cli;

/// <summary>What the program gets from its process, so that tests run commands in their own process.</summary>
/// <param name="Input">The standard input.</param>
/// <param name="Output">The standard output.</param>
/// <param name="Error">The standard error.</param>
/// <param name="GetVariable">Reads an environment variable.</param>
internal sealed record CliHost(Stream Input, Stream Output, Stream Error, Func<string, string?> GetVariable)
{
    /// <summary>Gets the host of this process.</summary>
    public static CliHost OfProcess()
    {
        return new CliHost(Console.OpenStandardInput(), Console.OpenStandardOutput(), Console.OpenStandardError(), Environment.GetEnvironmentVariable);
    }
}
