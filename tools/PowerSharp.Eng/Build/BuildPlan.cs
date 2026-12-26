// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace PowerSharp.Eng.Build;

// This file is the step plan of the local build entry point (T02.03.06, FR-PLT-028): tools/Build/Build.cs
// builds a BuildPlan from the command line and runs it; the CI workflow calls Build.cs, so a CI job and a
// local run cannot drift apart. The types are public because Build.cs, a file-based app, references this
// project through #:project and cannot see internals. Nothing here starts a process or touches the file
// system: the plan is data, which the unit tests snapshot, and Build.cs executes it.

/// <summary>The operating system of the machine that runs the build.</summary>
public enum BuildHostOs
{
    /// <summary>Windows.</summary>
    Windows,

    /// <summary>Linux (glibc or musl).</summary>
    Linux,

    /// <summary>macOS.</summary>
    MacOs,
}

/// <summary>Settings that decide the commands of a plan.</summary>
/// <param name="Rid">The runtime identifier of the AOT smoke app, for example <c>linux-x64</c>.</param>
/// <param name="Configuration">The build configuration, <c>Release</c> by default.</param>
/// <param name="Ci">True on CI (<c>CI=true</c>): locked restore, and every step gets <c>CI=true</c> in its environment.</param>
/// <param name="Coverage">True to collect Cobertura code coverage in the test step; CI always does.</param>
/// <param name="HostOs">The operating system the plan runs on.</param>
/// <param name="RunId">The CI run identifier (<c>GITHUB_RUN_ID</c>) that the CI test step stores in <c>outcomes.json</c>, or <see langword="null"/>.</param>
/// <param name="Commit">The commit (<c>GITHUB_SHA</c>) that the CI test step stores in <c>outcomes.json</c>, or <see langword="null"/>.</param>
/// <param name="Part">The part of the test projects that the test step runs (<see cref="BuildPlan.TestParts"/>), or <see langword="null"/> for all of them.</param>
public sealed record BuildOptions(string Rid, string Configuration, bool Ci, bool Coverage, BuildHostOs HostOs, string? RunId = null, string? Commit = null, string? Part = null)
{
    /// <summary>Whether the test step collects coverage.</summary>
    public bool CollectCoverage => Coverage || Ci;
}

/// <summary>One command of a plan.</summary>
/// <param name="Id">Stable identifier such as <c>restore</c> or <c>aot-publish</c>.</param>
/// <param name="Title">One line for the progress output.</param>
/// <param name="Executable"><c>dotnet</c>, or a path relative to the repository root that contains <c>/</c>.</param>
/// <param name="Arguments">The arguments, one list item per process argument (no quoting).</param>
/// <param name="Environment">Environment variables to set for the process.</param>
/// <param name="PathAdditions">Directories to append to <c>PATH</c> when they exist and are not on it yet.</param>
/// <param name="RequiredOutputLine">A line that the standard output must contain verbatim, or <see langword="null"/>.</param>
public sealed record BuildStep(
    string Id,
    string Title,
    string Executable,
    IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string> Environment,
    IReadOnlyList<string> PathAdditions,
    string? RequiredOutputLine)
{
    /// <summary>The command as one line, with arguments that need it in double quotes.</summary>
    public string CommandLine
    {
        get
        {
            StringBuilder builder = new(Executable);
            foreach (string argument in Arguments)
            {
                builder.Append(' ').Append(Quote(argument));
            }

            return builder.ToString();
        }
    }

    private static string Quote(string argument)
    {
        bool needsQuotes = argument.Length == 0 || argument.AsSpan().IndexOfAny(' ', '\t', '"') >= 0;
        return needsQuotes ? "\"" + argument.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"" : argument;
    }
}

/// <summary>A command word of <c>Build.cs</c>: the steps it runs, in order.</summary>
/// <param name="Name">The word typed on the command line.</param>
/// <param name="Summary">One line for the help text.</param>
/// <param name="StepIds">The identifiers of the steps, in the order they run.</param>
public sealed record BuildCommandInfo(string Name, string Summary, IReadOnlyList<string> StepIds);

/// <summary>An ordered list of steps for one command word, ready to be rendered or executed.</summary>
public sealed class BuildPlan
{
    /// <summary>The solution that restore, format, build, test and pack work on.</summary>
    public const string Solution = "PowerSharp.slnx";

