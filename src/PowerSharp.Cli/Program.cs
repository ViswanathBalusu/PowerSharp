// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;

namespace PowerSharp.Cli;

/// <summary>The entry point of the <c>powersharp</c> tool.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            // The program writes UTF-8; a Windows console has to be told, and elsewhere this changes nothing.
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch (IOException)
        {
            // There is no console, so the bytes go to a file or another program as they are.
        }

        using var cancellation = new CancellationHandler();
        cancellation.Listen();
        return new CliApplication(CliHost.OfProcess()).Run(args, cancellation);
    }
}
