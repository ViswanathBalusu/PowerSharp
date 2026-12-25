//! Runs a target on seeds and on inputs that are made from them.
//!
//! ```text
//! <target> [-runs=<n>] [-max_total_time=<seconds>] [-cpu_time=<seconds>] [-seed=<n>] [-max_len=<n>] [-timeout=<seconds>]
//!          [-artifact_prefix=<path>] <folder>...
//! <target> <file>...                          runs these inputs once
//! <target> -minimize=<file> [-runs=<n>]       makes an input that ends the target smaller
//! <target> -merge=<folder> <folder>...        writes the smallest inputs that reach all that the others reach
//! ```
//!
//! The options have the names and the meaning of those of libFuzzer. The files of all folders are the seeds; an input that reaches
//! new code joins them and is written to the first folder that is named with `-corpus=<folder>`. Which code runs is known only in a
//! build with the counters of the compiler (seeds/README.md); without them half of the inputs are random bytes, some of which
//! join the seeds, and the others are made from a seed.
//!
//! `-cpu_time` is no option of libFuzzer: it counts the time that the main thread had a processor, where Linux tells it, and is
//! `-max_total_time` elsewhere. An input that runs longer than `-timeout` ends the process, also when it would never return.
//!
//! One seed and one number of runs always give the same inputs, unless the time ends the run. A finding ends the process: the input
//! is written to `<prefix>crash-<checksum>` first. The slowest input so far is kept as `<prefix>slow-<checksum>` when it took more than
//! two seconds, and the run goes on.

use std::collections::BTreeSet;
use std::path::{Path, PathBuf};
use std::process::{Command, ExitCode, Stdio};
use std::sync::atomic::{AtomicPtr, AtomicU64, AtomicUsize, Ordering};
use std::sync::{Mutex, Once, OnceLock};
use std::time::{Duration, Instant};

/// Longer than this is a hang, unless `-timeout` says another time: with the checks of a sanitizer an input takes ten times as long.
const SLOWEST: Duration = Duration::from_secs(10);

/// An input that takes longer than this is worth a look.
const SLOW: Duration = Duration::from_secs(2);

/// Without counters one input in this many joins the seeds.
const KEPT: u64 = 64;

/// The most seeds without counters.
const MOST_KEPT: usize = 4096;

/// What the finding is written from: the input that runs, and the start of the name of its file.
static CURRENT: Mutex<(Vec<u8>, String)> = Mutex::new((Vec::new(), String::new()));

/// Milliseconds after [`watch`] began at which the input that runs was started, or [`IDLE`].
static STARTED: AtomicU64 = AtomicU64::new(IDLE);

/// No input runs.
const IDLE: u64 = u64::MAX;

static COUNTERS: AtomicPtr<u8> = AtomicPtr::new(core::ptr::null_mut());
static COUNTERS_LENGTH: AtomicUsize = AtomicUsize::new(0);

/// The counters of the blocks of this program, which the compiler adds and announces before `main`.
#[unsafe(no_mangle)]
extern "C" fn __sanitizer_cov_8bit_counters_init(start: *mut u8, stop: *mut u8) {
    COUNTERS.store(start, Ordering::Relaxed);
    COUNTERS_LENGTH.store(stop as usize - start as usize, Ordering::Relaxed);
}

/// Writes the input that runs to a file and tells its name.
pub fn save_finding() {
    // The lock is held only while an input is set, which cannot fail.
    let Ok(current) = CURRENT.try_lock() else {
        return;
    };
    let (input, prefix) = &*current;
    let path = format!("{prefix}crash-{:016x}", checksum(input));
    match std::fs::write(&path, input) {
        Ok(()) => eprintln!("The input of {} bytes is in {path}", input.len()),
        Err(error) => eprintln!("The input {input:02x?} is not in {path}: {error}"),
    }
}

/// FNV-1a.
fn checksum(bytes: &[u8]) -> u64 {
    bytes.iter().fold(0xCBF2_9CE4_8422_2325, |hash, &byte| {
        (hash ^ u64::from(byte)).wrapping_mul(0x0100_0000_01B3)
    })
}

/// What the command line says.
#[derive(Debug)]
struct Options {
    runs: Option<u64>,
    time: Option<Duration>,
    cpu_time: Option<Duration>,
    timeout: Duration,
    seed: u64,
    max_length: usize,
    prefix: String,
    corpus: Option<PathBuf>,
    minimize: Option<PathBuf>,
    merge: Option<PathBuf>,
    paths: Vec<PathBuf>,
}

