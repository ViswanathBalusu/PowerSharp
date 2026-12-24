//! The rounded division by 255 that every 8-bit product uses (spec 25 section 6.4, FR-RAS-046).

pub use ps_simd::scalar::{div255, multiply};
