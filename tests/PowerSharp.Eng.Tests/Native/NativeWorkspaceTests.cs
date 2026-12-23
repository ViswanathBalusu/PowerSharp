// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Eng.Native;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Native;

/// <summary>
/// T26.01.01 (FR-NAT-001, FR-NAT-002, FR-NAT-004, FR-NAT-005, FR-NAT-212, FR-NAT-243) and T02.07.02 (reproducibility flags): the committed
/// files of the Cargo workspace. The Rust side is checked by <c>cargo clippy</c> and <c>cargo test</c> in the <c>native</c> workflow; these
/// tests keep the workspace contract from drifting without cargo.
/// </summary>
[TestClass]
public sealed class NativeWorkspaceTests
{
    private static readonly string[] s_libraryCrates = ["powersharp-render", "ps-abi-tests", "ps-compose", "ps-dl", "ps-geom", "ps-image", "ps-paint", "ps-raster", "ps-simd"];

    // ----- crate layout and graph -----

    [TestMethod]
    public void TheWorkspaceHoldsTheCratesOfSpec26Section31()
    {
        string root = NativeFiles.Read("Cargo.toml");

        Assert.AreEqual("[\"crates/*\", \"xtask\"]", NativeFiles.Value(NativeFiles.Section(root, "workspace"), "members"));
        Assert.AreEqual("[\"fuzz\"]", NativeFiles.Value(NativeFiles.Section(root, "workspace"), "exclude"));
        Assert.AreEqual("\"3\"", NativeFiles.Value(NativeFiles.Section(root, "workspace"), "resolver"));
        Assert.AreEqual("\"2024\"", NativeFiles.Value(NativeFiles.Section(root, "workspace.package"), "edition"));

        Expect.Sequence(NativeFiles.CrateManifests().Keys.Where(static name => name != "xtask"), s_libraryCrates);
        foreach (string crate in s_libraryCrates)
        {
            Assert.IsTrue(File.Exists(Path.Combine(NativeFiles.Root, "crates", crate, "src", "lib.rs")), crate + " has no src/lib.rs");
        }

        Assert.IsTrue(File.Exists(Path.Combine(NativeFiles.Root, "xtask", "src", "main.rs")));
    }

    [TestMethod]
    public void TheFuzzCratesLiveInASeparateWorkspace()
    {
        string manifest = NativeFiles.Read("fuzz", "Cargo.toml");

        StringAssert.Contains(manifest, "name = \"ps-fuzz\"", StringComparison.Ordinal);
        Assert.IsTrue(Regex.IsMatch(manifest, @"(?m)^\[workspace\]\s*$"), "fuzz/ must declare its own [workspace]");
        Assert.AreEqual("\"2024\"", NativeFiles.Value(NativeFiles.Section(manifest, "package"), "edition"));
    }

    [TestMethod]
    public void EveryCrateUsesTheWorkspaceEditionAndLints()
    {
        foreach ((string name, string manifest) in NativeFiles.CrateManifests())
        {
            Assert.AreEqual("true", NativeFiles.Value(NativeFiles.Section(manifest, "package"), "edition.workspace"), name + ": edition.workspace");
            Assert.AreEqual("true", NativeFiles.Value(NativeFiles.Section(manifest, "lints"), "workspace"), name + ": [lints] workspace = true");
        }
    }

