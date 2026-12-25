//! The builds and tests for Android (spec 26 FR-NAT-122, FR-NAT-126, T26.12.03).
//!
//! The library is linked by clang of the NDK, for the oldest Android that .NET supports. That its segments fit pages of 16 KB is set in
//! `.cargo/config.toml` and checked by `elf.rs`.
//!
//! The tests run in an emulator that `adb` knows: the runner of cargo (`xtask run-on android`) copies each test program there and starts it.
//! The tests find their files by the path that they had when they were compiled, so the repository has to be in a folder that Android
//! has too: below `/data/local/tmp`. The workflow puts it there.

use std::path::{Path, PathBuf};
use std::process::Command;

use crate::rids::Rid;
use crate::tool::{self, Failure, Outcome};

/// The version of the NDK. The workflow installs the same one.
pub const NDK: &str = "27.1.12297006";

/// The API level of Android 5.0.
const API: u32 = 21;

/// The folder of Android that everybody may write to and run programs from.
const DEVICE_FOLDER: &str = "/data/local/tmp";

/// What the tests read, from the root of the repository.
const FIXTURES: [&str; 3] = ["native/crates", "native/tests", "tests/fixtures"];

/// The version in the file `source.properties` of an NDK.
fn revision(properties: &str) -> Option<&str> {
    properties
        .lines()
        .filter_map(|line| line.split_once('='))
        .find(|(name, _)| name.trim() == "Pkg.Revision")
        .map(|(_, value)| value.trim())
}

/// The folder of the NDK with version [`NDK`].
fn ndk() -> Result<PathBuf, Failure> {
    let sdk = ["ANDROID_HOME", "ANDROID_SDK_ROOT"]
        .into_iter()
        .filter_map(std::env::var_os)
        .map(|sdk| Path::new(&sdk).join("ndk").join(NDK));
    let mut folders = ["ANDROID_NDK_HOME", "ANDROID_NDK_ROOT"]
        .into_iter()
        .filter_map(std::env::var_os)
        .map(PathBuf::from)
        .chain(sdk);
    folders
        .find(|folder| {
            std::fs::read_to_string(folder.join("source.properties"))
                .is_ok_and(|text| revision(&text) == Some(NDK))
        })
        .ok_or_else(|| {
            Failure::new(format!(
                "the NDK {NDK} is not in ANDROID_NDK_HOME, ANDROID_NDK_ROOT or the folder ndk/{NDK} of ANDROID_HOME"
            ))
        })
}

/// The name that clang has for a target of Rust.
fn clang_target(triple: &str) -> String {
    let name = triple.replace("armv7-linux-androideabi", "armv7a-linux-androideabi");
    format!("{name}{API}")
}

/// The variables that make cargo and the crate `cc` use the compiler in `tools`.
fn variables(rid: &Rid, tools: &Path, script: &str) -> Vec<(String, PathBuf)> {
    let clang = |suffix: &str| {
        tools.join(format!(
            "{}-clang{suffix}{script}",
            clang_target(rid.triple)
        ))
    };
    let lower = rid.triple.replace('-', "_");
    vec![
        (tool::target_variable(rid.triple, "LINKER"), clang("")),
        (format!("CC_{lower}"), clang("")),
        (format!("CXX_{lower}"), clang("++")),
        (
            format!("AR_{lower}"),
            tools.join(format!("llvm-ar{}", std::env::consts::EXE_SUFFIX)),
        ),
    ]
}

/// The environment of a build for `rid`.
///
/// # Errors
///
/// Returns a [`Failure`] when the NDK is not installed.
pub fn environment(rid: &Rid) -> Result<Vec<(String, PathBuf)>, Failure> {
    let folder = ndk()?.join("toolchains").join("llvm").join("prebuilt");
    // There is one folder, for the system of the NDK.
    let tools = std::fs::read_dir(&folder)
        .ok()
        .and_then(|mut entries| entries.find_map(Result::ok))
        .ok_or_else(|| Failure::new(format!("the NDK has nothing in {}", folder.display())))?
        .path()
        .join("bin");
    let script = if cfg!(windows) { ".cmd" } else { "" };
    Ok(variables(rid, &tools, script))
}

fn adb() -> Command {
    let sdk = std::env::var_os("ANDROID_HOME").or_else(|| std::env::var_os("ANDROID_SDK_ROOT"));
    let program = sdk
        .map(|sdk| {
            Path::new(&sdk)
                .join("platform-tools")
                .join(format!("adb{}", std::env::consts::EXE_SUFFIX))
        })
        .filter(|path| path.is_file())
        .unwrap_or_else(|| "adb".into());
    Command::new(program)
}

