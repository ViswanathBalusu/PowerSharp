// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Mcp.Transports;

/// <summary>
/// Standard input and output as a connection (FR-AIS-120): one JSON-RPC message on each line. Only messages of the protocol reach standard output, so while
/// the server runs, whatever else in the process writes to <see cref="Console.Out"/> goes to standard error.
/// </summary>
internal static class StdioTransport
{
    /// <summary>Serves the client of the process until standard input closes or the server is stopped.</summary>
    internal static async Task RunAsync(Func<Stream, Stream, CancellationToken, Task> serve, CancellationToken cancellationToken)
    {
        Stream input = Console.OpenStandardInput();
        Stream output = Console.OpenStandardOutput();
        await RunAsync(serve, input, output, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Serves a client on given streams, with the same care for standard output.</summary>
    internal static async Task RunAsync(Func<Stream, Stream, CancellationToken, Task> serve, Stream input, Stream output, CancellationToken cancellationToken)
    {
        TextWriter original = Console.Out;
        Console.SetOut(Console.Error);
        try
        {
            await serve(input, output, cancellationToken).ConfigureAwait(false);
            await output.FlushAsync(CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            Console.SetOut(original);
        }
    }
}
