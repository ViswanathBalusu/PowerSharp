// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Agents;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.CorpusGen;
using PowerSharp.Rendering.Caching;

namespace PowerSharp.Benchmarks.Agents;

/// <summary>An agent host with one workspace of a deck of <see cref="BenchmarkDeck"/>, and a model that never answers.</summary>
internal sealed class AgentBenchmarkHost : IDisposable
{
    public static readonly Principal User = new("bench-subject", "Bench");

    public AgentBenchmarkHost(int slides, IRenderCacheStore? cache = null)
    {
        Host = new AgentHost(new AgentHostOptions { ChatClientFactory = static _ => new Silent(), RenderCache = cache });
        using Presentation deck = BenchmarkDeck.Create(slides, seed: 1);
        using var file = new MemoryStream(CorpusGenerator.Save(deck, DocumentFormat.Pptx));
        Workspace = Wait(Host.Workspaces.CreateFromStreamAsync(User, file)).Id;
        SlideId = deck.Slides[0].Id;
        ShapeId = deck.Slides[0].Shapes.Shapes.OfType<PowerSharp.Shapes.AutoShape>().First(static s => s.TextBody is not null).Id;
    }

    public AgentHost Host { get; }

    public string Workspace { get; }

    public uint SlideId { get; }

    public uint ShapeId { get; }

    /// <summary>Changes the text of one shape of the first slide, as a person would.</summary>
    public void Edit(int number)
    {
        string json = string.Create(CultureInfo.InvariantCulture, $"{{\"ops\":[{{\"op\":\"setText\",\"target\":\"slide:{SlideId}/shape:{ShapeId}\",\"text\":\"edit {number}\"}}]}}");
        ApplyRequest request = RequestReader.Read(Encoding.UTF8.GetBytes(json), OperationRegistry.Core).Request
            ?? throw new InvalidOperationException("The operation of the benchmark was not read.");
        long version = Wait(Host.Workspaces.GetAsync(User, Workspace)).DeckVersion;
        request = new ApplyRequest(request.Operations, request.Options with { IfMatchVersion = version });
        UserEditResult result = Wait(Host.ApplyUserEditAsync(new UserEdit(User, Workspace, request)));
        if (result.VersionAfter == result.VersionBefore)
        {
            throw new InvalidOperationException("The edit of the benchmark changed nothing: " + result.ErrorCode);
        }
    }

    public static T Wait<T>(ValueTask<T> task)
    {
        return task.AsTask().GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        Host.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private sealed class Silent : IChatClient
    {
        public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            return new ChatResponse();
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            yield break;
        }

        public object? GetService(Type serviceType, object? serviceKey = null)
        {
            return null;
        }

        public void Dispose()
        {
        }
    }
}