    /// <summary>The NativeAOT smoke app project (T02.04.01).</summary>
    public const string SmokeProject = "tests/PowerSharp.Aot.Smoke";

    /// <summary>The folder of the TRX files, dumps and outcomes of the CI test step (<c>powersharp-flaky run --results</c>).</summary>
    public const string TestResultsFolder = "artifacts/test-results";

    /// <summary>The tests that are flaky and not part of the CI test step (FR-TST-461); the nightly job <c>quarantined-tests</c> runs them.</summary>
    public const string QuarantineFile = "tests/quarantine.json";

    /// <summary>
    /// The folder of the solution filters <c>&lt;part&gt;.slnf</c>. Each test project of the solution is in exactly one, so that the parts together are
    /// the whole test run (<c>TestPartsTests</c>). CI runs every part on a runner of its own: one runner needs too long for all of them.
    /// </summary>
    public const string TestPartsFolder = "eng/test-parts";

    /// <summary>The last line the smoke app prints when every step passed (TR-PLT-006).</summary>
    public const string SmokeDoneLine = "SMOKE DONE PASS";

    /// <summary>Directory whose <c>vswhere.exe</c> the NativeAOT linker of a Windows host needs on <c>PATH</c>.</summary>
    public const string VswhereDirectory = @"C:\Program Files (x86)\Microsoft Visual Studio\Installer";

    private static readonly string[] s_testParts = ["conformance", "core", "export", "fuzz", "rendering", "tools"];

    private static readonly string[] s_allSteps =
    [
        "restore",
        "build-generators",
        "format",
        "check-sources",
        "lint-workflows",
        "spec-validate",
        "backlog-validate",
        "build",
        "test",
        "audit-deps",
        "pack",
        "pack-again",
        "compare-packages",
        "verify-packages",
        "sbom",
        "verify-tools",
        "aot-restore",
        "aot-publish",
        "aot-run",
    ];

    private static readonly BuildCommandInfo[] s_commands =
    [
        new("restore", "restore the solution (locked mode when CI=true)", ["restore"]),
        new("format", "verify formatting, the source policy and the workflows (dotnet format, check-sources, lint-workflows)", ["restore", "build-generators", "format", "check-sources", "lint-workflows"]),
        new("build", "restore and build the solution", ["restore", "build"]),
        new("test", "restore, build and run every test project", ["restore", "build", "test"]),
        new("layering", "restore, build and run the architecture tests (layering, banned APIs)", ["restore", "build", "layering"]),
        new("spec", "validate docs/spec and docs/backlog", ["spec-validate", "backlog-validate"]),
        new("audit", "restore and audit the runtime dependency closure against the allow-list", ["restore", "audit-deps"]),
        new("pack", "restore, build and pack the packable projects into artifacts/packages, then verify their content", ["restore", "build", "pack", "verify-packages"]),
        new("package", "the CI pack job: pack twice and compare, verify the packages, validate the SBOMs, install the tools", ["restore", "build", "pack", "pack-again", "compare-packages", "verify-packages", "sbom", "verify-tools"]),
        new("aot", "publish the NativeAOT smoke app for --rid and run it (alias: smoke)", ["aot-restore", "aot-publish", "aot-run"]),
        new("all", "format, spec, build, test, audit, pack and the AOT smoke app: everything CI runs", s_allSteps),
    ];

    private BuildPlan(string command, BuildOptions options, IReadOnlyList<BuildStep> steps)
    {
        Command = command;
        Options = options;
        Steps = steps;
    }

    /// <summary>The names of the parts of the test run.</summary>
    public static IReadOnlyList<string> TestParts => s_testParts;

    /// <summary>The command words in help order.</summary>
    public static IReadOnlyList<BuildCommandInfo> Commands => s_commands;

    /// <summary>The canonical command word of the plan (<c>aot</c> for <c>smoke</c>).</summary>
    public string Command { get; }

    /// <summary>The options the plan was built with.</summary>
    public BuildOptions Options { get; }

    /// <summary>The steps in execution order.</summary>
    public IReadOnlyList<BuildStep> Steps { get; }

