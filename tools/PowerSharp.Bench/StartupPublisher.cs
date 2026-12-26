// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace PowerSharp.Bench;

/// <summary>
/// The start-up scenarios (FR-NFR-026, NFR-NFR-130 to NFR-NFR-133): publishes programs and times each in fresh processes, from the start of the
/// process to the point that counts. Four programs: benchmarks/PowerSharp.Startup as a JIT and as a NativeAOT app, which prints the marker line after its
/// first load or render; <c>powersharp-mcp</c> as a .NET tool and as its native binary, which answers <c>server/discover</c>; and <c>powersharp</c>
/// as a native binary, which converts a deck and ends.
/// </summary>
public static class StartupPublisher
{
    public const string Project = "benchmarks/PowerSharp.Startup/PowerSharp.Startup.csproj";

    private const string CliProject = "src/PowerSharp.Cli/PowerSharp.Cli.csproj";

    private const string McpProject = "src/PowerSharp.Mcp.Tool/PowerSharp.Mcp.Tool.csproj";

    /// <summary>MCP over standard input: one line for a message, and no handshake before the first request.</summary>
    private const string Discover =
        """{"jsonrpc":"2.0","id":1,"method":"server/discover","params":{"_meta":{"io.modelcontextprotocol/protocolVersion":"2026-07-28","io.modelcontextprotocol/clientInfo":{"name":"powersharp-bench","version":"1"},"io.modelcontextprotocol/clientCapabilities":{}}}}""" + "\n";

    /// <summary>What is measured, in the order of the report. The scenarios whose size class is not "none" need the deck of <c>--input</c>.</summary>
    public static IReadOnlyList<BenchmarkDescriptor> Scenarios { get; } =
    [
        Describe("startup.empty.jit", needsDeck: false),
        Describe("startup.create.jit", needsDeck: false),
        Describe("startup.load.jit", needsDeck: true, "NFR-NFR-130"),
        Describe("startup.render.jit", needsDeck: true),
        Describe("startup.empty.aot", needsDeck: false),
        Describe("startup.create.aot", needsDeck: false),
        Describe("startup.load.aot", needsDeck: true, "NFR-NFR-131"),
        Describe("startup.render.aot", needsDeck: true, "NFR-NFR-131"),
        Describe("startup.discover.jit", needsDeck: false, "NFR-NFR-132"),
        Describe("startup.discover.aot", needsDeck: false, "NFR-NFR-132"),
        Describe("startup.convert.aot", needsDeck: true, "NFR-NFR-133"),
    ];

    /// <summary>
    /// The arguments of <c>dotnet</c> that publish the program of <paramref name="project"/> for one RID. The RID reaches the restore of every library, which no
    /// committed lock file has, so the restore uses lock files under obj/ (PowerSharpSampleAot in Directory.Build.props).
    /// </summary>
    public static IReadOnlyList<string> PublishArguments(string project, string rid, bool nativeAot, string folder)
    {
        return
        [
            "publish", project, "-c", "Release", "-r", rid, "-o", folder,
            "-p:PowerSharpStartupAot=" + (nativeAot ? "true" : "false"), "-p:PowerSharpSampleAot=true",
        ];
    }

