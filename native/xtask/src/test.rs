//! `cargo xtask test [--rid <rid>] [--bless]` (spec 26 FR-NAT-006, FR-NAT-001, FR-NAT-003, FR-NAT-005).
//!
//! In order:
//!
//! 1. policy checks that need no build: `rust-toolchain.toml` pins an exact `1.MINOR.PATCH` channel (FR-NAT-001), every
//!    crate of `cargo metadata` uses edition 2024 (FR-NAT-001), and no `allow` of `clippy::disallowed_methods` or
//!    `clippy::disallowed_types` appears outside a `tests` folder (FR-NAT-005), the kernels of `ps-simd` use no fused or
//!    approximate instruction (FR-NAT-151), `UNSAFE.md` is up to date (FR-NAT-004) and every crate of others is in
//!    `DEPENDENCIES.md` (FR-NAT-212, `deps.rs`); all problems are listed together;
//! 2. `cargo test --workspace --locked`, with `--target <triple>` for a RID other than the host;
//! 3. the release build of `powersharp-render` and the export check of its dynamic library (FR-NAT-003): only
//!    `ps_get_api` is exported.
//!
//! `--bless` sets `PS_NATIVE_BLESS=1` for the test processes, which is the signal that snapshot and golden tests use to
//! rewrite their expected files instead of comparing against them. The core itself never reads it (FR-NAT-243); only
//! test code does.
//!
//! It first rewrites the malformed display lists of [`fixtures`], which are derived from the golden files.
//!
//! The `xtask` crate is exempt from the scan of step 1: its own `clippy.toml` lifts the bans, and its sources name the
//! attributes in order to find them.

use std::ffi::OsString;
use std::path::Path;

use crate::android;
use crate::apple;
use crate::build;
use crate::deps;
use crate::exports;
use crate::fixtures;
use crate::rids::{self, Rid, System};
use crate::simd_scan;
use crate::tool::{self, Failure, Metadata, Outcome};
use crate::unsafe_report;

/// The environment variable that asks snapshot tests to rewrite their expected files.
pub const BLESS_VARIABLE: &str = "PS_NATIVE_BLESS";

/// The channel of `rust-toolchain.toml` when it is an exact `1.MINOR.PATCH` version.
///
/// # Errors
///
/// Returns a message when there is no `channel` or it is not an exact version (`stable`, `1.100`, `1.100.1-beta`, ...).
pub fn check_toolchain_pin(text: &str) -> Result<String, String> {
    let channel = text
        .lines()
        .map(str::trim)
        .filter(|line| !line.starts_with('#'))
        .find_map(|line| {
            let (key, value) = line.split_once('=')?;
            (key.trim() == "channel").then(|| value.trim())
        })
        .ok_or("rust-toolchain.toml has no `channel`")?;
    let channel = channel
        .split('#')
        .next()
        .unwrap_or(channel)
        .trim()
        .trim_matches('"');
    let parts: Vec<&str> = channel.split('.').collect();
    let exact = parts.len() == 3
        && parts.first() == Some(&"1")
        && parts
            .iter()
            .all(|part| !part.is_empty() && part.bytes().all(|byte| byte.is_ascii_digit()));
    if exact {
        Ok(channel.to_owned())
    } else {
        Err(format!(
            "rust-toolchain.toml channel `{channel}` is not an exact 1.MINOR.PATCH version (FR-NAT-001)"
        ))
    }
}

/// The crates of `metadata` that are not on edition 2024, as one message per crate.
#[must_use]
pub fn editions_not_2024(metadata: &Metadata) -> Vec<String> {
    metadata
        .packages
        .iter()
        .filter(|package| package.edition != "2024")
        .map(|package| {
            format!(
                "crate `{}` uses edition {}, not 2024 (FR-NAT-001)",
                package.name, package.edition
            )
        })
        .collect()
}

