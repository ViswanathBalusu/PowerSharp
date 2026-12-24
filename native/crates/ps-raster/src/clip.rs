//! The clip stack (FR-RAS-070 to FR-RAS-074, T26.05.05), with the pixels of the managed `ClipStack`.
//!
//! A clip is a box of pixels and, unless it is a rectangle on whole pixels, a [`Mask`] over that box. A mask holds the
//! product with the masks around it, so only the innermost counts, and a rectangle inside a mask shares it. Masks are built by
//! [`ClipStack::resolve`], which the first drawing that has pixels to change calls, so a clip that nothing is drawn in costs
//! no memory.

use ps_geom::bounds::{BoundsBuilder, Rect, path_bounds};
use ps_geom::flatten::flatten;
use ps_geom::glyph_transform::GlyphPlacement;
use ps_geom::matrix::Matrix;
use ps_geom::path::{Edge, Segment};

use crate::bands::{Crew, LIGHT};
use crate::budget::{Budget, BudgetError};
use crate::buffer::Buffer;
use crate::cancel::Cancel;
use crate::edges::PixelBox;
use crate::fill_rule::FillRule;
use crate::fixed::{FRACTION_BITS, ONE, to_fixed};
use crate::mask::{Mask, MaskBand};
use crate::sweep::{FillOptions, PathCoverage, RasterError};

/// What a mask is rasterized from.
#[derive(Debug)]
enum Outline<P> {
    /// A path and its transform to device space.
    Path(P, Matrix),
    /// The edges of glyphs in device space.
    Edges(Buffer<Edge>),
}

#[derive(Debug)]
struct Shape<P> {
    outline: Outline<P>,
    rule: FillRule,
    antialias: bool,
}

#[derive(Debug)]
struct Node<P> {
    pixels: PixelBox,
    /// The bounds of the shape in device space, cut to those around it.
    bounds: Rect,
    /// The clip whose mask is the coverage in the box: this one or one around it. `None` means full coverage.
    owner: Option<usize>,
    /// The owner of the clip around this one.
    outer: Option<usize>,
    shape: Option<Shape<P>>,
    mask: Option<Mask>,
}

/// The open clips of a surface. `P` gives the segments of a path each time it is cloned.
#[derive(Debug)]
pub struct ClipStack<'a, P> {
    budget: &'a Budget,
    surface: PixelBox,
    /// The bounds without a clip.
    whole: Rect,
    nodes: Buffer<Node<P>>,
}

/// The pixels of `bounds`, rounded outward and cut to `limit`.
fn box_of(bounds: &Rect, limit: &PixelBox) -> PixelBox {
    if limit.is_empty() || !bounds.is_finite() {
        return PixelBox::EMPTY;
    }
    let (x, y) = (f64::from(bounds.x), f64::from(bounds.y));
    let (right, bottom) = (x + f64::from(bounds.width), y + f64::from(bounds.height));
    PixelBox::from_edges([
        x.floor().max(f64::from(limit.left)),
        y.floor().max(f64::from(limit.top)),
        right.ceil().min(f64::from(limit.right)),
        bottom.ceil().min(f64::from(limit.bottom)),
    ])
}

/// The box of a path that is an axis-aligned rectangle on whole pixels after the transform; an empty one when it has no
/// area.
fn rectangle(path: impl IntoIterator<Item = Segment>, transform: &Matrix) -> Option<PixelBox> {
    let mut path = path.into_iter();
    let Some(Segment::MoveTo(start)) = path.next() else {
        return None;
    };
    let mut points = [start; 4];
    for point in points.iter_mut().skip(1) {
        let Some(Segment::LineTo(end)) = path.next() else {
            return None;
        };
        *point = end;
    }
    let mut rest = path.next();
    if let Some(Segment::LineTo(end)) = rest {
        if end != start {
            return None;
        }
        rest = path.next();
    }
    if rest == Some(Segment::Close) {
        rest = path.next();
    }
    if rest.is_some() {
        return None;
    }
    let is_identity = transform.is_identity();
    let [[x0, y0], [x1, y1], [x2, y2], [x3, y3]] = points.map(|point| {
        let device = if is_identity {
            point
        } else {
            transform.map(point)
        };
        device.map(|value| to_fixed(f64::from(value)))
    });
    let horizontal_first = y0 == y1 && x1 == x2 && y2 == y3 && x3 == x0;
    let vertical_first = x0 == x1 && y1 == y2 && x2 == x3 && y3 == y0;
    if !horizontal_first && !vertical_first {
        return None;
    }
    // Opposite corners.
    let (left, right) = (x0.min(x2), x0.max(x2));
    let (top, bottom) = (y0.min(y2), y0.max(y2));
    if i64::from(left | right | top | bottom) & (ONE - 1) != 0 {
        return None;
    }
    let pixels = PixelBox {
        left: left >> FRACTION_BITS,
        top: top >> FRACTION_BITS,
        right: right >> FRACTION_BITS,
        bottom: bottom >> FRACTION_BITS,
    };
    Some(if pixels.is_empty() {
        PixelBox::EMPTY
    } else {
        pixels
    })
}

