//! The checks of shared objects against images that are made here (T26.12.02, T26.12.03): what needs a newer glibc, a library besides that of
//! musl, or small pages is refused, and what follows the rules passes.

#![allow(
    clippy::unwrap_used,
    clippy::indexing_slicing,
    reason = "a failure here is a failed test"
)]

#[path = "../src/elf.rs"]
mod elf;

use elf::{Elf, needed_with_musl, read, too_new_for_glibc, too_small_for_android};

/// A shared object with one loaded segment, which begins at address 0x1000 and is the whole file.
struct Image {
    is_64: bool,
    alignment: u64,
    needed: Vec<&'static str>,
    /// The versions that are needed of the last library.
    versions: Vec<&'static str>,
    /// The names of the symbols and whether they are defined here.
    symbols: Vec<(&'static str, bool)>,
    /// `DT_GNU_HASH` instead of `DT_HASH`.
    gnu_hash: bool,
}

const BASE: u64 = 0x1000;

impl Default for Image {
    fn default() -> Self {
        Self {
            is_64: true,
            alignment: 0x4000,
            needed: vec!["libc.so.6"],
            versions: vec!["GLIBC_2.17"],
            symbols: vec![("malloc", false), ("ps_get_api", true)],
            gnu_hash: false,
        }
    }
}

impl Image {
    fn word(&self, bytes: &mut Vec<u8>, value: u64) {
        let width = if self.is_64 { 8 } else { 4 };
        bytes.extend_from_slice(&value.to_le_bytes()[..width]);
    }

    fn build(&self) -> Vec<u8> {
        let mut names = vec![0_u8];
        let mut name = |text: &str| {
            let at = names.len() as u64;
            names.extend_from_slice(text.as_bytes());
            names.push(0);
            at
        };
        let needed: Vec<u64> = self.needed.iter().map(|text| name(text)).collect();
        let versions: Vec<u64> = self.versions.iter().map(|text| name(text)).collect();
        let symbols: Vec<u64> = self.symbols.iter().map(|(text, _)| name(text)).collect();

        let put = |bytes: &mut Vec<u8>, value: u64, width: usize| {
            bytes.extend(
                (0..width).map(|index| value.to_le_bytes().get(index).copied().unwrap_or(0)),
            );
        };
        // The tables, each after the other from this offset, which is behind the header and four entries of the program header.
        let first = 0x200_u64;
        let mut body = Vec::new();
        let place = |body: &mut Vec<u8>, bytes: &[u8]| {
            body.resize(body.len().next_multiple_of(8), 0);
            let at = first + body.len() as u64;
            body.extend_from_slice(bytes);
            at
        };

        let names_at = place(&mut body, &names);

        let mut table = vec![0_u8; if self.is_64 { 24 } else { 16 }];
        for (&name, (_, is_defined)) in symbols.iter().zip(&self.symbols) {
            let (info, section) = (0x12, u64::from(*is_defined));
            put(&mut table, name, 4);
            if self.is_64 {
                put(&mut table, info, 1);
                put(&mut table, 0, 1);
                put(&mut table, section, 2);
                put(&mut table, 0, 16);
            } else {
                put(&mut table, 0, 8);
                put(&mut table, info, 1);
                put(&mut table, 0, 1);
                put(&mut table, section, 2);
            }
        }
        let symbols_at = place(&mut body, &table);

        let count = self.symbols.len() as u64 + 1;
        let mut hash = Vec::new();
        if self.gnu_hash {
            // One bucket, which begins with the first defined symbol, and one word of the filter.
            let defined = 1 + self.symbols.iter().take_while(|(_, own)| !own).count() as u64;
            for value in [1, defined, 1, 0] {
                put(&mut hash, value, 4);
            }
            self.word(&mut hash, 0);
            put(&mut hash, if defined < count { defined } else { 0 }, 4);
            for index in defined..count {
                put(&mut hash, u64::from(index + 1 == count), 4);
            }
        } else {
            put(&mut hash, 1, 4);
            put(&mut hash, count, 4);
        }
        let hash_at = place(&mut body, &hash);

        let mut versions_table = Vec::new();
        for value in [(1, 2), (versions.len() as u64, 2)] {
            put(&mut versions_table, value.0, value.1);
        }
        for value in [needed.last().copied().unwrap_or(0), 16, 0] {
            put(&mut versions_table, value, 4);
        }
        for (index, &version) in versions.iter().enumerate() {
            let next = if index + 1 == versions.len() { 0 } else { 16 };
            for value in [0, 0, version, next] {
                put(&mut versions_table, value, 4);
            }
        }
        let versions_at = place(&mut body, &versions_table);

        let mut dynamic = Vec::new();
        let hash_tag = if self.gnu_hash { 0x6fff_fef5 } else { 4 };
        let entries = needed.iter().map(|&at| (1, at)).chain([
            (5, BASE + names_at),
            (6, BASE + symbols_at),
            (hash_tag, BASE + hash_at),
            (0x6fff_fffe, BASE + versions_at),
            (0x6fff_ffff, u64::from(!versions.is_empty())),
            (0, 0),
        ]);
        for (tag, value) in entries {
            self.word(&mut dynamic, tag);
            self.word(&mut dynamic, value);
        }
        let dynamic_at = place(&mut body, &dynamic);

        // A note of another owner before the build ID.
        let mut notes = Vec::new();
        for (owner, kind, content) in [
            (b"abcde\0\0\0".as_slice(), 1, [9_u8; 4]),
            (b"GNU\0", 3, [0xde, 0xad, 0xbe, 0x0f]),
        ] {
            let length = owner.len() as u64 - if owner.len() == 8 { 2 } else { 0 };
            for value in [length, 4, kind] {
                put(&mut notes, value, 4);
            }
            notes.extend_from_slice(owner);
            notes.extend_from_slice(&content);
        }
        let notes_at = place(&mut body, &notes);

        let mut file = vec![0x7f, b'E', b'L', b'F', if self.is_64 { 2 } else { 1 }, 1, 1];
        file.resize(16, 0);
        put(&mut file, 3, 2);
        put(&mut file, 62, 2);
        put(&mut file, 1, 4);
        let header = if self.is_64 { 64 } else { 52 };
        for value in [0, header, 0] {
            self.word(&mut file, value);
        }
        put(&mut file, 0, 4);
        put(&mut file, header, 2);
        put(&mut file, if self.is_64 { 56 } else { 32 }, 2);
        put(&mut file, 3, 2);
        file.resize(usize::try_from(header).unwrap(), 0);
        let size = first + body.len() as u64;
        for (kind, at, size, alignment) in [
            (1, 0, size, self.alignment),
            (2, dynamic_at, dynamic.len() as u64, 8),
            (4, notes_at, notes.len() as u64, 4),
        ] {
            put(&mut file, kind, 4);
            if self.is_64 {
                put(&mut file, 4, 4);
            }
            for value in [at, BASE + at, 0, size, size] {
                self.word(&mut file, value);
            }
            if !self.is_64 {
                put(&mut file, 4, 4);
            }
            self.word(&mut file, alignment);
        }
        file.resize(usize::try_from(first).unwrap(), 0);
        file.extend_from_slice(&body);
        file
    }