    /// <summary>Whether <paramref name="command"/> is a command word or an alias.</summary>
    public static bool IsCommand(string command)
    {
        return FindCommand(command) is not null;
    }

    /// <summary>Builds the plan of a command word.</summary>
    /// <exception cref="ArgumentException">The command word is unknown.</exception>
    public static BuildPlan Create(string command, BuildOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        BuildCommandInfo info = FindCommand(command) ?? throw new ArgumentException($"unknown build command '{command}'", nameof(command));
        Dictionary<string, BuildStep> catalogue = [];
        foreach (BuildStep step in CreateSteps(options))
        {
            catalogue.Add(step.Id, step);
        }

        List<BuildStep> steps = [];
        foreach (string id in info.StepIds)
        {
            steps.Add(catalogue[id]);
        }

        return new BuildPlan(info.Name, options, steps);
    }

    /// <summary>The plan as text: a header, then each step with its command, environment and expectations. This is the <c>--dry-run</c> output.</summary>
    public string Render()
    {
        StringBuilder builder = new();
        builder.Append("plan '").Append(Command).Append("': configuration ").Append(Options.Configuration)
            .Append(", rid ").Append(Options.Rid).Append(", ci ").Append(Options.Ci ? "yes" : "no").Append('\n');
        for (int i = 0; i < Steps.Count; i++)
        {
            BuildStep step = Steps[i];
            builder.Append(CultureInfo.InvariantCulture, $"{i + 1,2}. {step.Id}: {step.Title}\n");
            builder.Append("      ").Append(step.CommandLine).Append('\n');
            foreach (KeyValuePair<string, string> variable in step.Environment)
            {
                builder.Append("      env ").Append(variable.Key).Append('=').Append(variable.Value).Append('\n');
            }

            foreach (string directory in step.PathAdditions)
            {
                builder.Append("      path+ ").Append(directory).Append('\n');
            }

            if (step.RequiredOutputLine is not null)
            {
                builder.Append("      expect line: ").Append(step.RequiredOutputLine).Append('\n');
            }
        }

        return builder.ToString();
    }

    private static BuildCommandInfo? FindCommand(string command)
    {
        string name = string.Equals(command, "smoke", StringComparison.Ordinal) ? "aot" : command;
        foreach (BuildCommandInfo info in s_commands)
        {
            if (string.Equals(info.Name, name, StringComparison.Ordinal))
            {
                return info;
            }
        }

        return null;
    }

