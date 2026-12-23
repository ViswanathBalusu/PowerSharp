//! One drawing: the edges of a shape in a coverage buffer, a paint, and the clip.

use ps_raster::span::draw_spans;
use ps_raster::{
    Budget, Cancel, ClipStack, FillOptions, PathCoverage, RasterError, Source, SurfaceMut,
};

use ps_raster::glyph_mask_cache::GlyphMaskCache;

use crate::clip_path::ClipPath;

/// The parts of an executor that a drawing uses, borrowed one by one so that the paint can stay bound to the caches.
pub(crate) struct Parts<'a, 'b, 'c> {
    pub(crate) fill: &'b mut PathCoverage,
    pub(crate) masks: &'b mut GlyphMaskCache,
    pub(crate) canvas: Canvas<'a, 'b, 'c>,
}

/// Borrows the [`Parts`] of an executor.
macro_rules! parts {
    ($executor:expr) => {{
        let scratch = &mut *$executor.scratch;
        $crate::draw::Parts {
            fill: &mut scratch.fill,
            masks: &mut scratch.glyphs,
            canvas: $crate::draw::Canvas {
                target: &mut *$executor.target,
                clip: &mut $executor.clip,
                clip_coverage: &mut scratch.clip,
                is_open: None,
                antialias: $executor.execution.antialias,
                budget: $executor.execution.budget,
                cancel: $executor.execution.cancel,
            },
        }
    }};
}
pub(crate) use parts;

/// Where a drawing goes.
pub(crate) struct Canvas<'a, 'b, 'c> {
    pub(crate) target: &'b mut SurfaceMut<'c>,
    pub(crate) clip: &'b mut ClipStack<'a, ClipPath<'a>>,
    /// For the mask of the clip.
    pub(crate) clip_coverage: &'b mut PathCoverage,
    /// Whether the clip leaves a pixel; asked when the drawing has one.
    pub(crate) is_open: Option<bool>,
    pub(crate) antialias: bool,
    pub(crate) budget: &'a Budget,
    pub(crate) cancel: Cancel<'a>,
}

impl Canvas<'_, '_, '_> {
    /// Builds the mask of the clip before the first pixel; whether the clip leaves any.
    pub(crate) fn open(&mut self) -> Result<bool, RasterError> {
        if let Some(is_open) = self.is_open {
            return Ok(is_open);
        }
        let is_open = self
            .clip
            .resolve(self.clip_coverage, self.antialias, self.cancel)?;
        self.is_open = Some(is_open);
        Ok(is_open)
    }

    /// Draws the edges in `coverage` with a paint.
    pub(crate) fn fill(
        &mut self,
        coverage: &mut PathCoverage,
        options: &FillOptions,
        source: &Source<'_>,
    ) -> Result<(), RasterError> {
        let (budget, cancel) = (self.budget, self.cancel);
        coverage.spans(options, budget, cancel, |y, spans| {
            if self.open()?
                && let Some(row) = u32::try_from(y).ok().and_then(|y| self.target.row_mut(y))
            {
                draw_spans(row, y, spans, self.clip.mask(), source);
            }
            Ok(())
        })
    }
}
