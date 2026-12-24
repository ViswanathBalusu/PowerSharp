//! The walk over a display list that precedes a render call (spec 26 FR-NAT-029, FR-NAT-072, FR-NAT-073; T26.03.02).
//!
//! [`scan`] visits the commands that the call will execute, sub-lists, pattern tiles, vector images, soft masks and fill
//! overlays included, with nothing but a transform, a clip box and the bounds of the open layers. It gives the images the
//! call needs with their pixel sizes and the glyph outlines that the list does not embed, and refuses a page whose layers are beyond the limits before any callback or write.
//!
//! # Sizes
//!
//! The sizes are those of the managed backend (FR-RAS-171), computed in `f64` from `f32` matrices:
//!
//! - `DrawImage`: the lengths of the two edges of the destination in device pixels, rounded up (a length within 0.001 above
//!   a whole number is that number), divided by the part of the source that is shown, at least 1, and at most the intrinsic
//!   size of the image. A vector image is drawn from its sub-list (FR-RAS-177), in a layer when it is translucent; one with
//!   effects is requested like the others.
//! - Image paint: the same rule for the natural size of the image (72 points per inch) times the scale of the paint.
//! - Pattern tile: the device size of the tile rounded to the nearest pixel, at least 1, without a cap.
//!
//! A size above `max_pixels` is cut in its height, as the managed backend does.
//!
//! # Boxes
//!
//! Clips are followed by the box of the control points of their path, and a clip by glyphs is ignored, so the boxes are
//! never too small: an image outside its box is not requested, and the size of a layer (its bounds hint, its clip and its
//! parent, FR-RAS-023) is never underestimated. The pixels of the open layers count together, as in the managed backend.
//!
//! # Work
//!
//! Sub-lists that draw each other twice double the work with each of the 32 levels a list may have. The walk stops with
//! `PS_ERR_UNSUPPORTED` after [`MAX_WORK`] commands, and it polls the cancel flag at each command.

use core::mem::size_of;

use ps_compose::IslandLayer;
use ps_compose::island::{Island, Step, is_closing, is_opening};
use ps_compose::{device_scale, sizes};
use ps_dl::{
    Command, Commands, DisplayList, Effect, GlyphOutline, Image, Matrix, Paint, PaintSource, Rect,
    Tile,
};
use ps_geom::bounds::Rect as Area;
use ps_geom::matrix::Matrix as Transform;
use ps_paint::PaintSpace;
use ps_paint::pattern::Layout;
use ps_raster::{Budget, Charge};

use crate::cancel::Cancel;
use crate::error::Error;
use crate::limits::{self, Degraded, LayerScan, ResolvedLimits};

/// The most commands one walk visits; the points of a clip path, and the glyphs of a run in a list
/// that does not embed every outline, count as an eighth of a command each.
pub const MAX_WORK: u64 = 1 << 22;

/// An image at a size: one `get_image` call.
pub use ps_compose::ImageKey as ImageRequest;

/// What a call executes.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Extent {
    /// Every command of the page.
    Page,
    /// The layer that the `PushLayer` command at this index opens.
    Layer(IslandLayer),
}

/// Left, top, right, bottom in device pixels.
#[derive(Debug, Clone, Copy)]
struct Box2 {
    left: f64,
    top: f64,
    right: f64,
    bottom: f64,
}

impl Box2 {
    const EMPTY: Self = Self::of_size(0, 0);

    const fn of_size(width: u32, height: u32) -> Self {
        Self {
            left: 0.0,
            top: 0.0,
            right: width as f64,
            bottom: height as f64,
        }
    }

    fn is_empty(&self) -> bool {
        self.left >= self.right || self.top >= self.bottom
    }

    fn intersect(&self, other: &Self) -> Self {
        Self {
            left: self.left.max(other.left),
            top: self.top.max(other.top),
            right: self.right.min(other.right),
            bottom: self.bottom.min(other.bottom),
        }
    }

