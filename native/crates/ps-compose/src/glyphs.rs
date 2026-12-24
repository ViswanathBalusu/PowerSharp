//! Glyph runs (spec 25 section 6.7, T26.06.04), as the managed `GlyphRunRenderer`.
//!
//! Each glyph is filled as a coverage of its own at its quantized place ([`GlyphPlacement`]), from the cache when it was drawn
//! before. A stroke follows after the fill: the outlines of the whole run at the same places, brought back to the space of
//! the command, are stroked there.

use ps_dl::{DisplayList, Glyph, GlyphOutline, Segments};
use ps_geom::bounds::{BoundsBuilder, path_bounds};
use ps_geom::glyph_transform::GlyphPlacement;
use ps_geom::matrix::Matrix;
use ps_geom::path::{Point, Segment};
use ps_geom::stroke::{StrokeError, stroke_tolerance};
use ps_raster::glyph_mask_cache::{GlyphKey, GlyphMask};
use ps_raster::hairline::reach;
use ps_raster::span::draw_span;
use ps_raster::{FillOptions, FillRule, PathCoverage, PixelBox, RasterError, Source, Span};

use crate::draw::{Canvas, Parts, parts};
use crate::executor::{ExecuteError, Execution, Executor, entry};
use crate::paint::Place;
use crate::stroke_cmd::{Closed, Pen};

/// The outline of a glyph in em units; no segments when it is missing.
fn outline_of<'a>(execution: &Execution<'a>, glyph: &Glyph) -> Segments<'a> {
    let list = execution.list;
    let segments = match entry(&list.outlines, glyph.outline) {
        Some(GlyphOutline::Embedded(path)) => Some(list.segments(path)),
        Some(GlyphOutline::Requested) => (execution.outlines)(glyph.outline),
        None => None,
    };
    segments.unwrap_or(Segments::new(&[], &[]))
}

fn glyphs_of(list: &DisplayList, run: u32) -> &[Glyph] {
    entry(&list.glyph_runs, run)
        .map(|run| run.glyphs.of(&list.glyphs))
        .unwrap_or_default()
}

/// A matrix in `f64`, so that the way to the device and back is rounded once.
#[derive(Debug, Clone, Copy)]
struct Precise([f64; 6]);

impl Precise {
    fn inverse_of(matrix: &Matrix) -> Option<Self> {
        let [a, b, c, d, e, f] = matrix.0.map(f64::from);
        let determinant = (a * d) - (b * c);
        // The sums turn a negative zero into a positive one.
        let inverse = [
            (d / determinant) + 0.0,
            (-b / determinant) + 0.0,
            (-c / determinant) + 0.0,
            (a / determinant) + 0.0,
            (((c * f) - (d * e)) / determinant) + 0.0,
            (((b * e) - (a * f)) / determinant) + 0.0,
        ];
        let is_finite = inverse.iter().all(|entry| entry.is_finite());
        (determinant != 0.0 && is_finite).then_some(Self(inverse))
    }

    /// The quantized matrix from em units to the device, followed by this one.
    fn after(&self, placement: &GlyphPlacement) -> Self {
        let [m11, m12, m21, m22, _, _] = placement.local_transform().0.map(f64::from);
        let origin =
            |pixel: i32, phase: u8| f64::from((f64::from(pixel) + (f64::from(phase) / 4.0)) as f32);
        let ([pixel_x, pixel_y], [phase_x, phase_y]) = (placement.pixel, placement.phase);
        let (x, y) = (origin(pixel_x, phase_x), origin(pixel_y, phase_y));
        let [n11, n12, n21, n22, nx, ny] = self.0;
        Self([
            (m11 * n11) + (m12 * n21),
            (m11 * n12) + (m12 * n22),
            (m21 * n11) + (m22 * n21),
            (m21 * n12) + (m22 * n22),
            (x * n11) + (y * n21) + nx,
            (x * n12) + (y * n22) + ny,
        ])
    }

    fn map(&self, point: Point) -> Point {
        let [x, y] = point.map(f64::from);
        let [m11, m12, m21, m22, dx, dy] = self.0;
        [
            ((x * m11) + (y * m21) + dx) as f32,
            ((x * m12) + (y * m22) + dy) as f32,
        ]
    }

    fn map_segment(&self, segment: Segment) -> Segment {
        match segment {
            Segment::MoveTo(end) => Segment::MoveTo(self.map(end)),
            Segment::LineTo(end) => Segment::LineTo(self.map(end)),
            Segment::QuadTo(p1, end) => Segment::QuadTo(self.map(p1), self.map(end)),
            Segment::CubicTo(p1, p2, end) => {
                Segment::CubicTo(self.map(p1), self.map(p2), self.map(end))
            }
            Segment::Close => Segment::Close,
        }
    }
}

