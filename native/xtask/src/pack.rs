//! `cargo xtask pack --artifacts <dir> --out <dir>` (spec 26 FR-NAT-006, FR-NAT-214, T26.16.02).
//!
//! Puts together what the package PowerSharp.Rendering.Native has besides its binding: the libraries that `cargo xtask build` wrote to
//! `<artifacts>/<rid>/`, the notices and the SBOM. `dotnet pack -p:PowerSharpNativeAssets=<out>` takes the folder as it is.
//!
//! - `<out>/runtimes/<rid>/native/<library>` without the symbol files, which are published on their own (FR-NAT-215);
//! - `<out>/THIRD-PARTY-NOTICES.txt`, which `cargo about` generates again: the command fails when the committed file is another one;
//! - `<out>/native.spdx.json` (`sbom.rs`).

use std::path::{Path, PathBuf};
use std::process::Command;

use crate::deps;
use crate::json;
use crate::rids::{self, Rid};
use crate::sbom;
use crate::source;
use crate::tool::{self, Failure, Outcome};

/// The notices in `native/` and in the package.
const NOTICES: &str = "THIRD-PARTY-NOTICES.txt";

/// The SBOM in the package.
const SBOM: &str = "native.spdx.json";

/// The arguments that generate the notices, without the file that they are written to.
const ABOUT: [&str; 8] = [
    "about",
    "generate",
    "--manifest-path",
    "crates/powersharp-render/Cargo.toml",
    "--locked",
    "--fail",
    "--config",
    "about.toml",
];

/// Generates the notices to `file`.
fn about(file: &Path) -> Command {
    let mut cargo = tool::cargo();
    cargo
        .args(ABOUT)
        .arg("--output-file")
        .arg(file)
        .arg("about.hbs");
    cargo
}

/// The RIDs with a library below `artifacts`.
fn built(artifacts: &Path) -> Vec<(Rid, PathBuf)> {
    rids::ALL
        .iter()
        .map(|rid| (*rid, artifacts.join(rid.rid).join(rid.artifact)))
        .filter(|(_, library)| library.is_file())
        .collect()
}

fn failed(what: &Path, error: &std::io::Error) -> Failure {
    Failure::new(format!("{}: {error}", what.display()))
}

fn copy(from: &Path, to: &Path) -> Outcome {
    if let Some(folder) = to.parent() {
        std::fs::create_dir_all(folder).map_err(|error| failed(folder, &error))?;
    }
    std::fs::copy(from, to)
        .map(|_| ())
        .map_err(|error| failed(from, &error))
}

/// Copies the libraries of `artifacts` to `out` and returns their RIDs.
fn stage(artifacts: &Path, out: &Path) -> Result<Vec<&'static str>, Failure> {
    let built = built(artifacts);
    if built.is_empty() {
        return Err(Failure::new(format!(
            "no library in {}; `cargo xtask build --rid <rid> --out <dir>` writes them",
            artifacts.display()
        )));
    }
    for (rid, library) in &built {
        copy(
            library,
            &out.join("runtimes")
                .join(rid.rid)
                .join("native")
                .join(rid.artifact),
        )?;
    }
    Ok(built.iter().map(|(rid, _)| rid.rid).collect())
}

/// Compares the generated notices with the committed ones.
fn compare_notices(generated: &str, committed: &str) -> Result<(), String> {
    // Git may have changed the line ends of the committed file on Windows.
    if generated.replace("\r\n", "\n") == committed.replace("\r\n", "\n") {
        return Ok(());
    }
    Err(format!(
        "native/{NOTICES} does not have the crates of the locked graph (FR-NAT-214); in native/, run `cargo {} --output-file {NOTICES} about.hbs` and commit the file",
        ABOUT.join(" ")
    ))
}

/// Stages the files of the package.
///
/// # Errors
///
/// Returns a [`Failure`] when there is no library, `out` has files already, the notices are stale or a file cannot be written.
pub fn run(artifacts: &Path, out: &Path) -> Outcome {
    let current = std::env::current_dir()
        .map_err(|error| Failure::new(format!("the current directory: {error}")))?;
    let (artifacts, out) = (current.join(artifacts), current.join(out));
    // A file of an earlier run would get into the package.
    if std::fs::read_dir(&out).is_ok_and(|mut entries| entries.next().is_some()) {
        return Err(Failure::new(format!("{} is not empty", out.display())));
    }
    let rids = stage(&artifacts, &out)?;

    let root = tool::native_root();
    let notices = out.join(NOTICES);
    tool::run(
        &mut about(&notices),
        "cargo about (install it with `cargo install cargo-about --locked`)",
    )?;
    let generated = source::read(&notices).map_err(Failure::new)?;
    let committed = source::read(&root.join(NOTICES)).map_err(Failure::new)?;
    compare_notices(&generated, &committed).map_err(Failure::new)?;

    let lock = source::read(&root.join("Cargo.lock")).map_err(Failure::new)?;
    let time = tool::source_time()
        .ok_or_else(|| Failure::new("the SBOM needs the time of the commit: run this in a checkout, or set SOURCE_DATE_EPOCH"))?;
    let document = sbom::document(&deps::read()?, &lock, &tool::utc(time)).map_err(Failure::new)?;
    let path = out.join(SBOM);
    std::fs::write(&path, json::write(&document)).map_err(|error| failed(&path, &error))?;
    println!("xtask: staged {} in {}", rids.join(", "), out.display());
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_libraries_are_staged_without_their_symbol_files() {
        let folder = tool::native_root()
            .join("target")
            .join(format!("pack-test-{}", std::process::id()));
        let (artifacts, out) = (folder.join("in"), folder.join("out"));
        for file in [
            "win-x64/powersharp_render.dll",
            "win-x64/powersharp_render.pdb",
            "ios-arm64/libpowersharp_render.a",
            "ios-arm64/size-report.json",
            "plan9-x64/powersharp_render.dll",
        ] {
            let path = artifacts.join(file);
            std::fs::create_dir_all(path.parent().unwrap()).unwrap();
            std::fs::write(path, file).unwrap();
        }

        let staged = stage(&artifacts, &out);
        let count = |rid: &str| {
            std::fs::read_dir(out.join("runtimes").join(rid).join("native"))
                .map_or(0, Iterator::count)
        };
        let counts = [count("win-x64"), count("ios-arm64"), count("plan9-x64")];
        let empty = stage(&folder.join("none"), &out);
        std::fs::remove_dir_all(&folder).unwrap();

        assert_eq!(staged, Ok(vec!["win-x64", "ios-arm64"]));
        assert_eq!(counts, [1, 1, 0]);
        assert!(empty.is_err());
    }

    #[test]
    fn stale_notices_are_refused() {
        assert_eq!(compare_notices("a\nb\n", "a\r\nb\r\n"), Ok(()));
        let problem = compare_notices("a\n", "b\n").unwrap_err();
        assert!(problem.contains("cargo about generate"), "{problem}");
    }

    #[test]
    fn the_notices_are_generated_like_in_the_workflow() {
        let line = tool::display(&about(Path::new(NOTICES)));
        let command = line.split_once(" about ").unwrap().1;
        let workflow =
            source::read(&tool::native_root().join("../.github/workflows/native.yml")).unwrap();
        assert!(
            workflow.contains(&format!("cargo about {command}")),
            "{command}"
        );
    }
}