impl Default for Options {
    fn default() -> Self {
        Self {
            runs: None,
            time: None,
            cpu_time: None,
            timeout: SLOWEST,
            seed: 1,
            max_length: 1 << 16,
            prefix: String::new(),
            corpus: None,
            minimize: None,
            merge: None,
            paths: Vec::new(),
        }
    }
}

fn options() -> Result<Options, String> {
    let mut options = Options::default();
    for argument in std::env::args().skip(1) {
        let Some((name, value)) = argument.strip_prefix('-').and_then(|a| a.split_once('=')) else {
            options.paths.push(argument.into());
            continue;
        };
        let number = || {
            value
                .parse::<u64>()
                .map_err(|_| format!("{argument} is not a number"))
        };
        match name {
            "runs" => options.runs = Some(number()?),
            "max_total_time" => options.time = Some(Duration::from_secs(number()?)),
            "cpu_time" => options.cpu_time = Some(Duration::from_secs(number()?)),
            "timeout" => options.timeout = Duration::from_secs(number()?),
            "seed" => options.seed = number()?.max(1),
            "max_len" => options.max_length = usize::try_from(number()?).unwrap_or(usize::MAX),
            "artifact_prefix" => value.clone_into(&mut options.prefix),
            "corpus" => options.corpus = Some(value.into()),
            "minimize" => options.minimize = Some(value.into()),
            "merge" => options.merge = Some(value.into()),
            _ => return Err(format!("{argument} is not known")),
        }
    }
    Ok(options)
}

/// Runs a target as the command line says.
pub fn run(name: &str, target: fn(&[u8])) -> ExitCode {
    let result = options().and_then(|options| {
        if let Some(path) = &options.minimize {
            return minimize(path, options.runs.unwrap_or(2000), options.timeout);
        }
        watch(options.timeout);
        match &options.merge {
            Some(folder) => merge(folder, target, &options),
            None => fuzz(name, target, &options),
        }
    });
    match result {
        Ok(()) => ExitCode::SUCCESS,
        Err(error) => {
            eprintln!("{error}");
            ExitCode::FAILURE
        }
    }
}

/// Ends the process when an input runs longer than `timeout`: one that never returns cannot be stopped in another way.
fn watch(timeout: Duration) {
    let begin = *BEGIN.get_or_init(Instant::now);
    std::thread::spawn(move || look(begin, timeout, Duration::from_millis(250), u64::MAX));
}

/// Looks `times` times at how long the input runs.
fn look(begin: Instant, timeout: Duration, pause: Duration, times: u64) {
    for _ in 0..times {
        std::thread::sleep(pause);
        let started = STARTED.load(Ordering::Relaxed);
        let now = milliseconds(begin.elapsed());
        if started != IDLE && Duration::from_millis(now.saturating_sub(started)) > timeout {
            eprintln!("The input took more than {timeout:?}.");
            save_finding();
            std::process::abort();
        }
    }
}

/// When [`watch`] began. Tests have no watch: their runs end after an input that took too long.
static BEGIN: OnceLock<Instant> = OnceLock::new();

fn milliseconds(time: Duration) -> u64 {
    u64::try_from(time.as_millis()).unwrap_or(IDLE - 1)
}

/// The time that the main thread had a processor, where the system tells it.
fn cpu_time() -> Option<Duration> {
    let text = std::fs::read_to_string("/proc/self/schedstat").ok()?;
    let nanoseconds = text.split_whitespace().next()?.parse().ok()?;
    Some(Duration::from_nanos(nanoseconds))
}

/// Runs a target on its seeds and on a number of inputs that are always the same, for an ordinary test. The input of a finding is
/// written to a file whose name begins with `prefix`.
///
/// # Errors
///
/// Returns a text when the seeds cannot be read or an input takes too long. Any other finding is a panic of the target.
pub fn repeat(
    name: &str,
    target: fn(&[u8]),
    runs: u64,
    prefix: &str,
    seeds: &Path,
) -> Result<(), String> {
    let options = Options {
        runs: Some(runs),
        prefix: prefix.to_owned(),
        paths: vec![seeds.to_owned()],
        ..Options::default()
    };
    fuzz(name, target, &options)
}

/// Runs an input. What it reaches is in the counters.
fn run_one(target: fn(&[u8]), input: &[u8], timeout: Duration) -> Result<(), String> {
    if let Ok(mut current) = CURRENT.lock() {
        current.0.clear();
        current.0.extend_from_slice(input);
    }
    let start = Instant::now();
    if let Some(begin) = BEGIN.get() {
        STARTED.store(milliseconds(begin.elapsed()), Ordering::Relaxed);
    }
    target(input);
    STARTED.store(IDLE, Ordering::Relaxed);
    let time = start.elapsed();
    if time > timeout {
        save_finding();
        return Err(format!("The input took {time:?}."));
    }
    Ok(())
}

