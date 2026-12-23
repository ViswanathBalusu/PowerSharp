//! Sampling, mip maps, resampling, Gaussian blur and distance transforms (spec 26 section 3.1).
//!
//! - [`sample`]: the way from device pixels to texels, and the sampling modes; [`bilinear`] and [`bicubic`] hold the weights.
//! - [`mip`]: the smaller copies of an image that high-quality sampling reads.
//! - [`edt`]: the exact distance transform.
//! - [`resample`] and [`blur`]: the kernels behind the entry points of the same names.
//!
//! Image decoders are P2 and are not part of this crate until the decision of spec 26 open question 3.

// An edge of the crate graph declared by T26.01.01; the story that uses it removes the line.
use ps_simd as _;

pub mod bicubic;
pub mod bilinear;
pub mod blur;
pub mod edt;
pub mod mip;
pub mod resample;
pub mod sample;

pub use mip::ImageLevel;
pub use sample::{Axis, Interpolation, Mapping, Outside, Pixel, Sampling, Texels};
