//! `cargo xtask fuzz --target <name> --seconds <n>` (spec 26 TR-NAT-005, T26.14.03): a campaign of one fuzz target.
//!
//! The target is built with the counters of the compiler, runs its seeds and what earlier campaigns kept, and then new inputs until it
//! has used the time. The driver (`fuzz/src/driver.rs`) ends an input after 10 seconds, and the allocator of the targets ends one that
//! takes more memory than its budget. Afterwards the corpus in `fuzz/corpus/<target>` is reduced to the inputs that reach something the
//! smaller ones do not.
//!
//! A finding may be a vulnerability (FR-TST-500, FR-TST-503), so its input and the message of its failure go into the finding store only,
//! in the layout of the managed fuzzer (SR-TST-006): `PowerSharp.Fuzz report-findings` plans the reports of both. The output of the command
//! has the kind, the signature and the folder. The campaign goes on after a finding with the next seed, and fails at its end.

use std::io::{BufRead, BufReader, Read};
use std::path::{Path, PathBuf};
use std::process::{Command, ExitStatus, Stdio};
use std::time::{Duration, Instant, SystemTime, UNIX_EPOCH};

use crate::json::{self, Json, object};
use crate::rids;
use crate::sanitize;
use crate::sha256;
use crate::source;
use crate::tool::{self, Failure, Outcome};

/// Below `native/`. The counters are in every crate, so the output is apart from the regular one.
const TARGET_FOLDER: &str = "target/fuzz";

/// The counters that tell the driver what an input reached.
const RUST_FLAGS: &str = "-Cpasses=sancov-module -Cllvm-args=-sanitizer-coverage-level=3 -Cllvm-args=-sanitizer-coverage-inline-8bit-counters";

/// The dynamic library is linked too, and has the counters without the driver that announces them.
const RUST_FLAGS_APPLE: &str = " -Clink-arg=-Wl,-undefined,dynamic_lookup";

/// The campaign ends after this many findings: one defect can stop every run early.
const MOST_FINDINGS: usize = 10;

/// The frames of a signature, as many as those of the managed fuzzer.
const FRAMES: usize = 5;

/// The crates whose frames make up a signature. `ps_fuzz` is not one: its frames are the same for every finding of a target.
const CRATES: [&str; 8] = [
    "powersharp_render",
    "ps_compose",
    "ps_dl",
    "ps_geom",
    "ps_image",
    "ps_paint",
    "ps_raster",
    "ps_simd",
];

/// What the command line says.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Options {
    /// The name of a file of `fuzz/fuzz_targets`.
    pub target: String,
    /// Seconds of the processor.
    pub seconds: u64,
    /// Of the inputs; a campaign with another seed makes others.
    pub seed: u64,
    /// The finding store; `None` is `target/fuzz/findings`.
    pub findings: Option<PathBuf>,
    /// The folder of the numbers of the campaign; `None` is `target/fuzz/report`.
    pub report: Option<PathBuf>,
}

/// What a failed run of a target says about itself, as `stack.txt` of the store has it.
#[derive(Debug, PartialEq, Eq)]
struct Signature {
    kind: &'static str,
    exception: Option<String>,
    frames: Vec<String>,
}

impl Signature {
    /// Reads the output of a target that ended early, whose status names a signal on Unix.
    fn read(output: &str, signal: Option<i32>) -> Self {
        let has = |text: &str| output.contains(text);
        let (kind, exception) = if has("is beyond the memory budget") {
            ("MemoryBudgetExceeded", None)
        } else if has("The input took ") {
            ("TimeBudgetExceeded", None)
        } else if has("has overflowed its stack") {
            ("StackOverflow", None)
        } else if has("panicked at ") {
            ("UnexpectedException", Some("panic".to_owned()))
        } else {
            (
                "WorkerCrash",
                signal.map(|signal| format!("signal {signal}")),
            )
        };
        Self {
            kind,
            exception,
            frames: frames(output),
        }
    }

