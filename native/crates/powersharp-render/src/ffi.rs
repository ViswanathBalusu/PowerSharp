//! The one place where results become statuses and messages become bytes (spec 26 FR-NAT-023, FR-NAT-032).
//!
//! Every ABI function that returns a [`PsStatus`] runs its body through [`entry`]: the body returns `Result<T, Error>`,
//! and `entry` turns an error into its status code and, when the caller passed a context, stores the message in that
//! context's error slot. The most recent failure wins and a success leaves the slot unchanged, so `last_error` after a
//! successful call still reports the previous failure; callers read it only after a call that failed.
//!
//! [`last_error`] is the implementation behind the `last_error` table entry.
//!
//! This module contains no `panic!`, `unwrap`, `expect` or indexing; the lints of `native/Cargo.toml` deny them.

use core::ffi::c_char;

use crate::abi_types::PsContext;
use crate::error::{Error, ErrorSlot};
use crate::status::{PS_OK, PsStatus};

/// What `last_error` reports for a null context. `ps_get_api` and `context_create` have no context to hold a message,
/// and FR-NAT-033 forbids a global slot, so a null context gets this fixed text instead of an unrelated or stale message.
pub const NO_CONTEXT_MESSAGE: &str = "no context";

/// Runs `body` and returns its status: [`PS_OK`] when it succeeds, otherwise the code of its [`Error`], after recording the
/// error's message in `slot` when there is one.
///
/// The value of a successful body is dropped here; bodies that produce an output write it through their out-parameter
/// before returning.
pub fn entry<T>(slot: Option<&ErrorSlot>, body: impl FnOnce() -> Result<T, Error>) -> PsStatus {
    match body() {
        Ok(_) => PS_OK,
        Err(error) => {
            if let Some(slot) = slot {
                slot.record(error.message());
            }
            error.code()
        }
    }
}

/// The error slot of a context pointer received over the ABI, or `None` for null and for a pointer whose handle tag is not
/// that of a live context (a display list, a released handle or anything else), so a wrong-kind handle is never read as a
/// context.
///
/// # Safety
///
/// `ctx` must be null, point to a live [`PsContext`] that stays valid for `'a`, or satisfy
/// [`crate::handles::kind_of`]. A call of another thread may be using the context.
pub unsafe fn error_slot<'a>(ctx: *const PsContext) -> Option<&'a ErrorSlot> {
    // SAFETY: the contract of `context_ref` is part of this function's contract.
    unsafe { crate::handles::context_ref(ctx) }
        .ok()
        .map(PsContext::error_slot)
}

/// Copies the latest error message of `ctx` into `buffer` and returns its length in bytes.
///
/// - The return value is the full length of the message, whatever `capacity` is, so a caller can size a second call.
/// - At most `capacity - 1` bytes are copied, cut back to a UTF-8 character boundary, followed by one NUL byte.
/// - Nothing is written when `buffer` is null or `capacity` is 0.
/// - A null `ctx` reports [`NO_CONTEXT_MESSAGE`]; a context without a recorded failure reports the empty message.
///
/// # Safety
///
/// `ctx` must satisfy [`error_slot`]; `buffer` must be null or valid for writes of `capacity` bytes.
pub unsafe fn last_error(ctx: *const PsContext, buffer: *mut c_char, capacity: usize) -> usize {
    // SAFETY: `ctx` is null or a live context, which is the contract of this function.
    match unsafe { error_slot(ctx) } {
        Some(slot) => slot.with_message(|message| {
            // SAFETY: `buffer` is null or valid for `capacity` bytes, which is the contract of this function.
            unsafe { copy_message(message, buffer, capacity) }
        }),
        // SAFETY: as above.
        None => unsafe { copy_message(NO_CONTEXT_MESSAGE, buffer, capacity) },
    }
}

/// Writes as much of `message` as fits into `buffer` together with a terminating NUL; returns `message.len()`.
///
/// # Safety
///
/// `buffer` must be null or valid for writes of `capacity` bytes.
unsafe fn copy_message(message: &str, buffer: *mut c_char, capacity: usize) -> usize {
    let length = message.len();
    if buffer.is_null() || capacity == 0 {
        return length;
    }
    // Room for the NUL byte, then back off until the cut does not split a multi-byte character.
    let mut count = length.min(capacity.saturating_sub(1));
    while count > 0 && !message.is_char_boundary(count) {
        count -= 1;
    }
    let Some(head) = message.as_bytes().get(..count) else {
        // `count <= length`, so this cannot happen; terminate the buffer and report the length all the same.
        // SAFETY: `buffer` is not null and `capacity` is at least 1, so the first byte is writable.
        unsafe { buffer.write(0) };
        return length;
    };
    // SAFETY: `head` has `count <= capacity - 1` readable bytes; `buffer` is valid for `capacity` bytes and cannot overlap
    // the message, which lives in Rust-owned memory. The NUL goes to offset `count < capacity`, still inside the buffer.
    unsafe {
        core::ptr::copy_nonoverlapping(head.as_ptr(), buffer.cast::<u8>(), count);
        buffer.add(count).write(0);
    }
    length
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::status::PS_ERR_LIMIT;

    #[test]
    fn a_failing_body_records_its_message_and_returns_its_code() {
        let slot = ErrorSlot::new();

        let status = entry::<()>(Some(&slot), || Err(Error::limit("too big")));

        assert_eq!(status, PS_ERR_LIMIT);
        assert_eq!(slot.with_message(str::to_owned), "too big");
    }

    #[test]
    fn a_successful_body_leaves_the_slot_alone() {
        let slot = ErrorSlot::new();
        slot.record("earlier");

        assert_eq!(entry(Some(&slot), || Ok(5_u32)), PS_OK);
        assert_eq!(slot.with_message(str::to_owned), "earlier");
    }
}
