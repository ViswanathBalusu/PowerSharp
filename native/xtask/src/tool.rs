//! Shared plumbing of the xtask commands: failures and exit codes, the workspace location, and running cargo.
//!
//! xtask is a build tool, not library code, so it may launch processes and read the environment (`xtask/clippy.toml`
//! lifts the bans of the core crates). It still never downloads anything and never invokes `rustup`: a missing Rust
//! target or tool is reported with the command that would install it, and the user runs it.

use std::io::{BufRead, BufReader};
use std::path::{Path, PathBuf};
use std::process::Command;

use crate::json::{self, Json};

/// Exit status of a check or command that ran and failed.
pub const EXIT_FAILURE: u8 = 1;
/// Exit status of a command line that could not be parsed.
pub const EXIT_USAGE: u8 = 2;
/// Exit status of a command that exists but has no implementation yet.
pub const EXIT_NOT_IMPLEMENTED: u8 = 3;

/// Why a command stopped: the message goes to standard error and `code` becomes the exit status.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Failure {
    /// The process exit status.
    pub code: u8,
    /// What went wrong and, where possible, what to do about it.
    pub message: String,
}

impl Failure {
    /// A failed check or command (exit status 1).
    pub fn new(message: impl Into<String>) -> Self {
        Self {
            code: EXIT_FAILURE,
            message: message.into(),
        }
    }

    /// A command that is not implemented yet (exit status 3).
    pub fn not_implemented(message: impl Into<String>) -> Self {
        Self {
            code: EXIT_NOT_IMPLEMENTED,
            message: message.into(),
        }
    }
}

/// The result of a command.
pub type Outcome = Result<(), Failure>;

/// The `native` folder, which is the parent of this crate's manifest folder.
#[must_use]
pub fn native_root() -> PathBuf {
    Path::new(env!("CARGO_MANIFEST_DIR"))
        .parent()
        .map_or_else(|| PathBuf::from("."), Path::to_path_buf)
}

/// `cargo` in the `native` folder. Uses the `CARGO` variable that cargo sets for the processes it starts, so the same
/// toolchain that built xtask runs the commands; falls back to `cargo` on the path.
#[must_use]
pub fn cargo() -> Command {
    let program = std::env::var_os("CARGO").unwrap_or_else(|| "cargo".into());
    let mut command = Command::new(program);
    command.current_dir(native_root());
    command
}

/// `rustc` of the toolchain that built xtask, in the `native` folder.
#[must_use]
pub fn rustc() -> Command {
    let program = std::env::var_os("RUSTC").unwrap_or_else(|| "rustc".into());
    let mut command = Command::new(program);
    command.current_dir(native_root());
    command
}

/// The variable of cargo for a setting of one target: `CARGO_TARGET_X86_64_APPLE_DARWIN_LINKER`.
#[must_use]
pub fn target_variable(triple: &str, setting: &str) -> String {
    let name = triple.to_ascii_uppercase().replace(['-', '.'], "_");
    format!("CARGO_TARGET_{name}_{setting}")
}

/// The time of the sources in seconds since 1970: `SOURCE_DATE_EPOCH`, or the time of the last commit.
#[must_use]
pub fn source_time() -> Option<u64> {
    if let Ok(time) = std::env::var("SOURCE_DATE_EPOCH") {
        return time.trim().parse().ok();
    }
    let mut git = Command::new("git");
    git.current_dir(native_root())
        .args(["log", "-1", "--format=%ct"]);
    capture(&mut git, "git log").ok()?.trim().parse().ok()
}

/// The time `seconds` after 1970 as `yyyy-MM-ddTHH:mm:ssZ`.
#[must_use]
pub fn utc(seconds: u64) -> String {
    // The day of the calendar after days since 1970, by the method of Howard Hinnant.
    let day = seconds / 86_400 + 719_468;
    let era = day / 146_097;
    let of_era = day % 146_097;
    let year = (of_era - of_era / 1460 + of_era / 36_524 - of_era / 146_096) / 365;
    let of_year = of_era - (365 * year + year / 4 - year / 100);
    let month = (5 * of_year + 2) / 153;
    let date = of_year - (153 * month + 2) / 5 + 1;
    let month = if month < 10 { month + 3 } else { month - 9 };
    let year = year + era * 400 + u64::from(month <= 2);
    format!(
        "{year:04}-{month:02}-{date:02}T{:02}:{:02}:{:02}Z",
        seconds / 3600 % 24,
        seconds / 60 % 60,
        seconds % 60
    )
}

