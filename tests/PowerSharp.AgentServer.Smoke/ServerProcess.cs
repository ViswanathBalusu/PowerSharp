// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.AgentServer.Smoke;

/// <summary>The published executable, on a free port of the loopback address and with a data directory of its own.</summary>
internal sealed class ServerProcess : IDisposable
{
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    private const string Prefix = "POWERSHARP_AGENT_SERVER_";
    private const string TokenMark = "/#token=";

    private readonly Process _process;
    private readonly StringBuilder _output = new();
    private readonly TaskCompletionSource<string> _announced = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal ServerProcess(string executable, string dataRoot, string modelAddress)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(executable)! };

        // Settings of the machine that runs the test must not change it.
        foreach (string name in start.Environment.Keys.Where(static name => name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            _ = start.Environment.Remove(name);
        }

        start.Environment[Prefix + "Urls"] = "http://127.0.0.1:0";
        start.Environment[Prefix + "DataRoot"] = dataRoot;
        start.Environment[Prefix + "Model__Address"] = modelAddress;
        start.Environment[Prefix + "Model__Name"] = "smoke-model";
        start.Environment[Prefix + "Model__Key"] = "no-key-for-the-stub";
        _process = new Process { StartInfo = start };
        _process.OutputDataReceived += (_, line) => Take(line.Data);
        _process.ErrorDataReceived += (_, line) => Take(line.Data);
    }

    /// <summary>Starts the server and waits until it says where it is.</summary>
    /// <returns>Its address and the token of the only person it knows.</returns>
    internal (Uri Address, string Token) Start()
    {
        SmokeFailureException.ThrowUnless(_process.Start(), "the server did not start");
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();
        Task ended = _process.WaitForExitAsync();
        int first = Task.WaitAny([_announced.Task, ended], Patience);
        SmokeFailureException.ThrowUnless(first == 0, (first < 0 ? "the server did not say where it is: " : "the server ended: ") + Log());
        string line = _announced.Task.Result;
        int mark = line.IndexOf(TokenMark, StringComparison.Ordinal);
        return (new Uri(line["Open ".Length..mark]), line[(mark + TokenMark.Length)..]);
    }

    /// <summary>Gets what the server wrote, in one line and without the token.</summary>
    internal string Log()
    {
        lock (_output)
        {
            return _output.ToString();
        }
    }

    public void Dispose()
    {
        try
        {
            _process.Kill();
            _ = _process.WaitForExit(Patience);
        }
        catch (InvalidOperationException)
        {
            // It never started, or it has ended.
        }

        _process.Dispose();
    }

    private void Take(string? line)
    {
        if (line is null)
        {
            return;
        }

        if (line.StartsWith("Open ", StringComparison.Ordinal) && line.Contains(TokenMark, StringComparison.Ordinal))
        {
            _ = _announced.TrySetResult(line);
            return;
        }

        lock (_output)
        {
            _ = _output.Append(line).Append(" | ");
        }
    }
}
