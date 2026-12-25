// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Mcp.Smoke;

/// <summary>Starts a published <c>powersharp-mcp</c> and checks its answers to <c>server/discover</c> and <c>tools/list</c> (T02.04.07, FR-PLT-063).</summary>
internal static class BinarySmoke
{
    private const string ServerName = "powersharp";

    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(60);

    /// <summary>Runs the steps.</summary>
    /// <param name="binary">The path of the binary.</param>
    /// <returns>0 when every step passed, 1 when one failed, 2 when there is no such file.</returns>
    internal static int Run(string binary)
    {
        if (!File.Exists(binary))
        {
            Console.Error.WriteLine("usage: PowerSharp.Mcp.Smoke --binary <path of the published powersharp-mcp>");
            return 2;
        }

        DirectoryInfo folder = Directory.CreateTempSubdirectory("powersharp-mcp-smoke-");
        try
        {
            using Process server = Start(Path.GetFullPath(binary), folder.FullName);
            try
            {
                // Read all the time, because a server whose error output is full would stop.
                Task<string> log = server.StandardError.ReadToEndAsync();
                using var client = new StdioMcpClient(server.StandardInput.BaseStream, server.StandardOutput.BaseStream, s_patience);
                bool passed = new SmokeScenario(
                [
                    new SmokeStep("mcp-discover", _ => CheckServer(Wait(client.RequestAsync("server/discover")))),
                    new SmokeStep("mcp-tools", host =>
                    {
                        List<string> tools = Tools(client);
                        host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{tools.Count} tools"));
                        CheckTools(tools);
                    }),
                    new SmokeStep("mcp-end", _ =>
                    {
                        string rest = Wait(client.EndAsync());
                        SmokeFailureException.ThrowUnless(server.WaitForExit(s_patience), "the server did not end with its input");
                        SmokeFailureException.ThrowUnless(rest.Length == 0, "the server wrote more than its answers: " + rest);
                        SmokeFailureException.ThrowUnless(server.ExitCode == 0, "the exit code is " + server.ExitCode.ToString(CultureInfo.InvariantCulture));
                    }),
                ]).Run(new ConsoleHost(folder.FullName));
                if (!passed)
                {
                    Stop(server);
                    Console.Error.WriteLine("The server wrote: " + Wait(log));
                }

                return passed ? 0 : 1;
            }
            finally
            {
                Stop(server);
            }
        }
        finally
        {
            try
            {
                folder.Delete(recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A leftover temporary directory must not change the result of the run.
            }
        }
    }

    /// <summary>Checks the result of <c>server/discover</c>: the revision and the name of the server.</summary>
    internal static void CheckServer(JsonElement discovered)
    {
        SmokeFailureException.ThrowUnless(
            discovered.GetProperty("supportedVersions").EnumerateArray().Any(static version => version.GetString() == StdioMcpClient.Revision),
            "the server does not support revision " + StdioMcpClient.Revision + ": " + discovered.GetRawText());
        string? name = discovered.GetProperty("_meta").GetProperty("io.modelcontextprotocol/serverInfo").GetProperty("name").GetString();
        SmokeFailureException.ThrowUnless(name == ServerName, "the name of the server is '" + name + "'");
    }

    /// <summary>Checks that the tools which every client needs are among the ones listed.</summary>
    internal static void CheckTools(IReadOnlyCollection<string> tools)
    {
        foreach (string tool in (string[])["describe_presentation", "apply_operations"])
        {
            SmokeFailureException.ThrowUnless(tools.Contains(tool), tool + " is not among the tools: " + string.Join(", ", tools));
        }
    }

    /// <summary>Gets the names of the tools, from every page of the list.</summary>
    internal static List<string> Tools(StdioMcpClient client)
    {
        List<string> names = [];
        string parameters = string.Empty;
        while (true)
        {
            JsonElement page = Wait(client.RequestAsync("tools/list", parameters));
            names.AddRange(page.GetProperty("tools").EnumerateArray().Select(static tool => tool.GetProperty("name").GetString()!));
            if (!page.TryGetProperty("nextCursor", out JsonElement cursor) || cursor.ValueKind == JsonValueKind.Null)
            {
                return names;
            }

            parameters = "\"cursor\":" + cursor.GetRawText();
        }
    }

    private static Process Start(string binary, string root)
    {
        return Process.Start(new ProcessStartInfo(binary, ["--allow-root", root])
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
    }

    private static void Stop(Process server)
    {
        if (!server.HasExited)
        {
            server.Kill(entireProcessTree: true);
            _ = server.WaitForExit(s_patience);
        }
    }

    // The steps of a scenario are synchronous.
    private static T Wait<T>(Task<T> task)
    {
        return task.GetAwaiter().GetResult();
    }

    private sealed class ConsoleHost(string temporaryDirectory) : ISmokeHost
    {
        public string TemporaryDirectory => temporaryDirectory;

        public void WriteLine(string line)
        {
            Console.Out.WriteLine(line);
            Console.Out.Flush();
        }

        public Stream OpenAsset(string name)
        {
            throw new FileNotFoundException("The scenario has no files.", name);
        }
    }
}
