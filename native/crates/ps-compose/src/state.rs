//! The state of an execution: the transforms that `PushTransform` replaced and the sub-lists that are open, both in memory
//! that the budget of the context pays for.

use ps_dl::Commands;
use ps_geom::matrix::Matrix;
use ps_raster::{Budget, BudgetError, Buffer, PathCoverage};

/// The coverage buffers of a context. A fill resolves the clip while its own spans are produced, so there are two.
#[derive(Debug, Default)]
pub struct Scratch {
    pub(crate) fill: PathCoverage,
    pub(crate) clip: PathCoverage,
}

impl Scratch {
    /// Empty buffers.
    #[must_use]
    pub const fn new() -> Self {
        Self {
            fill: PathCoverage::new(),
            clip: PathCoverage::new(),
        }
    }

    /// Frees the memory.
    pub fn release(&mut self, budget: &Budget) {
        self.fill.release(budget);
        self.clip.release(budget);
    }
}

/// A command stream that is being executed.
#[derive(Debug)]
struct Frame<'a> {
    commands: Commands<'a>,
    /// The transform of the stream around it.
    outside: Matrix,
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

    /// Goes on with another stream, whose space `matrix` maps to the current one.
    pub(crate) fn enter(
        &mut self,
        commands: Commands<'a>,
        matrix: &Matrix,
    ) -> Result<(), BudgetError> {
        let frame = Frame {
            commands,
            outside: self.transform,
        };
        self.frames.push(self.budget, frame)?;
        self.transform = matrix.compose(&self.transform);
        Ok(())
    }

    /// Returns to the stream around the innermost one.
    pub(crate) fn leave(&mut self) {
        if let Some(frame) = self.frames.pop() {
            self.transform = frame.outside;
        }
    }
}

impl Drop for State<'_> {
    fn drop(&mut self) {
        self.replaced.release(self.budget);
        self.frames.release(self.budget);
    }
}
