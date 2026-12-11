// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Dependencies;

/// <summary>One violation reported by the dependency audit. It prints as <c>Project: message; chain: A → B 1.0</c>.</summary>
internal sealed class AuditFinding
{
    public AuditFinding(string project, string message)
    {
        Project = project;
        Message = message;
    }

    /// <summary>The audited project.</summary>
    public string Project { get; }

    /// <summary>The rest of the line after <c>Project: </c>.</summary>
    public string Message { get; }

    public override string ToString()
    {
        return Project + ": " + Message;
    }
}

/// <summary>
/// Applies the scope rules of the allow-list to a runtime closure (FR-PLT-001, FR-PLT-002, FR-PLT-007, T02.02.03):
/// runtime entries allowed in <c>*</c> pass everywhere, package-scoped entries pass in their named projects and in
/// projects that reach the dependency through one of them, <c>build</c> entries fail in any runtime closure and
/// packages without an entry fail. Shared frameworks and licenses are checked by <see cref="FrameworkReferenceAudit"/>
/// and <see cref="LicenseCheck"/>.
/// </summary>
internal sealed class DependencyAudit
{
    private readonly AllowList _allowList;

    public DependencyAudit(AllowList allowList)
    {
        _allowList = allowList;
    }

    /// <summary>Returns one finding per package of the closure that breaks a rule, sorted by package name and version.</summary>
    public IReadOnlyList<AuditFinding> Audit(RuntimeClosure closure)
    {
        List<AuditFinding> findings = [];
        foreach (ClosureItem package in closure.Packages)
        {
            string? reason = Check(closure, package);
            if (reason is not null)
            {
                findings.Add(new AuditFinding(closure.ProjectName, $"{package.Display} not allowed ({reason}); chain: {package.ChainText}"));
            }
        }

        return findings;
    }

    private string? Check(RuntimeClosure closure, ClosureItem package)
    {
        AllowListEntry? entry = _allowList.Find(AllowListKind.Package, package.Name);
        if (entry is null)
        {
            return "not in allow-list";
        }

        if (entry.Scope == AllowListScope.Build)
        {
            return "build-time package in a runtime closure";
        }

        if (entry.IsAllowedEverywhere || closure.IsAllowedByScope(entry, [package.Key]))
        {
            return null;
        }

        return "allowed only in " + entry.DescribeAllowedIn();
    }
}
