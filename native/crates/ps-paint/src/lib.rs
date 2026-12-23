//! Solid, gradient, pattern and image paints (spec 26 section 3.1).
//!
//! A paint gives the color of the center of each pixel. [`space`] brings the center to the space of the paint; the modules of
//! the kinds hold the geometry and a shader that `ps_raster::span` draws:
//!
//! - [`solid`]: one color.
//! - [`lut`], [`extend`]: the colors of a gradient by its parameter, and what is outside the stops.
//! - [`linear`], [`radial`], [`sweep`], [`rect`], [`shape`]: the parameter of each kind of gradient.
//! - [`pattern`]: a tile, drawn by the caller, that repeats.
//! - [`image_paint`]: an image that is placed in a box, and may repeat.

pub mod extend;
pub mod image_paint;
pub mod linear;
pub mod lut;
pub mod pattern;
pub mod radial;
pub mod rect;
pub mod shape;
pub mod solid;
pub mod space;
pub mod sweep;

pub use extend::Extend;
pub use lut::GradientTable;
pub use space::PaintSpace;