fn is_finite(segment: &Segment) -> bool {
    let is_finite = |points: &[Point]| points.iter().flatten().all(|value| value.is_finite());
    match *segment {
        Segment::MoveTo(end) | Segment::LineTo(end) => is_finite(&[end]),
        Segment::QuadTo(p1, end) => is_finite(&[p1, end]),
        Segment::CubicTo(p1, p2, end) => is_finite(&[p1, p2, end]),
        Segment::Close => true,
    }
}

/// The outlines of the glyphs of a run at their places, in the space that `transform` maps to the device.
fn centreline<'a>(
    execution: Execution<'a>,
    glyphs: &'a [Glyph],
    transform: Matrix,
) -> Option<impl Iterator<Item = Segment> + Clone + 'a> {
    let inverse = Precise::inverse_of(&transform)?;
    let segments = glyphs.iter().flat_map(move |glyph| {
        let matrix = GlyphPlacement::new(&Matrix(glyph.transform), &transform)
            .map(|placement| inverse.after(&placement));
        matrix.into_iter().flat_map(move |matrix| {
            outline_of(&execution, glyph).map(move |segment| matrix.map_segment(segment))
        })
    });
    Some(Closed::new(segments))
}

/// The box of edges, rounded outward; `None` when there is no edge.
#[derive(Debug, Default)]
struct EdgeBox {
    bounds: BoundsBuilder,
    has_edges: bool,
}

impl EdgeBox {
    fn pixels(&self) -> Option<PixelBox> {
        let bounds = self.bounds.rect();
        let (x, y) = (f64::from(bounds.x), f64::from(bounds.y));
        let (right, bottom) = (x + f64::from(bounds.width), y + f64::from(bounds.height));
        // The casts saturate.
        self.has_edges.then(|| PixelBox {
            left: x.floor() as i32,
            top: y.floor() as i32,
            right: right.ceil() as i32,
            bottom: bottom.ceil() as i32,
        })
    }
}

/// The region of a drawing in the frame of a glyph.
fn local(region: &PixelBox, [x, y]: [i32; 2]) -> PixelBox {
    // The pixel is within 2^30, and a surface is smaller than that.
    PixelBox {
        left: region.left.saturating_sub(x),
        top: region.top.saturating_sub(y),
        right: region.right.saturating_sub(x),
        bottom: region.bottom.saturating_sub(y),
    }
}

/// Draws runs of coverage in the frame of a glyph.
struct GlyphRow<'c, 'a, 'b> {
    canvas: &'c mut Canvas<'a, 'b>,
    pixel: [i32; 2],
    source: Source<'c>,
}

impl GlyphRow<'_, '_, '_> {
    fn draw(&mut self, y: i32, spans: impl Iterator<Item = Span>) {
        let [pixel_x, pixel_y] = self.pixel;
        let y = y.saturating_add(pixel_y);
        let canvas = &mut *self.canvas;
        let kernels = canvas.crew.kernels();
        let Some(row) = u32::try_from(y).ok().and_then(|y| canvas.target.row_mut(y)) else {
            return;
        };
        for span in spans {
            let span = Span {
                x: span.x.saturating_add(pixel_x),
                ..span
            };
            draw_span(row, y, &span, canvas.clip.mask(), &self.source, kernels);
        }
    }

    /// Draws a mask; its runs of equal coverage are the spans that rasterizing gives.
    fn draw_mask(&mut self, mask: &GlyphMask) -> Result<(), RasterError> {
        let left = mask.pixels().map_or(0, |pixels| pixels.left);
        for (count, (y, row)) in (0_u32..).zip(mask.rows()) {
            self.canvas.cancel.check_row(count)?;
            let mut x = left;
            let runs = row.chunk_by(|a, b| a == b).map(|run| {
                let span = Span {
                    x,
                    length: u32::try_from(run.len()).unwrap_or(u32::MAX),
                    coverage: run.first().copied().unwrap_or_default(),
                };
                x = x.saturating_add_unsigned(span.length);
                span
            });
            self.draw(y, runs);
        }
        Ok(())
    }

    /// Rasterizes a glyph and draws it; the coverage goes into `mask` too when there is one.
    fn draw_coverage(
        &mut self,
        coverage: &mut PathCoverage,
        clip: PixelBox,
        mut mask: Option<&mut GlyphMask>,
    ) -> Result<(), RasterError> {
        let (budget, cancel) = (self.canvas.budget, self.canvas.cancel);
        let options = FillOptions {
            clip,
            rule: FillRule::NonZero,
            antialias: self.canvas.antialias,
        };
        coverage.spans(&options, budget, cancel, |y, spans| {
            if let Some(mask) = &mut mask {
                for span in spans {
                    mask.write(span.x, y, span.length, span.coverage);
                }
            }
            self.draw(y, spans.iter().copied());
            Ok(())
        })
    }
}

impl<'a> Executor<'a, '_, '_> {
    pub(crate) fn clip_glyphs(&mut self, run: u32) -> Result<(), ExecuteError> {
        let execution = self.execution;
        let glyphs = glyphs_of(execution.list, run)
            .iter()
            .map(|glyph| (Matrix(glyph.transform), outline_of(&execution, glyph)));
        Ok(self.clip.push_glyphs(glyphs, self.state.transform())?)
    }

