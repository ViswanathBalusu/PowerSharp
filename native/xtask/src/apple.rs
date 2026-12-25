//! The static libraries for iOS, tvOS and Mac Catalyst (spec 26 FR-NAT-123, FR-NAT-126, T26.12.04).
//!
//! A static library does not say which libraries of the system it needs. rustc does (`--print native-static-libs`), and an app that uses the
//! package gets them from `buildTransitive/PowerSharp.Rendering.Native.targets` of the .NET project. The build fails when the two differ.

use std::path::Path;
use std::process::Command;

use crate::rids::Rid;
use crate::source;
use crate::tool::{self, Failure, Outcome};

/// The targets of the package, from `native/`.
const TARGETS: &str =
    "../src/PowerSharp.Rendering.Native/buildTransitive/PowerSharp.Rendering.Native.targets";

/// What rustc writes before the flags.
const MARK: &str = "native-static-libs:";

/// Adds the request for the flags to a `cargo rustc`, after all other arguments.
pub fn add_link_report(cargo: &mut Command) {
    cargo.args(["--", "--print=native-static-libs"]);
}

/// The flags in the output of rustc, each once: it repeats those that several crates ask for.
fn reported_flags(log: &str) -> Option<Vec<String>> {
    let line = log.lines().find_map(|line| line.split_once(MARK))?.1;
    let mut flags: Vec<String> = Vec::new();
    for flag in line.split_whitespace() {
        // Colours of the terminal are not part of a flag.
        let flag = flag.split('\u{1b}').next().unwrap_or(flag);
        if !flag.is_empty() && !flags.iter().any(|known| known == flag) {
            flags.push(flag.to_owned());
        }
    }
    Some(flags)
}

/// The flags that the targets file gives to the linker of an app.
fn recorded_flags(targets: &str) -> Option<Vec<String>> {
    let (_, rest) = targets.split_once("<PowerSharpNativeLinkerFlags>")?;
    let (flags, _) = rest.split_once("</PowerSharpNativeLinkerFlags>")?;
    Some(flags.split_whitespace().map(str::to_owned).collect())
}

/// Compares the flags that rustc reported in `log` with the recorded ones, and links a program with the library.
///
/// # Errors
///
/// Returns a [`Failure`] when the flags differ or the program cannot be linked.
pub fn check(rid: &Rid, library: &Path, log: &str) -> Outcome {
    let reported = reported_flags(log).ok_or_else(|| {
        Failure::new("rustc did not say which system libraries the library needs")
    })?;
    let targets = source::read(&tool::native_root().join(TARGETS)).map_err(Failure::new)?;
    let recorded = recorded_flags(&targets)
        .ok_or_else(|| Failure::new(format!("{TARGETS} has no PowerSharpNativeLinkerFlags")))?;
    if reported != recorded {
        return Err(Failure::new(format!(
            "{} needs `{}`, but {TARGETS} gives `{}` to the linker of an app (FR-NAT-123)",
            rid.rid,
            reported.join(" "),
            recorded.join(" ")
        )));
    }
    println!("xtask: an app links it with {}", recorded.join(" "));
    link_program(rid, library, &recorded)
}

/// The SDK of `rid` and the name that clang has for it, with the oldest version that .NET supports.
fn sdk_and_target(rid: &Rid) -> Option<(&'static str, String)> {
    let (system, processor) = rid.rid.split_once('-')?;
    let processor = if processor == "x64" {
        "x86_64"
    } else {
        processor
    };
    let (sdk, version) = match system {
        "ios" => ("iphoneos", "ios12.2"),
        "iossimulator" => ("iphonesimulator", "ios14.0-simulator"),
        "tvos" => ("appletvos", "tvos12.2"),
        "tvossimulator" => ("appletvsimulator", "tvos14.0-simulator"),
        "maccatalyst" => ("macosx", "ios15.0-macabi"),
        _ => return None,
    };
    Some((sdk, format!("{processor}-apple-{version}")))
}

