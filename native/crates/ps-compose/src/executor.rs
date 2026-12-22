//! Draws the commands of a page in order (spec 25 section 4.4, FR-NAT-061, FR-NAT-073; T26.05.06), with the pixels of the
//! managed `CommandExecutor`.
//!
//! Sub-lists are entered without recursion. Tags, links, artifacts and elements draw nothing. Solid fills and clips are
//! implemented; [`is_implemented`] says whether a list needs more, and the caller must not execute it then, because its
//! other commands are skipped. The cancel flag is polled before each command and every 64 rows.

use core::iter::Flatten;
use core::option;

use ps_dl::{
    ArtifactKind, Command, DisplayList, FeatureSet, GlyphOutline, MaskKind, Opcode, Paint,
    PaintKind, PaintSource, Segments,
};
use ps_geom::bounds::path_bounds;
use ps_geom::flatten::flatten;
use ps_geom::matrix::Matrix;
use ps_raster::span::draw_spans;
use ps_raster::{
    Budget, BudgetError, Cancel, ClipStack, FillOptions, FillRule, PixelColor, RasterError,
    SurfaceMut,
};

use crate::state::{Scratch, State};

/// Why an execution ended early. The target may have been drawn on.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum ExecuteError {
    /// The memory was refused or the call was cancelled.
    Raster(RasterError),
    /// More than [`Execution::max_commands`].
    TooManyCommands,
}

impl From<RasterError> for ExecuteError {
    fn from(error: RasterError) -> Self {
        Self::Raster(error)
    }
}

impl From<BudgetError> for ExecuteError {
    fn from(error: BudgetError) -> Self {
        Self::Raster(error.into())
    }
}

/// What a page is drawn with.
#[derive(Clone, Copy)]
pub struct Execution<'a> {
    /// The list.
    pub list: &'a DisplayList,
    /// The glyph outlines that the list does not embed, by their index in it.
    pub outlines: &'a dyn Fn(u32) -> Option<Segments<'a>>,
    /// The transform from page points to pixels of the target.
    pub transform: Matrix,
    /// Whether the edges of paths are smooth.
    pub antialias: bool,
    /// Whether what is marked as the background of the page is left out (FR-RAS-282).
    pub skip_background: bool,
    /// The most levels of sub-lists; deeper ones are skipped.
    pub max_depth: u32,
    /// The most commands, those of repeated sub-lists counted each time.
    pub max_commands: u64,
    /// The memory account.
    pub budget: &'a Budget,
    /// The cancel flag.
    pub cancel: Cancel<'a>,
}

impl core::fmt::Debug for Execution<'_> {
    fn fmt(&self, formatter: &mut core::fmt::Formatter<'_>) -> core::fmt::Result {
        formatter
            .debug_struct("Execution")
            .field("transform", &self.transform)
            .field("antialias", &self.antialias)
            .finish_non_exhaustive()
    }
}

/// Whether [`execute`] draws everything that a list has.
#[must_use]
pub fn is_implemented(features: &FeatureSet) -> bool {
    const OPCODES: [Opcode; 4] = [
        Opcode::StrokePath,
        Opcode::DrawImage,
        Opcode::DrawGlyphRun,
        Opcode::PushLayer,
    ];
    const PAINTS: [PaintKind; 7] = [
        PaintKind::LinearGradient,
        PaintKind::RadialGradient,
        PaintKind::RectGradient,
        PaintKind::ShapeGradient,
        PaintKind::Pattern,
        PaintKind::Image,
        PaintKind::SweepGradient,
    ];
    // Masks and effects are parts of layers.
    let masks = [MaskKind::Alpha, MaskKind::Luminosity];
    !OPCODES.iter().any(|&opcode| features.has_opcode(opcode))
        && !PAINTS.iter().any(|&paint| features.has_paint(paint))
        && !masks.iter().any(|&mask| features.has_mask(mask))
        && !features.has_other_operators()
}

/// The entry of a table; an index outside, which the decoder does not let through, has none.
fn entry<T>(table: &[T], index: u32) -> Option<&T> {
    table.get(usize::try_from(index).ok()?)
}

/// The segments of an outline that may be missing.
type Outline<'a> = Flatten<option::IntoIter<Segments<'a>>>;

fn fill_rule(rule: ps_dl::FillRule) -> FillRule {
    match rule {
        ps_dl::FillRule::NonZero => FillRule::NonZero,
        ps_dl::FillRule::EvenOdd => FillRule::EvenOdd,
    }
}

/// Draws the page onto the target, whose pixels are premultiplied RGBA8.
///
/// # Errors
///
/// [`ExecuteError`].
pub fn execute(
    execution: &Execution<'_>,
    scratch: &mut Scratch,
    target: &mut SurfaceMut<'_>,
) -> Result<(), ExecuteError> {
    let mut state = State::new(execution.budget, Matrix::IDENTITY);
    state.enter(execution.list.page_commands(), &execution.transform)?;
    let clip = ClipStack::new(execution.budget, target.width(), target.height());
    Executor {
        execution: *execution,
        scratch,
        target,
        state,
        clip,
    }
    .run()
}

struct Executor<'a, 'b, 'c> {
    execution: Execution<'a>,
    scratch: &'b mut Scratch,
    target: &'b mut SurfaceMut<'c>,
    state: State<'a>,
    clip: ClipStack<'a, Segments<'a>>,
}

