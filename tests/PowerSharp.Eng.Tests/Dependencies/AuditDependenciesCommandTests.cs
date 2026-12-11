// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng;
using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Dependencies;

/// <summary>
/// T02.02.03 (and the wiring of T02.02.04 and T02.02.05): <c>powersharp-eng audit-deps</c> on a synthetic repository
/// with restored fixture projects, one violation line per finding, exit code 1, and <c>artifacts/audit/dependencies.md</c>.
/// </summary>
[TestClass]
public sealed class AuditDependenciesCommandTests
{
    private const string DecisionsFile = """
        | ID | Topic | Options | Default assumed | Status | Target | Date |
        |---|---|---|---|---|---|---|
        | D-012 | MCP implementation | official, in-house | official | pending | 2026-12-31 | |
        | D-016 | CBOR | allow | allow | pending | 2026-12-31 | |
        | D-108 | AG-UI and A2A | in-house | in-house | pending | 2026-12-31 | |
        """;

    private sealed class Repo : IDisposable
    {
        private readonly TempFolder _folder = new();

        public Repo()
        {
            Packages = new NuspecFolder();
            _folder.Write("eng/dependency-allowlist.json", File.ReadAllText(RepoPaths.Combine("eng", "dependency-allowlist.json")));
            _folder.Write("docs/decisions.md", DecisionsFile);
        }

        public NuspecFolder Packages { get; }

        public string Root => _folder.Path;

        public string ReportFile => _folder.Combine("artifacts", "audit", "dependencies.md");

        /// <summary>A restored project: an empty project file and the assets file of the fixture.</summary>
        public void AddProject(string folder, AssetsFixture fixture, string name)
        {
            _folder.Write($"{folder}/{name}.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />");
            _folder.Write($"{folder}/obj/project.assets.json", fixture.ToJson());
        }

