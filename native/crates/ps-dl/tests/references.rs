//! Images, glyphs, layers, annotations and the sub-list graph (T26.02.03).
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

// ----- images -----

#[test]
fn a_raster_image_is_read_field_by_field() {
    let list = File::full().decode().unwrap();
    assert_eq!(
        list.images[0],
        Image {
            handle: 7,
            width: 40,
            height: 20,
            dpi: [96.0, 96.0],
            crop: [0.0, 0.0, 1.0, 1.0],
            vector: None,
            has_effects: false,
        }
    );
}

#[test]
fn a_vector_image_names_its_sub_list() {
    let mut file = File::full();
    file.put(IMAGES, 128, vector_image(3, 0));
    let list = file.decode().unwrap();
    assert_eq!(
        list.images[0].vector,
        Some(VectorContent {
            sub_list: 0,
            size: [30.0, 15.0],
        })
    );
    file.patch(IMAGES, 48, Bytes::new().u32(1));
    file.assert_error(ErrorKind::Decode, IMAGES, 48);
}

#[test]
fn a_bad_image_field_is_malformed() {
    let cases = [
        (0, Bytes(vec![10]), 0),
        (0, Bytes(vec![6]), 2),
        (1, Bytes(vec![4]), 1),
        (3, Bytes(vec![1]), 96),
        (8, Bytes::new().u32(0), 8),
        (12, Bytes::new().u32(1 << 31), 12),
        (16, Bytes::new().f32(&[-1.0]), 16),
        (32, Bytes::new().f32(&[0.0]), 32),
        (40, Bytes::new().u32(1), 40),
        (44, Bytes::new().u32(1), 44),
        (48, Bytes::new().u32(0), 48),
        (60, Bytes(vec![1]), 60),
        (64, Bytes::new().zeros(32), 64),
        (96, Bytes(vec![1]), 96),
    ];
    for (at, bytes, offset) in cases {
        let mut file = File::full();
        file.patch(IMAGES, at, bytes);
        file.assert_error(ErrorKind::Decode, IMAGES, offset);
    }
}

#[test]
fn image_handles_are_unique() {
    let mut file = File::full();
    file.append(IMAGES, raster_image(8));
    file.append(IMAGES, raster_image(7));
    file.assert_error(ErrorKind::Decode, IMAGES, 2 * 128 + 4);
}

fn effect(
    kind: u8,
    flag: u8,
    blend: u8,
    reference: u32,
    nested: u32,
    parameters: [f32; 8],
) -> Bytes {
    Bytes::new()
        .u8(kind)
        .u8(flag)
        .u8(0)
        .u8(blend)
        .u32(reference)
        .u32(nested)
        .f32(&parameters)
        .zeros(4)
}

fn with_effects(top: u32, effects: &[Bytes]) -> File {
    let mut file = File::full();
    file.patch(IMAGES, 44, Bytes::new().u32(top));
    let records = effects.iter().flat_map(|effect| effect.0.clone()).collect();
    file.put(IMAGE_EFFECTS, 48, Bytes(records));
    file
}

