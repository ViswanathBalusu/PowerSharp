//! `PsDisplayList`: the opaque, immutable display list (spec 26 FR-NAT-024, FR-NAT-025, FR-NAT-031).
//!
//! `display_list_load` copies the caller's bytes into memory the list owns, so no pointer to the caller's buffer survives
//! the call (FR-NAT-025) and the caller may overwrite or free the buffer right away. The copy is reserved with
//! `try_reserve_exact` and a failure is `PS_ERR_OUT_OF_MEMORY` (FR-NAT-032).
//!
//! Until S26.02 adds the decoder, loading checks the `PSDL` magic of spec 03 FR-DLS-082 and keeps the bytes; everything
//! after the magic is validated by the decoder later. The list is immutable once built, so several contexts may use it
//! concurrently (FR-NAT-031).

use core::ptr;

use crate::context::PsContext;
use crate::error::Error;
use crate::handles::{self, DISPLAY_LIST_TAG, HandleKind, RELEASED_TAG};
use crate::limits;

/// The magic every display list starts with (spec 03 FR-DLS-082).
pub const MAGIC: [u8; 4] = *b"PSDL";

/// Opaque, immutable, shareable display list (FR-NAT-024, FR-NAT-031).
///
/// It starts with the handle tag (see [`crate::handles`]) and owns a copy of the bytes it was loaded from.
#[repr(C)]
#[derive(Debug)]
pub struct PsDisplayList {
    tag: u64,
    data: Vec<u8>,
}

impl PsDisplayList {
    /// A list that owns no bytes (not loadable through the ABI; used by in-crate tests).
    #[must_use]
    pub const fn empty() -> Self {
        Self {
            tag: DISPLAY_LIST_TAG,
            data: Vec::new(),
        }
    }

    /// Copies `bytes`, reserving the memory fallibly. The magic is not checked here.
    ///
    /// # Errors
    ///
    /// `PS_ERR_OUT_OF_MEMORY` when the memory cannot be reserved.
    pub fn from_bytes(bytes: &[u8]) -> Result<Self, Error> {
        let mut data = Vec::new();
        data.try_reserve_exact(bytes.len()).map_err(|_| {
            Error::out_of_memory("display_list_load: could not copy the display list")
        })?;
        data.extend_from_slice(bytes);
        Ok(Self {
            tag: DISPLAY_LIST_TAG,
            data,
        })
    }

    /// The bytes this list owns.
    #[must_use]
    pub fn as_bytes(&self) -> &[u8] {
        &self.data
    }

    /// Marks the list as released. The store is volatile so that it survives the free that follows.
    pub(crate) fn retire(&mut self) {
        // SAFETY: `self.tag` is a valid, aligned, exclusively borrowed `u64`.
        unsafe { ptr::write_volatile(&raw mut self.tag, RELEASED_TAG) };
    }
}

/// Implements `display_list_load`: validates the arguments, copies the bytes and writes the list to `*out`.
///
/// `*out` is set to null as soon as `out` is known to be non-null, so a caller that ignores the status never holds a
/// stale handle. Failures that have a live context are recorded in its error slot by the caller of this function.
///
/// # Errors
///
/// - `PS_ERR_INVALID_ARGUMENT`: `ctx` is null or not a live context, `out` is null, or `data` is null.
/// - `PS_ERR_LIMIT`: `length` is above `isize::MAX`, or the copy would exceed `memory_budget_bytes` (checked before the
///   copy is allocated).
/// - `PS_ERR_DECODE`: fewer than four bytes, or the magic is not `PSDL`.
/// - `PS_ERR_OUT_OF_MEMORY`: the copy could not be reserved.
///
/// # Safety
///
/// `ctx` must satisfy [`handles::context_ref`]; `data` must be null or valid for reads of `length` bytes (the check
/// `length <= isize::MAX` comes first, and at most the first four bytes are read before the copy); `out` must be null or
/// valid for the write of one pointer.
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
    // SAFETY: the contract of `context_ref` is part of this function's contract.
    let context = unsafe { handles::context_ref(ctx) }?;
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
    if bytes.get(..MAGIC.len()) != Some(&MAGIC[..]) {
        return Err(Error::decode(
            "display_list_load: the data does not start with the PSDL magic",
        ));
    }
    // The copy is paid for before it is allocated (FR-NAT-242). The payment is returned when the call ends: the list belongs
    // to the caller and may be shared by contexts, so each render call accounts it again.
    let _charge = context
        .budget()
        .charge(bytes.len())
        .map_err(|error| limits::budget_error(error, "display list"))?;
    let handle = handles::allocate(PsDisplayList::from_bytes(bytes)?)?;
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

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn from_bytes_copies() {
        let mut source = *b"PSDL\x01\x00";
        let list = PsDisplayList::from_bytes(&source).expect("small copy");

        source.fill(0);

        assert_eq!(list.as_bytes(), b"PSDL\x01\x00");
    }
}
