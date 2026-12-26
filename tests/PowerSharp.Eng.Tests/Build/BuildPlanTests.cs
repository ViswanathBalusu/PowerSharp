// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.InteropServices;
using PowerSharp.Eng.Build;

namespace PowerSharp.Eng.Tests.Build;

/// <summary>
/// Tests of the step plan behind <c>tools/Build/Build.cs</c> (T02.03.06, FR-PLT-028): plan composition, ordering,
/// step selection and argument rendering. Nothing here starts a build.
/// </summary>
[TestClass]
public sealed class BuildPlanTests
{
    private static readonly string[] s_commandNames = ["restore", "format", "build", "test", "layering", "spec", "audit", "pack", "package", "aot", "all"];

    private static BuildOptions Options(string rid = "linux-x64", string configuration = "Release", bool ci = false, bool coverage = false, BuildHostOs hostOs = BuildHostOs.Linux)
    {
        return new BuildOptions(rid, configuration, ci, coverage, hostOs);
    }

    private static string[] Ids(BuildPlan plan)
    {
        return [.. plan.Steps.Select(static step => step.Id)];
    }

    private static string Normalize(string text)
    {
        return text.Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    [TestMethod]
    public void All_OnLinuxX64_MatchesTheSnapshot()
    {
        var plan = BuildPlan.Create("all", Options());

        const string Expected = """
            plan 'all': configuration Release, rid linux-x64, ci no
             1. restore: restore the solution
                  dotnet restore PowerSharp.slnx
             2. build-generators: build the source generators that dotnet format loads
                  dotnet build src/PowerSharp.Generators -c Debug --no-restore
             3. format: verify formatting (dotnet format)
                  dotnet format PowerSharp.slnx --verify-no-changes --no-restore --verbosity minimal
             4. check-sources: check unsafe code and OS branches (powersharp-eng check-sources)
                  dotnet run --project tools/PowerSharp.Eng -c Release -- check-sources
             5. lint-workflows: check the GitHub workflows for permissions and pinned actions (powersharp-eng lint-workflows)
                  dotnet run --project tools/PowerSharp.Eng -c Release -- lint-workflows .github/workflows
             6. spec-validate: validate the specification (powersharp-spec spec validate)
                  dotnet run --project tools/PowerSharp.SpecTool -c Release -- spec validate
             7. backlog-validate: validate the backlog (powersharp-spec backlog validate)
                  dotnet run --project tools/PowerSharp.SpecTool -c Release -- backlog validate
             8. build: build the solution with warnings as errors
                  dotnet build PowerSharp.slnx -c Release --no-restore -bl:artifacts/logs/build.binlog
             9. test: run every test project (TRX report, crash and hang dumps)
                  dotnet test --solution PowerSharp.slnx -c Release --no-build
            10. audit-deps: audit the runtime dependency closure (powersharp-eng audit-deps)
                  dotnet run --project tools/PowerSharp.Eng -c Release -- audit-deps
            11. pack: pack the packable projects into artifacts/packages
                  dotnet pack PowerSharp.slnx -c Release --no-build -o artifacts/packages
            12. pack-again: pack a second time into artifacts/packages-again
                  dotnet pack PowerSharp.slnx -c Release --no-build -o artifacts/packages-again
            13. compare-packages: require identical package contents from both pack runs (powersharp-eng compare-packages)
                  dotnet run --project tools/PowerSharp.Eng -c Release -- compare-packages artifacts/packages artifacts/packages-again
            14. verify-packages: verify the package contents against eng/package-layouts.json (powersharp-eng verify-packages)
                  dotnet run --project tools/PowerSharp.Eng -c Release -- verify-packages artifacts/packages
            15. sbom: validate the SBOM of every package and derive CycloneDX (powersharp-eng sbom-convert)
                  dotnet run --project tools/PowerSharp.Eng -c Release -- sbom-convert artifacts/packages --output artifacts/sbom --skip PowerSharp.SpecTool
            16. verify-tools: install every packed .NET tool and run its --version (powersharp-eng verify-tools)
                  dotnet run --project tools/PowerSharp.Eng -c Release -- verify-tools artifacts/packages
            17. aot-restore: restore the AOT smoke app for every RID
                  dotnet restore tests/PowerSharp.Aot.Smoke
            18. aot-publish: publish the AOT smoke app for linux-x64
                  dotnet publish tests/PowerSharp.Aot.Smoke -c Release -r linux-x64 --no-restore -o artifacts/aot/linux-x64
            19. aot-run: run the AOT smoke app and require SMOKE DONE PASS
                  artifacts/aot/linux-x64/PowerSharp.Aot.Smoke
                  expect line: SMOKE DONE PASS

            """;
        Assert.AreEqual(Normalize(Expected), Normalize(plan.Render()));
    }

    [TestMethod]
    public void Aot_ForOsxArm64_MatchesTheSnapshot()
    {
        var plan = BuildPlan.Create("aot", Options(rid: "osx-arm64"));

        const string Expected = """
            plan 'aot': configuration Release, rid osx-arm64, ci no
             1. aot-restore: restore the AOT smoke app for every RID
                  dotnet restore tests/PowerSharp.Aot.Smoke
             2. aot-publish: publish the AOT smoke app for osx-arm64
                  dotnet publish tests/PowerSharp.Aot.Smoke -c Release -r osx-arm64 --no-restore -o artifacts/aot/osx-arm64
             3. aot-run: run the AOT smoke app and require SMOKE DONE PASS
                  artifacts/aot/osx-arm64/PowerSharp.Aot.Smoke
                  expect line: SMOKE DONE PASS

            """;
        Assert.AreEqual(Normalize(Expected), Normalize(plan.Render()));
    }

    [TestMethod]
    public void Aot_OnCi_LocksBothRestoresAndSetsTheEnvironment()
    {
        var plan = BuildPlan.Create("aot", Options(ci: true));

        const string Expected = """
            plan 'aot': configuration Release, rid linux-x64, ci yes
             1. aot-restore: restore the AOT smoke app for every RID (locked)
                  dotnet restore tests/PowerSharp.Aot.Smoke --locked-mode
                  env CI=true
             2. aot-publish: publish the AOT smoke app for linux-x64
                  dotnet publish tests/PowerSharp.Aot.Smoke -c Release -r linux-x64 --no-restore -o artifacts/aot/linux-x64
                  env CI=true
             3. aot-run: run the AOT smoke app and require SMOKE DONE PASS
                  artifacts/aot/linux-x64/PowerSharp.Aot.Smoke
                  env CI=true
                  expect line: SMOKE DONE PASS

            """;
        Assert.AreEqual(Normalize(Expected), Normalize(plan.Render()));
    }

    [TestMethod]
    public void Aot_OnAWindowsHost_AddsTheVswhereFolderToThePublishStepOnly()
    {
        var plan = BuildPlan.Create("smoke", Options(rid: "win-x64", hostOs: BuildHostOs.Windows));

        Assert.HasCount(3, plan.Steps);
        CollectionAssert.AreEqual(new[] { BuildPlan.VswhereDirectory }, plan.Steps[1].PathAdditions.ToArray());
        Assert.IsEmpty(plan.Steps[0].PathAdditions);
        Assert.IsEmpty(plan.Steps[2].PathAdditions);
        Assert.AreEqual("artifacts/aot/win-x64/PowerSharp.Aot.Smoke.exe", plan.Steps[2].Executable);
        Assert.AreEqual("SMOKE DONE PASS", plan.Steps[2].RequiredOutputLine);
    }

    [TestMethod]
    [DataRow(BuildHostOs.Linux)]
    [DataRow(BuildHostOs.MacOs)]
    public void Aot_OnANonWindowsHost_NeedsNoPathAddition(BuildHostOs hostOs)
    {
        var plan = BuildPlan.Create("aot", Options(hostOs: hostOs));

        Assert.IsTrue(plan.Steps.All(static step => step.PathAdditions.Count == 0));
    }

    [TestMethod]
    public void Smoke_IsAnAliasOfAot()
    {
        var smoke = BuildPlan.Create("smoke", Options());
        var aot = BuildPlan.Create("aot", Options());

        Assert.AreEqual("aot", smoke.Command);
        Assert.AreEqual(aot.Render(), smoke.Render());
        Assert.IsTrue(BuildPlan.IsCommand("smoke"));
    }

    [TestMethod]
    [DataRow("restore", "restore")]
    [DataRow("format", "restore,build-generators,format,check-sources,lint-workflows")]
    [DataRow("build", "restore,build")]
    [DataRow("test", "restore,build,test")]
    [DataRow("layering", "restore,build,layering")]
    [DataRow("spec", "spec-validate,backlog-validate")]
    [DataRow("audit", "restore,audit-deps")]
    [DataRow("pack", "restore,build,pack,verify-packages")]
    [DataRow("package", "restore,build,pack,pack-again,compare-packages,verify-packages,sbom,verify-tools")]
    [DataRow("aot", "aot-restore,aot-publish,aot-run")]
    [DataRow("all", "restore,build-generators,format,check-sources,lint-workflows,spec-validate,backlog-validate,build,test,audit-deps,pack,pack-again,compare-packages,verify-packages,sbom,verify-tools,aot-restore,aot-publish,aot-run")]
    public void Create_SelectsTheStepsOfTheCommandInOrder(string command, string expectedIds)
    {
        var plan = BuildPlan.Create(command, Options());

        Assert.AreEqual(command, plan.Command);
        CollectionAssert.AreEqual(expectedIds.Split(','), Ids(plan));
    }

    [TestMethod]
    public void Commands_ListsEveryCommandWithASummary()
    {
        string[] names = [.. BuildPlan.Commands.Select(static info => info.Name)];

        CollectionAssert.AreEquivalent(s_commandNames, names);
        Assert.IsTrue(BuildPlan.Commands.All(static info => info.Summary.Length > 0 && info.StepIds.Count > 0));
    }

    [TestMethod]
    public void All_RunsEveryOtherCommandsStepsInTheSameRelativeOrder()
    {
        string[] allIds = Ids(BuildPlan.Create("all", Options()));

        foreach (BuildCommandInfo info in BuildPlan.Commands.Where(static info => info.Name is not ("all" or "layering")))
        {
            int previous = -1;
            foreach (string id in info.StepIds)
            {
                int position = Array.IndexOf(allIds, id);
                Assert.IsGreaterThan(previous, position, $"step '{id}' of '{info.Name}' must appear in 'all' after the step before it");
                previous = position;
            }
        }
    }

    [TestMethod]
    public void All_PutsCheapChecksBeforeTheBuildAndTheBuildBeforeTestPackAndSmoke()
    {
        string[] ids = Ids(BuildPlan.Create("all", Options()));

        Assert.IsLessThan(Array.IndexOf(ids, "build"), Array.IndexOf(ids, "format"));
        Assert.IsLessThan(Array.IndexOf(ids, "build"), Array.IndexOf(ids, "spec-validate"));
        Assert.IsLessThan(Array.IndexOf(ids, "test"), Array.IndexOf(ids, "build"));
        Assert.IsLessThan(Array.IndexOf(ids, "pack"), Array.IndexOf(ids, "build"));
        Assert.IsLessThan(Array.IndexOf(ids, "verify-packages"), Array.IndexOf(ids, "pack"));
        Assert.IsLessThan(Array.IndexOf(ids, "aot-publish"), Array.IndexOf(ids, "aot-restore"));
        Assert.IsLessThan(Array.IndexOf(ids, "aot-run"), Array.IndexOf(ids, "aot-publish"));
        Assert.AreEqual("restore", ids[0]);
        Assert.AreEqual("aot-run", ids[^1]);
    }

    [TestMethod]
    public void Create_WithAnUnknownCommand_Throws()
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => BuildPlan.Create("deploy", Options()));

