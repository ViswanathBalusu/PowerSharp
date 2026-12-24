//! Strokes (spec 25 section 6.2, T26.06.02), as the managed `StrokeRasterizer`: the outline of the stroke in the space of the
//! command is filled with the non-zero rule. A hairline has its outline in device space.

use ps_dl::{Stroke, StrokeCap, StrokeJoin};
use ps_geom::bounds::{Rect, path_bounds};
use ps_geom::dash::DashPattern;
use ps_geom::dash_clip::DashClip;
use ps_geom::flatten::flatten;
use ps_geom::matrix::Matrix;
use ps_geom::path::Segment;
use ps_geom::stroke::{
    DashStyle, Hairline, LineCap, LineJoin, StrokeError, StrokeStyle, stroke_tolerance,
};
use ps_geom::stroke_cache::StrokeKey;
use ps_raster::hairline::{reach, thin_width};
use ps_raster::{FillOptions, FillRule, PixelBox};

use crate::draw::{Parts, parts};
use crate::executor::{ExecuteError, Executor, entry};
use crate::paint::{Place, Prepared};

/// A stroke of the list.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Pen<'a> {
    pub(crate) style: StrokeStyle,
    pub(crate) dash: Option<DashStyle<'a>>,
}

impl<'a> Pen<'a> {
    pub(crate) fn new(stroke: &Stroke, dashes: &'a [f32]) -> Self {
        let pattern = DashPattern::new(stroke.dashes.of(dashes), stroke.dash_offset);
        Self {
            style: StrokeStyle {
                width: stroke.width,
                join: match stroke.join {
                    StrokeJoin::Miter => LineJoin::Miter,
                    StrokeJoin::Round => LineJoin::Round,
                    StrokeJoin::Bevel => LineJoin::Bevel,
                },
                cap: match stroke.cap {
                    StrokeCap::Flat => LineCap::Flat,
                    StrokeCap::Square => LineCap::Square,
                    StrokeCap::Round => LineCap::Round,
                },
                miter_limit: stroke.miter_limit,
            },
            dash: pattern.map(|pattern| DashStyle {
                pattern,
                caps_on_dashes: stroke.caps_on_dashes,
                clip: None,
            }),
        }
    }
}

/// A rectangle with each side moved outward, in the order of the managed `RectangleF.Inflate`.
fn inflate(rect: &Rect, by: f32) -> Rect {
    Rect {
        x: rect.x - by,
        y: rect.y - by,
        width: rect.width + by + by,
        height: rect.height + by + by,
    }
}

/// Whether dashes were left out of an outline; `None` for one beyond the range of `f32`, which is not drawn, as in the managed
/// backend.
fn outlined(result: Result<bool, StrokeError>) -> Result<Option<bool>, ExecuteError> {
    match result {
        Ok(has_left_out) => Ok(Some(has_left_out)),
        Err(StrokeError::TooLarge) => Ok(None),
        Err(StrokeError::Budget(error)) => Err(error.into()),
    }
}