#[test]
fn every_image_effect_is_accepted_in_range_and_rejected_outside() {
    let one = |value| [value, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0];
    let two = |value| [value, 0.5, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0];
    let color = |alpha| [0.1, 0.2, 0.3, alpha, 0.0, 0.0, 0.0, 0.0];
    let colors = |alpha| [0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, alpha];
    // Kind, flag, ref, valid parameters, invalid parameters and the offset of the invalid one.
    let cases = [
        (0, 0, 0, one(1.0), one(1.5), 12),
        (1, 0, 0, one(0.0), one(1.0), 14),
        (2, 0, 0, one(0.0), one(1.0), 14),
        (3, 1, 0, color(1.0), color(2.0), 24),
        (3, 0, 0, one(0.0), one(1.0), 14),
        (5, 0, 0, one(2.0), one(-1.0), 12),
        (6, 0, 0, one(0.5), one(-0.5), 12),
        (7, 0, 0, one(0.5), one(f32::NAN), 12),
        (8, 1, 0, one(4.0), one(-4.0), 12),
        (9, 1, 0, colors(0.5), colors(1.5), 40),
        (10, 0, 0, color(0.0), color(-1.0), 24),
        (11, 0, 0, colors(1.0), colors(f32::INFINITY), 40),
        (12, 0, 0, one(0.0), one(1.0), 14),
        (13, 0, 0, one(0.0), one(1.0), 14),
        (14, 0, 21_599_999, two(-1.0), two(-1.5), 12),
        (15, 0, 0, two(1.0), two(1.5), 12),
        (16, 0, 5, one(-1.0), one(-2.0), 12),
    ];
    for (kind, flag, reference, valid, invalid, offset) in cases {
        let list = with_effects(1, &[effect(kind, flag, 0, reference, 0, valid)])
            .decode()
            .unwrap_or_else(|error| panic!("kind {kind}: {error}"));
        assert!(list.images[0].has_effects);
        with_effects(1, &[effect(kind, flag, 0, reference, 0, invalid)]).assert_error(
            ErrorKind::Decode,
            IMAGE_EFFECTS,
            offset,
        );
    }
    with_effects(1, &[effect(14, 0, 0, 21_600_000, 0, one(0.0))]).assert_error(
        ErrorKind::Decode,
        IMAGE_EFFECTS,
        4,
    );
    with_effects(1, &[effect(12, 0, 0, 1, 0, one(0.0))]).assert_error(
        ErrorKind::Decode,
        IMAGE_EFFECTS,
        4,
    );
    with_effects(1, &[effect(17, 0, 0, 0, 0, one(0.0))]).assert_error(
        ErrorKind::Decode,
        IMAGE_EFFECTS,
        0,
    );
}

#[test]
fn nested_effect_chains_are_laid_out_depth_first_and_at_most_16_deep() {
    let modulate = |first, count| effect(4, 0, 0, first, count, [0.0; 8]);
    let leaf = || effect(13, 0, 0, 0, 0, [0.0; 8]);
    // Chain [0, 2): modulate -> [2, 3), modulate -> [3, 4).
    let tree = [modulate(2, 1), modulate(3, 1), leaf(), leaf()];
    assert!(with_effects(2, &tree).decode().is_ok());
    let swapped = [modulate(3, 1), modulate(2, 1), leaf(), leaf()];
    with_effects(2, &swapped).assert_error(ErrorKind::Decode, IMAGE_EFFECTS, 4);

    let nested = |levels: u32| -> Vec<Bytes> {
        (1..=levels)
            .map(|level| modulate(level, u32::from(level != levels)))
            .collect()
    };
    assert!(with_effects(1, &nested(16)).decode().is_ok());
    with_effects(1, &nested(17)).assert_error(ErrorKind::Decode, IMAGE_EFFECTS, 16 * 48);
}

// ----- glyphs -----

#[test]
fn both_outline_forms_are_read() {
    let mut file = File::full();
    file.append(GLYPH_OUTLINES, Bytes::new().zeros(24));
    let list = file.decode().unwrap();
    let empty = Path {
        verbs: Range { first: 4, count: 0 },
        points: Range { first: 3, count: 0 },
    };
    assert_eq!(
        list.outlines,
        [GlyphOutline::Embedded(empty), GlyphOutline::Requested]
    );

    file.patch(GLYPH_OUTLINES, 24 + 4, Bytes::new().u32(4));
    file.assert_error(ErrorKind::Decode, GLYPH_OUTLINES, 28);
    file.patch(GLYPH_OUTLINES, 24, Bytes::new().u32(2));
    file.assert_error(ErrorKind::Decode, GLYPH_OUTLINES, 24);
}