    /// Whole pixels, outward.
    fn round_out(&self) -> Self {
        Self {
            left: self.left.floor(),
            top: self.top.floor(),
            right: self.right.ceil(),
            bottom: self.bottom.ceil(),
        }
    }

    /// The number of pixels of a rounded box. The cast saturates; a box inside a target is far below its range.
    fn area(&self) -> u64 {
        if self.is_empty() {
            0
        } else {
            ((self.right - self.left) * (self.bottom - self.top)) as u64
        }
    }

    /// The box of a rectangle (x, y, width, height) under a matrix.
    fn of_rect([x, y, width, height]: [f64; 4], matrix: &Matrix) -> Self {
        Self::of_edges([x, y, x + width, y + height], matrix)
    }

    /// The box of a rectangle (left, top, right, bottom) under a matrix. A width would lose the right edge of a path that begins
    /// very far to the left.
    fn of_edges([left, top, right, bottom]: [f64; 4], matrix: &Matrix) -> Self {
        let [m11, m12, m21, m22, m31, m32] = matrix.map(f64::from);
        let (x_a, x_b) = (left * m11, right * m11);
        let (x_c, x_d) = (top * m21, bottom * m21);
        let (y_a, y_b) = (left * m12, right * m12);
        let (y_c, y_d) = (top * m22, bottom * m22);
        Self {
            left: x_a.min(x_b) + x_c.min(x_d) + m31,
            top: y_a.min(y_b) + y_c.min(y_d) + m32,
            right: x_a.max(x_b) + x_c.max(x_d) + m31,
            bottom: y_a.max(y_b) + y_c.max(y_d) + m32,
        }
    }
}

/// `first` followed by `second` (row vectors), as the executor computes it.
fn compose(first: &Matrix, second: &Matrix) -> Matrix {
    Transform(*first).compose(&Transform(*second)).0
}

/// Whether something drawn with the matrix covers an area.
fn is_drawable(matrix: &Matrix) -> bool {
    let [m11, m12, m21, m22, ..] = matrix.map(f64::from);
    let determinant = m11 * m22 - m12 * m21;
    matrix.iter().all(|value| value.is_finite()) && determinant != 0.0
}

/// The images or glyph outlines found so far: a sorted, distinct head and a tail that is folded in when the memory is full, so repeated
/// requests take no memory.
struct Requests<'a, T> {
    budget: &'a Budget,
    items: Vec<T>,
    charge: Option<Charge<'a>>,
}

impl<'a, T: Copy + Ord> Requests<'a, T> {
    const fn new(budget: &'a Budget) -> Self {
        Self {
            budget,
            items: Vec::new(),
            charge: None,
        }
    }

    fn push(&mut self, request: T) -> Result<(), Error> {
        if self.items.last() == Some(&request) {
            return Ok(());
        }
        if self.items.len() == self.items.capacity() {
            self.fold();
            if self.items.len() > self.items.capacity() / 2 || self.items.capacity() == 0 {
                self.grow()?;
            }
        }
        self.items.push(request);
        Ok(())
    }

    fn fold(&mut self) {
        self.items.sort_unstable();
        self.items.dedup();
    }

    fn grow(&mut self) -> Result<(), Error> {
        let capacity = self.items.capacity().saturating_mul(2).max(16);
        let bytes = capacity.saturating_mul(size_of::<T>());
        let charge = self
            .budget
            .charge(bytes)
            .map_err(|error| limits::budget_error(error, "image and outline requests"))?;
        self.items
            .try_reserve_exact(capacity - self.items.len())
            .map_err(|_| {
                Error::out_of_memory("could not allocate memory (image and outline requests)")
            })?;
        self.charge = Some(charge);
        Ok(())
    }
}

/// What the commands of a scope draw with.
#[derive(Clone, Copy)]
struct State {
    transform: Matrix,
    clip: Box2,
    /// The bounds of the innermost layer, or the target.
    parent: Box2,
}