/// Links a program that calls `ps_get_api` with nothing but the library and the recorded flags, so that a missing one shows here and not in
/// an app. It stays beside the build output and is not run.
fn link_program(rid: &Rid, library: &Path, flags: &[String]) -> Outcome {
    let (sdk, target) = sdk_and_target(rid)
        .ok_or_else(|| Failure::new(format!("{} has no SDK of Apple", rid.rid)))?;
    let mut find = Command::new("xcrun");
    find.args(["--sdk", sdk, "--show-sdk-path"]);
    if let Err(failure) = tool::capture(&mut find, "xcrun") {
        // The command line tools of Xcode have the SDK of macOS only. A workflow has all of them.
        if std::env::var_os("CI").is_some() {
            return Err(failure);
        }
        println!(
            "xtask: no program was linked with the library: Xcode with the SDK {sdk} is not installed"
        );
        return Ok(());
    }
    let folder = std::env::temp_dir().join(format!("ps-link-{}-{}", rid.rid, std::process::id()));
    let failed = |error: std::io::Error| Failure::new(format!("{}: {error}", folder.display()));
    std::fs::create_dir_all(&folder).map_err(failed)?;
    let source = folder.join("main.c");
    std::fs::write(&source, PROGRAM).map_err(failed)?;
    let mut clang = Command::new("xcrun");
    clang
        .args(["--sdk", sdk, "clang", "-target", &target, "-nodefaultlibs"])
        .arg(&source)
        .arg("-I")
        .arg(tool::native_root().join("include"))
        .arg("-Wl,-force_load")
        .arg(format!("-Wl,{}", library.display()))
        .args(flags)
        .arg("-o")
        .arg(folder.join("program"));
    let result = tool::run(&mut clang, "the link of a C program with the library");
    std::fs::remove_dir_all(&folder).map_err(failed)?;
    result
}

/// `ps_get_api` is the one function that the library has for others (FR-NAT-003).
const PROGRAM: &str = "\
#define PS_STATIC
#include \"powersharp_render.h\"

int main(void)
{
    const PsApi* api = 0;
    return (int)ps_get_api(1, 0, &api);
}
";

/// The program that starts a test of `rid`: the simulator that is running, or nothing for Mac Catalyst, whose programs run on macOS.
///
/// # Errors
///
/// Returns a [`Failure`] when no simulator is running, or for a RID of a device.
pub fn test_runner(rid: &Rid) -> Result<Option<String>, Failure> {
    if rid.rid.starts_with("maccatalyst") {
        return Ok(None);
    }
    if !rid.rid.contains("simulator") {
        return Err(Failure::new(format!(
            "the tests of {} need a device; run those of its simulator",
            rid.rid
        )));
    }
    let mut list = Command::new("xcrun");
    list.args(["simctl", "list", "devices", "booted"]);
    let devices = tool::capture(&mut list, "xcrun simctl list")?;
    if !devices.contains("(Booted)") {
        return Err(Failure::new(
            "no simulator is running; start one with `xcrun simctl boot <device>`",
        ));
    }
    // `--standalone` is for simulators that are not running. The program sees the files of the Mac.
    Ok(Some("xcrun simctl spawn booted".to_owned()))
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::rids;

    #[test]
    fn each_flag_of_rustc_is_taken_once() {
        let log = "   Compiling x\nnote: native-static-libs: -lSystem -lc -lm -lSystem\u{1b}[0m\n\nFinished\n";
        assert_eq!(reported_flags(log).unwrap(), ["-lSystem", "-lc", "-lm"]);
        assert_eq!(reported_flags("Finished\n"), None);
    }

    #[test]
    fn the_targets_file_has_flags_for_the_linker() {
        let targets = source::read(&tool::native_root().join(TARGETS)).unwrap();
        let flags = recorded_flags(&targets).unwrap();
        assert!(flags.iter().all(|flag| flag.starts_with('-')), "{flags:?}");
        assert!(!flags.is_empty());
        assert_eq!(recorded_flags("<Project />"), None);
    }

    #[test]
    fn every_static_library_of_apple_has_an_sdk() {
        for rid in rids::ALL.iter().filter(|rid| rid.is_apple_static()) {
            assert!(sdk_and_target(rid).is_some(), "{}", rid.rid);
        }
        let target = |rid: &str| sdk_and_target(&rids::find(rid).unwrap()).unwrap().1;
        assert_eq!(target("iossimulator-x64"), "x86_64-apple-ios14.0-simulator");
        assert_eq!(target("maccatalyst-arm64"), "arm64-apple-ios15.0-macabi");
    }

    #[test]
    fn a_device_runs_no_tests_and_mac_catalyst_needs_no_runner() {
        assert!(test_runner(&rids::find("ios-arm64").unwrap()).is_err());
        assert_eq!(
            test_runner(&rids::find("maccatalyst-arm64").unwrap()),
            Ok(None)
        );
    }
}