        StringAssert.Contains(exception.Message, "unknown build command 'deploy'", StringComparison.Ordinal);
        Assert.IsFalse(BuildPlan.IsCommand("deploy"));
    }

    [TestMethod]
    public void Ci_LocksTheRestoreAndSetsCiOnEveryStep()
    {
        var plan = BuildPlan.Create("all", Options(ci: true));

        foreach (BuildStep step in plan.Steps.Where(static step => step.Id is "restore" or "aot-restore"))
        {
            CollectionAssert.Contains(step.Arguments.ToArray(), "--locked-mode", step.Id);
        }

        Assert.IsTrue(plan.Steps.All(static step => step.Environment.TryGetValue("CI", out string? value) && value == "true"));
    }

    [TestMethod]
    public void Local_DoesNotLockTheRestoreOrSetCi()
    {
        var plan = BuildPlan.Create("all", Options());

        Assert.IsFalse(plan.Steps.Any(static step => step.Arguments.Contains("--locked-mode")));
        Assert.IsTrue(plan.Steps.All(static step => step.Environment.Count == 0));
    }

    [TestMethod]
    [DataRow(false, false, false)]
    [DataRow(true, false, true)]
    [DataRow(false, true, true)]
    public void Test_CollectsCoverageOnlyWhenAskedForOrOnCi(bool coverage, bool ci, bool expected)
    {
        var plan = BuildPlan.Create("test", Options(coverage: coverage, ci: ci));

        BuildStep test = plan.Steps.Single(static step => step.Id == "test");
        Assert.AreEqual(expected, test.Arguments.Contains("-p:PowerSharpCoverage=true"));
        Assert.AreEqual(expected, test.Title.Contains("coverage", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Test_RunsTheSolutionWithoutBuildingAgain()
    {
        var plan = BuildPlan.Create("test", Options());

        BuildStep test = plan.Steps.Single(static step => step.Id == "test");
        Assert.AreEqual("dotnet test --solution PowerSharp.slnx -c Release --no-build", test.CommandLine);
    }

    [TestMethod]
    public void Test_OnCi_RunsThroughTheFlakyWrapperWithTheSameTestArguments()
    {
        var plan = BuildPlan.Create("test", Options(ci: true));

        BuildStep test = plan.Steps.Single(static step => step.Id == "test");
        Assert.AreEqual(
            "dotnet run --project tools/flaky -c Release -- run --results artifacts/test-results --summary artifacts/test-results/flaky.md --quarantine tests/quarantine.json -- --solution PowerSharp.slnx -c Release --no-build --max-parallel-test-modules 1 --no-artifact-post-processing -p:PowerSharpCoverage=true",
            test.CommandLine);
        StringAssert.Contains(test.Title, "retrying failed tests once", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Test_OfAPart_BuildsAndRunsItsSolutionFilter()
    {
        var line = BuildCommandLine.Parse(["test", "--part", "core"], "linux-x64", BuildHostOs.Linux, ciFromEnvironment: false);

        var plan = BuildPlan.Create(line.Command!, line.Options!);
        Assert.AreEqual("dotnet test --solution eng/test-parts/core.slnf -c Release --no-build", plan.Steps[^1].CommandLine);
        Assert.AreEqual("run the test projects of the part core (TRX report, crash and hang dumps)", plan.Steps[^1].Title);
        Assert.AreEqual("dotnet restore PowerSharp.slnx", plan.Steps[0].CommandLine);
        Assert.StartsWith("dotnet build eng/test-parts/core.slnf ", plan.Steps[1].CommandLine);
        Assert.AreEqual("build the test projects of the part core with warnings as errors", plan.Steps[1].Title);
    }

    [TestMethod]
    public void Parse_OfAnUnknownPart_IsAnError()
    {
        var line = BuildCommandLine.Parse(["test", "--part", "none"], "linux-x64", BuildHostOs.Linux, ciFromEnvironment: false);

        Assert.AreEqual("'none' is not a part of the test run (conformance, core, export, fuzz, rendering, tools)", line.Error);
    }

    [TestMethod]
    public void Test_OnCi_StoresTheRunIdAndTheCommitInTheOutcomes()
    {
        var options = new BuildOptions("linux-x64", "Release", Ci: true, Coverage: false, BuildHostOs.Linux, RunId: "42", Commit: "abc123");

        BuildStep test = BuildPlan.Create("test", options).Steps.Single(static step => step.Id == "test");

        StringAssert.Contains(test.CommandLine, "--run-id 42 --commit abc123 -- --solution", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Test_OffCi_IgnoresTheRunIdAndRunsThePlainTestCommand()
    {
        var options = new BuildOptions("linux-x64", "Release", Ci: false, Coverage: false, BuildHostOs.Linux, RunId: "42", Commit: "abc123");

        BuildStep test = BuildPlan.Create("test", options).Steps.Single(static step => step.Id == "test");

        Assert.AreEqual("dotnet test --solution PowerSharp.slnx -c Release --no-build", test.CommandLine);
    }

    [TestMethod]
    public void Parse_PassesTheRunIdAndTheCommitOfTheEnvironmentOn()
    {
        var line = BuildCommandLine.Parse(["test"], "linux-x64", BuildHostOs.Linux, ciFromEnvironment: true, runId: "7", commit: "f00");

        Assert.AreEqual("7", line.Options!.RunId);
        Assert.AreEqual("f00", line.Options.Commit);
    }

    [TestMethod]
    public void Configuration_FlowsIntoEveryStepThatTakesOne()
    {
        var plan = BuildPlan.Create("all", Options(configuration: "Debug"));

        foreach (string id in new[] { "check-sources", "lint-workflows", "spec-validate", "backlog-validate", "build", "test", "audit-deps", "pack", "verify-packages", "aot-publish" })
        {
            BuildStep step = plan.Steps.Single(step => step.Id == id);
            int index = step.Arguments.ToList().IndexOf("-c");
            Assert.IsGreaterThanOrEqualTo(0, index, id);
            Assert.AreEqual("Debug", step.Arguments[index + 1], id);
        }

        Assert.IsFalse(plan.Render().Contains("Release", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Build_UsesNoRestoreAndWritesABinaryLog()
    {
        var plan = BuildPlan.Create("build", Options());

        BuildStep build = plan.Steps.Single(static step => step.Id == "build");
        Assert.AreEqual("dotnet build PowerSharp.slnx -c Release --no-restore -bl:artifacts/logs/build.binlog", build.CommandLine);
    }

    [TestMethod]
    public void Pack_WritesToArtifactsPackagesWithoutBuildingAgain()
    {
        var plan = BuildPlan.Create("pack", Options());

        Assert.AreEqual("dotnet pack PowerSharp.slnx -c Release --no-build -o artifacts/packages", plan.Steps.Single(static step => step.Id == "pack").CommandLine);
    }

    [TestMethod]
    public void Pack_ThenVerifiesThePackagesItWrote()
    {
        var plan = BuildPlan.Create("pack", Options());

        BuildStep verify = plan.Steps[^1];
        Assert.AreEqual("verify-packages", verify.Id);
        Assert.AreEqual("dotnet run --project tools/PowerSharp.Eng -c Release -- verify-packages artifacts/packages", verify.CommandLine);
        Assert.AreEqual("pack", plan.Steps[^2].Id, "the verifier runs right after the pack, on the folder the pack wrote");
    }

    [TestMethod]
    public void Layering_RunsTheArchitectureTestProject()
    {
        var plan = BuildPlan.Create("layering", Options());

        Assert.AreEqual("dotnet test --project tests/PowerSharp.Architecture.Tests -c Release --no-build", plan.Steps[^1].CommandLine);
    }

    [TestMethod]
    [DataRow("win-x64", "artifacts/aot/win-x64/PowerSharp.Aot.Smoke.exe")]
    [DataRow("win-arm64", "artifacts/aot/win-arm64/PowerSharp.Aot.Smoke.exe")]
    [DataRow("linux-musl-x64", "artifacts/aot/linux-musl-x64/PowerSharp.Aot.Smoke")]
    [DataRow("osx-arm64", "artifacts/aot/osx-arm64/PowerSharp.Aot.Smoke")]
    public void Aot_RunStep_UsesTheExecutableOfTheRid(string rid, string expected)
    {
        var plan = BuildPlan.Create("aot", Options(rid: rid));

        Assert.AreEqual(expected, plan.Steps[^1].Executable);
        Assert.IsEmpty(plan.Steps[^1].Arguments);
    }

    [TestMethod]
    public void CommandLine_QuotesArgumentsWithSpacesQuotesAndEmptyArguments()
    {
        BuildStep step = new("x", "title", "dotnet", ["a b", "plain", string.Empty, "say \"hi\""], new Dictionary<string, string>(), [], null);

        Assert.AreEqual("dotnet \"a b\" plain \"\" \"say \\\"hi\\\"\"", step.CommandLine);
    }

    [TestMethod]
    public void Parse_WithOnlyACommand_UsesTheHostDefaults()
    {
        var line = BuildCommandLine.Parse(["build"], "linux-arm64", BuildHostOs.Linux, ciFromEnvironment: false);

        Assert.IsNull(line.Error);
        Assert.AreEqual("build", line.Command);
        Assert.AreEqual(Options(rid: "linux-arm64"), line.Options);
        Assert.IsFalse(line.DryRun);
        Assert.IsFalse(line.Help);
    }

    [TestMethod]
    public void Parse_AcceptsEveryOptionInAnyOrder()
    {
        var line = BuildCommandLine.Parse(["--dry-run", "--rid", "osx-arm64", "aot", "-c", "Debug", "--coverage", "--ci"], "win-x64", BuildHostOs.Windows, ciFromEnvironment: false);

        Assert.IsNull(line.Error);
        Assert.AreEqual("aot", line.Command);
        Assert.AreEqual(new BuildOptions("osx-arm64", "Debug", Ci: true, Coverage: true, BuildHostOs.Windows), line.Options);
        Assert.IsTrue(line.DryRun);
    }

    [TestMethod]
    public void Parse_TakesCiFromTheEnvironment()
    {
        var line = BuildCommandLine.Parse(["test", "--configuration", "Release"], "linux-x64", BuildHostOs.Linux, ciFromEnvironment: true);

        Assert.IsTrue(line.Options!.Ci);
    }

    [TestMethod]
    public void Parse_KeepsTheTypedCommandWord()
    {
        var line = BuildCommandLine.Parse(["smoke"], "linux-x64", BuildHostOs.Linux, ciFromEnvironment: false);

        Assert.AreEqual("smoke", line.Command);
    }

    [TestMethod]
    [DataRow("help")]
    [DataRow("--help")]
    [DataRow("-h")]
    public void Parse_Help_AsksForTheUsage(string argument)
    {
        var line = BuildCommandLine.Parse([argument], "linux-x64", BuildHostOs.Linux, ciFromEnvironment: false);

        Assert.IsTrue(line.Help);
        Assert.IsNull(line.Error);
        Assert.IsNull(line.Command);
    }

    [TestMethod]
    [DataRow("no command given", new string[0])]
    [DataRow("unknown command 'deploy'", new[] { "deploy" })]
    [DataRow("unknown option '--fast'", new[] { "build", "--fast" })]
    [DataRow("--rid needs a value", new[] { "aot", "--rid" })]
    [DataRow("-c needs a value", new[] { "build", "-c" })]
    [DataRow("unexpected argument 'test' (the command is already 'build')", new[] { "build", "test" })]
    [DataRow("'linux x64' is not a runtime identifier", new[] { "aot", "--rid", "linux x64" })]
    [DataRow("'win-x64;calc' is not a runtime identifier", new[] { "aot", "--rid", "win-x64;calc" })]
    [DataRow("'Release;Debug' is not a configuration name", new[] { "build", "-c", "Release;Debug" })]
    public void Parse_Errors_NameTheProblem(string expectedError, string[] arguments)
    {
        var line = BuildCommandLine.Parse(arguments, "linux-x64", BuildHostOs.Linux, ciFromEnvironment: false);

        Assert.AreEqual(expectedError, line.Error);
        Assert.IsNull(line.Options);
        Assert.IsNull(line.Command);
    }

    [TestMethod]
    public void Usage_ListsEveryCommandAndOption()
    {
        string usage = BuildCommandLine.Usage();

        foreach (BuildCommandInfo info in BuildPlan.Commands)
        {
            StringAssert.Contains(usage, info.Name, StringComparison.Ordinal);
        }

        foreach (string option in new[] { "--rid", "--configuration", "--coverage", "--ci", "--dry-run", "smoke" })
        {
            StringAssert.Contains(usage, option, StringComparison.Ordinal);
        }
    }

    [TestMethod]
    [DataRow(BuildHostOs.Windows, Architecture.X64, false, "win-x64")]
    [DataRow(BuildHostOs.Windows, Architecture.Arm64, false, "win-arm64")]
    [DataRow(BuildHostOs.Linux, Architecture.X64, false, "linux-x64")]
    [DataRow(BuildHostOs.Linux, Architecture.Arm64, false, "linux-arm64")]
    [DataRow(BuildHostOs.Linux, Architecture.X64, true, "linux-musl-x64")]
    [DataRow(BuildHostOs.MacOs, Architecture.Arm64, false, "osx-arm64")]
    [DataRow(BuildHostOs.MacOs, Architecture.X64, true, "osx-x64")]
    public void RidFor_BuildsThePortableIdentifier(BuildHostOs os, Architecture architecture, bool musl, string expected)
    {
        Assert.AreEqual(expected, BuildHost.RidFor(os, architecture, musl));
    }

    [TestMethod]
    public void DetectRid_OfThisMachine_IsAPortableIdentifier()
    {
        string rid = BuildHost.DetectRid();

        Assert.IsTrue(rid.Split('-').Length >= 2, rid);
        Assert.IsTrue(rid.All(static c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-'), rid);
        Assert.IsTrue(BuildCommandLine.Parse(["aot", "--rid", rid], "x", BuildHostOs.Linux, ciFromEnvironment: false).Error is null, rid);
    }
}