impl State {
    const fn of_surface(transform: Matrix, width: u32, height: u32) -> Self {
        let surface = Box2::of_size(width, height);
        Self {
            transform,
            clip: surface,
            parent: surface,
        }
    }
}

/// An open scope: the state around it, and the pixels of the layer it opened.
struct Scope {
    outside: State,
    layer: Option<u64>,
}

struct Walk<'a> {
    list: &'a DisplayList,
    limits: &'a ResolvedLimits,
    cancel: Cancel<'a>,
    layers: LayerScan,
    live_pixels: u64,
    requests: Requests<'a, ImageRequest>,
    /// The glyph outlines that are not in the list; `None` when it has them all.
    outlines: Option<Requests<'a, u32>>,
    work: u64,
    /// What the core draws differently because of a limit.
    degraded: Degraded,
    /// The level of the sub-list that `DrawList` commands reached.
    depth: u32,
}

impl Walk<'_> {
    fn spend(&mut self, work: u64) -> Result<(), Error> {
        self.work = self.work.saturating_add(work);
        if self.work > MAX_WORK {
            return Err(Error::unsupported(format!(
                "the page executes more than {MAX_WORK} commands"
            )));
        }
        Ok(self.cancel.check()?)
    }

    fn stream(
        &mut self,
        commands: Commands<'_>,
        mut state: State,
        extent: Extent,
    ) -> Result<(), Error> {
        let mut scopes: Vec<Scope> = Vec::new();
        let mut island = match extent {
            Extent::Page => None,
            Extent::Layer(layer) => {
                let island = Island::new(self.requests.budget, commands.clone(), layer);
                Some(island.map_err(|error| limits::budget_error(error, "open scopes"))?)
            }
        };
        for command in commands {
            self.spend(1)?;
            let step = island.as_mut().map_or(Step::Run, |all| all.next(&command));
            if step == Step::End {
                break;
            }
            let runs = step == Step::Run;
            if is_opening(&command) {
                let outside = state;
                let layer = if runs {
                    self.open(&command, &mut state)?
                } else {
                    None
                };
                scopes
                    .try_reserve(1)
                    .map_err(|_| Error::out_of_memory("could not allocate memory (open scopes)"))?;
                scopes.push(Scope { outside, layer });
            } else if is_closing(&command) {
                // The decoder checked that scopes nest.
                if let Some(scope) = scopes.pop() {
                    state = scope.outside;
                    if let Some(pixels) = scope.layer {
                        self.layers.leave();
                        self.live_pixels = self.live_pixels.saturating_sub(pixels);
                    }
                }
            } else if runs && !state.clip.is_empty() {
                self.draw(&command, &state)?;
            }
        }
        Ok(())
    }

    /// Opens a scope; the pixels when it is a layer that is drawn.
    fn open(&mut self, command: &Command, state: &mut State) -> Result<Option<u64>, Error> {
        match *command {
            Command::PushTransform(matrix) => {
                state.transform = compose(&matrix, &state.transform);
            }
            Command::PushClip { path, .. } => {
                let bounds = self.path_bounds(path, &state.transform)?;
                state.clip = state.clip.intersect(&bounds);
            }
            Command::PushClipGlyphs(run) => self.glyph_run(run)?,
            Command::PushLayer(layer) => return self.layer(layer, state).map(Some),
            _ => {}
        }
        Ok(None)
    }

    fn path_bounds(&mut self, path: u32, transform: &Matrix) -> Result<Box2, Error> {
        let list = self.list;
        let points = usize::try_from(path)
            .ok()
            .and_then(|path| list.paths.get(path))
            .map(|path| path.points.of(&list.points))
            .unwrap_or_default();
        self.spend(points.len() as u64 / 8)?;
        let Some((&[x, y], rest)) = points.split_first() else {
            return Ok(Box2::EMPTY);
        };
        let (mut left, mut top, mut right, mut bottom) = (x, y, x, y);
        for &[x, y] in rest {
            left = left.min(x);
            top = top.min(y);
            right = right.max(x);
            bottom = bottom.max(y);
        }
        let [left, top, right, bottom] = [left, top, right, bottom].map(f64::from);
        let bounds = Box2::of_edges([left, top, right, bottom], transform);
        Ok(bounds.round_out())
    }

    /// Opens a layer: its mask and overlay paints are drawn over its bounds with the transform around it.
    fn layer(&mut self, layer: u32, state: &mut State) -> Result<u64, Error> {
        let list = self.list;
        let layer = usize::try_from(layer)
            .ok()
            .and_then(|layer| list.layers.get(layer));
        let mut bounds = state.clip.intersect(&state.parent);
        if let Some(hint) = layer.and_then(|layer| layer.bounds) {
            bounds = bounds.intersect(&Box2::of_rect(hint.map(f64::from), &state.transform));
        }
        let bounds = bounds.round_out();
        let pixels = bounds.area();
        self.layers.enter(self.live_pixels.saturating_add(pixels))?;
        self.live_pixels = self.live_pixels.saturating_add(pixels);
        state.parent = bounds;
        if bounds.is_empty() {
            // Nothing of a layer without pixels is drawn.
            state.clip = Box2::EMPTY;
            return Ok(0);
        }
        let Some(layer) = layer else {
            return Ok(pixels);
        };
        let scale = device_scale(&Transform(state.transform));
        for effect in layer.effects.of(&list.effects) {
            let radius = f64::from(effect.radius()) * scale;
            self.degraded
                .clamp_effect_radius(self.limits, radius as f32);
            if let Effect::FillOverlay { paint, .. } = *effect {
                self.paint(paint, &state.transform)?;
            }
        }
        let mask = layer
            .mask
            .and_then(|mask| usize::try_from(mask).ok())
            .and_then(|mask| list.masks.get(mask));
        if let Some(mask) = mask {
            let state = State {
                clip: bounds,
                ..*state
            };
            self.sub_list(mask.sub_list, state)?;
        }
        Ok(pixels)
    }

    fn sub_list(&mut self, sub_list: u32, state: State) -> Result<(), Error> {
        match self.list.sub_list_commands(sub_list) {
            Some(commands) => self.stream(commands, state, Extent::Page),
            None => Ok(()),
        }
    }

    /// Visits a sub-list one level below the current stream. The managed backend skips the ones that are too deep with a
    /// diagnostic, which the core cannot report.
    fn deeper(&mut self, sub_list: u32, state: State) -> Result<(), Error> {
        let level = self.depth.saturating_add(1);
        self.limits.check_sub_list_level(level)?;
        self.depth = level;
        self.sub_list(sub_list, state)?;
        self.depth = level.saturating_sub(1);
        Ok(())
    }

    fn draw(&mut self, command: &Command, state: &State) -> Result<(), Error> {
        match *command {
            Command::FillPath { paint, .. } | Command::StrokePath { paint, .. } => {
                self.paint(paint, &state.transform)
            }
            Command::DrawGlyphRun {
                run, fill, stroke, ..
            } => {
                self.glyph_run(run)?;
                let stroke = stroke.map(|(_, paint)| paint);
                for paint in fill.into_iter().chain(stroke) {
                    self.paint(paint, &state.transform)?;
                }
                Ok(())
            }
            Command::DrawImage {
                image,
                ref transform,
                ref source,
                opacity,
                ..
            } if opacity > 0.0 => self.draw_image(image, transform, source, opacity, state),
            Command::DrawList {
                sub_list,
                ref transform,
            } => {
                let transform = compose(transform, &state.transform);
                let state = State {
                    transform,
                    ..*state
                };
                self.deeper(sub_list, state)
            }
            _ => Ok(()),
        }
    }

    /// Notes the outlines of a glyph run that the list does not have.
    fn glyph_run(&mut self, run: u32) -> Result<(), Error> {
        let list = self.list;
        if self.outlines.is_none() {
            return Ok(());
        }
        let glyphs = usize::try_from(run)
            .ok()
            .and_then(|run| list.glyph_runs.get(run))
            .map(|run| run.glyphs.of(&list.glyphs))
            .unwrap_or_default();
        self.spend(glyphs.len() as u64 / 8)?;
        let Some(outlines) = &mut self.outlines else {
            return Ok(());
        };
        for glyph in glyphs {
            let outline = usize::try_from(glyph.outline)
                .ok()
                .and_then(|outline| list.outlines.get(outline));
            if outline == Some(&GlyphOutline::Requested) {
                outlines.push(glyph.outline)?;
            }
        }
        Ok(())
    }

    fn image(&self, index: u32) -> Option<Image> {
        self.list.images.get(usize::try_from(index).ok()?).copied()
    }

    fn draw_image(
        &mut self,
        index: u32,
        transform: &Matrix,
        source: &Rect,
        opacity: f32,
        state: &State,
    ) -> Result<(), Error> {
        let Some(image) = self.image(index) else {
            return Ok(());
        };
        let device = compose(transform, &state.transform);
        let most = self.limits.max_pixels;
        let Some(request) = sizes::drawn_image(&image, &Transform(device), *source, most) else {
            return Ok(());
        };
        let bounds = Box2::of_rect([0.0, 0.0, 1.0, 1.0], &device).round_out();
        let clip = state.clip.intersect(&bounds);
        if clip.is_empty() {
            return Ok(());
        }
        if let Some(vector) = image.vector.filter(|_| !image.has_effects) {
            let content =
                sizes::vector_transform(&image, vector.size, *source, &Transform(*transform));
            let transform = compose(&content.0, &state.transform);
            // A crop so small that its inverse leaves the range of `f32` shows nothing that could be placed.
            if !is_drawable(&transform) {
                return Ok(());
            }
            let mut state = State {
                transform,
                clip,
                ..*state
            };
            if opacity >= 1.0 {
                return self.deeper(vector.sub_list, state);
            }
            let bounds = clip.intersect(&state.parent);
            let pixels = bounds.area();
            self.layers.enter(self.live_pixels.saturating_add(pixels))?;
            self.live_pixels = self.live_pixels.saturating_add(pixels);
            state.parent = bounds;
            self.deeper(vector.sub_list, state)?;
            self.layers.leave();
            self.live_pixels = self.live_pixels.saturating_sub(pixels);
            return Ok(());
        }
        self.requests.push(request)
    }

    /// Visits a paint used under a transform.
    fn paint(&mut self, paint: u32, transform: &Matrix) -> Result<(), Error> {
        let list = self.list;
        let Some(paint) = usize::try_from(paint)
            .ok()
            .and_then(|paint| list.paints.get(paint))
        else {
            return Ok(());
        };
        let Some(space) = PaintSpace::new(&Transform(paint.transform), &Transform(*transform))
        else {
            return Ok(());
        };
        match paint.source {
            PaintSource::Pattern { tile, rect } => self.pattern(tile, rect, space),
            PaintSource::Image { image, scale, .. } => {
                let most = self.limits.max_pixels;
                let request = self
                    .image(image)
                    .and_then(|image| sizes::painted_image(&image, scale, &space, most));
                match request {
                    Some((request, _)) => self.requests.push(request),
                    None => Ok(()),
                }
            }
            PaintSource::Shape { .. } => self.shape(paint, &space),
            _ => Ok(()),
        }
    }

    /// Refuses a shape gradient over more pixels than a layer may have.
    fn shape(&mut self, paint: &Paint, space: &PaintSpace) -> Result<(), Error> {
        let most = self.limits.max_layer_pixels;
        if sizes::is_shape_small(self.list, &paint.source, space.to_device(), most) {
            return Ok(());
        }
        Err(Error::unsupported(
            "a shape gradient covers more pixels than the core draws".to_owned(),
        ))
    }

    fn pattern(
        &mut self,
        tile: Tile,
        [x, y, width, height]: Rect,
        space: PaintSpace,
    ) -> Result<(), Error> {
        let rect = Area {
            x,
            y,
            width,
            height,
        };
        let layout = Layout::new(&rect, space);
        // The managed backend skips a tile above the limit with a diagnostic, which the core cannot report, and draws a
        // smaller one in parts or reduced.
        LayerScan::new(self.limits).enter(layout.pixels())?;
        if !sizes::is_tile_small(&layout) {
            return Err(Error::unsupported(format!(
                "a pattern tile of {} x {} pixels is more than the core draws",
                layout.width, layout.height
            )));
        }
        let sub_list = match tile {
            Tile::SubList(sub_list) => sub_list,
            Tile::Image(image) => {
                return match self.image(image) {
                    Some(image) => self.requests.push(sizes::tile_image(&image, &layout)),
                    None => Ok(()),
                };
            }
        };
        // The tile is a surface of its own, with its own layers.
        let layers = core::mem::replace(&mut self.layers, LayerScan::new(self.limits));
        let live_pixels = core::mem::take(&mut self.live_pixels);
        let state = State::of_surface(layout.transform().0, layout.width, layout.height);
        self.deeper(sub_list, state)?;
        self.layers = layers;
        self.live_pixels = live_pixels;
        Ok(())
    }
}
/// What a call needs from its callbacks.
#[derive(Debug)]
pub struct Needs<'a> {
    images: Vec<ImageRequest>,
    outlines: Vec<u32>,
    degraded: Degraded,
    _charges: [Option<Charge<'a>>; 2],
}