    /// The canonical text of the managed fuzzer (`StackSignature.Text`).
    fn text(&self) -> String {
        let mut text = format!(
            "kind: {}\nexception: {}\n",
            self.kind,
            self.exception.as_deref().unwrap_or("-")
        );
        for frame in &self.frames {
            text.push_str(&format!("at {frame}\n"));
        }
        text
    }

    /// The name of the folder of the finding (`StackSignature.Hash`).
    fn hash(&self) -> String {
        let mut hash = sha256::hex(self.text().as_bytes());
        hash.truncate(16);
        hash
    }
}

/// The innermost frames of the core in a backtrace, by name: the places in the files change with every edit. Without one, the file in which
/// a panic was.
fn frames(output: &str) -> Vec<String> {
    let mut frames: Vec<String> = Vec::new();
    for line in output.lines() {
        let Some((number, name)) = line.trim_start().split_once(": ") else {
            continue;
        };
        if number.is_empty() || !number.bytes().all(|byte| byte.is_ascii_digit()) {
            continue;
        }
        let name = plain_name(name);
        let is_core = CRATES.iter().any(|package| {
            name.strip_prefix(package)
                .is_some_and(|rest| rest.starts_with("::"))
        });
        if is_core && frames.last() != Some(&name) {
            frames.push(name);
        }
    }
    frames.truncate(FRAMES);
    if frames.is_empty()
        && let Some(place) = output
            .split("panicked at ")
            .nth(1)
            .and_then(|rest| rest.lines().next())
    {
        let file = place.split(".rs").next().unwrap_or(place);
        frames.push(format!("{}.rs", file.replace('\\', "/")));
    }
    frames
}

/// The path of a function without the marks of generics, closures and the compiler: `<ps_dl::Reader>::read::{closure#0}` is
/// `ps_dl::Reader::read`.
fn plain_name(name: &str) -> String {
    let name: String = name
        .trim()
        .chars()
        .filter(|character| !"<>&*".contains(*character))
        .collect();
    // The type before `as` says where the function is, and the arguments behind it do not.
    let name = match name.split_once(" as ") {
        Some((own, rest)) => format!("{own}::{}", rest.rsplit("::").next().unwrap_or(rest)),
        None => name,
    };
    name.split("::")
        .filter(|part| {
            let is_hash = part.len() == 17
                && part.starts_with('h')
                && part.bytes().skip(1).all(|byte| byte.is_ascii_hexdigit());
            !part.is_empty() && !part.starts_with('{') && !is_hash
        })
        .collect::<Vec<_>>()
        .join("::")
}

/// `yyyy-MM-ddTHH:mm:ss.fffffffZ`, as `meta.json` of the managed fuzzer has it.
fn time_text(time: Duration) -> String {
    let seconds = tool::utc(time.as_secs());
    format!(
        "{}.{:07}Z",
        seconds.trim_end_matches('Z'),
        time.subsec_nanos() / 100
    )
}

/// One run of a program of a target.
struct Run {
    status: ExitStatus,
    /// What it wrote to its standard error, which can have a part of the input.
    errors: String,
    /// The number of inputs, from the last line that has one.
    inputs: u64,
    /// The counted features, from the same line.
    features: u64,
}

/// The number before a word: 12 in `12 runs, 34 features` for `runs`.
fn number_before(line: &str, word: &str) -> Option<u64> {
    let mut last = "";
    for part in line.split([' ', ',']).filter(|part| !part.is_empty()) {
        if part == word {
            return last.parse().ok();
        }
        last = part;
    }
    None
}

