//! The surface of a layer and how it is composited (spec 25 section 6.9, spec 26 section 6.5, FR-NAT-068, FR-NAT-069, T26.09.01),
//! with the pixels of the managed `GroupCompositor` and `LayerCompositor`.

use ps_dl::{BlendMode, CompositeOperator, Layer, Rect};
use ps_geom::matrix::Matrix;
use ps_raster::bands::{HEAVY, LIGHT, share};
use ps_raster::div255::{div255, multiply};
use ps_raster::{Cancel, Cancelled, Crew, ImageRef, Mask, PixelBox, RasterError, SurfaceMut};
use ps_simd::Kernels;

use crate::blend::{blend_row, has_function};
use crate::effects::Content;
use crate::operators::{combine, combine_blended};
use crate::sizes;

/// A layer that is drawn on.
#[derive(Debug)]
pub(crate) struct LayerSurface<'a> {
    /// The pixels, from (0, 0) on.
    pub(crate) content: Content<'a>,
    /// Their place on the surface around the layer.
    pub(crate) bounds: PixelBox,
    /// Whether the layer is not isolated: it started with the colors under it, and its alpha is that of the group alone.
    pub(crate) is_group: bool,
}

/// Whether the content of a layer can be drawn on the surface around it.
pub(crate) fn is_pass_through(layer: &Layer) -> bool {
    !layer.isolated
        && layer.opacity >= 1.0
        && layer.blend == BlendMode::Normal
        && layer.composite == CompositeOperator::SourceOver
        && layer.mask.is_none()
        && layer.effects.count == 0
}

/// The pixels of a layer: the clip and the hint, cut to the surface and rounded outward. Empty when a number is not finite.
pub(crate) fn device_bounds(
    clip: &ps_geom::bounds::Rect,
    hint: Option<Rect>,
    transform: &Matrix,
    surface: &PixelBox,
) -> PixelBox {
    if clip.is_empty() || surface.is_empty() || !clip.is_finite() {
        return PixelBox::EMPTY;
    }
    let (x, y) = (f64::from(clip.x), f64::from(clip.y));
    let mut edges = [x, y, x + f64::from(clip.width), y + f64::from(clip.height)];
    let mut cut = |[left, top, right, bottom]: [f64; 4]| {
        let [old_left, old_top, old_right, old_bottom] = edges;
        edges = [
            old_left.max(left),
            old_top.max(top),
            old_right.min(right),
            old_bottom.min(bottom),
        ];
    };
    if let Some(hint) = hint {
        let hint = sizes::area(hint);
        let device = hint.transformed_edges(transform);
        let is_finite =
            transform.is_finite() && hint.is_finite() && device.iter().all(|edge| edge.is_finite());
        if !is_finite {
            return PixelBox::EMPTY;
        }
        cut(device);
    }
    cut([surface.left, surface.top, surface.right, surface.bottom].map(f64::from));
    let [left, top, right, bottom] = edges;
    if left < right && top < bottom {
        PixelBox::from_edges([left.floor(), top.floor(), right.ceil(), bottom.ceil()])
    } else {
        PixelBox::EMPTY
    }
}

/// The opacity of a layer in 1/255.
pub(crate) fn opacity_factor(opacity: f32) -> u8 {
    ((f64::from(opacity.clamp(0.0, 1.0)) * 255.0) + 0.5) as u8
}

/// The part of a color that a group added to the color under it.
fn without_backdrop(color: u8, backdrop: u8, alpha: u8) -> u8 {
    let under = div255(u32::from(backdrop) * u32::from(255 - alpha));
    u32::from(color).saturating_sub(under).min(u32::from(alpha)) as u8
}

fn remove_backdrop(pixel: [u8; 4], backdrop: [u8; 4]) -> [u8; 4] {
    let ([red, green, blue, alpha], [under_red, under_green, under_blue, _]) = (pixel, backdrop);
    [
        without_backdrop(red, under_red, alpha),
        without_backdrop(green, under_green, alpha),
        without_backdrop(blue, under_blue, alpha),
        alpha,
    ]
}

/// The pixels of a row of a surface from column `from` to the one before `to`.
fn pixels_of<'s>(surface: &ImageRef<'s>, y: i32, from: i32, to: i32) -> &'s [[u8; 4]] {
    let row = u32::try_from(y).ok().and_then(|y| surface.row(y));
    let (row, _) = row.unwrap_or_default().as_chunks::<4>();
    let columns = usize::try_from(from)
        .ok()
        .zip(usize::try_from(to).ok())
        .and_then(|(from, to)| row.get(from..to));
    columns.unwrap_or_default()
}

/// Gives a layer that is not isolated the colors under it, with an alpha of 0.
pub(crate) fn initialize(
    layer: &mut LayerSurface<'_>,
    parent: &ImageRef<'_>,
    crew: &dyn Crew,
    cancel: Cancel<'_>,
) -> Result<(), Cancelled> {
    let (bounds, pixels) = (layer.bounds, *layer.content.pixels());
    let threads = (crew, LIGHT);
    let content = &mut layer.content;
    content.each_row(&pixels, threads, cancel, |y, row| {
        let under = pixels_of(
            parent,
            y.saturating_add(bounds.top),
            bounds.left,
            bounds.right,
        );
        for (pixel, &[red, green, blue, _]) in row.iter_mut().zip(under) {
            *pixel = [red, green, blue, 0];
        }
    })
}

