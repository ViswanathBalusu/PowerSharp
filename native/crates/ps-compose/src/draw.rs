//! One drawing: the edges of a shape in a coverage buffer, a paint, and the clip.

use ps_raster::bands::{HEAVY, LIGHT};
use ps_raster::span::draw_spans;
use ps_raster::{
    Budget, Cancel, ClipStack, Crew, FillOptions, Mask, PathCoverage, RasterError, Source,
    SurfaceMut,
};

use ps_raster::glyph_mask_cache::GlyphMaskCache;

use crate::clip_path::ClipPath;

/// The parts of an executor that a drawing uses, borrowed one by one so that the paint can stay bound to the caches.
pub(crate) struct Parts<'a, 'b> {
    pub(crate) fill: &'b mut PathCoverage,
    pub(crate) masks: &'b mut GlyphMaskCache,
    pub(crate) canvas: Canvas<'a, 'b>,
}

/// Borrows the [`Parts`] of an executor.
macro_rules! parts {
    ($executor:expr) => {{
        let scratch = &mut *$executor.scratch;
        $crate::draw::Parts {
            fill: &mut scratch.fill,
            masks: &mut scratch.glyphs,
            canvas: $crate::draw::Canvas {
                target: $executor.layers.target($executor.target),
                clip: &mut $executor.clip,
                clip_coverage: &mut scratch.clip,
                is_open: None,
                antialias: $executor.execution.antialias,
                crew: $executor.execution.crew,
                budget: $executor.execution.budget,
                cancel: $executor.execution.cancel,
            },
        }
    }};
}
pub(crate) use parts;

/// Where a drawing goes.
pub(crate) struct Canvas<'a, 'b> {
    pub(crate) target: SurfaceMut<'b>,
    pub(crate) clip: &'b mut ClipStack<'a, ClipPath<'a>>,
    /// For the mask of the clip.
    pub(crate) clip_coverage: &'b mut PathCoverage,
    /// Whether the clip leaves a pixel; asked when the drawing has one.
    pub(crate) is_open: Option<bool>,
    pub(crate) antialias: bool,
    pub(crate) crew: &'a dyn Crew,
    pub(crate) budget: &'a Budget,
    pub(crate) cancel: Cancel<'a>,
}

impl Canvas<'_, '_> {
    /// Builds the mask of the clip before the first pixel; whether the clip leaves any.
    pub(crate) fn open(&mut self) -> Result<bool, RasterError> {
        if let Some(is_open) = self.is_open {
            return Ok(is_open);
        }
        let is_open =
            self.clip
                .resolve(self.clip_coverage, self.antialias, self.crew, self.cancel)?;
        self.is_open = Some(is_open);
        Ok(is_open)
    }

    /// Draws the edges in `coverage` with a paint, on several threads when the pixels are worth it.
    pub(crate) fn fill(
        &mut self,
        coverage: &mut PathCoverage,
        options: &FillOptions,
        source: &Source<'_>,
    ) -> Result<(), RasterError> {
        let least = match source {
            Source::Solid(_) => LIGHT,
            Source::Shader(_) => HEAVY,
        };
        let (memory, crew) = ((self.budget, self.cancel), (self.crew, least));
        let kernels = self.crew.kernels();
        let canvas = self;
        coverage.draw(
            options,
            memory,
            crew,
            move |rows| {
                if !canvas.open()? {
                    return Ok(None);
                }
                let row = |y: i32| u32::try_from(y).unwrap_or(0);
                let bands = canvas.target.reborrow();
                let bands = bands.bands_mut(row(rows.start)..row(rows.end));
                let mask = canvas.clip.mask();
                Ok(Some(bands.map(move |(top, pixels)| {
                    let end = top.saturating_add(pixels.height());
                    let row = |y: u32| i32::try_from(y).unwrap_or(i32::MAX);
                    (row(top)..row(end), Band { top, pixels, mask })
                })))
            },
            |band: &mut Band<'_>, y, spans| {
                let row = u32::try_from(y).ok().and_then(|y| y.checked_sub(band.top));
                if let Some(row) = row.and_then(|row| band.pixels.row_mut(row)) {
                    draw_spans(row, y, spans, band.mask, source, kernels);
                }
            },
        )
    }
}

/// Some rows of the target and the clip.
struct Band<'s> {
    /// The number of the first row.
    top: u32,
    pixels: SurfaceMut<'s>,
    mask: Option<&'s Mask>,
}
