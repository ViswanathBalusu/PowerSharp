//! The state of an execution: the transforms that `PushTransform` replaced and the sub-lists that are open, both in memory
//! that the budget of the context pays for.

use ps_dl::Commands;
use ps_geom::matrix::Matrix;
use ps_geom::stroke::{Outline, Stroker};
use ps_paint::shape::ShapeScratch;
use ps_raster::glyph_mask_cache::GlyphMaskCache;
use ps_raster::{Budget, BudgetError, Buffer, PathCoverage};

/// The buffers of a context. A fill resolves the clip while its own spans are produced, so there are two for coverage.
#[derive(Debug, Default)]
pub struct Scratch {
    pub(crate) fill: PathCoverage,
    pub(crate) clip: PathCoverage,
    pub(crate) stroker: Stroker,
    /// The outline of the stroke that is being drawn.
    pub(crate) outline: Outline,
    pub(crate) shape: ShapeScratch,
    /// The coverage of the glyphs of the page.
    pub(crate) glyphs: GlyphMaskCache,
}

impl Scratch {
    /// Empty buffers.
    #[must_use]
    pub fn new() -> Self {
        Self::default()
    }

    /// Empty buffers with a glyph mask cache of the given bytes, 0 for none. The cache changes the time of a page and not its
    /// pixels.
    #[must_use]
    pub fn with_glyph_cache(bytes: u64) -> Self {
        Self {
            glyphs: GlyphMaskCache::with_capacity(bytes),
            ..Self::default()
        }
    }

    /// The masks in the glyph cache.
    #[must_use]
    pub fn glyph_masks(&self) -> usize {
        self.glyphs.len()
    }

    /// Frees the memory.
    pub fn release(&mut self, budget: &Budget) {
        self.fill.release(budget);
        self.clip.release(budget);
        self.stroker.release(budget);
        self.outline.release(budget);
        self.shape.release(budget);
        self.glyphs.clear(budget);
    }
}

/// A command stream that is being executed.
#[derive(Debug)]
struct Frame<'a> {
    commands: Commands<'a>,
    /// The transform of the stream around it.
    outside: Matrix,
    /// Whether a clip was opened for it.
    closes_clip: bool,
}

/// The transform and where the execution is.
#[derive(Debug)]
pub(crate) struct State<'a> {
    budget: &'a Budget,
    transform: Matrix,
    replaced: Buffer<Matrix>,
    frames: Buffer<Frame<'a>>,
}

impl<'a> State<'a> {
    pub(crate) const fn new(budget: &'a Budget, transform: Matrix) -> Self {
        Self {
            budget,
            transform,
            replaced: Buffer::new(),
            frames: Buffer::new(),
        }
    }

    /// The transform to device pixels.
    pub(crate) const fn transform(&self) -> &Matrix {
        &self.transform
    }

    /// The number of open streams, the page included.
    pub(crate) fn depth(&self) -> usize {
        self.frames.len()
    }

    /// The commands of the innermost stream.
    pub(crate) fn commands(&mut self) -> Option<&mut Commands<'a>> {
        self.frames.last_mut().map(|frame| &mut frame.commands)
    }

    pub(crate) fn push_transform(&mut self, matrix: &Matrix) -> Result<(), BudgetError> {
        self.replaced.push(self.budget, self.transform)?;
        self.transform = matrix.compose(&self.transform);
        Ok(())
    }

    pub(crate) fn pop_transform(&mut self) {
        if let Some(outside) = self.replaced.pop() {
            self.transform = outside;
        }
    }

    /// Goes on with another stream, whose space `matrix` maps to the current one. `closes_clip` says that the caller opened a clip
    /// that ends with it.
    pub(crate) fn enter(
        &mut self,
        commands: Commands<'a>,
        matrix: &Matrix,
        closes_clip: bool,
    ) -> Result<(), BudgetError> {
        let frame = Frame {
            closes_clip,
            commands,
            outside: self.transform,
        };
        self.frames.push(self.budget, frame)?;
        self.transform = matrix.compose(&self.transform);
        Ok(())
    }

    /// Returns to the stream around the innermost one; whether a clip ends too.
    pub(crate) fn leave(&mut self) -> bool {
        self.frames.pop().is_some_and(|frame| {
            self.transform = frame.outside;
            frame.closes_clip
        })
    }
}

impl Drop for State<'_> {
    fn drop(&mut self) {
        self.replaced.release(self.budget);
        self.frames.release(self.budget);
    }
}