    [TestMethod]
    public void CrateDependenciesAreAcyclicAndFollowTheLayers()
    {
        // ps-simd and ps-geom at the bottom, then ps-dl and ps-raster, then ps-image (its distance transform fills paths), ps-paint, ps-compose and powersharp-render.
        Dictionary<string, int> layer = new(StringComparer.Ordinal)
        {
            ["ps-simd"] = 0,
            ["ps-geom"] = 0,
            ["ps-dl"] = 1,
            ["ps-raster"] = 1,
            ["ps-image"] = 2,
            ["ps-paint"] = 3,
            ["ps-compose"] = 4,
            ["powersharp-render"] = 5,
        };

        SortedDictionary<string, string> manifests = NativeFiles.CrateManifests();
        foreach ((string name, int level) in layer)
        {
            foreach (string dependency in NativeFiles.WorkspaceDependencies(manifests[name]))
            {
                Assert.IsTrue(layer.TryGetValue(dependency, out int dependencyLevel), $"{name} depends on {dependency}, which is not a core crate");
                Assert.IsLessThan(level, dependencyLevel, $"{name} (layer {level}) must not depend on {dependency} (layer {dependencyLevel})");
            }
        }

        Assert.HasCount(0, NativeFiles.WorkspaceDependencies(manifests["ps-simd"]));
        Assert.HasCount(0, NativeFiles.WorkspaceDependencies(manifests["ps-geom"]));
        foreach (string leaf in new[] { "xtask", "ps-abi-tests" })
        {
            foreach ((string name, string manifest) in manifests)
            {
                CollectionAssert.DoesNotContain(NativeFiles.WorkspaceDependencies(manifest), leaf, $"{name} must not depend on {leaf}");
            }
        }
    }

    [TestMethod]
    public void OnlyThePowersharpRenderCrateBuildsALibraryForTheHost()
    {
        foreach ((string name, string manifest) in NativeFiles.CrateManifests())
        {
            string? crateType = NativeFiles.Value(NativeFiles.Section(manifest, "lib"), "crate-type");
            if (name == "powersharp-render")
            {
                // The rlib is only for in-workspace tests (T26.01.02); it is never shipped.
                Assert.AreEqual("[\"cdylib\", \"staticlib\", \"rlib\"]", crateType);
            }
            else
            {
                Assert.IsNull(crateType, name + " must be an rlib");
            }
        }
    }

    // ----- profile and lints -----

    [TestMethod]
    public void TheReleaseProfileHasTheSettingsOfFrNat002()
    {
        List<string> release = NativeFiles.Section(NativeFiles.Read("Cargo.toml"), "profile.release");

        Assert.AreEqual("\"abort\"", NativeFiles.Value(release, "panic"));
        Assert.AreEqual("\"fat\"", NativeFiles.Value(release, "lto"));
        Assert.AreEqual("1", NativeFiles.Value(release, "codegen-units"));
        Assert.AreEqual("3", NativeFiles.Value(release, "opt-level"));
        Assert.AreEqual("\"symbols\"", NativeFiles.Value(release, "strip"));
        Assert.AreEqual("\"full\"", NativeFiles.Value(release, "debug"));
        Assert.AreEqual("\"packed\"", NativeFiles.Value(release, "split-debuginfo"));
    }

    [TestMethod]
    public void TheWorkspaceLintsDenyThePanickingShortcutsAndForbidUnsafeOpInUnsafeFn()
    {
        string root = NativeFiles.Read("Cargo.toml");
        List<string> rust = NativeFiles.Section(root, "workspace.lints.rust");
        List<string> clippy = NativeFiles.Section(root, "workspace.lints.clippy");

        Assert.AreEqual("\"forbid\"", NativeFiles.Value(rust, "unsafe_op_in_unsafe_fn"));
        Assert.AreEqual("\"deny\"", NativeFiles.Value(rust, "warnings"));
        foreach (string lint in new[] { "unwrap_used", "expect_used", "panic", "unreachable", "indexing_slicing", "undocumented_unsafe_blocks", "disallowed_methods", "disallowed_types" })
        {
            Assert.AreEqual("\"deny\"", NativeFiles.Value(clippy, lint), lint);
        }
    }

    // ----- clippy.toml -----

