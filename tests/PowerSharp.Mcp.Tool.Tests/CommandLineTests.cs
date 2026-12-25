// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tool.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-140")]
public sealed class CommandLineTests
{
    [TestMethod]
    public void Defaults_AreTheSafeOnes()
    {
        using var directory = new TestTempDirectory();
        using ToolServer server = Create(directory);
        Assert.IsNull(server.Http, "stdio is the default.");
        Assert.AreSequenceEqual([directory.Path], server.Roots);
        PowerSharpMcpServerOptions options = server.Server;
        Assert.IsNull(options.Tools.Approval);
        Assert.IsFalse(options.AllowOverwriteWithoutApproval);
        Assert.AreEqual(PowerSharpMcpServerOptions.Default.Session.Limits, options.Session.Limits);
        Assert.AreEqual(PowerSharpMcpServerOptions.Default.Session.MaxOpenDecks, options.Session.MaxOpenDecks);
        Assert.AreEqual(PowerSharpMcpServerOptions.Default.CallTimeout, options.CallTimeout);
        Assert.AreEqual(PowerSharpMcpServerOptions.Default.DeckIdleTimeout, options.DeckIdleTimeout);

        using ToolServer http = Create(directory, "--transport", "http", "--allow-root", ".");
        Assert.AreEqual(new IPEndPoint(IPAddress.Loopback, 8931), http.Http!.Endpoint);
        Assert.IsNull(http.Http.Authorization);
    }

    [TestMethod]
    public void EveryOption_ReachesTheServer()
    {
        using var directory = new TestTempDirectory();
        _ = Directory.CreateDirectory(directory.GetPath("a"));
        _ = Directory.CreateDirectory(directory.GetPath("b"));
        using ToolServer server = Create(
            directory,
            "--transport", "http", "--allow-root", "a", "--allow-root=b", "--bind", "localhost", "--port=9000", "--limits", "server", "--max-open-decks", "3", "--max-file-size", "20MB",
            "--max-render-pixels", "20000", "--max-result-tokens", "300", "--call-timeout", "120", "--idle-timeout", "10", "--approval", "deny", "--allow-overwrite", "--audit-log", "audit.jsonl");
        PowerSharpMcpServerOptions options = server.Server;
        Assert.AreSequenceEqual([directory.GetPath("a"), directory.GetPath("b")], options.AllowedRoots);
        Assert.AreEqual(new IPEndPoint(IPAddress.Loopback, 9000), server.Http!.Endpoint);
        Assert.AreEqual(ResourceLimits.Server.MaxSlides, options.Session.Limits.MaxSlides);
        Assert.AreEqual(3, options.Session.MaxOpenDecks);
        Assert.AreEqual(20L * 1024 * 1024, options.Session.Limits.MaxInputBytes);
        Assert.AreEqual(TimeSpan.FromMinutes(2), options.Session.Limits.MaxDuration);
        Assert.AreEqual(20_000, options.Tools.MaxRenderPixels);
        Assert.AreEqual(300, options.Tools.MaxResultTokens);
        Assert.AreEqual(TimeSpan.FromMinutes(2), options.CallTimeout);
        Assert.AreEqual(TimeSpan.FromSeconds(10), options.DeckIdleTimeout);
        Assert.IsTrue(options.AllowOverwriteWithoutApproval);
        Assert.IsNotNull(options.Tools.Approval);
        Assert.AreEqual(directory.GetPath("audit.jsonl"), options.Audit!.File);
        Assert.IsFalse(File.Exists(directory.GetPath("audit.jsonl")), "Checking opens nothing.");
    }

    [TestMethod]
    [DataRow("allow", false, "apply_operations", true)]
    [DataRow("deny", false, "apply_operations", false)]
    [DataRow("deny", false, "save_presentation", false)]
    [DataRow("deny", true, "save_presentation", true)]
    [DataRow("deny", true, "export_presentation", true)]
    [DataRow("deny", true, "apply_operations", false)]
    public async Task Approval_AnswersForThePersonWhoCannotBeAsked(string mode, bool overwrite, string tool, bool expected)
    {
        using var directory = new TestTempDirectory();
        using ToolServer server = Create(directory, overwrite ? ["--approval", mode, "--allow-overwrite"] : ["--approval", mode]);
        ApprovalDecision decision = await server.Server.Tools.Approval!.RequestApprovalAsync(new ApprovalRequest { Tool = tool, Summary = "x", Arguments = default }, CancellationToken.None);
        Assert.AreEqual(expected, decision.IsApproved);
    }

