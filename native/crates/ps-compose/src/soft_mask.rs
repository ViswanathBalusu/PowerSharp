//! Soft masks (spec 25 section 6.9, FR-NAT-069, T26.09.03), with the pixels of the managed `SoftMaskRenderer`.

use ps_dl::{Mask, MaskKind};
use ps_raster::bands::LIGHT;
use ps_raster::div255::multiply;
use ps_raster::{PixelBox, Plane, SurfaceMut};

use crate::effects::Content;
use crate::executor::{ExecuteError, Executor};
use crate::layer_stack::into_part;

/// The luminance of a premultiplied color, with weights in 1/256.
fn luminance([red, green, blue, _]: [u8; 4]) -> u8 {
    let [red, green, blue] = [red, green, blue].map(u32::from);
    (((54 * red) + (183 * green) + (19 * blue) + 128) >> 8) as u8
}

/// The premultiplied color under the content of a luminosity mask: multiplied first and rounded then.
fn backdrop([red, green, blue, alpha]: [f32; 4]) -> [u8; 4] {
    let byte = |value: f64| ((value.clamp(0.0, 1.0) * 255.0) + 0.5) as u8;
    let alpha = f64::from(alpha).clamp(0.0, 1.0);
    let channel = |value: f32| byte(f64::from(value) * alpha);
    [channel(red), channel(green), channel(blue), byte(alpha)]
}

impl Executor<'_, '_, '_> {
    /// Multiplies the content of a layer, whose pixels are `layer`, by its mask. The transform is that of the layer.
    pub(crate) fn apply_mask(
        &mut self,
        mask: &Mask,
        content: &mut Content<'_>,
        layer: &PixelBox,
    ) -> Result<(), ExecuteError> {
        let (budget, cancel) = (self.execution.budget, self.execution.cancel);
        // Within the layer the mask is drawn like the layer; content that an effect carried out of it has a mask of its own box.
        let kept = *content.pixels();
        let pixels = if kept.intersect(layer) == kept {
            *layer
        } else {
            kept
        };
        let transform = self
            .state
            .transform()
            .compose(&into_part(pixels.left - layer.left, pixels.top - layer.top));
        let fill = match mask.kind {
            MaskKind::Alpha => [0; 4],
            MaskKind::Luminosity => backdrop(mask.backdrop),
        };
        let mut drawn = Plane::new(budget, pixels, fill)?;
        let side = |length: usize| u32::try_from(length).unwrap_or(0);
        let (width, height) = (side(pixels.width()), side(pixels.height()));
        let bytes = drawn.values_mut().as_flattened_mut();
        if let Some(mut target) = SurfaceMut::from_slice(bytes, width, height) {
            let [x, y] = self.execution.grid;
            let grid = [x.wrapping_add(pixels.left), y.wrapping_add(pixels.top)];
            self.draw_sub_list(mask.sub_list, &transform, grid, &mut target)?;
        }
        let threads = (self.execution.crew, LIGHT);
        content.each_row(&kept, threads, cancel, |y, row| {
            let drawn = drawn.cut(y, kept.left, kept.right);
            for (pixel, &mask_pixel) in row.iter_mut().zip(drawn) {
                let value = match mask.kind {
                    MaskKind::Alpha => {
                        let [.., alpha] = mask_pixel;
                        alpha
                    }
                    MaskKind::Luminosity => luminance(mask_pixel),
                };
                let value = mask
                    .table
                    .as_ref()
                    .and_then(|table| table.get(usize::from(value)).copied())
                    .unwrap_or(value);
                if value != u8::MAX {
                    *pixel = pixel.map(|channel| multiply(channel, value));
                }
            }
        })?;
        Ok(())
    }
}