impl<'a, P: Clone + IntoIterator<Item = Segment>> ClipStack<'a, P> {
    /// No clip on a surface of the given size.
    #[must_use]
    pub fn new(budget: &'a Budget, width: u32, height: u32) -> Self {
        let side = |length| i32::try_from(length).unwrap_or(i32::MAX);
        let (right, bottom) = (side(width), side(height));
        Self {
            budget,
            surface: PixelBox {
                left: 0,
                top: 0,
                right,
                bottom,
            },
            whole: Rect {
                x: 0.0,
                y: 0.0,
                width: right as f32,
                height: bottom as f32,
            },
            nodes: Buffer::new(),
        }
    }

    /// The stack for a surface of the given size that covers a part of this one from pixel (`x`, `y`) on. Its bounds are those of
    /// the innermost clip here, and its masks start again.
    #[must_use]
    pub fn inner(&self, x: i32, y: i32, width: u32, height: u32) -> Self {
        let mut inner = Self::new(self.budget, width, height);
        let bounds = self.bounds();
        inner.whole = if bounds.is_empty() {
            Rect::EMPTY
        } else {
            Rect {
                x: bounds.x - x as f32,
                y: bounds.y - y as f32,
                ..bounds
            }
            .intersect(&inner.whole)
        };
        inner
    }

    /// The number of open clips.
    #[must_use]
    pub fn depth(&self) -> usize {
        self.nodes.len()
    }

    /// The pixels that the clip leaves; what the mask excludes may be among them.
    #[must_use]
    pub fn pixels(&self) -> PixelBox {
        self.nodes.last().map_or(self.surface, |node| node.pixels)
    }

    /// The bounds of the clip in device space.
    #[must_use]
    pub fn bounds(&self) -> Rect {
        self.nodes.last().map_or(self.whole, |node| node.bounds)
    }

    /// Whether no pixel is left.
    #[must_use]
    pub fn is_empty(&self) -> bool {
        self.pixels().is_empty() || self.bounds().is_empty()
    }

    /// The mask of the innermost clip, which [`ClipStack::resolve`] builds; `None` when every pixel of the box has full
    /// coverage.
    #[must_use]
    pub fn mask(&self) -> Option<&Mask> {
        self.nodes.get(self.owner()?)?.mask.as_ref()
    }

    /// The masks in memory.
    #[must_use]
    pub fn mask_count(&self) -> usize {
        self.nodes.iter().filter(|node| node.mask.is_some()).count()
    }

    fn owner(&self) -> Option<usize> {
        self.nodes.last().and_then(|node| node.owner)
    }