#[test]
fn a_glyph_run_is_read_field_by_field() {
    let mut file = File::full();
    file.patch(GLYPH_RUNS, 8, Bytes::new().f32(&[18.0, 0.02, 0.25]).u8(1));
    file.patch(GLYPHS, 28, Bytes(vec![1]));
    let list = file.decode().unwrap();
    assert_eq!(
        list.glyph_runs[0],
        GlyphRun {
            glyphs: Range { first: 0, count: 1 },
            em_size: 18.0,
            bold_width: 0.02,
            oblique_angle: 0.25,
            orientation: GlyphOrientation::Vertical,
        }
    );
    assert_eq!(
        list.glyphs[0],
        Glyph {
            outline: 0,
            transform: [12.0, 0.0, 0.0, -12.0, 5.0, 6.0],
            form: GlyphForm::Rotated90,
        }
    );
}

#[test]
fn a_bad_glyph_field_is_malformed() {
    let pi_2 = core::f32::consts::FRAC_PI_2;
    for (section, at, bytes) in [
        (GLYPHS, 0, Bytes::new().u32(1)),
        (GLYPHS, 4, Bytes::new().f32(&[f32::NAN])),
        (GLYPHS, 28, Bytes(vec![1])),
        (GLYPHS, 29, Bytes(vec![1])),
        (GLYPH_RUNS, 0, Bytes::new().u32(1)),
        (GLYPH_RUNS, 4, Bytes::new().u32(2)),
        (GLYPH_RUNS, 8, Bytes::new().f32(&[0.0])),
        (GLYPH_RUNS, 12, Bytes::new().f32(&[-0.5])),
        (GLYPH_RUNS, 16, Bytes::new().f32(&[pi_2])),
        (GLYPH_RUNS, 20, Bytes(vec![2])),
        (GLYPH_RUNS, 21, Bytes(vec![1])),
    ] {
        let mut file = File::full();
        file.patch(section, at, bytes);
        file.assert_error(ErrorKind::Decode, section, at as u64);
    }
}

#[test]
fn glyph_run_information_is_skipped() {
    let mut file = File::full();
    file.put(RUN_INFO, 72, Bytes::new().fill(0xff, 72));
    assert!(file.decode().is_ok());
}

// ----- layers -----

fn effect_record(
    kind: u8,
    alignment: u8,
    flag: u8,
    blend: u8,
    paint: u32,
    parameters: [f32; 12],
) -> Bytes {
    Bytes::new()
        .u8(kind)
        .u8(alignment)
        .u8(flag)
        .u8(blend)
        .u32(paint)
        .f32(&parameters)
}

