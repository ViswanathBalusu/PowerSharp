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
//!   size of the image. A vector image without effects is drawn from its sub-list; one with effects has no intrinsic cap.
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

use ps_dl::{
    Command, Commands, DisplayList, Effect, GlyphOutline, Image, Matrix, PaintSource, Rect, Tile,
};
use ps_raster::{Budget, Charge};

use crate::cancel::Cancel;
use crate::error::Error;
use crate::limits::{self, LayerScan, ResolvedLimits};

/// The most commands one walk visits; the points of a clip path, and the glyphs of a run in a list
/// that does not embed every outline, count as an eighth of a command each.
pub const MAX_WORK: u64 = 1 << 22;
const TOLERANCE: f64 = 1e-3;
const DEFAULT_DPI: f64 = 96.0;
const POINTS_PER_INCH: f64 = 72.0;

/// An image at a size: one `get_image` call.
#[derive(Debug, Clone, Copy, PartialEq, Eq, PartialOrd, Ord)]
pub struct ImageRequest {
    /// The handle of the image record.
    pub image: u32,
    /// The target width in pixels, at least 1.
    pub width: u32,
    /// The target height in pixels, at least 1.
    pub height: u32,
}

/// What a call executes.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Extent {
    /// Every command of the page.
    Page,
    /// The layer that the `PushLayer` command at this index opens.
    Layer {
        /// The index of the command in the page stream.
        command: u32,
        /// Whether the page content before the layer is drawn too.
        backdrop: bool,
    },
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
        let [m11, m12, m21, m22, m31, m32] = matrix.map(f64::from);
        let (x_a, x_b) = (x * m11, (x + width) * m11);
        let (x_c, x_d) = (y * m21, (y + height) * m21);
        let (y_a, y_b) = (x * m12, (x + width) * m12);
        let (y_c, y_d) = (y * m22, (y + height) * m22);
        Self {
            left: x_a.min(x_b) + x_c.min(x_d) + m31,
            top: y_a.min(y_b) + y_c.min(y_d) + m32,
            right: x_a.max(x_b) + x_c.max(x_d) + m31,
            bottom: y_a.max(y_b) + y_c.max(y_d) + m32,
        }
    }
}

/// `first` followed by `second` (row vectors), in `f64` and rounded once, as the managed `PaintSpace.Compose`.
fn compose(first: &Matrix, second: &Matrix) -> Matrix {
    let [a11, a12, a21, a22, a31, a32] = first.map(f64::from);
    let [b11, b12, b21, b22, b31, b32] = second.map(f64::from);
    [
        a11 * b11 + a12 * b21,
        a11 * b12 + a12 * b22,
        a21 * b11 + a22 * b21,
        a21 * b12 + a22 * b22,
        a31 * b11 + a32 * b21 + b31,
        a31 * b12 + a32 * b22 + b32,
    ]
    .map(|value| value as f32)
}

/// Whether something drawn with the matrix covers an area.
fn is_drawable(matrix: &Matrix) -> bool {
    let [m11, m12, m21, m22, ..] = matrix.map(f64::from);
    let determinant = m11 * m22 - m12 * m21;
    matrix.iter().all(|value| value.is_finite()) && determinant != 0.0
}

/// The lengths of the images of the unit vectors.
fn edges(matrix: &Matrix) -> [f64; 2] {
    let [m11, m12, m21, m22, ..] = matrix.map(f64::from);
    [
        (m11 * m11 + m12 * m12).sqrt(),
        (m21 * m21 + m22 * m22).sqrt(),
    ]
}

/// One side of the target size of an image; the casts saturate.
fn side(edge: f64, visible: f64, intrinsic: u32) -> u32 {
    let wanted = ((edge - TOLERANCE).ceil() / visible.min(1.0) - TOLERANCE).ceil();
    let cap = if intrinsic == 0 {
        i32::MAX as u32
    } else {
        intrinsic
    };
    (wanted.max(1.0) as u32).min(cap)
}

