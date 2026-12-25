// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace PowerSharp.AgentServer.Smoke;

/// <summary>A model service on the loopback address that replays recorded chat-completions streams, one for each request.</summary>
internal sealed class ModelStub : IAsyncDisposable
{
    private const string End = "data: [DONE]\n\n";

    private readonly WebApplication _application;
    private readonly string[] _streams;
    private int _requests;

    private ModelStub(string recording)
    {
        _streams = [.. recording.ReplaceLineEndings("\n").Split(End, StringSplitOptions.RemoveEmptyEntries).Select(static stream => stream + End)];
        WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        _ = builder.WebHost.UseKestrelCore().ConfigureKestrel(static kestrel => kestrel.Listen(IPAddress.Loopback, 0));
        _application = builder.Build();
        _application.Run(AnswerAsync);
    }

    /// <summary>Gets the address for the setting of the server.</summary>
    internal string Address => _application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single() + "/v1";

    /// <summary>Gets how many requests came.</summary>
    internal int Requests => Volatile.Read(ref _requests);

    /// <summary>Gets how many streams the recording has.</summary>
    internal int Streams => _streams.Length;

    internal static async Task<ModelStub> StartAsync(string recording)
    {
        var stub = new ModelStub(recording);
        await stub._application.StartAsync();
        return stub;
    }

    public ValueTask DisposeAsync()
    {
        return _application.DisposeAsync();
    }

    private async Task AnswerAsync(HttpContext context)
    {
        int request = Interlocked.Increment(ref _requests);
        if (context.Request.Method != "POST" || context.Request.Path != "/v1/chat/completions" || request > _streams.Length)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await context.Request.Body.CopyToAsync(Stream.Null);
        context.Response.ContentType = "text/event-stream";

        // Event by event, as a service sends it.
        foreach (string item in _streams[request - 1].Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            await context.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(item + "\n\n"));
            await context.Response.Body.FlushAsync();
        }
    }
}
