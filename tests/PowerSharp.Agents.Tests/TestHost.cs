// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Agents.TestKit;
using PowerSharp.Conversion;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests;

/// <summary>What the tests of the host share: options with a test clock and IDs that count, two principals, decks and changes of them.</summary>
internal static class TestHost
{
    internal static readonly Principal Ann = new("ann-subject", "Ann Example");
    internal static readonly Principal Bob = new("bob-subject", "Bob Example");

    internal static AgentHostOptions Options(TestClock? clock = null)
    {
        return new AgentHostOptions
        {
            ChatClientFactory = _ => throw new AssertFailedException("These tests call no model."),
            TimeProvider = clock ?? new TestClock(),
            IdSource = new FixedIdSource(),
        };
    }

    internal static AgentHostOptions With(this AgentHostOptions options, FileSystemStores stores)
    {
        return options with { WorkspaceStore = stores.Workspaces, ThreadStore = stores.Threads, ArtifactStore = stores.Artifacts };
    }

    internal static WorkspaceCatalog Catalog(this AgentHost host)
    {
        return (WorkspaceCatalog)host.Workspaces;
    }

    internal static ThreadCatalog ThreadsOf(this AgentHost host)
    {
        return (ThreadCatalog)host.Threads;
    }

    /// <summary>Makes a deck whose slides have the given titles.</summary>
    internal static byte[] Deck(DocumentFormat format, params string[] titles)
    {
        using var presentation = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });
        if (titles.Length > 0)
        {
            ApplyResult result = presentation.Apply([.. titles.SelectMany(title => AddSlide(title).Operations)]);
            Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        }

        using var file = new MemoryStream();
        presentation.Save(file, format);
        return file.ToArray();
    }

    internal static ApplyRequest AddSlide(string title)
    {
        return Request("""{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"TITLE"}}""".Replace("TITLE", title, StringComparison.Ordinal));
    }

    /// <summary>Reads operations from JSON as a client sends them.</summary>
    internal static ApplyRequest Request(string operations, string members = "")
    {
        string json = "{" + members + "\"ops\":[" + operations + "]}";
        RequestReadResult result = RequestReader.Read(Encoding.UTF8.GetBytes(json), OperationRegistry.Core);
        Assert.IsTrue(result.Succeeded, string.Join("; ", result.Errors));
        return result.Request!;
    }

    /// <summary>Adds a slide to a workspace, as a run or a person would.</summary>
    internal static async Task AddSlideAsync(this AgentHost host, Principal principal, string workspaceId, string title)
    {
        _ = await host.ApplyAsync(principal, workspaceId, AddSlide(title));
    }

    /// <summary>Applies a request to a workspace. Without an origin, a person does it in the web app.</summary>
    internal static async Task<ApplyResult> ApplyAsync(
        this AgentHost host, Principal principal, string workspaceId, ApplyRequest request, OriginScope? origin = null, ApplyStatus expected = ApplyStatus.Applied)
    {
        using WorkspaceAccess access = await host.Catalog().AcquireAsync(principal, workspaceId, exclusive: true, CancellationToken.None);
        ApplyResult result = await access.ApplyAsync(request, origin ?? OriginScope.User(ChangeChannel.Web), CancellationToken.None);
        Assert.AreEqual(expected, result.Status, string.Join("; ", result.Errors));
        return result;
    }

    internal static Task<ApplyResult> ApplyAsync(this AgentHost host, Principal principal, string workspaceId, string operations, OriginScope? origin = null)
    {
        return host.ApplyAsync(principal, workspaceId, Request(operations), origin);
    }

    /// <summary>Makes a workspace with a deck of slides that have the given titles. The slides are slide:256, slide:257 and so on.</summary>
    internal static async Task<string> CreateAsync(this AgentHost host, Principal principal, params string[] titles)
    {
        using var file = new MemoryStream(Deck(DocumentFormat.Pptx, titles));
        return (await host.Workspaces.CreateFromStreamAsync(principal, file)).Id;
    }

    /// <summary>Saves a workspace and reads its operation log from the store.</summary>
    internal static async Task<IReadOnlyList<OperationLogEntry>> LogAsync(this AgentHost host, Principal principal, string workspaceId)
    {
        await host.Workspaces.SaveAsync(principal, workspaceId);
        await using Stream? log = await host.Options.WorkspaceStore.OpenLogAsync(principal, workspaceId, CancellationToken.None);
        return log is null ? [] : OperationLogJsonl.Read(log);
    }

    /// <summary>Gets the next event of a stream, which must be there already.</summary>
    internal static async Task<T> NextAsync<T>(this IAsyncEnumerator<WorkspaceEvent> events)
        where T : WorkspaceEvent
    {
        ValueTask<bool> next = events.MoveNextAsync();
        Assert.IsTrue(await next.AsTask().WaitAsync(TimeSpan.FromSeconds(60)), "The stream has ended.");
        return Assert.IsExactInstanceOfType<T>(events.Current);
    }

    internal static async Task<string[]> TitlesAsync(this AgentHost host, Principal principal, string workspaceId)
    {
        using WorkspaceAccess access = await host.Catalog().AcquireAsync(principal, workspaceId, exclusive: false, CancellationToken.None);
        return await access.ReadAsync(Titles, CancellationToken.None);
    }

    internal static string[] Titles(Presentation presentation)
    {
        return [.. PresentationText.Extract(presentation).Slides.Select(slide => slide.Text.Trim())];
    }

    internal static async Task<string[]> TitlesAsync(Stream file)
    {
        await using (file)
        {
            using var copy = new MemoryStream();
            await file.CopyToAsync(copy);
            using var presentation = Presentation.Load(copy.ToArray());
            Assert.AreEqual(DocumentFormat.Pptx, presentation.SourceFormat);
            return Titles(presentation);
        }
    }

    internal static async Task<AgentHostException> FailsAsync(string code, Func<Task> call)
    {
        AgentHostException exception = await Assert.ThrowsExactlyAsync<AgentHostException>(call);
        Assert.AreEqual(code, exception.Code.ToString(), exception.ToString());
        return exception;
    }
}
