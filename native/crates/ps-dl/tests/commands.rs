//! The command streams and the feature set (T26.02.04).
#![allow(
    clippy::expect_used,
    clippy::indexing_slicing,
    clippy::panic,
    clippy::unwrap_used,
    reason = "a helper of a test fails the test"
)]

mod support;

use ps_dl::*;
use support::{File, *};

const M: [f32; 6] = [1.0, 2.0, 3.0, 4.0, 5.0, 6.0];

/// Every opcode once: its bytes, what it decodes to and the opcode that closes its scope.
fn every_command() -> Vec<(Bytes, Command, Option<u8>)> {
    let image = op(10)
        .u32(0)
        .f32(&M)
        .f32(&[0.0, 0.25, 0.5, 0.75, 0.5])
        .u8(3);
    vec![
        (op(1).f32(&M), Command::PushTransform(M), Some(2)),
        (
            op(3).u32(0).u8(1).u8(1),
            Command::PushClip {
                path: 0,
                rule: FillRule::EvenOdd,
                antialias: true,
            },
            Some(5),
        ),
        (op(4).u32(0), Command::PushClipGlyphs(0), Some(5)),
        (op(6).u32(0), Command::PushLayer(0), Some(7)),
        (
            op(8).u32(0).u32(0).u8(1),
            Command::FillPath {
                path: 0,
                paint: 0,
                rule: FillRule::EvenOdd,
            },
            None,
        ),
        (
            op(9).u32(0).u32(0).u32(0),
            Command::StrokePath {
                path: 0,
                stroke: 0,
                paint: 0,
            },
            None,
        ),
        (
            image,
            Command::DrawImage {
                image: 0,
                transform: M,
                source: [0.0, 0.25, 0.5, 0.75],
                opacity: 0.5,
                interpolation: ImageInterpolation::HighQuality,
            },
            None,
        ),
        (
            op(11).u32(0).u32(0).u32(NONE).u32(NONE),
            Command::DrawGlyphRun {
                run: 0,
                fill: Some(0),
                stroke: None,
            },
            None,
        ),
        (
            op(11).u32(0).u32(NONE).u32(0).u32(0),
            Command::DrawGlyphRun {
                run: 0,
                fill: None,
                stroke: Some((0, 0)),
            },
            None,
        ),
        (
            op(12).u32(0).f32(&M),
            Command::DrawList {
                sub_list: 0,
                transform: M,
            },
            None,
        ),
        (op(13).u32(0), Command::BeginTag(0), Some(14)),
        (
            op(15).u8(2),
            Command::BeginArtifact(ArtifactKind::Layout),
            Some(16),
        ),
        (
            op(17).u32(0).u32(0),
            Command::Link { region: 0, link: 0 },
            None,
        ),
        (op(18).u32(0), Command::BeginElement(0), Some(19)),
    ]
}

fn page(commands: &[Bytes]) -> File {
    let mut file = File::full();
    file.streams(commands, &[&[]]);
    file
}

#[track_caller]
fn assert_command_error(file: &File, kind: ErrorKind, stream: Stream, index: u32, at: u64) {
    file.assert_error(kind, COMMANDS, at);
    assert_eq!(
        file.decode().unwrap_err().place,
        Place::Command(stream, index)
    );
}

#[test]
fn every_opcode_decodes_to_its_command() {
    for (bytes, expected, closer) in every_command() {
        let mut stream = vec![bytes];
        stream.extend(closer.map(op));
        let list = page(&stream)
            .decode()
            .unwrap_or_else(|error| panic!("{expected:?}: {error}"));

        let commands: Vec<Command> = list.page_commands().collect();
        assert_eq!(commands[0], expected);
        assert_eq!(commands.len(), stream.len());
        if let Some(closer) = closer {
            assert_eq!(commands[1].opcode().value(), closer);
        }
        assert!(list.features.has_opcode(expected.opcode()));
    }
}