/// Writes the input to a file whose name begins with `prefix` when the target panics.
fn save_panics(prefix: &str) {
    if let Ok(mut current) = CURRENT.lock() {
        current.1.replace_range(.., prefix);
    }
    static HOOK: Once = Once::new();
    HOOK.call_once(|| {
        let hook = std::panic::take_hook();
        std::panic::set_hook(Box::new(move |info| {
            hook(info);
            save_finding();
        }));
    });
}

/// Writes the inputs of the folders that are needed to reach all that they reach, the shortest first, to an empty folder.
fn merge(folder: &Path, target: fn(&[u8]), options: &Options) -> Result<(), String> {
    save_panics(&options.prefix);
    let mut inputs = Vec::new();
    for path in &options.paths {
        read_inputs(path, &mut inputs)?;
    }
    inputs.sort_by(|a, b| (a.len(), a).cmp(&(b.len(), b)));
    inputs.dedup();
    std::fs::create_dir_all(folder).map_err(|error| error.to_string())?;
    let mut coverage = Coverage::beside_watch();
    if coverage.seen.is_empty() {
        return Err("-merge needs a build with the counters of the compiler".into());
    }
    let mut kept = 0;
    for input in &inputs {
        run_one(target, input, options.timeout)?;
        if coverage.add() {
            let path = folder.join(format!("{:016x}", checksum(input)));
            std::fs::write(path, input).map_err(|error| error.to_string())?;
            kept += 1;
        }
    }
    println!(
        "{kept} of {} inputs kept, {} features",
        inputs.len(),
        coverage.features
    );
    Ok(())
}

fn fuzz(name: &str, target: fn(&[u8]), options: &Options) -> Result<(), String> {
    save_panics(&options.prefix);

    let mut seeds = Vec::new();
    for path in &options.paths {
        read_inputs(path, &mut seeds)?;
    }
    let start = Instant::now();
    let mut coverage = Coverage::beside_watch();
    let mut slowest = Duration::ZERO;
    for seed in &seeds {
        let before = Instant::now();
        run_one(target, seed, options.timeout)?;
        slowest = slowest.max(before.elapsed());
        coverage.add();
    }
    let given = seeds.len();
    println!(
        "{name}: {given} inputs, {} features, {:?}",
        coverage.features,
        start.elapsed()
    );
    let only_files = !options.paths.is_empty() && options.paths.iter().all(|path| path.is_file());
    let has_end = options.runs.is_some() || options.time.is_some() || options.cpu_time.is_some();
    if only_files || !has_end {
        return Ok(());
    }
    if seeds.is_empty() {
        seeds.push(Vec::new());
    }
    if let Some(folder) = &options.corpus {
        std::fs::create_dir_all(folder).map_err(|error| error.to_string())?;
    }

    let mut random = Random(options.seed);
    let most = options.runs.unwrap_or(u64::MAX);
    let mut runs = 0;
    let mut shown = Instant::now();
    while runs < most && options.time.is_none_or(|time| start.elapsed() < time) {
        // The time of the processor is in a file, which is not read for each input.
        if runs % 64 == 0
            && options
                .cpu_time
                .is_some_and(|time| cpu_time().unwrap_or_else(|| start.elapsed()) >= time)
        {
            break;
        }
        // Nothing tells which inputs are worth a change then, and the changes of a short seed alone would never be a long input.
        let mut input = if coverage.seen.is_empty() && random.below(2) == 0 {
            random.bytes()
        } else {
            mutate(&seeds, &mut random)
        };
        input.truncate(options.max_length);
        let before = Instant::now();
        run_one(target, &input, options.timeout)?;
        let time = before.elapsed();
        if time > slowest.max(SLOW) {
            let path = format!("{}slow-{:016x}", options.prefix, checksum(&input));
            std::fs::write(&path, &input).map_err(|error| error.to_string())?;
            println!("{time:?} for the input in {path}");
        }
        slowest = slowest.max(time);
        runs += 1;
        if coverage.add() {
            if let Some(folder) = &options.corpus {
                let path = folder.join(format!("{:016x}", checksum(&input)));
                std::fs::write(path, &input).map_err(|error| error.to_string())?;
            }
            seeds.push(input);
        } else if coverage.seen.is_empty() && runs % KEPT == 0 && seeds.len() < MOST_KEPT {
            seeds.push(input);
        }
        if shown.elapsed() > Duration::from_secs(30) {
            shown = Instant::now();
            println!(
                "{runs} runs, {} features, {} inputs",
                coverage.features,
                seeds.len()
            );
        }
    }
    println!(
        "{name}: {runs} runs in {:.0} s without a finding, seed {}, {} features, {} new inputs, slowest {slowest:?}",
        cpu_time()
            .filter(|_| options.cpu_time.is_some())
            .unwrap_or_else(|| start.elapsed())
            .as_secs_f64(),
        options.seed,
        coverage.features,
        seeds.len() - given.max(1)
    );
    Ok(())
}