    [TestMethod]
    public void ClippyTomlBansFilesNetworkProcessesEnvironmentClockAndPlatformLibm()
    {
        string clippy = NativeFiles.Read("clippy.toml");
        string methodText = string.Join('\n', Regex.Matches(clippy, @"path = ""([^""]+)""").Select(static match => match.Groups[1].Value));

        foreach (string path in new[]
        {
            "std::fs::read", "std::fs::write", "std::fs::read_to_string", "std::fs::File::open", "std::fs::File::create", "std::fs::OpenOptions::new",
            "std::net::TcpStream::connect", "std::net::TcpListener::bind", "std::net::UdpSocket::bind",
            "std::process::Command::new", "std::process::exit", "std::process::abort",
            "std::env::var", "std::env::var_os", "std::env::vars", "std::env::args", "std::env::current_dir", "std::env::temp_dir",
            "std::time::Instant::now", "std::time::SystemTime::now",
        })
        {
            StringAssert.Contains(methodText, path + "\n", StringComparison.Ordinal);
        }

        foreach (string type in new[] { "f32", "f64" })
        {
            foreach (string function in new[] { "exp", "ln", "powf", "sin", "cos", "tan", "atan2", "mul_add" })
            {
                StringAssert.Contains(methodText, type + "::" + function + "\n", StringComparison.Ordinal);
            }
        }

        foreach (string path in new[] { "std::fs::File", "std::net::TcpStream", "std::net::UdpSocket", "std::process::Command", "std::process::Child" })
        {
            StringAssert.Contains(clippy, "disallowed-types", StringComparison.Ordinal);
            StringAssert.Contains(methodText, path + "\n", StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void ClippyTomlAllowsThePanickingShortcutsInTestsOnly()
    {
        string clippy = NativeFiles.Read("clippy.toml");

        foreach (string key in new[] { "allow-unwrap-in-tests", "allow-expect-in-tests", "allow-panic-in-tests", "allow-indexing-slicing-in-tests" })
        {
            StringAssert.Contains(clippy, key + " = true", StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void TheXtaskClippyTomlLiftsEveryBan()
    {
        string xtask = NativeFiles.Read("xtask", "clippy.toml");

        Assert.AreEqual(0, Regex.Count(xtask, @"path = "));
        StringAssert.Contains(xtask, "disallowed-methods = []", StringComparison.Ordinal);
        StringAssert.Contains(xtask, "disallowed-types = []", StringComparison.Ordinal);
    }

    // ----- toolchain and dependencies -----

    [TestMethod]
    public void TheToolchainIsPinnedExactlyAndListsEveryTargetOfTheRidTableExceptTvos()
    {
        string toolchain = NativeFiles.Read("rust-toolchain.toml");

        Assert.IsTrue(Regex.IsMatch(NativeFiles.Value(NativeFiles.Section(toolchain, "toolchain"), "channel")!, "^\"1\\.\\d+\\.\\d+\"$"), "the channel must be an exact 1.MINOR.PATCH version");
        List<string> targets = NativeFiles.StringArray(toolchain, "targets", "toolchain");
        foreach (NativeRid rid in NativeRids.All.Where(static rid => !rid.Triple.Contains("tvos", StringComparison.Ordinal)))
        {
            CollectionAssert.Contains(targets, rid.Triple, rid.Rid);
        }

        Assert.HasCount(NativeRids.All.Count - 2, targets);
    }

    [TestMethod]
    public void TheLockfileHasOnlyWorkspaceCratesAndTheApprovedBuildCratesAndDependenciesMdSaysSo()
    {
        string dependencies = NativeFiles.Read("DEPENDENCIES.md");

        // Third-party crates: only the build-only `cc` of ps-abi-tests and its two dependencies (T26.01.05, D-151); NativeSupplyChainTests checks them one by one.
        List<NativeFiles.LockPackage> packages = NativeFiles.LockPackages();
        string[] unapproved = [.. packages.Where(static package => package.Source is not null && package.Name is not ("cc" or "find-msvc-tools" or "shlex")).Select(static package => package.Name)];
        Expect.Sequence(unapproved);
        string[] workspace = [.. packages.Where(static package => package.Source is null).Select(static package => package.Name)];
        CollectionAssert.AreEquivalent(NativeFiles.CrateManifests().Keys.ToArray(), workspace, "Cargo.lock must list exactly the crates of the workspace and the approved build crates");
        StringAssert.Contains(dependencies, "No third-party runtime dependencies", StringComparison.Ordinal);
        StringAssert.Contains(dependencies, "approver", StringComparison.OrdinalIgnoreCase);
    }

    // ----- xtask (T26.01.06, FR-NAT-006) -----

    [TestMethod]
    public void CargoConfigAliasesXtaskToTheBuildTool()
    {
        string config = NativeFiles.Read(".cargo", "config.toml");

        Assert.AreEqual("\"run --package xtask --\"", NativeFiles.Value(NativeFiles.Section(config, "alias"), "xtask"));
    }

    [TestMethod]
    public void TheXtaskRidTableIsTheRidTableOfTheEngineTool()
    {
        Dictionary<string, string> artifacts = new(StringComparer.Ordinal)
        {
            ["DLL"] = "powersharp_render.dll",
            ["SO"] = "libpowersharp_render.so",
            ["DYLIB"] = "libpowersharp_render.dylib",
            ["STATIC"] = "libpowersharp_render.a",
        };
        string source = NativeFiles.Read("xtask", "src", "rids.rs");

        string[] xtask = [.. Regex.Matches(source, @"(?m)^\s*row\(""([^""]+)"", ""([^""]+)"", (DLL|SO|DYLIB|STATIC)\),?\s*$")
            .Select(match => $"{match.Groups[1].Value} {match.Groups[2].Value} {artifacts[match.Groups[3].Value]}")];
        string[] engine = [.. NativeRids.All.Select(static rid => $"{rid.Rid} {rid.Triple} {rid.Artifact}")];

        Assert.HasCount(24, xtask);
        Expect.Sequence(xtask, engine);
    }

    [TestMethod]
    public void TheXtaskCratePolicyHasNoThirdPartyDependenciesAndTheCommandsOfFrNat006()
    {
        string manifest = NativeFiles.Read("xtask", "Cargo.toml");
        string cli = NativeFiles.Read("xtask", "src", "cli.rs");

        Assert.HasCount(0, NativeFiles.Section(manifest, "dependencies"), "xtask is hand-written: no clap, no serde (FR-NAT-212)");
        foreach (string command in new[] { "\"build\"", "\"test\"", "\"pack\"", "\"gate\"", "\"repro-check\"" })
        {
            StringAssert.Contains(cli, command, StringComparison.Ordinal);
        }

        foreach (string file in new[] { "main", "cli", "rids", "build", "test", "exports", "pack", "gate", "repro" })
        {
            Assert.IsTrue(File.Exists(Path.Combine(NativeFiles.Root, "xtask", "src", file + ".rs")), file + ".rs");
        }
    }

    [TestMethod]
    public void TheNativeWorkflowCallsXtaskBuildAndTest()
    {
        string workflow = File.ReadAllText(RepoPaths.Combine(".github", "workflows", "native.yml"));

        StringAssert.Contains(workflow, "cargo xtask test --rid", StringComparison.Ordinal);
        StringAssert.Contains(workflow, "cargo xtask build --rid", StringComparison.Ordinal);
    }

    // ----- reproducibility settings of .cargo/config.toml (T02.07.02) -----

    [TestMethod]
    public void CargoConfigAddsTheDeterministicLinkerFlagsAndKeepsTheStaticCRuntime()
    {
        string config = NativeFiles.Read(".cargo", "config.toml");

        StringAssert.Contains(config, "target-feature=+crt-static", StringComparison.Ordinal);
        StringAssert.Contains(config, "link-arg=/Brepro", StringComparison.Ordinal);
        StringAssert.Contains(config, "link-arg=-Wl,--build-id=sha1", StringComparison.Ordinal);
        Assert.IsFalse(Regex.IsMatch(config, @"(?m)^\[build\]"), "build-wide rustflags would apply to every target; use the cfg tables");
    }
}
