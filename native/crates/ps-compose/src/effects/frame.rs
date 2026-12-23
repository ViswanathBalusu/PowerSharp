//! The geometry of the effects: the frame of the content in device space and the transform of a shadow or a reflection, as the
//! managed `EffectFrame`, `EffectTransform`, `Sampler16` and `EffectBounds`, in `f64`.

use ps_dl::{Alignment, Effect};
use ps_geom::bounds::Rect;
use ps_geom::math::{sin_cos, tan};
use ps_geom::matrix::Matrix;
use ps_raster::{PixelBox, Plane};

/// A linear map: x' = a x + b y, y' = c x + d y.
#[derive(Debug, Clone, Copy, PartialEq)]
pub(crate) struct Linear {
    pub(crate) a: f64,
    pub(crate) b: f64,
    pub(crate) c: f64,
    pub(crate) d: f64,
}

impl Linear {
    fn determinant(&self) -> f64 {
        (self.a * self.d) - (self.b * self.c)
    }

    fn times(&self, other: &Self) -> Self {
        Self {
            a: (self.a * other.a) + (self.b * other.c),
            b: (self.a * other.b) + (self.b * other.d),
            c: (self.c * other.a) + (self.d * other.c),
            d: (self.c * other.b) + (self.d * other.d),
        }
    }

    fn inverse(&self) -> Option<Self> {
        let determinant = self.determinant();
        if !determinant.is_finite() || determinant == 0.0 {
            return None;
        }
        let inverse = Self {
            a: self.d / determinant,
            b: -self.b / determinant,
            c: -self.c / determinant,
            d: self.a / determinant,
        };
        let is_finite = inverse.a.is_finite()
            && inverse.b.is_finite()
            && inverse.c.is_finite()
            && inverse.d.is_finite();
        is_finite.then_some(inverse)
    }

    fn apply(&self, [x, y]: [f64; 2]) -> [f64; 2] {
        [(self.a * x) + (self.b * y), (self.c * x) + (self.d * y)]
    }
}

/// The place of an alignment in the unit square.
fn unit(alignment: Alignment) -> [f64; 2] {
    let x = match alignment {
        Alignment::TopLeft | Alignment::Left | Alignment::BottomLeft => 0.0,
        Alignment::Top | Alignment::Center | Alignment::Bottom => 0.5,
        Alignment::TopRight | Alignment::Right | Alignment::BottomRight => 1.0,
    };
    let y = match alignment {
        Alignment::TopLeft | Alignment::Top | Alignment::TopRight => 0.0,
        Alignment::Left | Alignment::Center | Alignment::Right => 0.5,
        Alignment::BottomLeft | Alignment::Bottom | Alignment::BottomRight => 1.0,
    };
    [x, y]
}

/// The smaller number, NaN when one is.
fn least(a: f64, b: f64) -> f64 {
    if a.is_nan() || b.is_nan() {
        f64::NAN
    } else {
        a.min(b)
    }
}

/// The larger number, NaN when one is.
fn most(a: f64, b: f64) -> f64 {
    if a.is_nan() || b.is_nan() {
        f64::NAN
    } else {
        a.max(b)
    }
}

/// The box around two boxes.
fn united(a: [f64; 4], b: [f64; 4]) -> [f64; 4] {
    let ([left, top, right, bottom], [other_left, other_top, other_right, other_bottom]) = (a, b);
    [
        least(left, other_left),
        least(top, other_top),
        most(right, other_right),
        most(bottom, other_bottom),
    ]
}

/// The box of the points of `corners`, as left, top, right and bottom.
fn hull(corners: [[f64; 2]; 4]) -> [f64; 4] {
    let start = [
        f64::INFINITY,
        f64::INFINITY,
        f64::NEG_INFINITY,
        f64::NEG_INFINITY,
    ];
    corners
        .iter()
        .fold(start, |hull, &[x, y]| united(hull, [x, y, x, y]))
}

/// The corners of a box: the top ones first, left before right.
const fn corners([left, top, right, bottom]: [f64; 4]) -> [[f64; 2]; 4] {
    [[left, top], [right, top], [left, bottom], [right, bottom]]
}

fn edges(pixels: &PixelBox) -> [f64; 4] {
    [pixels.left, pixels.top, pixels.right, pixels.bottom].map(f64::from)
}