    pub(crate) fn draw_glyphs(
        &mut self,
        run: u32,
        fill: Option<u32>,
        stroke: Option<(u32, u32)>,
    ) -> Result<(), ExecuteError> {
        let glyphs = glyphs_of(self.execution.list, run);
        if glyphs.is_empty() || self.clip.is_empty() || !self.state.transform().is_finite() {
            return Ok(());
        }
        if let Some(paint) = fill {
            self.fill_glyphs(glyphs, paint)?;
        }
        if let Some((stroke, paint)) = stroke {
            self.stroke_glyphs(glyphs, stroke, paint)?;
        }
        Ok(())
    }

    fn fill_glyphs(&mut self, glyphs: &'a [Glyph], paint: u32) -> Result<(), ExecuteError> {
        let Some(paint) = self.prepare(paint, Place::Surface)? else {
            return Ok(());
        };
        let Some(paint) = paint.bind(self.caches) else {
            return Ok(());
        };
        let execution = self.execution;
        let transform = *self.state.transform();
        let (budget, region) = (execution.budget, self.clip.pixels());
        let Parts {
            fill,
            masks,
            mut canvas,
            ..
        } = parts!(self);
        for glyph in glyphs {
            execution.cancel.check()?;
            let Some(placement) = GlyphPlacement::new(&Matrix(glyph.transform), &transform) else {
                continue;
            };
            let region = local(&region, placement.pixel);
            let key = GlyphKey::new(glyph.outline, &placement, execution.antialias);
            if let Some(mask) = masks.get(&key) {
                let Some(pixels) = mask.pixels() else {
                    continue;
                };
                // A glyph that the region cuts is rasterized again, because the edges are cut before they are rounded.
                if pixels.intersect(&region) == *pixels {
                    if !canvas.open()? {
                        return Ok(());
                    }
                    let mut row = GlyphRow {
                        canvas: &mut canvas,
                        pixel: placement.pixel,
                        source: paint.source(),
                    };
                    row.draw_mask(mask)?;
                    continue;
                }
            }
            fill.begin();
            let mut edges = EdgeBox::default();
            placement.local_edges(outline_of(&execution, glyph), |edge| {
                edges.has_edges = true;
                edges.bounds.add(edge.from);
                edges.bounds.add(edge.to);
                fill.add_edge(edge, budget)
            })?;
            if fill.has_non_finite() {
                continue;
            }
            let Some(pixels) = edges.pixels() else {
                masks.add(&key, GlyphMask::EMPTY, budget);
                continue;
            };
            let clip = pixels.intersect(&region);
            if clip.is_empty() {
                continue;
            }
            if !canvas.open()? {
                return Ok(());
            }
            let mut row = GlyphRow {
                canvas: &mut canvas,
                pixel: placement.pixel,
                source: paint.source(),
            };
            if clip != pixels || !masks.accepts(&pixels, budget) {
                row.draw_coverage(fill, clip, None)?;
                continue;
            }
            let mut mask = GlyphMask::new(pixels, budget)?;
            if let Err(error) = row.draw_coverage(fill, clip, Some(&mut mask)) {
                mask.release(budget);
                return Err(error.into());
            }
            masks.add(&key, mask, budget);
        }
        Ok(())
    }

    fn stroke_glyphs(
        &mut self,
        glyphs: &'a [Glyph],
        stroke: u32,
        paint: u32,
    ) -> Result<(), ExecuteError> {
        let (list, budget) = (self.execution.list, self.execution.budget);
        let transform = *self.state.transform();
        let Some(stroke) = entry(&list.strokes, stroke).filter(|stroke| stroke.width != 0.0) else {
            return Ok(());
        };
        let Some(tolerance) = stroke_tolerance(&transform) else {
            return Ok(());
        };
        let Some(path) = centreline(self.execution, glyphs, transform) else {
            return Ok(());
        };
        if path.clone().next().is_none() || !path.clone().all(|segment| is_finite(&segment)) {
            return Ok(());
        }
        let pen = Pen::new(stroke, &list.dashes);
        let pad = reach(pen.style.width, pen.style.miter_limit, &transform);
        let region = self.clip.reach(&path_bounds(path.clone()), &transform, pad);
        if region.is_empty() {
            return Ok(());
        }
        let Some(paint) = self.prepare(paint, Place::Surface)? else {
            return Ok(());
        };
        let (stroker, outline) = (&mut self.scratch.stroker, &mut self.scratch.outline);
        let dash = pen.dash.as_ref();
        match stroker.stroke(path, &pen.style, dash, tolerance, outline, budget) {
            Ok(()) => self.fill_outline(None, &transform, region, &paint),
            Err(StrokeError::TooLarge) => Ok(()),
            Err(StrokeError::Budget(error)) => Err(error.into()),
        }
    }
}