#[test]
fn a_payload_that_ends_early_is_malformed() {
    for (bytes, _, _) in every_command() {
        for length in 1..bytes.0.len() {
            let file = page(&[Bytes(bytes.0[..length].to_vec())]);
            assert_command_error(&file, ErrorKind::Decode, Stream::Page, 0, 0);
        }
    }
}

#[test]
fn a_dangling_index_is_malformed() {
    // The command, and the offset of the index that names nothing.
    for (command, at) in [
        (op(3).u32(1).u16(0), 1),
        (op(4).u32(1), 1),
        (op(6).u32(1), 1),
        (fill_path(1, 0), 1),
        (fill_path(0, 1), 5),
        (fill_path(0, NONE), 5),
        (op(9).u32(0).u32(1).u32(0), 5),
        (op(9).u32(0).u32(0).u32(1), 9),
        (draw_image(1), 1),
        (op(11).u32(1).u32(NONE).u32(NONE).u32(NONE), 1),
        (op(11).u32(0).u32(1).u32(NONE).u32(NONE), 5),
        (op(11).u32(0).u32(0).u32(0).u32(NONE), 9),
        (draw_list(1), 1),
        (op(13).u32(1), 1),
        (op(17).u32(1).u32(0), 1),
        (op(17).u32(0).u32(1), 5),
        (op(18).u32(1), 1),
    ] {
        assert_command_error(&page(&[command]), ErrorKind::Decode, Stream::Page, 0, at);
    }
}

#[test]
fn a_bad_parameter_is_malformed() {
    let image = |values: [f32; 5]| op(10).u32(0).f32(&M).f32(&values).u8(0);
    for (command, at) in [
        (op(1).f32(&[1.0, f32::NAN, 0.0, 1.0, 0.0, 0.0]), 5),
        (op(3).u32(0).u8(2).u8(0), 5),
        (op(3).u32(0).u8(0).u8(2), 6),
        (op(8).u32(0).u32(0).u8(2), 9),
        (image([0.0, 0.0, -1.0, 1.0, 1.0]), 37),
        (image([0.0, 0.0, 1.0, 1.0, 1.5]), 45),
        (op(15).u8(3), 1),
    ] {
        assert_command_error(&page(&[command]), ErrorKind::Decode, Stream::Page, 0, at);
    }
}

#[test]
fn unbalanced_scopes_name_the_command() {
    let push = || op(1).f32(&M);
    for closer in [2, 5, 7, 14, 16, 19] {
        let file = page(&[fill_path(0, 0), op(closer)]);
        assert_command_error(&file, ErrorKind::Decode, Stream::Page, 1, 10);
    }
    // The wrong kind of pop, after 25 bytes.
    for closer in [5, 7, 14, 16, 19] {
        let file = page(&[push(), op(closer)]);
        assert_command_error(&file, ErrorKind::Decode, Stream::Page, 1, 25);
    }
    // Open at the end of the page: the error names the command that opened the scope.
    let file = page(&[fill_path(0, 0), push()]);
    assert_command_error(&file, ErrorKind::Decode, Stream::Page, 1, 10);
    // Open at the end of a sub-list, although the page would close it.
    let mut file = File::full();
    file.streams(&[fill_path(0, 0)], &[&[], &[push()]]);
    assert_command_error(&file, ErrorKind::Decode, Stream::SubList(1), 0, 10);
}

#[test]
fn an_unknown_opcode_depends_on_the_minor_version() {
    for opcode in [20, 255] {
        let mut file = page(&[fill_path(0, 0), op(opcode)]);
        assert_command_error(&file, ErrorKind::Decode, Stream::Page, 1, 10);
        file.minor = KNOWN_MINOR + 1;
        assert_command_error(&file, ErrorKind::Unsupported, Stream::Page, 1, 10);
    }
    let mut file = page(&[op(0)]);
    file.minor = KNOWN_MINOR + 1;
    assert_command_error(&file, ErrorKind::Decode, Stream::Page, 0, 0);
}