/// The pixels of a box, rounded outward and cut to `clip`; empty when a number is NaN.
fn round_out([left, top, right, bottom]: [f64; 4], clip: &PixelBox) -> PixelBox {
    if clip.is_empty() || left.is_nan() || top.is_nan() || right.is_nan() || bottom.is_nan() {
        return PixelBox::EMPTY;
    }
    let [clip_left, clip_top, clip_right, clip_bottom] = edges(clip);
    let (left, top) = (left.max(clip_left), top.max(clip_top));
    let (right, bottom) = (right.min(clip_right), bottom.min(clip_bottom));
    if left < right && top < bottom {
        PixelBox::from_edges([left.floor(), top.floor(), right.ceil(), bottom.ceil()])
    } else {
        PixelBox::EMPTY
    }
}

/// Where the content of a layer is on the surface around it.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Frame {
    corner: [f64; 2],
    across: [f64; 2],
    down: [f64; 2],
    transform: Matrix,
    origin: [f64; 2],
    linear: Linear,
}

impl Frame {
    /// The frame of the hint of the layer, or of the pixels of the content that are not transparent. `None` when there are none.
    /// `transform` leads to the pixels of the layer, whose first one is at `origin`.
    pub(crate) fn new(
        hint: Option<Rect>,
        content: &Plane<'_, [u8; 4]>,
        transform: &Matrix,
        origin: [i32; 2],
    ) -> Option<Self> {
        let pixels = visible_box(content)?;
        let [m11, m12, m21, m22, dx, dy] = transform.0.map(f64::from);
        let origin = origin.map(f64::from);
        let [origin_x, origin_y] = origin;
        let (corner, across, down) = match hint {
            Some(hint) => {
                let (x, y) = (f64::from(hint.x), f64::from(hint.y));
                let (width, height) = (f64::from(hint.width), f64::from(hint.height));
                (
                    [
                        (x * m11) + (y * m21) + dx + origin_x,
                        (x * m12) + (y * m22) + dy + origin_y,
                    ],
                    [width * m11, width * m12],
                    [height * m21, height * m22],
                )
            }
            None => (
                [f64::from(pixels.left), f64::from(pixels.top)],
                [pixels.width() as f64, 0.0],
                [0.0, pixels.height() as f64],
            ),
        };
        Some(Self {
            corner,
            across,
            down,
            transform: *transform,
            origin,
            linear: Linear {
                a: m11,
                b: m21,
                c: m12,
                d: m22,
            },
        })
    }

    fn point(&self, [u, v]: [f64; 2]) -> [f64; 2] {
        let ([x, y], [across_x, across_y], [down_x, down_y]) =
            (self.corner, self.across, self.down);
        [
            x + (u * across_x) + (v * down_x),
            y + (u * across_y) + (v * down_y),
        ]
    }

    pub(crate) fn corners(&self) -> [[f64; 2]; 4] {
        corners([0.0, 0.0, 1.0, 1.0]).map(|corner| self.point(corner))
    }

    pub(crate) fn vector(&self, vector: [f64; 2]) -> [f64; 2] {
        self.linear.apply(vector)
    }

    /// An offset by a distance in a direction.
    pub(crate) fn offset(&self, distance: f32, direction: f32) -> [f64; 2] {
        let (sine, cosine) = sin_cos(f64::from(direction));
        let distance = f64::from(distance);
        self.vector([distance * cosine, distance * sine])
    }

    /// The unit vector of a direction.
    pub(crate) fn direction(&self, radians: f32) -> [f64; 2] {
        let (sine, cosine) = sin_cos(f64::from(radians));
        let [x, y] = self.vector([cosine, sine]);
        let length = ((x * x) + (y * y)).sqrt();
        if length > 0.0 && length.is_finite() {
            [x / length, y / length]
        } else {
            [cosine, sine]
        }
    }

    /// The pixels of a rectangle in the space of the layer.
    pub(crate) fn pixels(&self, rect: &Rect, clip: &PixelBox) -> PixelBox {
        let (left, top) = (f64::from(rect.x), f64::from(rect.y));
        let sides = [
            left,
            top,
            left + f64::from(rect.width),
            top + f64::from(rect.height),
        ];
        let [m11, m12, m21, m22, dx, dy] = self.transform.0.map(f64::from);
        let [origin_x, origin_y] = self.origin;
        let device = corners(sides).map(|[x, y]| {
            [
                (x * m11) + (y * m21) + dx + origin_x,
                (x * m12) + (y * m22) + dy + origin_y,
            ]
        });
        round_out(hull(device), clip)
    }

    /// The scale and the skew of an effect as a map of device space, and its inverse. `None` when it has none.
    fn device(&self, scale: [f32; 2], skew: [f32; 2]) -> Option<[Linear; 2]> {
        let ([scale_x, scale_y], [skew_x, skew_y]) = (scale.map(f64::from), skew.map(f64::from));
        let effect = Linear {
            a: scale_x,
            b: tan(skew_x) * scale_y,
            c: tan(skew_y) * scale_x,
            d: scale_y,
        };
        let inverse = self.linear.inverse()?;
        let forward = self.linear.times(&effect).times(&inverse);
        let backward = forward.inverse()?;
        (effect.determinant().abs() >= 1e-9).then_some([forward, backward])
    }
}