impl Needs<'_> {
    /// Each (image, size) once, ordered by image, width and height.
    #[must_use]
    pub fn images(&self) -> &[ImageRequest] {
        &self.images
    }

    /// What the call draws differently because of a limit.
    #[must_use]
    pub const fn degraded(&self) -> Degraded {
        self.degraded
    }

    /// The IDs of the glyph outlines that are not in the list, each once in ascending order.
    #[must_use]
    pub fn outlines(&self) -> &[u32] {
        &self.outlines
    }
}

/// Walks what a call will execute on a target of `width` x `height` pixels; see the module comment.
///
/// # Errors
///
/// `PS_ERR_UNSUPPORTED` for layers beyond `max_layer_depth` or `max_layer_pixels`, for sub-lists beyond `max_layer_depth` and for more than [`MAX_WORK`] commands,
/// `PS_ERR_CANCELLED`, and `PS_ERR_LIMIT` or `PS_ERR_OUT_OF_MEMORY` when the memory for the requests cannot be had.
pub fn scan<'a>(
    list: &'a DisplayList,
    limits: &'a ResolvedLimits,
    budget: &'a Budget,
    cancel: Cancel<'a>,
    device: &Matrix,
    (width, height): (u32, u32),
    extent: Extent,
) -> Result<Needs<'a>, Error> {
    cancel.check()?;
    let requests_outlines = list.outlines.contains(&GlyphOutline::Requested);
    let mut walk = Walk {
        list,
        limits,
        cancel,
        layers: LayerScan::new(limits),
        live_pixels: 0,
        requests: Requests::new(budget),
        outlines: requests_outlines.then(|| Requests::new(budget)),
        work: 0,
        degraded: Degraded::none(),
        depth: 0,
    };
    let state = State::of_surface(*device, width, height);
    walk.stream(list.page_commands(), state, extent)?;
    let mut images = walk.requests;
    images.fold();
    let mut outlines = walk.outlines.unwrap_or_else(|| Requests::new(budget));
    outlines.fold();
    Ok(Needs {
        images: images.items,
        outlines: outlines.items,
        degraded: walk.degraded,
        _charges: [images.charge, outlines.charge],
    })
}
