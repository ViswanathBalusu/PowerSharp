//! The golden files of the managed encoder (T26.02.05, TR-DLS-001).
//!
//! `cargo xtask test --bless` rewrites the dumps in `tests/golden`; nothing else does.
#![allow(
    clippy::disallowed_methods,
    clippy::disallowed_types,
    clippy::indexing_slicing,
    clippy::panic,
    clippy::unwrap_used,
    reason = "a helper of a test reads files and fails the test"
)]

use std::collections::BTreeMap;
use std::fs;
use std::path::{Path, PathBuf};

use ps_dl::{
    Command, DecodeLimits, DisplayList, Dump, ErrorKind, ExtendMode, FillRule, GlyphOutline,
    KNOWN_MINOR, PaintSource, Range, Verb, decode,
};

fn golden_files() -> BTreeMap<String, Vec<u8>> {
    let folder = Path::new(env!("CARGO_MANIFEST_DIR")).join("../../../tests/fixtures/psdl");
    files(&folder, ".psdl")
}

fn files(folder: &Path, suffix: &str) -> BTreeMap<String, Vec<u8>> {
    let entries =
        fs::read_dir(folder).unwrap_or_else(|error| panic!("{}: {error}", folder.display()));
    entries
        .map(|entry| entry.unwrap().path())
        .filter_map(|path| {
            let name = path.file_name()?.to_str()?.strip_suffix(suffix)?.to_owned();
            Some((name, fs::read(&path).unwrap()))
        })
        .collect()
}

fn dump_folder() -> PathBuf {
    Path::new(env!("CARGO_MANIFEST_DIR")).join("tests/golden")
}

fn load(name: &str) -> DisplayList {
    let files = golden_files();
    decode(&files[name], &DecodeLimits::default()).unwrap()
}

fn minor(bytes: &[u8]) -> u16 {
    u16::from_le_bytes([bytes[6], bytes[7]])
}

#[test]
fn every_golden_file_matches_its_dump() {
    let mut dumps = BTreeMap::new();
    for (name, bytes) in golden_files() {
        let result = decode(&bytes, &DecodeLimits::default());
        if minor(&bytes) > KNOWN_MINOR {
            // These files use what a newer minor version defines.
            let error = result.err().unwrap_or_else(|| panic!("{name} decodes"));
            assert_eq!(error.kind, ErrorKind::Unsupported, "{name}: {error}");
        } else {
            let list = result.unwrap_or_else(|error| panic!("{name}: {error}"));
            dumps.insert(name, Dump(&list).to_string());
        }
    }
    assert!(dumps.len() >= 60, "{} golden files", dumps.len());

    let folder = dump_folder();
    if std::env::var_os("PS_NATIVE_BLESS").is_some() {
        fs::create_dir_all(&folder).unwrap();
        for name in files(&folder, ".dump.txt").keys() {
            if !dumps.contains_key(name) {
                fs::remove_file(folder.join(format!("{name}.dump.txt"))).unwrap();
            }
        }
        for (name, dump) in &dumps {
            fs::write(folder.join(format!("{name}.dump.txt")), dump).unwrap();
        }
        return;
    }
    let expected = files(&folder, ".dump.txt");
    let names: Vec<_> = dumps.keys().collect();
    assert_eq!(
        names,
        expected.keys().collect::<Vec<_>>(),
        "a golden file and a dump each"
    );
    for (name, dump) in &dumps {
        let expected = String::from_utf8(expected[name].clone())
            .unwrap()
            .replace("\r\n", "\n");
        for (number, (actual, expected)) in dump.lines().zip(expected.lines()).enumerate() {
            assert_eq!(actual, expected, "{name}.dump.txt line {}", number + 1);
        }
        assert_eq!(
            dump.lines().count(),
            expected.lines().count(),
            "{name}.dump.txt"
        );
    }
}

/// The scene texts round to 1/4096 point; the files hold the exact values.
#[track_caller]
fn assert_near(actual: &[f32], expected: &[f32]) {
    assert_eq!(actual.len(), expected.len());
    for (actual, expected) in actual.iter().zip(expected) {
        assert!(
            (actual - expected).abs() < 1.0 / 2048.0,
            "{actual} is not {expected}"
        );
    }
}