/// The transform that draws the sub-list of a vector image into the unit square and on by `matrix`; the managed
/// `VectorImage.DestinationTransform`.
fn vector_transform(image: &Image, size: [f32; 2], source: &Rect, matrix: &Matrix) -> Matrix {
    let [crop_x, crop_y, crop_width, crop_height] = image.crop.map(f64::from);
    let [width, height] = size.map(f64::from);
    let [source_x, source_y, source_width, source_height] = source.map(f64::from);
    let (shown_width, shown_height) = (crop_width * width, crop_height * height);
    let scale_x = 1.0 / (source_width * shown_width);
    let scale_y = 1.0 / (source_height * shown_height);
    let x = -(crop_x * width + source_x * shown_width) * scale_x;
    let y = -(crop_y * height + source_y * shown_height) * scale_y;
    let [m11, m12, m21, m22, m31, m32] = matrix.map(f64::from);
    [
        scale_x * m11,
        scale_x * m12,
        scale_y * m21,
        scale_y * m22,
        x * m11 + y * m21 + m31,
        x * m12 + y * m22 + m32,
    ]
    .map(|value| value as f32)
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
        let (target, mut draws) = match extent {
            Extent::Page => (None, true),
            Extent::Layer { command, backdrop } => (Some(command), backdrop),
        };
        let mut target_depth = None;
        for (command, index) in commands.zip(0_u32..) {
            self.spend(1)?;
            if target == Some(index) {
                draws = true;
                target_depth = Some(scopes.len());
            }
            match command {
                Command::PushTransform(_)
                | Command::PushClip { .. }
                | Command::PushClipGlyphs(_)
                | Command::PushLayer(_)
                | Command::BeginTag(_)
                | Command::BeginArtifact(_)
                | Command::BeginElement(_) => {
                    let outside = state;
                    let layer = self.open(&command, &mut state, draws)?;
                    scopes.try_reserve(1).map_err(|_| {
                        Error::out_of_memory("could not allocate memory (open scopes)")
                    })?;
                    scopes.push(Scope { outside, layer });
                }
                Command::PopTransform
                | Command::PopClip
                | Command::PopLayer
                | Command::EndTag
                | Command::EndArtifact
                | Command::EndElement => {
                    // The decoder checked that scopes nest.
                    if let Some(scope) = scopes.pop() {
                        state = scope.outside;
                        if let Some(pixels) = scope.layer {
                            self.layers.leave();
                            self.live_pixels = self.live_pixels.saturating_sub(pixels);
                        }
                    }
                    if target_depth == Some(scopes.len()) {
                        return Ok(());
                    }
                }
                _ if draws && !state.clip.is_empty() => self.draw(&command, &state)?,
                _ => {}
            }
        }
        Ok(())
    }

    /// Opens a scope; the pixels when it is a layer that is drawn.
    fn open(
        &mut self,
        command: &Command,
        state: &mut State,
        draws: bool,
    ) -> Result<Option<u64>, Error> {
        match *command {
            Command::PushTransform(matrix) => {
                state.transform = compose(&matrix, &state.transform);
            }
            // An island without backdrop may ignore the clips around its layer, so they do not count there.
            Command::PushClip { path, .. } if draws => {
                let bounds = self.path_bounds(path, &state.transform)?;
                state.clip = state.clip.intersect(&bounds);
            }
            Command::PushClipGlyphs(run) if draws => self.glyph_run(run)?,
            Command::PushLayer(layer) if draws => return self.layer(layer, state).map(Some),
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
        let bounds = Box2::of_rect([left, top, right - left, bottom - top], transform);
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
        for effect in layer.effects.of(&list.effects) {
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
            } if opacity > 0.0 => self.draw_image(image, transform, source, state),
            Command::DrawList {
                sub_list,
                ref transform,
            } => {
                // The managed backend skips deeper sub-lists with a diagnostic, which the core cannot report.
                let level = self.depth.saturating_add(1);
                self.limits.check_sub_list_level(level)?;
                self.depth = level;
                let transform = compose(transform, &state.transform);
                self.sub_list(
                    sub_list,
                    State {
                        transform,
                        ..*state
                    },
                )?;
                self.depth = level.saturating_sub(1);
                Ok(())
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
        state: &State,
    ) -> Result<(), Error> {
        let Some(image) = self.image(index) else {
            return Ok(());
        };
        let device = compose(transform, &state.transform);
        let [_, _, source_width, source_height] = source.map(f64::from);
        if !is_drawable(&device) || source_width <= 0.0 || source_height <= 0.0 {
            return Ok(());
        }
        let bounds = Box2::of_rect([0.0, 0.0, 1.0, 1.0], &device).round_out();
        let clip = state.clip.intersect(&bounds);
        if clip.is_empty() {
            return Ok(());
        }
        if let (Some(vector), false) = (image.vector, image.has_effects) {
            let transform = vector_transform(&image, vector.size, source, &device);
            // A crop so small that its inverse leaves the range of `f32` shows nothing that could be placed.
            if !is_drawable(&transform) {
                return Ok(());
            }
            let state = State {
                transform,
                clip,
                ..*state
            };
            return self.sub_list(vector.sub_list, state);
        }
        self.request(&image, edges(&device), [source_width, source_height])
    }

    /// Requests an image for a destination of the given edge lengths that shows a part of it.
    fn request(
        &mut self,
        image: &Image,
        [edge_x, edge_y]: [f64; 2],
        [visible_x, visible_y]: [f64; 2],
    ) -> Result<(), Error> {
        let (cap_x, cap_y) = match image.vector {
            Some(_) => (0, 0),
            None => (image.width, image.height),
        };
        let width = side(edge_x, visible_x, cap_x);
        let height = side(edge_y, visible_y, cap_y);
        self.request_size(image, width, height)
    }

    fn request_size(&mut self, image: &Image, width: u32, height: u32) -> Result<(), Error> {
        let most = self.limits.max_pixels / u64::from(width.max(1));
        let most = u32::try_from(most).unwrap_or(u32::MAX).max(1);
        self.requests.push(ImageRequest {
            image: image.handle,
            width,
            height: height.min(most),
        })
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
        match paint.source {
            PaintSource::Pattern { tile, rect } => {
                let device = compose(&paint.transform, transform);
                if is_drawable(&device) {
                    self.pattern(tile, &rect, &device)?;
                }
            }
            PaintSource::Image { image, scale, .. } => {
                let device = compose(&paint.transform, transform);
                if let (true, Some(image)) = (is_drawable(&device), self.image(image)) {
                    let [natural_x, natural_y] = natural_size(&image);
                    let [scale_x, scale_y] = scale.map(f64::from);
                    let [edge_x, edge_y] = edges(&device);
                    let device = [edge_x * natural_x * scale_x, edge_y * natural_y * scale_y];
                    self.request(&image, device, [1.0, 1.0])?;
                }
            }
            _ => {}
        }
        Ok(())
    }

    fn pattern(&mut self, tile: Tile, rect: &Rect, device: &Matrix) -> Result<(), Error> {
        let [x, y, width, height] = rect.map(f64::from);
        let [edge_x, edge_y] = edges(device);
        // Rounded half up to at least 1 pixel; an `i32` holds a side in the managed backend.
        let extent = |length: f64| (length + 0.5).floor().clamp(1.0, f64::from(i32::MAX)) as u32;
        let (columns, rows) = (extent(width * edge_x), extent(height * edge_y));
        // The managed backend skips a tile above the limit with a diagnostic, which the core cannot report.
        LayerScan::new(self.limits).enter(u64::from(columns) * u64::from(rows))?;
        let sub_list = match tile {
            Tile::SubList(sub_list) => sub_list,
            Tile::Image(image) => {
                return match self.image(image) {
                    Some(image) => self.request_size(&image, columns, rows),
                    None => Ok(()),
                };
            }
        };
        let [m11, m12, m21, m22, ..] = *device;
        let aligned = m12 == 0.0 && m21 == 0.0;
        let axis = |origin: f64, length: f64, pixels: u32, flip: bool| {
            let scale = f64::from(pixels) / length;
            if flip {
                (-scale, f64::from(pixels) + origin * scale)
            } else {
                (scale, -(origin * scale))
            }
        };
        let (scale_x, move_x) = axis(x, width, columns, aligned && m11 < 0.0);
        let (scale_y, move_y) = axis(y, height, rows, aligned && m22 < 0.0);
        let transform = [scale_x, 0.0, 0.0, scale_y, move_x, move_y].map(|value| value as f32);
        // The tile is a surface of its own, with its own layers.
        let layers = core::mem::replace(&mut self.layers, LayerScan::new(self.limits));
        let live_pixels = core::mem::take(&mut self.live_pixels);
        self.sub_list(sub_list, State::of_surface(transform, columns, rows))?;
        self.layers = layers;
        self.live_pixels = live_pixels;
        Ok(())
    }
}

/// The size of an image in points: the pixels of its crop at its resolution, or the crop of a vector image.
fn natural_size(image: &Image) -> [f64; 2] {
    let [_, _, crop_width, crop_height] = image.crop.map(f64::from);
    if let Some(vector) = image.vector {
        let [width, height] = vector.size.map(f64::from);
        return [width * crop_width, height * crop_height];
    }
    let [dpi_x, dpi_y] = image.dpi.map(|dpi| {
        if dpi > 0.0 {
            f64::from(dpi)
        } else {
            DEFAULT_DPI
        }
    });
    [
        f64::from(image.width) * crop_width * POINTS_PER_INCH / dpi_x,
        f64::from(image.height) * crop_height * POINTS_PER_INCH / dpi_y,
    ]
}

/// What a call needs from its callbacks.
#[derive(Debug)]
pub struct Needs<'a> {
    images: Vec<ImageRequest>,
    outlines: Vec<u32>,
    _charges: [Option<Charge<'a>>; 2],
}

impl Needs<'_> {
    /// Each (image, size) once, ordered by image, width and height.
    #[must_use]
    pub fn images(&self) -> &[ImageRequest] {
        &self.images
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
        _charges: [images.charge, outlines.charge],
    })
}
