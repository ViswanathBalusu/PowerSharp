//! The composite operators (T26.19.02, FR-NAT-069): every operator alone and after each blend mode has the managed results on 4,096
//! pairs of pixels each.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

#[path = "../../ps-geom/tests/support/mod.rs"]
mod kernels;
mod pairs;

use kernels::{cases, fixture, sum_pixels};
use pairs::{MODES, PAIRS, Sequence};
use ps_compose::blend::has_function;
use ps_compose::operators::{combine, combine_blended};
use ps_dl::CompositeOperator;

/// In the order of their numbers.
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

#[test]
fn every_operator_after_every_mode_has_the_managed_results() {
    let text = fixture("operators.txt");
    let mut count = 0;
    for (operator_number, operator) in OPERATORS.into_iter().enumerate().skip(1) {
        for (mode_number, mode) in MODES.into_iter().enumerate() {
            let id = format!("operator.{operator_number}.{mode_number} ");
            let found = cases(&text, &id);
            let [(_, expected)] = found.as_slice() else {
                panic!("{id} is there once");
            };
            let mut sequence = Sequence((operator_number * 16 + mode_number + 5000) as u64);
            let mut results = Vec::new();
            for _ in 0..PAIRS {
                let (source, pixel, alpha) = sequence.pair(false);
                results.extend(if has_function(mode) {
                    combine_blended(mode, operator, source, pixel, (pixel, alpha))
                } else {
                    combine(operator, source, pixel)
                });
            }
            assert_eq!(
                sum_pixels(&results),
                *expected,
                "{operator:?} after {mode:?}"
            );
            count += 1;
        }
    }
    assert_eq!(count, 12 * 16);
}

#[test]
fn a_sum_of_two_light_colors_stops_at_the_largest_value() {
    let light = [200, 120, 0, 255];
    let sum = combine(CompositeOperator::PlusLighter, light, light);
    assert_eq!(sum, [255, 240, 0, 255]);
}