/// Takes the colors under a layer that is not isolated out of its content, which is in the space of the parent.
pub(crate) fn finish(
    content: &mut Content<'_>,
    parent: &ImageRef<'_>,
    crew: &dyn Crew,
    cancel: Cancel<'_>,
) -> Result<(), Cancelled> {
    let bounds = *content.pixels();
    content.each_row(&bounds, (crew, LIGHT), cancel, |y, row| {
        let under = pixels_of(parent, y, bounds.left, bounds.right);
        for (pixel, &under) in row.iter_mut().zip(under) {
            *pixel = remove_backdrop(*pixel, under);
        }
    })
}

/// What lies under the surface that a layer is composited onto, when that surface belongs to a layer that is not isolated.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Under<'s, 'a> {
    /// The place of the surface on the one under it.
    pub(crate) bounds: Option<PixelBox>,
    /// The layers under the surface, the outermost first.
    pub(crate) layers: &'s [LayerSurface<'a>],
    /// The surface under all layers.
    pub(crate) base: ImageRef<'s>,
}

impl<'s> Under<'s, '_> {
    /// The pixels right under those of a row of the surface; `None` when the surface is not that of a group.
    fn row(&self, y: i32, from: i32, to: i32) -> Option<&'s [[u8; 4]]> {
        let bounds = self.bounds?;
        let (from, to) = (
            from.saturating_add(bounds.left),
            to.saturating_add(bounds.left),
        );
        let y = y.saturating_add(bounds.top);
        Some(match self.layers.last() {
            Some(layer) => layer.content.cut(y, from, to),
            None => pixels_of(&self.base, y, from, to),
        })
    }

    /// Adds the alpha of everything under the surface to that of the pixels of a row from column `x` on.
    fn add_alpha(&self, mut y: i32, mut x: i32, alpha: &mut [u8]) {
        let mut under = *self;
        let count = i32::try_from(alpha.len()).unwrap_or(i32::MAX);
        while let Some((bounds, row)) = under.bounds.zip(under.row(y, x, x.saturating_add(count))) {
            for (alpha, &[.., below]) in alpha.iter_mut().zip(row) {
                *alpha += div255(u32::from(below) * u32::from(255 - *alpha)) as u8;
            }
            (x, y) = (x.saturating_add(bounds.left), y.saturating_add(bounds.top));
            let Some((layer, layers)) = under.layers.split_last() else {
                return;
            };
            under.bounds = layer.is_group.then_some(layer.bounds);
            under.layers = layers;
        }
    }
}

/// The pixels of a row that are blended at a time.
const SEGMENT: usize = 256;

/// The pixels, the content, the alpha of all that lies under the layer, and the column.
type Segment<'r> = (&'r mut [[u8; 4]], &'r [[u8; 4]], [u8; SEGMENT], i32);

/// One layer on its way onto the surface around it.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Compositor<'s, 'a> {
    /// In the space of that surface.
    pub(crate) content: &'s Content<'a>,
    pub(crate) opacity: u8,
    pub(crate) blend: BlendMode,
    pub(crate) operator: CompositeOperator,
    /// The pixels that may change.
    pub(crate) region: PixelBox,
    pub(crate) clip: Option<&'s Mask>,
    pub(crate) under: Under<'s, 'a>,
}

/// The coverage of each pixel of a row.
fn coverage<'s>(clip: Option<&'s Mask>, y: i32, x: i32) -> impl Iterator<Item = u8> + use<'s> {
    let row = clip.map(|mask| mask.cut(y, x));
    let mut covered = row.unwrap_or_default().iter();
    core::iter::repeat_with(move || match row {
        None => u8::MAX,
        Some(_) => covered.next().copied().unwrap_or(0),
    })
}

impl Compositor<'_, '_> {
    /// Composites the layer band by band.
    pub(crate) fn draw_bands(
        &self,
        target: SurfaceMut<'_>,
        crew: &dyn Crew,
        cancel: Cancel<'_>,
    ) -> Result<(), RasterError> {
        let kernels = crew.kernels();
        let region = self.region.intersect(self.content.pixels());
        let least = if self.operator == CompositeOperator::SourceOver && !has_function(self.blend) {
            LIGHT
        } else {
            HEAVY
        };
        let lanes = crew.lanes(region.width().saturating_mul(region.height()), least);
        let row = |y: i32| u32::try_from(y).unwrap_or(0);
        let bands = target.bands_mut(row(region.top)..row(region.bottom));
        share(
            (crew, lanes),
            (&(), &mut ()),
            bands,
            |(), (top, mut band)| {
                self.draw(
                    &mut band,
                    i32::try_from(top).unwrap_or(i32::MAX),
                    kernels,
                    cancel,
                )
            },
        )
    }

