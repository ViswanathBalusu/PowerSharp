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

    /// <summary>The third-party crates of <c>Cargo.lock</c> (T26.01.05, decision D-151): the build-only <c>cc</c> of <c>ps-abi-tests</c> and its two dependencies.</summary>
    private static readonly string[] s_approvedBuildCrates = ["cc", "find-msvc-tools", "shlex"];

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
    public void TheNoticesFileMatchesTheTemplateForAnEmptyThirdPartyGraphOfTheShippedLibrary()
    {
        string notices = NativeFiles.Read("THIRD-PARTY-NOTICES.txt");
        string template = NativeFiles.Read("about.hbs");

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
        // The notices are generated for the shipped crate only (see about.toml): no third-party crate may be reachable from it, or the file above is stale.
        string[] shippedThirdParty = [.. NativeFiles.LockPackages().Where(static package => package.Source is not null && NativeFiles.LockClosure("powersharp-render").Contains(package.Name)).Select(static package => package.Name)];
        Expect.Sequence(shippedThirdParty);
        StringAssert.Contains(template, "{{{text}}}", StringComparison.Ordinal);
    }

    [TestMethod]
    public void TheThirdPartyCratesOfTheLockfileAreBuildOnlyCratesOfTheAbiTestsAndAreListedInDependenciesMd()
    {
        string dependencies = NativeFiles.Read("DEPENDENCIES.md");
        List<NativeFiles.LockPackage> thirdParty = [.. NativeFiles.LockPackages().Where(static package => package.Source is not null)];

        // T26.01.05 (decision D-151): `cc` and what it pulls in, and nothing else.
        CollectionAssert.AreEquivalent(s_approvedBuildCrates, thirdParty.Select(static package => package.Name).ToArray());
        foreach (NativeFiles.LockPackage package in thirdParty)
        {
            Assert.AreEqual("registry+https://github.com/rust-lang/crates.io-index", package.Source, package.Name);
            StringAssert.Contains(dependencies, $"`{package.Name}` {package.Version}", StringComparison.Ordinal, package.Name + " must be in the table of DEPENDENCIES.md with the locked version");
        }

        HashSet<string> abiTestsClosure = NativeFiles.LockClosure("ps-abi-tests");
        HashSet<string> otherClosures = [];
        foreach (string crate in NativeFiles.CrateManifests().Keys.Where(static name => !string.Equals(name, "ps-abi-tests", StringComparison.Ordinal)))
        {
            otherClosures.UnionWith(NativeFiles.LockClosure(crate));
        }

        foreach (NativeFiles.LockPackage package in thirdParty)
        {
            Assert.IsTrue(abiTestsClosure.Contains(package.Name), package.Name + " must be used by ps-abi-tests");
            Assert.IsFalse(otherClosures.Contains(package.Name), package.Name + " must not be used by any other crate of the workspace");
        }

        string manifest = NativeFiles.CrateManifests()["ps-abi-tests"];
        Assert.AreEqual("\"=1.14.0\"", NativeFiles.Value(NativeFiles.Section(manifest, "build-dependencies"), "cc"), "cc is a build-dependency only, pinned to an exact version");
        Assert.IsNull(NativeFiles.Value(NativeFiles.Section(manifest, "dependencies"), "cc"));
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
            "cargo about generate --manifest-path crates/powersharp-render/Cargo.toml --locked --fail --config about.toml --output-file THIRD-PARTY-NOTICES.txt about.hbs",
            "git diff --exit-code -- native/THIRD-PARTY-NOTICES.txt",
            "--locked",
            "RUSTUP_TOOLCHAIN=",
            "cargo xtask pack --artifacts",
        })
        {
            StringAssert.Contains(workflow, expected, StringComparison.Ordinal);
        }

        foreach (string rid in new[] { "linux-x64", "linux-arm64", "win-x64", "osx-arm64" })
        {
            Assert.AreEqual(4, Regex.Count(workflow, "rid: " + Regex.Escape(rid) + @"\n"), rid + " must be in the checks, the build, the reproducibility and the parity matrix");
        }

        Assert.IsTrue(Regex.IsMatch(workflow, @"(?m)^permissions:\s*\n  contents: read\s*$"));
        Assert.IsFalse(Regex.IsMatch(workflow, "pull_request_target"));

        // T26.14.03: only the steps that ask for reports and open them have a secret, and neither reads a finding.
        string[] withSecret = [.. Regex.Split(workflow, @"\n      - name: ").Where(static step => step.Contains("secrets.", StringComparison.Ordinal))];
        Expect.Sequence([.. withSecret.Select(static step => step.Split('\n')[0])], "List the reports that exist", "Open the reports");
        Assert.IsTrue(withSecret.All(static step => Regex.Count(step, "secrets\\.") == Regex.Count(step, Regex.Escape("${{ secrets.FUZZ_SECURITY_TOKEN }}"))));
    }

    [TestMethod]
    public void TheNativeWorkflowPinsTheSameActionsAsCi()
    {
        string ci = File.ReadAllText(RepoPaths.Combine(".github", "workflows", "ci.yml"));

        foreach (Match match in Regex.Matches(Workflow, @"uses:\s*(?<action>[\w./-]+)@(?<sha>[0-9a-f]{40})"))
        {
            // actions/cache/restore is a part of actions/cache.
            string action = string.Join('/', match.Groups["action"].Value.Split('/').Take(2));
            StringAssert.Contains(ci, action + "@" + match.Groups["sha"].Value, StringComparison.Ordinal, "ci.yml pins a different commit of " + action);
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