    [TestMethod]
    public void CommandLine_GoesBeforeTheFile_AndDirectoriesAddUp()
    {
        using var directory = new TestTempDirectory();
        _ = Directory.CreateDirectory(directory.GetPath("settings", "decks"));
        _ = Directory.CreateDirectory(directory.GetPath("more"));
        _ = directory.WriteAllText(
            "settings/mcp.json",
            """{"transport":"http","allowedRoots":["decks"],"approval":"deny","limits":{"openDecks":4,"callTimeoutSeconds":30},"http":{"port":7000,"path":"/slides","allowedOrigins":["https://app.example.com"]}}""");
        using ToolServer server = Create(directory, "--config", "settings/mcp.json", "--allow-root", "more", "--port", "7001", "--max-open-decks", "5", "--approval", "ask");
        Assert.AreSequenceEqual([directory.GetPath("settings", "decks"), directory.GetPath("more")], server.Roots);
        Assert.AreEqual(7001, server.Http!.Endpoint.Port);
        Assert.AreEqual("/slides", server.Http.Path);
        Assert.AreSequenceEqual(["https://app.example.com"], server.Http.AllowedOrigins);
        Assert.AreEqual(5, server.Server.Session.MaxOpenDecks);
        Assert.AreEqual(TimeSpan.FromSeconds(30), server.Server.CallTimeout);
        Assert.IsNull(server.Server.Tools.Approval);
    }

    [TestMethod]
    public void EmptyListOfDirectories_MeansNoFileAccess()
    {
        using var directory = new TestTempDirectory();
        _ = directory.WriteAllText("mcp.json", """{"allowedRoots":[]}""");
        using ToolServer stdio = Create(directory, "--config", "mcp.json");
        Assert.IsEmpty(stdio.Server.AllowedRoots);
        using ToolServer http = Create(directory, "--config", "mcp.json", "--transport", "http");
        Assert.IsEmpty(http.Server.AllowedRoots);
    }

    [TestMethod]
    [DataRow("nothing", new[] { "stray" })]
    [DataRow("--transport", new[] { "--transport", "sse" })]
    [DataRow("--transport", new[] { "--transport" })]
    [DataRow("needs a value", new[] { "--allow-root", "--print-config" })]
    [DataRow("needs a value", new[] { "--allow-root=" })]
    [DataRow("more than once", new[] { "--port=1", "--port=2" })]
    [DataRow("has no value", new[] { "--print-config=yes" })]
    [DataRow("--transport http", new[] { "--port", "9000" })]
    [DataRow("0 to 65535", new[] { "--transport", "http", "--allow-root", ".", "--port", "70000" })]
    [DataRow("--max-file-size", new[] { "--max-file-size", "12XB" })]
    [DataRow("--max-file-size", new[] { "--max-file-size", "99999999999GB" })]
    [DataRow("--call-timeout", new[] { "--call-timeout", "-1" })]
    [DataRow("--allow-root", new[] { "--transport", "http" })]
    [DataRow("does not exist", new[] { "--allow-root", "missing" })]
    [DataRow("root of a file system", new[] { "--allow-root", "/" })]
    [DataRow("IP address", new[] { "--transport", "http", "--allow-root", ".", "--bind", "slides.example.com" })]
    [DataRow("access tokens", new[] { "--transport", "http", "--allow-root", ".", "--bind", "0.0.0.0" })]
    [DataRow("access tokens", new[] { "--transport", "http", "--allow-root", ".", "--bind", "::" })]
    [DataRow("cannot be read", new[] { "--config", "missing.json" })]
    public async Task InvalidCommandLine_EndsWithAnErrorAndDoesNotServe(string expected, string[] args)
    {
        using var directory = new TestTempDirectory();
        (int exitCode, string output, string error) = await RunAsync(directory.Path, args);
        Assert.AreEqual(ToolApplication.Usage, exitCode);
        Assert.AreEqual(string.Empty, output);
        Assert.Contains(expected == "nothing" ? "does not know" : expected, error);
        Assert.DoesNotContain("stray", error);
    }

