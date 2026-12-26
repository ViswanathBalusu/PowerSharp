// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// T02.05.08, FR-PLT-055: the job <c>report-failures</c> of the scheduled workflows and its script <c>eng/ci/report-failures.sh</c>. It is a job of its own, so
/// that no job that builds or tests can write issues for it. The script runs against a <c>gh</c> that answers from files and writes down what it was told to do.
/// </summary>
[TestClass]
public sealed partial class ScheduledFailureWorkflowTests
{
    private const string Jobs = """
        {"jobs":[
          {"id":1,"name":"test (win-x86, core)","conclusion":"failure","html_url":"https://x/1","steps":[{"name":"Build","conclusion":"success"},{"name":"Test","conclusion":"failure"}]},
          {"id":2,"name":"test-musl (linux-musl-x64, core)","conclusion":"cancelled","html_url":"https://x/2","steps":[]},
          {"id":3,"name":"fuzz (pptx-reader)","conclusion":"failure","html_url":"https://x/3","steps":[]},
          {"id":4,"name":"fuzz (png)","conclusion":"failure","html_url":"https://x/4","steps":[]},
          {"id":5,"name":"performance / r1","conclusion":"failure","html_url":"https://x/5","steps":[]},
          {"id":6,"name":"veraPDF","conclusion":"success","html_url":"https://x/6"}]}
        """;

    private const string Gh = """
        #!/usr/bin/env bash
        if [ "$1" = api ]; then
          for argument in "$@"; do
            case "$argument" in
              *check-runs/1/annotations*) file=annotations.json ;;
              *annotations*) file=none.json ;;
              */jobs*) file=jobs.json ;;
            esac
          done
          while [ $# -gt 0 ]; do if [ "$1" = --jq ]; then query="$2"; fi; shift; done
          exec jq -c -r "$query" "$FAKE/$file"
        fi
        if [ "$1 $2" = "issue list" ]; then cat "$FAKE/issues.json"; exit; fi
        call="gh $1 $2"
        shift 2
        while [ $# -gt 0 ]; do
          case "$1" in
            --body-file) call="$call $(cat "$2")"; shift ;;
            --repo) shift ;;
            *) call="$call $1" ;;
          esac
          shift
        done
        printf '%s\n----\n' "$call" >> "$FAKE/calls.txt"
        """;

    [TestMethod]
    [DataRow("nightly.yml")]
    [DataRow("weekly.yml")]
    public void Workflow_PassesTheLint(string file)
    {
        Assert.IsEmpty(WorkflowLint.CheckText(".github/workflows/" + file, Read(file)));
    }

    [TestMethod]
    [DataRow("nightly.yml")]
    [DataRow("weekly.yml")]
    public void ReportFailures_WaitsForEveryOtherJob(string file)
    {
        string job = Job(file, "report-failures");

        string[] needs = Needs().Match(job).Groups[1].Value.Split(", ");

        CollectionAssert.AreEquivalent(JobNames(file).Where(static name => name != "report-failures").ToArray(), needs);
    }

    [TestMethod]
    [DataRow("nightly.yml")]
    [DataRow("weekly.yml")]
    public void ReportFailures_RunsForTheScheduleOnly_AndIsTheOnlyPlaceWithItsPermission(string file)
    {
        string job = Job(file, "report-failures");

        Assert.Contains("if: ${{ !cancelled() && github.event_name == 'schedule' && github.ref == format('refs/heads/{0}', github.event.repository.default_branch) }}\n", job);
        Assert.AreEqual(1, job.Split(": write\n").Length - 1);
        Assert.Contains("\n      issues: write\n", job);
        Assert.Contains("run: bash eng/ci/report-failures.sh .github/workflows/" + file + "\n", job);
        Assert.DoesNotContain("dotnet", job);
        Assert.DoesNotContain("pull_request", Read(file));
        Assert.DoesNotContain("\n  push:", Read(file));
    }

