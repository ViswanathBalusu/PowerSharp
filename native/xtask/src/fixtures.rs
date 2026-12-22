//! The malformed display lists in `native/tests/fixtures/psdl-malformed` (T26.02.06).
//!
//! `cargo xtask test --bless` derives them from the golden files of the managed encoder (`tests/fixtures/psdl`), one edit
//! list per file, and writes `expected.txt` with the status that each must give. The statuses are stated here by hand from
//! docs/formats/psdl.md (section 9.2 and the rules the cases name); no decoder takes part in producing them.

use std::path::{Path, PathBuf};

use crate::tool::{self, Failure, Outcome};

const DECODE: &str = "PS_ERR_DECODE";
const VERSION: &str = "PS_ERR_UNSUPPORTED_VERSION";
const UNSUPPORTED: &str = "PS_ERR_UNSUPPORTED";
const LIMIT: &str = "PS_ERR_LIMIT";

const PAGE: u32 = 1;
const COMMANDS: u32 = 2;
const STRING_INDEX: u32 = 4;
const STRING_BYTES: u32 = 5;
const PATHS: u32 = 6;
const PATH_VERBS: u32 = 7;
const PATH_POINTS: u32 = 8;
const STROKES: u32 = 9;
const DASHES: u32 = 10;
const PAINTS: u32 = 11;
const GRADIENT_STOPS: u32 = 12;
const IMAGES: u32 = 13;
const GLYPH_RUNS: u32 = 16;
const GLYPHS: u32 = 17;
const LAYERS: u32 = 18;
const EFFECTS: u32 = 19;
const BOUNDS: u32 = 24;

/// The section kinds of format version 1 in order from kind 1: name and stride (section 4 of the format).
const SECTIONS: [(&str, u32); 29] = [
    ("page", 56),
    ("commands", 1),
    ("sublists", 12),
    ("string-index", 8),
    ("string-bytes", 1),
    ("paths", 16),
    ("path-verbs", 1),
    ("path-points", 8),
    ("strokes", 24),
    ("dashes", 4),
    ("paints", 80),
    ("gradient-stops", 20),
    ("images", 128),
    ("image-effects", 48),
    ("glyph-outlines", 24),
    ("glyph-runs", 24),
    ("glyphs", 32),
    ("layers", 40),
    ("effects", 56),
    ("masks", 288),
    ("links", 16),
    ("tags", 48),
    ("elements", 4),
    ("bounds", 16),
    ("run-info", 72),
    ("glyph-info", 24),
    ("run-text", 2),
    ("associated-content", 16),
    ("content-bytes", 1),
];

/// Kinds up to this one are required.
const LAST_REQUIRED: u32 = 23;

const NAN: &[u8] = &[0, 0, 0xc0, 0x7f];
const INFINITY: &[u8] = &[0, 0, 0x80, 0x7f];
const NEGATIVE_INFINITY: &[u8] = &[0, 0, 0x80, 0xff];
/// An index that no table of a golden file reaches.
const FAR: &[u8] = &[0xfe, 0xff, 0, 0];

/// The matrix of a `PushTransform` that is the identity.
const PUSH_TRANSFORM: &[u8] = &[
    1, 0, 0, 0x80, 0x3f, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x80, 0x3f, 0, 0, 0, 0, 0, 0, 0, 0,
];

