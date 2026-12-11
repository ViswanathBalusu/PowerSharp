// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Eng.Dependencies;

/// <summary>The audited closure of one project with its findings, as input of <see cref="ClosureReport"/>.</summary>
internal sealed class AuditedProject
{
    public AuditedProject(RuntimeClosure closure, IReadOnlyList<AuditFinding> findings)
    {
        Closure = closure;
        Findings = findings;
    }

    public RuntimeClosure Closure { get; }

    public IReadOnlyList<AuditFinding> Findings { get; }
}

/// <summary>
/// Writes <c>artifacts/audit/dependencies.md</c> (T02.02.03): one section per library with its packages, versions,
/// licenses and the shortest chain that brings each one in. The text is deterministic: sorted, LF line endings and
/// no timestamps, so that two runs on the same restore produce identical files.
/// </summary>
internal static class ClosureReport
{
    /// <summary>The path of the report relative to the repository root.</summary>
    public const string DefaultRelativePath = "artifacts/audit/dependencies.md";

    public static string Build(IEnumerable<AuditedProject> projects, LicenseCheck licenses, IReadOnlyList<string> notes)
    {
        List<AuditedProject> sorted = [.. projects.OrderBy(static project => project.Closure.ProjectName, StringComparer.OrdinalIgnoreCase)];
        StringBuilder text = new();
        text.Append("# Runtime dependency closures\n\n");
        text.Append("Written by `powersharp-eng audit-deps` (spec 02 section 2, FR-PLT-005). Each section lists the packages that end up in the runtime closure of one library or application, the license their `.nuspec` declares, and the shortest chain of references that brings them in. Packages that are private to the project (`PrivateAssets=\"all\"`, analyzers, build tooling) are not part of a runtime closure and are not listed.\n\n");

        foreach (string note in notes)
        {
            text.Append("- ").Append(note).Append('\n');
        }

        if (notes.Count > 0)
        {
            text.Append('\n');
        }

        text.Append("| Project | Packages | Project references | Framework references | Findings |\n");
        text.Append("|---|---:|---:|---|---:|\n");
        foreach (AuditedProject project in sorted)
        {
            RuntimeClosure closure = project.Closure;
            text.Append("| ").Append(closure.ProjectName)
                .Append(" | ").Append(Count(closure.Packages.Count()))
                .Append(" | ").Append(Count(closure.Projects.Count()))
                .Append(" | ").Append(string.Join(", ", closure.FrameworkReferences.Select(static reference => reference.Name)))
                .Append(" | ").Append(Count(project.Findings.Count))
                .Append(" |\n");
        }

        foreach (AuditedProject project in sorted)
        {
            AppendProject(text, project, licenses);
        }

        return text.ToString();
    }

    private static void AppendProject(StringBuilder text, AuditedProject project, LicenseCheck licenses)
    {
        RuntimeClosure closure = project.Closure;
        text.Append("\n## ").Append(closure.ProjectName).Append("\n\n");

        List<ClosureItem> packages = [.. closure.Packages];
        if (packages.Count == 0)
        {
            text.Append("No package dependencies.\n");
        }
        else
        {
            text.Append("| Package | Version | License | Chain |\n");
            text.Append("|---|---|---|---|\n");
            foreach (ClosureItem package in packages)
            {
                PackageLicense license = licenses.ReadLicense(closure, package);
                text.Append("| ").Append(package.Name)
                    .Append(" | ").Append(package.Version)
                    .Append(" | ").Append(license.Describe())
                    .Append(" | ").Append(package.ChainText)
                    .Append(" |\n");
            }
        }

        List<ClosureItem> projects = [.. closure.Projects];
        if (projects.Count > 0)
        {
            text.Append("\nProject references: ").Append(string.Join(", ", projects.Select(static item => item.Name))).Append('\n');
        }

        text.Append("\nFramework references: ")
            .Append(closure.FrameworkReferences.Count == 0 ? "none" : string.Join(", ", closure.FrameworkReferences.Select(static reference => reference.Name)))
            .Append('\n');

        if (project.Findings.Count > 0)
        {
            text.Append("\nFindings:\n\n");
            foreach (AuditFinding finding in project.Findings)
            {
                text.Append("- ").Append(finding.Message).Append('\n');
            }
        }
    }

    private static string Count(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
