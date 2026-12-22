//! PowerSharp native rendering core: the C ABI facade (spec 26 sections 3 and 4.2).
//!
//! The only export of the dynamic and static library is [`ps_get_api`]; everything else is reached through the
//! [`PsApi`] function table it returns (FR-NAT-003). The `rlib` target exists only so that in-workspace tests
//! (`tests/` here and the `ps-abi-tests` crate) can call the same code.
//!
//! - [`abi_types`]: the `#[repr(C)]` structs, function-pointer types and constants of the ABI.
//! - [`api`]: `ps_get_api`, the static table and the versioning rule (FR-NAT-022).
//! - [`context`]: `PsContext`, its limits and `context_create` / `context_destroy` (FR-NAT-024).
//! - [`display_list`]: `PsDisplayList` and `display_list_load` / `display_list_release` (FR-NAT-024, FR-NAT-025).
//! - [`limits`]: the resolved limits, the limit messages, degradation and the layer pre-scan (FR-NAT-072, FR-NAT-242).
//! - [`cancel`]: the cancel flag of a call as an error (FR-NAT-030).
//! - [`callbacks`]: `PsCallbacks`, the cancel flag and the table that releases the images of a call (FR-NAT-027).
//! - [`path_sink`]: `PsPathSink`, which `get_glyph_outline` writes into (FR-NAT-028).
//! - [`glyph_cache`]: the outlines that a context got from it.
//! - [`prefetch`]: the walk that finds the images of a call and checks its layers before the first pixel (FR-NAT-029).
//! - `render`: the steps of `render_page` and `render_island`.
//! - [`surface`]: validation of `PsSurfaceDesc` and `PsImageDesc` and their conversion to safe views (FR-NAT-026).
//! - [`handles`]: the type tags that tell the two handle kinds apart, and fallible allocation of handles.
//! - [`status`]: the status codes of spec 26 section 6.2.
//! - [`error`]: the internal [`error::Error`] enum (one variant per negative status) and the per-context error slot.
//! - [`ffi`]: `entry`, which turns a `Result` into a status and records the message, and the `last_error` implementation.
//! - [`version`]: ABI version constants and the `version()` string.

// Edges of the crate graph declared by T26.01.01; later stories replace this line with real uses.
use ps_compose as _;

pub mod abi_types;
pub mod api;
pub mod callbacks;
pub mod cancel;
pub mod context;
pub mod display_list;
pub mod error;
pub mod ffi;
pub mod glyph_cache;
pub mod handles;
pub mod limits;
pub mod path_sink;
pub mod prefetch;
mod render;
pub mod status;
pub mod surface;
pub mod version;

pub use abi_types::PsApi;
pub use api::ps_get_api;