#[test]
fn a_layer_with_every_effect_is_read_field_by_field() {
    let color = [0.1, 0.2, 0.3, 0.4];
    let mut shadow = [0.0; 12];
    shadow[..11].copy_from_slice(&[0.1, 0.2, 0.3, 0.4, 5.0, 6.0, 7.0, 8.0, 9.0, 10.0, 11.0]);
    let mut inner = shadow;
    inner[7..].fill(0.0);
    let mut glow = shadow;
    glow[5..].fill(0.0);
    let mut radius = [0.0; 12];
    radius[0] = 3.0;
    let reflection = [1.0, 0.1, 0.2, 0.3, 0.4, 2.0, 3.0, 4.0, 5.0, -6.0, 7.0, 8.0];
    let records = [
        effect_record(0, 3, 1, 0, 0, shadow),
        effect_record(1, 0, 0, 0, 0, inner),
        effect_record(2, 0, 0, 0, 0, glow),
        effect_record(3, 0, 0, 0, 0, radius),
        effect_record(4, 8, 0, 0, 0, reflection),
        effect_record(5, 0, 1, 0, 0, radius),
        effect_record(6, 0, 0, 10, 0, [0.0; 12]),
    ];
    let mut file = File::full();
    file.put(
        EFFECTS,
        56,
        Bytes(records.iter().flat_map(|record| record.0.clone()).collect()),
    );
    let mask = Bytes::new()
        .u8(1)
        .u8(1)
        .u16(0)
        .u32(0)
        .f32(&[0.25, 0.5, 0.75, 1.0])
        .zeros(8)
        .fill(9, 256);
    file.put(MASKS, 288, mask);
    let record = Bytes::new()
        .f32(&[0.5])
        .u8(3)
        .u8(1)
        .u8(1)
        .u8(0)
        .u32(0)
        .u32(0)
        .u32(0)
        .u32(7)
        .f32(&[1.0, 2.0, 3.0, 4.0]);
    file.put(LAYERS, 40, record);
    let list = file.decode().unwrap();

    assert_eq!(
        list.layers[0],
        Layer {
            opacity: 0.5,
            blend: BlendMode::Overlay,
            isolated: true,
            clip_path: Some(0),
            mask: Some(0),
            effects: Range { first: 0, count: 7 },
            bounds: Some([1.0, 2.0, 3.0, 4.0]),
            composite: CompositeOperator::SourceOver,
        }
    );
    assert_eq!(
        list.masks[0],
        Mask {
            kind: MaskKind::Luminosity,
            sub_list: 0,
            backdrop: [0.25, 0.5, 0.75, 1.0],
            table: Some([9; 256]),
        }
    );
    assert_eq!(
        list.effects,
        [
            Effect::OuterShadow {
                color,
                blur_radius: 5.0,
                distance: 6.0,
                direction: 7.0,
                scale: [8.0, 9.0],
                skew: [10.0, 11.0],
                alignment: Alignment::Left,
                rotate_with_shape: true,
            },
            Effect::InnerShadow {
                color,
                blur_radius: 5.0,
                distance: 6.0,
                direction: 7.0,
            },
            Effect::Glow { color, radius: 5.0 },
            Effect::SoftEdge { radius: 3.0 },
            Effect::Reflection {
                blur_radius: 1.0,
                opacity: [0.1, 0.2],
                position: [0.3, 0.4],
                distance: 2.0,
                direction: 3.0,
                fade_direction: 4.0,
                scale: [5.0, -6.0],
                skew: [7.0, 8.0],
                alignment: Alignment::BottomRight,
                rotate_with_shape: false,
            },
            Effect::Blur {
                radius: 3.0,
                grow: true,
            },
            Effect::FillOverlay {
                paint: 0,
                blend: BlendMode::Difference,
            },
        ]
    );
}

#[test]
fn a_bad_effect_field_is_malformed() {
    let shadow = [0.0, 0.0, 0.0, 1.0, 1.0, 1.0, 0.0, 1.0, 1.0, 0.0, 0.0, 0.0];
    let cases = [
        (0, Bytes(vec![7])),
        (1, Bytes(vec![9])),
        (2, Bytes(vec![2])),
        (3, Bytes(vec![1])),
        (4, Bytes(vec![1])),
        (20, Bytes::new().f32(&[2.0])),
        (24, Bytes::new().f32(&[-1.0])),
        (36, Bytes::new().f32(&[0.0])),
        (52, Bytes(vec![1])),
    ];
    for (at, bytes) in cases {
        let mut file = File::full();
        file.put(EFFECTS, 56, effect_record(0, 0, 0, 0, 0, shadow));
        file.patch(LAYERS, 20, Bytes::new().u32(1));
        assert!(file.decode().is_ok());
        file.patch(EFFECTS, at, bytes);
        file.assert_error(ErrorKind::Decode, EFFECTS, at as u64);
    }
}

