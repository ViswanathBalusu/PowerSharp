using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.Coverage;

/// <summary>
/// End-to-end test of the coverage wiring (T36.11.01, FR-TST-440): a tiny library and its MSTest project are built in a
/// temporary copy of the build infrastructure of the repository (root props and targets, eng/, tests/Directory.Build.props
/// and the real tests/coverage.runsettings), and the test application is run with the arguments that the repository passes
/// to every coverage run. The report must hold hits for the library.
/// </summary>
/// <remarks>
/// Regression test for a report that listed the instrumented lines of PowerSharp.Primitives with zero hits although the tests
/// passed. Cause: the settings enabled static managed instrumentation, which rewrites the product assembly in the output
/// folder of the test project (the original becomes a .orig file) and restores it when the run ends. A second coverage run
/// against the same folder (parallel runs of two agents or of a script and a person), or a run that was killed, meets an
/// assembly that is already rewritten; it reports the lines without hits or no package at all. Dynamic instrumentation
/// instruments in memory and leaves the files alone, so the settings turn the static one off. The test starts several coverage
/// runs at the same time on purpose: with static instrumentation on, all but one of them lose their hits.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Slow)]
[DoNotParallelize]
public sealed class CoverageInstrumentationTests
{
    private const int ParallelRuns = 3;

    private static readonly string[] s_rootFiles =
    [
        "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "nuget.config", "global.json",
    ];

    [TestMethod]
    [Requirement("FR-TST-440")]
    [Timeout(TestTimeouts.Slow)]
    public void CoverageRun_LibraryUnderTest_ReportsHitsEvenWhenRunsOverlap()
    {
        string repositoryRoot = FindRepositoryRoot();
        using TestTempDirectory temp = new();
        CreateScratchRepository(repositoryRoot, temp.Path);
        string project = Path.Combine(temp.Path, "tests", "ScratchLib.Tests", "ScratchLib.Tests.csproj");
        string outputFolder = Path.Combine(temp.Path, "tests", "ScratchLib.Tests", "bin", "Release", "net10.0");

        Result build = Dotnet(["build", project, "-c", "Release", "-nologo", "-v:q", "-p:PowerSharpCoverage=true"], temp.Path);
        Assert.AreEqual(0, build.ExitCode, build.Output);

        // The arguments the repository passes to a coverage run, as MSBuild evaluates them for the scratch project.
        Result evaluation = Dotnet(["msbuild", project, "-p:Configuration=Release", "-nologo", "-p:PowerSharpCoverage=true", "-getProperty:TestingPlatformCommandLineArguments"], temp.Path);
        Assert.AreEqual(0, evaluation.ExitCode, evaluation.Output);
        List<string> arguments = Tokenize(evaluation.StandardOutput.Trim());
        CollectionAssert.Contains(arguments, "--coverage");
        CollectionAssert.Contains(arguments, "--coverage-settings");

        string testAssembly = Path.Combine(outputFolder, "ScratchLib.Tests.dll");
        Assert.IsTrue(File.Exists(testAssembly), testAssembly);

        // Overlapping runs against one output folder, started a moment apart as parallel jobs of a script would be.
        List<Task<Result>> runs = [];
        List<string> results = [];
        for (int i = 0; i < ParallelRuns; i++)
        {
            string resultsDirectory = Path.Combine(temp.Path, "results" + i.ToString(CultureInfo.InvariantCulture));
            results.Add(resultsDirectory);
            List<string> runArguments = [testAssembly, .. arguments, "--results-directory", resultsDirectory];
            runs.Add(Task.Run(() => Dotnet(runArguments, outputFolder)));
            Thread.Sleep(500);
        }

        Task.WaitAll([.. runs]);

        for (int i = 0; i < ParallelRuns; i++)
        {
            Assert.AreEqual(0, runs[i].Result.ExitCode, "run " + i.ToString(CultureInfo.InvariantCulture) + Environment.NewLine + runs[i].Result.Output);
            string report = Path.Combine(results[i], "ScratchLib.Tests.cobertura.xml");
            Assert.IsTrue(File.Exists(report), "run " + i.ToString(CultureInfo.InvariantCulture) + " wrote no report: " + runs[i].Result.Output);
            (int lines, int hit) = CountLines(report, "ScratchLib");
            if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64 && !OperatingSystem.IsWindows())
            {
                // The package has a native engine for Arm64 on Windows only, so on Linux and macOS a run passes and its report is empty. When
                // this fails, a new version has the engine: remove the branch.
                Assert.AreEqual(0, lines, "run " + i.ToString(CultureInfo.InvariantCulture) + ": the engine instruments on Arm64 now");
                continue;
            }

            Assert.IsTrue(lines > 0, "run " + i.ToString(CultureInfo.InvariantCulture) + ": package ScratchLib is missing from the report");
            Assert.IsTrue(hit > 0, "run " + i.ToString(CultureInfo.InvariantCulture) + ": " + lines.ToString(CultureInfo.InvariantCulture) + " instrumented lines of ScratchLib and none was hit although the tests passed");
        }