    private static List<BuildStep> CreateSteps(BuildOptions options)
    {
        string configuration = options.Configuration;
        string rid = options.Rid;
        bool windowsTarget = rid.StartsWith("win", StringComparison.Ordinal);
        string smokeOutput = "artifacts/aot/" + rid;
        string smokeExecutable = smokeOutput + "/PowerSharp.Aot.Smoke" + (windowsTarget ? ".exe" : string.Empty);
        IReadOnlyList<string> linkerPath = options.HostOs == BuildHostOs.Windows ? [VswhereDirectory] : [];

        List<string> restore = ["restore", Solution];
        // No "-r": it would set the runtime identifiers of every referenced project too, and a locked restore refuses that
        // (NU1004). The project lists the RIDs of all legs, so this restore has the assets that "publish -r" needs.
        List<string> aotRestore = ["restore", SmokeProject];
        if (options.Ci)
        {
            restore.Add("--locked-mode");
            aotRestore.Add("--locked-mode");
        }

        // On CI the test step is the retry wrapper powersharp-flaky (T36.12.01, FR-TST-460, FR-TST-463): it runs the same
        // `dotnet test` arguments (flaky adds the `test` word) into artifacts/test-results/attempt1, retries the failed tests once into attempt2, writes
        // outcomes.json and flaky.md, and fails only for a test that failed on both attempts. Locally the plain command runs.
        // A part builds only its test projects and what they refer to: the other half of the solution took minutes of every leg. The jobs `build` and
        // `layering` build all of it.
        string testSolution = options.Part is null ? Solution : TestPartsFolder + "/" + options.Part + ".slnf";
        List<string> test = ["test", "--solution", testSolution, "-c", configuration, "--no-build"];
        if (options.Ci)
        {
            // A runner has three or four processors, and one test project uses all of them. Two at a time only make each test slower,
            // until tests exceed their 10 seconds. The merged copies of the reports would be read by nobody.
            test.AddRange(["--max-parallel-test-modules", "1", "--no-artifact-post-processing"]);
        }

        if (options.CollectCoverage)
        {
            test.Add("-p:PowerSharpCoverage=true");
        }

        string projects = options.Part is null ? "every test project" : "the test projects of the part " + options.Part;
        string buildTitle = "build " + (options.Part is null ? "the solution" : projects) + " with warnings as errors";
        string testTitle = "run " + projects + " (TRX report, crash and hang dumps" + (options.CollectCoverage ? ", coverage" : string.Empty) + ")";
        if (options.Ci)
        {
            List<string> flaky = ["run", "--project", "tools/flaky", "-c", configuration, "--", "run", "--results", TestResultsFolder, "--summary", TestResultsFolder + "/flaky.md", "--quarantine", QuarantineFile];
            if (!string.IsNullOrEmpty(options.RunId))
            {
                flaky.AddRange(["--run-id", options.RunId]);
            }

            if (!string.IsNullOrEmpty(options.Commit))
            {
                flaky.AddRange(["--commit", options.Commit]);
            }

            flaky.Add("--");
            flaky.AddRange(test.Skip(1));
            test = flaky;
            testTitle = "run " + projects + ", retrying failed tests once (powersharp-flaky run: TRX report, crash and hang dumps, coverage)";
        }

        return
        [
            Step(options, "restore", "restore the solution" + (options.Ci ? " (locked)" : string.Empty), "dotnet", restore),
            // dotnet format loads the solution in the configuration Debug and builds nothing: without the generator the code that it makes for a sample would be missing (CS0103).
            Step(options, "build-generators", "build the source generators that dotnet format loads", "dotnet", ["build", "src/PowerSharp.Generators", "-c", "Debug", "--no-restore"]),
            Step(options, "format", "verify formatting (dotnet format)", "dotnet", ["format", Solution, "--verify-no-changes", "--no-restore", "--verbosity", "minimal"]),
            Step(options, "check-sources", "check unsafe code and OS branches (powersharp-eng check-sources)", "dotnet", EngineRun(configuration, "check-sources")),
            Step(options, "lint-workflows", "check the GitHub workflows for permissions and pinned actions (powersharp-eng lint-workflows)", "dotnet", EngineRun(configuration, "lint-workflows", ".github/workflows")),
            Step(options, "spec-validate", "validate the specification (powersharp-spec spec validate)", "dotnet", SpecRun(configuration, "spec", "validate")),
            Step(options, "backlog-validate", "validate the backlog (powersharp-spec backlog validate)", "dotnet", SpecRun(configuration, "backlog", "validate")),
            Step(options, "build", buildTitle, "dotnet", ["build", testSolution, "-c", configuration, "--no-restore", "-bl:artifacts/logs/build.binlog"]),
            Step(options, "test", testTitle, "dotnet", test),
            Step(options, "layering", "run the architecture tests", "dotnet", ["test", "--project", "tests/PowerSharp.Architecture.Tests", "-c", configuration, "--no-build"]),
            Step(options, "audit-deps", "audit the runtime dependency closure (powersharp-eng audit-deps)", "dotnet", EngineRun(configuration, "audit-deps")),
            Step(options, "pack", "pack the packable projects into artifacts/packages", "dotnet", ["pack", Solution, "-c", configuration, "--no-build", "-o", "artifacts/packages"]),
            Step(options, "pack-again", "pack a second time into artifacts/packages-again", "dotnet", ["pack", Solution, "-c", configuration, "--no-build", "-o", "artifacts/packages-again"]),
            Step(options, "compare-packages", "require identical package contents from both pack runs (powersharp-eng compare-packages)", "dotnet", EngineRun(configuration, "compare-packages", "artifacts/packages", "artifacts/packages-again")),
            Step(options, "sbom", "validate the SBOM of every package and derive CycloneDX (powersharp-eng sbom-convert)", "dotnet", EngineRun(configuration, "sbom-convert", "artifacts/packages", "--output", "artifacts/sbom", "--skip", "PowerSharp.SpecTool")),
            Step(options, "verify-tools", "install every packed .NET tool and run its --version (powersharp-eng verify-tools)", "dotnet", EngineRun(configuration, "verify-tools", "artifacts/packages")),
            Step(options, "verify-packages", "verify the package contents against eng/package-layouts.json (powersharp-eng verify-packages)", "dotnet", EngineRun(configuration, "verify-packages", "artifacts/packages")),
            Step(options, "aot-restore", "restore the AOT smoke app for every RID" + (options.Ci ? " (locked)" : string.Empty), "dotnet", aotRestore),
            Step(options, "aot-publish", "publish the AOT smoke app for " + rid, "dotnet", ["publish", SmokeProject, "-c", configuration, "-r", rid, "--no-restore", "-o", smokeOutput], linkerPath),
            Step(options, "aot-run", "run the AOT smoke app and require " + SmokeDoneLine, smokeExecutable, [], requiredOutputLine: SmokeDoneLine),
        ];
    }

