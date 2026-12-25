//! `cargo xtask test --sanitize address` (spec 26 TR-NAT-006, T26.14.04): the tests of every crate, the C harness and the inputs
//! of every fuzz target under AddressSanitizer, with LeakSanitizer.
//!
//! It needs linux-x64, because LeakSanitizer does not work on the other systems of the core, and a nightly toolchain with
//! `rust-src`: the standard library is built with the checks too. The C files are compiled by clang, whose checks are those of
//! rustc; gcc has a runtime of its own. A report ends the process that made it, so the command fails, but only at its end: one run
//! shows the reports of all programs.

use std::path::{Path, PathBuf};
use std::process::Command;

use crate::rids;
use crate::source;
use crate::tool::{self, Failure, Outcome};

const TRIPLE: &str = "x86_64-unknown-linux-gnu";

/// Below `native/`. Apart from the regular output, so that no library with the checks is taken for one without.
const TARGET_FOLDER: &str = "target/asan";

/// The checks, and frames for the reports. The lints of the nightly compiler are not those of the pinned one, so they do not count.
const RUST_FLAGS: &str = "-Zsanitizer=address -Cforce-frame-pointers=yes --cap-lints=warn";
const C_FLAGS: &str = "-fsanitize=address -fno-omit-frame-pointer";
const OPTIONS: &str = "detect_leaks=1:halt_on_error=1:abort_on_error=0:exitcode=99";

/// The inputs that a fuzz target makes after it ran those it has. They are the same in every run.
const NEW_INPUTS: &str = "-runs=5000";

/// Seconds after which an input of a fuzz target hangs. It is 10 without the checks, which make the slowest pages 13 times slower.
const TIMEOUT: &str = "-timeout=60";

/// The program that gives the reports their functions and lines. The LLVM of a distribution has it beside its clang and not always on
/// the path, and without it a report has only addresses.
fn symbolizer() -> Option<PathBuf> {
    if let Some(path) = std::env::var_os("ASAN_SYMBOLIZER_PATH") {
        return Some(path.into());
    }
    let mut clang = Command::new("clang");
    clang.arg("-print-prog-name=llvm-symbolizer");
    let answer = tool::capture(&mut clang, "clang -print-prog-name").ok()?;
    // Without one clang answers with the bare name, which the sanitizer looks for on the path by itself.
    Some(PathBuf::from(answer.trim())).filter(|path| path.is_absolute() && path.is_file())
}

/// Sets what a program with the checks reads when it runs.
fn with_options(command: &mut Command) -> &mut Command {
    if let Some(path) = symbolizer() {
        command.env("ASAN_SYMBOLIZER_PATH", path);
    }
    command.env("ASAN_OPTIONS", OPTIONS)
}

/// A cargo command that compiles with the checks.
fn cargo(arguments: &[&str]) -> Command {
    let mut command = tool::cargo();
    command
        .args(arguments)
        .args(["--locked", "--target", TRIPLE, "--target-dir"])
        .arg(tool::native_root().join(TARGET_FOLDER))
        .env("RUSTFLAGS", RUST_FLAGS)
        .env("CC_x86_64_unknown_linux_gnu", "clang")
        .env("CXX_x86_64_unknown_linux_gnu", "clang++")
        .env("CFLAGS_x86_64_unknown_linux_gnu", C_FLAGS)
        .env("CXXFLAGS_x86_64_unknown_linux_gnu", C_FLAGS);
    with_options(&mut command);
    command
}

/// The tests of the workspace. `ps-abi-tests` has the C harness. `xtask` is left out: it is no part of the core.
fn tests() -> Command {
    cargo(&[
        "test",
        "-Zbuild-std",
        "--workspace",
        "--exclude",
        "xtask",
        // The leaks of a test program are reported when it ends, whatever its tests say.
        "--no-fail-fast",
    ])
}

/// The build of the fuzz targets, whose profile aborts on a panic.
fn fuzz_build() -> Command {
    let mut command = cargo(&["build", "--release", "-Zbuild-std=std,panic_abort"]);
    command
        .arg("--manifest-path")
        .arg(tool::native_root().join("fuzz").join("Cargo.toml"));
    command
}

/// The folders with inputs of a target: its seeds, what `decode` starts from (fuzz/seeds/README.md), and `fuzz/corpus/<target>`
/// when the corpus of the nightly campaign was put there.
#[must_use]
pub fn inputs(root: &Path, target: &str) -> Vec<PathBuf> {
    let fuzz = root.join("fuzz");
    let mut folders = vec![
        fuzz.join("seeds").join(target),
        fuzz.join("corpus").join(target),
    ];
    if target == "decode" {
        folders.push(root.join("tests").join("fixtures").join("psdl-malformed"));
        folders.push(root.join("..").join("tests").join("fixtures").join("psdl"));
    }
    folders.retain(|folder| folder.is_dir());
    folders
}