/// Runs a program and shows its progress, which holds no input.
fn watch(command: &mut Command) -> Result<Run, Failure> {
    println!("xtask: {}", tool::display(command));
    let failed = |error: std::io::Error| Failure::new(format!("the fuzz target: {error}"));
    let mut child = command
        .stdin(Stdio::null())
        .stdout(Stdio::piped())
        .stderr(Stdio::piped())
        .spawn()
        .map_err(failed)?;
    let errors = child.stderr.take().map(|mut pipe| {
        std::thread::spawn(move || {
            let mut bytes = Vec::new();
            // What was read before an error still tells more than nothing.
            let _ = pipe.read_to_end(&mut bytes);
            String::from_utf8_lossy(&bytes).into_owned()
        })
    });
    let (mut inputs, mut features) = (0, 0);
    if let Some(pipe) = child.stdout.take() {
        for line in BufReader::new(pipe).lines() {
            let line = line.map_err(failed)?;
            println!("{line}");
            inputs = number_before(&line, "runs").unwrap_or(inputs);
            features = number_before(&line, "features").unwrap_or(features);
        }
    }
    let status = child.wait().map_err(failed)?;
    let errors = errors
        .and_then(|thread| thread.join().ok())
        .unwrap_or_default();
    Ok(Run {
        status,
        errors,
        inputs,
        features,
    })
}

#[cfg(unix)]
fn signal(status: ExitStatus) -> Option<i32> {
    std::os::unix::process::ExitStatusExt::signal(&status)
}

#[cfg(not(unix))]
fn signal(_: ExitStatus) -> Option<i32> {
    None
}

/// The flags of the compiler for a system.
fn rust_flags(triple: &str) -> String {
    let more = if triple.contains("-apple-") {
        RUST_FLAGS_APPLE
    } else {
        ""
    };
    format!("{RUST_FLAGS}{more}")
}

fn build(root: &Path, triple: &str) -> Command {
    let mut command = tool::cargo();
    command
        .args([
            "build",
            "--release",
            "--locked",
            "--target",
            triple,
            "--target-dir",
        ])
        .arg(root.join(TARGET_FOLDER))
        .arg("--manifest-path")
        .arg(root.join("fuzz").join("Cargo.toml"))
        .env("RUSTFLAGS", rust_flags(triple));
    command
}

/// The places of a campaign.
struct Campaign<'a> {
    options: &'a Options,
    root: PathBuf,
    program: PathBuf,
    /// Receives the inputs of the findings until they are stored.
    work: PathBuf,
    corpus: PathBuf,
    findings: PathBuf,
}

