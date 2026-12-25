//! `cargo xtask test --miri` (spec 26 TR-NAT-006, FR-NAT-004, T26.14.05): the tests of every crate with `unsafe` code under Miri,
//! which finds undefined behaviour that no processor shows: reads outside of a borrow, broken aliasing, races and bytes that were
//! never written. The kernels are the scalar ones, because `ps_simd::detect` finds no instruction set there.

use std::collections::BTreeSet;
use std::path::Path;
use std::process::Command;

use crate::source;
use crate::tool::{self, Failure, Outcome};
use crate::unsafe_report;

/// Pointers are never made from numbers. The tests read their files, so they are not isolated from the system.
const FLAGS: &str = "-Zmiri-strict-provenance -Zmiri-disable-isolation";

/// The crates with `unsafe` in their sources.
const CRATES: [&str; 4] = ["powersharp-render", "ps-compose", "ps-raster", "ps-simd"];

/// What does not run, and why.
const SKIPPED: [(&str, &str); 1] = [(
    "ps-abi-tests",
    "its tests call the C harness, and Miri cannot run C; AddressSanitizer runs them (sanitize.rs)",
)];

/// The crates below `root` whose sources use `unsafe`.
fn crates_with_unsafe(root: &Path) -> Result<BTreeSet<String>, String> {
    let mut crates = BTreeSet::new();
    for path in source::core_sources(root)? {
        if !unsafe_report::uses(&source::read(&path)?).is_empty()
            && let Some(name) = source::shown(&path, root).split('/').nth(1)
        {
            crates.insert(name.to_owned());
        }
    }
    Ok(crates)
}

/// A message for each crate with `unsafe` that would not run.
fn missing(found: &BTreeSet<String>) -> Vec<String> {
    let is_known =
        |name: &str| CRATES.contains(&name) || SKIPPED.iter().any(|(skipped, _)| *skipped == name);
    found
        .iter()
        .filter(|name| !is_known(name))
        .map(|name| {
            format!("`{name}` has `unsafe` code and is not in the list of xtask/src/miri.rs")
        })
        .collect()
}

fn tests() -> Command {
    let mut command = tool::cargo();
    command.args(["miri", "test", "--locked", "--no-fail-fast"]);
    for name in CRATES {
        command.args(["-p", name]);
    }
    command
        .env("MIRIFLAGS", FLAGS)
        .env("RUSTFLAGS", "--cap-lints=warn");
    command
}

/// Runs the tests.
///
/// # Errors
///
/// Returns a [`Failure`] when a crate with `unsafe` is not listed, and when Miri or a test fails.
pub fn run() -> Outcome {
    let found = crates_with_unsafe(&tool::native_root()).map_err(Failure::new)?;
    let missing = missing(&found);
    if !missing.is_empty() {
        return Err(Failure::new(missing.join("\n")));
    }
    for (name, reason) in SKIPPED {
        println!("xtask: skipped {name}: {reason}");
    }
    tool::run(&mut tests(), "the tests under Miri")
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn every_crate_with_unsafe_code_runs() {
        let found = crates_with_unsafe(&tool::native_root()).unwrap();
        assert_eq!(missing(&found), Vec::<String>::new());
        let listed: BTreeSet<String> = CRATES.map(str::to_owned).into();
        assert!(
            listed.is_subset(&found),
            "a crate without `unsafe` is listed: {found:?}"
        );
    }

    #[test]
    fn a_crate_that_is_not_listed_is_a_problem() {
        let found = BTreeSet::from([
            "ps-raster".to_owned(),
            "ps-abi-tests".into(),
            "ps-new".into(),
        ]);
        let problems = missing(&found);
        assert_eq!(problems.len(), 1);
        assert!(problems[0].contains("`ps-new`"));
    }

    #[test]
    fn miri_checks_provenance() {
        let command = tests();
        let line = tool::display(&command);
        assert!(line.contains("miri test --locked"), "{line}");
        assert!(line.contains("-p ps-simd"), "{line}");
        let flags = command.get_envs().find(|(key, _)| *key == "MIRIFLAGS");
        let flags = flags
            .and_then(|(_, value)| value)
            .unwrap()
            .to_string_lossy();
        assert!(flags.contains("-Zmiri-strict-provenance"));
    }
}