/// The 1-based line numbers in `source` that carry an `allow` or `expect` attribute naming a disallowed-items lint.
///
/// Comment lines are skipped. The attribute may list several lints and may sit on one line with other code.
#[must_use]
pub fn disallowed_allow_lines(source: &str) -> Vec<usize> {
    const LINTS: [&str; 2] = ["clippy::disallowed_methods", "clippy::disallowed_types"];
    let mut lines = Vec::new();
    for (index, line) in source.lines().enumerate() {
        if line.trim_start().starts_with("//") {
            continue;
        }
        let mut rest = line;
        while let Some(start) = ["allow(", "expect("]
            .iter()
            .filter_map(|opener| rest.find(opener).map(|at| at + opener.len()))
            .min()
        {
            let after = rest.get(start..).unwrap_or_default();
            let body = after.split(')').next().unwrap_or_default();
            if LINTS.iter().any(|lint| body.contains(lint)) {
                lines.push(index + 1);
                break;
            }
            rest = after;
        }
    }
    lines
}

/// Scans the Rust sources of the core crates and the fuzz crate under `root` for [`disallowed_allow_lines`] outside
/// `tests` folders. Returns one message per offending line.
///
/// # Errors
///
/// Returns a message when a folder or file cannot be read.
pub fn scan_for_disallowed_allows(root: &Path) -> Result<Vec<String>, String> {
    let mut problems = Vec::new();
    for top in ["crates", "fuzz"] {
        let folder = root.join(top);
        if folder.is_dir() {
            scan_folder(&folder, root, &mut problems)?;
        }
    }
    problems.sort();
    Ok(problems)
}

fn scan_folder(folder: &Path, root: &Path, problems: &mut Vec<String>) -> Result<(), String> {
    let entries = std::fs::read_dir(folder)
        .map_err(|error| format!("cannot read {}: {error}", folder.display()))?;
    for entry in entries {
        let entry = entry.map_err(|error| format!("cannot read {}: {error}", folder.display()))?;
        let path = entry.path();
        let name = entry.file_name();
        if path.is_dir() {
            // `tests` folders may opt out, and `target` holds build output, not sources.
            if name != "tests" && name != "target" {
                scan_folder(&path, root, problems)?;
            }
        } else if path.extension().is_some_and(|extension| extension == "rs") {
            let text = std::fs::read_to_string(&path)
                .map_err(|error| format!("cannot read {}: {error}", path.display()))?;
            let shown = path.strip_prefix(root).unwrap_or(&path);
            for line in disallowed_allow_lines(&text) {
                problems.push(format!(
                    "{}:{line}: `allow` of clippy::disallowed_methods or clippy::disallowed_types outside a tests folder (FR-NAT-005)",
                    shown.display()
                ));
            }
        }
    }
    Ok(())
}

/// The policy checks of step 1; every problem found is returned.
fn policy_problems(metadata: &Metadata) -> Result<Vec<String>, Failure> {
    let root = tool::native_root();
    let mut problems = Vec::new();

    let toolchain_path = root.join("rust-toolchain.toml");
    match std::fs::read_to_string(&toolchain_path) {
        Ok(text) => match check_toolchain_pin(&text) {
            Ok(channel) => println!("xtask: toolchain pinned to {channel}"),
            Err(message) => problems.push(message),
        },
        Err(error) => problems.push(format!("cannot read {}: {error}", toolchain_path.display())),
    }

    problems.extend(editions_not_2024(metadata));
    problems.extend(scan_for_disallowed_allows(&root).map_err(Failure::new)?);
    problems.extend(simd_scan::scan(&root).map_err(Failure::new)?);
    problems.extend(unsafe_report::update(&root).map_err(Failure::new)?);
    problems.extend(deps::check(&root)?);
    Ok(problems)
}

