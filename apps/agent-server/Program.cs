// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PowerSharp.AgentServer.Api;
using PowerSharp.AgentServer.Auth;
using PowerSharp.AgentServer.Cli;

namespace PowerSharp.AgentServer;

/// <summary>The entry point of the agent server.</summary>
internal static class Program
{
    private const int ConfigurationError = 2;

    private static async Task<int> Main(string[] args)
    {
        if (args.Contains("--help"))
        {
            await Console.Out.WriteLineAsync(ServerConfiguration.Help);
            return 0;
        }

        if (args.Contains("--version"))
        {
            await Console.Out.WriteLineAsync(ConfigEndpoint.Version);
            return 0;
        }

        if (args is [ExportSchemasCommand.Switch, var directory])
        {
            ExportSchemasCommand.Run(directory);
            return 0;
        }

        if (PrincipalDataCommand.IsAsked(args))
        {
            return PrincipalDataCommand.Run(args, Console.Out, Console.Error);
        }

        try
        {
            await using WebApplication app = AgentServerApplication.Build(args);
            await app.StartAsync();
            Announce(app, Console.Out);
            await app.WaitForShutdownAsync();
            return 0;
        }
        catch (ServerConfigurationException exception)
        {
            await Console.Error.WriteLineAsync(exception.Message);
            return ConfigurationError;
        }
        catch (IOException exception) when (exception.InnerException is Microsoft.AspNetCore.Connections.AddressInUseException)
        {
            await Console.Error.WriteLineAsync("An address in 'Urls' is in use by another program.");
            return ConfigurationError;
        }
    }

    /// <summary>
    /// Prints where the server is. In the loopback mode the address has the token in its fragment, which a browser sends to nobody. This is the only place where the token
    /// ever shows, and it goes to the output and not to the log.
    /// </summary>
    internal static void Announce(WebApplication app, TextWriter output)
    {
        ServerOptions options = app.Services.GetRequiredService<ServerOptions>();
        if (app.Services.GetRequiredService<ITokenAuthentication>() is LoopbackTokenAuthentication loopback)
        {
            string address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault() ?? ServerOptionsReader.DefaultAddress;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Open {address.TrimEnd('/')}/#token={loopback.TakeToken()}"));
        }
        else
        {
            output.WriteLine("Open " + options.PublicAddress!.GetLeftPart(UriPartial.Authority));
        }
    }
}
