// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Agents.A2A.Tests;

/// <summary>A stream of a task as a client reads it. Each event is checked against the definition, and all of them against the rules of order in the specification.</summary>
internal sealed class A2AStream(Way way, HttpResponseMessage response, StreamReader reader) : IAsyncDisposable
{
    private bool _isEnded;

    /// <summary>Gets the events so far.</summary>
    internal List<JsonElement> Events { get; } = [];

    /// <summary>Gets how many comments there were.</summary>
    internal int Comments { get; private set; }

    /// <summary>Reads the next event, or <see langword="null"/> at the end.</summary>
    internal async Task<JsonElement?> NextAsync()
    {
        while (await reader.ReadLineAsync().WaitAsync(A2ATest.Patience) is { } line)
        {
            Assert.AreEqual(string.Empty, await reader.ReadLineAsync().WaitAsync(A2ATest.Patience), "An event has one line and ends with an empty one.");
            if (line.StartsWith(':'))
            {
                Comments++;
                return JsonElement.Parse("{}");
            }

            Assert.StartsWith("data: ", line);
            JsonElement item = A2ATest.Unwrap(way, JsonElement.Parse(line["data: ".Length..]));
            Check(item);
            Events.Add(item);
            return item;
        }

        return null;
    }

    /// <summary>Reads until an event is there that is wanted.</summary>
    internal async Task<JsonElement> UntilAsync(Func<JsonElement, bool> isWanted)
    {
        while (await NextAsync() is { } item)
        {
            if (isWanted(item))
            {
                return item;
            }
        }

        throw new AssertFailedException("The stream ended: " + string.Join('\n', Events));
    }

    internal async Task<IReadOnlyList<JsonElement>> ReadToEndAsync()
    {
        while (await NextAsync() is not null)
        {
        }

        return Events;
    }

    /// <summary>Gets the status that an event tells, or <see langword="null"/>.</summary>
    internal static JsonElement? StatusOf(JsonElement item)
    {
        return item.TryGetProperty("statusUpdate", out JsonElement update) ? update.GetProperty("status")
            : item.TryGetProperty("task", out JsonElement task) ? task.GetProperty("status")
            : null;
    }

    /// <summary>Gets the state that an event tells, or <see langword="null"/>.</summary>
    internal static string? StateOf(JsonElement item)
    {
        return StatusOf(item)?.GetProperty("state").GetString();
    }

    /// <summary>Gets the text that the agent is writing, or <see langword="null"/>.</summary>
    internal static string? TextOf(JsonElement item)
    {
        return StateOf(item) == TaskStates.Working && StatusOf(item)!.Value.TryGetProperty("message", out JsonElement message)
            ? message.GetProperty("parts")[0].GetProperty("text").GetString()
            : null;
    }

    public ValueTask DisposeAsync()
    {
        reader.Dispose();
        response.Dispose();
        return ValueTask.CompletedTask;
    }

    // Sections 3.1.2, 3.1.6 and 11.7: the task comes first and once, the updates are about it, and nothing follows a state in which it ends or waits.
    private void Check(JsonElement item)
    {
        ProtocolSchema.Instance.AssertValid(item, "StreamResponse");
        Assert.IsFalse(_isEnded, "An event after the end: " + item);
        if (Events.Count == 0)
        {
            Assert.IsTrue(item.TryGetProperty("task", out _), "A stream begins with the task: " + item);
        }
        else
        {
            JsonElement task = Events[0].GetProperty("task");
            JsonElement update = item.TryGetProperty("statusUpdate", out JsonElement status) ? status : item.GetProperty("artifactUpdate");
            Assert.AreEqual(A2ATest.IdOf(task), update.GetProperty("taskId").GetString());
            Assert.AreEqual(A2ATest.ContextOf(task), update.GetProperty("contextId").GetString());
        }

        _isEnded = StateOf(item) is { } state && (TaskStates.IsTerminal(state) || state == TaskStates.InputRequired);
    }
}