/// What the build and the start of test programs for `rid` need on another system (FR-NAT-126). Windows and macOS run the programs of
/// their other processors themselves.
fn environment(rid: &Rid) -> Result<Vec<(String, OsString)>, Failure> {
    let mut variables = Vec::new();
    let mut runner = None;
    match rid.system() {
        System::Glibc if rid.rid == "linux-arm" => {
            // The packages gcc-arm-linux-gnueabihf and qemu-user of Debian and Ubuntu. The crate `cc` finds this compiler itself.
            variables.push((
                tool::target_variable(rid.triple, "LINKER"),
                "arm-linux-gnueabihf-gcc".into(),
            ));
            runner = Some("qemu-arm -L /usr/arm-linux-gnueabihf".to_owned());
        }
        System::Android => {
            for (name, value) in android::environment(rid)? {
                variables.push((name, value.into()));
            }
            android::prepare_tests(&tool::native_root())?;
            let program = std::env::current_exe()
                .map_err(|error| Failure::new(format!("the path of xtask: {error}")))?;
            runner = Some(format!("{} run-on android", program.display()));
        }
        System::AppleMobile => runner = apple::test_runner(rid)?,
        _ => {}
    }
    if let Some(runner) = runner {
        variables.push((tool::target_variable(rid.triple, "RUNNER"), runner.into()));
    }
    Ok(variables)
}