/// Reads a file, or the files of a folder in the order of their names.
fn read_inputs(path: &Path, inputs: &mut Vec<Vec<u8>>) -> Result<(), String> {
    let explain = |error: std::io::Error| format!("{}: {error}", path.display());
    if path.is_file() {
        inputs.push(std::fs::read(path).map_err(explain)?);
        return Ok(());
    }
    let mut paths = Vec::new();
    for entry in std::fs::read_dir(path).map_err(explain)? {
        let path = entry.map_err(explain)?.path();
        // The notes beside the seeds and hidden files are no seeds.
        let is_note = path
            .extension()
            .is_none_or(|end| end == "md" || end == "txt")
            && path
                .file_name()
                .is_some_and(|name| name.to_string_lossy().contains('.'));
        if path.is_file() && !is_note {
            paths.push(path);
        }
    }
    paths.sort();
    for path in paths {
        inputs.push(std::fs::read(&path).map_err(|error| format!("{}: {error}", path.display()))?);
    }
    Ok(())
}

/// The blocks that were reached, each with the magnitude of how often.
struct Coverage {
    seen: Vec<u8>,
    features: usize,
}

impl Coverage {
    fn new() -> Self {
        Self {
            seen: vec![0; COUNTERS_LENGTH.load(Ordering::Relaxed)],
            features: 0,
        }
    }

    /// Those of an ordinary run, which know what [`look`] reaches: its thread runs beside the inputs, and one of them would seem to
    /// reach something new at another place in every run.
    fn beside_watch() -> Self {
        let mut coverage = Self::new();
        let begin = Instant::now();
        for started in [IDLE, milliseconds(begin.elapsed())] {
            for times in [1, 2, 3, 4, 8, 16, 32, 128] {
                coverage.add();
                STARTED.store(started, Ordering::Relaxed);
                look(begin, SLOWEST, Duration::ZERO, times);
                STARTED.store(IDLE, Ordering::Relaxed);
                coverage.add();
            }
        }
        coverage.features = 0;
        coverage
    }

    /// Adds what the last input reached and clears the counters; whether there was something new.
    fn add(&mut self) -> bool {
        let before = self.features;
        let counters = COUNTERS.load(Ordering::Relaxed);
        for (index, seen) in self.seen.iter_mut().enumerate() {
            // SAFETY: the index is within the counters, which live as long as the program. The target is not running, and what a
            // thread that is ending still counts at worst goes to the next input: every access is of one byte.
            let count = unsafe {
                let counter = counters.add(index);
                let count = counter.read_volatile();
                counter.write_volatile(0);
                count
            };
            // One bit each for 1, 2, 3, 4 to 7, 8 to 15, 16 to 31, 32 to 127 and more.
            let bit = match count {
                0 => continue,
                1..=3 => count - 1,
                4..=7 => 3,
                8..=15 => 4,
                16..=31 => 5,
                32..=127 => 6,
                _ => 7,
            };
            if *seen & (1 << bit) == 0 {
                *seen |= 1 << bit;
                self.features += 1;
            }
        }
        self.features != before
    }
}

/// `xorshift64*`.
struct Random(u64);

impl Random {
    fn next(&mut self) -> u64 {
        self.0 ^= self.0 >> 12;
        self.0 ^= self.0 << 25;
        self.0 ^= self.0 >> 27;
        self.0.wrapping_mul(0x2545_F491_4F6C_DD1D)
    }

    fn below(&mut self, limit: usize) -> usize {
        ((self.next() >> 32) as usize) % limit.max(1)
    }

    /// Up to eight kilobytes, mostly less.
    fn bytes(&mut self) -> Vec<u8> {
        let most = 64 << self.below(8);
        (0..self.below(most))
            .map(|_| (self.next() >> 56) as u8)
            .collect()
    }
}