/// One change of a golden file.
enum Edit {
    /// Overwrites bytes of the file.
    File(usize, &'static [u8]),
    /// Overwrites bytes of the section table entry of a kind: flags at 4, offset at 8, length at 16.
    Entry(u32, usize, &'static [u8]),
    /// Overwrites bytes of the array header of a section: count at 0, stride at 4.
    Array(u32, usize, &'static [u8]),
    /// Overwrites bytes of the records of a section.
    Record(u32, usize, &'static [u8]),
    /// Sets the first padding byte after a section.
    Padding(u32),
    /// Replaces the page stream with these commands and drops the bounds, which are one per command.
    Page(u32, &'static [&'static [u8]]),
    /// Adds a section with its flags and body.
    Add(u32, u32, &'static [u8]),
    /// Cuts the file.
    Truncate(usize),
    /// Appends bytes to the file.
    Append(&'static [u8]),
}

use Edit::{Add, Append, Array, Entry, File, Padding, Page, Record, Truncate};

/// Name, golden file, status, edits.
type Case = (&'static str, &'static str, &'static str, &'static [Edit]);

const STAR: &str = "fill-star-evenodd";

const CASES: &[Case] = &[
    // The header (section 2.1) and what a wrong value of each field means.
    ("header-empty", STAR, DECODE, &[Truncate(0)]),
    ("header-cut", STAR, DECODE, &[Truncate(15)]),
    ("header-magic", STAR, DECODE, &[File(3, b"X")]),
    ("header-major-0", STAR, VERSION, &[File(4, &[0, 0])]),
    ("header-major-2", STAR, VERSION, &[File(4, &[2, 0])]),
    ("header-flags", STAR, DECODE, &[File(8, &[1])]),
    (
        "header-flags-newer-minor",
        STAR,
        UNSUPPORTED,
        &[File(6, &[0xff, 0xff]), File(8, &[1])],
    ),
    ("header-section-count-0", STAR, DECODE, &[File(12, &[0])]),
    ("header-section-count-low", STAR, DECODE, &[File(12, &[8])]),
    (
        "header-section-count-max",
        STAR,
        DECODE,
        &[File(12, &[0xff; 4])],
    ),
    // The section table (sections 2.2 and 2.3).
    ("table-cut", STAR, DECODE, &[Truncate(100)]),
    ("table-required-bit", STAR, DECODE, &[Entry(PATHS, 4, &[0])]),
    (
        "table-reserved-flag",
        STAR,
        DECODE,
        &[Entry(PATHS, 4, &[3])],
    ),
    ("table-kind-repeats", STAR, DECODE, &[Entry(PATHS, 0, &[5])]),
    (
        "table-offset",
        STAR,
        DECODE,
        &[Entry(PATHS, 8, &[0xff, 0xff])],
    ),
    (
        "table-offset-max",
        STAR,
        DECODE,
        &[Entry(PATHS, 8, &[0xff; 8])],
    ),
    (
        "table-length",
        STAR,
        DECODE,
        &[Entry(PATHS, 16, &[0xff, 0xff])],
    ),
    (
        "table-length-max",
        STAR,
        DECODE,
        &[Entry(PATHS, 16, &[0xff; 8])],
    ),
    ("table-padding", STAR, DECODE, &[Padding(PATH_VERBS)]),
    ("table-trailing-bytes", STAR, DECODE, &[Append(&[0; 8])]),
    (
        "section-unknown-required",
        STAR,
        UNSUPPORTED,
        &[Add(200, 1, &[0; 8])],
    ),
    (
        "section-stride-fixed",
        STAR,
        DECODE,
        &[Array(PATH_POINTS, 4, &[16])],
    ),
    ("section-stride-0", STAR, DECODE, &[Array(PATHS, 4, &[0])]),
    // Dangling references (section 7).
    ("reference-path", STAR, DECODE, &[Record(COMMANDS, 1, FAR)]),
    ("reference-paint", STAR, DECODE, &[Record(COMMANDS, 5, FAR)]),
    (
        "reference-stroke",
        STAR,
        DECODE,
        &[Page(1, &[&[9, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]])],
    ),
    (
        "reference-glyph-run",
        STAR,
        DECODE,
        &[Page(
            1,
            &[&[
                11, 0, 0, 0, 0, 0, 0, 0, 0, 255, 255, 255, 255, 255, 255, 255, 255,
            ]],
        )],
    ),
    (
        "reference-clip-glyphs",
        STAR,
        DECODE,
        &[Page(2, &[&[4, 0, 0, 0, 0], &[5]])],
    ),
    (
        "reference-layer",
        STAR,
        DECODE,
        &[Page(2, &[&[6, 0, 0, 0, 0], &[7]])],
    ),
    (
        "reference-tag",
        STAR,
        DECODE,
        &[Page(2, &[&[13, 0, 0, 0, 0], &[14]])],
    ),
    (
        "reference-link",
        STAR,
        DECODE,
        &[Page(1, &[&[17, 0, 0, 0, 0, 0, 0, 0, 0]])],
    ),
    (
        "reference-element",
        STAR,
        DECODE,
        &[Page(2, &[&[18, 0, 0, 0, 0], &[19]])],
    ),
    // A `DrawImage` whose matrix, source and opacity are all 0.
    (
        "reference-image",
        STAR,
        DECODE,
        &[Page(1, &[&[10], &[0; 49]])],
    ),
    (
        "reference-layer-clip",
        "composite-soft-mask-alpha",
        DECODE,
        &[Record(LAYERS, 8, FAR)],
    ),
    (
        "reference-layer-mask",
        "composite-soft-mask-alpha",
        DECODE,
        &[Record(LAYERS, 12, FAR)],
    ),
    (
        "reference-overlay-paint",
        "effects-fill-overlay",
        DECODE,
        &[Record(EFFECTS, 4, FAR)],
    ),
    (
        "reference-outline",
        "glyph-stroked",
        DECODE,
        &[Record(GLYPHS, 0, FAR)],
    ),
    (
        "reference-page-label",
        STAR,
        DECODE,
        &[Record(PAGE, 32, FAR)],
    ),
    (
        "reference-string-range",
        STAR,
        DECODE,
        &[Record(STRING_INDEX, 4, FAR)],
    ),
    (
        "reference-path-range",
        STAR,
        DECODE,
        &[Record(PATHS, 0, &[1])],
    ),
    (
        "reference-run-range",
        "glyph-stroked",
        DECODE,
        &[Record(GLYPH_RUNS, 4, FAR)],
    ),
    // Command streams (section 6).
    (
        "scope-not-closed",
        STAR,
        DECODE,
        &[Page(1, &[PUSH_TRANSFORM])],
    ),
    ("scope-not-opened", STAR, DECODE, &[Page(1, &[&[2]])]),
    (
        "scope-crossed",
        STAR,
        DECODE,
        &[Page(2, &[PUSH_TRANSFORM, &[5]])],
    ),
    (
        "scope-artifact-not-closed",
        STAR,
        DECODE,
        &[Page(1, &[&[15, 0]])],
    ),
    ("command-unknown-opcode", STAR, DECODE, &[Page(1, &[&[20]])]),
    (
        "command-unknown-opcode-newer-minor",
        STAR,
        UNSUPPORTED,
        &[File(6, &[0xff, 0xff]), Page(1, &[&[20]])],
    ),
    ("command-opcode-0", STAR, DECODE, &[Page(1, &[&[0]])]),
    ("command-cut", STAR, DECODE, &[Page(1, &[&[8, 0, 0]])]),
    (
        "command-fill-rule",
        STAR,
        DECODE,
        &[Record(COMMANDS, 9, &[2])],
    ),
    ("command-count", STAR, DECODE, &[Record(PAGE, 44, &[2])]),
    // 1,000,001 commands.
    (
        "command-count-limit",
        STAR,
        LIMIT,
        &[Record(PAGE, 44, &[0x41, 0x42, 0x0f, 0])],
    ),
    // Text (section 3.4): a byte that never occurs, an overlong NUL and a surrogate.
    (
        "string-invalid-byte",
        STAR,
        DECODE,
        &[Record(STRING_BYTES, 0, &[0xff])],
    ),
    (
        "string-overlong",
        STAR,
        DECODE,
        &[Record(STRING_BYTES, 0, &[0xc0, 0x80])],
    ),
    (
        "string-surrogate",
        STAR,
        DECODE,
        &[Record(STRING_BYTES, 0, &[0xed, 0xa0, 0x80])],
    ),
    // Numbers that are not finite (section 3.1).
    (
        "float-page-width",
        STAR,
        DECODE,
        &[Record(PAGE, 0, INFINITY)],
    ),
    ("float-point", STAR, DECODE, &[Record(PATH_POINTS, 4, NAN)]),
    ("float-color", STAR, DECODE, &[Record(PAINTS, 48, NAN)]),
    (
        "float-stroke-width",
        "stroke-dash-caps",
        DECODE,
        &[Record(STROKES, 0, NAN)],
    ),
    (
        "float-dash",
        "stroke-dash-caps",
        DECODE,
        &[Record(DASHES, 0, INFINITY)],
    ),
    (
        "float-stop-offset",
        "paint-linear-extend-modes",
        DECODE,
        &[Record(GRADIENT_STOPS, 0, NEGATIVE_INFINITY)],
    ),
    (
        "float-paint-transform",
        "paint-linear-extend-modes",
        DECODE,
        &[Record(PAINTS, 24, NAN)],
    ),
    (
        "float-image-dpi",
        "image-opacity",
        DECODE,
        &[Record(IMAGES, 16, NAN)],
    ),
    (
        "float-glyph-transform",
        "glyph-stroked",
        DECODE,
        &[Record(GLYPHS, 4, NAN)],
    ),
    (
        "float-layer-opacity",
        "effects-stack",
        DECODE,
        &[Record(LAYERS, 0, NAN)],
    ),
    (
        "float-effect",
        "effects-stack",
        DECODE,
        &[Record(EFFECTS, 8, NAN)],
    ),
    (
        "float-command-matrix",
        STAR,
        DECODE,
        &[Page(
            2,
            &[
                &[
                    1, 0, 0, 0xc0, 0x7f, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x80, 0x3f, 0, 0, 0, 0, 0,
                    0, 0, 0,
                ],
                &[2],
            ],
        )],
    ),
];

/// One file of the folder.
pub struct Fixture {
    /// The file name without its extension.
    pub name: String,
    /// The status that loading it gives.
    pub status: &'static str,
    /// The content.
    pub bytes: Vec<u8>,
}

struct Section {
    kind: u32,
    flags: u32,
    body: Vec<u8>,
}

fn u32_at(bytes: &[u8], offset: usize) -> Option<u32> {
    let field = bytes.get(offset..)?.first_chunk::<4>()?;
    Some(u32::from_le_bytes(*field))
}

/// The offsets are below 4 GiB in the golden files, so the low halves of the 64-bit fields are the fields.
fn usize_at(bytes: &[u8], offset: usize) -> Option<usize> {
    usize::try_from(u32_at(bytes, offset)?).ok()
}

fn overwrite(bytes: &mut [u8], offset: usize, value: &[u8]) -> Option<()> {
    let end = offset.checked_add(value.len())?;
    bytes.get_mut(offset..end)?.copy_from_slice(value);
    Some(())
}

/// The offset of the table entry of `kind`.
fn entry_of(file: &[u8], kind: u32) -> Option<usize> {
    let count = usize_at(file, 12)?;
    (0..count)
        .map(|index| 16 + 24 * index)
        .find(|&entry| u32_at(file, entry) == Some(kind))
}

fn sections_of(file: &[u8]) -> Option<Vec<Section>> {
    (0..usize_at(file, 12)?)
        .map(|index| {
            let entry = 16 + 24 * index;
            let start = usize_at(file, entry + 8)?;
            let end = start.checked_add(usize_at(file, entry + 16)?)?;
            Some(Section {
                kind: u32_at(file, entry)?,
                flags: u32_at(file, entry + 4)?,
                body: file.get(start..end)?.to_vec(),
            })
        })
        .collect()
}

/// Writes the sections after the magic, version and flags of `file`, laid out by section 2.3 of the format.
fn assemble(file: &[u8], sections: &[Section]) -> Option<Vec<u8>> {
    let mut output = file.get(..12)?.to_vec();
    output.extend(u32::try_from(sections.len()).ok()?.to_le_bytes());
    let mut offset = 16 + 24 * sections.len();
    for section in sections {
        output.extend(section.kind.to_le_bytes());
        output.extend(section.flags.to_le_bytes());
        output.extend(u64::try_from(offset).ok()?.to_le_bytes());
        output.extend(u64::try_from(section.body.len()).ok()?.to_le_bytes());
        offset += section.body.len().next_multiple_of(8);
    }
    for section in sections {
        output.extend(&section.body);
        output.resize(output.len().next_multiple_of(8), 0);
    }
    Some(output)
}

/// Adds a section, or replaces the one of its kind.
fn put(file: &[u8], section: Section) -> Option<Vec<u8>> {
    let mut sections = sections_of(file)?;
    sections.retain(|other| other.kind != section.kind);
    sections.push(section);
    sections.sort_by_key(|section| section.kind);
    assemble(file, &sections)
}

fn array(count: u32, stride: u32) -> Vec<u8> {
    [count.to_le_bytes(), stride.to_le_bytes()].concat()
}

/// Applies one edit. `None` when the golden file does not have what the edit changes.
fn apply(mut file: Vec<u8>, edit: &Edit) -> Option<Vec<u8>> {
    match *edit {
        File(offset, value) => overwrite(&mut file, offset, value)?,
        Entry(kind, field, value) => {
            let entry = entry_of(&file, kind)?;
            overwrite(&mut file, entry + field, value)?;
        }
        Array(kind, field, value) => {
            let start = usize_at(&file, entry_of(&file, kind)? + 8)?;
            overwrite(&mut file, start + field, value)?;
        }
        Record(kind, offset, value) => {
            let entry = entry_of(&file, kind)?;
            // The array header is 8 bytes; the edit must stay inside the section.
            if 8 + offset + value.len() > usize_at(&file, entry + 16)? {
                return None;
            }
            let start = usize_at(&file, entry + 8)?;
            overwrite(&mut file, start + 8 + offset, value)?;
        }
        Padding(kind) => {
            let entry = entry_of(&file, kind)?;
            let end = usize_at(&file, entry + 8)? + usize_at(&file, entry + 16)?;
            if end.is_multiple_of(8) {
                return None;
            }
            overwrite(&mut file, end, &[1])?;
        }
        Page(count, commands) => {
            let stream = commands.concat();
            let length = u32::try_from(stream.len()).ok()?;
            let mut sections = sections_of(&file)?;
            // A sub-list would start where the page stream ends.
            if sections.iter().any(|section| section.kind == 3) {
                return None;
            }
            sections.retain(|section| section.kind != BOUNDS);
            for section in &mut sections {
                if section.kind == PAGE {
                    overwrite(&mut section.body, 8 + 44, &array(count, length))?;
                } else if section.kind == COMMANDS {
                    section.body = array(length, 1);
                    section.body.extend(&stream);
                }
            }
            file = assemble(&file, &sections)?;
        }
        Add(kind, flags, body) => {
            let body = body.to_vec();
            file = put(&file, Section { kind, flags, body })?;
        }
        Truncate(length) => {
            file.get(..length)?;
            file.truncate(length);
        }
        Append(value) => file.extend(value),
    }
    Some(file)
}

fn golden_folder() -> PathBuf {
    tool::native_root().join("../tests/fixtures/psdl")
}

fn folder() -> PathBuf {
    tool::native_root().join("tests/fixtures/psdl-malformed")
}

fn read_golden(name: &str) -> Result<Vec<u8>, Failure> {
    let path = golden_folder().join(format!("{name}.psdl"));
    std::fs::read(&path)
        .map_err(|error| Failure::new(format!("cannot read {}: {error}", path.display())))
}

/// Derives every malformed file from the golden files, ordered by name.
///
/// # Errors
///
/// Returns a [`Failure`] when a golden file cannot be read or no longer has what a case changes.
pub fn derive() -> Result<Vec<Fixture>, Failure> {
    let mut fixtures = Vec::new();
    for &(name, golden, status, edits) in CASES {
        let source = read_golden(golden)?;
        let bytes = edits
            .iter()
            .try_fold(source.clone(), apply)
            .filter(|bytes| *bytes != source)
            .ok_or_else(|| Failure::new(format!("{golden}.psdl has nothing to edit for {name}")))?;
        fixtures.push(Fixture {
            name: name.to_owned(),
            status,
            bytes,
        });
    }
    // An array that states the largest count over no records, for each section kind.
    let star = read_golden(STAR)?;
    for ((name, stride), kind) in SECTIONS.into_iter().zip(1_u32..) {
        let section = Section {
            kind,
            flags: u32::from(kind <= LAST_REQUIRED),
            body: array(u32::MAX, stride),
        };
        let bytes = put(&star, section)
            .ok_or_else(|| Failure::new(format!("{STAR}.psdl has a layout that is not 1.0")))?;
        fixtures.push(Fixture {
            name: format!("count-overflow-{name}"),
            status: DECODE,
            bytes,
        });
    }
    fixtures.sort_by(|left, right| left.name.cmp(&right.name));
    Ok(fixtures)
}

/// The text of `expected.txt`: a file name and its status per line.
#[must_use]
pub fn expected(fixtures: &[Fixture]) -> String {
    let mut text =
        String::from("# Written by `cargo xtask test --bless` (xtask/src/fixtures.rs).\n");
    for fixture in fixtures {
        text.push_str(&format!("{}.psdl {}\n", fixture.name, fixture.status));
    }
    text
}

/// Rewrites the folder, and removes the malformed files that no case makes any more.
///
/// # Errors
///
/// Returns a [`Failure`] when [`derive`] fails or a file cannot be written.
pub fn bless() -> Outcome {
    let fixtures = derive()?;
    let folder = folder();
    write(&folder, &fixtures)
        .map_err(|error| Failure::new(format!("cannot write {}: {error}", folder.display())))?;
    println!("xtask: wrote {} malformed display lists", fixtures.len());
    Ok(())
}

fn write(folder: &Path, fixtures: &[Fixture]) -> std::io::Result<()> {
    std::fs::create_dir_all(folder)?;
    for entry in std::fs::read_dir(folder)? {
        let path = entry?.path();
        if path
            .extension()
            .is_some_and(|extension| extension == "psdl")
        {
            std::fs::remove_file(path)?;
        }
    }
    for fixture in fixtures {
        std::fs::write(
            folder.join(format!("{}.psdl", fixture.name)),
            &fixture.bytes,
        )?;
    }
    std::fs::write(folder.join("expected.txt"), expected(fixtures))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_golden_file_survives_a_rebuild() {
        let golden = read_golden("glyph-stroked").unwrap();

        let sections = sections_of(&golden).unwrap();

        assert_eq!(assemble(&golden, &sections).unwrap(), golden);
    }

    #[test]
    fn the_committed_files_are_those_of_the_golden_files() {
        let fixtures = derive().unwrap();

        let text = std::fs::read_to_string(folder().join("expected.txt")).unwrap();
        assert_eq!(text.replace("\r\n", "\n"), expected(&fixtures));
        for fixture in &fixtures {
            let path = folder().join(format!("{}.psdl", fixture.name));
            assert!(
                std::fs::read(path).unwrap() == fixture.bytes,
                "{}.psdl is out of date; run `cargo xtask test --bless`",
                fixture.name
            );
        }
    }
}
