// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Native;

/// <summary>
/// T02.07.03 (FR-PLT-031, FR-PLT-036, FR-PLT-037) and the <c>native</c> workflow of T02.07.02: the policy files of the supply chain.
/// <c>cargo deny</c> and <c>cargo about</c> run in the workflow; these tests keep the files consistent with each other and with the spec
/// where no Rust tool is needed.
/// </summary>
[TestClass]
public sealed class NativeSupplyChainTests
{
    private static readonly string[] s_allowedLicenses = ["MIT", "Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "Zlib", "ISC", "Unicode-3.0"];

    private static string[] SpecAllowedLicenses()
    {
        // Spec 02 section 2.3 lists them as "MIT, Apache-2.0, BSD-2/3-Clause, Zlib, ISC or Unicode-3.0"; spec 26 FR-NAT-210 spells them out.
        string spec = File.ReadAllText(RepoPaths.Combine("docs", "spec", "26-native-core.md"));
        Match row = Regex.Match(spec, @"\| FR-NAT-210 \|[^\n]*MIT, Apache-2\.0, BSD-2-Clause, BSD-3-Clause, Zlib, ISC or Unicode-3\.0");
        Assert.IsTrue(row.Success, "FR-NAT-210 changed: update the license list of deny.toml, about.toml and this test");
        return s_allowedLicenses;
    }

    [TestMethod]
    public void DenyTomlAllowsExactlyTheLicensesOfTheSpec()
    {
        string deny = NativeFiles.Read("deny.toml");

        List<string> allowed = NativeFiles.StringArray(deny, "allow", "licenses");

        CollectionAssert.AreEquivalent(SpecAllowedLicenses(), allowed);
        Assert.IsFalse(Regex.IsMatch(deny, @"(?m)^exceptions\s*=\s*\[\s*\{"), "there are no license exceptions");
    }

    [TestMethod]
    public void AboutTomlAcceptsTheSameLicensesAsDenyToml()
    {
        List<string> deny = NativeFiles.StringArray(NativeFiles.Read("deny.toml"), "allow", "licenses");
        List<string> about = NativeFiles.StringArray(NativeFiles.Read("about.toml"), "accepted");

        CollectionAssert.AreEquivalent(deny, about);
    }

    [TestMethod]
    public void DenyTomlDeniesAdvisoriesGitSourcesAndUnknownRegistriesAndWarnsOnDuplicates()
    {
        string deny = NativeFiles.Read("deny.toml");

        List<string> advisories = NativeFiles.Section(deny, "advisories");
        List<string> sources = NativeFiles.Section(deny, "sources");
        List<string> bans = NativeFiles.Section(deny, "bans");

        Assert.AreEqual("\"deny\"", NativeFiles.Value(advisories, "yanked"));
        Assert.AreEqual("[]", NativeFiles.Value(advisories, "ignore"), "an ignored advisory needs a reviewed pull request that adds it");
        Assert.AreEqual("\"deny\"", NativeFiles.Value(sources, "unknown-git"));
        Assert.AreEqual("\"deny\"", NativeFiles.Value(sources, "unknown-registry"));
        Assert.AreEqual("[]", NativeFiles.Value(sources, "allow-git"));
        Assert.AreEqual("[\"https://github.com/rust-lang/crates.io-index\"]", NativeFiles.Value(sources, "allow-registry"));
        Assert.AreEqual("\"warn\"", NativeFiles.Value(bans, "multiple-versions"));
        Assert.AreEqual("\"deny\"", NativeFiles.Value(bans, "wildcards"));
        foreach (string banned in new[] { "reqwest", "tokio", "rayon", "openssl-sys", "memmap2" })
        {
            StringAssert.Contains(deny, "crate = \"" + banned + "\"", StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void NoManifestOfTheWorkspaceHasAGitDependencyOrAPathOutsideTheWorkspace()
    {
        string root = Path.GetFullPath(NativeFiles.Root) + Path.DirectorySeparatorChar;
        List<string> manifests = [.. Directory.EnumerateFiles(NativeFiles.Root, "Cargo.toml", SearchOption.AllDirectories).Where(static file => !file.Contains(Path.DirectorySeparatorChar + "target" + Path.DirectorySeparatorChar, StringComparison.Ordinal))];
        Assert.IsGreaterThanOrEqualTo(11, manifests.Count);

        foreach (string manifest in manifests)
        {
            string text = File.ReadAllText(manifest);
            Assert.IsFalse(Regex.IsMatch(text, @"(?m)^[^#\n]*\bgit\s*="), manifest + " has a git dependency");
            Assert.IsFalse(Regex.IsMatch(text, @"(?m)^[^#\n]*\bregistry\s*="), manifest + " names another registry");
            foreach (Match match in Regex.Matches(text, @"(?m)^[^#\n]*\bpath\s*=\s*""([^""]+)"""))
            {
                string target = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(manifest)!, match.Groups[1].Value)) + Path.DirectorySeparatorChar;
                StringAssert.StartsWith(target, root, StringComparison.Ordinal, $"{manifest}: path '{match.Groups[1].Value}' leaves the workspace");
            }
        }
    }

    [TestMethod]
    public void TheNoticesFileMatchesTheTemplateForAnEmptyThirdPartyGraph()
    {
        string notices = NativeFiles.Read("THIRD-PARTY-NOTICES.txt");
        string template = NativeFiles.Read("about.hbs");
        string lockfile = NativeFiles.Read("Cargo.lock");

        // The template renders its {{else}} branch when there is no license: head, the text between the last {{else}} and the last {{/if}}, tail.
        int elseIndex = template.LastIndexOf("{{else}}", StringComparison.Ordinal);
        int endIndex = template.LastIndexOf("{{/if}}", StringComparison.Ordinal);
        Assert.IsTrue(elseIndex > 0 && endIndex > elseIndex, "about.hbs has no {{else}} branch for an empty graph");
        string head = template[..template.IndexOf("{{#if licenses}}", StringComparison.Ordinal)];
        string empty = template[(elseIndex + "{{else}}".Length)..endIndex];
        string tail = template[(endIndex + "{{/if}}".Length)..];
        Assert.AreEqual(head + empty + tail, notices, "regenerate THIRD-PARTY-NOTICES.txt with cargo about generate");

        Assert.IsTrue(notices.EndsWith('\n'));
        Assert.IsFalse(notices.Contains('\r', StringComparison.Ordinal));
        Assert.IsFalse(Regex.IsMatch(lockfile, @"(?m)^source = "), "Cargo.lock has third-party crates: regenerate the notices with cargo about");
        StringAssert.Contains(template, "{{{text}}}", StringComparison.Ordinal);
    }

    [TestMethod]
    public void AboutTomlIgnoresTheWorkspaceCratesAndDevDependencies()
    {
        string about = NativeFiles.Read("about.toml");

        StringAssert.Contains(about, "private = { ignore = true }", StringComparison.Ordinal);
        StringAssert.Contains(about, "ignore-dev-dependencies = true", StringComparison.Ordinal);
        StringAssert.Contains(about, "ignore-build-dependencies = false", StringComparison.Ordinal);
    }

    // ----- the native workflow -----

    private static string Workflow => File.ReadAllText(RepoPaths.Combine(".github", "workflows", "native.yml"));

    [TestMethod]
    public void TheNativeWorkflowPassesTheWorkflowLint()
    {
        string[] findings = [.. WorkflowLint.CheckText(".github/workflows/native.yml", Workflow).Select(static finding => finding.ToString())];

        Expect.Sequence(findings);
    }

    [TestMethod]
    public void TheNativeWorkflowRunsTheChecksOfTheStories()
    {
        string workflow = Workflow;

        foreach (string expected in new[]
        {
            "cargo fmt --all --check",
            "cargo clippy --workspace --all-targets --locked -- -D warnings",
            "cargo test --workspace --locked",
            "native-double-build --rid \"${{ matrix.rid }}\"",
            "cargo deny --locked check --config deny.toml",
            "cargo about generate --workspace --locked --fail --config about.toml --output-file THIRD-PARTY-NOTICES.txt about.hbs",
            "git diff --exit-code -- native/THIRD-PARTY-NOTICES.txt",
            "--locked",
            "RUSTUP_TOOLCHAIN=",
        })
        {
            StringAssert.Contains(workflow, expected, StringComparison.Ordinal);
        }

        foreach (string rid in new[] { "linux-x64", "linux-arm64", "win-x64", "osx-arm64" })
        {
            Assert.AreEqual(2, Regex.Count(workflow, "rid: " + Regex.Escape(rid)), rid + " must be in the checks and the reproducibility matrix");
        }

        Assert.IsTrue(Regex.IsMatch(workflow, @"(?m)^permissions:\s*\n  contents: read\s*$"));
        Assert.IsFalse(Regex.IsMatch(workflow, "pull_request_target"));
        Assert.IsFalse(Regex.IsMatch(workflow, @"\$\{\{\s*secrets\."));
    }

    [TestMethod]
    public void TheNativeWorkflowPinsTheSameActionsAsCi()
    {
        string ci = File.ReadAllText(RepoPaths.Combine(".github", "workflows", "ci.yml"));

        foreach (Match match in Regex.Matches(Workflow, @"uses:\s*(?<action>[\w./-]+)@(?<sha>[0-9a-f]{40})"))
        {
            StringAssert.Contains(ci, match.Groups["action"].Value + "@" + match.Groups["sha"].Value, StringComparison.Ordinal, "ci.yml pins a different commit of " + match.Groups["action"].Value);
        }
    }

    [TestMethod]
    public void TheNativeWorkflowReadsTheToolchainVersionFromTheToolchainFile()
    {
        // The step extracts the channel with sed; run the same expression here so a change of the file format breaks this test and not the workflow.
        string toolchain = NativeFiles.Read("rust-toolchain.toml");
        Match match = Regex.Match(toolchain, "(?m)^channel *= *\"(.*)\"");

        Assert.IsTrue(match.Success);
        Assert.IsTrue(Regex.IsMatch(match.Groups[1].Value, @"^\d+\.\d+\.\d+$"));
        StringAssert.Contains(Workflow, "sed -n 's/^channel *= *\"\\(.*\\)\"/\\1/p' native/rust-toolchain.toml", StringComparison.Ordinal);
    }
}
