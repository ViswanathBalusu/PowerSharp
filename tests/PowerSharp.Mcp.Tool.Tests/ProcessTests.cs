// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tool.Tests;

/// <summary>The built program from end to end (FR-AIS-140, FR-AIS-120, FR-PLT-063).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-AIS-140")]
[Requirement("FR-AIS-120")]
public sealed class ProcessTests
{
    private static readonly JsonSerializerOptions s_readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // The program starts, builds, saves, exports and describes with nothing compiled yet: more than three seconds on a fast computer, all of them the JIT compiler and the start of the library.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public async Task Stdio_DiscoverListAndCall_WorkAndTheProgramEndsWithItsInput()
    {
        using var directory = new TestTempDirectory();
        using var tool = new ToolProcess(directory.Path, "--transport", "stdio", "--allow-root", directory.Path);

        JsonElement discovered = await tool.RequestAsync("server/discover");
        Assert.IsTrue(discovered.GetProperty("supportedVersions").EnumerateArray().Any(static version => version.GetString() == "2026-07-28"), discovered.GetRawText());
        string[] names = [.. (await tool.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray().Select(static item => item.GetProperty("name").GetString()!)];
        Assert.Contains("describe_presentation", names);
        Assert.Contains("apply_operations", names);

        _ = await tool.UseAsync("build_from_outline", """{"outline":{"title":"Plan","slides":[{"kind":"title","title":"Grüße"},{"kind":"bullets","title":"Two","bullets":[{"text":"Grow"}]}]}}""");
        JsonElement saved = await tool.UseAsync("save_presentation", """{"path":"plan.pptx"}""");
        Assert.IsTrue(File.Exists(Path.Combine(directory.Path, "plan.pptx")), saved.GetRawText());
        _ = await tool.UseAsync("export_presentation", """{"format":"pdf","output":{"target":"plan.pdf"}}""");
        Assert.IsTrue(File.ReadAllBytes(Path.Combine(directory.Path, "plan.pdf")).AsSpan().StartsWith("%PDF"u8));
        JsonElement view = await tool.UseAsync("describe_presentation", """{"detail":"content"}""");
        Assert.Contains("Grüße", JsonSerializer.Serialize(view, s_readable));

        (int exitCode, string rest) = await tool.EndAsync();
        Assert.AreEqual(ToolApplication.Success, exitCode);
        Assert.AreEqual(string.Empty, rest, "Only messages of the protocol go to standard output.");
        Assert.AreEqual(string.Empty, tool.Error);
    }

    [TestMethod]
    [Requirement("FR-DIA-132")]
    [DataRow(null, "untrusted")]
    [DataRow("untrusted", "untrusted")]
    [DataRow("server", "server")]
    [DataRow("trusted-desktop", "trusted-desktop")]
    public async Task Stdio_LimitsOption_IsNamedInTheServerInfo(string? option, string preset)
    {
        using var directory = new TestTempDirectory();
        using var tool = new ToolProcess(directory.Path, ["--allow-root", directory.Path, .. option is null ? Array.Empty<string>() : ["--limits", option]]);
        JsonElement discovered = await tool.RequestAsync("server/discover");
        string? description = discovered.GetProperty("_meta").GetProperty("io.modelcontextprotocol/serverInfo").GetProperty("description").GetString();
        Assert.AreEqual("Limits for the content of files: " + preset + ".", description);
        Assert.AreEqual(ToolApplication.Success, (await tool.EndAsync()).ExitCode);
    }

    [TestMethod]
    public async Task Stdio_WithoutOptions_UsesTheCurrentDirectoryAndNothingElse()
    {
        using var directory = new TestTempDirectory();
        string inner = Directory.CreateDirectory(directory.GetPath("inner")).FullName;
        using var tool = new ToolProcess(inner);
        _ = await tool.UseAsync("create_presentation");
        _ = await tool.UseAsync("save_presentation", """{"path":"deck.pptx"}""");
        Assert.IsTrue(File.Exists(Path.Combine(inner, "deck.pptx")));
        JsonElement refused = await tool.CallAsync("save_presentation", """{"path":"../deck.pptx"}""");
        Assert.IsTrue(refused.GetProperty("isError").GetBoolean());
        Assert.IsFalse(File.Exists(directory.GetPath("deck.pptx")));
        Assert.AreEqual(ToolApplication.Success, (await tool.EndAsync()).ExitCode);
    }

    [TestMethod]
    public async Task Http_OnAFreePort_AnswersAndEndsWithTheSignal()
    {
        using var directory = new TestTempDirectory();
        using var tool = new ToolProcess(directory.Path, "--transport=http", "--port=0", "--allow-root=" + directory.Path);
        string line = await tool.WaitForErrorAsync("listening on ");
        var address = new Uri(line[(line.IndexOf("listening on ", StringComparison.Ordinal) + "listening on ".Length)..]);
        Assert.IsTrue(address.IsLoopback);
        Assert.Contains("http.authorization", tool.Error, "Whoever starts it hears that there is no authorization.");

        using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false });
        const string Body =
            """{"jsonrpc":"2.0","id":1,"method":"server/discover","params":{"_meta":{"io.modelcontextprotocol/protocolVersion":"2026-07-28","io.modelcontextprotocol/clientInfo":{"name":"t","version":"1"},"io.modelcontextprotocol/clientCapabilities":{}}}}""";
        using var request = new HttpRequestMessage(HttpMethod.Post, address) { Content = new StringContent(Body, Encoding.UTF8, "application/json") };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        request.Headers.Add("MCP-Protocol-Version", "2026-07-28");
        request.Headers.Add("Mcp-Method", "server/discover");
        using HttpResponseMessage response = await client.SendAsync(request);
        string answer = await response.Content.ReadAsStringAsync();
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, answer);
        Assert.Contains("supportedVersions", answer);

        if (OperatingSystem.IsWindows())
        {
            return;
        }

        await SignalAsync("TERM", tool.Id);
        (int exitCode, string output) = await tool.EndAsync(closeInput: false);
        Assert.AreEqual(ToolApplication.Success, exitCode, tool.Error);
        Assert.AreEqual(string.Empty, output);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public async Task Stdio_Signal_EndsTheProgramWhileItWaitsForInput()
    {
        using var directory = new TestTempDirectory();
        using var tool = new ToolProcess(directory.Path);
        _ = await tool.RequestAsync("server/discover");
        await SignalAsync("INT", tool.Id);
        Assert.AreEqual(ToolApplication.Success, (await tool.EndAsync(closeInput: false)).ExitCode, tool.Error);
    }

    [TestMethod]
    public async Task Start_WithAnUnknownOption_SaysSoOnStandardErrorOnly()
    {
        using var directory = new TestTempDirectory();
        using var tool = new ToolProcess(directory.Path, "--password=hunter2");
        (int exitCode, string output) = await tool.EndAsync();
        Assert.AreEqual(ToolApplication.Usage, exitCode);
        Assert.AreEqual(string.Empty, output);
        Assert.Contains("--help", tool.Error);
        Assert.DoesNotContain("hunter2", tool.Error);
    }

    [TestMethod]
    public async Task PrintConfig_WithAPasswordInTheEnvironment_NeverShowsIt()
    {
        using var directory = new TestTempDirectory();
        string config = Fixtures.WriteRemoteConfiguration(directory, "s3cret-Pass", passwordFile: false);
        using var tool = new ToolProcess(directory.Path, new Dictionary<string, string> { [ToolServer.PasswordVariable] = "s3cret-Pass" }, "--config", config, "--print-config");
        (int exitCode, string output) = await tool.EndAsync();
        Assert.AreEqual(ToolApplication.Success, exitCode, tool.Error);
        Assert.AreEqual("environment", JsonElement.Parse(output).GetProperty("certificatePasswordFrom").GetString());
        Assert.DoesNotContain("s3cret", output + tool.Error);
    }

    private static async Task SignalAsync(string signal, int process)
    {
        using Process kill = Process.Start(new ProcessStartInfo("/bin/kill", ["-" + signal, process.ToString(CultureInfo.InvariantCulture)]))!;
        await kill.WaitForExitAsync();
        Assert.AreEqual(0, kill.ExitCode);
    }
}