/// `true` for a path that Android can have too.
fn is_on_device(path: &Path) -> bool {
    path.starts_with(DEVICE_FOLDER)
}

/// Copies the files that the tests read to the emulator.
///
/// # Errors
///
/// Returns a [`Failure`] when the repository is in a folder that Android does not have, and when `adb` fails.
pub fn prepare_tests(native_root: &Path) -> Outcome {
    let root = native_root.parent().unwrap_or(native_root);
    if !is_on_device(root) {
        return Err(Failure::new(format!(
            "the tests look for their files at the path of the repository, which has to exist on Android too: put it below {DEVICE_FOLDER}, \
             not in {}",
            root.display()
        )));
    }
    for name in FIXTURES {
        let from = root.join(name);
        let mut make = adb();
        make.arg("shell")
            .arg(format!("mkdir -p '{}'", from.display()));
        tool::run(&mut make, "adb shell")?;
        // The dot stands for the content of the folder, which goes into the one that exists.
        let mut push = adb();
        push.arg("push").arg(from.join(".")).arg(&from);
        tool::run(&mut push, "adb push")?;
    }
    Ok(())
}

/// A word for the shell of Android.
fn quoted(word: &str) -> String {
    format!("'{}'", word.replace('\'', "'\\''"))
}

/// Copies `program` to the emulator and runs it there.
///
/// # Errors
///
/// Returns a [`Failure`] when `adb` or the program fails.
pub fn run_program(program: &str, arguments: &[String]) -> Outcome {
    let name = Path::new(program)
        .file_name()
        .map(|name| name.to_string_lossy().into_owned())
        .unwrap_or_default();
    let place = format!("{DEVICE_FOLDER}/{name}");
    let mut push = adb();
    push.args(["push", program, &place]);
    tool::run(&mut push, "adb push")?;
    let words: Vec<String> = std::iter::once(&place)
        .chain(arguments)
        .map(|word| quoted(word))
        .collect();
    let line = format!(
        "chmod 755 {0} && cd {DEVICE_FOLDER} && {1}; status=$?; rm -f {0}; exit $status",
        quoted(&place),
        words.join(" ")
    );
    let mut shell = adb();
    shell.arg("shell").arg(line);
    tool::run(&mut shell, &format!("{name} on Android"))
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::rids;
    use crate::source;

    #[test]
    fn the_version_of_an_ndk_is_read() {
        let text =
            "Pkg.Desc = Android NDK\nPkg.Revision = 27.1.12297006\nPkg.BaseRevision = 27.1.1\n";
        assert_eq!(revision(text), Some(NDK));
        assert_eq!(revision("Pkg.Desc = Android NDK\n"), None);
    }

    #[test]
    fn the_workflow_installs_the_version_that_is_asked_for() {
        let workflow =
            source::read(&tool::native_root().join("../.github/workflows/native.yml")).unwrap();
        assert!(workflow.contains(&format!("ANDROID_NDK_VERSION: \"{NDK}\"")));
    }

    #[test]
    fn each_abi_has_a_compiler_of_the_ndk() {
        let names = [
            ("android-arm64", "aarch64-linux-android21-clang"),
            ("android-x64", "x86_64-linux-android21-clang"),
            ("android-arm", "armv7a-linux-androideabi21-clang"),
            ("android-x86", "i686-linux-android21-clang"),
        ];
        for (rid, name) in names {
            let rid = rids::find(rid).unwrap();
            let variables = variables(&rid, Path::new("bin"), "");
            assert_eq!(variables[0].1, Path::new("bin").join(name));
            assert_eq!(variables[2].1, Path::new("bin").join(format!("{name}++")));
        }
        let rid = rids::find("android-arm").unwrap();
        let variables = variables(&rid, Path::new("bin"), ".cmd");
        assert_eq!(
            variables[0].0,
            "CARGO_TARGET_ARMV7_LINUX_ANDROIDEABI_LINKER"
        );
        assert_eq!(variables[1].0, "CC_armv7_linux_androideabi");
        assert!(
            variables[0]
                .1
                .ends_with("armv7a-linux-androideabi21-clang.cmd")
        );
    }

    #[test]
    fn the_segments_are_aligned_for_pages_of_16_kb() {
        let config = source::read(&tool::native_root().join(".cargo/config.toml")).unwrap();
        assert!(config.contains("max-page-size=16384"));
    }

    #[test]
    fn the_tests_need_a_path_that_android_has() {
        assert!(is_on_device(Path::new("/data/local/tmp/powersharp")));
        assert!(!is_on_device(Path::new("/home/runner/work/powersharp")));
        assert!(prepare_tests(Path::new("/home/runner/native")).is_err());
        assert_eq!(quoted("a'b c"), "'a'\\''b c'");
    }
}
