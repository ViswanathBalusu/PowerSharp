//! PowerSharp native build tool (spec 26 FR-NAT-006).
//!
//! Placeholder: T26.01.06 adds the `build`, `test`, `pack`, `gate` and `repro-check` commands. This crate
//! has its own `clippy.toml` that lifts the file, process and environment bans of the core crates.

use std::process::ExitCode;

fn main() -> ExitCode {
    eprintln!("xtask: no commands yet (T26.01.06)");
    ExitCode::from(3)
}