    /// <summary>Publishes, measures and writes <c>results.json</c> and <c>results.md</c> into <paramref name="outputFolder"/>. Returns 1 when a program could not be published.</summary>
    /// <param name="outputFolder">The folder of the results; the programs go below it.</param>
    /// <param name="input">A deck of size S. Without one only the scenarios that need no deck are measured.</param>
    /// <param name="samples">The processes for each scenario.</param>
    /// <param name="output">Receives the table of the results.</param>
    /// <param name="error">Receives what went wrong.</param>
    public static int Run(string outputFolder, string? input, int samples, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        string rid = RuntimeInformation.RuntimeIdentifier;
        string root = Path.GetFullPath(outputFolder);
        string app = Path.Combine(root, "app");
        string mcp = Path.Combine(root, "mcp");
        string cli = Path.Combine(root, "cli");
        IReadOnlyList<string>[] commands =
        [
            PublishArguments(Project, rid, nativeAot: false, Path.Combine(app, "jit")),
            PublishArguments(Project, rid, nativeAot: true, Path.Combine(app, "aot")),
            ["publish", McpProject, "-c", "Release", "-o", mcp],
            ["msbuild", McpProject, "-t:PublishMcpBinary", "-p:Configuration=Release", "-p:McpRuntimeIdentifier=" + rid],
            PublishArguments(CliProject, rid, nativeAot: true, cli),
        ];
        foreach (IReadOnlyList<string> command in commands)
        {
            using Process publish = Process.Start(new ProcessStartInfo("dotnet", command))!;
            publish.WaitForExit();
            if (publish.ExitCode != 0)
            {
                error.WriteLine("powersharp-bench: this command failed: dotnet " + string.Join(' ', command));
                return 1;
            }
        }

        string deck = input is null ? string.Empty : Path.GetFullPath(input);
        string deckSha256 = input is null ? string.Empty : Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(deck)));
        string suffix = OperatingSystem.IsWindows() ? ".exe" : string.Empty;
        string converted = Path.Combine(root, "startup.pdf");
        List<BenchmarkResult> results = [];
        foreach (BenchmarkDescriptor scenario in Scenarios.Where(scenario => input is not null || !NeedsDeck(scenario)))
        {
            string[] name = scenario.Id.Split('.');
            (string file, string[] arguments, ColdStop stop) = (name[1], name[2]) switch
            {
                ("discover", "jit") => ("dotnet", (string[])[Path.Combine(mcp, "PowerSharp.Mcp.Tool.dll"), "--allow-root", root], new ColdStop("{", Discover)),
                ("discover", _) => (Path.GetFullPath(Path.Combine("artifacts", "mcp-binaries", rid, "powersharp-mcp" + suffix)), ["--allow-root", root], new ColdStop("{", Discover)),
                ("convert", _) => (Path.Combine(cli, "PowerSharp.Cli" + suffix), ["convert", deck, "-o", converted], ColdStop.AtExit),
                (var action, var mode) => (Path.Combine(app, mode, "PowerSharp.Startup" + suffix), NeedsDeck(scenario) ? [action, deck] : [action], ColdStop.AtMarker),
            };

            IReadOnlyList<ColdSample> cold = ColdRunner.Run(
                () =>
                {
                    File.Delete(converted);
                    return new ProcessStartInfo(file, arguments);
                },
                samples,
                stop: stop);
            if (stop.Input is not null && cold.FirstOrDefault(static sample => !sample.MarkerText.Contains("\"result\"", StringComparison.Ordinal)) is { MarkerText: { } answer })
            {
                error.WriteLine("powersharp-bench: the server did not answer server/discover with a result: " + answer);
                return 1;
            }

            if (stop == ColdStop.AtExit && !File.Exists(converted))
            {
                error.WriteLine("powersharp-bench: powersharp convert wrote no file");
                return 1;
            }

            results.Add(Summarize(scenario with { InputSha256 = NeedsDeck(scenario) ? deckSha256 : string.Empty }, cold));
        }

        BenchmarkRun run = new(BenchmarkRun.CurrentSchemaVersion, results);
        ResultWriter.Write(run, root);
        output.Write(ResultWriter.ToMarkdown(run));
        return 0;
    }

    /// <summary>The result of a scenario: its times are those from the start of the process. Memory is not measured.</summary>
    public static BenchmarkResult Summarize(BenchmarkDescriptor scenario, IReadOnlyList<ColdSample> samples)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        ArgumentNullException.ThrowIfNull(samples);
        IReadOnlyList<ColdSample> timed = [.. samples.Select(static sample => new ColdSample(sample.StartToMarkerMs, sample.StartToMarkerMs.ToString("R", CultureInfo.InvariantCulture) + " 0"))];
        BenchmarkResult result = ColdRunner.Summarize(scenario, timed, EnvironmentProbe.Capture(), TimeProvider.System.GetUtcNow());
        return result with { Id = scenario.Id, Environment = result.Environment with { NativeAot = scenario.Id.EndsWith(".aot", StringComparison.Ordinal) } };
    }

    private static bool NeedsDeck(BenchmarkDescriptor scenario)
    {
        return scenario.SizeClass != "none";
    }

    private static BenchmarkDescriptor Describe(string id, bool needsDeck, params string[] budgets)
    {
        return new BenchmarkDescriptor(id, "startup", needsDeck ? "S" : "none", needsDeck ? "corpusgen/s-1.pptx" : "none", string.Empty, budgets);
    }
}