    /// The pixels that a shape with the given bounds can reach: the bounds under the transform, widened by `pad` device
    /// pixels, cut to the clip and rounded outward. Empty when a number is not finite.
    #[must_use]
    pub fn reach(&self, bounds: &Rect, transform: &Matrix, pad: f64) -> PixelBox {
        let edges = bounds.transformed_edges(transform);
        if self.is_empty()
            || !transform.is_finite()
            || !bounds.is_finite()
            || !edges.iter().all(|edge| edge.is_finite())
        {
            return PixelBox::EMPTY;
        }
        let [left, top, right, bottom] = edges;
        let clip = self.bounds();
        let (x, y) = (f64::from(clip.x), f64::from(clip.y));
        let [left, top] = [(left, x), (top, y)].map(|(edge, clip)| (edge - pad).max(clip).max(0.0));
        let right = (right + pad)
            .min(x + f64::from(clip.width))
            .min(f64::from(self.surface.right));
        let bottom = (bottom + pad)
            .min(y + f64::from(clip.height))
            .min(f64::from(self.surface.bottom));
        if right <= left || bottom <= top {
            return PixelBox::EMPTY;
        }
        PixelBox::from_edges([left.floor(), top.floor(), right.ceil(), bottom.ceil()])
            .intersect(&self.pixels())
    }

    /// Opens a clip to a path.
    ///
    /// # Errors
    ///
    /// The refusal of the budget or the allocator; the stack is unchanged then.
    pub fn push_path(
        &mut self,
        path: P,
        transform: &Matrix,
        rule: FillRule,
        antialias: bool,
    ) -> Result<(), BudgetError> {
        let bounds = if transform.is_finite() {
            path_bounds(path.clone()).transformed(transform)
        } else {
            Rect::EMPTY
        };
        let bounds = if bounds.is_finite() {
            self.bounds().intersect(&bounds)
        } else {
            Rect::EMPTY
        };
        let rectangle = rectangle(path.clone(), transform);
        let shape = Shape {
            outline: Outline::Path(path, *transform),
            rule,
            antialias,
        };
        self.push(bounds, rectangle, Some(shape))
    }

    /// Opens a clip to the union of glyphs, given as their matrices from em units to the space that `transform` maps to
    /// device pixels and their outlines (FR-RAS-073). Glyphs that cannot be placed are left out.
    ///
    /// # Errors
    ///
    /// As [`ClipStack::push_path`].
    pub fn push_glyphs<S: IntoIterator<Item = Segment>>(
        &mut self,
        glyphs: impl IntoIterator<Item = (Matrix, S)>,
        transform: &Matrix,
    ) -> Result<(), BudgetError> {
        let budget = self.budget;
        let mut edges = Buffer::new();
        let mut builder = BoundsBuilder::new();
        let mut is_finite = true;
        let collect = || {
            for (glyph, outline) in glyphs {
                if let Some(placement) = GlyphPlacement::new(&glyph, transform) {
                    placement.device_edges(outline, |edge| {
                        is_finite &= edge.is_finite();
                        builder.add(edge.from);
                        builder.add(edge.to);
                        edges.push(budget, edge)
                    })?;
                }
            }
            Ok(())
        };
        let collected = if self.is_empty() { Ok(()) } else { collect() };
        let own = builder.rect();
        let bounds = if is_finite && own.is_finite() {
            self.bounds().intersect(&own)
        } else {
            Rect::EMPTY
        };
        if collected.is_err() {
            edges.release(budget);
            return collected;
        }
        let shape = Shape {
            outline: Outline::Edges(edges),
            rule: FillRule::NonZero,
            antialias: true,
        };
        self.push(bounds, None, Some(shape))
    }

    /// Narrows [`ClipStack::bounds`] to a box of pixels, and with them [`ClipStack::reach`] and the clips opened later;
    /// [`ClipStack::pixels`] stays as it is.
    ///
    /// # Errors
    ///
    /// As [`ClipStack::push_path`].
    pub fn narrow(&mut self, pixels: PixelBox) -> Result<(), BudgetError> {
        let bounds = Rect {
            x: pixels.left as f32,
            y: pixels.top as f32,
            width: pixels.width() as f32,
            height: pixels.height() as f32,
        };
        self.push(self.bounds().intersect(&bounds), Some(self.pixels()), None)
    }

