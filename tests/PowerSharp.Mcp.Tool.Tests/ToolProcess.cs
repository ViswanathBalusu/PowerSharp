// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Mcp.Tool.Tests;

/// <summary>
/// The program in a process of its own, as a client starts it, and a client on its standard input and output. The variable <c>POWERSHARP_MCP_BINARY</c> names another program to
/// test, such as the native one of <c>eng/McpBinaries.targets</c>; without it the assembly next to the tests runs.
/// </summary>
internal sealed class ToolProcess : IDisposable
{
    private const string BinaryVariable = "POWERSHARP_MCP_BINARY";

    private const string Meta =
        "\"_meta\":{\"io.modelcontextprotocol/protocolVersion\":\"2026-07-28\",\"io.modelcontextprotocol/clientInfo\":{\"name\":\"smoke\",\"version\":\"1\"},\"io.modelcontextprotocol/clientCapabilities\":{}}";

    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(60);

    private readonly Process _process;
    private readonly StringBuilder _error = new();
    private readonly SemaphoreSlim _errorLine = new(0);
    private int _id;

    internal ToolProcess(string workingDirectory, params string[] arguments)
        : this(workingDirectory, null, arguments)
    {
    }

    internal ToolProcess(string workingDirectory, IReadOnlyDictionary<string, string>? variables, params string[] arguments)
    {
        string? binary = Environment.GetEnvironmentVariable(BinaryVariable);
        var start = new ProcessStartInfo(string.IsNullOrEmpty(binary) ? Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet" : binary)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
            UseShellExecute = false,
        };
        if (string.IsNullOrEmpty(binary))
        {
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "PowerSharp.Mcp.Tool.dll"));
        }

        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach ((string name, string value) in variables ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        _process = Process.Start(start)!;
        _process.ErrorDataReceived += (_, line) =>
        {
            if (line.Data is { } text)
            {
                lock (_error)
                {
                    _ = _error.AppendLine(text);
                }

                _ = _errorLine.Release();
            }
        };
        _process.BeginErrorReadLine();
    }

    internal int Id => _process.Id;

    /// <summary>Gets what the program wrote to standard error so far.</summary>
    internal string Error
    {
        get
        {
            lock (_error)
            {
                return _error.ToString();
            }
        }
    }

    public void Dispose()
    {
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
        }

        _process.Dispose();
        _errorLine.Dispose();
    }

    /// <summary>Sends a request and gives its result. Each line of standard output has to be a message of the protocol.</summary>
    internal async Task<JsonElement> RequestAsync(string method, string parameters = "")
    {
        int id = ++_id;
        await _process.StandardInput.WriteAsync(
            string.Create(CultureInfo.InvariantCulture, $"{{\"jsonrpc\":\"2.0\",\"id\":{id},\"method\":\"{method}\",\"params\":{{{(parameters.Length == 0 ? string.Empty : parameters + ",")}{Meta}}}}}\n"));
        await _process.StandardInput.FlushAsync();
        while (true)
        {
            string line = await _process.StandardOutput.ReadLineAsync().WaitAsync(s_patience) ?? throw new InvalidOperationException("The program ended: " + Error);
            var message = JsonElement.Parse(line, new JsonDocumentOptions { MaxDepth = 1024 });
            Assert.AreEqual("2.0", message.GetProperty("jsonrpc").GetString());
            if (message.TryGetProperty("id", out JsonElement answered) && answered.GetInt32() == id)
            {
                return message.TryGetProperty("result", out JsonElement result) ? result : throw new InvalidOperationException(line);
            }
        }
    }

    /// <summary>Calls a tool.</summary>
    internal Task<JsonElement> CallAsync(string tool, string arguments = "{}")
    {
        return RequestAsync("tools/call", "\"name\":\"" + tool + "\",\"arguments\":" + arguments);
    }

    /// <summary>Calls a tool that must succeed and gives its structured content.</summary>
    internal async Task<JsonElement> UseAsync(string tool, string arguments = "{}")
    {
        JsonElement result = await CallAsync(tool, arguments);
        return result.TryGetProperty("isError", out JsonElement failed) && failed.GetBoolean() ? throw new InvalidOperationException(result.GetRawText()) : result.GetProperty("structuredContent");
    }

    /// <summary>Waits for a line of standard error that has a text.</summary>
    internal async Task<string> WaitForErrorAsync(string text)
    {
        while (true)
        {
            if (Error.Split('\n').FirstOrDefault(line => line.Contains(text, StringComparison.Ordinal)) is { } found)
            {
                return found.TrimEnd('\r');
            }

            Assert.IsTrue(await _errorLine.WaitAsync(s_patience), "Not on standard error: " + text);
        }
    }

    /// <summary>Closes standard input, waits for the end of the program and gives the exit code with the rest of standard output.</summary>
    internal async Task<(int ExitCode, string Output)> EndAsync(bool closeInput = true)
    {
        if (closeInput)
        {
            _process.StandardInput.Close();
        }

        string output = await _process.StandardOutput.ReadToEndAsync().WaitAsync(s_patience);
        await _process.WaitForExitAsync().WaitAsync(s_patience);
        return (_process.ExitCode, output);
    }
}
