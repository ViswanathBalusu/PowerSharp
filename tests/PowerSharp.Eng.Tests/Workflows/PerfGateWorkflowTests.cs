// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// T35.09.01, FR-NFR-070: the workflow <c>perf-pr</c> and <c>eng/ci/perf-gate.sh</c>, run here with a stand-in for <c>dotnet</c> that measures nothing: which steps run, in which order,
/// and which exit code comes out. Not on Windows, where <c>bash</c> may be the one of the Linux subsystem.
/// </summary>
[TestClass]
public sealed class PerfGateWorkflowTests
{
    // Logs each command with the checkout it ran in. GATE holds the exit codes of the calls of `gate`, one word per call.
    private const string Dotnet = """
        #!/usr/bin/env bash
        here="$(basename "$PWD")"
        if [ "$1" = build ]; then echo "$here build" >> "$STUB/log"; exit "${BUILD:-0}"; fi
        shift
        command="$1"
        case "$command" in
          select) cat "$STUB/selected" ;;
          run)
            ids=""; out=""
            while [ $# -gt 0 ]; do
              case "$1" in --filter) ids="$ids $2"; shift ;; --out) out="$2"; shift ;; esac
              shift
            done
            echo "$here run$ids" >> "$STUB/log"
            mkdir -p "$out"; echo '{}' > "$out/results.json"
            exit "${RUN:-0}" ;;
          gate)
            echo "$here gate $(basename "$(dirname "$2")") $(basename "$(dirname "$3")")" >> "$STUB/log"
            read -r code rest < "$STUB/gate"
            echo "$rest" > "$STUB/gate"
            while [ $# -gt 0 ]; do if [ "$1" = --regressions ]; then echo b > "$2"; fi; shift; done
            if [ "$code" = 1 ]; then echo '| b | Regression |'; fi
            exit "$code" ;;
        esac
        """;

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void NothingSelected_Passes_WithoutAMeasurement()
    {
        (int exitCode, string log, string summary) = Run(selected: "", gate: "");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual("change build\n", log);
        Assert.Contains("No benchmark runs the changed files", summary);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    [DataRow("0", 0)]
    [DataRow("2", 2, DisplayName = "a comparison that cannot be made is no pass")]
    public void WithoutARegression_OneMeasurementDecides(string gate, int expected)
    {
        (int exitCode, string log, _) = Run("a\nb\n", gate);

        Assert.AreEqual(expected, exitCode);
        Assert.AreEqual("change build\nbase build\nbase run a b\nchange run a b\nchange gate base change\n", log);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    [DataRow("1 0", 0)]
    [DataRow("1 1", 1)]
    public void ARegression_IsMeasuredAgainInTheOtherOrder_AndThatDecides(string gate, int expected)
    {
        (int exitCode, string log, string summary) = Run("a\nb\n", gate);

        Assert.AreEqual(expected, exitCode);
        Assert.EndsWith("change gate base change\nchange run b\nbase run b\nchange gate base-again change-again\n", log);
        Assert.Contains("# Second measurement, which decides", summary);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    [DataRow("RUN", "1", 1, DisplayName = "a run that reaches its deadline")]
    [DataRow("BUILD", "3", 3)]
    public void AStepThatFails_FailsTheGate(string variable, string value, int expected)
    {
        Assert.AreEqual(expected, Run("a\n", "0", (variable, value)).ExitCode);
    }

    [TestMethod]
    public void Workflow_PassesTheLint_AndRunsForEveryPullRequestAndItsLabels()
    {
        string workflow = File.ReadAllText(RepoPaths.Combine(".github", "workflows", "perf-pr.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);

        Assert.IsEmpty(WorkflowLint.CheckText(".github/workflows/perf-pr.yml", workflow));
        Assert.Contains("\n  pull_request:\n    types: [opened, synchronize, reopened, labeled, unlabeled]\n\n", workflow, "a filter by paths would leave a required check pending");
        Assert.Contains("bash eng/ci/perf-gate.sh ", workflow);
        Assert.Contains("args+=(--label perf-accepted)", workflow);
        Assert.Contains("POWERSHARP_BENCH_MACHINE: R2\n", workflow);
    }

    private static (int ExitCode, string Log, string Summary) Run(string selected, string gate, params (string Name, string Value)[] variables)
    {
        using TempFolder folder = new();
        string stub = folder.Write("bin/dotnet", Dotnet.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(stub, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        folder.Write("selected", selected);
        folder.Write("gate", gate + "\n");
        string changed = folder.Write("change/changed.txt", "src/A.cs\n");
        string change = Path.GetDirectoryName(changed)!;
        string root = Path.GetDirectoryName(change)!;
        Directory.CreateDirectory(Path.Combine(root, "base"));

        ProcessStartInfo start = new("bash", [RepoPaths.Combine("eng", "ci", "perf-gate.sh"), Path.Combine(root, "base"), changed])
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            WorkingDirectory = change,
        };
        start.Environment["PATH"] = Path.GetDirectoryName(stub) + ":" + start.Environment["PATH"];
        start.Environment["STUB"] = root;
        foreach ((string name, string value) in variables)
        {
            start.Environment[name] = value;
        }

        using Process process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        string summary = Path.Combine(change, "artifacts", "perf-gate", "summary.md");
        return (process.ExitCode, File.ReadAllText(Path.Combine(root, "log")), File.Exists(summary) ? File.ReadAllText(summary) : string.Empty);
    }
}