/// The command as a shell-like line, for the log.
#[must_use]
pub fn display(command: &Command) -> String {
    let mut line = command.get_program().to_string_lossy().into_owned();
    for argument in command.get_args() {
        line.push(' ');
        line.push_str(&argument.to_string_lossy());
    }
    line
}

/// Runs `command` with its output attached to ours; fails when it cannot start or exits unsuccessfully.
///
/// # Errors
///
/// Returns a [`Failure`] that names `what` and the command line.
pub fn run(command: &mut Command, what: &str) -> Outcome {
    println!("xtask: {}", display(command));
    match command.status() {
        Ok(status) if status.success() => Ok(()),
        Ok(status) => Err(Failure::new(format!(
            "{what} failed ({status}): {}",
            display(command)
        ))),
        Err(error) => Err(Failure::new(format!(
            "{what} could not start `{}`: {error}",
            command.get_program().to_string_lossy()
        ))),
    }
}

/// Runs `command`, shows its error output as it comes and returns it. Cargo writes its messages there.
///
/// # Errors
///
/// As [`run`].
pub fn run_logged(command: &mut Command, what: &str) -> Result<String, Failure> {
    println!("xtask: {}", display(command));
    let failed = |error: std::io::Error| Failure::new(format!("{what}: {error}"));
    let mut child = command
        .stderr(std::process::Stdio::piped())
        .spawn()
        .map_err(failed)?;
    let mut log = String::new();
    if let Some(pipe) = child.stderr.take() {
        for line in BufReader::new(pipe).split(b'\n') {
            let line = line.map_err(failed)?;
            let line = String::from_utf8_lossy(&line);
            eprintln!("{line}");
            log.push_str(&line);
            log.push('\n');
        }
    }
    let status = child.wait().map_err(failed)?;
    if status.success() {
        Ok(log)
    } else {
        Err(Failure::new(format!(
            "{what} failed ({status}): {}",
            display(command)
        )))
    }
}

/// Runs `command` and returns its standard output; fails when it cannot start or exits unsuccessfully.
///
/// # Errors
///
/// Returns a [`Failure`] that names `what`, and for a failing command its standard error.
pub fn capture(command: &mut Command, what: &str) -> Result<String, Failure> {
    match command.output() {
        Ok(output) if output.status.success() => {
            Ok(String::from_utf8_lossy(&output.stdout).into_owned())
        }
        Ok(output) => Err(Failure::new(format!(
            "{what} failed ({}): {}\n{}",
            output.status,
            display(command),
            String::from_utf8_lossy(&output.stderr).trim_end()
        ))),
        Err(error) => Err(Failure::new(format!(
            "{what} could not start `{}`: {error}",
            command.get_program().to_string_lossy()
        ))),
    }
}

/// One package of the workspace, from `cargo metadata`.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Package {
    /// The crate name.
    pub name: String,
    /// The Rust edition, for example `2024`.
    pub edition: String,
}

/// The parts of `cargo metadata --no-deps` that xtask uses.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Metadata {
    /// Where cargo puts build output.
    pub target_directory: PathBuf,
    /// The members of the workspace.
    pub packages: Vec<Package>,
}

/// Reads the `cargo metadata` document in `text`.
///
/// # Errors
///
/// Returns a message when the text is not JSON or lacks `target_directory` or the package fields.
pub fn parse_metadata(text: &str) -> Result<Metadata, String> {
    let document = json::parse(text)?;
    let target_directory = document
        .get("target_directory")
        .and_then(Json::as_str)
        .ok_or("cargo metadata has no target_directory")?;
    let packages = document
        .get("packages")
        .and_then(Json::as_array)
        .ok_or("cargo metadata has no packages")?
        .iter()
        .map(|package| {
            let field = |key: &str| {
                package
                    .get(key)
                    .and_then(Json::as_str)
                    .map(str::to_owned)
                    .ok_or_else(|| format!("a package of cargo metadata has no {key}"))
            };
            Ok(Package {
                name: field("name")?,
                edition: field("edition")?,
            })
        })
        .collect::<Result<Vec<_>, String>>()?;
    Ok(Metadata {
        target_directory: PathBuf::from(target_directory),
        packages,
    })
}