    private static List<string> EngineRun(string configuration, params string[] arguments)
    {
        return ["run", "--project", "tools/PowerSharp.Eng", "-c", configuration, "--", .. arguments];
    }

    private static List<string> SpecRun(string configuration, params string[] arguments)
    {
        return ["run", "--project", "tools/PowerSharp.SpecTool", "-c", configuration, "--", .. arguments];
    }

    private static BuildStep Step(
        BuildOptions options,
        string id,
        string title,
        string executable,
        List<string> arguments,
        IReadOnlyList<string>? pathAdditions = null,
        string? requiredOutputLine = null)
    {
        SortedDictionary<string, string> environment = new(StringComparer.Ordinal);
        if (options.Ci)
        {
            environment["CI"] = "true";
        }

        return new BuildStep(id, title, executable, arguments, environment, pathAdditions ?? [], requiredOutputLine);
    }
}

/// <summary>The result of parsing the command line of <c>Build.cs</c>.</summary>
public sealed class BuildCommandLine
{
    private BuildCommandLine(string? command, BuildOptions? options, bool dryRun, bool help, string? error)
    {
        Command = command;
        Options = options;
        DryRun = dryRun;
        Help = help;
        Error = error;
    }

    /// <summary>The command word as typed (<c>smoke</c> stays <c>smoke</c>), or <see langword="null"/> for help and errors.</summary>
    public string? Command { get; }

    /// <summary>The options, or <see langword="null"/> for help and errors.</summary>
    public BuildOptions? Options { get; }

    /// <summary>True when the plan is printed and not run.</summary>
    public bool DryRun { get; }

    /// <summary>True when the help text was asked for.</summary>
    public bool Help { get; }

    /// <summary>The usage error, or <see langword="null"/>.</summary>
    public string? Error { get; }

    /// <summary>The help text.</summary>
    public static string Usage()
    {
        StringBuilder builder = new();
        builder.Append("usage: dotnet run tools/Build/Build.cs -- <command> [--rid <rid>] [--configuration <c>] [--part <part>] [--coverage] [--ci] [--dry-run]\n\n");
        builder.Append("commands:\n");
        foreach (BuildCommandInfo info in BuildPlan.Commands)
        {
            builder.Append("  ").Append(info.Name.PadRight(10)).Append(info.Summary).Append('\n');
        }

        builder.Append("  smoke     alias of aot\n\n");
        builder.Append("options:\n");
        builder.Append("  --rid <rid>            runtime identifier of the AOT smoke app (default: the host's)\n");
        builder.Append("  --configuration <c>    build configuration (default: Release); -c is the short form\n");
        builder.Append("  --part <part>          test only one part of the test projects: ").AppendJoin(", ", BuildPlan.TestParts).Append(" (default: all)\n");
        builder.Append("  --coverage             collect Cobertura code coverage in the test step (always on with --ci)\n");
        builder.Append("  --ci                   run as CI does: locked restore and CI=true (default: on when CI=true is set)\n");
        builder.Append("  --dry-run              print the plan and run nothing\n\n");
        builder.Append("exit codes: 0 success, 2 usage error, otherwise the exit code of the first failing step (1 when it has none)\n");
        return builder.ToString();
    }

