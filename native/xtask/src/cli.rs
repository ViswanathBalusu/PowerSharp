//! Command-line parsing for `cargo xtask` (spec 26 FR-NAT-006).
//!
//! The parser is written by hand: the workspace has no third-party dependencies (FR-NAT-212) and the grammar is small.
//! Options take their value as `--name value` or `--name=value`; each option may appear once. Every problem is a
//! [`UsageError`], which `main` prints with [`USAGE`] before it exits with status 2.

use std::path::PathBuf;

use crate::fuzz;
use crate::rids::{self, Rid};

/// The text printed for `help` and after a usage error.
pub const USAGE: &str = "\
usage: cargo xtask <command> [options]

commands:
  build --rid <rid> [--out <dir>]        the release library of a RID (spec 26 section 6.5), its symbol file and
                                         size-report.json in <dir>/<rid>/ (default <dir>: <cargo target directory>/dist);
                                         Linux needs cargo-zigbuild with Zig, Android the NDK, Apple systems a Mac
  test [--rid <rid>] [--bless]           policy checks, cargo test --workspace --locked, and the export check of the
                                         release library; --bless sets PS_NATIVE_BLESS=1 for the test processes so
                                         that snapshot tests rewrite their expected files. linux-arm runs under
                                         qemu-arm, android-* in an emulator of adb, *simulator-* in a booted simulator
  test --sanitize address                the tests of every crate, the C harness and the seeds of the fuzz targets under
                                         AddressSanitizer and LeakSanitizer (linux-x64, nightly toolchain with rust-src)
  test --miri                            the tests of the crates with `unsafe` code under Miri (nightly toolchain with
                                         miri and rust-src)
  fuzz --target <name> --seconds <n>     run a fuzz target for n seconds of the processor and reduce its corpus in
       [--seed <n>]                      fuzz/corpus/<name>; a finding goes to the store <dir>/native-<name>/<signature>
       [--findings <dir>]                (default: target/fuzz/findings), the numbers of the run to <dir>/<name>.json
       [--report <dir>]                  (default: target/fuzz/report)
  pack --artifacts <dir> --out <dir>     put the libraries of <artifacts>/<rid>/, the notices (cargo about) and the SBOM
                                         together for the package: dotnet pack -p:PowerSharpNativeAssets=<out>
  gate --rid <rid>                       evaluate the enablement gate (not implemented yet, exit 3)
  repro-check --rid <rid>                build twice and compare byte for byte (not implemented yet, exit 3)
  help                                   print this text

exit status: 0 success, 1 a check or a command failed, 2 usage error, 3 command not implemented yet

xtask never downloads anything: a Rust target, a C toolchain or a tool that is missing is reported, not installed.";

/// A parsed `cargo xtask` command.
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum Command {
    /// `build --rid <rid> [--out <dir>]`.
    Build {
        /// The RID to build.
        rid: Rid,
        /// The directory that receives `<rid>/<artifact>`; `None` selects the default under the target directory.
        out: Option<PathBuf>,
    },
    /// `test [--rid <rid>] [--bless]`.
    Test {
        /// The RID to test; `None` tests the host.
        rid: Option<Rid>,
        /// Rewrite snapshot files instead of comparing them.
        bless: bool,
    },
    /// `test --sanitize address`.
    Sanitize,
    /// `test --miri`.
    Miri,
    /// `fuzz --target <name> --seconds <n> [--seed <n>] [--findings <dir>] [--report <dir>]`.
    Fuzz(fuzz::Options),
    /// `run-on android <program> [arguments]`: what cargo starts for each test program of Android. It is not in the usage text.
    RunOnAndroid {
        /// The test program.
        program: String,
        /// Its arguments, as they are.
        arguments: Vec<String>,
    },
    /// `pack --artifacts <dir> --out <dir>`.
    Pack {
        /// The directory that holds the per-RID build outputs.
        artifacts: PathBuf,
        /// The directory that receives the package staging tree.
        out: PathBuf,
    },
    /// `gate --rid <rid>`.
    Gate {
        /// The RID to evaluate.
        rid: Rid,
    },
    /// `repro-check --rid <rid>`.
    ReproCheck {
        /// The RID to build twice.
        rid: Rid,
    },
    /// `help`, `--help` or `-h`.
    Help,
}

/// A problem with the command line; `main` prints it with the usage text and exits with status 2.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct UsageError(pub String);

impl UsageError {
    fn new(message: impl Into<String>) -> Self {
        Self(message.into())
    }
}

