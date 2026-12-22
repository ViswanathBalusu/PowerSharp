//! `PsDisplayList`: the opaque, immutable display list (spec 26 FR-NAT-024, FR-NAT-025, FR-NAT-031, FR-NAT-060).
//!
//! `display_list_load` decodes the caller's bytes with `ps-dl` into memory the list owns, so no pointer to the caller's
//! buffer survives the call (FR-NAT-025) and the caller may overwrite or free the buffer right away. The decoder validates
//! everything a renderer relies on (docs/formats/psdl.md section 9), allocates fallibly (FR-NAT-032) and pays for its
//! buffers against the memory budget of the context (FR-NAT-242). The list is immutable once built, so several contexts may
//! use it concurrently (FR-NAT-031); the assertion below keeps it free of interior mutability.

use core::ptr;
use std::sync::Arc;

use ps_dl::{DecodeLimits, DisplayList, ErrorKind};

use crate::context::{self, PsContext};
use crate::error::Error;
use crate::handles::{self, DISPLAY_LIST_TAG, HandleKind, RELEASED_TAG};
use crate::limits;

/// Opaque, immutable, shareable display list (FR-NAT-024, FR-NAT-031).
///
/// It starts with the handle tag (see [`crate::handles`]) and owns the decoded list.
#[repr(C)]
#[derive(Debug)]
pub struct PsDisplayList {
    tag: u64,
    list: DisplayList,
    identity: Arc<()>,
}

const fn assert_shareable<T: Send + Sync>() {}
const _: () = assert_shareable::<PsDisplayList>();

impl PsDisplayList {
    /// A live handle value of a decoded list.
    #[must_use]
    pub fn new(list: DisplayList) -> Self {
        Self {
            tag: DISPLAY_LIST_TAG,
            list,
            identity: Arc::new(()),
        }
    }

    /// An empty page of size 0 (not loadable through the ABI; used by in-crate tests).
    #[must_use]
    pub fn empty() -> Self {
        Self::new(DisplayList::empty())
    }

    /// The decoded list.
    #[must_use]
    pub const fn list(&self) -> &DisplayList {
        &self.list
    }

    /// What tells this list from every other one, for as long as a weak reference to it exists.
    #[must_use]
    pub const fn identity(&self) -> &Arc<()> {
        &self.identity
    }

    /// Marks the list as released. The store is volatile so that it survives the free that follows.
    pub(crate) fn retire(&mut self) {
        // SAFETY: `self.tag` is a valid, aligned, exclusively borrowed `u64`.
        unsafe { ptr::write_volatile(&raw mut self.tag, RELEASED_TAG) };
    }
}

/// Maps a refusal of the decoder to its status (docs/formats/psdl.md section 9.2). The message names the section, the
/// command index and the byte offset; that of an exceeded limit starts with the name of the limit, as in [`crate::limits`].
fn decode_error(error: &ps_dl::Error, allowed_depth: u32) -> Error {
    let message = error.to_string();
    let depth = error
        .limit
        .filter(|limit| limit.token == "max_sub_list_depth");
    if depth.is_some_and(|limit| limit.requested <= u64::from(allowed_depth)) {
        return Error::unsupported(message);
    }
    match error.kind {
        ErrorKind::Decode => Error::decode(message),
        ErrorKind::UnsupportedVersion => Error::unsupported_version(message),
        ErrorKind::Unsupported => Error::unsupported(message),
        ErrorKind::Limit => Error::limit(message),
        ErrorKind::OutOfMemory => Error::out_of_memory(message),
    }
}

/// Implements `display_list_load`: validates the arguments, decodes the bytes and writes the list to `*out`.
///
/// `*out` is set to null as soon as `out` is known to be non-null, so a caller that ignores the status never holds a
/// stale handle. Failures that have a live context are recorded in its error slot by the caller of this function.
///
/// # Errors
///
/// - `PS_ERR_INVALID_ARGUMENT`: `ctx` is null, not a live context or in use, `out` is null, or `data` is null.
/// - `PS_ERR_LIMIT`: `length` is above `isize::MAX`, the list would exceed `memory_budget_bytes` (checked before anything
///   is allocated), or a count of the list is above a limit of the context.
/// - `PS_ERR_DECODE`, `PS_ERR_UNSUPPORTED_VERSION`, `PS_ERR_UNSUPPORTED`: the decoder refused the bytes, or sub-lists that
///   the limit of the context allows are nested deeper than [`limits::MAX_SUB_LIST_DEPTH`].
/// - `PS_ERR_OUT_OF_MEMORY`: an allocation failed.
///
/// # Safety
///
/// `ctx` must satisfy [`context::acquire`]; `data` must be null or valid for reads of `length` bytes (the check
/// `length <= isize::MAX` comes first); `out` must be null or valid for the write of one pointer.
pub unsafe fn load(
    ctx: *const PsContext,
    data: *const u8,
    length: usize,
    out: *mut *mut PsDisplayList,
) -> Result<(), Error> {
    if out.is_null() {
        return Err(Error::invalid_argument("display_list_load: out is null"));
    }
    // SAFETY: `out` is not null and the caller guarantees it is valid and aligned for one pointer write.
    unsafe { out.write(ptr::null_mut()) };
    // SAFETY: the contract of `acquire` is part of this function's contract.
    let mut held = unsafe { context::acquire(ctx) }?;
    let context = held.context();
    if data.is_null() {
        return Err(Error::invalid_argument("display_list_load: data is null"));
    }
    if length > isize::MAX as usize {
        return Err(Error::limit(
            "display_list_load: length is above isize::MAX",
        ));
    }
    // SAFETY: `data` is not null, `length <= isize::MAX`, and the caller guarantees `length` readable bytes for the call.
    let bytes = unsafe { core::slice::from_raw_parts(data, length) };
    let budget = context.budget();
    // The decoded list is about as large as its bytes, so a list above the budget is refused before it is read.
    drop(held.charge(length, "display list")?);
    // The decoder counts its buffers on top of what the context holds now. Nothing stays charged when the call ends: the
    // list belongs to the caller and may be shared by contexts, so each render call accounts it again.
    let allowed = context.resolved_limits().decode;
    let decode = || {
        let limits = DecodeLimits {
            memory_used_bytes: budget.used(),
            memory_budget_bytes: budget.limit(),
            max_sub_list_depth: allowed.max_sub_list_depth.min(limits::MAX_SUB_LIST_DEPTH),
            ..allowed
        };
        ps_dl::decode(bytes, &limits)
    };
    let list = match decode() {
        Err(error) if error.kind == ErrorKind::Limit && held.clear_glyphs() => decode(),
        result => result,
    }
    .map_err(|error| decode_error(&error, allowed.max_sub_list_depth))?;
    let handle = handles::allocate(PsDisplayList::new(list))?;
    // SAFETY: as for the first write.
    unsafe { out.write(handle) };
    Ok(())
}
/// Implements `display_list_release`: frees a live list; null, an already released handle and anything that is not a
/// display list are ignored (FR-NAT-024). There is no status to report them with.
///
/// # Safety
///
/// `list` must be null, a pointer returned by [`load`] that was not released yet and that no context is using, or a
/// pointer that [`handles::kind_of`] may read.
pub unsafe fn release(list: *mut PsDisplayList) {
    // SAFETY: the contract of `kind_of` is part of this function's contract.
    if unsafe { handles::kind_of(list.cast_const().cast()) } != HandleKind::DisplayList {
        return;
    }
    // SAFETY: the tag says `list` is a live display list made by `load`, which the caller owns.
    let mut owned = unsafe { Box::from_raw(list) };
    owned.retire();
}
