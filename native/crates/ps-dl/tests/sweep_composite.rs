//! What minor version 1 adds: sweep gradients and composite operators (T26.02.07, FR-DLS-038, FR-DLS-047, FR-DLS-087).
#![allow(
    clippy::expect_used,
    clippy::indexing_slicing,
    clippy::panic,
    clippy::unwrap_used,
    reason = "a helper of a test fails the test"
)]

mod support;

use ps_dl::{
    AlphaInterpolation, CompositeOperator, ErrorKind, ExtendMode, Gradient, GradientSpace,
    PaintKind, PaintSource, Range,
};
use support::*;

const OPERATORS: [CompositeOperator; 13] = [
    CompositeOperator::SourceOver,
    CompositeOperator::Clear,
    CompositeOperator::Copy,
    CompositeOperator::Destination,
    CompositeOperator::DestinationOver,
    CompositeOperator::SourceIn,
    CompositeOperator::DestinationIn,
    CompositeOperator::SourceOut,
    CompositeOperator::DestinationOut,
    CompositeOperator::SourceAtop,
    CompositeOperator::DestinationAtop,
    CompositeOperator::Xor,
    CompositeOperator::PlusLighter,
];

/// A sweep with two stops, the transform (2, 0, 0, 3, 4, 5), the center (6, 7) and angles from -1 to 8.
fn sweep(extend: u8, space: u8, alpha: u8) -> Bytes {
    Bytes::new()
        .u8(7)
        .u8(extend)
        .u8(space)
        .u8(alpha)
        .zeros(4)
        .u32(0)
        .u32(2)
        .zeros(8)
        .f32(&[2.0, 0.0, 0.0, 3.0, 4.0, 5.0])
        .f32(&[6.0, 7.0, -1.0, 8.0])
        .zeros(16)
}

fn sweep_file(record: Bytes) -> File {
    let mut file = File::minimal();
    file.minor = 1;
    file.put(PAINTS, 80, record);
    let stops = Bytes::new()
        .f32(&[0.0, 1.0, 0.0, 0.0, 1.0])
        .f32(&[1.0, 0.0, 0.0, 1.0, 1.0]);
    file.put(GRADIENT_STOPS, 20, stops);
    file
}

/// A layer record of minor version 1.
fn layer_1_1(operator: u8) -> Bytes {
    let mut record = layer(NONE, NONE, 0, 0);
    record.0.extend([operator, 0, 0, 0]);
    record
}

fn layer_file(minor: u16, stride: u32, records: Bytes) -> File {
    let mut file = File::minimal();
    file.minor = minor;
    file.put(LAYERS, stride, records);
    file
}

#[test]
fn a_sweep_gradient_decodes_with_each_extend_mode() {
    let modes = [ExtendMode::Pad, ExtendMode::Repeat, ExtendMode::Reflect];
    for (extend, value) in modes.into_iter().zip(0_u8..) {
        let list = sweep_file(sweep(value, 1, 1)).decode().unwrap();

        let expected = PaintSource::Sweep {
            center: [6.0, 7.0],
            start_angle: -1.0,
            end_angle: 8.0,
            gradient: Gradient {
                stops: Range { first: 0, count: 2 },
                extend,
                space: GradientSpace::LinearSrgb,
                alpha: AlphaInterpolation::Straight,
            },
        };
        assert_eq!(list.paints[0].source, expected);
        assert_eq!(list.paints[0].transform, [2.0, 0.0, 0.0, 3.0, 4.0, 5.0]);
        assert_eq!(list.paints[0].kind(), PaintKind::SweepGradient);
    }
}

#[test]
fn a_bad_sweep_gradient_is_malformed() {
    // The transform, the center, the start angle and the end angle.
    for at in [24, 48, 52, 56, 60] {
        for value in [f32::NAN, f32::INFINITY, f32::NEG_INFINITY] {
            let mut file = sweep_file(sweep(0, 0, 0));
            file.patch(PAINTS, at, Bytes::new().f32(&[value]));
            let error = file.decode().unwrap_err();
            assert_eq!(error.kind, ErrorKind::Decode, "{at}: {error}");
        }
    }
    // An unknown extend mode, then the tile fields, the reference and the unused geometry.
    for at in [1, 4, 5, 6, 7, 16, 20, 64, 79] {
        let mut file = sweep_file(sweep(0, 0, 0));
        file.patch(PAINTS, at, Bytes(vec![9]));
        file.assert_error(ErrorKind::Decode, PAINTS, at as u64);
    }
}

#[test]
fn a_file_of_minor_version_0_has_no_sweep_gradient() {
    let mut file = sweep_file(sweep(0, 0, 0));
    file.minor = 0;
    file.assert_error(ErrorKind::Decode, PAINTS, 0);
}

#[test]
fn every_composite_operator_decodes() {
    for (operator, value) in OPERATORS.into_iter().zip(0_u8..) {
        let list = layer_file(1, 44, layer_1_1(value)).decode().unwrap();

        assert_eq!(list.layers[0].composite, operator);
        for other in OPERATORS {
            assert_eq!(list.features.has_operator(other), other == operator);
        }
        assert_eq!(list.features.has_other_operators(), value != 0);
    }
}

#[test]
fn a_bad_operator_field_is_malformed() {
    for value in [13, 255] {
        layer_file(1, 44, layer_1_1(value)).assert_error(ErrorKind::Decode, LAYERS, 40);
        layer_file(3, 44, layer_1_1(value)).assert_error(ErrorKind::Unsupported, LAYERS, 40);
    }
    for at in 41..44 {
        let mut file = layer_file(1, 44, layer_1_1(1));
        file.patch(LAYERS, at, Bytes(vec![1]));
        file.assert_error(ErrorKind::Decode, LAYERS, at as u64);
    }
    layer_file(0, 44, layer_1_1(1)).assert_error(ErrorKind::Decode, LAYERS, 40);
}

#[test]
fn a_layer_record_without_the_field_means_source_over() {
    let files = [
        layer_file(0, 40, layer(NONE, NONE, 0, 0)),
        layer_file(1, 40, layer(NONE, NONE, 0, 0)),
        layer_file(0, 44, layer_1_1(0)),
    ];
    for file in files {
        let list = file.decode().unwrap();
        assert_eq!(list.layers[0].composite, CompositeOperator::SourceOver);
        assert!(!list.features.has_other_operators());
    }
}

#[test]
fn a_longer_layer_record_may_only_append_zeros() {
    let mut record = layer_1_1(2);
    record.0.extend([0; 4]);
    let mut file = layer_file(2, 48, record);
    let list = file.decode().unwrap();
    assert_eq!(list.layers[0].composite, CompositeOperator::Copy);

    file.patch(LAYERS, 46, Bytes(vec![1]));
    file.assert_error(ErrorKind::Unsupported, LAYERS, 46);
}

#[test]
fn the_feature_set_has_the_paint_and_the_operators() {
    let mut file = sweep_file(sweep(0, 0, 0));
    let mut layers = layer_1_1(0);
    layers.0.extend(layer_1_1(12).0);
    file.put(LAYERS, 44, layers);
    let features = file.decode().unwrap().features;

    assert!(features.has_paint(PaintKind::SweepGradient));
    assert!(!features.has_paint(PaintKind::LinearGradient));
    assert!(features.has_operator(CompositeOperator::SourceOver));
    assert!(features.has_operator(CompositeOperator::PlusLighter));
    assert!(!features.has_operator(CompositeOperator::Xor));
    assert!(features.has_other_operators());
}