    fn push(
        &mut self,
        bounds: Rect,
        rectangle: Option<PixelBox>,
        shape: Option<Shape<P>>,
    ) -> Result<(), BudgetError> {
        let around = self.pixels();
        let outer = self.owner();
        let mut node = Node {
            pixels: PixelBox::EMPTY,
            bounds,
            owner: None,
            outer,
            shape,
            mask: None,
        };
        if !bounds.is_empty() {
            match rectangle {
                Some(rectangle) => {
                    node.pixels = around.intersect(&rectangle);
                    node.owner = outer;
                }
                None => {
                    node.pixels = box_of(&bounds, &around);
                    node.owner = Some(self.nodes.len());
                }
            }
        }
        if node.pixels.is_empty() {
            node.owner = None;
        }
        if node.owner != Some(self.nodes.len()) {
            node.release_shape(self.budget);
        }
        self.nodes.push(self.budget, node)
    }

    /// Closes the innermost clip, which restores the one around it.
    pub fn pop(&mut self) {
        if let Some(node) = self.nodes.pop() {
            node.release(self.budget);
        }
    }

    /// Builds the masks that the innermost clip needs, in the buffers of `coverage`; whether the clip leaves a pixel. A clip
    /// whose shape covers no pixel, or has a coordinate that is not finite, is empty, and so are the clips in it.
    ///
    /// # Errors
    ///
    /// [`RasterError`].
    pub fn resolve(
        &mut self,
        coverage: &mut PathCoverage,
        antialias: bool,
        crew: &dyn Crew,
        cancel: Cancel<'_>,
    ) -> Result<bool, RasterError> {
        let Some(owner) = self.owner() else {
            return Ok(!self.is_empty());
        };
        for index in 0..=owner {
            let (outer, rest) = self.nodes.split_at_mut(index);
            let Some((node, inner)) = rest.split_first_mut() else {
                break;
            };
            if node.shape.is_none() || node.mask.is_some() {
                continue;
            }
            let outer = node
                .outer
                .and_then(|outer_index| outer.get(outer_index))
                .and_then(|node| node.mask.as_ref());
            if !node.build(outer, coverage, antialias, crew, (self.budget, cancel))? {
                for node in core::iter::once(node).chain(inner) {
                    node.pixels = PixelBox::EMPTY;
                    node.owner = None;
                    node.release_shape(self.budget);
                }
                return Ok(false);
            }
        }
        Ok(true)
    }
}

impl<P: Clone + IntoIterator<Item = Segment>> Node<P> {
    /// Builds the mask; whether it covers a pixel.
    fn build(
        &mut self,
        outer: Option<&Mask>,
        coverage: &mut PathCoverage,
        antialias: bool,
        crew: &dyn Crew,
        (budget, cancel): (&Budget, Cancel<'_>),
    ) -> Result<bool, RasterError> {
        let Some(shape) = &self.shape else {
            return Ok(true);
        };
        coverage.begin();
        match &shape.outline {
            Outline::Path(path, transform) => {
                flatten(path.clone(), transform, |edge| {
                    coverage.add_edge(edge, budget)
                })?;
            }
            Outline::Edges(edges) => edges
                .iter()
                .try_for_each(|edge| coverage.add_edge(*edge, budget))?,
        }
        let options = FillOptions {
            clip: self.pixels,
            rule: shape.rule,
            antialias: antialias && shape.antialias,
        };
        let mask = &mut self.mask;
        let kernels = crew.kernels();
        coverage.draw(
            &options,
            (budget, cancel),
            (crew, LIGHT),
            |rows| {
                let mask = mask.insert(Mask::new(options.clip, budget)?);
                Ok(Some(mask.bands_mut(rows.start).map(move |(band, mask)| {
                    (band.start..band.end.min(rows.end), mask)
                })))
            },
            |mask: &mut MaskBand<'_>, row, spans| mask.write(row, spans, outer, kernels),
        )?;
        Ok(self.mask.is_some())
    }
}

impl<P> Node<P> {
    fn release_shape(&mut self, budget: &Budget) {
        if let Some(Shape {
            outline: Outline::Edges(mut edges),
            ..
        }) = self.shape.take()
        {
            edges.release(budget);
        }
    }

    fn release(mut self, budget: &Budget) {
        self.release_shape(budget);
        if let Some(mask) = self.mask {
            mask.release(budget);
        }
    }
}

impl<P> Drop for ClipStack<'_, P> {
    fn drop(&mut self) {
        while let Some(node) = self.nodes.pop() {
            node.release(self.budget);
        }
        self.nodes.release(self.budget);
    }
}