impl Campaign<'_> {
    fn command(&self) -> Command {
        let mut command = Command::new(&self.program);
        command.current_dir(&self.root).env("RUST_BACKTRACE", "1");
        command
    }

    /// Runs the seeds, the corpus and new inputs.
    fn fuzz(&self, seconds: u64, seed: u64) -> Command {
        let mut command = self.command();
        command
            .arg(format!("-cpu_time={seconds}"))
            .arg(format!("-seed={seed}"))
            .arg(format!("-artifact_prefix={}/", self.work.display()))
            .arg(format!("-corpus={}", self.corpus.display()))
            .args(sanitize::inputs(&self.root, &self.options.target));
        command
    }

    /// Stores the finding of a run that ended early and returns its signature.
    fn store(&self, run: &Run, seed: u64) -> Result<Signature, Failure> {
        let failed = |error: std::io::Error| Failure::new(format!("the finding store: {error}"));
        let input = std::fs::read_dir(&self.work)
            .map_err(failed)?
            .filter_map(|entry| Some(entry.ok()?.path()))
            .find(|path| {
                path.file_name()
                    .is_some_and(|name| name.to_string_lossy().starts_with("crash-"))
            });
        let Some(input) = input else {
            return Err(Failure::new(format!(
                "the fuzz target {} ended with {} and wrote no input",
                self.options.target, run.status
            )));
        };
        let signature = Signature::read(&run.errors, signal(run.status));

        // An input that hangs takes 10 seconds each time.
        let trials = if signature.kind == "TimeBudgetExceeded" {
            30
        } else {
            2000
        };
        let mut minimize = self.command();
        minimize
            .arg(format!("-minimize={}", input.display()))
            .arg(format!("-runs={trials}"))
            .stdout(Stdio::null())
            .stderr(Stdio::null());
        // Without a smaller input the finding is stored all the same.
        let _ = minimize.status();
        let smaller = input.with_extension("min");

        let name = format!("native-{}", self.options.target);
        let hash = signature.hash();
        let folder = self.findings.join(&name).join(&hash);
        std::fs::create_dir_all(&folder).map_err(failed)?;
        std::fs::rename(&input, folder.join("input.bin")).map_err(failed)?;
        if smaller.is_file() {
            std::fs::rename(&smaller, folder.join("minimized.bin")).map_err(failed)?;
        }
        std::fs::write(folder.join("output.txt"), &run.errors).map_err(failed)?;
        std::fs::write(folder.join("stack.txt"), signature.text()).map_err(failed)?;
        let now = time_text(
            SystemTime::now()
                .duration_since(UNIX_EPOCH)
                .unwrap_or_default(),
        );
        let metadata = object([
            ("schema", 1_u64.into()),
            ("target", name.clone().into()),
            ("kind", signature.kind.into()),
            ("signature", hash.clone().into()),
            (
                "exception",
                signature.exception.clone().map_or(Json::Null, Json::from),
            ),
            ("engine", "ps-fuzz".into()),
            ("engineVersion", env!("CARGO_PKG_VERSION").into()),
            ("seed", seed.into()),
            ("firstSeen", now.clone().into()),
            ("lastSeen", now.into()),
            (
                "message",
                "The output of the target is in output.txt.".into(),
            ),
        ]);
        std::fs::write(folder.join("meta.json"), json::write(&metadata)).map_err(failed)?;
        println!(
            "xtask: a finding: {}, signature {hash}, in {}",
            signature.kind,
            folder.display()
        );
        Ok(signature)
    }

    /// Reduces the corpus to the inputs that are needed for what it reaches. It stays as it is when one of them fails.
    fn reduce(&self) -> Outcome {
        let failed = |error: std::io::Error| Failure::new(format!("the corpus: {error}"));
        if !self.corpus.is_dir() {
            return Ok(());
        }
        let smaller = self.work.join("corpus");
        let mut merge = self.command();
        merge
            .arg(format!("-merge={}", smaller.display()))
            .arg(format!("-artifact_prefix={}/merge-", self.work.display()))
            .arg(&self.corpus);
        let run = watch(&mut merge)?;
        if run.status.success() {
            std::fs::remove_dir_all(&self.corpus).map_err(failed)?;
            std::fs::create_dir_all(&self.corpus).map_err(failed)?;
            // The folders can be on two disks, so the files are copied.
            for entry in std::fs::read_dir(&smaller).map_err(failed)? {
                let entry = entry.map_err(failed)?;
                std::fs::copy(entry.path(), self.corpus.join(entry.file_name())).map_err(failed)?;
            }
        } else {
            println!("xtask: the corpus was not reduced: an input of it fails");
        }
        Ok(())
    }
}

/// The Git tree of `native/`, which names the sources that the campaign tested. The gate of a release compares it.
fn source_tree(root: &Path) -> Json {
    let mut git = Command::new("git");
    git.current_dir(root).args(["rev-parse", "HEAD:./"]);
    tool::capture(&mut git, "git rev-parse").map_or(Json::Null, |tree| tree.trim().into())
}

fn files(folder: &Path) -> u64 {
    std::fs::read_dir(folder).map_or(0, |entries| entries.count() as u64)
}