    fn read(&self) -> Elf {
        read(&self.build()).unwrap()
    }
}

#[test]
fn an_image_that_follows_the_rules_is_read_and_passes() {
    for (is_64, gnu_hash) in [(true, true), (true, false), (false, true), (false, false)] {
        let elf = Image {
            is_64,
            gnu_hash,
            needed: vec!["libm.so.6", "libc.so.6"],
            versions: vec!["GLIBC_2.2.5", "GLIBC_2.17", "GCC_3.0"],
            ..Image::default()
        }
        .read();

        assert_eq!(elf.alignments, [0x4000]);
        assert_eq!(elf.needed, ["libm.so.6", "libc.so.6"]);
        assert_eq!(elf.versions.len(), 3);
        assert_eq!(
            elf.versions[1],
            ("libc.so.6".to_owned(), "GLIBC_2.17".to_owned())
        );
        assert_eq!(elf.exports, ["ps_get_api"], "{is_64} {gnu_hash}");
        assert_eq!(elf.build_id.as_deref(), Some("deadbe0f"));
        assert_eq!(too_new_for_glibc(&elf), Vec::<String>::new());
        assert_eq!(too_small_for_android(&elf), Vec::<String>::new());
    }
}

#[test]
fn an_image_that_needs_a_newer_glibc_is_refused() {
    for version in ["GLIBC_2.18", "GLIBC_2.34", "GLIBC_3.0", "GLIBC_ABI_DT_RELR"] {
        let elf = Image {
            versions: vec!["GLIBC_2.17", version],
            ..Image::default()
        }
        .read();

        let problems = too_new_for_glibc(&elf);
        assert_eq!(problems.len(), 1, "{problems:?}");
        assert!(problems[0].contains(version) && problems[0].contains("libc.so.6"));
    }
}

#[test]
fn an_image_for_musl_needs_nothing_but_its_c_library() {
    let image = |needed| {
        Image {
            needed,
            versions: Vec::new(),
            ..Image::default()
        }
        .read()
    };
    for needed in [vec![], vec!["libc.so"], vec!["libc.musl-x86_64.so.1"]] {
        assert_eq!(needed_with_musl(&image(needed)), Vec::<String>::new());
    }
    // The second is the C library of glibc, and the first comes with GCC, which Alpine does not have.
    let problems = needed_with_musl(&image(vec!["libgcc_s.so.1", "libc.so.6", "libc.so"]));
    assert_eq!(problems.len(), 2, "{problems:?}");
    assert!(problems[0].contains("libgcc_s.so.1"));
}

#[test]
fn an_image_for_android_with_small_pages_is_refused() {
    let elf = Image {
        alignment: 0x1000,
        ..Image::default()
    }
    .read();
    let problems = too_small_for_android(&elf);
    assert_eq!(problems.len(), 1);
    assert!(problems[0].contains("0x1000"), "{problems:?}");
}

#[test]
fn a_file_that_ends_early_is_an_error_and_not_a_panic() {
    let image = Image::default().build();
    for length in 0..image.len() {
        let _ = read(&image[..length]);
    }
    assert!(read(&image[..100]).is_err());
    assert!(read(b"MZ").is_err());
    // Big endian.
    let mut other = image;
    other[5] = 2;
    assert!(read(&other).is_err());
}
