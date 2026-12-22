//! Damaged files (T26.02.06, FR-NAT-063, FR-NAT-241): each gives a defined status and nothing panics. The dev profile of
//! these tests checks for overflow.
#![allow(
    clippy::disallowed_methods,
    clippy::disallowed_types,
    clippy::panic,
    clippy::unwrap_used,
    reason = "a helper of a test reads files and fails the test"
)]

use std::collections::BTreeMap;
use std::fs;
use std::path::Path;
use std::sync::atomic::{AtomicUsize, Ordering};

use ps_dl::{DecodeLimits, DisplayList, Error, ErrorKind, decode};

fn files(folder: &str) -> BTreeMap<String, Vec<u8>> {
    let folder = Path::new(env!("CARGO_MANIFEST_DIR")).join(folder);
    let entries =
        fs::read_dir(&folder).unwrap_or_else(|error| panic!("{}: {error}", folder.display()));
    entries
        .map(|entry| entry.unwrap().path())
        .filter(|path| {
            path.extension()
                .is_some_and(|extension| extension == "psdl")
        })
        .map(|path| {
            let name = path.file_name().unwrap().to_str().unwrap().to_owned();
            (name, fs::read(&path).unwrap())
        })
        .collect()
}

fn golden_files() -> Vec<(String, Vec<u8>)> {
    files("../../../tests/fixtures/psdl").into_iter().collect()
}

fn load(bytes: &[u8]) -> Result<DisplayList, Error> {
    decode(bytes, &DecodeLimits::default())
}

/// The name of the status that `display_list_load` returns for an error class.
fn status(result: &Result<DisplayList, Error>) -> &'static str {
    match result {
        Ok(_) => "PS_OK",
        Err(error) => match error.kind {
            ErrorKind::Decode => "PS_ERR_DECODE",
            ErrorKind::UnsupportedVersion => "PS_ERR_UNSUPPORTED_VERSION",
            ErrorKind::Unsupported => "PS_ERR_UNSUPPORTED",
            ErrorKind::Limit => "PS_ERR_LIMIT",
            ErrorKind::OutOfMemory => "PS_ERR_OUT_OF_MEMORY",
        },
    }
}

/// Runs `check` over the files on the cores of the machine.
fn for_each(files: &[(String, Vec<u8>)], check: impl Fn(&str, &[u8]) + Sync) {
    let next = AtomicUsize::new(0);
    let threads = std::thread::available_parallelism().map_or(1, usize::from);
    std::thread::scope(|scope| {
        for _ in 0..threads {
            scope.spawn(|| {
                while let Some((name, bytes)) = files.get(next.fetch_add(1, Ordering::Relaxed)) {
                    check(name, bytes);
                }
            });
        }
    });
}

#[test]
fn every_malformed_file_has_its_expected_status() {
    let folder = "../../tests/fixtures/psdl-malformed";
    let files = files(folder);
    let path = Path::new(env!("CARGO_MANIFEST_DIR"))
        .join(folder)
        .join("expected.txt");
    let text = fs::read_to_string(path).unwrap();
    let expected: BTreeMap<&str, &str> = text
        .lines()
        .filter(|line| !line.starts_with('#'))
        .map(|line| line.split_once(' ').unwrap())
        .collect();

    assert!(expected.len() >= 40, "{} files", expected.len());
    let actual: BTreeMap<&str, &str> = files
        .iter()
        .map(|(name, bytes)| (name.as_str(), status(&load(bytes))))
        .collect();
    let names: Vec<_> = expected.keys().collect();
    assert_eq!(actual.keys().collect::<Vec<_>>(), names);
    for (name, status) in expected {
        assert_eq!(actual.get(name), Some(&status), "{name}");
    }
}

#[test]
fn every_golden_file_cut_at_any_byte_is_malformed() {
    for_each(&golden_files(), |name, bytes| {
        for length in 0..bytes.len() {
            let result = load(bytes.get(..length).unwrap());
            assert_eq!(
                status(&result),
                "PS_ERR_DECODE",
                "{name} cut to {length} bytes"
            );
        }
    });
}

#[test]
fn every_small_golden_file_with_one_flipped_bit_has_a_defined_status() {
    let mut files = golden_files();
    files.retain(|(_, bytes)| bytes.len() < 4096);
    assert!(files.len() >= 60);

    for_each(&files, |name, bytes| {
        let mut copy = bytes.to_vec();
        for (offset, &original) in bytes.iter().enumerate() {
            for bit in 0..8 {
                *copy.get_mut(offset).unwrap() = original ^ (1 << bit);
                match load(&copy) {
                    // What a list says about its commands holds for the lists that are accepted.
                    Ok(list) => {
                        let commands = list.page_commands().count();
                        assert_eq!(commands, list.page.stream.commands as usize);
                    }
                    Err(error) => {
                        let class = error.kind != ErrorKind::OutOfMemory;
                        assert!(class, "{name} byte {offset} bit {bit}: {error}");
                        assert!(error.offset <= bytes.len() as u64, "{name}: {error}");
                    }
                }
            }
            *copy.get_mut(offset).unwrap() = original;
        }
    });
}
