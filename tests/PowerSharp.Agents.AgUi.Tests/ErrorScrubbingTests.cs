// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.AgUi.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-212")]
[Requirement("SR-AGT-030")]
public sealed class ErrorScrubbingTests
{
    private const string Secret = "Bearer key-123456 for https://model.example/v1 in /srv/decks/ann.pptx";

    private static readonly string[] s_parts = ["key-123456", "model.example", "/srv/", "InvalidOperationException", "   at "];

    [TestMethod]
    public async Task Model_ThatFails_TellsNothingOfTheCause()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.Throw(new InvalidOperationException(Secret)))
            .Turn(turn => turn.Throw(new InvalidOperationException(Secret)))
            .Turn(turn => turn.Throw(new InvalidOperationException(Secret))));
        AgUiStream stream = await test.StreamWithRetriesAsync(test.Input("Hi"));
        stream.AssertError("PSA4109");
        AssertClean(stream.Text);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Store_ThatFailsBeforeTheStream_TellsNothingOfTheCause(bool logContent)
    {
        var log = new LineLog();
        await using AgUiTest test = await AgUiTest.CreateAsync(
            new ChatScript(),
            options => options with { ThreadStore = new FailingThreadStore(options.ThreadStore), LogContent = logContent },
            services: services => services.AddSingleton<ILoggerFactory>(log));
        AgUiStream stream = await test.StreamAsync(test.Input("Hi"));
        stream.AssertError("PSA4114");
        CollectionAssert.AreEqual((string[])["RUN_ERROR"], stream.Types);
        AssertClean(stream.Text);

        // The operator sees that something failed. Its text is only there when the operator has asked for it.
        string line = Assert.ContainsSingle(log.Lines);
        Assert.Contains("PSA4114", line);
        Assert.AreEqual(logContent, line.Contains("key-123456", StringComparison.Ordinal), line);
    }

    [TestMethod]
    public async Task Defect_BeforeTheStream_TellsNothingOfTheCause()
    {
        var log = new LineLog();
        var ids = new BrokenIdSource();
        await using AgUiTest test = await AgUiTest.CreateAsync(
            new ChatScript().Respond("Hello."), options => options with { IdSource = ids }, services: services => services.AddSingleton<ILoggerFactory>(log));
        ids.IsBroken = true;
        AgUiStream stream = await test.StreamAsync(test.Input("Hi"));
        stream.AssertError("PSA3809");
        AssertClean(stream.Text);
        AssertClean(Assert.ContainsSingle(log.Lines).Replace(nameof(InvalidOperationException), string.Empty, StringComparison.Ordinal));

        // Nothing of the run that did not start is in the way of the next one.
        ids.IsBroken = false;
        Assert.AreEqual("success", (await test.StreamAsync(test.Input("Hi", "client-run-2"))).Outcome);
    }

    [TestMethod]
    public async Task Request_WithASecretInIt_IsNotRepeated()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript());
        using HttpResponseMessage response = await test.SendAsync("""{"threadId":"t","runId":"r","messages":"key-123456"}""");
        string text = await response.Content.ReadAsStringAsync();
        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        AssertClean(text);
    }

    private static void AssertClean(string text)
    {
        foreach (string part in s_parts)
        {
            Assert.DoesNotContain(part, text);
        }
    }

    private sealed class BrokenIdSource : IIdSource
    {
        private readonly FixedIdSource _inner = new();

        internal bool IsBroken { get; set; }

        public UInt128 NextValue(EntityKind kind)
        {
            return IsBroken ? throw new InvalidOperationException(Secret) : _inner.NextValue(kind);
        }
    }

    private sealed class FailingThreadStore(IThreadStore inner) : IThreadStore
    {
        public ValueTask<IReadOnlyList<ThreadInfo>> ListAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
        {
            return inner.ListAsync(principal, workspaceId, cancellationToken);
        }

        public ValueTask<string?> FindWorkspaceAsync(Principal principal, string threadId, CancellationToken cancellationToken)
        {
            return inner.FindWorkspaceAsync(principal, threadId, cancellationToken);
        }

        public ValueTask<AgentThread?> GetAsync(Principal principal, string workspaceId, string threadId, CancellationToken cancellationToken)
        {
            return inner.GetAsync(principal, workspaceId, threadId, cancellationToken);
        }

        public ValueTask SaveAsync(Principal principal, AgentThread thread, CancellationToken cancellationToken)
        {
            throw new IOException(Secret);
        }

        public ValueTask<bool> DeleteAsync(Principal principal, string workspaceId, string threadId, CancellationToken cancellationToken)
        {
            return inner.DeleteAsync(principal, workspaceId, threadId, cancellationToken);
        }

        public ValueTask DeleteWorkspaceAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
        {
            return inner.DeleteWorkspaceAsync(principal, workspaceId, cancellationToken);
        }
    }

    private sealed class LineLog : ILoggerFactory, ILogger
    {
        internal ConcurrentQueue<string> Lines { get; } = new();

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public ILogger CreateLogger(string categoryName)
        {
            return categoryName == "PowerSharp.Agents.AgUi" ? this : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Lines.Enqueue(formatter(state, exception) + " " + exception);
        }

        public void Dispose()
        {
        }
    }
}
