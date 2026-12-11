//! `cargo xtask build --rid <rid> [--out <dir>]` (spec 26 FR-NAT-006, section 6.5).
//!
//! Runs `cargo build --release --locked --target <triple> -p powersharp-render` and copies the artifact of the RID to
//! `<out>/<rid>/`. The command adds no reproducibility flags of its own: those come from `.cargo/config.toml` and, for
//! the double build, from `powersharp-eng native-build`; `repro-check` (S26.16) will own the comparison.

use std::path::{Path, PathBuf};

use crate::rids::Rid;
use crate::tool::{self, Failure, Outcome};

/// The cargo package that builds the library.
pub const PACKAGE: &str = "powersharp-render";

/// The arguments of the cargo build of `rid`: `build --release --locked --target <triple> -p powersharp-render`.
#[must_use]
pub fn build_arguments(triple: &str) -> Vec<String> {
    [
        "build",
        "--release",
        "--locked",
        "--target",
        triple,
        "-p",
        PACKAGE,
    ]
    .iter()
    .map(|argument| (*argument).to_owned())
    .collect()
}

/// Where cargo leaves the artifact: `<target>/<triple>/release/<file>` for a build with `--target`, and
/// `<target>/release/<file>` for a host build without one.
#[must_use]
pub fn artifact_path(target_directory: &Path, triple: Option<&str>, artifact: &str) -> PathBuf {
    let mut path = target_directory.to_path_buf();
    if let Some(triple) = triple {
        path.push(triple);
    }
    path.push("release");
    path.push(artifact);
    path
}

/// The default output folder: `<target directory>/dist`.
#[must_use]
pub fn default_out(target_directory: &Path) -> PathBuf {
    target_directory.join("dist")
}

/// Builds the release library of `rid` and copies it to `<out>/<rid>/`.
///
/// # Errors
///
/// Returns a [`Failure`] when the Rust target is not installed, cargo fails, or the artifact is missing or cannot be
/// copied.
pub fn run(rid: Rid, out: Option<PathBuf>) -> Outcome {
    let metadata = tool::read_metadata()?;
    tool::ensure_target_installed(rid.triple)?;

    let mut cargo = tool::cargo();
    cargo.args(build_arguments(rid.triple));
    tool::run(&mut cargo, &format!("the build for {}", rid.rid)).map_err(|failure| {
        Failure::new(format!(
            "{}\nIf the failure is a missing linker or SDK for {}, install the platform toolchain; xtask does not.",
            failure.message, rid.triple
        ))
    })?;

    let artifact = artifact_path(&metadata.target_directory, Some(rid.triple), rid.artifact);
    if !artifact.is_file() {
        return Err(Failure::new(format!(
            "the build succeeded but {} does not exist; spec 26 section 6.5 expects `{}` for {}",
            artifact.display(),
            rid.artifact,
            rid.rid
        )));
    }

    let out = match out {
        Some(path) if path.is_absolute() => path,
        Some(path) => std::env::current_dir()
            .map_err(|error| Failure::new(format!("cannot read the current directory: {error}")))?
            .join(path),
        None => default_out(&metadata.target_directory),
    };
    let folder = out.join(rid.rid);
    std::fs::create_dir_all(&folder)
        .map_err(|error| Failure::new(format!("cannot create {}: {error}", folder.display())))?;
    let destination = folder.join(rid.artifact);
    std::fs::copy(&artifact, &destination).map_err(|error| {
        Failure::new(format!(
            "cannot copy {} to {}: {error}",
            artifact.display(),
            destination.display()
        ))
    })?;
    println!("xtask: wrote {}", destination.display());
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::rids;

    #[test]
    fn the_cargo_arguments_are_release_locked_and_targeted() {
        assert_eq!(
            build_arguments("aarch64-unknown-linux-gnu").join(" "),
            "build --release --locked --target aarch64-unknown-linux-gnu -p powersharp-render"
        );
    }

    #[test]
    fn the_artifact_lives_under_the_target_triple_for_a_targeted_build() {
        let target = Path::new("t");

        assert_eq!(
            artifact_path(
                target,
                Some("x86_64-pc-windows-msvc"),
                "powersharp_render.dll"
            ),
            Path::new("t")
                .join("x86_64-pc-windows-msvc")
                .join("release")
                .join("powersharp_render.dll")
        );
        assert_eq!(
            artifact_path(target, None, "libpowersharp_render.so"),
            Path::new("t")
                .join("release")
                .join("libpowersharp_render.so")
        );
    }

    #[test]
    fn the_default_out_folder_is_dist_under_the_target_directory() {
        assert_eq!(default_out(Path::new("t")), Path::new("t").join("dist"));
    }

    #[test]
    fn every_rid_has_an_artifact_name_in_the_build_output() {
        for rid in rids::ALL {
            let path = artifact_path(Path::new("t"), Some(rid.triple), rid.artifact);
            assert!(path.ends_with(rid.artifact));
        }
    }
}