/// The box of the pixels that are not transparent.
fn visible_box(content: &Plane<'_, [u8; 4]>) -> Option<PixelBox> {
    let mut result = PixelBox::EMPTY;
    for (y, row) in content.rows() {
        let is_visible = |pixel: &[u8; 4]| {
            let [.., alpha] = pixel;
            *alpha != 0
        };
        let first = row.iter().position(is_visible);
        let last = row.iter().rposition(is_visible);
        if let (Some(first), Some(last)) = (first, last) {
            let column = |x: usize| {
                let x = i32::try_from(x).unwrap_or(i32::MAX);
                content.pixels().left.saturating_add(x)
            };
            result = result.union(&PixelBox {
                left: column(first),
                top: y,
                right: column(last).saturating_add(1),
                bottom: y.saturating_add(1),
            });
        }
    }
    (!result.is_empty()).then_some(result)
}

/// How a shadow or a reflection is placed.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Placement {
    pub(crate) scale: [f32; 2],
    pub(crate) skew: [f32; 2],
    pub(crate) alignment: Alignment,
    pub(crate) distance: f32,
    pub(crate) direction: f32,
}

/// The transform of a shadow or a reflection in device space.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Projection {
    pub(crate) anchor: [f64; 2],
    pub(crate) forward: Linear,
    backward: Linear,
    offset: [f64; 2],
}

impl Projection {
    /// `None` when the effect draws nothing.
    pub(crate) fn new(frame: &Frame, placement: &Placement) -> Option<Self> {
        let [forward, backward] = frame.device(placement.scale, placement.skew)?;
        let anchor = frame.point(unit(placement.alignment));
        let offset = frame.offset(placement.distance, placement.direction);
        let is_finite = anchor.iter().chain(&offset).all(|value| value.is_finite());
        is_finite.then_some(Self {
            anchor,
            forward,
            backward,
            offset,
        })
    }

    /// The pixels that sampling the pixels of `source` can reach.
    pub(crate) fn reach(&self, source: &PixelBox, clip: &PixelBox) -> PixelBox {
        let [left, top, right, bottom] = edges(source);
        let ([anchor_x, anchor_y], [offset_x, offset_y]) = (self.anchor, self.offset);
        let device = corners([left - 0.5, top - 0.5, right + 0.5, bottom + 0.5]).map(|[x, y]| {
            let [x, y] = self.forward.apply([x - anchor_x, y - anchor_y]);
            [anchor_x + x + offset_x, anchor_y + y + offset_y]
        });
        let [left, top, right, bottom] = hull(device);
        if clip.is_empty() || left.is_nan() || top.is_nan() || right.is_nan() || bottom.is_nan() {
            return PixelBox::EMPTY;
        }
        let [clip_left, clip_top, clip_right, clip_bottom] = edges(clip);
        // A pixel shows the effect when its center is inside.
        PixelBox::from_edges([
            (left.max(clip_left - 1.0) + 0.5).floor().max(clip_left),
            (top.max(clip_top - 1.0) + 0.5).floor().max(clip_top),
            (right.min(clip_right + 1.0) - 0.5).ceil().min(clip_right),
            (bottom.min(clip_bottom + 1.0) - 0.5)
                .ceil()
                .min(clip_bottom),
        ])
    }

    /// The point of the content that the center of a pixel shows.
    pub(crate) fn source(&self, x: i32, y: i32) -> [f64; 2] {
        let ([anchor_x, anchor_y], [offset_x, offset_y]) = (self.anchor, self.offset);
        let (x, y) = (f64::from(x) + 0.5, f64::from(y) + 0.5);
        let [x, y] = self
            .backward
            .apply([x - anchor_x - offset_x, y - anchor_y - offset_y]);
        [anchor_x + x, anchor_y + y]
    }
}

const WEIGHT_ONE: u32 = 65_536;

/// Samples a plane between its pixels, transparent outside.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Sampler<'s, 'a, const N: usize>(pub(crate) &'s Plane<'a, [u16; N]>);