impl Executor<'_, '_, '_> {
    fn run(mut self) -> Result<(), ExecuteError> {
        let mut commands_left = self.execution.max_commands;
        while let Some(commands) = self.state.commands() {
            let Some(command) = commands.next() else {
                self.state.leave();
                continue;
            };
            self.execution.cancel.check().map_err(RasterError::from)?;
            commands_left = commands_left
                .checked_sub(1)
                .ok_or(ExecuteError::TooManyCommands)?;
            self.step(&command)?;
        }
        Ok(())
    }

    fn step(&mut self, command: &Command) -> Result<(), ExecuteError> {
        let list = self.execution.list;
        match *command {
            Command::PushTransform(matrix) => self.state.push_transform(&Matrix(matrix))?,
            Command::PopTransform => self.state.pop_transform(),
            Command::PushClip {
                path,
                rule,
                antialias,
            } => {
                let path = entry(&list.paths, path)
                    .map_or(Segments::new(&[], &[]), |path| list.segments(path));
                let transform = self.state.transform();
                self.clip
                    .push_path(path, transform, fill_rule(rule), antialias)?;
            }
            Command::PushClipGlyphs(run) => self.clip_glyphs(run)?,
            Command::PopClip => self.clip.pop(),
            Command::FillPath { path, paint, rule } => {
                if let (Some(path), Some(paint)) =
                    (entry(&list.paths, path), entry(&list.paints, paint))
                {
                    self.fill(list.segments(path), paint, fill_rule(rule))?;
                }
            }
            Command::DrawList {
                sub_list,
                transform,
            } => self.enter(sub_list, &Matrix(transform))?,
            Command::BeginArtifact(ArtifactKind::Background) if self.execution.skip_background => {
                self.skip_artifact();
            }
            // Not implemented (see `is_implemented`).
            Command::PushLayer(_)
            | Command::PopLayer
            | Command::StrokePath { .. }
            | Command::DrawImage { .. }
            | Command::DrawGlyphRun { .. } => {}
            Command::BeginTag(_)
            | Command::EndTag
            | Command::BeginArtifact(_)
            | Command::EndArtifact
            | Command::Link { .. }
            | Command::BeginElement(_)
            | Command::EndElement => {}
        }
        Ok(())
    }

    /// Skips the commands up to the end of the artifact that the last one opened.
    fn skip_artifact(&mut self) {
        let mut open = 1_u32;
        while open > 0 {
            match self.state.commands().and_then(Iterator::next) {
                Some(Command::BeginArtifact(_)) => open = open.saturating_add(1),
                Some(Command::EndArtifact) => open = open.saturating_sub(1),
                Some(_) => {}
                None => return,
            }
        }
    }

    fn enter(&mut self, sub_list: u32, transform: &Matrix) -> Result<(), ExecuteError> {
        // The page is a stream too, so the number of open ones is the level of the next.
        let is_allowed =
            u32::try_from(self.state.depth()).is_ok_and(|level| level <= self.execution.max_depth);
        // Nothing of a sub-list outside the clip shows.
        if !is_allowed || self.clip.is_empty() {
            return Ok(());
        }
        if let Some(commands) = self.execution.list.sub_list_commands(sub_list) {
            self.state.enter(commands, transform)?;
        }
        Ok(())
    }

    fn clip_glyphs(&mut self, run: u32) -> Result<(), ExecuteError> {
        let Execution { list, outlines, .. } = self.execution;
        let glyphs = entry(&list.glyph_runs, run)
            .map(|run| run.glyphs.of(&list.glyphs))
            .unwrap_or_default();
        let glyphs = glyphs.iter().map(|glyph| {
            let segments = match entry(&list.outlines, glyph.outline) {
                Some(GlyphOutline::Embedded(path)) => Some(list.segments(path)),
                Some(GlyphOutline::Requested) => outlines(glyph.outline),
                None => None,
            };
            let outline: Outline<'_> = segments.into_iter().flatten();
            (Matrix(glyph.transform), outline)
        });
        Ok(self.clip.push_glyphs(glyphs, self.state.transform())?)
    }

    fn fill(
        &mut self,
        path: Segments<'_>,
        paint: &Paint,
        rule: FillRule,
    ) -> Result<(), ExecuteError> {
        let Execution {
            antialias,
            budget,
            cancel,
            ..
        } = self.execution;
        let PaintSource::Solid(color) = paint.source else {
            return Ok(());
        };
        let color = PixelColor::from_straight(color);
        if color.is_transparent() || self.clip.is_empty() {
            return Ok(());
        }
        let transform = self.state.transform();
        let pixels = self.clip.reach(&path_bounds(path), transform, 0.0);
        if pixels.is_empty() {
            return Ok(());
        }
        let Scratch {
            fill: coverage,
            clip: clip_coverage,
        } = &mut *self.scratch;
        coverage.begin();
        flatten(path, transform, |edge| coverage.add_edge(edge, budget))?;
        let options = FillOptions {
            clip: pixels,
            rule,
            antialias,
        };
        let (clip, target) = (&mut self.clip, &mut *self.target);
        // Whether the clip leaves a pixel; asked when the path has one.
        let mut is_open = None;
        coverage.spans(&options, budget, cancel, |y, spans| {
            let is_open = match is_open {
                Some(is_open) => is_open,
                None => *is_open.insert(clip.resolve(clip_coverage, antialias, cancel)?),
            };
            if is_open && let Some(row) = u32::try_from(y).ok().and_then(|y| target.row_mut(y)) {
                draw_spans(row, y, spans, clip.mask(), color);
            }
            Ok(())
        })?;
        Ok(())
    }
}