#[test]
fn a_path_scene_has_the_values_of_its_text() {
    let list = load("fill-star-evenodd");

    assert_eq!((list.page.width, list.page.height), (120.0, 120.0));
    assert_eq!(list.page.background, Some([1.0; 4]));
    assert_eq!(list.paths.len(), 1);
    let path = list.paths[0];
    let line = Verb::LineTo;
    assert_eq!(
        path.verbs.of(&list.verbs),
        [Verb::MoveTo, line, line, line, line, Verb::Close]
    );
    let expected = [
        60.0, 8.0, 90.565, 102.0688, 10.5452, 43.9312, 109.4548, 43.9312, 29.435, 102.0688,
    ];
    assert_near(path.points.of(&list.points).as_flattened(), &expected);
    let PaintSource::Solid(color) = list.paints[0].source else {
        panic!("the paint is solid");
    };
    assert_near(&color, &[0.106, 0.1648, 0.4197, 1.0]);
    let commands: Vec<Command> = list.page_commands().collect();
    let fill = Command::FillPath {
        path: 0,
        paint: 0,
        rule: FillRule::EvenOdd,
    };
    assert_eq!(commands, [fill]);
}

#[test]
fn a_linear_gradient_scene_has_the_values_of_its_text() {
    let list = load("paint-linear-extend-modes");

    let modes = [ExtendMode::Pad, ExtendMode::Repeat, ExtendMode::Reflect];
    let tops = [8.0, 44.0, 80.0];
    assert_eq!(list.paints.len(), 3);
    for (index, paint) in list.paints.iter().enumerate() {
        let PaintSource::Linear {
            start,
            end,
            gradient,
        } = paint.source
        else {
            panic!("paint {index} is a linear gradient");
        };
        assert_eq!((start, end), ([36.0, tops[index]], [84.0, tops[index]]));
        assert_eq!(paint.transform, ps_dl::IDENTITY);
        assert_eq!(gradient.extend, modes[index]);
        let stops = gradient.stops.of(&list.stops);
        assert_eq!(
            [stops[0].offset, stops[1].offset, stops[2].offset],
            [0.0, 0.5, 1.0]
        );
        assert_near(&stops[0].color, &[0.8784, 0.0627, 0.0627, 1.0]);
        assert_near(&stops[1].color, &[1.0, 0.8472, 0.0, 1.0]);
        assert_near(&stops[2].color, &[0.0627, 0.1882, 0.8784, 1.0]);
    }
}

#[test]
fn a_glyph_run_scene_has_the_values_of_its_text() {
    let list = load("glyph-size-tiny");

    assert_eq!(list.glyph_runs.len(), 4);
    // 2.4 points on the 1/4096 grid of the display list.
    const ADVANCE: f32 = 9830.0 / 4096.0;
    // The baseline origins of the runs.
    let origins = [[8.0, 12.0], [8.5, 20.25], [8.25, 28.75], [8.0, 48.0]];
    for ((run, origin), index) in list.glyph_runs.iter().zip(origins).zip(0_u32..) {
        assert_eq!(
            run.glyphs,
            Range {
                first: index * 18,
                count: 18
            }
        );
        assert_eq!(
            (run.em_size, run.bold_width, run.oblique_angle),
            (4.0, 0.0, 0.0)
        );
        for (glyph, place) in run.glyphs.of(&list.glyphs).iter().zip(0_u8..) {
            // Em units with +y up to points with +y down.
            let x = origin[0] + ADVANCE * f32::from(place);
            assert_near(&glyph.transform, &[4.0, 0.0, 0.0, -4.0, x, origin[1]]);
        }
    }
    // The text has 14 distinct letters; "TINYTEXT" repeats T, and the alphabet repeats E and I.
    assert_eq!(list.outlines.len(), 14);
    assert!(matches!(list.outlines[0], GlyphOutline::Embedded(_)));
    let glyphs = &list.glyphs;
    assert_eq!(
        (glyphs[0].outline, glyphs[4].outline, glyphs[18].outline),
        (0, 0, 0)
    );
    let commands: Vec<Command> = list.page_commands().collect();
    let draw = Command::DrawGlyphRun {
        run: 3,
        fill: Some(1),
        stroke: None,
    };
    assert_eq!((commands.len(), commands[4]), (5, draw));
}
