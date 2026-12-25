// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Mcp.Tool;

/// <summary>Runs a command line of <c>powersharp-mcp</c>.</summary>
/// <param name="host">The process.</param>
internal sealed class ToolApplication(ToolHost host)
{
    internal const int Success = 0;

    /// <summary>The server could not start or ended with an error.</summary>
    internal const int Failure = 1;

    /// <summary>The command line or the configuration is not valid.</summary>
    internal const int Usage = 2;

    private const string Name = "powersharp-mcp";

    /// <summary>Gets the version.</summary>
    internal static string Version
    {
        get
        {
            string version = typeof(ToolApplication).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
            int build = version.IndexOf('+', StringComparison.Ordinal);
            return build < 0 ? version : version[..build];
        }
    }

    /// <summary>Runs the program until its client is gone or it is stopped.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="cancellationToken">Stops the server.</param>
    /// <returns>The exit code.</returns>
    internal async Task<int> RunAsync(IReadOnlyList<string> args, CancellationToken cancellationToken)
    {
        try
        {
            var line = CommandLine.Parse(args);
            if (line.Has("--help"))
            {
                await host.Output.WriteLineAsync(CommandLine.Help).ConfigureAwait(false);
                return Success;
            }

            if (line.Has("--version"))
            {
                await host.Output.WriteLineAsync(Name + " " + Version).ConfigureAwait(false);
                return Success;
            }

            ToolSettings settings = line.Read(host.CurrentDirectory);
            using var server = ToolServer.Create(settings, host);
            if (line.Has("--print-config"))
            {
                await host.Output.WriteLineAsync(ConfigurationReport.Write(settings, server, host, Version)).ConfigureAwait(false);
                return Success;
            }

            await ServeAsync(settings, server, cancellationToken).ConfigureAwait(false);
            return Success;
        }
        catch (ToolException exception)
        {
            await host.Error.WriteLineAsync(Name + ": " + exception.Message).ConfigureAwait(false);
            return Usage;
        }
        catch (IOException exception)
        {
            await host.Error.WriteLineAsync(Name + ": " + exception.Message).ConfigureAwait(false);
            return Failure;
        }
    }

    private async Task ServeAsync(ToolSettings settings, ToolServer checkedSettings, CancellationToken cancellationToken)
    {
        McpServerHost server = checkedSettings.Build();
        await using (server.ConfigureAwait(false))
        {
            // Clients show what is on standard error to their users, so only what somebody should act on is said.
            foreach ((string setting, string meaning) in ConfigurationReport.Weakened(settings, checkedSettings, host))
            {
                if (setting is "allowedRoots" or "http.authorization")
                {
                    await host.Error.WriteLineAsync(Name + ": warning: " + setting + ": " + meaning).ConfigureAwait(false);
                }
            }

            try
            {
                await server.StartAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (server.Address is { } address)
            {
                await host.Error.WriteLineAsync(Name + ": listening on " + address.AbsoluteUri).ConfigureAwait(false);
            }

            await server.RunAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
