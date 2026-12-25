//! `cargo xtask build --rid <rid> [--out <dir>]` (spec 26 FR-NAT-006, FR-NAT-120..123, FR-NAT-217, section 6.5).
//!
//! Builds the release library of a RID and writes to `<out>/<rid>/`:
//!
//! - the stripped library, under the name of section 6.5, which is the asset of the package;
//! - its symbol file (FR-PLT-035): the PDB, the `.dSYM` folder, or for ELF a `.debug` file with the same build ID. The `.dwp` file of cargo has
//!   no build ID and needs the part of the debug information that is stripped, so ELF libraries are linked with all of it, and
//!   `rust-objcopy` of the toolchain divides them;
//! - `size-report.json` (`size.rs`).
//!
//! The library is refused when it exports more than `ps_get_api`, needs something that the system of the RID may not have, or is larger than
//! its budget. The flags are the ones that make two builds equal (FR-NAT-213): the static ones are in `.cargo/config.toml`, and the paths of the
//! machine are replaced here.
//!
//! What builds a RID: `cargo` with the linker of the system for Windows and Apple, `cargo zigbuild` for Linux, which links against
//! the symbols of glibc 2.17 whatever the machine has (FR-NAT-121), and `cargo` with the NDK for Android (`android.rs`).

use std::path::{Path, PathBuf};
use std::process::Command;

use crate::android;
use crate::apple;
use crate::elf;
use crate::exports;
use crate::rids::{Rid, System};
use crate::size;
use crate::tool::{self, Failure, Outcome};

/// The cargo package that builds the library.
pub const PACKAGE: &str = "powersharp-render";

/// The arguments of cargo that build the library of `rid`.
///
/// Apple systems besides macOS and WebAssembly get a static library alone, because their dynamic one would need the SDK of the system to be
/// linked and is not shipped.
#[must_use]
pub fn build_arguments(rid: &Rid) -> Vec<String> {
    let system = rid.system();
    let command = match system {
        System::Glibc | System::Musl => "zigbuild",
        _ if rid.is_static() => "rustc",
        _ => "build",
    };
    let mut triple = rid.triple.to_owned();
    if system == System::Glibc {
        triple.push_str(&format!(".{}.{}", elf::GLIBC.0, elf::GLIBC.1));
    }
    let mut arguments: Vec<String> = [
        command,
        "--release",
        "--locked",
        "--target",
        &triple,
        "-p",
        PACKAGE,
    ]
    .iter()
    .map(|argument| (*argument).to_owned())
    .collect();
    if rid.is_static() {
        arguments.extend(["--crate-type".into(), "staticlib".into()]);
    }
    if rid.is_elf() {
        // All debug information stays in the file until `divide` takes it out.
        for setting in ["strip='none'", "split-debuginfo='off'"] {
            arguments.extend(["--config".into(), format!("profile.release.{setting}")]);
        }
    }
    arguments
}

/// The flags of rustc for one build: paths that are the same on every machine, and what a RID needs beside `.cargo/config.toml`.
#[must_use]
pub fn rust_flags(rid: &Rid, remaps: &[(PathBuf, &str)]) -> Vec<String> {
    let mut flags: Vec<String> = remaps
        .iter()
        .map(|(from, to)| format!("--remap-path-prefix={}={to}", from.display()))
        .collect();
    if rid.system() == System::Musl {
        // rustc makes no dynamic library with the C library inside, and a second one in a process would not work: nothing starts it.
        flags.push("-Ctarget-feature=-crt-static".into());
    }
    if rid.system() == System::MacOs {
        // The linker computes LC_UUID from a list of the object files too, whose paths become relative to the workspace.
        flags.push("-Clink-arg=-Wl,-oso_prefix,.".into());
    }
    flags
}