        // The run leaves the product assembly as it was built: no .orig file, so the next run starts clean.
        Assert.AreEqual(0, Directory.GetFiles(outputFolder, "*.orig").Length, "a coverage run left an instrumented assembly behind");
    }

    private static (int Lines, int Hit) CountLines(string report, string package)
    {
        var document = XDocument.Load(report);
        XElement? element = document.Descendants("package").FirstOrDefault(p => (string?)p.Attribute("name") == package);
        if (element is null)
        {
            return (0, 0);
        }

        List<XElement> lines = [.. element.Descendants("line")];
        int hit = lines.Count(l => int.Parse((string?)l.Attribute("hits") ?? "0", CultureInfo.InvariantCulture) > 0);
        return (lines.Count, hit);
    }

    private static List<string> Tokenize(string commandLine)
    {
        List<string> tokens = [];
        System.Text.StringBuilder current = new();
        bool quoted = false;
        foreach (char c in commandLine)
        {
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (c == ' ' && !quoted)
            {
                if (current.Length > 0)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                }
            }
            else
            {
                current.Append(c);
            }
        }

        if (current.Length > 0)
        {
            tokens.Add(current.ToString());
        }

        return tokens;
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "global.json")) && File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("The repository root (global.json and AGENTS.md) was not found above " + AppContext.BaseDirectory);
    }

    private static void CreateScratchRepository(string repositoryRoot, string root)
    {
        foreach (string file in s_rootFiles)
        {
            File.Copy(Path.Combine(repositoryRoot, file), Path.Combine(root, file));
        }

        Directory.CreateDirectory(Path.Combine(root, "eng"));
        foreach (string file in Directory.EnumerateFiles(Path.Combine(repositoryRoot, "eng")))
        {
            string extension = Path.GetExtension(file);
            if (extension is ".props" or ".targets" or ".cs" || Path.GetFileName(file) == "BannedSymbols.txt")
            {
                File.Copy(file, Path.Combine(root, "eng", Path.GetFileName(file)));
            }
        }

        string src = Path.Combine(root, "src", "ScratchLib");
        string tests = Path.Combine(root, "tests", "ScratchLib.Tests");
        Directory.CreateDirectory(src);
        Directory.CreateDirectory(tests);
        File.Copy(Path.Combine(repositoryRoot, "src", "Directory.Build.props"), Path.Combine(root, "src", "Directory.Build.props"));
        foreach (string file in new[] { "Directory.Build.props", "coverage.runsettings", "testconfig.json" })
        {
            File.Copy(Path.Combine(repositoryRoot, "tests", file), Path.Combine(root, "tests", file));
        }

        File.WriteAllText(Path.Combine(src, "ScratchLib.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>\n");
        File.WriteAllText(Path.Combine(src, "PublicAPI.Shipped.txt"), "#nullable enable\n");
        File.WriteAllText(Path.Combine(src, "PublicAPI.Unshipped.txt"), "#nullable enable\nScratch.Clamp\nstatic Scratch.Clamp.Apply(int value, int limit) -> int\n");
        File.WriteAllText(Path.Combine(src, "Clamp.cs"), """
            namespace Scratch;

            /// <summary>Clamps values.</summary>
            public static class Clamp
            {
                /// <summary>Limits a value.</summary>
                /// <param name="value">The value.</param>
                /// <param name="limit">The upper limit.</param>
                /// <returns>The value, or the limit when the value is above it.</returns>
                public static int Apply(int value, int limit)
                {
                    if (value > limit)
                    {
                        return limit;
                    }

                    return value;
                }
            }
            """);

        File.WriteAllText(Path.Combine(tests, "ScratchLib.Tests.csproj"), """
            <Project Sdk="MSTest.Sdk">
              <PropertyGroup>
                <RootNamespace>ScratchLib.Tests</RootNamespace>
                <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
              </PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="..\..\src\ScratchLib\ScratchLib.csproj" />
              </ItemGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(tests, "ClampTests.cs"), """
            using Scratch;

            namespace ScratchLib.Tests;

            [TestClass]
            public sealed class ClampTests
            {
                [TestMethod]
                public void Apply_AboveTheLimit_ReturnsTheLimit()
                {
                    Assert.AreEqual(10, Clamp.Apply(11, 10));
                    Assert.AreEqual(3, Clamp.Apply(3, 10));
                }
            }
            """);
    }

    private static Result Dotnet(IEnumerable<string> arguments, string workingDirectory)
    {
        ProcessStartInfo startInfo = new("dotnet")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        // An outer CI run must not turn the scratch build into a locked, continuous-integration build.
        foreach (string variable in new[] { "CI", "GITHUB_ACTIONS", "TF_BUILD", "MSBUILD_EXE_PATH", "MSBuildSDKsPath", "MSBuildExtensionsPath" })
        {
            startInfo.Environment.Remove(variable);
        }

        // Nor must an outer coverage run measure the build; the test application gets the variables of its own coverage run.
        CoverageEnvironment.Remove(startInfo.Environment);

        startInfo.Environment["DOTNET_NOLOGO"] = "1";
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        startInfo.Environment["MSBUILDDISABLENODEREUSE"] = "1";

        using Process process = new() { StartInfo = startInfo };
        process.Start();
        process.StandardInput.Close();
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromMinutes(3)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("dotnet " + string.Join(' ', arguments) + " did not finish within 3 minutes");
        }

        process.WaitForExit();
        return new Result(process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
    }

    private sealed record Result(int ExitCode, string StandardOutput, string StandardError)
    {
        public string Output => StandardOutput + Environment.NewLine + StandardError;
    }
}