/// Runs the checks, the tests and the export check.
///
/// # Errors
///
/// Returns a [`Failure`] for the first failing step; the policy problems are reported together.
pub fn run(rid: Option<Rid>, bless: bool) -> Outcome {
    let metadata = tool::read_metadata()?;

    let problems = policy_problems(&metadata)?;
    if !problems.is_empty() {
        let mut message = String::from("policy checks failed:");
        for problem in &problems {
            message.push_str("\n  ");
            message.push_str(problem);
        }
        return Err(Failure::new(message));
    }
    println!(
        "xtask: policy checks passed (toolchain pin, edition 2024, no disallowed allows, exact kernels, unsafe inventory, registered crates)"
    );

    // A RID other than the host needs its target; the host builds without `--target`.
    let host = rids::host();
    let target = match rid {
        Some(row) if Some(row) != host => {
            tool::ensure_target_installed(row.triple)?;
            Some(row.triple)
        }
        _ => None,
    };
    let subject = rid.or(host);

    if bless {
        fixtures::bless()?;
    }
    let mut cargo = tool::cargo();
    cargo.args(["test", "--workspace", "--locked"]);
    if let Some(triple) = target {
        cargo.args(["--target", triple]);
    }
    if let (Some(row), Some(_)) = (rid, target) {
        let environment = environment(&row)?;
        println!("xtask: for {}: {environment:?}", row.rid);
        cargo.envs(environment);
    }
    if bless {
        cargo.env(BLESS_VARIABLE, "1");
    }
    tool::run(&mut cargo, "cargo test")?;

    let Some(subject) = subject else {
        println!(
            "xtask: the host is not a RID of spec 26 section 6.5; pass --rid to run the export check"
        );
        return Ok(());
    };
    if target.is_some() && matches!(subject.system(), System::Musl | System::Android) {
        println!(
            "xtask: the library of {} is linked and its exports are checked by `cargo xtask build --rid {}`",
            subject.rid, subject.rid
        );
        return Ok(());
    }
    if subject.is_static() {
        println!(
            "xtask: {} ships a static library, which has no export table; export check skipped",
            subject.rid
        );
        return Ok(());
    }

    let mut cargo = tool::cargo();
    cargo.args(["build", "--release", "--locked", "-p", build::PACKAGE]);
    if let Some(triple) = target {
        cargo.args(["--target", triple]);
    }
    tool::run(&mut cargo, "the release build")?;
    exports::check_library(&build::artifact_path(
        &metadata.target_directory,
        target,
        subject.artifact,
    ))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_programs_of_linux_arm_run_under_qemu_and_those_of_windows_as_they_are() {
        let variables = environment(&rids::find("linux-arm").unwrap()).unwrap();
        assert_eq!(
            variables[1],
            (
                "CARGO_TARGET_ARMV7_UNKNOWN_LINUX_GNUEABIHF_RUNNER".to_owned(),
                "qemu-arm -L /usr/arm-linux-gnueabihf".into()
            )
        );
        for rid in ["win-x86", "osx-x64", "linux-musl-x64"] {
            assert_eq!(environment(&rids::find(rid).unwrap()), Ok(Vec::new()));
        }
    }
    use crate::tool::Package;

    #[test]
    fn an_exact_channel_passes() {
        let text = "# comment\n[toolchain]\nchannel = \"1.100.1\"\ncomponents = [\"rustfmt\"]\n";

        assert_eq!(check_toolchain_pin(text).unwrap(), "1.100.1");
        assert_eq!(
            check_toolchain_pin("channel = \"1.9.0\" # pinned").unwrap(),
            "1.9.0"
        );
    }

    #[test]
    fn a_floating_or_partial_channel_fails() {
        for channel in [
            "stable",
            "nightly",
            "beta",
            "1.100",
            "1",
            "1.100.1-beta.2",
            "2.0.0",
            "1.x.1",
            "1..1",
            "",
        ] {
            let text = format!("[toolchain]\nchannel = \"{channel}\"\n");
            let error = check_toolchain_pin(&text).unwrap_err();
            assert!(error.contains("not an exact"), "{channel}: {error}");
        }
    }

    #[test]
    fn a_missing_channel_fails_and_commented_channels_do_not_count() {
        assert!(
            check_toolchain_pin("[toolchain]\ncomponents = []\n")
                .unwrap_err()
                .contains("no `channel`")
        );
        assert!(
            check_toolchain_pin("# channel = \"1.100.1\"\n")
                .unwrap_err()
                .contains("no `channel`")
        );
    }

    #[test]
    fn editions_other_than_2024_are_reported_by_crate() {
        let metadata = Metadata {
            target_directory: "t".into(),
            packages: vec![
                Package {
                    name: "good".into(),
                    edition: "2024".into(),
                },
                Package {
                    name: "old".into(),
                    edition: "2021".into(),
                },
            ],
        };

        let problems = editions_not_2024(&metadata);

        assert_eq!(problems.len(), 1);
        assert!(problems[0].contains("`old`") && problems[0].contains("2021"));
    }

    #[test]
    fn allow_attributes_for_the_disallowed_lints_are_found() {
        let source = "\
#![allow(clippy::disallowed_methods)]
fn a() {}
#[allow(clippy::disallowed_types)]
struct B;
// #[allow(clippy::disallowed_methods)] in a comment is ignored
#[allow(dead_code, clippy::disallowed_methods)]
fn c() {}
#[allow(dead_code)]
fn d() {}
#[expect(clippy::disallowed_types, reason = \"x\")]
fn e() {}
fn f() { #[allow(unused)] let _x = 1; }
#![warn(clippy::disallowed_methods)]
";

        assert_eq!(disallowed_allow_lines(source), [1, 3, 6, 10]);
    }

    #[test]
    fn other_lint_allows_are_left_alone() {
        let source = "#![allow(clippy::too_many_arguments)]\n#[allow(unsafe_code)]\nfn f() {}\n";

        assert!(disallowed_allow_lines(source).is_empty());
    }

    #[test]
    fn the_scan_skips_tests_folders_and_reports_the_path() {
        let root = std::env::temp_dir().join(format!("ps-xtask-scan-{}", std::process::id()));
        let source = "#![allow(clippy::disallowed_methods)]\n";
        for relative in [
            "crates/a/src/lib.rs",
            "crates/a/tests/opt_out.rs",
            "crates/a/target/x.rs",
            "fuzz/src/lib.rs",
        ] {
            let path = root.join(relative);
            std::fs::create_dir_all(path.parent().unwrap()).unwrap();
            std::fs::write(&path, source).unwrap();
        }

        let problems = scan_for_disallowed_allows(&root).unwrap();
        std::fs::remove_dir_all(&root).unwrap();

        assert_eq!(problems.len(), 2, "{problems:?}");
        assert!(
            problems
                .iter()
                .any(|problem| problem.contains("lib.rs:1:") && problem.contains("crates"))
        );
        assert!(
            problems
                .iter()
                .all(|problem| !problem.contains("opt_out") && !problem.contains("target"))
        );
    }

    #[test]
    fn the_committed_sources_pass_the_scan_and_the_toolchain_pin() {
        let root = tool::native_root();

        assert_eq!(
            scan_for_disallowed_allows(&root).unwrap(),
            Vec::<String>::new()
        );
        let text = std::fs::read_to_string(root.join("rust-toolchain.toml")).unwrap();
        assert!(check_toolchain_pin(&text).is_ok());
    }
}