        public void AddUnrestoredProject(string folder, string name)
        {
            _folder.Write($"{folder}/{name}.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        }

        public (int ExitCode, string Output, string Error) Run(params string[] extraArguments)
        {
            using StringWriter output = new();
            using StringWriter error = new();
            string[] arguments = ["audit-deps", "--root", Root, "--allowlist", Path.Combine(Root, "eng", "dependency-allowlist.json"), "--packages", Packages.Path, .. extraArguments];
            int exitCode = CommandDispatcher.CreateDefault().Run(arguments, output, error);
            return (exitCode, output.ToString(), error.ToString());
        }

        public void Dispose()
        {
            Packages.Dispose();
            _folder.Dispose();
        }
    }

    private static AssetsFixture HashingProject(string name)
    {
        return new AssetsFixture(name).Package("System.IO.Hashing", "11.0.1").Direct("System.IO.Hashing");
    }

    [TestMethod]
    public void CleanRepository_ExitsWithZeroAndWritesTheClosureReport()
    {
        using Repo repo = new();
        repo.Packages.AddExpression("System.IO.Hashing", "11.0.1", "MIT");
        repo.AddProject("src/PowerSharp.Primitives", HashingProject("PowerSharp.Primitives"), "PowerSharp.Primitives");

        (int exitCode, string output, string error) = repo.Run();

        Assert.AreEqual(0, exitCode, output + error);
        Assert.AreEqual("audit-deps: 1 projects audited, 0 findings" + Environment.NewLine, output);
        StringAssert.Contains(error, "warning: allow-list entry 'ModelContextProtocol' depends on decision D-012, which is still pending", StringComparison.Ordinal);
        StringAssert.Contains(error, "warning: allow-list entry 'System.Formats.Cbor' depends on decision D-016", StringComparison.Ordinal);
        StringAssert.Contains(error, "warning: allow-list entry 'Microsoft.AspNetCore.App' depends on decision D-108", StringComparison.Ordinal);

        string report = File.ReadAllText(repo.ReportFile);
        StringAssert.Contains(report, "## PowerSharp.Primitives", StringComparison.Ordinal);
        StringAssert.Contains(report, "| System.IO.Hashing | 11.0.1 | MIT | PowerSharp.Primitives → System.IO.Hashing 11.0.1 |", StringComparison.Ordinal);
        StringAssert.Contains(report, "| PowerSharp.Primitives | 1 | 0 | Microsoft.NETCore.App | 0 |", StringComparison.Ordinal);
        StringAssert.Contains(report, "Framework references: Microsoft.NETCore.App", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ForbiddenPackage_IsReportedOnePerLineWithExitCodeOne()
    {
        using Repo repo = new();
        repo.Packages.AddExpression("System.IO.Hashing", "11.0.1", "MIT");
        repo.Packages.AddExpression("Newtonsoft.Json", "13.0.3", "MIT");
        AssetsFixture rendering = new AssetsFixture("PowerSharp.Rendering")
            .Package("System.IO.Hashing", "11.0.1", ["Newtonsoft.Json"])
            .Package("Newtonsoft.Json", "13.0.3")
            .Direct("System.IO.Hashing");
        repo.AddProject("src/PowerSharp.Rendering", rendering, "PowerSharp.Rendering");
        repo.AddProject("src/PowerSharp.Primitives", HashingProject("PowerSharp.Primitives"), "PowerSharp.Primitives");

        (int exitCode, string output, _) = repo.Run();

        Assert.AreEqual(1, exitCode);
        string[] lines = output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Expect.Sequence(lines, "PowerSharp.Rendering: Newtonsoft.Json 13.0.3 not allowed (not in allow-list); chain: PowerSharp.Rendering → System.IO.Hashing 11.0.1 → Newtonsoft.Json 13.0.3", "audit-deps: 2 projects audited, 1 findings");

        string report = File.ReadAllText(repo.ReportFile);
        StringAssert.Contains(report, "| PowerSharp.Rendering | 2 | 0 | Microsoft.NETCore.App | 1 |", StringComparison.Ordinal);
        StringAssert.Contains(report, "- Newtonsoft.Json 13.0.3 not allowed (not in allow-list)", StringComparison.Ordinal);
    }

    [TestMethod]
    public void PackageFrameworkAndLicenseViolations_AreAllReported()
    {
        using Repo repo = new();
        repo.Packages.AddExpression("Contoso.Copyleft", "1.0.0", "GPL-3.0-only");
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Rendering")
            .Package("Contoso.Copyleft", "1.0.0")
            .Direct("Contoso.Copyleft")
            .RootFramework("Microsoft.WindowsDesktop.App");
        repo.AddProject("src/PowerSharp.Rendering", fixture, "PowerSharp.Rendering");

        (int exitCode, string output, _) = repo.Run("--no-report");

        Assert.AreEqual(1, exitCode);
        string[] lines = output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.HasCount(4, lines);
        StringAssert.StartsWith(lines[0], "PowerSharp.Rendering: Contoso.Copyleft 1.0.0 not allowed (not in allow-list)", StringComparison.Ordinal);
        StringAssert.StartsWith(lines[1], "PowerSharp.Rendering: framework reference Microsoft.WindowsDesktop.App not allowed (not in allow-list)", StringComparison.Ordinal);
        StringAssert.StartsWith(lines[2], "PowerSharp.Rendering: Contoso.Copyleft 1.0.0 license 'GPL-3.0-only' is not MIT-compatible", StringComparison.Ordinal);
        Assert.IsFalse(File.Exists(repo.ReportFile));
    }

    [TestMethod]
    public void ApplicationsUnderApps_AreAudited()
    {
        using Repo repo = new();
        AssetsFixture server = new AssetsFixture("PowerSharp.AgentServer").RootFramework("Microsoft.AspNetCore.App");
        AssetsFixture other = new AssetsFixture("PowerSharp.Other").RootFramework("Microsoft.AspNetCore.App");
        repo.AddProject("apps/agent-server", server, "PowerSharp.AgentServer");
        repo.AddProject("apps/other", other, "PowerSharp.Other");

        (int exitCode, string output, _) = repo.Run();

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(output, "PowerSharp.Other: framework reference Microsoft.AspNetCore.App not allowed", StringComparison.Ordinal);
        Assert.DoesNotContain("PowerSharp.AgentServer:", output, StringComparison.Ordinal);
        StringAssert.Contains(output, "audit-deps: 2 projects audited, 1 findings", StringComparison.Ordinal);
    }

    [TestMethod]
    public void UnrestoredProject_IsAFindingUnlessAllowed()
    {
        using Repo repo = new();
        repo.AddUnrestoredProject("src/PowerSharp.Text", "PowerSharp.Text");

        (int strictExit, string strictOutput, _) = repo.Run("--no-report");
        (int relaxedExit, string relaxedOutput, _) = repo.Run("--no-report", "--allow-unrestored");

        Assert.AreEqual(1, strictExit);
        StringAssert.Contains(strictOutput, "PowerSharp.Text: obj/project.assets.json not found; run dotnet restore (src/PowerSharp.Text/PowerSharp.Text.csproj)", StringComparison.Ordinal);
        Assert.AreEqual(0, relaxedExit);
        StringAssert.Contains(relaxedOutput, "note: PowerSharp.Text is not restored", StringComparison.Ordinal);
    }

    [TestMethod]
    public void RepositoryWithoutProjects_PassesAndStillWritesTheReport()
    {
        using Repo repo = new();

        (int exitCode, string output, _) = repo.Run();

        Assert.AreEqual(0, exitCode);
        StringAssert.Contains(output, "audit-deps: 0 projects audited, 0 findings", StringComparison.Ordinal);
        StringAssert.StartsWith(File.ReadAllText(repo.ReportFile), "# Runtime dependency closures", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Report_IsDeterministicUtf8WithLfLineEndings()
    {
        using Repo repo = new();
        repo.Packages.AddExpression("System.IO.Hashing", "11.0.1", "MIT");
        repo.AddProject("src/PowerSharp.Primitives", HashingProject("PowerSharp.Primitives"), "PowerSharp.Primitives");
        repo.AddProject("src/PowerSharp.Graphics", HashingProject("PowerSharp.Graphics"), "PowerSharp.Graphics");

        repo.Run();
        byte[] first = File.ReadAllBytes(repo.ReportFile);
        repo.Run();
        byte[] second = File.ReadAllBytes(repo.ReportFile);

        CollectionAssert.AreEqual(first, second);
        Assert.IsFalse(first.Length >= 3 && first[0] == 0xEF && first[1] == 0xBB && first[2] == 0xBF, "no byte-order mark");
        Assert.DoesNotContain((byte)'\r', first);
        string text = System.Text.Encoding.UTF8.GetString(first);
        Assert.IsLessThan(text.IndexOf("## PowerSharp.Primitives", StringComparison.Ordinal), text.IndexOf("## PowerSharp.Graphics", StringComparison.Ordinal), "projects are sorted by name");
    }

    [TestMethod]
    public void ReportOption_WritesToTheGivenFile()
    {
        using Repo repo = new();
        string custom = Path.Combine(repo.Root, "out", "closure.md");

        (int exitCode, _, _) = repo.Run("--report", custom);

        Assert.AreEqual(0, exitCode);
        Assert.IsTrue(File.Exists(custom));
        Assert.IsFalse(File.Exists(repo.ReportFile));
    }

    [TestMethod]
    public void InvalidAllowList_IsAUsageErrorThatListsEveryProblem()
    {
        using Repo repo = new();
        File.WriteAllText(Path.Combine(repo.Root, "eng", "dependency-allowlist.json"), """{ "version": 1, "entries": [ { "id": "Foo", "kind": "package", "scope": "runtime", "allowedIn": ["*"], "license": "MIT" } ] }""");

        (int exitCode, string output, string error) = repo.Run();

        Assert.AreEqual(2, exitCode);
        Assert.AreEqual(string.Empty, output);
        StringAssert.Contains(error, "powersharp-eng audit-deps: ", StringComparison.Ordinal);
        StringAssert.Contains(error, "missing \"approval\"", StringComparison.Ordinal);
    }

    [TestMethod]
    public void MissingValueAndUnknownOption_AreUsageErrors()
    {
        using StringWriter output = new();
        using StringWriter error = new();
        AuditDependenciesCommand command = new();

        Assert.AreEqual(2, command.Run(["--report"], output, error));
        Assert.AreEqual(2, command.Run(["--frobnicate"], output, error));
        StringAssert.Contains(error.ToString(), "--report needs a value", StringComparison.Ordinal);
        StringAssert.Contains(error.ToString(), "unknown option '--frobnicate'", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Help_DescribesTheOptionsAndExitsWithZero()
    {
        using StringWriter output = new();
        using StringWriter error = new();

        int exitCode = new AuditDependenciesCommand().Run(["--help"], output, error);

        Assert.AreEqual(0, exitCode);
        StringAssert.Contains(output.ToString(), "usage: powersharp-eng audit-deps", StringComparison.Ordinal);
        StringAssert.Contains(output.ToString(), "--allow-unrestored", StringComparison.Ordinal);
    }
}
