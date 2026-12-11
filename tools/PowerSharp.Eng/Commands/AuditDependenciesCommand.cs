// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Dependencies;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng audit-deps [path...] [options]</c>: checks the runtime dependency closure of every library under
/// <c>src</c> and every application under <c>apps</c> against <c>eng/dependency-allowlist.json</c> (FR-PLT-001,
/// FR-PLT-002, FR-PLT-005..008, TR-PLT-001). Projects must be restored: the closure is read from
/// <c>obj/project.assets.json</c>. One line per violation, exit code 1 when there is any, and the report
/// <c>artifacts/audit/dependencies.md</c> lists each closure with versions and licenses.
/// </summary>
internal sealed class AuditDependenciesCommand : Command
{
    private static readonly string[] s_skippedFolders = ["bin", "obj", "node_modules", ".git", ".vs"];

    public override string Name => "audit-deps";

    public override string Summary => "audit the runtime dependency closure of every library against the allow-list";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        List<string> paths = [];
        List<string> packageFolders = [];
        string? allowListFile = null;
        string? decisionsFile = null;
        string? reportFile = null;
        string? root = null;
        bool writeReport = true;
        bool allowUnrestored = false;

        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--help" or "-h":
                    WriteUsage(output);
                    return ExitOk;
                case "--allowlist" or "--decisions" or "--report" or "--root" or "--packages":
                    if (i + 1 >= args.Count)
                    {
                        error.WriteLine($"powersharp-eng audit-deps: {arg} needs a value");
                        return ExitUsage;
                    }

                    i++;
                    switch (arg)
                    {
                        case "--allowlist":
                            allowListFile = args[i];
                            break;
                        case "--decisions":
                            decisionsFile = args[i];
                            break;
                        case "--report":
                            reportFile = args[i];
                            break;
                        case "--root":
                            root = args[i];
                            break;
                        default:
                            packageFolders.Add(args[i]);
                            break;
                    }

                    break;
                case "--no-report":
                    writeReport = false;
                    break;
                case "--allow-unrestored":
                    allowUnrestored = true;
                    break;
                default:
                    if (arg.StartsWith("--", StringComparison.Ordinal))
                    {
                        error.WriteLine($"powersharp-eng audit-deps: unknown option '{arg}'");
                        return ExitUsage;
                    }

