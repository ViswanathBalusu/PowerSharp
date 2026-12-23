// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// T36.02.09 and FR-TST-500: hostile corpus files and fuzz findings are fetched only in a job without network access and
/// without secrets (WF030, WF031), never published to a public place (WF032) and never committed (WF033). Each rule has
/// fixture workflows for the violation and the accepted form.
/// </summary>
[TestClass]
public sealed class HostileCorpusJobTests
{
    private const string File = ".github/workflows/fuzz.yml";

    private const string Header = """
        name: fuzz
        on:
          schedule:
            - cron: "0 3 * * *"
        permissions:
          contents: read
        """;

    private static string[] Lint(string jobs)
    {
        string workflow = Header + "\n" + jobs;
        return [.. WorkflowLint.CheckText(File, workflow).Select(static finding => finding.ToString())];
    }

    private static string[] LintWhole(string workflow)
    {
        return [.. WorkflowLint.CheckText(File, workflow).Select(static finding => finding.ToString())];
    }

    // ----- the accepted forms -----

    [TestMethod]
    public void CompliantJob_FetchesInADockerRunWithoutNetwork_IsAccepted()
    {
        const string Jobs = """
            jobs:
              hostile-files:
                runs-on: ubuntu-latest
                steps:
                  - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1
                    with:
                      persist-credentials: false
                  - name: Fetch and process the hostile group without network
                    run: |
                      mkdir -p corpus/.cache
                      docker run --rm --network none \
                        -v "$CORPUS_STORE:/store:ro" -v "$PWD:/work" ghcr.io/example/powersharp-fuzz@sha256:0000000000000000000000000000000000000000000000000000000000000000 \
                        sh -c "powersharp-corpus fetch --store /store --group hostile && powersharp-fuzz run --target package"
                      echo "done"
            """;

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(Jobs));
    }

    [TestMethod]
    public void CompliantJob_WithAContainerWithoutNetwork_AcceptsAnyStep()
    {
        const string Jobs = """
            jobs:
              hostile-files:
                runs-on: ubuntu-latest
                container:
                  image: ghcr.io/example/powersharp-fuzz@sha256:0000000000000000000000000000000000000000000000000000000000000000
                  options: --cpus 2 --network none
                steps:
                  - run: dotnet run --project tools/corpus -c Release -- fetch --store /store --group hostile
                  - run: dotnet run --project fuzz/PowerSharp.Fuzz -c Release
            """;

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(Jobs));
    }

    [TestMethod]
    public void JobWithAContainerWithoutNetwork_AcceptsADownloadOfFindings()
    {
        const string Jobs = """
            jobs:
              triage:
                runs-on: ubuntu-latest
                container:
                  image: ghcr.io/example/triage@sha256:0000000000000000000000000000000000000000000000000000000000000000
                  options: --network=none
                steps:
                  - uses: actions/download-artifact@d3f86a106a0bac45b974a628896c90dbdf5c8093 # v4.3.0
                    with:
                      name: fuzz-findings
            """;

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(Jobs));
    }

    [TestMethod]
    public void FetchOfAnotherGroupOrSubset_IsNotHostile_AndMayUseNetworkAndSecrets()
    {
        const string Jobs = """
            jobs:
              roundtrip:
                runs-on: ubuntu-latest
                steps:
                  - name: Fetch the M1 subset
                    env:
                      POWERSHARP_CORPUS_STORE_QUERY: ${{ secrets.CORPUS_READ_QUERY }}
                    run: dotnet run --project tools/corpus -c Release -- fetch --subset m1-roundtrip
                  - name: Fetch everything except the hostile group
                    env:
                      POWERSHARP_CORPUS_STORE_QUERY: ${{ secrets.CORPUS_READ_QUERY }}
                    run: powersharp-corpus fetch --query "format:pptx and not hostile"
                  - name: Fetch with an exclusion
                    run: powersharp-corpus fetch --group m365 --exclude-group hostile
                  - name: Validate only
                    run: powersharp-corpus validate
            """;

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(Jobs));
    }

    [TestMethod]
    public void WordHostileInAComment_OrInAnotherCommand_IsNotAFetch()
    {
        const string Jobs = """
            jobs:
              build:
                runs-on: ubuntu-latest
                steps:
                  # powersharp-corpus fetch --group hostile (done in the sandbox job)
                  - run: |
                      # powersharp-corpus fetch --group hostile
                      echo "hostile files are fetched in the fuzz job"
                      dotnet build
            """;

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(Jobs));
    }

    // ----- WF030: secrets -----

    [TestMethod]
    public void HostileFetch_InAJobWithSecrets_IsWF030()
    {
        const string Jobs = """
            jobs:
              hostile-files:
                runs-on: ubuntu-latest
                container:
                  image: ghcr.io/example/powersharp-fuzz@sha256:0000000000000000000000000000000000000000000000000000000000000000
                  options: --network none
                steps:
                  - name: Fetch
                    env:
                      POWERSHARP_CORPUS_STORE_QUERY: ${{ secrets.CORPUS_READ_QUERY }}
                    run: powersharp-corpus fetch --group hostile
            """;

        string[] expected = [
            ".github/workflows/fuzz.yml:16: WF030: the job fetches hostile corpus files or fuzz findings (line 17) and must not have the 'secrets' context or the job token (FR-TST-500); fetch them in a job without secrets and without credentials in 'env'",
        ];

        CollectionAssert.AreEqual(expected, Lint(Jobs));
    }

    [TestMethod]
    public void HostileFetch_WithATopLevelEnvThatReadsSecrets_IsWF030()
    {
        const string Workflow = """
            name: fuzz
            on: workflow_dispatch
            permissions:
              contents: read
            env:
              TOKEN: ${{ secrets.STORE_TOKEN }}
            jobs:
              hostile-files:
                runs-on: ubuntu-latest
                container:
                  image: ghcr.io/example/powersharp-fuzz@sha256:0000000000000000000000000000000000000000000000000000000000000000
                  options: --network none
                steps:
                  - run: powersharp-corpus fetch --group hostile
            """;

        string[] findings = LintWhole(Workflow);

        Assert.HasCount(1, findings);
        StringAssert.StartsWith(findings[0], ".github/workflows/fuzz.yml:6: WF030:", StringComparison.Ordinal);
    }

    [TestMethod]
    public void HostileFetch_WithTheJobToken_IsWF030()
    {
        const string Jobs = """
            jobs:
              hostile-files:
                runs-on: ubuntu-latest
                container:
                  image: ghcr.io/example/powersharp-fuzz@sha256:0000000000000000000000000000000000000000000000000000000000000000
                  options: --network none
                steps:
                  - run: |
                      powersharp-corpus fetch --group hostile
                      echo "${{ github.token }}" > /dev/null
            """;

        string[] findings = Lint(Jobs);

        Assert.HasCount(1, findings);
        StringAssert.Contains(findings[0], "WF030", StringComparison.Ordinal);
    }

    [TestMethod]
    public void SecretsInAnotherJob_DoNotAffectTheHostileJob()
    {
        const string Jobs = """
            jobs:
              publish:
                runs-on: ubuntu-latest
                steps:
                  - run: echo "${{ secrets.TOKEN }}" > /dev/null
              hostile-files:
                runs-on: ubuntu-latest
                container:
                  image: ghcr.io/example/powersharp-fuzz@sha256:0000000000000000000000000000000000000000000000000000000000000000
                  options: --network none
                steps:
                  - run: powersharp-corpus fetch --group hostile
            """;

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(Jobs));
    }

    // ----- WF031: network -----

    [TestMethod]
    public void HostileFetch_InAJobWithNetwork_IsWF031()
    {
        const string Jobs = """
            jobs:
              hostile-files:
                runs-on: ubuntu-latest
                steps:
                  - name: Fetch
                    run: dotnet run --project tools/corpus -c Release -- fetch --group hostile
            """;

        string[] expected = [
            ".github/workflows/fuzz.yml:12: WF031: this command fetches hostile corpus files or fuzz findings and it runs on the runner with network access; run it with 'docker run --network none', or give the job a 'container:' with 'options: --network none' (FR-TST-500)",
        ];

        CollectionAssert.AreEqual(expected, Lint(Jobs));
    }

    [TestMethod]
    public void FetchWithoutASelection_DownloadsTheHostileGroup_AndIsWF031()
    {
        const string Jobs = """
            jobs:
              corpus:
                runs-on: ubuntu-latest
                steps:
                  - run: powersharp-corpus fetch
            """;

        string[] findings = Lint(Jobs);

        Assert.HasCount(1, findings);
        StringAssert.Contains(findings[0], "WF031", StringComparison.Ordinal);
    }

    [TestMethod]
    public void HostileFetch_InADockerRunThatKeepsTheNetwork_IsWF031()
    {
        const string Jobs = """
            jobs:
              hostile-files:
                runs-on: ubuntu-latest
                steps:
                  - run: docker run --rm -v "$STORE:/store:ro" example/fuzz powersharp-corpus fetch --store /store --group hostile
                  - run: docker run --rm --network none --network bridge example/fuzz powersharp-corpus fetch --group hostile
            """;

        string[] findings = Lint(Jobs);

        Assert.HasCount(2, findings);
        StringAssert.Contains(findings[0], "its container has network access", StringComparison.Ordinal);
        StringAssert.Contains(findings[1], "its container has network access", StringComparison.Ordinal);
    }

    [TestMethod]
    public void HostileFetch_AfterAndAndWithTheContainerOnTheOtherSide_IsWF031()
    {
        const string Jobs = """
            jobs:
              hostile-files:
                runs-on: ubuntu-latest
                steps:
                  - run: docker run --rm --network none example/fuzz true && powersharp-corpus fetch --group hostile
            """;

        string[] findings = Lint(Jobs);

        Assert.HasCount(1, findings);
        StringAssert.Contains(findings[0], "runs on the runner with network access", StringComparison.Ordinal);
    }

    [TestMethod]
    public void HostileJob_WithAHostCommandThatIsNotInert_IsWF031()
    {
        const string Jobs = """
            jobs:
              hostile-files:
                runs-on: ubuntu-latest
                steps:
                  - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1
                    with:
                      persist-credentials: false
                  - run: docker run --rm --network none example/fuzz powersharp-corpus fetch --store /store --group hostile
                  - run: dotnet test tests/PowerSharp.Conformance
            """;

        string[] expected = [
            ".github/workflows/fuzz.yml:15: WF031: this command runs in a job that fetches hostile corpus files or fuzz findings (line 14) and it runs on the runner with network access; run it with 'docker run --network none', or give the job a 'container:' with 'options: --network none' (FR-TST-500)",
        ];

        CollectionAssert.AreEqual(expected, Lint(Jobs));
    }

    [TestMethod]
    public void DownloadOfFuzzFindings_WithoutAContainerWithoutNetwork_IsWF031()
    {
        const string Jobs = """
            jobs:
              triage:
                runs-on: ubuntu-latest
                steps:
                  - uses: actions/download-artifact@d3f86a106a0bac45b974a628896c90dbdf5c8093 # v4.3.0
                    with:
                      name: fuzz-findings
                  - run: gh run download 12345 --name fuzz-findings
            """;

        string[] findings = Lint(Jobs);

        Assert.HasCount(2, findings);
        StringAssert.Contains(findings[0], ".github/workflows/fuzz.yml:11: WF031", StringComparison.Ordinal);
        StringAssert.Contains(findings[1], ".github/workflows/fuzz.yml:14: WF031", StringComparison.Ordinal);
    }

    [TestMethod]
    public void DownloadOfAnotherArtifact_IsNotAFetchOfFindings()
    {
        const string Jobs = """
            jobs:
              report:
                runs-on: ubuntu-latest
                steps:
                  - uses: actions/download-artifact@d3f86a106a0bac45b974a628896c90dbdf5c8093 # v4.3.0
                    with:
                      name: test-results-linux-x64
                  - run: gh run download 12345 --name test-results-linux-x64
            """;

        CollectionAssert.AreEqual(Array.Empty<string>(), Lint(Jobs));
    }

    // ----- WF032 and WF033: public uploads and commits -----

    [TestMethod]
    public void UploadOfAFinding_ToAPublicArtifact_IsWF032()
    {
        const string Jobs = """
            jobs:
              fuzz:
                runs-on: ubuntu-latest
                steps:
                  - name: Upload the findings
                    if: failure()
                    uses: actions/upload-artifact@cf430e030ddbb5b0abf93d22962f4752f3646cd9 # v7.0.2
                    with:
                      name: results
                      path: |
                        artifacts/test-results/**
                        fuzz/findings/**
            """;

        string[] expected = [
            ".github/workflows/fuzz.yml:18: WF032: 'actions/upload-artifact' would publish hostile corpus files or fuzz findings ('fuzz/findings/**') to a public place; they stay in the private artifact store and are referenced by corpus ID only (FR-TST-500, FR-TST-483)",
        ];

        CollectionAssert.AreEqual(expected, Lint(Jobs));
    }

    [TestMethod]
    public void UploadOfTheCorpusCacheOrAHostileName_IsWF032()
    {
        const string Jobs = """
            jobs:
              fuzz:
                runs-on: ubuntu-latest
                steps:
                  - uses: actions/upload-artifact@cf430e030ddbb5b0abf93d22962f4752f3646cd9 # v7.0.2
                    with:
                      name: cache
                      path: corpus/.cache
                  - uses: actions/upload-artifact@cf430e030ddbb5b0abf93d22962f4752f3646cd9 # v7.0.2
                    with:
                      name: hostile-results
                      path: artifacts/out
                  - uses: actions/upload-artifact@cf430e030ddbb5b0abf93d22962f4752f3646cd9 # v7.0.2
                    with:
                      name: test-results
                      path: artifacts/test-results
            """;

        string[] findings = Lint(Jobs);

        Assert.HasCount(2, findings);
        StringAssert.StartsWith(findings[0], ".github/workflows/fuzz.yml:14: WF032:", StringComparison.Ordinal);
        StringAssert.StartsWith(findings[1], ".github/workflows/fuzz.yml:17: WF032:", StringComparison.Ordinal);
    }

    [TestMethod]
    public void PublishingAFindingWithTheGitHubCli_IsWF032()
    {
        const string Jobs = """
            jobs:
              triage:
                runs-on: ubuntu-latest
                steps:
                  - run: gh issue create --title "Fuzz finding" --body-file fuzz/findings/package/ab12/stack.txt
                  - run: gh issue create --title "Fuzz finding" --body "target package, signature ab12, corpus ID hostile/zip-bomb-01"
            """;

        string[] findings = Lint(Jobs);

        Assert.HasCount(1, findings, "a corpus ID is a reference, not content");
        StringAssert.StartsWith(findings[0], ".github/workflows/fuzz.yml:11: WF032:", StringComparison.Ordinal);
    }

    [TestMethod]
    public void StagingOrCommittingAFinding_IsWF033()
    {
        const string Jobs = """
            jobs:
              triage:
                runs-on: ubuntu-latest
                steps:
                  - run: |
                      git add fuzz/findings/package/ab12/minimized.bin
                      git commit -m "Add finding"
                  - run: git add -f corpus/.cache && git commit -m cache
                  - run: git add docs/dev/building.md
            """;

        string[] findings = Lint(Jobs);

        Assert.HasCount(2, findings);
        StringAssert.StartsWith(findings[0], ".github/workflows/fuzz.yml:12: WF033:", StringComparison.Ordinal);
        StringAssert.StartsWith(findings[1], ".github/workflows/fuzz.yml:14: WF033:", StringComparison.Ordinal);
    }

    // ----- the repository -----

    [TestMethod]
    public void RepositoryWorkflows_HaveNoHostileCorpusFindings()
    {
        WorkflowLintReport report = WorkflowLint.CheckPaths([RepoPaths.Combine(".github", "workflows")]);

        string[] hostile = [.. report.Findings.Where(static f => f.Code is WorkflowLint.HostileFetchWithSecrets or WorkflowLint.HostileFetchWithNetwork or WorkflowLint.HostilePublicUpload or WorkflowLint.HostileCommit).Select(static f => f.ToString())];
        Assert.IsGreaterThan(0, report.FilesChecked);
        CollectionAssert.AreEqual(Array.Empty<string>(), hostile);
    }

    [TestMethod]
    public void Gitignore_KeepsTheCorpusCacheAndFuzzFindingsOutOfGit()
    {
        string[] ignored = [.. System.IO.File.ReadAllLines(RepoPaths.Combine(".gitignore")).Select(static l => l.Trim())];

        CollectionAssert.Contains(ignored, "corpus/.cache/");
        CollectionAssert.Contains(ignored, "fuzz/findings/");
    }

    [TestMethod]
    public void Repository_HoldsNoCorpusFilesOrFuzzFindings()
    {
        // The scripts that make fixtures are source code; the files they make stay out of the repository.
        string[] allowedExtensions = [".json", ".txt", ".md", ".tsv", ".ps1", ".py"];
        string corpus = RepoPaths.Combine("corpus");
        string[] unexpected =
        [
            .. Directory.EnumerateFiles(corpus, "*", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(corpus, file).Replace('\\', '/'))
                .Where(static relative => !relative.StartsWith(".cache/", StringComparison.Ordinal))
                .Where(relative => !allowedExtensions.Contains(Path.GetExtension(relative), StringComparer.OrdinalIgnoreCase))
                // The cases that the SmartArt script builds its decks from; an XML file elsewhere could be a flat presentation.
                .Where(static relative => !(relative.StartsWith("smartart/build/", StringComparison.Ordinal) && relative.EndsWith(".xml", StringComparison.Ordinal)))
                .Order(StringComparer.Ordinal),
        ];

        CollectionAssert.AreEqual(Array.Empty<string>(), unexpected, "corpus/ holds only manifests, subset lists, known issues, text expectation tables and fixture scripts (FR-TST-040, FR-TST-500)");
        Assert.IsFalse(Directory.Exists(RepoPaths.Combine("fuzz", "findings")), "fuzz findings are never committed (FR-TST-500)");
    }
}