    [TestMethod]
    [DataRow("""{"transports":"http"}""", "/")]
    [DataRow("""{"http":{"autorization":{}}}""", "/http")]
    [DataRow("""{"limits":{"openDecks":0}}""", "/limits/openDecks")]
    [DataRow("""{"http":{"certificatePassword":"hunter2"}}""", "/http")]
    [DataRow("""{"http":{"authorization":{"resource":"https://a.example.com/mcp"}}}""", "/http/authorization")]
    [DataRow("""{"transport":"stdio","transport":"http"}""", "not valid JSON")]
    [DataRow("""{ "secret": hunter2 }""", "not valid JSON, line 1")]
    [DataRow("[]", "/")]
    public async Task InvalidFile_IsRefusedWithThePlaceAndWithoutItsContent(string content, string expected)
    {
        using var directory = new TestTempDirectory();
        _ = directory.WriteAllText("mcp.json", content);
        (int exitCode, _, string error) = await RunAsync(directory.Path, "--config", "mcp.json", "--print-config");
        Assert.AreEqual(ToolApplication.Usage, exitCode, error);
        Assert.Contains(expected, error);
        Assert.DoesNotContain("hunter2", error);
    }

    [TestMethod]
    public async Task RootOfTheFileSystem_IsNoDefaultDirectory()
    {
        (int exitCode, _, string error) = await RunAsync(Path.GetPathRoot(Path.GetTempPath())!);
        Assert.AreEqual(ToolApplication.Usage, exitCode);
        Assert.Contains("--allow-root", error);
    }

    [TestMethod]
    public void RemoteServer_NeedsTokensAndTls()
    {
        using var directory = new TestTempDirectory();
        string file = Fixtures.WriteRemoteConfiguration(directory, "s3cret-Pass", passwordFile: true);
        using (ToolServer server = Create(directory, "--config", file))
        {
            Assert.IsTrue(server.Http!.Certificate!.HasPrivateKey);
            Assert.AreEqual("https://slides.example.com/mcp", server.Http.Authorization!.Resource.AbsoluteUri);
        }

        string content = File.ReadAllText(file);
        _ = directory.WriteAllText("password.txt", "wrong");
        ToolException wrong = Assert.ThrowsExactly<ToolException>(() => Create(directory, "--config", file));
        Assert.Contains("password", wrong.Message);

        _ = directory.WriteAllText("password.txt", "s3cret-Pass");
        _ = directory.WriteAllText("server.json", content.Replace("\"certificate\":\"server.pfx\",", string.Empty, StringComparison.Ordinal));
        Assert.Contains("encrypted", Assert.ThrowsExactly<ToolException>(() => Create(directory, "--config", file)).Message);

        _ = directory.WriteAllText("server.json", content.Replace("keys.json", "missing.json", StringComparison.Ordinal));
        Assert.Contains("keys of the issuer", Assert.ThrowsExactly<ToolException>(() => Create(directory, "--config", file)).Message);

        _ = directory.WriteAllText("server.json", content.Replace("https://slides", "http://slides", StringComparison.Ordinal));
        Assert.Contains("https", Assert.ThrowsExactly<ToolException>(() => Create(directory, "--config", file)).Message);
    }

    [TestMethod]
    [Requirement("FR-AIS-122")]
    public async Task PrintConfig_IsAValidConfigurationThatMeansTheSame()
    {
        using var directory = new TestTempDirectory();
        string file = Fixtures.WriteRemoteConfiguration(directory, "s3cret-Pass", passwordFile: true);
        string[] args = ["--config", file, "--max-open-decks", "3", "--allow-overwrite", "--limits", "server"];
        (int exitCode, string output, string error) = await RunAsync(directory.Path, [.. args, "--print-config"]);
        Assert.AreEqual(ToolApplication.Success, exitCode, error);
        Assert.AreEqual(string.Empty, error);
        Assert.DoesNotContain("s3cret", output);

        var report = JsonElement.Parse(output);
        Assert.AreEqual(ToolApplication.Version, report.GetProperty("version").GetString());
        Assert.AreEqual("file", report.GetProperty("certificatePasswordFrom").GetString());
        JsonElement configuration = report.GetProperty("configuration");
        JsonSchemaValidationResult valid = JsonSchemaValidator.Create(ConfigurationFile.Schema()).Validate(configuration);
        Assert.IsTrue(valid.IsValid, string.Join("; ", valid.Violations));

        _ = directory.WriteAllText("printed.json", configuration.GetRawText());
        (_, string again, _) = await RunAsync(directory.Path, "--config", "printed.json", "--print-config");
        Assert.AreEqual(output, again);
    }