#[test]
fn a_command_count_that_does_not_match_is_malformed() {
    for count in [0, 1, 3, 1000] {
        let mut file = page(&[fill_path(0, 0), fill_path(0, 0)]);
        file.patch(PAGE, 44, Bytes::new().u32(count));
        assert_eq!(
            file.decode().unwrap_err().kind,
            ErrorKind::Decode,
            "{count}"
        );
    }
    let mut file = page(&[]);
    file.patch(PAGE, 44, Bytes::new().u32(1_000_001));
    file.assert_error(ErrorKind::Limit, PAGE, 44);
}

#[test]
fn streams_that_do_not_tile_are_malformed() {
    let mut file = page(&[fill_path(0, 0)]);
    file.patch(PAGE, 48, Bytes::new().u32(11));
    file.assert_error(ErrorKind::Decode, PAGE, 48);

    let mut file = page(&[fill_path(0, 0)]);
    file.patch(SUBLISTS, 0, Bytes::new().u32(9));
    file.assert_error(ErrorKind::Decode, SUBLISTS, 0);

    let mut file = page(&[fill_path(0, 0)]);
    file.patch(SUBLISTS, 8, Bytes::new().u32(u32::MAX));
    file.assert_error(ErrorKind::Decode, SUBLISTS, 8);
}

#[test]
fn a_layer_record_is_named_once() {
    let push = || op(6).u32(0);
    let file = page(&[push(), op(7), push(), op(7)]);
    assert_command_error(&file, ErrorKind::Decode, Stream::Page, 2, 7);
}

#[test]
fn the_commands_of_a_sub_list_are_its_own() {
    let mut file = File::full();
    file.streams(
        &[draw_list(1)],
        &[&[fill_path(0, 0)], &[draw_list(0), draw_image(0)]],
    );
    let list = file.decode().unwrap();
    let opcodes = |sub_list| -> Vec<Opcode> {
        let commands = list.sub_list_commands(sub_list).unwrap();
        commands.map(|command| command.opcode()).collect()
    };
    assert_eq!(opcodes(0), [Opcode::FillPath]);
    assert_eq!(opcodes(1), [Opcode::DrawList, Opcode::DrawImage]);
    assert!(list.sub_list_commands(2).is_none());
}

#[test]
fn the_feature_set_of_a_mixed_list() {
    let mut file = File::full();
    file.append(PAINTS, paint(1, [0; 6], (0, 1), 0, [0.0; 8]));
    file.put(GRADIENT_STOPS, 20, stop(0.0));
    file.put(MASKS, 288, alpha_mask(0));
    // A soft edge, then a fill overlay with Screen.
    file.put(
        EFFECTS,
        56,
        Bytes::new().u8(3).zeros(55).u8(6).zeros(2).u8(2).zeros(52),
    );
    file.put(LAYERS, 40, layer(NONE, 0, 0, 2));
    file.patch(LAYERS, 4, Bytes(vec![1]));
    file.streams(&[op(6).u32(0), fill_path(0, 1), op(7)], &[&[draw_image(0)]]);
    let features = file.decode().unwrap().features;

    let opcodes: Vec<u8> = [
        Opcode::PushTransform,
        Opcode::PushLayer,
        Opcode::PopLayer,
        Opcode::FillPath,
        Opcode::StrokePath,
        Opcode::DrawImage,
    ]
    .into_iter()
    .filter(|opcode| features.has_opcode(*opcode))
    .map(Opcode::value)
    .collect();
    assert_eq!(opcodes, [6, 7, 8, 10]);
    assert!(features.has_paint(PaintKind::Solid) && features.has_paint(PaintKind::LinearGradient));
    assert!(!features.has_paint(PaintKind::Pattern));
    assert!(features.has_blend(BlendMode::Multiply) && features.has_blend(BlendMode::Screen));
    assert!(!features.has_blend(BlendMode::Normal));
    assert!(features.has_mask(MaskKind::Alpha) && !features.has_mask(MaskKind::Luminosity));
    assert!(
        features.has_effect(EffectKind::SoftEdge) && features.has_effect(EffectKind::FillOverlay)
    );
    assert!(!features.has_effect(EffectKind::Glow));
}