/// The folders whose paths would get into the debug information and the texts of panics.
fn remaps(root: &Path) -> Vec<(PathBuf, &'static str)> {
    let home = std::env::var_os("HOME").or_else(|| std::env::var_os("USERPROFILE"));
    let folder = |variable: &str, default: &str| {
        std::env::var_os(variable)
            .map(PathBuf::from)
            .or_else(|| home.as_ref().map(|home| Path::new(home).join(default)))
    };
    let mut remaps = vec![(root.to_path_buf(), "/powersharp/native")];
    if let Some(path) = folder("CARGO_HOME", ".cargo") {
        remaps.push((path, "/cargo-home"));
    }
    if let Some(path) = folder("RUSTUP_HOME", ".rustup") {
        remaps.push((path, "/rustup-home"));
    }
    remaps
}

/// The build of `rid`.
fn command(rid: &Rid, root: &Path) -> Result<Command, Failure> {
    let mut cargo = tool::cargo();
    cargo.args(build_arguments(rid));
    let flags: Vec<String> = rust_flags(rid, &remaps(root))
        .iter()
        .map(|flag| format!("'{flag}'"))
        .collect();
    // With `--config` they join the flags of .cargo/config.toml, which the variable RUSTFLAGS would replace.
    cargo.args([
        "--config".to_owned(),
        format!("target.{}.rustflags=[{}]", rid.triple, flags.join(", ")),
    ]);
    if rid.system() == System::Android {
        cargo.envs(android::environment(rid)?);
    }
    cargo
        .env("CARGO_INCREMENTAL", "0")
        .env("ZERO_AR_DATE", "1")
        .env_remove("RUSTFLAGS")
        .env_remove("CARGO_ENCODED_RUSTFLAGS");
    if let Some(time) = tool::source_time() {
        cargo.env("SOURCE_DATE_EPOCH", time.to_string());
    }
    Ok(cargo)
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

/// `rust-objcopy`, which the toolchain has beside its linker, or `llvm-objcopy` of its component `llvm-tools`.
fn objcopy() -> Result<PathBuf, Failure> {
    let mut rustc = tool::rustc();
    rustc.args(["--print", "target-libdir"]);
    let folder = tool::capture(&mut rustc, "rustc --print target-libdir")?;
    let tools = Path::new(folder.trim()).with_file_name("bin");
    ["rust-objcopy", "llvm-objcopy"]
        .map(|name| tools.join(format!("{name}{}", std::env::consts::EXE_SUFFIX)))
        .into_iter()
        .find(|path| path.is_file())
        .ok_or_else(|| {
            Failure::new(format!(
                "the toolchain has no objcopy in {}; its component llvm-tools has one",
                tools.display()
            ))
        })
}

/// Copies `library` without debug information to `out`, and that information of an ELF file to `<out>.debug`.
fn divide(rid: &Rid, library: &Path, out: &Path) -> Outcome {
    let program = objcopy()?;
    let mut strip = Command::new(&program);
    // A static library keeps the symbols that the linker of the app needs.
    strip
        .arg(if rid.is_static() {
            "--strip-debug"
        } else {
            "--strip-all"
        })
        .args([library, out]);
    tool::run(&mut strip, "rust-objcopy")?;
    if rid.is_static() {
        return Ok(());
    }
    let mut keep = Command::new(&program);
    keep.arg("--only-keep-debug")
        .arg(library)
        .arg(symbol_file(out, "debug"));
    tool::run(&mut keep, "rust-objcopy")
}

/// `<library>.<extension>`.
fn symbol_file(library: &Path, extension: &str) -> PathBuf {
    let mut name = library.as_os_str().to_owned();
    name.push(".");
    name.push(extension);
    name.into()
}

fn copy(from: &Path, to: &Path) -> Outcome {
    let failed = |error: std::io::Error| {
        Failure::new(format!(
            "cannot copy {} to {}: {error}",
            from.display(),
            to.display()
        ))
    };
    if !from.is_dir() {
        return std::fs::copy(from, to).map(|_| ()).map_err(failed);
    }
    std::fs::create_dir_all(to).map_err(failed)?;
    for entry in std::fs::read_dir(from).map_err(failed)? {
        let entry = entry.map_err(failed)?;
        copy(&entry.path(), &to.join(entry.file_name()))?;
    }
    Ok(())
}

/// Copies the library and its symbol file to `folder` and returns the path of the library there.
fn collect(rid: &Rid, artifact: &Path, folder: &Path) -> Result<PathBuf, Failure> {
    let library = folder.join(rid.artifact);
    if rid.is_elf() || rid.is_static() {
        divide(rid, artifact, &library)?;
        return Ok(library);
    }
    copy(artifact, &library)?;
    let symbols = match rid.system() {
        System::Windows => artifact.with_extension("pdb"),
        _ => symbol_file(artifact, "dSYM"),
    };
    if !symbols.exists() {
        return Err(Failure::new(format!(
            "the build left no symbol file {} (FR-PLT-035)",
            symbols.display()
        )));
    }
    if let Some(name) = symbols.file_name() {
        copy(&symbols, &folder.join(name))?;
    }
    Ok(library)
}

/// What is wrong with the shared object of `rid`.
#[must_use]
pub fn elf_problems(rid: &Rid, elf: &elf::Elf) -> Vec<String> {
    let mut problems = match rid.system() {
        System::Glibc => elf::too_new_for_glibc(elf),
        System::Musl => elf::needed_with_musl(elf),
        System::Android => elf::too_small_for_android(elf),
        _ => Vec::new(),
    };
    if elf.build_id.is_none() {
        problems.push("it has no build ID, which its symbol file needs (FR-PLT-035)".into());
    }
    problems
}

/// Checks that the library asks for nothing that the system of the RID may not have.
fn check_needs(rid: &Rid, library: &Path) -> Outcome {
    let read = |path: &Path| {
        std::fs::read(path)
            .map_err(|error| Failure::new(format!("cannot read {}: {error}", path.display())))
    };
    let named =
        |message: String| Failure::new(format!("{} is refused: {message}", library.display()));
    let problems = if rid.is_elf() {
        let elf = elf::read(&read(library)?).map_err(named)?;
        let symbols = elf::read(&read(&symbol_file(library, "debug"))?).map_err(named)?;
        let mut problems = elf_problems(rid, &elf);
        if symbols.build_id != elf.build_id {
            problems.push("its symbol file has another build ID (FR-PLT-035)".into());
        }
        if let Some(id) = &elf.build_id {
            println!("xtask: build ID {id}, needs {}", elf.needed.join(", "));
        }
        problems
    } else if rid.system() == System::Windows {
        exports::needed_c_runtimes(&read(library)?).map_err(named)?
    } else {
        Vec::new()
    };
    if problems.is_empty() {
        Ok(())
    } else {
        Err(named(problems.join("; ")))
    }
}

/// Builds the release library of `rid` and writes it with its symbol file and its size to `<out>/<rid>/`.
///
/// # Errors
///
/// Returns a [`Failure`] when the Rust target or a tool is not installed, cargo fails, a check refuses the library, or a file cannot be written.
pub fn run(rid: Rid, out: Option<PathBuf>) -> Outcome {
    let metadata = tool::read_metadata()?;
    tool::ensure_target_installed(rid.triple)?;
    let mut cargo = command(&rid, &tool::native_root())?;
    if rid.is_apple_static() {
        apple::add_link_report(&mut cargo);
    }
    let log = tool::run_logged(&mut cargo, &format!("the build for {}", rid.rid)).map_err(
        |failure| {
            Failure::new(format!(
                "{}\nIf the failure is a missing linker, SDK or cargo command for {}, install it; xtask does not. \
                 `cargo zigbuild`, which builds for Linux, is `cargo-zigbuild` with Zig.",
                failure.message, rid.triple
            ))
        },
    )?;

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
        Some(path) => std::env::current_dir()
            .map_err(|error| Failure::new(format!("cannot read the current directory: {error}")))?
            .join(path),
        None => default_out(&metadata.target_directory),
    };
    let folder = out.join(rid.rid);
    // Files of an earlier build would be taken for those of this one.
    if folder.is_dir() {
        std::fs::remove_dir_all(&folder).map_err(|error| {
            Failure::new(format!("cannot remove {}: {error}", folder.display()))
        })?;
    }
    std::fs::create_dir_all(&folder)
        .map_err(|error| Failure::new(format!("cannot create {}: {error}", folder.display())))?;
    let library = collect(&rid, &artifact, &folder)?;
    println!("xtask: wrote {}", library.display());

    check_needs(&rid, &library)?;
    if rid.is_apple_static() {
        apple::check(&rid, &library, &log)?;
    } else if !rid.is_static() {
        exports::check_library(&library)?;
    }
    size::check(&rid, &library, &folder)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::rids;

    fn arguments(rid: &str) -> String {
        build_arguments(&rids::find(rid).unwrap()).join(" ")
    }

    #[test]
    fn every_build_is_release_locked_and_targeted() {
        for rid in rids::ALL {
            let line = build_arguments(&rid).join(" ");
            assert!(
                line.contains(&format!("--release --locked --target {}", rid.triple)),
                "{line}"
            );
        }
        assert_eq!(
            arguments("win-x64"),
            "build --release --locked --target x86_64-pc-windows-msvc -p powersharp-render"
        );
    }

    #[test]
    fn linux_is_linked_for_glibc_2_17() {
        assert!(arguments("linux-arm").starts_with(
            "zigbuild --release --locked --target armv7-unknown-linux-gnueabihf.2.17 -p"
        ));
        assert!(arguments("linux-musl-x64").contains("--target x86_64-unknown-linux-musl -p"));
        // The C libraries of these two are newer than 2.17.
        assert!(
            arguments("linux-riscv64")
                .starts_with("build --release --locked --target riscv64gc-unknown-linux-gnu -p")
        );
    }

    #[test]
    fn a_static_library_is_built_without_the_dynamic_one() {
        for rid in rids::ALL {
            let line = build_arguments(&rid).join(" ");
            assert_eq!(
                line.starts_with("rustc ") && line.contains("--crate-type staticlib"),
                rid.is_static(),
                "{line}"
            );
        }
    }

    #[test]
    fn an_elf_library_keeps_its_debug_information_for_the_symbol_file() {
        for rid in rids::ALL {
            let line = build_arguments(&rid).join(" ");
            assert_eq!(
                line.contains("profile.release.strip='none'"),
                rid.is_elf(),
                "{line}"
            );
        }
        assert_eq!(
            symbol_file(Path::new("libx.so"), "debug"),
            Path::new("libx.so.debug")
        );
    }

    #[test]
    fn the_paths_of_the_machine_are_replaced() {
        let remaps = [(PathBuf::from("/home/me/native"), "/powersharp/native")];
        let flags = |rid: &str| rust_flags(&rids::find(rid).unwrap(), &remaps);

        assert_eq!(
            flags("linux-x64"),
            ["--remap-path-prefix=/home/me/native=/powersharp/native"]
        );
        assert!(flags("linux-musl-x64").contains(&"-Ctarget-feature=-crt-static".to_owned()));
        assert!(flags("osx-x64").contains(&"-Clink-arg=-Wl,-oso_prefix,.".to_owned()));
        assert_eq!(flags("ios-arm64").len(), 1);
    }

    #[test]
    fn a_library_is_judged_by_the_rules_of_its_system() {
        let elf = elf::Elf {
            alignments: vec![0x1000],
            needed: vec!["libgcc_s.so.1".into()],
            versions: vec![("libc.so.6".into(), "GLIBC_2.18".into())],
            exports: vec!["ps_get_api".into()],
            build_id: Some("00".into()),
        };
        let problems = |rid: &str| elf_problems(&rids::find(rid).unwrap(), &elf).join(";");

        assert!(problems("linux-x64").contains("GLIBC_2.18"));
        assert!(problems("linux-musl-x64").contains("libgcc_s.so.1"));
        assert!(problems("android-x86").contains("0x1000"));
        assert_eq!(problems("linux-riscv64"), "");
        let without = elf::Elf::default();
        let problems = elf_problems(&rids::find("linux-x64").unwrap(), &without);
        assert!(problems.join(";").contains("no build ID"));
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
