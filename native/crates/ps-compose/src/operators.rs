//! The composite operators (spec 25 section 6.8, FR-NAT-069, T26.19.02), as the managed `CompositeOperators`.

use ps_dl::{BlendMode, CompositeOperator};
use ps_raster::div255::div255;

use crate::blend::{evaluate, straight};

/// The largest sum that the division by 255 takes; more is a channel of 255.
const MAX_PRODUCT: u32 = 65_025;

/// The shares of the source and of the backdrop, in 1/255.
fn factors(operator: CompositeOperator, source: u8, backdrop: u8) -> [u32; 2] {
    let (source, backdrop) = (u32::from(source), u32::from(backdrop));
    match operator {
        CompositeOperator::Clear => [0, 0],
        CompositeOperator::Copy => [255, 0],
        CompositeOperator::Destination => [0, 255],
        CompositeOperator::SourceOver => [255, 255 - source],
        CompositeOperator::DestinationOver => [255 - backdrop, 255],
        CompositeOperator::SourceIn => [backdrop, 0],
        CompositeOperator::DestinationIn => [0, source],
        CompositeOperator::SourceOut => [255 - backdrop, 0],
        CompositeOperator::DestinationOut => [0, 255 - source],
        CompositeOperator::SourceAtop => [backdrop, 255 - source],
        CompositeOperator::DestinationAtop => [255 - backdrop, source],
        CompositeOperator::Xor => [255 - backdrop, 255 - source],
        CompositeOperator::PlusLighter => [255, 255],
    }
}

/// Combines two premultiplied pixels.
#[must_use]
pub fn combine(operator: CompositeOperator, source: [u8; 4], backdrop: [u8; 4]) -> [u8; 4] {
    let ([.., source_alpha], [.., backdrop_alpha]) = (source, backdrop);
    let [from_source, from_backdrop] = factors(operator, source_alpha, backdrop_alpha);
    let mut result = source;
    for (value, backdrop) in result.iter_mut().zip(backdrop) {
        let sum = (u32::from(*value) * from_source) + (u32::from(backdrop) * from_backdrop);
        *value = if sum >= MAX_PRODUCT {
            255
        } else {
            div255(sum) as u8
        };
    }
    result
}

fn quantize(value: f32) -> u8 {
    ((value * 255.0) + 0.5) as u8
}

/// Blends the source with the color `stored`, whose alpha is `full_alpha`, and combines the result with `backdrop`: the source is
/// (1 - a) s + a b B, and the operator applies to it.
#[must_use]
pub fn combine_blended(
    blend: BlendMode,
    operator: CompositeOperator,
    source: [u8; 4],
    backdrop: [u8; 4],
    (stored, full_alpha): ([u8; 4], u8),
) -> [u8; 4] {
    let [red, green, blue, source_alpha] = source;
    let [under_red, under_green, under_blue, backdrop_alpha] = backdrop;
    let [stored_red, stored_green, stored_blue, _] = stored;
    let [from_source, from_backdrop] = factors(operator, source_alpha, backdrop_alpha);
    let (a, b) = (from_source as f32 / 255.0, from_backdrop as f32 / 255.0);
    let alpha = f32::from(source_alpha) / 255.0;
    let full = f32::from(full_alpha) / 255.0;
    let mut mixed = [red, green, blue].map(|value| f32::from(value) / 255.0);
    if source_alpha != 0 && full_alpha != 0 {
        let blended = evaluate(
            blend,
            [stored_red, stored_green, stored_blue].map(|value| straight(value, full_alpha)),
            [red, green, blue].map(|value| straight(value, source_alpha)),
        );
        let keep = 1.0 - full;
        let weight = alpha * full;
        for (value, blended) in mixed.iter_mut().zip(blended) {
            *value = (keep * *value) + (weight * blended);
        }
    }
    let result_alpha = quantize((a * alpha) + (b * (f32::from(backdrop_alpha) / 255.0)));
    let [mixed_red, mixed_green, mixed_blue] = mixed;
    let channel = |mixed: f32, under: u8| {
        quantize((a * mixed) + (b * (f32::from(under) / 255.0))).min(result_alpha)
    };
    [
        channel(mixed_red, under_red),
        channel(mixed_green, under_green),
        channel(mixed_blue, under_blue),
        result_alpha,
    ]
}
