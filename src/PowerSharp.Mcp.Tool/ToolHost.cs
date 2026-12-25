// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Mcp.Tool;

/// <summary>What the program sees of its process, so that tests can give it something else.</summary>
/// <param name="Output">Standard output. A server on it writes nothing here itself: it belongs to the protocol.</param>
/// <param name="Error">Standard error.</param>
/// <param name="CurrentDirectory">The current directory.</param>
/// <param name="HomeDirectory">The home directory of the user, or an empty text when there is none.</param>
/// <param name="Variable">Gives a variable of the environment.</param>
internal sealed record ToolHost(TextWriter Output, TextWriter Error, string CurrentDirectory, string HomeDirectory, Func<string, string?> Variable)
{
    internal static ToolHost OfProcess()
    {
        return new ToolHost(
            Console.Out,
            Console.Error,
            Environment.CurrentDirectory,
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify),
            Environment.GetEnvironmentVariable);
    }
}