impl<const N: usize> Sampler<'_, '_, N> {
    /// `None` when no pixel of the plane is near the point.
    pub(crate) fn sample(&self, [x, y]: [f64; 2]) -> Option<[u16; N]> {
        let pixels = self.0.pixels();
        let (left, top) = (f64::from(pixels.left), f64::from(pixels.top));
        let (u, v) = (x - left - 0.5, y - top - 0.5);
        let is_near =
            u > -1.0 && u < pixels.width() as f64 && v > -1.0 && v < pixels.height() as f64;
        if !is_near {
            return None;
        }
        let split = |value: f64, start: i32| {
            let whole = value.floor();
            let weight = (((value - whole) * f64::from(WEIGHT_ONE)) + 0.5) as u32;
            let index = start.saturating_add(whole as i32);
            if weight == WEIGHT_ONE {
                (index.saturating_add(1), 0)
            } else {
                (index, weight)
            }
        };
        let (x, weight_x) = split(u, pixels.left);
        let (y, weight_y) = split(v, pixels.top);
        let taps = |y: i32| {
            let row = self.0.cut(y, x, x.saturating_add(2));
            match *row {
                [first, second, ..] => [first, second],
                [only] if x < pixels.left => [[0; N], only],
                [only] => [only, [0; N]],
                [] => [[0; N]; 2],
            }
        };
        let mix = |[first, second]: [[u16; N]; 2]| {
            let mut mixed = [0_u32; N];
            for (value, (&first, &second)) in mixed.iter_mut().zip(first.iter().zip(&second)) {
                *value = (u32::from(first) * (WEIGHT_ONE - weight_x))
                    .wrapping_add(u32::from(second) * weight_x);
            }
            mixed
        };
        let (upper, lower) = (mix(taps(y)), mix(taps(y.saturating_add(1))));
        let mut result = [0_u16; N];
        for (value, (&upper, &lower)) in result.iter_mut().zip(upper.iter().zip(&lower)) {
            let sum = (u64::from(upper) * u64::from(WEIGHT_ONE - weight_y))
                + (u64::from(lower) * u64::from(weight_y))
                + (1 << 31);
            *value = (sum >> 32) as u16;
        }
        Some(result)
    }
}

fn grown([left, top, right, bottom]: [f64; 4], amount: f64) -> [f64; 4] {
    [left - amount, top - amount, right + amount, bottom + amount]
}

/// The bounds of the output of an effect, whose content has the bounds `content`.
fn output(content: [f64; 4], effect: &Effect) -> [f64; 4] {
    let (scale, skew, alignment, distance, direction, blur) = match *effect {
        Effect::OuterShadow {
            scale,
            skew,
            alignment,
            distance,
            direction,
            blur_radius,
            ..
        }
        | Effect::Reflection {
            scale,
            skew,
            alignment,
            distance,
            direction,
            blur_radius,
            ..
        } => (scale, skew, alignment, distance, direction, blur_radius),
        Effect::Glow { radius, .. } => return grown(content, f64::from(radius)),
        Effect::Blur { radius, grow: true } => return grown(content, 1.5 * f64::from(radius)),
        Effect::Blur { .. }
        | Effect::SoftEdge { .. }
        | Effect::InnerShadow { .. }
        | Effect::FillOverlay { .. } => return content,
    };
    let [left, top, right, bottom] = content;
    let anchor = |start: f64, end: f64, unit: f64| {
        if unit == 0.0 {
            start
        } else if unit == 1.0 {
            end
        } else {
            start + ((end - start) / 2.0)
        }
    };
    let [u, v] = unit(alignment);
    let (anchor_x, anchor_y) = (anchor(left, right, u), anchor(top, bottom, v));
    let ([scale_x, scale_y], [skew_x, skew_y]) = (scale.map(f64::from), skew.map(f64::from));
    let (tan_x, tan_y) = (tan(skew_x), tan(skew_y));
    let (sine, cosine) = sin_cos(f64::from(direction));
    let distance = f64::from(distance);
    let (offset_x, offset_y) = (distance * cosine, distance * sine);
    let mapped = corners(content).map(|[x, y]| {
        let (x, y) = ((x - anchor_x) * scale_x, (y - anchor_y) * scale_y);
        [
            anchor_x + (x + (tan_x * y)) + offset_x,
            anchor_y + (y + (tan_y * x)) + offset_y,
        ]
    });
    grown(hull(mapped), 1.5 * f64::from(blur))
}

/// The bounds of the content and of what its effects add.
pub(crate) fn effect_bounds(hint: &Rect, effects: &[Effect]) -> Rect {
    if !hint.is_finite() {
        return *hint;
    }
    let (x, y) = (f64::from(hint.x), f64::from(hint.y));
    let (right, bottom) = (x + f64::from(hint.width), y + f64::from(hint.height));
    let content = [x.min(right), y.min(bottom), x.max(right), y.max(bottom)];
    let [left, top, right, bottom] = effects.iter().fold(content, |bounds, effect| {
        united(bounds, output(content, effect))
    });
    Rect {
        x: left as f32,
        y: top as f32,
        width: (right - left) as f32,
        height: (bottom - top) as f32,
    }
}
