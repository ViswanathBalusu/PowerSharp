// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Dependencies;

/// <summary>
/// Audits the shared framework references of a project like packages (FR-PLT-006, T02.02.04): <c>Microsoft.NETCore.App</c>
/// is accepted everywhere, <c>Microsoft.AspNetCore.App</c> only in the projects named by its allow-list entry (and in
/// projects that reach it through one of them), any other framework such as <c>Microsoft.WindowsDesktop.App</c> fails.
/// </summary>
internal sealed class FrameworkReferenceAudit
{
    private readonly AllowList _allowList;

    public FrameworkReferenceAudit(AllowList allowList)
    {
        _allowList = allowList;
    }

    /// <summary>Returns one finding per framework reference that is not allowed for the project.</summary>
    public IReadOnlyList<AuditFinding> Audit(RuntimeClosure closure)
    {
        List<AuditFinding> findings = [];
        foreach (ClosureFrameworkReference reference in closure.FrameworkReferences)
        {
            string? reason = Check(closure, reference);
            if (reason is not null)
            {
                findings.Add(new AuditFinding(closure.ProjectName, $"framework reference {reference.Name} not allowed ({reason}); chain: {reference.ChainText}"));
            }
        }

        return findings;
    }

    private string? Check(RuntimeClosure closure, ClosureFrameworkReference reference)
    {
        AllowListEntry? entry = _allowList.Find(AllowListKind.Framework, reference.Name);
        if (entry is null)
        {
            return "not in allow-list";
        }

        if (entry.IsAllowedEverywhere || closure.IsAllowedByScope(entry, reference.HolderKeys))
        {
            return null;
        }

        return "allowed only in " + entry.DescribeAllowedIn();
    }
}