/// Runs the inputs of a target once each, and then new ones: a target without a finding has no seeds, and must run too.
fn replay(root: &Path, target: &str) -> Command {
    let program = root
        .join(TARGET_FOLDER)
        .join(TRIPLE)
        .join("release")
        .join(target);
    let mut command = Command::new(program);
    command
        .current_dir(root)
        .args([NEW_INPUTS, TIMEOUT, "-artifact_prefix=target/asan/"])
        .args(inputs(root, target));
    with_options(&mut command);
    command
}

/// Runs the tests and the inputs.
///
/// # Errors
///
/// Returns a [`Failure`] for another host, and one that names every command that failed.
pub fn run() -> Outcome {
    if rids::host().is_none_or(|host| host.triple != TRIPLE) {
        return Err(Failure::new(
            "`test --sanitize address` runs on linux-x64 only: there is no LeakSanitizer for the other systems of the core",
        ));
    }
    let root = tool::native_root();
    let targets = source::fuzz_targets(&root).map_err(Failure::new)?;
    let mut results = vec![tool::run(&mut tests(), "the tests under AddressSanitizer")];
    let build = tool::run(&mut fuzz_build(), "the build of the fuzz targets");
    if build.is_ok() {
        results.extend(targets.iter().map(|target| {
            tool::run(
                &mut replay(&root, target),
                &format!("the inputs of {target}"),
            )
        }));
    }
    results.push(build);
    all(results)?;
    println!("xtask: no report of AddressSanitizer or LeakSanitizer");
    Ok(())
}

/// One failure with the messages of all.
fn all(results: Vec<Outcome>) -> Outcome {
    let messages: Vec<String> = results
        .into_iter()
        .filter_map(Result::err)
        .map(|failure| failure.message)
        .collect();
    if messages.is_empty() {
        Ok(())
    } else {
        Err(Failure::new(messages.join("\n")))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn variable(command: &Command, name: &str) -> String {
        command
            .get_envs()
            .find(|(key, _)| *key == name)
            .and_then(|(_, value)| value)
            .map(|value| value.to_string_lossy().into_owned())
            .unwrap_or_default()
    }

    #[test]
    fn rust_c_and_the_standard_library_have_the_checks() {
        for command in [tests(), fuzz_build()] {
            let line = tool::display(&command);
            assert!(line.contains("-Zbuild-std"), "{line}");
            assert!(line.contains("--target x86_64-unknown-linux-gnu"), "{line}");
            assert!(line.contains("--locked"), "{line}");
            assert!(variable(&command, "RUSTFLAGS").contains("-Zsanitizer=address"));
            let c = variable(&command, "CFLAGS_x86_64_unknown_linux_gnu");
            assert!(c.contains("-fsanitize=address"));
            assert_eq!(variable(&command, "CC_x86_64_unknown_linux_gnu"), "clang");
            assert!(variable(&command, "ASAN_OPTIONS").contains("detect_leaks=1"));
        }
    }

    #[test]
    fn every_crate_but_the_build_tool_is_tested() {
        let line = tool::display(&tests());
        assert!(line.contains("--workspace --exclude xtask"), "{line}");
    }

    #[test]
    fn every_target_runs_its_inputs_and_new_ones() {
        let root = tool::native_root();
        let targets = source::fuzz_targets(&root).unwrap();
        for name in [
            "abi_sequence",
            "blur",
            "decode",
            "render_commands",
            "resample",
        ] {
            assert!(targets.iter().any(|target| target == name), "{name}");
        }
        for target in targets {
            let command = replay(&root, &target);
            let line = tool::display(&command).replace('\\', "/");
            assert!(line.contains(" -runs=5000 -timeout=60 "), "{line}");
            assert!(line.contains(&format!("fuzz/seeds/{target}")), "{line}");
            assert!(variable(&command, "ASAN_OPTIONS").contains("detect_leaks=1"));
            if target == "decode" {
                assert!(line.contains("psdl-malformed"), "{line}");
                assert!(line.ends_with("tests/fixtures/psdl"), "{line}");
            }
        }
    }

    #[test]
    fn every_command_that_failed_is_named() {
        assert_eq!(all(vec![Ok(()), Ok(())]), Ok(()));
        let failed = |name: &str| Err(Failure::new(name));
        let failure = all(vec![failed("a"), Ok(()), failed("b")]).unwrap_err();
        assert_eq!(failure, Failure::new("a\nb"));
    }
}