    /// <summary>Parses the arguments that follow <c>--</c> on the command line.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="hostRid">The runtime identifier of this machine, the default of <c>--rid</c>.</param>
    /// <param name="hostOs">The operating system of this machine.</param>
    /// <param name="ciFromEnvironment">Whether <c>CI=true</c> is set in the environment.</param>
    /// <param name="runId">The run identifier of the CI system (<c>GITHUB_RUN_ID</c>), or <see langword="null"/>.</param>
    /// <param name="commit">The commit of the CI run (<c>GITHUB_SHA</c>), or <see langword="null"/>.</param>
    public static BuildCommandLine Parse(IReadOnlyList<string> args, string hostRid, BuildHostOs hostOs, bool ciFromEnvironment, string? runId = null, string? commit = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        string? command = null;
        string rid = hostRid;
        string configuration = "Release";
        bool ci = ciFromEnvironment;
        bool coverage = false;
        bool dryRun = false;
        string? part = null;

        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "help" or "--help" or "-h" or "-?":
                    return new BuildCommandLine(null, null, false, true, null);
                case "--dry-run":
                    dryRun = true;
                    break;
                case "--ci":
                    ci = true;
                    break;
                case "--coverage":
                    coverage = true;
                    break;
                case "--rid" or "--configuration" or "-c" or "--part":
                    if (i + 1 >= args.Count)
                    {
                        return Fail($"{arg} needs a value");
                    }

                    i++;
                    if (arg == "--rid")
                    {
                        rid = args[i];
                    }
                    else if (arg == "--part")
                    {
                        part = args[i];
                    }
                    else
                    {
                        configuration = args[i];
                    }

                    break;
                default:
                    if (arg.StartsWith('-'))
                    {
                        return Fail($"unknown option '{arg}'");
                    }

                    if (command is not null)
                    {
                        return Fail($"unexpected argument '{arg}' (the command is already '{command}')");
                    }

                    command = arg;
                    break;
            }
        }

        if (command is null)
        {
            return Fail("no command given");
        }

        if (!BuildPlan.IsCommand(command))
        {
            return Fail($"unknown command '{command}'");
        }

        if (!IsIdentifier(rid, '-', '.'))
        {
            return Fail($"'{rid}' is not a runtime identifier");
        }

        if (!IsIdentifier(configuration, '_'))
        {
            return Fail($"'{configuration}' is not a configuration name");
        }

        if (part is not null && !BuildPlan.TestParts.Contains(part, StringComparer.Ordinal))
        {
            return Fail($"'{part}' is not a part of the test run ({string.Join(", ", BuildPlan.TestParts)})");
        }

        return new BuildCommandLine(command, new BuildOptions(rid, configuration, ci, coverage, hostOs, runId, commit, part), dryRun, false, null);
    }

    private static BuildCommandLine Fail(string message)
    {
        return new BuildCommandLine(null, null, false, false, message);
    }

    private static bool IsIdentifier(string value, params char[] separators)
    {
        if (value.Length == 0)
        {
            return false;
        }

        foreach (char c in value)
        {
            bool ok = char.IsAsciiLetterOrDigit(c) || Array.IndexOf(separators, c) >= 0;
            if (!ok)
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>Facts about the machine that runs the build.</summary>
public static class BuildHost
{
    /// <summary>The operating system of this machine.</summary>
    public static BuildHostOs Os => OperatingSystem.IsWindows() ? BuildHostOs.Windows : OperatingSystem.IsMacOS() ? BuildHostOs.MacOs : BuildHostOs.Linux;

    /// <summary>The runtime identifier of this machine, portable form such as <c>win-x64</c>, <c>linux-arm64</c>, <c>linux-musl-x64</c> or <c>osx-arm64</c>.</summary>
    public static string DetectRid()
    {
        return RidFor(Os, RuntimeInformation.ProcessArchitecture, OperatingSystem.IsLinux() && File.Exists("/etc/alpine-release"));
    }

    /// <summary>Builds the portable runtime identifier from its parts.</summary>
    public static string RidFor(BuildHostOs os, Architecture architecture, bool musl)
    {
        string system = os switch
        {
            BuildHostOs.Windows => "win",
            BuildHostOs.MacOs => "osx",
            _ => musl ? "linux-musl" : "linux",
        };
        string arch = architecture.ToString().ToLowerInvariant();
        return system + "-" + arch;
    }
}