    /// Composites the rows of `band`, whose first row is number `top` of the surface.
    pub(crate) fn draw(
        &self,
        band: &mut SurfaceMut<'_>,
        top: i32,
        kernels: &Kernels,
        cancel: Cancel<'_>,
    ) -> Result<(), RasterError> {
        cancel.check()?;
        let is_plain = self.operator == CompositeOperator::SourceOver;
        if self.operator == CompositeOperator::Destination || (is_plain && self.opacity == 0) {
            return Ok(());
        }
        let bottom = i32::try_from(band.height()).unwrap_or(i32::MAX);
        let region = self.region.intersect(self.content.pixels());
        let (Ok(left), Ok(right)) = (usize::try_from(region.left), usize::try_from(region.right))
        else {
            return Ok(());
        };
        for y in region.top.max(top)..region.bottom.min(top.saturating_add(bottom)) {
            cancel.check_row(y.abs_diff(region.top))?;
            let row = u32::try_from(y.saturating_sub(top))
                .ok()
                .and_then(|y| band.row_mut(y));
            let (row, _) = row.unwrap_or_default().as_chunks_mut::<4>();
            let row = row.get_mut(left..right).unwrap_or_default();
            let content = self.content.cut(y, region.left, region.right);
            if !is_plain {
                self.combine_row(row, content, y, region.left);
            } else if has_function(self.blend) {
                self.blend_row(kernels, row, content, (y, region.left));
            } else {
                let coverage = self.clip.map(|mask| mask.cut(y, region.left));
                (kernels.layer_over)(row, content, self.opacity, coverage);
            }
        }
        Ok(())
    }

    /// A pixel of the layer under its opacity, and then under the coverage of the clip.
    fn scaled(&self, pixel: [u8; 4], coverage: u8) -> [u8; 4] {
        let pixel = if self.opacity == u8::MAX {
            pixel
        } else {
            pixel.map(|channel| multiply(channel, self.opacity))
        };
        if coverage == u8::MAX {
            pixel
        } else {
            pixel.map(|channel| multiply(channel, coverage))
        }
    }

    /// The segments of a row.
    fn segments<'r>(
        &self,
        row: &'r mut [[u8; 4]],
        content: &'r [[u8; 4]],
        (y, left): (i32, i32),
    ) -> impl Iterator<Item = Segment<'r>> {
        let columns = (left..).step_by(SEGMENT);
        let parts = row.chunks_mut(SEGMENT).zip(content.chunks(SEGMENT));
        parts.zip(columns).map(move |((row, content), x)| {
            let mut alpha = [0; SEGMENT];
            for (alpha, &[.., value]) in alpha.iter_mut().zip(row.iter()) {
                *alpha = value;
            }
            if let Some(alpha) = alpha.get_mut(..row.len()) {
                self.under.add_alpha(y, x, alpha);
            }
            (row, content, alpha, x)
        })
    }

    fn blend_row(
        &self,
        kernels: &Kernels,
        row: &mut [[u8; 4]],
        content: &[[u8; 4]],
        (y, left): (i32, i32),
    ) {
        for (row, content, alpha, x) in self.segments(row, content, (y, left)) {
            // A color without alpha leaves the pixel as it is, and so does a coverage of 0.
            let mut colors = [[0; 4]; SEGMENT];
            let sources = colors.iter_mut().zip(content);
            for ((color, &source), coverage) in sources.zip(coverage(self.clip, y, x)) {
                *color = self.scaled(source, coverage);
            }
            blend_row(kernels, self.blend, row, &alpha, &colors);
        }
    }

    fn combine_row(&self, row: &mut [[u8; 4]], content: &[[u8; 4]], y: i32, left: i32) {
        let is_blended = has_function(self.blend);
        for (row, content, alpha, x) in self.segments(row, content, (y, left)) {
            let right = x.saturating_add(i32::try_from(row.len()).unwrap_or(i32::MAX));
            let under = self.under.row(y, x, right);
            let mut below = under.unwrap_or_default().iter();
            let pixels = row.iter_mut().zip(content).zip(alpha);
            for (((pixel, &source), alpha), coverage) in pixels.zip(coverage(self.clip, y, x)) {
                let below = below.next().copied();
                if coverage == 0 {
                    continue;
                }
                let source = self.scaled(source, u8::MAX);
                let backdrop = below.map_or(*pixel, |below| remove_backdrop(*pixel, below));
                let mut result = if is_blended {
                    let stored = (*pixel, alpha);
                    combine_blended(self.blend, self.operator, source, backdrop, stored)
                } else {
                    combine(self.operator, source, backdrop)
                };
                if let Some([red, green, blue, _]) = below {
                    let [.., result_alpha] = result;
                    let rest = u32::from(255 - result_alpha);
                    for (value, below) in result.iter_mut().zip([red, green, blue]) {
                        let sum = u32::from(*value) + div255(u32::from(below) * rest);
                        *value = sum.min(255) as u8;
                    }
                }
                for (value, result) in pixel.iter_mut().zip(result) {
                    *value = if coverage == u8::MAX {
                        result
                    } else {
                        let kept = u32::from(*value) * u32::from(255 - coverage);
                        div255((u32::from(result) * u32::from(coverage)) + kept) as u8
                    };
                }
            }
        }
    }
}
