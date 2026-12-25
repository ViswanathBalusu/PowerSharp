// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// <c>eng/ci/annotate.sh</c>, which the steps of the workflows run their commands with: it must never hide a failure, and it repeats the error lines as an
/// annotation. Not on Windows, where <c>bash</c> may be the one of the Linux subsystem; the workflows use the one of Git there.
/// </summary>
[TestClass]
[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
public sealed class AnnotateScriptTests
{
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(101)]
    public void TheExitCodeOfTheCommand_IsTheOneOfTheScript(int code)
    {
        (int exitCode, string output, _) = Run("echo hello; exit " + code);

        Assert.AreEqual(code, exitCode);
        Assert.StartsWith("hello\n", output);
        Assert.AreEqual(code != 0, output.Contains("::error", StringComparison.Ordinal));
    }

    [TestMethod]
    public void AFailure_RepeatsTheErrorLines_WithoutColors_Once_AndInTheSummary()
    {
        const string Script = """
            echo building
            printf '\033[31merror[E0425]\033[0m: cannot find `x`\n  --> src/lib.rs:3:5\n   |\n'
            printf 'a.csproj : error NU1004: 100%% wrong\r\na.csproj : error NU1004: 100%% wrong\r\n'
            exit 1
            """;

        (_, string output, string summary) = Run(Script);

        Assert.EndsWith("::error title=Exit code 1::error[E0425]: cannot find `x`%0A  --> src/lib.rs:3:5%0Aa.csproj : error NU1004: 100%25 wrong\n", output);
        Assert.Contains("error[E0425]: cannot find `x`\n  --> src/lib.rs:3:5\na.csproj : error NU1004: 100% wrong\n", summary);
    }

    [TestMethod]
    public void AFailedTest_IsShownWithItsMessage()
    {
        (_, string output, _) = Run("printf 'passed A (1ms)\\nfailed B (2ms)\\n  Expected 3.\\n  Actual 4.\\n\\n  at B() in B.cs:3\\n  at x\\nTest run summary: Failed!\\n'; exit 2");

        Assert.EndsWith("::error title=Exit code 2::failed B (2ms)%0A  Expected 3.%0A  Actual 4.%0A  at B() in B.cs:3%0A  at x\n", output);
    }

    [TestMethod]
    public void AFailedSample_IsShownWithTheLinesThatDiffer()
    {
        (_, string output, _) = Run("printf 'PASS A\\nFAIL (output differs) B\\n    --- B.expected.txt\\n    -one\\n    +two\\nPASS C\\n    of C\\n'; exit 1");

        Assert.EndsWith("::error title=Exit code 1::FAIL (output differs) B%0A    --- B.expected.txt%0A    -one%0A    +two\n", output);
    }

    [TestMethod]
    public void AFailureWithoutErrorLines_ShowsTheEndOfTheOutput()
    {
        (_, string output, _) = Run("seq 1 40; exit 3");

        Assert.EndsWith("::error title=Exit code 3::" + string.Join("%0A", Enumerable.Range(16, 25)) + "\n", output);
    }

    [TestMethod]
    public void AReportOfASanitizer_IsShownWithItsProgramAndPlaces_WithoutTheStandardLibrary()
    {
        const string Script = """
            cat <<'END'
                 Running unittests src/lib.rs (target/a)
            test error::tests::passes ... ok
                 Running tests/conformance.rs (target/b)
            test conformance ... ok

            =================================================================
            ==42==ERROR: LeakSanitizer: detected memory leaks

            Direct leak of 512 byte(s) in 1 object(s) allocated from:
                #0 0x5581a0 in malloc /rustc/llvm/compiler-rt/lib/asan/asan_malloc_linux.cpp:67:3
                #1 0x5581b0 in alloc::alloc::alloc::h0123456789abcdef /rust/library/alloc/src/alloc.rs:95:9
                #2 0x5581c0 in render::create::hfedcba9876543210 /work/repo/native/handles.rs:80:5 (BuildId: 0123abcd)

            Indirect leak of 8 byte(s) in 1 object(s) allocated from:
                #0 0x5581b0 in alloc::alloc::alloc::h0123456789abcdef /rust/library/alloc/src/alloc.rs:95:9

            SUMMARY: AddressSanitizer: 520 byte(s) leaked in 2 allocation(s).
            error: test failed, to rerun pass `--test conformance`
            END
            exit 101
            """;
        const string Report = """
            Running tests/conformance.rs (target/b)
            ==42==ERROR: LeakSanitizer: detected memory leaks
            Direct leak of 512 byte(s) in 1 object(s) allocated from:
                #2 render::create native/handles.rs:80:5
            Indirect leak of 8 byte(s) in 1 object(s) allocated from:
                #0 alloc::alloc::alloc /rust/library/alloc/src/alloc.rs:95:9
            SUMMARY: AddressSanitizer: 520 byte(s) leaked in 2 allocation(s).
            """;

        (int exitCode, string output, string summary) = Run(Script);

        Assert.AreEqual(101, exitCode);
        Assert.EndsWith(
            "::error title=Sanitizer report, part 1::" + Report.Replace("\n", "%0A", StringComparison.Ordinal) + "\n::error title=Exit code 101::error: test failed, to rerun pass `--test conformance`\n",
            output);
        Assert.Contains(Report, summary);
    }

    [TestMethod]
    [DataRow(60, false)]
    [DataRow(400, true)]
    public void ALongReport_IsNotCutOff(int leaks, bool isLongerThanAStepMayShow)
    {
        string script = $"""
            echo '==42==ERROR: LeakSanitizer: detected memory leaks'
            for i in $(seq 1 {leaks}); do printf 'Direct leak of %s byte(s) in 1 object(s) allocated from:\n    #0 0x1 in function_number_%s /work/repo/native/handles.rs:%s:5\n' $i $i $i; done
            echo 'SUMMARY: AddressSanitizer: all leaked.'
            exit 1
            """;

        (_, string output, string summary) = Run(script);

        string[] parts = [.. output.Split('\n').Where(static line => line.StartsWith("::error title=Sanitizer report", StringComparison.Ordinal))];
        Assert.IsGreaterThan(1, parts.Length);
        Assert.IsLessThanOrEqualTo(8, parts.Length); // GitHub shows ten errors of a step.
        Assert.IsTrue(parts.All(static part => part.Length < 4000));
        Assert.AreEqual(isLongerThanAStepMayShow, output.Contains("more parts are in the summary", StringComparison.Ordinal));
        string all = isLongerThanAStepMayShow ? summary : string.Concat(parts);
        for (int leak = 1; leak <= leaks; leak++)
        {
            Assert.Contains($"function_number_{leak} native/handles.rs:{leak}:5", all);
        }

        Assert.Contains("SUMMARY: AddressSanitizer: all leaked.", all);
        Assert.Contains("SUMMARY: AddressSanitizer: all leaked.", summary);
    }

    private static (int ExitCode, string Output, string Summary) Run(string script)
    {
        using TempFolder folder = new();
        string summary = folder.Write("summary.md", string.Empty);
        ProcessStartInfo start = new("bash") { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (string argument in new[] { RepoPaths.Combine("eng", "ci", "annotate.sh"), "bash", "-c", script })
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["GITHUB_STEP_SUMMARY"] = summary;
        start.Environment["GITHUB_WORKSPACE"] = "/work/repo";
        using Process process = Process.Start(start)!;
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output, File.ReadAllText(summary));
    }
}