    /// <summary>The script finds the job of a leg by its name.</summary>
    [TestMethod]
    [DataRow("nightly.yml")]
    [DataRow("weekly.yml")]
    public void NoTwoJobs_HaveTheSameName(string file)
    {
        string[] names = [.. JobNames(file).Select(name => Expression().Replace(NameLine().Match(Job(file, name)).Groups[1].Value, "*"))];

        Assert.AreEqual(names.Length, names.Distinct(StringComparer.Ordinal).Count(), string.Join(", ", names));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_OpensUpdatesAndClosesOneIssueForEachJob()
    {
        string[] calls = Run(
            """{"test":{"result":"failure","outputs":{}},"test-musl":{"result":"cancelled"},"fuzz-pptx-reader":{"result":"failure"},"fuzz-imaging":{"result":"failure"},"performance":{"result":"failure"},"verapdf":{"result":"success"},"powerpoint":{"result":"skipped"},"dashboard":{"result":"success"}}""",
            """[{"number":7,"title":"[nightly] test failing"},{"number":8,"title":"[nightly] verapdf failing"},{"number":9,"title":"[nightly] powerpoint failing"}]""");

        Assert.HasCount(7, calls);
        Assert.StartsWith("gh issue comment 7 The job `test` of the workflow `nightly` failed: https://github.com/o/r/actions/runs/9\n\n- [test (win-x86, core)](https://x/1): failed in \"Test\"\n\nFirst failure:\n", calls[0]);
        Assert.StartsWith("gh label create ci-failure ", calls[1]);
        AssertOpened(calls[2], "test-musl", "- [test-musl (linux-musl-x64, core)](https://x/2): stopped, or out of time\n");
        AssertOpened(calls[3], "fuzz-pptx-reader", "- [fuzz (pptx-reader)](https://x/3): failed\n");
        AssertOpened(calls[4], "fuzz-imaging", "- [fuzz (png)](https://x/4): failed\n");
        AssertOpened(calls[5], "performance", "- [performance / r1](https://x/5): failed\n");
        Assert.StartsWith("gh issue close 8 --comment The job `verapdf` passes again: https://github.com/o/r/actions/runs/9", calls[6]);
    }

    /// <summary>The message of a test may have anything in it. It stays inside the code block, where it is no markup and mentions nobody.</summary>
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_PutsTheFirstErrorIntoACodeBlock()
    {
        string[] calls = Run("""{"test":{"result":"failure"}}""", "[]");

        Assert.Contains("\n````text\nfailed B (2ms)\n  Expected ``` @someone $(id) 100%.\n````\n", calls[1]);
        Assert.DoesNotContain("exit code", calls[1]);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Script_DoesNothing_WhenEveryJobPassesAndNoIssueIsOpen()
    {
        Assert.IsEmpty(Run("""{"test":{"result":"success"},"verapdf":{"result":"success"}}""", "[]"));
    }

    private static void AssertOpened(string call, string job, string legs)
    {
        Assert.StartsWith($"gh issue create --title [nightly] {job} failing --label ci-failure The job `{job}` of the workflow `nightly` failed: ", call);
        Assert.Contains("\n\n" + legs + "\nThe issue is closed when", call);
    }

    private static string[] Run(string needs, string openIssues)
    {
        using TempFolder folder = new();
        string gh = folder.Write("bin/gh", Gh.Replace("\r\n", "\n", StringComparison.Ordinal));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(gh, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        _ = folder.Write("jobs.json", Jobs);
        _ = folder.Write("none.json", "[]");
        _ = folder.Write("annotations.json", """[{"annotation_level":"failure","message":"Process completed with exit code 1."},{"annotation_level":"failure","message":"failed B (2ms)\n  Expected `````` @someone $(id) 100%."}]""");
        _ = folder.Write("issues.json", openIssues);
        string calls = folder.Write("calls.txt", string.Empty);

        Dictionary<string, string?> environment = new()
        {
            ["PATH"] = folder.Combine("bin") + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
            ["FAKE"] = folder.Path,
            ["NEEDS"] = needs,
            ["RUNNER_TEMP"] = folder.Path,
            ["GITHUB_REPOSITORY"] = "o/r",
            ["GITHUB_WORKFLOW"] = "nightly",
            ["GITHUB_RUN_ID"] = "9",
            ["GITHUB_RUN_ATTEMPT"] = "1",
            ["GITHUB_SERVER_URL"] = "https://github.com",
        };
        ProcessResult result = ProcessRunner.Run("bash", ["eng/ci/report-failures.sh", ".github/workflows/nightly.yml"], RepoPaths.Root, environment, timeoutSeconds: 60);
        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        return File.ReadAllText(calls).Split("\n----\n", StringSplitOptions.RemoveEmptyEntries);
    }

    private static string Read(string file)
    {
        return File.ReadAllText(RepoPaths.Combine(".github", "workflows", file)).Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static string[] JobNames(string file)
    {
        string text = Read(file);
        return [.. JobKey().Matches(text[text.IndexOf("\njobs:\n", StringComparison.Ordinal)..]).Select(static match => match.Groups[1].Value)];
    }

    // From the key of the job to the next key at the same depth.
    private static string Job(string file, string name)
    {
        string text = Read(file);
        int start = text.IndexOf($"\n  {name}:\n", StringComparison.Ordinal) + 1;
        Match next = JobKey().Match(text, start + name.Length + 3);
        return text[start..(next.Success ? next.Index : text.Length)];
    }

    [GeneratedRegex(@"^  ([A-Za-z0-9_-]+):$", RegexOptions.Multiline | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex JobKey();

    [GeneratedRegex(@"^    name: (.+)$", RegexOptions.Multiline | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex NameLine();

    [GeneratedRegex(@"^    needs: \[(.+)\]$", RegexOptions.Multiline | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Needs();

    [GeneratedRegex(@"\$\{\{[^}]*\}\}", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Expression();
}
