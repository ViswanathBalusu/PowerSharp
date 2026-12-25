//! Fuzz targets of the native core (spec 26 section 3.1, TR-NAT-005). A panic, a status that is not defined, a write outside the
//! target or an allocation beyond the memory budget ends the process, which is a finding.
//!
//! - [`targets`]: what a target does with an input.
//! - [`source`] and [`generate`]: lists that are valid by construction, from the bytes of an input.
//! - [`core`](mod@crate::api): the calls of the C ABI.
//! - [`pixels`]: pictures with right and wrong descriptions, and `resample` and `blur` on them.
//! - [`sequence`]: calls in any order with handles that are live, null or of another kind.
//! - [`budget_alloc`]: the allocator that refuses what the budget does not allow.
//! - [`driver`]: mutates inputs and keeps those that reach new code.

pub mod api;
pub mod budget_alloc;
pub mod driver;
// `gen` is a keyword.
#[path = "gen.rs"]
pub mod generate;
// The builder of the decoder tests, of which this uses a part.
pub mod pixels;
#[path = "../../crates/ps-dl/tests/support/mod.rs"]
mod psdl;
pub mod sequence;
pub mod source;
pub mod targets;
