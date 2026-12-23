// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.VisualTool;

/// <summary>Entry point of <c>powersharp-visual</c>.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.Out.NewLine = "\n";
        Console.Error.NewLine = "\n";
        return Cli.Run(args, Console.Out, Console.Error, Environment.CurrentDirectory, TimeProvider.System);
    }
}
