//! Draws the commands of a page in order (spec 25 section 4.4, FR-NAT-061, FR-NAT-073; T26.05.06), with the pixels of the
//! managed `CommandExecutor`.
//!
//! Sub-lists and vector images are entered without recursion; the tile of a pattern is drawn by an executor of its own. Tags,
//! links, artifacts and elements draw nothing. The cancel flag is polled before each command and every 64 rows.

use ps_dl::{ArtifactKind, Command, DisplayList, Segments};
use ps_geom::bounds::path_bounds;
use ps_geom::flatten::flatten;
use ps_geom::matrix::Matrix;
use ps_image::sample::Interpolation;
use ps_raster::{
    Budget, BudgetError, Cancel, Cancelled, ClipStack, Crew, FillOptions, FillRule, ImageRef,
    RasterError, SurfaceMut,
};

use crate::caches::{Caches, ImageKey};
use crate::clip_path::ClipPath;
use crate::draw::{Parts, parts};
use crate::image_cmd::ImageCommand;
use crate::island::{Island, IslandLayer, Step};
use crate::layer_stack::LayerStack;
use crate::paint::Place;
use crate::state::{Scopes, Scratch, State};

/// Why an execution ended early. The target may have been drawn on.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum ExecuteError {
    /// The memory was refused or the call was cancelled.
    Raster(RasterError),
    /// More than [`Execution::max_commands`].
    TooManyCommands,
    /// The walk before the call did not ask for an image at this size.
    MissingImage(ImageKey),
    /// Something that the walk before the call should have refused.
    Unsupported(&'static str),
}

impl From<RasterError> for ExecuteError {
    fn from(error: RasterError) -> Self {
        Self::Raster(error)
    }
}

impl From<Cancelled> for ExecuteError {
    fn from(error: Cancelled) -> Self {
        Self::Raster(error.into())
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
    /// The images of the call at the sizes of [`crate::sizes`].
    pub images: &'a dyn Fn(ImageKey) -> Option<ImageRef<'a>>,
    /// Replaces the interpolation of every image.
    pub interpolation: Option<Interpolation>,
    /// The transform from page points to pixels of the target.
    pub transform: Matrix,
    /// The pixel of the page that pixel (0, 0) of the target is, which wide blurs count their samples from. It may wrap around.
    pub grid: [i32; 2],
    /// Whether the edges of paths are smooth.
    pub antialias: bool,
    /// Whether what is marked as the background of the page is left out (FR-RAS-282).
    pub skip_background: bool,
    /// The layer that is drawn alone, or `None` for the page.
    pub island: Option<IslandLayer>,
    /// The most levels of sub-lists; deeper ones are skipped.
    pub max_depth: u32,
    /// The most commands, those of repeated sub-lists counted each time.
    pub max_commands: u64,
    /// The most pixels of an image that is asked for.
    pub max_pixels: u64,
    /// The most pixels of the map of a shape gradient.
    pub max_layer_pixels: u64,
    /// The largest radius of an effect in pixels; a larger one is cut to it.
    pub max_effect_radius: f64,
    /// The threads that share the pixels of a step.
    pub crew: &'a dyn Crew,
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

/// The entry of a table; an index outside, which the decoder does not let through, has none.
pub(crate) fn entry<T>(table: &[T], index: u32) -> Option<&T> {
    table.get(usize::try_from(index).ok()?)
}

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
    // The masks are kept by the indices of one list, and what a call before this one kept may be of another.
    scratch.glyphs.clear(execution.budget);
    let mut caches = Caches::new(execution.budget, execution.max_commands);
    let clip = ClipStack::new(execution.budget, target.width(), target.height());
    let state = State::new(execution.budget, Matrix::IDENTITY);
    let island = execution
        .island
        .map(|layer| Island::new(execution.budget, execution.list.page_commands(), layer));
    let mut executor = Executor {
        execution: *execution,
        scratch,
        target,
        state,
        clip,
        layers: LayerStack::new(execution.budget),
        caches: &mut caches,
        island: island.transpose()?,
        // The page is a stream too, but no sub-list.
        level: 0,
    };
    let commands = execution.list.page_commands();
    executor
        .state
        .enter(commands, &execution.transform, Scopes::None)?;
    executor.run()
}

/// Draws streams onto one surface: the page, or the tile of a pattern.
pub(crate) struct Executor<'a, 'b, 'c> {
    pub(crate) execution: Execution<'a>,
    pub(crate) scratch: &'b mut Scratch,
    pub(crate) target: &'b mut SurfaceMut<'c>,
    pub(crate) state: State<'a>,
    pub(crate) clip: ClipStack<'a, ClipPath<'a>>,
    pub(crate) layers: LayerStack<'a>,
    pub(crate) caches: &'b mut Caches<'a>,
    /// Selects the commands of the first stream.
    island: Option<Island<'a>>,
    /// The level of the first stream among the sub-lists.
    level: usize,
}