/// Runs the campaign.
///
/// # Errors
///
/// Returns a [`Failure`] for an unknown target, a build that fails, and a campaign with a finding.
pub fn run(options: &Options) -> Outcome {
    let failed = |error: std::io::Error| Failure::new(format!("the fuzz campaign: {error}"));
    let root = tool::native_root();
    let targets = source::fuzz_targets(&root).map_err(Failure::new)?;
    if !targets.contains(&options.target) {
        return Err(Failure::new(format!(
            "there is no fuzz target `{}`; the targets are: {}",
            options.target,
            targets.join(", ")
        )));
    }
    let triple = rids::host()
        .ok_or_else(|| Failure::new("the fuzz targets run on a host of spec 26 section 6.5"))?
        .triple;
    tool::run(
        &mut build(&root, triple),
        "the build of the fuzz targets with counters",
    )?;

    let current = std::env::current_dir().map_err(failed)?;
    let place = |given: &Option<PathBuf>, default: &str| match given {
        Some(path) => current.join(path),
        None => root.join(TARGET_FOLDER).join(default),
    };
    let campaign = Campaign {
        options,
        program: root
            .join(TARGET_FOLDER)
            .join(triple)
            .join("release")
            .join(format!(
                "{}{}",
                options.target,
                std::env::consts::EXE_SUFFIX
            )),
        work: root
            .join(TARGET_FOLDER)
            .join(format!("work-{}", options.target)),
        corpus: root.join("fuzz").join("corpus").join(&options.target),
        findings: place(&options.findings, "findings"),
        root: root.clone(),
    };
    if campaign.work.is_dir() {
        std::fs::remove_dir_all(&campaign.work).map_err(failed)?;
    }
    std::fs::create_dir_all(&campaign.work).map_err(failed)?;

    let mut seed = options.seed;
    let mut left = options.seconds;
    let mut findings = 0;
    let (mut inputs, mut features) = (0, 0);
    while left > 0 && findings < MOST_FINDINGS {
        let start = Instant::now();
        let run = watch(&mut campaign.fuzz(left, seed))?;
        inputs += run.inputs;
        features = features.max(run.features);
        if run.status.success() {
            break;
        }
        campaign.store(&run, seed)?;
        findings += 1;
        seed += 1;
        left = left.saturating_sub(start.elapsed().as_secs().max(1));
    }
    campaign.reduce()?;

    let report = place(&options.report, "report");
    std::fs::create_dir_all(&report).map_err(failed)?;
    let numbers = object([
        ("target", options.target.as_str().into()),
        ("nativeTree", source_tree(&root)),
        ("seconds", options.seconds.into()),
        ("seed", options.seed.into()),
        ("runs", inputs.into()),
        ("features", features.into()),
        ("corpusFiles", files(&campaign.corpus).into()),
        ("findings", (findings as u64).into()),
    ]);
    let path = report.join(format!("{}.json", options.target));
    std::fs::write(&path, json::write(&numbers)).map_err(failed)?;
    println!("xtask: wrote {}", path.display());
    if findings > 0 {
        return Err(Failure::new(format!(
            "{findings} runs of {} ended with a finding; the inputs are in {}",
            options.target,
            campaign.findings.display()
        )));
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    const PANIC: &str = "\
thread 'main' (42) panicked at crates/ps-dl/src/reader.rs:12:5:
index out of bounds: the len is 3 but the index is 7
stack backtrace:
   0: __rustc::rust_begin_unwind
             at /rustc/20ddd/library/std/src/panicking.rs:689:5
   1: core::panicking::panic_fmt
   2: <ps_dl::reader::Reader>::read::<u32>::{closure#0}
             at /home/runner/ps-dl/src/reader.rs:12:5
   3: <ps_dl::reader::Reader>::read::<u32>
   4: ps_dl::decode::decode::h0123456789abcdef
   5: <ps_geom::Path as core::iter::Iterator>::next
   6: ps_fuzz::targets::decode
   7: ps_fuzz::driver::run
The input of 17 bytes is in /tmp/crash-0123456789abcdef
";

    #[test]
    fn a_panic_is_known_by_its_innermost_functions() {
        let signature = Signature::read(PANIC, Some(6));

        assert_eq!(signature.kind, "UnexpectedException");
        assert_eq!(
            signature.frames,
            [
                "ps_dl::reader::Reader::read::u32",
                "ps_dl::decode::decode",
                "ps_geom::Path::next"
            ]
        );
        // The line of the panic and the input are not in it, so an edit elsewhere in the file makes no new finding.
        let moved = PANIC.replace(":12:5", ":99:1").replace("is 7", "is 8");
        assert_eq!(Signature::read(&moved, Some(6)).hash(), signature.hash());
    }

    #[test]
    fn the_text_and_the_name_are_those_of_the_managed_fuzzer() {
        let signature = Signature {
            kind: "WorkerCrash",
            exception: None,
            frames: vec!["a::b".into()],
        };
        assert_eq!(
            signature.text(),
            "kind: WorkerCrash\nexception: -\nat a::b\n"
        );
        assert_eq!(
            signature.hash(),
            sha256::hex(b"kind: WorkerCrash\nexception: -\nat a::b\n")
                .chars()
                .take(16)
                .collect::<String>()
        );
    }

    #[test]
    fn every_end_of_a_target_has_a_kind() {
        for (output, kind) in [
            (
                "An allocation of 9 bytes, with which 9 are live, is beyond the memory budget.",
                "MemoryBudgetExceeded",
            ),
            ("The input took more than 10s.", "TimeBudgetExceeded"),
            ("The input took 11s.", "TimeBudgetExceeded"),
            (
                "thread 'main' (1) has overflowed its stack",
                "StackOverflow",
            ),
            ("", "WorkerCrash"),
        ] {
            assert_eq!(Signature::read(output, None).kind, kind, "{output}");
        }
        assert_eq!(
            Signature::read("", Some(11)).exception.as_deref(),
            Some("signal 11")
        );
    }

    #[test]
    fn a_panic_without_a_backtrace_is_known_by_its_file() {
        let output = "thread 'main' (1) panicked at crates\\ps-dl\\src\\reader.rs:12:5:\nno\n";
        assert_eq!(frames(output), ["crates/ps-dl/src/reader.rs"]);
    }

    #[test]
    fn times_have_the_seven_digits_of_dotnet() {
        assert_eq!(
            time_text(Duration::from_nanos(1_234_567_890)),
            "1970-01-01T00:00:01.2345678Z"
        );
    }

    #[test]
    fn numbers_are_read_from_the_lines_of_the_driver() {
        let line = "decode: 1200 runs in 60 s without a finding, seed 3, 450 features, 7 new inputs, slowest 1ms";
        assert_eq!(number_before(line, "runs"), Some(1200));
        assert_eq!(number_before(line, "features"), Some(450));
        assert_eq!(number_before("abc", "runs"), None);
    }

    #[test]
    fn the_counters_and_the_driver_get_what_they_need() {
        let root = tool::native_root();
        assert!(rust_flags("aarch64-apple-darwin").ends_with("dynamic_lookup"));
        assert!(!rust_flags("x86_64-unknown-linux-gnu").contains("dynamic_lookup"));
        let options = Options {
            target: "decode".into(),
            seconds: 60,
            seed: 5,
            findings: None,
            report: None,
        };
        let campaign = Campaign {
            options: &options,
            root: root.clone(),
            program: "decode".into(),
            work: "work".into(),
            corpus: "corpus".into(),
            findings: "findings".into(),
        };
        let line = tool::display(&campaign.fuzz(60, 5)).replace('\\', "/");
        assert!(
            line.starts_with("decode -cpu_time=60 -seed=5 -artifact_prefix=work/ -corpus=corpus "),
            "{line}"
        );
        assert!(line.contains("fuzz/seeds/decode"), "{line}");
        assert!(line.contains("psdl-malformed"), "{line}");
    }

    /// The jobs of a night are those of the targets, and a release asks for each of them (FR-NAT-032).
    #[test]
    fn the_workflow_runs_every_target_and_a_release_needs_them() {
        let workflows = tool::native_root().join("../.github/workflows");
        let workflow = source::read(&workflows.join("native.yml")).unwrap();
        let gate = source::read(&workflows.join("_native-gate.yml")).unwrap();
        for target in source::fuzz_targets(&tool::native_root()).unwrap() {
            assert!(
                workflow.contains(&format!("\n          - {target}\n")),
                "{target} is not in native.yml"
            );
            assert!(
                gate.contains(&format!("\n        native.yml fuzz ({target})\n")),
                "{target} is not in _native-gate.yml"
            );
        }
    }
}
