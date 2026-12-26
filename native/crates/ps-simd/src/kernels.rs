//! The kernels that have a version for each instruction set (FR-NAT-150).
//!
//! The functions of [`crate::scalar`] define the result. Every other version gives the same bytes for every input: integer
//! arithmetic, or the `f32` operations of the scalar version lane by lane in its order (FR-NAT-151). A kernel works on whole
//! slices and stops at the end of the shortest one.
//!
//! Coverage has no kernel of its own: the sweep of a row gives runs of equal coverage and not one sum per pixel, so there is no
//! row of sums to convert.

use crate::Level;

/// A premultiplied pixel: red, green, blue, alpha.
pub type Pixel = [u8; 4];

/// The entries of the color table of a gradient.
pub const TABLE_SIZE: usize = 1024;

/// What a gradient does outside its stops.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Extend {
    /// The color of the nearest end.
    Pad,
    /// The stops again.
    Repeat,
    /// The stops in the opposite order, then again.
    Reflect,
}

impl Extend {
    /// The place among the stops, 0 to 1. An infinite parameter goes to its end, and NaN to 0.
    #[must_use]
    pub fn map(self, t: f32) -> f32 {
        crate::scalar::extend(self, t)
    }
}

/// A row of a linear gradient.
#[derive(Debug, Clone, Copy)]
pub struct LinearRow<'a> {
    /// The transform from device pixels to the space of the gradient: m11, m12, m21, m22, dx, dy.
    pub from_device: [f32; 6],
    /// The start of the line.
    pub start: [f32; 2],
    /// The end less the start.
    pub axis: [f32; 2],
    /// The square of its length.
    pub length_squared: f32,
    /// What is outside the stops.
    pub extend: Extend,
    /// The colors.
    pub table: &'a [Pixel; TABLE_SIZE],
    /// The first pixel.
    pub x: i32,
    /// The row.
    pub y: i32,
}

/// The blend modes that treat each channel for itself.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Separable {
    /// The source.
    Normal,
    /// The product.
    Multiply,
    /// The product of the inverses, inverted.
    Screen,
    /// [`Separable::HardLight`] with the layers exchanged.
    Overlay,
    /// The lower one.
    Darken,
    /// The higher one.
    Lighten,
    /// The backdrop brightened by the source.
    ColorDodge,
    /// The backdrop darkened by the source.
    ColorBurn,
    /// Multiply or screen by the source.
    HardLight,
    /// A softer [`Separable::HardLight`].
    SoftLight,
    /// The difference.
    Difference,
    /// The difference with less contrast.
    Exclusion,
}

/// The type of [`Kernels::layer_over`].
pub type LayerOver =
    fn(pixels: &mut [Pixel], layer: &[Pixel], opacity: u8, coverage: Option<&[u8]>);

/// The type of [`Kernels::bilinear`].
pub type Bilinear = fn(texels: &[[Pixel; 4]], weights: &[[u16; 2]], pixels: &mut [Pixel]);

/// The type of [`Kernels::bicubic`].
pub type Bicubic = fn(texels: &[[Pixel; 16]], phases: &[[u8; 2]], pixels: &mut [Pixel]);

/// The type of [`Kernels::convolve`].
pub type Convolve =
    fn(output: &mut [u16], samples: &[u16], stride: usize, weights: &[u32], start: u32);

/// The kernels of one instruction set.
#[derive(Debug, Clone, Copy)]
pub struct Kernels {
    /// The instruction set.
    pub level: Level,
    /// Draws one color over pixels: d = s + div255(d * (255 - a)), saturating.
    pub color_over: fn(pixels: &mut [Pixel], color: Pixel),
    /// Draws colors, first multiplied by a coverage, over pixels, saturating.
    pub colors_over: fn(pixels: &mut [Pixel], colors: &[Pixel], coverage: u8),
    /// Draws a layer over pixels: each of its pixels times the opacity and then times its coverage, 255 when there is none.
    /// A sum above 255, which premultiplied pixels do not give, wraps.
    pub layer_over: LayerOver,
    /// Writes the products of a coverage and those of a mask.
    pub mask: fn(target: &mut [u8], outer: &[u8], coverage: u8),
    /// The colors of a linear gradient.
    pub linear: fn(row: &LinearRow<'_>, pixels: &mut [Pixel]),
    /// The means of four texels (top left, top right, bottom left, bottom right) with the weights of the right and of the
    /// bottom ones in 1/256, at most 256.
    pub bilinear: Bilinear,
    /// Catmull-Rom sampling of four rows of four texels at a column and a row phase in 1/256, below 256.
    pub bicubic: Bicubic,
    /// The filter of a blur: each output is the high half of `start` and the weights times samples that are `stride` apart. The
    /// first weight has the samples from the first one on. The samples of all
    /// weights have to be there.
    pub convolve: Convolve,
    /// Every sample of a level from five of the one below: (a + 4 b + 6 c + 4 d + e + 8) >> 4.
    pub halve: fn(output: &mut [u16], taps: [&[u16]; 5]),
    /// The samples of the level below that lie on those of a level: (a + 6 b + c + 4) >> 3.
    pub double_even: fn(output: &mut [u16], taps: [&[u16]; 3]),
    /// The samples of the level below that lie between two of a level: (a + b + 1) >> 1.
    pub double_odd: fn(output: &mut [u16], taps: [&[u16]; 2]),
    /// Blends premultiplied colors with pixels. `alphas` are the alphas of all that lies under the colors, which are more than
    /// those of the pixels in a group that is not isolated.
    pub blend: fn(mode: Separable, pixels: &mut [Pixel], alphas: &[u8], colors: &[Pixel]),
}