                    paths.Add(arg);
                    break;
            }
        }

        allowListFile ??= AllowList.FindFile(Directory.GetCurrentDirectory());
        if (allowListFile is null)
        {
            error.WriteLine("powersharp-eng audit-deps: eng/dependency-allowlist.json not found; run from the repository or pass --allowlist");
            return ExitUsage;
        }

        root ??= Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(allowListFile))) ?? Directory.GetCurrentDirectory();
        root = Path.GetFullPath(root);
        decisionsFile ??= Path.Combine(root, "docs", "decisions.md");

        AllowList allowList;
        try
        {
            DecisionRegistry? decisions = File.Exists(decisionsFile) ? DecisionRegistry.Load(decisionsFile) : null;
            allowList = AllowList.Load(allowListFile, decisions);
        }
        catch (AllowListException exception)
        {
            foreach (string message in exception.Errors)
            {
                error.WriteLine($"powersharp-eng audit-deps: {message}");
            }

            return ExitUsage;
        }

        foreach (string warning in allowList.Warnings)
        {
            error.WriteLine(warning);
        }

        if (paths.Count == 0)
        {
            paths.Add(Path.Combine(root, "src"));
            paths.Add(Path.Combine(root, "apps"));
        }

        List<string> notes = [.. allowList.Warnings.Select(static warning => warning.StartsWith("warning: ", StringComparison.Ordinal) ? warning["warning: ".Length..] : warning)];
        List<string> projectFiles = FindProjects(paths);

        DependencyAudit audit = new(allowList);
        FrameworkReferenceAudit frameworkAudit = new(allowList);
        LicenseCheck licenseCheck = new(allowList, packageFolders.Count == 0 ? null : packageFolders);

        List<AuditedProject> audited = [];
        List<AuditFinding> allFindings = [];
        foreach (string projectFile in projectFiles)
        {
            string projectName = Path.GetFileNameWithoutExtension(projectFile);
            string assetsFile = Path.Combine(Path.GetDirectoryName(projectFile)!, "obj", "project.assets.json");
            if (!File.Exists(assetsFile))
            {
                if (allowUnrestored)
                {
                    output.WriteLine($"note: {projectName} is not restored (no obj/project.assets.json), skipped");
                    notes.Add($"{projectName} is not restored and was skipped");
                }
                else
                {
                    allFindings.Add(new AuditFinding(projectName, $"obj/project.assets.json not found; run dotnet restore ({RelativePath(root, projectFile)})"));
                }

                continue;
            }

            RuntimeClosure closure;
            try
            {
                closure = AssetsFileReader.Read(assetsFile);
            }
            catch (AssetsFileException exception)
            {
                allFindings.Add(new AuditFinding(projectName, exception.Message));
                continue;
            }

            List<AuditFinding> findings = [.. audit.Audit(closure), .. frameworkAudit.Audit(closure), .. licenseCheck.Check(closure)];
            audited.Add(new AuditedProject(closure, findings));
            allFindings.AddRange(findings);
        }

        foreach (AuditFinding finding in allFindings)
        {
            output.WriteLine(finding);
        }

        if (writeReport)
        {
            string report = ClosureReport.Build(audited, licenseCheck, notes);
            string reportPath = Path.GetFullPath(reportFile ?? Path.Combine(root, "artifacts", "audit", "dependencies.md"));
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
            File.WriteAllText(reportPath, report, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        output.WriteLine($"audit-deps: {audited.Count} projects audited, {allFindings.Count} findings");
        return allFindings.Count == 0 ? ExitOk : ExitFindings;
    }

    private static List<string> FindProjects(IEnumerable<string> paths)
    {
        List<string> projects = [];
        foreach (string path in paths)
        {
            if (File.Exists(path))
            {
                projects.Add(Path.GetFullPath(path));
            }
            else if (Directory.Exists(path))
            {
                Collect(Path.GetFullPath(path), projects);
            }
        }

        projects.Sort(StringComparer.Ordinal);
        return projects;
    }

    private static void Collect(string directory, List<string> projects)
    {
        projects.AddRange(Directory.EnumerateFiles(directory, "*.csproj", SearchOption.TopDirectoryOnly));
        foreach (string child in Directory.EnumerateDirectories(directory))
        {
            if (Array.IndexOf(s_skippedFolders, Path.GetFileName(child)) < 0)
            {
                Collect(child, projects);
            }
        }
    }

    private static string RelativePath(string root, string file)
    {
        return Path.GetRelativePath(root, file).Replace('\\', '/');
    }

    private static void WriteUsage(TextWriter output)
    {
        output.WriteLine("usage: powersharp-eng audit-deps [path...] [options]");
        output.WriteLine("  path                 project files or folders to audit (default: src and apps of the repository)");
        output.WriteLine("  --allowlist <file>   allow-list (default: eng/dependency-allowlist.json found from the current directory upwards)");
        output.WriteLine("  --decisions <file>   owner decisions (default: docs/decisions.md of the repository)");
        output.WriteLine("  --root <dir>         repository root (default: the parent of the allow-list's folder)");
        output.WriteLine("  --report <file>      closure report (default: artifacts/audit/dependencies.md)");
        output.WriteLine("  --no-report          do not write the closure report");
        output.WriteLine("  --packages <dir>     NuGet package folder to read .nuspec files from (repeatable; default: the folders restore recorded, NUGET_PACKAGES, ~/.nuget/packages)");
        output.WriteLine("  --allow-unrestored   skip projects without obj/project.assets.json instead of reporting them");
    }
}