/// Runs `cargo metadata --no-deps --locked` for the workspace and parses it. It reads only the manifests: no network,
/// no download.
///
/// # Errors
///
/// Returns a [`Failure`] when cargo fails or its output cannot be read.
pub fn read_metadata() -> Result<Metadata, Failure> {
    let mut command = cargo();
    command.args(["metadata", "--format-version", "1", "--no-deps", "--locked"]);
    let text = capture(&mut command, "cargo metadata")?;
    parse_metadata(&text).map_err(|message| Failure::new(format!("cargo metadata: {message}")))
}

/// Fails with a clear message when the Rust standard library of `triple` is not installed for the active toolchain.
///
/// xtask never installs anything. The check asks `rustc` for the library folder of the target and looks for it.
///
/// # Errors
///
/// Returns a [`Failure`] when `rustc` cannot be run or the target folder is missing.
pub fn ensure_target_installed(triple: &str) -> Outcome {
    let mut command = rustc();
    command.args(["--print", "target-libdir", "--target", triple]);
    let output = capture(&mut command, "rustc --print target-libdir")?;
    let folder = PathBuf::from(output.trim());
    if folder.is_dir() {
        Ok(())
    } else {
        Err(Failure::new(format!(
            "the Rust target {triple} is not installed for the active toolchain (no {}). xtask never downloads \
             anything: install the target yourself (for example `rustup target add {triple}` for the toolchain \
             that `rust-toolchain.toml` pins) and run the command again",
            folder.display()
        )))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn times_are_those_of_the_calendar() {
        for (seconds, text) in [
            (0, "1970-01-01T00:00:00Z"),
            (951_782_400, "2000-02-29T00:00:00Z"),
            (1_767_225_599, "2025-12-31T23:59:59Z"),
            (1_798_156_800, "2026-12-25T00:00:00Z"),
        ] {
            assert_eq!(utc(seconds), text);
        }
    }

    const METADATA: &str = r#"{
        "packages": [
            {"name": "xtask", "version": "0.1.0", "edition": "2024", "manifest_path": "C:\\native\\xtask\\Cargo.toml"},
            {"name": "ps-geom", "version": "0.1.0", "edition": "2021"}
        ],
        "workspace_members": ["xtask 0.1.0"],
        "target_directory": "C:\\native\\target",
        "workspace_root": "C:\\native"
    }"#;

    #[test]
    fn metadata_yields_the_target_directory_and_the_editions() {
        let metadata = parse_metadata(METADATA).unwrap();

        assert_eq!(
            metadata.target_directory,
            PathBuf::from("C:\\native\\target")
        );
        assert_eq!(
            metadata.packages,
            [
                Package {
                    name: "xtask".into(),
                    edition: "2024".into()
                },
                Package {
                    name: "ps-geom".into(),
                    edition: "2021".into()
                },
            ]
        );
    }

    #[test]
    fn metadata_without_the_needed_fields_is_an_error() {
        assert!(
            parse_metadata("{}")
                .unwrap_err()
                .contains("target_directory")
        );
        assert!(
            parse_metadata(r#"{"target_directory": "t"}"#)
                .unwrap_err()
                .contains("packages")
        );
        assert!(
            parse_metadata(r#"{"target_directory": "t", "packages": [{"name": "a"}]}"#)
                .unwrap_err()
                .contains("edition")
        );
        assert!(
            parse_metadata("not json")
                .unwrap_err()
                .contains("invalid JSON")
        );
    }

    #[test]
    fn failures_carry_their_exit_codes() {
        assert_eq!(Failure::new("x").code, EXIT_FAILURE);
        assert_eq!(Failure::not_implemented("x").code, EXIT_NOT_IMPLEMENTED);
        assert_eq!(EXIT_USAGE, 2);
    }

    #[test]
    fn the_native_root_is_the_folder_above_xtask() {
        assert!(native_root().join("xtask").join("Cargo.toml").is_file());
    }
}
