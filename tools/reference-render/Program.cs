// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.ReferenceRenderTool;

/// <summary>Entry point of <c>powersharp-reference-render</c>.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.Out.NewLine = "\n";
        Console.Error.NewLine = "\n";
        return new Cli(Console.Out, Console.Error, Environment.CurrentDirectory, TimeProvider.System, CreateSession, FontInventory.Read).Run(args);
    }

    private static IPowerPointSession? CreateSession()
    {
        return OperatingSystem.IsWindows() ? WindowsPowerPointSession.Create()
            : OperatingSystem.IsMacOS() ? new MacPowerPointSession(Processes.RunAppleScript)
            : null;
    }
}