    [TestMethod]
    public async Task PrintConfig_ReportsWhatWeakensTheProtection()
    {
        using var directory = new TestTempDirectory();
        string home = Directory.CreateDirectory(directory.GetPath("home")).FullName;
        Assert.AreSequenceEqual(["acceptLegacyClients"], await WeakenedAsync(directory.Path, string.Empty));
        Assert.AreSequenceEqual(
            ["allowedRoots", "approval", "allowOverwrite", "acceptLegacyClients", "limits.preset", "http.authorization"],
            await WeakenedAsync(directory.Path, home, "--allow-root", ".", "--transport", "http", "--approval", "allow", "--allow-overwrite", "--limits", "trusted-desktop"));
        Assert.Contains("allowedRoots", await WeakenedAsync(home, home));
        Assert.DoesNotContain("allowedRoots", await WeakenedAsync(Directory.CreateDirectory(Path.Combine(home, "decks")).FullName, home), "A directory below the home directory is what a user should name.");
    }

    [TestMethod]
    public async Task HelpAndVersion_GoToStandardOutput()
    {
        (int exitCode, string help, string error) = await RunAsync(Path.GetTempPath(), "--help");
        Assert.AreEqual(ToolApplication.Success, exitCode);
        Assert.AreEqual(string.Empty, error);
        foreach (string option in new[] { "--transport", "--allow-root", "--bind", "--port", "--config", "--print-config", "--limits", "--approval", "--audit-log", "--version" })
        {
            Assert.Contains(option, help);
        }

        Assert.IsTrue(help.Split('\n').All(static line => line.TrimEnd('\r').Length <= 120), "The help fits into a wide terminal.");
        (exitCode, string version, _) = await RunAsync(Path.GetTempPath(), "--version");
        Assert.AreEqual(ToolApplication.Success, exitCode);
        Assert.AreEqual("powersharp-mcp " + ToolApplication.Version, version.Trim());
    }

    [TestMethod]
    public void Schema_InTheProgram_IsThePublishedOne()
    {
        JsonElement schema = ConfigurationFile.Schema();
        Assert.AreEqual("https://schemas.powersharp.dev/mcp/config/1.0/config.schema.json", schema.GetProperty("$id").GetString());
        AssertDescribed(schema, "/");
    }

    private static void AssertDescribed(JsonElement schema, string place)
    {
        Assert.IsTrue(schema.TryGetProperty("description", out _), "A setting has no description: " + place);
        if (schema.TryGetProperty("properties", out JsonElement properties))
        {
            Assert.IsFalse(schema.GetProperty("additionalProperties").GetBoolean(), "A misspelled setting must be an error: " + place);
            foreach (JsonProperty property in properties.EnumerateObject())
            {
                AssertDescribed(property.Value, place + property.Name + "/");
            }
        }
    }

    private static ToolServer Create(TestTempDirectory directory, params string[] args)
    {
        var host = new ToolHost(TextWriter.Null, TextWriter.Null, directory.Path, string.Empty, static _ => null);
        return ToolServer.Create(CommandLine.Parse(args).Read(directory.Path), host);
    }

    private static async Task<string[]> WeakenedAsync(string current, string home, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        int exitCode = await new ToolApplication(new ToolHost(output, error, current, home, static _ => null)).RunAsync([.. args, "--print-config"], CancellationToken.None);
        Assert.AreEqual(ToolApplication.Success, exitCode, error.ToString());
        return [.. JsonElement.Parse(output.ToString()).GetProperty("weakened").EnumerateArray().Select(static item => item.GetProperty("setting").GetString()!)];
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(string current, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        int exitCode = await new ToolApplication(new ToolHost(output, error, current, string.Empty, static _ => null)).RunAsync(args, CancellationToken.None);
        return (exitCode, output.ToString(), error.ToString());
    }
}
