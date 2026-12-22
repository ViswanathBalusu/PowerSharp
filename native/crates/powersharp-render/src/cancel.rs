//! The cancel flag of a render call as an [`Error`] (spec 26 FR-NAT-030, T26.03.04); the polling itself is
//! [`ps_raster::cancel`].
//!
//! A cancelled call unwinds like a failed one: the drop of the image table calls `release_image`, the budget gets its
//! payments back, the target stays as far as it was written, and the status is `PS_ERR_CANCELLED`.

pub use ps_raster::cancel::{Cancel, Cancelled};

use crate::error::Error;

impl From<Cancelled> for Error {
    fn from(_: Cancelled) -> Self {
        Self::cancelled("the cancel flag was set")
    }
}