#[test]
fn a_bad_layer_or_mask_field_is_malformed() {
    for (at, bytes) in [
        (0, Bytes::new().f32(&[1.5])),
        (4, Bytes(vec![16])),
        (5, Bytes(vec![2])),
        (7, Bytes(vec![1])),
        (8, Bytes::new().u32(1)),
        (12, Bytes::new().u32(0)),
        (20, Bytes::new().u32(1)),
        (24, Bytes(vec![1])),
    ] {
        let mut file = File::full();
        file.patch(LAYERS, at, bytes);
        file.assert_error(ErrorKind::Decode, LAYERS, at as u64);
    }
    for (at, bytes) in [
        (0, Bytes(vec![2])),
        (1, Bytes(vec![2])),
        (2, Bytes(vec![1])),
        (4, Bytes::new().u32(1)),
        (8, Bytes(vec![1])),
        (24, Bytes(vec![1])),
        (287, Bytes(vec![1])),
    ] {
        let mut file = File::full();
        file.put(MASKS, 288, alpha_mask(0));
        file.patch(MASKS, at, bytes);
        file.assert_error(ErrorKind::Decode, MASKS, at as u64);
    }
}

// ----- annotations -----

#[test]
fn bad_links_tags_and_elements_are_malformed() {
    for (section, at, bytes) in [
        (LINKS, 0, Bytes(vec![4])),
        (LINKS, 1, Bytes(vec![1])),
        (LINKS, 2, Bytes(vec![1])),
        (LINKS, 4, Bytes::new().u32(1 << 31)),
        (LINKS, 8, Bytes(vec![1])),
        (LINKS, 12, Bytes(vec![1])),
        (TAGS, 0, Bytes(vec![25])),
        (TAGS, 1, Bytes(vec![1])),
        (TAGS, 2, Bytes(vec![4])),
        (TAGS, 4, Bytes::new().u32(9)),
        (TAGS, 20, Bytes(vec![1])),
        (TAGS, 36, Bytes(vec![1])),
        (ELEMENTS, 0, Bytes::new().u32(2)),
    ] {
        let mut file = File::full();
        file.patch(section, at, bytes);
        file.assert_error(ErrorKind::Decode, section, at as u64);
    }
}

#[test]
fn every_link_kind_is_accepted() {
    let links = Bytes::new()
        .zeros(4)
        .u32(1)
        .zeros(8)
        .u8(2)
        .u8(4)
        .zeros(14)
        .u8(3)
        .zeros(3)
        .u32(1)
        .u32(NONE)
        .zeros(4);
    let mut file = File::full();
    file.put(LINKS, 16, links);
    assert_eq!(file.decode().unwrap().counts.links, 3);
}

#[test]
fn minor_version_2_adds_screen_tips_and_the_attributes_of_cells_and_lists() {
    let link = |tip: u32| Bytes::new().u8(1).zeros(3).u32(2).zeros(8).u32(tip);
    // A row header over two rows and three columns, with a list numbering.
    let cell = |scope: u8, numbering: u8, rows: u32, columns: u32| {
        Bytes::new()
            .zeros(4)
            .u32(NONE)
            .u32(NONE)
            .u32(NONE)
            .u32(NONE)
            .zeros(28)
            .u8(scope)
            .u8(numbering)
            .zeros(2)
            .u32(rows)
            .u32(columns)
    };
    let build = |minor: u16, tip: u32, tag: Bytes| {
        let mut file = File::full();
        file.minor = minor;
        file.put(LINKS, 20, link(tip));
        file.put(TAGS, 60, tag);
        file
    };

    build(2, 2, cell(1, 5, 2, 3)).decode().unwrap();
    build(2, 1, cell(3, 9, 1, i32::MAX as u32))
        .decode()
        .unwrap();
    build(1, 0, cell(0, 0, 0, 0)).decode().unwrap();
    for (minor, tip, tag, section, at) in [
        (1, 1, cell(0, 0, 0, 0), LINKS, 16),
        (2, 3, cell(0, 0, 0, 0), LINKS, 16),
        (1, 0, cell(1, 0, 0, 0), TAGS, 48),
        (1, 0, cell(0, 0, 0, 2), TAGS, 48),
        (2, 0, cell(4, 0, 0, 0), TAGS, 48),
        (2, 0, cell(0, 10, 0, 0), TAGS, 49),
        (2, 0, cell(0, 0, 1 << 31, 0), TAGS, 52),
        (2, 0, cell(0, 0, 0, 1 << 31), TAGS, 56),
    ] {
        build(minor, tip, tag).assert_error(ErrorKind::Decode, section, at);
    }
}