impl<'a> Executor<'a, '_, '_> {
    fn run(&mut self) -> Result<(), ExecuteError> {
        while let Some(commands) = self.state.commands() {
            let Some(command) = commands.next() else {
                let closes = self.state.leave();
                if closes == Scopes::Layer {
                    self.pop_layer()?;
                }
                if closes != Scopes::None {
                    self.clip.pop();
                }
                continue;
            };
            self.execution.cancel.check().map_err(RasterError::from)?;
            if self.state.depth() == 1
                && let Some(island) = &mut self.island
            {
                match island.next(&command) {
                    Step::Run => {}
                    Step::Skip => continue,
                    Step::End => return Ok(()),
                }
            }
            self.caches.commands_left = self
                .caches
                .commands_left
                .checked_sub(1)
                .ok_or(ExecuteError::TooManyCommands)?;
            self.step(&command)?;
        }
        Ok(())
    }

    /// Draws a sub-list onto another surface, whose first pixel is `grid`, with the caches of this one.
    pub(crate) fn draw_sub_list(
        &mut self,
        sub_list: u32,
        transform: &Matrix,
        grid: [i32; 2],
        target: &mut SurfaceMut<'_>,
    ) -> Result<(), ExecuteError> {
        let execution = self.execution;
        let commands = execution.list.sub_list_commands(sub_list);
        let Some(commands) = commands.filter(|_| self.is_level_allowed()) else {
            return Ok(());
        };
        let mut state = State::new(execution.budget, Matrix::IDENTITY);
        state.enter(commands, transform, Scopes::None)?;
        Executor {
            // What a tile has is no background of the page.
            execution: Execution {
                skip_background: false,
                grid,
                ..execution
            },
            clip: ClipStack::new(execution.budget, target.width(), target.height()),
            layers: LayerStack::new(execution.budget),
            level: self.level.saturating_add(self.state.depth()),
            scratch: &mut *self.scratch,
            target,
            state,
            caches: &mut *self.caches,
            island: None,
        }
        .run()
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
                    .push_path(ClipPath::List(path), transform, fill_rule(rule), antialias)?;
            }
            Command::PushClipGlyphs(run) => self.clip_glyphs(run)?,
            Command::PopClip => self.clip.pop(),
            Command::FillPath { path, paint, rule } => {
                if let Some(path) = entry(&list.paths, path) {
                    self.fill(list.segments(path), paint, fill_rule(rule))?;
                }
            }
            Command::StrokePath {
                path,
                stroke,
                paint,
            } => self.stroke(path, stroke, paint)?,
            Command::DrawImage {
                image,
                transform,
                source,
                opacity,
                interpolation,
            } => self.draw_image(&ImageCommand {
                image,
                transform: Matrix(transform),
                source,
                opacity,
                interpolation,
            })?,
            Command::DrawGlyphRun { run, fill, stroke } => self.draw_glyphs(run, fill, stroke)?,
            Command::DrawList {
                sub_list,
                transform,
            } => {
                // Nothing of a sub-list outside the clip shows.
                if self.is_level_allowed()
                    && !self.clip.is_empty()
                    && let Some(commands) = list.sub_list_commands(sub_list)
                {
                    self.state
                        .enter(commands, &Matrix(transform), Scopes::None)?;
                }
            }
            Command::BeginArtifact(ArtifactKind::Background) if self.execution.skip_background => {
                self.skip_artifact();
            }
            Command::PushLayer(layer) => {
                if let Some(layer) = entry(&list.layers, layer) {
                    self.push_layer(layer)?;
                }
            }
            Command::PopLayer => self.pop_layer()?,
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

    /// Whether another sub-list may be opened in the current stream.
    pub(crate) fn is_level_allowed(&self) -> bool {
        // The first stream has the level `self.level`, so with it the number of open ones is the level of the next.
        let next = self.level.saturating_add(self.state.depth());
        u32::try_from(next).is_ok_and(|level| level <= self.execution.max_depth)
    }

    fn fill(&mut self, path: Segments<'a>, paint: u32, rule: FillRule) -> Result<(), ExecuteError> {
        let bounds = path_bounds(path);
        let region = self.clip.reach(&bounds, self.state.transform(), 0.0);
        if region.is_empty() {
            return Ok(());
        }
        let Some(paint) = self.prepare(paint, Place::Box(bounds))? else {
            return Ok(());
        };
        let Some(paint) = paint.bind(self.caches) else {
            return Ok(());
        };
        let budget = self.execution.budget;
        let Parts {
            fill, mut canvas, ..
        } = parts!(self);
        fill.begin();
        flatten(path, self.state.transform(), |edge| {
            fill.add_edge(edge, budget)
        })?;
        let options = FillOptions {
            clip: region,
            rule,
            antialias: self.execution.antialias,
        };
        Ok(canvas.fill(fill, &options, &paint.source())?)
    }
}
