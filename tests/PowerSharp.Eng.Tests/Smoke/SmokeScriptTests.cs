// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Smoke;

/// <summary>
/// The scripts that run a platform smoke host and judge its log (T02.05.02, T02.05.04, T02.05.05, T02.05.07): a scenario that did not pass, or did not run at all, must
/// never look like one that passed. The device and the WASI runtime are replaced by small scripts.
/// </summary>
[TestClass]
[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
public sealed class SmokeScriptTests
{
    private const string NotDone = "The log has no line SMOKE DONE PASS: the app did not start, or it ended early.";

    [TestMethod]
    [DataRow("SMOKE create PASS 12\nSMOKE DONE PASS\n", DisplayName = "plain lines")]
    [DataRow("start\r\n2026-12-25 10:00:00 app[3:4] SMOKE create PASS 12\r\nI/PowerSharp( 77): SMOKE DONE PASS\r\n", DisplayName = "lines of a device log")]
    public void Report_ScenarioPassed_ShowsItsLines(string log)
    {
        (ProcessResult result, string summary) = Report(log);

        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        Assert.AreEqual("### Smoke x\n\n```text\nSMOKE create PASS 12\nSMOKE DONE PASS\n```\n", summary);
    }

    [TestMethod]
    [DataRow("SMOKE create PASS 1\nSMOKE pdf FAIL 100% wrong\nSMOKE DONE FAIL\n", "SMOKE pdf FAIL 100%25 wrong", DisplayName = "a step failed")]
    [DataRow("SMOKE DONE PASS\nSMOKE xps FAIL no page\nSMOKE DONE FAIL\n", "SMOKE xps FAIL no page", DisplayName = "a later scenario failed")]
    [DataRow("SMOKE create PASS 1\n", NotDone, DisplayName = "the app died")]
    [DataRow("SMOKE DONE PASSED\nNOTSMOKE DONE PASS\n", NotDone, DisplayName = "other text")]
    [DataRow("", NotDone, DisplayName = "empty log")]
    [DataRow(null, NotDone, DisplayName = "no log")]
    public void Report_ScenarioNotPassed_FailsWithTheReason(string? log, string annotation)
    {
        (ProcessResult result, _) = Report(log);

        Assert.AreEqual(1, result.ExitCode, result.AllOutput);
        Assert.EndsWith($"::error title=Smoke x::{annotation}\n", result.StandardOutput);
    }

    [TestMethod]
    [DataRow("SMOKE create PASS 1\nSMOKE DONE PASS", "0", "", DisplayName = "done")]
    [DataRow("SMOKE create PASS 1", "1", "The app is not running any more.", DisplayName = "the app died")]
    [DataRow("SMOKE create PASS 1", "0", "The scenario was not done after 1 s.", DisplayName = "the app hangs")]
    public void Android_CopiesTheLogUntilTheScenarioEnds(string log, string pidofExitCode, string message)
    {
        using TempFolder folder = new();
        _ = folder.Write("device.txt", log + "\n");
        string adb = Script(folder, "adb", """
            echo "$*" >> "$FAKE/calls.txt"
            case "$*" in
              *pidof*) exit "$PIDOF" ;;
              *"-s PowerSharp:I"*) cat "$FAKE/device.txt" ;;
            esac
            """);
        Dictionary<string, string?> environment = new() { ["ADB"] = adb, ["FAKE"] = folder.Path, ["PIDOF"] = pidofExitCode, ["SMOKE_TIMEOUT"] = "1", ["SMOKE_POLL"] = "0.1" };

        ProcessResult result = ProcessRunner.Run("bash", [RepoPaths.Combine("eng", "ci", "android-smoke.sh"), "x.apk", "out/smoke.log"], folder.Path, environment, timeoutSeconds: 60);

        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        Assert.AreEqual(message, result.StandardOutput.Trim());
        Assert.AreEqual(log + "\n", File.ReadAllText(folder.Combine("out", "smoke.log")));
        Assert.StartsWith(
            "install -r x.apk\nlogcat -c\nshell am start -W -n org.powersharp.smoke/org.powersharp.smoke.MainActivity\nlogcat -d -v raw -s PowerSharp:I\n",
            File.ReadAllText(folder.Combine("calls.txt")));
    }

    /// <summary>The names in the script, in the project and in the attribute of the activity are the same.</summary>
    [TestMethod]
    public void Android_ScriptStartsTheActivityOfTheHost()
    {
        string script = File.ReadAllText(RepoPaths.Combine("eng", "ci", "android-smoke.sh"));
        string activity = File.ReadAllText(RepoPaths.Combine("tests", "PowerSharp.Smoke.Android", "MainActivity.cs"));
        string project = File.ReadAllText(RepoPaths.Combine("tests", "PowerSharp.Smoke.Android", "PowerSharp.Smoke.Android.csproj"));

        Assert.Contains("package=\"org.powersharp.smoke\"\n", script);
        Assert.Contains("<ApplicationId>org.powersharp.smoke</ApplicationId>", project);
        Assert.Contains("Name = \"org.powersharp.smoke.MainActivity\"", activity);
        Assert.Contains("LogTag = \"PowerSharp\"", activity);
    }

    [TestMethod]
    public void Wasi_OpensTheAppAndATemporaryDirectoryOnly_AndKeepsTheExitCode()
    {
        using TempFolder folder = new();
        _ = folder.Write("bin/net10.0/wasi-wasm/AppBundle/dotnet.wasm", string.Empty);
        string wasmtime = Script(folder, "wasmtime", "echo \"$(basename \"$PWD\"): $*\"\nexit 3");
        Dictionary<string, string?> environment = new() { ["WASMTIME"] = wasmtime, ["WASI_APP"] = folder.Combine("bin"), ["RUNNER_TEMP"] = folder.Path };

        ProcessResult result = ProcessRunner.Run("bash", [RepoPaths.Combine("eng", "ci", "wasi-smoke.sh"), "out/smoke.log"], folder.Path, environment, timeoutSeconds: 60);

        Assert.AreEqual(3, result.ExitCode, result.AllOutput);
        string log = File.ReadAllText(folder.Combine("out", "smoke.log"));
        Assert.StartsWith("AppBundle: run ", log);
        Assert.Contains(" --dir . --dir " + folder.Path + "/wasi.", log);
        Assert.EndsWith("::/tmp --env TMPDIR=/tmp -- dotnet.wasm PowerSharp.Smoke.Wasi /tmp\n", log);
    }

    private static (ProcessResult Result, string Summary) Report(string? log)
    {
        using TempFolder folder = new();
        string summary = folder.Write("summary.md", string.Empty);
        if (log is not null)
        {
            _ = folder.Write("smoke.log", log);
        }

        Dictionary<string, string?> environment = new() { ["GITHUB_STEP_SUMMARY"] = summary };
        ProcessResult result = ProcessRunner.Run("bash", [RepoPaths.Combine("eng", "ci", "smoke-report.sh"), "Smoke x", "smoke.log"], folder.Path, environment, timeoutSeconds: 60);
        return (result, File.ReadAllText(summary));
    }

    private static string Script(TempFolder folder, string name, string body)
    {
        string file = folder.Write(name, "#!/usr/bin/env bash\n" + body.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        return file;
    }
}