// ----- the sub-list graph -----

/// `count` sub-lists; each one draws the next.
fn chain(count: u32) -> File {
    let streams: Vec<Vec<Bytes>> = (1..=count)
        .map(|next| {
            if next == count {
                Vec::new()
            } else {
                vec![draw_list(next)]
            }
        })
        .collect();
    let streams: Vec<&[Bytes]> = streams.iter().map(Vec::as_slice).collect();
    let mut file = File::minimal();
    file.streams(&[draw_list(0)], &streams);
    file
}

#[test]
fn a_depth_of_32_is_accepted_and_33_is_a_limit_error() {
    assert!(chain(32).decode().is_ok());

    let file = chain(33);
    file.assert_error(ErrorKind::Limit, SUBLISTS, 0);
    let text = file.decode().unwrap_err().to_string();
    assert!(
        text.starts_with("max_sub_list_depth: requested 33, allowed 32"),
        "{text}"
    );
}

#[test]
fn a_cycle_of_two_sub_lists_is_malformed() {
    let mut file = File::minimal();
    file.streams(&[], &[&[draw_list(1)], &[draw_list(0)]]);
    file.assert_error(ErrorKind::Decode, SUBLISTS, 0);
    file.streams(&[], &[&[draw_list(0)]]);
    file.assert_error(ErrorKind::Decode, SUBLISTS, 0);
}

#[test]
fn a_cycle_through_a_pattern_an_image_a_mask_or_an_overlay_is_malformed() {
    let pattern = || {
        paint(
            5,
            [0; 6],
            (0, 0),
            0,
            [0.0, 0.0, 1.0, 1.0, 0.0, 0.0, 0.0, 0.0],
        )
    };

    let mut file = File::full();
    file.put(PAINTS, 80, pattern());
    assert!(file.decode().is_ok());
    file.streams(&[], &[&[fill_path(0, 0)]]);
    assert_eq!(file.decode().unwrap_err().kind, ErrorKind::Decode);

    let mut file = File::full();
    file.put(IMAGES, 128, vector_image(0, 0));
    file.streams(&[], &[&[draw_image(0)]]);
    assert_eq!(file.decode().unwrap_err().kind, ErrorKind::Decode);

    let push = || [op(6).u32(0), op(7)];
    let mut file = File::full();
    file.put(MASKS, 288, alpha_mask(0));
    file.put(LAYERS, 40, layer(NONE, 0, 0, 0));
    file.streams(&push(), &[&[]]);
    assert!(file.decode().is_ok());
    file.streams(&[], &[&push()]);
    assert_eq!(file.decode().unwrap_err().kind, ErrorKind::Decode);

    let mut file = File::full();
    file.put(PAINTS, 80, pattern());
    file.put(EFFECTS, 56, effect_record(6, 0, 0, 0, 0, [0.0; 12]));
    file.put(LAYERS, 40, layer(NONE, NONE, 0, 1));
    file.streams(&[], &[&push()]);
    assert_eq!(file.decode().unwrap_err().kind, ErrorKind::Decode);

    // A paint overlaid on the image that the paint shows.
    let mut file = with_effects(1, &[effect(12, 0, 0, 0, 0, [0.0; 8])]);
    file.put(
        PAINTS,
        80,
        paint(
            6,
            [0; 6],
            (0, 0),
            0,
            [1.0, 1.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0],
        ),
    );
    file.assert_error(ErrorKind::Decode, PAINTS, 0);
}
