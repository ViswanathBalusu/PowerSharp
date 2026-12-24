//! The fill overlay (T26.09.05): a paint blended with the content, within the content. The blend modes work in `f32` on straight
//! colors that are recovered from the 16-bit content, as in the managed `FillOverlay`.

use ps_dl::BlendMode;
use ps_raster::bands::HEAVY;
use ps_raster::{Cancel, Crew, RasterError, Source};

use super::Content16;
use crate::blend::{evaluate, has_function, straight};

/// The pixels that are painted at a time.
const SEGMENT: usize = 256;

fn blend_atop(blend: BlendMode, pixel: &mut [u16; 4], paint: [u8; 4]) {
    let ([red, green, blue, alpha], [under_red, under_green, under_blue, inside]) = (paint, *pixel);
    if alpha == 0 || inside == 0 {
        return;
    }
    let source_alpha = f32::from(alpha) / 255.0;
    let content_alpha = f32::from(inside) / 65_535.0;
    let keep_source = 1.0 - content_alpha;
    let both = source_alpha * content_alpha;
    let keep_content = 1.0 - source_alpha;
    let source = [red, green, blue].map(|value| straight(value, alpha));
    let backdrop = [under_red, under_green, under_blue]
        .map(|value| (f32::from(value) / f32::from(inside)).min(1.0));
    let blended = if has_function(blend) {
        evaluate(blend, backdrop, source)
    } else {
        source
    };
    for (value, (source, blended)) in pixel.iter_mut().zip(source.into_iter().zip(blended)) {
        let mixed = (keep_source * source) + (content_alpha * blended);
        let first = both * mixed;
        let second = keep_content * (f32::from(*value) / 65_535.0);
        *value = ((((first + second) * 65_535.0) + 0.5) as u16).min(inside);
    }
}

/// Blends a paint with the content.
pub(crate) fn apply(
    content: &mut Content16<'_>,
    source: &Source<'_>,
    blend: BlendMode,
    crew: &dyn Crew,
    cancel: Cancel<'_>,
) -> Result<(), RasterError> {
    let pixels = *content.pixels();
    let kernels = crew.kernels();
    content.each_row(&pixels, (crew, HEAVY), cancel, |y, row| {
        let mut paint = [[0; 4]; SEGMENT];
        if let Source::Solid(color) = source {
            paint = [color.bytes(); SEGMENT];
        }
        let mut x = pixels.left;
        for segment in row.chunks_mut(SEGMENT) {
            if let Source::Shader(shader) = source
                && let Some(paint) = paint.get_mut(..segment.len())
            {
                shader.shade(kernels, x, y, paint);
            }
            for (pixel, &paint) in segment.iter_mut().zip(&paint) {
                blend_atop(blend, pixel, paint);
            }
            x = x.saturating_add(SEGMENT as i32);
        }
    })?;
    Ok(())
}