/// The options of one command after parsing, before they are checked against the command's needs.
#[derive(Debug, Default)]
struct Options {
    values: Vec<(&'static str, String)>,
    flags: Vec<&'static str>,
}

impl Options {
    fn value(&self, name: &str) -> Option<&str> {
        self.values
            .iter()
            .find(|(candidate, _)| *candidate == name)
            .map(|(_, value)| value.as_str())
    }

    fn require(&self, command: &str, name: &str) -> Result<&str, UsageError> {
        self.value(name)
            .ok_or_else(|| UsageError::new(format!("`{command}` needs {name} <value>")))
    }

    fn flag(&self, name: &str) -> bool {
        self.flags.contains(&name)
    }
}

/// Splits `args` into the options named in `value_options` (they take a value) and `flag_options` (they do not).
fn collect(
    command: &str,
    args: &[String],
    value_options: &[&'static str],
    flag_options: &[&'static str],
) -> Result<Options, UsageError> {
    let mut options = Options::default();
    let mut remaining = args.iter();
    while let Some(argument) = remaining.next() {
        let (name, inline) = match argument.split_once('=') {
            Some((name, value)) if name.starts_with("--") => (name, Some(value)),
            _ => (argument.as_str(), None),
        };
        if let Some(known) = flag_options.iter().find(|candidate| **candidate == name) {
            if inline.is_some() {
                return Err(UsageError::new(format!("{known} takes no value")));
            }
            if options.flag(known) {
                return Err(UsageError::new(format!("{known} given more than once")));
            }
            options.flags.push(known);
        } else if let Some(known) = value_options.iter().find(|candidate| **candidate == name) {
            if options.value(known).is_some() {
                return Err(UsageError::new(format!("{known} given more than once")));
            }
            let value = match inline {
                Some(value) => value.to_owned(),
                None => match remaining.next() {
                    Some(next) if !next.starts_with("--") => next.clone(),
                    _ => return Err(UsageError::new(format!("{known} needs a value"))),
                },
            };
            if value.is_empty() {
                return Err(UsageError::new(format!("{known} needs a value")));
            }
            options.values.push((known, value));
        } else if name.starts_with('-') {
            return Err(UsageError::new(format!(
                "unknown option `{name}` for `{command}`"
            )));
        } else {
            return Err(UsageError::new(format!(
                "unexpected argument `{argument}` for `{command}`"
            )));
        }
    }
    Ok(options)
}

fn parse_rid(text: &str) -> Result<Rid, UsageError> {
    rids::find(text).ok_or_else(|| {
        UsageError::new(format!(
            "unknown RID `{text}`; the RIDs of spec 26 section 6.5 are: {}",
            rids::names()
        ))
    })
}

/// Parses the arguments after the program name.
///
/// # Errors
///
/// Returns a [`UsageError`] for a missing or unknown command, an unknown, repeated or incomplete option, a missing
/// required option, an unexpected argument, or a RID that is not in the table.
pub fn parse<S: AsRef<str>>(args: &[S]) -> Result<Command, UsageError> {
    let args: Vec<String> = args
        .iter()
        .map(|argument| argument.as_ref().to_owned())
        .collect();
    let Some((command, rest)) = args.split_first() else {
        return Err(UsageError::new("missing command"));
    };
    match command.as_str() {
        "build" => {
            let options = collect("build", rest, &["--rid", "--out"], &[])?;
            Ok(Command::Build {
                rid: parse_rid(options.require("build", "--rid")?)?,
                out: options.value("--out").map(PathBuf::from),
            })
        }
        "test" => {
            let options = collect(
                "test",
                rest,
                &["--rid", "--sanitize"],
                &["--bless", "--miri"],
            )?;
            let sanitizer = options.value("--sanitize");
            if sanitizer.is_some() || options.flag("--miri") {
                if rest.len()
                    > 1 + usize::from(rest.iter().any(|argument| argument == "--sanitize"))
                {
                    return Err(UsageError::new(
                        "--sanitize and --miri of `test` go with no other option",
                    ));
                }
                return match sanitizer {
                    None => Ok(Command::Miri),
                    Some("address") => Ok(Command::Sanitize),
                    Some(other) => Err(UsageError::new(format!(
                        "unknown sanitizer `{other}`; there is `address`, which finds leaks too"
                    ))),
                };
            }
            Ok(Command::Test {
                rid: options.value("--rid").map(parse_rid).transpose()?,
                bless: options.flag("--bless"),
            })
        }
        "fuzz" => {
            let options = collect(
                "fuzz",
                rest,
                &["--target", "--seconds", "--seed", "--findings", "--report"],
                &[],
            )?;
            let number = |name: &str, text: &str| match text.parse::<u64>() {
                Ok(number) if number > 0 => Ok(number),
                _ => Err(UsageError::new(format!(
                    "{name} needs a whole number above 0, not `{text}`"
                ))),
            };
            Ok(Command::Fuzz(fuzz::Options {
                target: options.require("fuzz", "--target")?.to_owned(),
                seconds: number("--seconds", options.require("fuzz", "--seconds")?)?,
                seed: options
                    .value("--seed")
                    .map_or(Ok(1), |text| number("--seed", text))?,
                findings: options.value("--findings").map(PathBuf::from),
                report: options.value("--report").map(PathBuf::from),
            }))
        }
        "run-on" => match rest {
            [system, program, arguments @ ..] if system == "android" => Ok(Command::RunOnAndroid {
                program: program.clone(),
                arguments: arguments.to_vec(),
            }),
            _ => Err(UsageError::new("`run-on` needs `android` and a program")),
        },
        "pack" => {
            let options = collect("pack", rest, &["--artifacts", "--out"], &[])?;
            Ok(Command::Pack {
                artifacts: PathBuf::from(options.require("pack", "--artifacts")?),
                out: PathBuf::from(options.require("pack", "--out")?),
            })
        }
        "gate" => {
            let options = collect("gate", rest, &["--rid"], &[])?;
            Ok(Command::Gate {
                rid: parse_rid(options.require("gate", "--rid")?)?,
            })
        }
        "repro-check" => {
            let options = collect("repro-check", rest, &["--rid"], &[])?;
            Ok(Command::ReproCheck {
                rid: parse_rid(options.require("repro-check", "--rid")?)?,
            })
        }
        "help" | "--help" | "-h" => {
            if rest.is_empty() {
                Ok(Command::Help)
            } else {
                Err(UsageError::new("`help` takes no arguments"))
            }
        }
        other => Err(UsageError::new(format!("unknown command `{other}`"))),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn rid(name: &str) -> Rid {
        rids::find(name).unwrap()
    }

    fn parse_line(line: &str) -> Result<Command, UsageError> {
        let words: Vec<&str> = line.split_whitespace().collect();
        parse(&words)
    }

    fn usage_message(line: &str) -> String {
        parse_line(line).unwrap_err().0
    }

    #[test]
    fn build_takes_a_rid_and_an_optional_out_directory() {
        assert_eq!(
            parse_line("build --rid win-x64").unwrap(),
            Command::Build {
                rid: rid("win-x64"),
                out: None
            }
        );
        assert_eq!(
            parse_line("build --rid linux-arm64 --out dist").unwrap(),
            Command::Build {
                rid: rid("linux-arm64"),
                out: Some(PathBuf::from("dist"))
            }
        );
        assert_eq!(
            parse_line("build --out=dist --rid=osx-arm64").unwrap(),
            Command::Build {
                rid: rid("osx-arm64"),
                out: Some(PathBuf::from("dist"))
            }
        );
    }

    #[test]
    fn test_takes_an_optional_rid_and_the_bless_flag() {
        assert_eq!(
            parse_line("test").unwrap(),
            Command::Test {
                rid: None,
                bless: false
            }
        );
        assert_eq!(
            parse_line("test --bless").unwrap(),
            Command::Test {
                rid: None,
                bless: true
            }
        );
        assert_eq!(
            parse_line("test --rid android-x64 --bless").unwrap(),
            Command::Test {
                rid: Some(rid("android-x64")),
                bless: true
            }
        );
    }

    #[test]
    fn test_takes_a_sanitizer_or_miri_alone() {
        for line in ["test --sanitize address", "test --sanitize=address"] {
            assert_eq!(parse_line(line).unwrap(), Command::Sanitize);
        }
        assert_eq!(parse_line("test --miri").unwrap(), Command::Miri);
        assert!(usage_message("test --sanitize").contains("needs a value"));
        assert!(usage_message("test --sanitize undefined").contains("`undefined`"));
        for line in [
            "test --miri --sanitize address",
            "test --miri --bless",
            "test --sanitize address --bless",
            "test --rid linux-x64 --sanitize=address",
        ] {
            assert!(usage_message(line).contains("no other option"), "{line}");
        }
    }

    #[test]
    fn the_runner_of_android_passes_every_argument_on() {
        assert_eq!(
            parse_line("run-on android a/b --exact --help x").unwrap(),
            Command::RunOnAndroid {
                program: "a/b".into(),
                arguments: vec!["--exact".into(), "--help".into(), "x".into()],
            }
        );
        assert!(usage_message("run-on ios a").contains("android"));
        assert!(usage_message("run-on android").contains("program"));
    }

    #[test]
    fn fuzz_needs_a_target_and_a_time() {
        assert_eq!(
            parse_line("fuzz --target decode --seconds 60 --seed 7 --findings f --report r")
                .unwrap(),
            Command::Fuzz(fuzz::Options {
                target: "decode".into(),
                seconds: 60,
                seed: 7,
                findings: Some("f".into()),
                report: Some("r".into()),
            })
        );
        assert!(usage_message("fuzz --seconds 60").contains("--target"));
        assert!(usage_message("fuzz --target decode").contains("--seconds"));
        for value in ["0", "-1", "x", "1.5"] {
            let message = usage_message(&format!("fuzz --target decode --seconds={value}"));
            assert!(message.contains("above 0"), "{message}");
        }
    }

    #[test]
    fn pack_needs_artifacts_and_out() {
        assert_eq!(
            parse_line("pack --artifacts in --out out").unwrap(),
            Command::Pack {
                artifacts: PathBuf::from("in"),
                out: PathBuf::from("out")
            }
        );
        assert!(usage_message("pack --out out").contains("--artifacts"));
        assert!(usage_message("pack --artifacts in").contains("--out"));
        assert!(usage_message("pack").contains("--artifacts"));
    }

    #[test]
    fn gate_and_repro_check_need_a_rid() {
        assert_eq!(
            parse_line("gate --rid linux-x64").unwrap(),
            Command::Gate {
                rid: rid("linux-x64")
            }
        );
        assert_eq!(
            parse_line("repro-check --rid win-x64").unwrap(),
            Command::ReproCheck {
                rid: rid("win-x64")
            }
        );
        assert!(usage_message("gate").contains("--rid"));
        assert!(usage_message("repro-check").contains("--rid"));
    }

    #[test]
    fn a_missing_rid_is_a_usage_error() {
        assert!(usage_message("build").contains("--rid"));
        assert!(usage_message("build --out dist").contains("--rid"));
        assert!(usage_message("build --rid").contains("needs a value"));
        assert!(usage_message("build --rid --out dist").contains("needs a value"));
        assert!(usage_message("build --rid=").contains("needs a value"));
        assert!(usage_message("test --rid").contains("needs a value"));
    }

    #[test]
    fn an_unknown_rid_lists_the_known_ones() {
        let message = usage_message("build --rid plan9-x64");

        assert!(message.contains("unknown RID `plan9-x64`"));
        assert!(message.contains("win-x64"));
        assert!(message.contains("linux-loongarch64"));
    }

    #[test]
    fn an_unknown_or_missing_command_is_a_usage_error() {
        assert_eq!(parse::<&str>(&[]).unwrap_err().0, "missing command");
        assert!(usage_message("deploy").contains("unknown command `deploy`"));
        assert!(usage_message("--rid win-x64").contains("unknown command"));
        assert!(usage_message("Build --rid win-x64").contains("unknown command"));
    }

    #[test]
    fn unknown_repeated_and_stray_arguments_are_usage_errors() {
        assert!(
            usage_message("build --rid win-x64 --verbose").contains("unknown option `--verbose`")
        );
        assert!(usage_message("build --rid win-x64 extra").contains("unexpected argument `extra`"));
        assert!(usage_message("build --rid win-x64 --rid win-x86").contains("more than once"));
        assert!(usage_message("test --bless --bless").contains("more than once"));
        assert!(usage_message("test --bless=1").contains("takes no value"));
        assert!(usage_message("gate --rid win-x64 --bless").contains("unknown option"));
    }

    #[test]
    fn help_is_a_command_without_arguments() {
        for line in ["help", "--help", "-h"] {
            assert_eq!(parse_line(line).unwrap(), Command::Help);
        }
        assert!(usage_message("help build").contains("takes no arguments"));
    }

    #[test]
    fn the_usage_text_names_every_command() {
        for command in [
            "build",
            "test",
            "fuzz",
            "pack",
            "gate",
            "repro-check",
            "help",
        ] {
            assert!(USAGE.contains(command), "{command}");
        }
    }
}