/// Numbers at the ends of ranges, and the bits of numbers that are not finite.
const NUMBERS: [u32; 16] = [
    0,
    1,
    2,
    7,
    0x40,
    0x7F,
    0x80,
    0xFF,
    0x100,
    0xFFFF,
    0x10000,
    0x7FFF_FFFF,
    0x8000_0000,
    0xFFFF_FFFF,
    0x7F80_0000,
    0x7FC0_0000,
];

/// An input that was changed in one to eight places. The latest inputs are taken more often than the others.
fn mutate(seeds: &[Vec<u8>], random: &mut Random) -> Vec<u8> {
    let first = if random.below(2) == 0 {
        seeds.len() - seeds.len().div_ceil(8)
    } else {
        0
    };
    let mut input = seeds[first + random.below(seeds.len() - first)].clone();
    for _ in 0..1 << random.below(4) {
        let length = input.len();
        let at = random.below(length + 1);
        let most = 1 << random.below(8);
        let count = (1 + random.below(most)).min(length - at);
        let word = at & !3;
        match random.below(10) {
            0 | 1 if at < length => input[at] ^= 1 << random.below(8),
            2 if at < length => input[at] = random.next() as u8,
            3 | 4 if word + 4 <= length => {
                let number = NUMBERS[random.below(NUMBERS.len())];
                input[word..word + 4].copy_from_slice(&number.to_le_bytes());
            }
            5 if word + 4 <= length => {
                let value =
                    u32::from_le_bytes(input[word..word + 4].try_into().unwrap_or_default());
                let step = 1 + random.below(35) as u32;
                let value = if random.below(2) == 0 {
                    value.wrapping_add(step)
                } else {
                    value.wrapping_sub(step)
                };
                input[word..word + 4].copy_from_slice(&value.to_le_bytes());
            }
            6 => drop(input.drain(at..at + count)),
            7 => {
                // A part of the input again.
                let part = input[at..at + count].to_vec();
                let to = random.below(length + 1);
                input.splice(to..to, part);
            }
            8 => {
                let other = &seeds[random.below(seeds.len())];
                let from = random.below(other.len() + 1);
                let part = &other[from..(from + 1 + random.below(64)).min(other.len())];
                let end = (at + if random.below(2) == 0 { part.len() } else { 0 }).min(length);
                input.splice(at..end, part.iter().copied());
            }
            _ => {
                let part: Vec<u8> = (0..1 + random.below(16))
                    .map(|_| random.next() as u8)
                    .collect();
                input.splice(at..at, part);
            }
        }
    }
    input
}

/// Removes parts of an input and then sets its bytes to zero, as long as the target still ends early, in a process of its own.
fn minimize(path: &Path, runs: u64, timeout: Duration) -> Result<(), String> {
    let explain = |error: std::io::Error| error.to_string();
    let program = std::env::current_exe().map_err(explain)?;
    let trial = path.with_extension("trial");
    let mut left = runs;
    let mut ends_early = |input: &[u8]| -> Result<bool, String> {
        if left == 0 {
            return Ok(false);
        }
        left -= 1;
        std::fs::write(&trial, input).map_err(explain)?;
        let mut command = Command::new(&program);
        command
            .arg("-artifact_prefix=/dev/null/")
            .arg(format!("-timeout={}", timeout.as_secs()))
            .arg(&trial);
        let status = command.stdout(Stdio::null()).stderr(Stdio::null()).status();
        Ok(!status.map_err(explain)?.success())
    };
    let mut input = std::fs::read(path).map_err(explain)?;
    if !ends_early(&input)? {
        return Err(format!("{} is no finding", path.display()));
    }
    let mut size = input.len().div_ceil(2);
    while size > 0 {
        let mut at = 0;
        while at < input.len() {
            let mut shorter = input.clone();
            shorter.drain(at..(at + size).min(input.len()));
            if ends_early(&shorter)? {
                input = shorter;
            } else {
                at += size;
            }
        }
        size /= 2;
    }
    let places: BTreeSet<usize> = (0..input.len()).filter(|&at| input[at] != 0).collect();
    for at in places {
        let mut simpler = input.clone();
        simpler[at] = 0;
        if ends_early(&simpler)? {
            input = simpler;
        }
    }
    std::fs::remove_file(&trial).map_err(explain)?;
    let result = path.with_extension("min");
    std::fs::write(&result, &input).map_err(explain)?;
    println!(
        "{} bytes are in {}: {input:02x?}",
        input.len(),
        result.display()
    );
    Ok(())
}
