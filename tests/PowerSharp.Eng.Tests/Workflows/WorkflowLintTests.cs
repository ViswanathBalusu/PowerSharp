// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// T02.03.03 and TR-PLT-004: the workflow lint reports a missing or wrong top-level <c>permissions</c> block, broad or
/// unexplained job permissions, actions that are not pinned to a commit SHA (with a version comment) and a
/// <c>pull_request_target</c> workflow that checks out the pull request head. Each rule has fixture workflows for the
/// violation and the accepted form.
/// </summary>
[TestClass]
public sealed class WorkflowLintTests
{
    private const string Sha = "3d3c42e5aac5ba805825da76410c181273ba90b1";
    private const string File = ".github/workflows/fixture.yml";

    private static string[] Lint(string workflow)
    {
        return [.. WorkflowLint.CheckText(File, workflow).Select(static finding => finding.ToString())];
    }

    // ----- a clean workflow, local actions, block scalars -----

    [TestMethod]
    public void CleanWorkflow_HasNoFindings()
    {
        const string Workflow = """
            name: ci
            on:
              pull_request:
            permissions:
              contents: read
            jobs:
              build:
                runs-on: ubuntu-latest
                steps:
                  - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1
                    with:
                      persist-credentials: false
                  - run: dotnet build
            """;

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(Workflow));
    }

    [TestMethod]
    public void LocalActionAndLocalReusableWorkflow_AreAllowedWithoutAPin()
    {
        const string Workflow = """
            on: push
            permissions:
              contents: read
            jobs:
              call:
                uses: ./.github/workflows/reusable.yml
              steps:
                runs-on: ubuntu-latest
                steps:
                  - uses: ./.github/actions/setup
            """;

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(Workflow));
    }

    [TestMethod]
    public void TextInsideABlockScalar_IsNeverTreatedAsWorkflowSyntax()
    {
        const string Workflow = """
            on: push
            permissions:
              contents: read
            jobs:
              build:
                runs-on: ubuntu-latest
                steps:
                  - name: Print
                    run: |
                      echo "uses: actions/checkout@v4"
                      echo "permissions: write-all"
            """;

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(Workflow));
    }

    // ----- uses: pinning -----

    [TestMethod]
    [DataRow("actions/checkout@v4", "is pinned to 'v4'")]
    [DataRow("actions/checkout@v4.1.7", "is pinned to 'v4.1.7'")]
    [DataRow("actions/checkout@main", "is pinned to 'main'")]
    [DataRow("actions/checkout@3d3c42e", "is pinned to '3d3c42e'")]
    [DataRow("actions/checkout", "has no '@' reference")]
    public void UnpinnedAction_IsReportedAtItsLine(string reference, string detail)
    {
        string workflow = $"""
            on: push
            permissions:
              contents: read
            jobs:
              build:
                runs-on: ubuntu-latest
                steps:
                  - uses: {reference}
            """;

        string[] findings = Lint(workflow);

        Assert.HasCount(1, findings);
        StringAssert.StartsWith(findings[0], $"{File}:8: WF010: action '{reference}' {detail}", StringComparison.Ordinal);
    }

    [TestMethod]
    public void QuotedUsesAndUsesAfterAName_AreChecked()
    {
        const string Workflow = """
            on: push
            permissions:
              contents: read
            jobs:
              build:
                runs-on: ubuntu-latest
                steps:
                  - name: Check out
                    uses: "actions/checkout@v4"
            """;

        string[] findings = Lint(Workflow);

        Assert.HasCount(1, findings);
        StringAssert.StartsWith(findings[0], $"{File}:9: WF010:", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ShaPinnedActionWithoutAVersionComment_IsReported()
    {
        string workflow = $"""
            on: push
            permissions:
              contents: read
            jobs:
              build:
                runs-on: ubuntu-latest
                steps:
                  - uses: actions/checkout@{Sha}
                  - uses: actions/checkout@{Sha} # latest
                  - uses: actions/checkout@{Sha} # v7
            """;

        string[] findings = Lint(workflow);

        Assert.HasCount(3, findings);
        StringAssert.StartsWith(findings[0], $"{File}:8: WF011:", StringComparison.Ordinal);
        StringAssert.StartsWith(findings[1], $"{File}:9: WF011:", StringComparison.Ordinal);
        StringAssert.StartsWith(findings[2], $"{File}:10: WF011:", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("v7.0.1")]
    [DataRow("v7.0.1 (security fix)")]
    [DataRow("v1.2.3-rc.1")]
    public void ShaPinnedActionWithAVersionComment_IsAccepted(string comment)
    {
        string workflow = $"""
            on: push
            permissions:
              contents: read
            jobs:
              build:
                runs-on: ubuntu-latest
                steps:
                  - uses: actions/checkout@{Sha} # {comment}
            """;

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(workflow));
    }

    [TestMethod]
    public void DockerAction_NeedsADigest()
    {
        const string Digest = "sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        string workflow = $"""
            on: push
            permissions:
              contents: read
            jobs:
              build:
                runs-on: ubuntu-latest
                steps:
                  - uses: docker://alpine:3.20
                  - uses: docker://alpine@{Digest}
            """;

        string[] findings = Lint(workflow);

        Assert.HasCount(1, findings);
        StringAssert.StartsWith(findings[0], $"{File}:8: WF010: Docker action 'docker://alpine:3.20'", StringComparison.Ordinal);
    }

    [TestMethod]
    public void UsesInAComment_IsIgnored()
    {
        const string Workflow = """
            on: push
            permissions:
              contents: read
            jobs:
              build:
                runs-on: ubuntu-latest
                steps:
                  # uses: actions/checkout@v4
                  - run: echo hello # uses: actions/checkout@v4
            """;

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(Workflow));
    }

    // ----- top-level permissions -----

    [TestMethod]
    public void MissingTopLevelPermissions_IsReportedAtTheJobsKey()
    {
        const string Workflow = """
            on: push
            jobs:
              build:
                runs-on: ubuntu-latest
                steps:
                  - run: echo hello
            """;

        CollectionAssert.AreEqual(
            new[] { $"{File}:2: WF001: no top-level 'permissions:' block; add 'permissions:' with 'contents: read' and elevate per job only where needed" },
            Lint(Workflow));
    }

    [TestMethod]
    public void PermissionsOnlyInAJob_DoNotCountAsTopLevel()
    {
        const string Workflow = """
            on: push
            jobs:
              build:
                runs-on: ubuntu-latest
                permissions:
                  contents: read
                steps:
                  - run: echo hello
            """;

        string[] findings = Lint(Workflow);

        Assert.HasCount(1, findings);
        StringAssert.Contains(findings[0], "WF001", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("permissions: write-all", "'write-all'")]
    [DataRow("permissions: read-all", "'read-all'")]
    [DataRow("permissions: {}", "empty")]
    [DataRow("permissions:\n  contents: write", "'contents: write'")]
    [DataRow("permissions:\n  contents: read\n  packages: read", "'contents: read', 'packages: read'")]
    [DataRow("permissions:\n  pull-requests: read", "'pull-requests: read'")]
    public void TopLevelPermissionsOtherThanContentsRead_AreReported(string block, string described)
    {
        string workflow = "on: push\n" + block + "\njobs:\n  build:\n    runs-on: ubuntu-latest\n    steps:\n      - run: echo hello\n";

        string[] findings = Lint(workflow);

        Assert.HasCount(1, findings);
        Assert.AreEqual($"{File}:2: WF002: top-level permissions must be exactly 'contents: read' but are {described}", findings[0]);
    }

    [TestMethod]
    [DataRow("permissions: { contents: read }")]
    [DataRow("permissions:\n  contents: read # the repository is only read")]
    [DataRow("permissions:\n  contents: \"read\"")]
    public void TopLevelContentsRead_IsAcceptedInEveryYamlForm(string block)
    {
        string workflow = "on: push\n" + block + "\njobs:\n  build:\n    runs-on: ubuntu-latest\n    steps:\n      - run: echo hello\n";

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(workflow));
    }

    // ----- job permissions -----

    [TestMethod]
    public void JobPermissionsThatNameScopes_AreAcceptedWhenWriteIsExplained()
    {
        const string Workflow = """
            on: push
            permissions:
              contents: read
            jobs:
              pages:
                runs-on: ubuntu-latest
                # Publishing to GitHub Pages needs the OIDC token and write access to Pages.
                permissions:
                  pages: write
                  id-token: write
                steps:
                  - run: echo deploy
              label:
                runs-on: ubuntu-latest
                permissions:
                  pull-requests: write # adds the api-approved label
                  contents: read
                steps:
                  - run: echo label
              comment:
                runs-on: ubuntu-latest
                permissions:
                  # posts the failure summary
                  issues: write
                steps:
                  - run: echo comment
            """;

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(Workflow));
    }

    [TestMethod]
    public void JobWriteWithoutAnExplanation_IsReportedAtTheEntry()
    {
        const string Workflow = """
            on: push
            permissions:
              contents: read
            jobs:
              build:
                runs-on: ubuntu-latest
                permissions:
                  contents: read
                  packages: write
                steps:
                  - run: echo hello
            """;

        CollectionAssert.AreEqual(
            new[] { $"{File}:9: WF004: job elevates 'packages' to write without a comment that says why it is needed" },
            Lint(Workflow));
    }

    [TestMethod]
    [DataRow("write-all")]
    [DataRow("read-all")]
    public void BroadJobPermissions_AreReported(string word)
    {
        string workflow = $"""
            on: push
            permissions:
              contents: read
            jobs:
              build:
                runs-on: ubuntu-latest
                permissions: {word}
                steps:
                  - run: echo hello
            """;

        CollectionAssert.AreEqual(
            new[] { $"{File}:7: WF003: job permissions are '{word}'; list the scopes the job needs instead" },
            Lint(workflow));
    }

    [TestMethod]
    public void AJobKeyNamedPermissionsDeeperInTheJob_IsNotTheJobPermissions()
    {
        const string Workflow = """
            on: push
            permissions:
              contents: read
            jobs:
              build:
                runs-on: ubuntu-latest
                steps:
                  - uses: ./.github/actions/setup
                    with:
                      permissions: write-all
            """;

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(Workflow));
    }

    // ----- pull_request_target -----

    [TestMethod]
    public void PullRequestTargetCheckingOutThePullRequestHead_IsReported()
    {
        string workflow = """
            on:
              pull_request_target:
                types: [opened]
            permissions:
              contents: read
            jobs:
              build:
                runs-on: ubuntu-latest
                steps:
                  - name: Check out the pull request
                    uses: actions/checkout@@@SHA@@ # v7.0.1
                    with:
                      ref: ${{ github.event.pull_request.head.sha }}
                  - run: dotnet test
            """.Replace("@@SHA@@", Sha, StringComparison.Ordinal);

        CollectionAssert.AreEqual(
            new[] { $"{File}:13: WF020: a 'pull_request_target' workflow checks out the pull request code here; that code would run with the repository token and secrets. Check out the base, or use 'pull_request'" },
            Lint(workflow));
    }

    [TestMethod]
    [DataRow("ref: ${{ github.head_ref }}")]
    [DataRow("ref: refs/pull/${{ github.event.number }}/merge")]
    [DataRow("ref: ${{ github.event.pull_request.merge_commit_sha }}")]
    [DataRow("repository: ${{ github.event.pull_request.head.repo.full_name }}")]
    public void PullRequestTargetCheckout_OfOtherPullRequestReferences_IsReported(string line)
    {
        string workflow = $"""
            on: [pull_request_target]
            permissions:
              contents: read
            jobs:
              build:
                runs-on: ubuntu-latest
                steps:
                  - uses: actions/checkout@{Sha} # v7.0.1
                    with:
                      {line}
            """;

        string[] findings = Lint(workflow);

        Assert.HasCount(1, findings);
        StringAssert.StartsWith(findings[0], $"{File}:10: WF020:", StringComparison.Ordinal);
    }

    [TestMethod]
    public void PullRequestTargetCheckingOutTheBase_IsAccepted()
    {
        string workflow = """
            on:
              pull_request_target:
            permissions:
              contents: read
            jobs:
              label:
                runs-on: ubuntu-latest
                steps:
                  - uses: actions/checkout@@@SHA@@ # v7.0.1
                    with:
                      persist-credentials: false
                  - run: echo "${{ github.event.pull_request.number }}"
            """.Replace("@@SHA@@", Sha, StringComparison.Ordinal);

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(workflow));
    }

    [TestMethod]
    public void PullRequestHeadCheckout_InAPullRequestWorkflow_IsAccepted()
    {
        string workflow = """
            on: pull_request
            permissions:
              contents: read
            jobs:
              build:
                runs-on: ubuntu-latest
                steps:
                  - uses: actions/checkout@@@SHA@@ # v7.0.1
                    with:
                      ref: ${{ github.event.pull_request.head.sha }}
            """.Replace("@@SHA@@", Sha, StringComparison.Ordinal);

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(workflow));
    }

    [TestMethod]
    public void PullRequestTargetNamedOnlyInAnIfCondition_IsNotATrigger()
    {
        string workflow = """
            on: push
            permissions:
              contents: read
            jobs:
              build:
                if: github.event_name == 'pull_request_target'
                runs-on: ubuntu-latest
                steps:
                  - uses: actions/checkout@@@SHA@@ # v7.0.1
                    with:
                      ref: ${{ github.event.pull_request.head.sha }}
            """.Replace("@@SHA@@", Sha, StringComparison.Ordinal);

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(workflow));
    }

    // ----- ordering and several findings -----

    [TestMethod]
    public void Findings_AreOrderedByLine()
    {
        const string Workflow = """
            on: push
            permissions: write-all
            jobs:
              build:
                runs-on: ubuntu-latest
                steps:
                  - uses: actions/checkout@v4
                  - uses: actions/setup-dotnet@v5
            """;

        string[] findings = Lint(Workflow);

        Assert.HasCount(3, findings);
        StringAssert.StartsWith(findings[0], $"{File}:2: WF002:", StringComparison.Ordinal);
        StringAssert.StartsWith(findings[1], $"{File}:7: WF010:", StringComparison.Ordinal);
        StringAssert.StartsWith(findings[2], $"{File}:8: WF010:", StringComparison.Ordinal);
    }

    [TestMethod]
    public void WindowsLineEnds_GiveTheSameFindings()
    {
        const string Workflow = "on: push\njobs:\n  build:\n    runs-on: ubuntu-latest\n    steps:\n      - uses: actions/checkout@v4\n";

        CollectionAssert.AreEqual(Lint(Workflow), Lint(Workflow.Replace("\n", "\r\n", StringComparison.Ordinal)));
    }

    // ----- the command and the repository -----

    [TestMethod]
    public void Command_ReportsFindingsOfADirectoryAndExitsWithOne()
    {
        using TempFolder folder = new();
        folder.Write("workflows/bad.yml", "on: push\njobs:\n  build:\n    runs-on: ubuntu-latest\n    steps:\n      - uses: actions/checkout@v4\n");
        folder.Write("workflows/good.yaml", $"on: push\npermissions:\n  contents: read\njobs:\n  build:\n    runs-on: ubuntu-latest\n    steps:\n      - uses: actions/checkout@{Sha} # v7.0.1\n");
        folder.Write("workflows/notes.txt", "uses: actions/checkout@v4\n");
        using StringWriter output = new();
        using StringWriter error = new();

        int exitCode = new LintWorkflowsCommand().Run([folder.Combine("workflows")], output, error);

        Assert.AreEqual(1, exitCode);
        Assert.AreEqual(string.Empty, error.ToString());
        string text = output.ToString().Replace('\\', '/');
        StringAssert.Contains(text, "bad.yml:2: WF001:", StringComparison.Ordinal);
        StringAssert.Contains(text, "bad.yml:6: WF010:", StringComparison.Ordinal);
        Assert.IsFalse(text.Contains("good.yaml:", StringComparison.Ordinal));
        StringAssert.Contains(text, "lint-workflows: 2 files checked, 2 findings", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Command_ExitsWithZeroForACleanDirectory()
    {
        using TempFolder folder = new();
        folder.Write("workflows/good.yml", $"on: push\npermissions:\n  contents: read\njobs:\n  build:\n    runs-on: ubuntu-latest\n    steps:\n      - uses: actions/checkout@{Sha} # v7.0.1\n");
        using StringWriter output = new();
        using StringWriter error = new();

        int exitCode = new LintWorkflowsCommand().Run([folder.Combine("workflows")], output, error);

        Assert.AreEqual(0, exitCode);
        StringAssert.Contains(output.ToString(), "1 files checked, 0 findings", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Command_WithAMissingPathOrAnUnknownOption_ExitsWithTwo()
    {
        using StringWriter output = new();
        using StringWriter error = new();

        Assert.AreEqual(2, new LintWorkflowsCommand().Run([Path.Combine(Path.GetTempPath(), "psharp-no-such-workflows")], output, error));
        Assert.AreEqual(2, new LintWorkflowsCommand().Run(["--frobnicate"], output, error));
        StringAssert.Contains(error.ToString(), "unknown option '--frobnicate'", StringComparison.Ordinal);
    }

    [TestMethod]
    public void RepositoryWorkflows_PassTheLint()
    {
        WorkflowLintReport report = WorkflowLint.CheckPaths([RepoPaths.Combine(".github", "workflows")]);

        Assert.IsGreaterThan(0, report.FilesChecked, "the repository has at least ci.yml");
        CollectionAssert.AreEqual(Array.Empty<string>(), report.Findings.Select(static f => f.ToString()).ToArray());
    }
}