impl Executor<'_, '_, '_> {
    pub(crate) fn stroke(
        &mut self,
        path_index: u32,
        stroke_index: u32,
        paint: u32,
    ) -> Result<(), ExecuteError> {
        let (list, budget) = (self.execution.list, self.execution.budget);
        let (Some(path), Some(stroke)) = (
            entry(&list.paths, path_index),
            entry(&list.strokes, stroke_index),
        ) else {
            return Ok(());
        };
        let path = list.segments(path);
        let transform = *self.state.transform();
        let Some(tolerance) = stroke_tolerance(&transform) else {
            return Ok(());
        };
        let mut pen = Pen::new(stroke, &list.dashes);
        let is_hairline = pen.style.width == 0.0;
        let thin = if is_hairline {
            None
        } else {
            thin_width(pen.style.width, &transform)
        };
        pen.style.width = thin.unwrap_or(pen.style.width);
        let bounds = path_bounds(path);
        let pad = reach(pen.style.width, pen.style.miter_limit, &transform);
        let region = self.clip.reach(&bounds, &transform, pad);
        if region.is_empty() || path.clone().next().is_none() {
            return Ok(());
        }
        let place = Place::Box(inflate(&bounds, stroke.width / 2.0));
        let Some(paint) = self.prepare(paint, place)? else {
            return Ok(());
        };
        if let Some(dash) = &mut pen.dash {
            // Only a hairline is outlined in device space; the band is one pixel wide.
            let reach = if is_hairline {
                0.5 * f64::from(pen.style.miter_limit.max(1.5))
            } else {
                0.0
            };
            let pixels = [region.left, region.top, region.right, region.bottom];
            dash.clip = DashClip::of_pixels(pixels, reach, &transform);
        }
        let outline = &mut self.scratch.outline;
        if is_hairline {
            let hairline = Hairline {
                transform,
                miter_limit: pen.style.miter_limit,
                dash: pen.dash.as_ref(),
                tolerance,
            };
            let stroker = &mut self.scratch.stroker;
            if outlined(stroker.hairline(path, &hairline, outline, budget))?.is_none() {
                return Ok(());
            }
            return self.fill_outline(None, &Matrix::IDENTITY, region, &paint);
        }
        // The style of a thin stroke follows from the transform, which the key has too, but it is not that of the index.
        let key = StrokeKey::new(path_index, stroke_index, &transform);
        let is_known = thin.is_none() && self.caches.strokes.get(&key).is_some();
        if !is_known {
            let stroker = &mut self.scratch.stroker;
            let dash = pen.dash.as_ref();
            let result = stroker.stroke(path, &pen.style, dash, tolerance, outline, budget);
            let Some(has_left_out) = outlined(result)? else {
                return Ok(());
            };
            // An outline without the dashes outside the clip does not hold for another place of the page.
            if thin.is_none() && !has_left_out {
                self.caches.strokes.add(&key, outline, budget);
            }
        }
        self.fill_outline(is_known.then_some(&key), &transform, region, &paint)
    }

    /// Fills the outline with a key in the cache, or else that of the scratch.
    pub(crate) fn fill_outline(
        &mut self,
        key: Option<&StrokeKey>,
        transform: &Matrix,
        region: PixelBox,
        paint: &Prepared<'_>,
    ) -> Result<(), ExecuteError> {
        let budget = self.execution.budget;
        let fill = &mut self.scratch.fill;
        fill.begin();
        let known = key.and_then(|key| self.caches.strokes.get(key));
        let outline = known.unwrap_or(&self.scratch.outline);
        let segments = outline.segments();
        flatten(segments, transform, |edge| fill.add_edge(edge, budget))?;
        let Some(paint) = paint.bind(self.caches) else {
            return Ok(());
        };
        let options = FillOptions {
            clip: region,
            rule: FillRule::NonZero,
            antialias: self.execution.antialias,
        };
        let Parts {
            fill, mut canvas, ..
        } = parts!(self);
        Ok(canvas.fill(fill, &options, &paint.source())?)
    }
}

/// Closes every subpath, as the contour of a glyph is closed.
#[derive(Debug, Clone)]
pub(crate) struct Closed<I> {
    segments: I,
    /// The start of the next subpath, which waits for the end of this one.
    next: Option<Segment>,
    is_open: bool,
}

impl<I> Closed<I> {
    pub(crate) const fn new(segments: I) -> Self {
        Self {
            segments,
            next: None,
            is_open: false,
        }
    }
}

impl<I: Iterator<Item = Segment>> Iterator for Closed<I> {
    type Item = Segment;

    fn next(&mut self) -> Option<Segment> {
        let segment = self.next.take().or_else(|| self.segments.next());
        match segment {
            Some(Segment::MoveTo(_)) | None if self.is_open => {
                self.next = segment;
                self.is_open = false;
                Some(Segment::Close)
            }
            _ => {
                self.is_open = !matches!(segment, Some(Segment::Close) | None);
                segment
            }
        }
    }
}
