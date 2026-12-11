//! The internal error type and the per-context error slot (spec 26 FR-NAT-023, FR-NAT-032, FR-NAT-033).
//!
//! Library code reports failures as `Result<T, Error>`. Each [`Error`] variant corresponds to exactly one negative
//! status code of [`crate::status`] and carries a UTF-8 message. [`crate::ffi::entry`] turns the result into a status at
//! the ABI boundary and, when the caller passed a context, records the message in that context's [`ErrorSlot`]; the
//! caller reads it back with `last_error`.
//!
//! There is no global or thread-local error state (FR-NAT-033): the slot lives inside the context, which is used by one
//! thread at a time (FR-NAT-031). `ps_get_api` and `context_create` have no context to hold a message and report through
//! their status only.

use core::cell::RefCell;
use core::fmt;
use std::borrow::Cow;

use crate::status::{
    PS_ERR_ABI_MISMATCH, PS_ERR_CALLBACK, PS_ERR_CANCELLED, PS_ERR_DECODE, PS_ERR_INTERNAL,
    PS_ERR_INVALID_ARGUMENT, PS_ERR_LIMIT, PS_ERR_OUT_OF_MEMORY, PS_ERR_UNSUPPORTED,
    PS_ERR_UNSUPPORTED_VERSION, PsStatus,
};

/// The message of an error: a static text costs no allocation, a built one is owned.
pub type Message = Cow<'static, str>;

/// A failure of an ABI call. One variant per negative status code of spec 26 section 6.2.
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum Error {
    /// A pointer or struct argument was null or invalid ([`PS_ERR_INVALID_ARGUMENT`]).
    InvalidArgument(Message),
    /// The requested ABI version is not provided ([`PS_ERR_ABI_MISMATCH`]).
    AbiMismatch(Message),
    /// The display-list bytes are malformed ([`PS_ERR_DECODE`]).
    Decode(Message),
    /// The display list has an unsupported major version ([`PS_ERR_UNSUPPORTED_VERSION`]).
    UnsupportedVersion(Message),
    /// A size overflowed or a limit was exceeded ([`PS_ERR_LIMIT`]).
    Limit(Message),
    /// An allocation failed ([`PS_ERR_OUT_OF_MEMORY`]).
    OutOfMemory(Message),
    /// The cancel flag was set ([`PS_ERR_CANCELLED`]).
    Cancelled(Message),
    /// A callback reported a failure ([`PS_ERR_CALLBACK`]).
    Callback(Message),
    /// The command or feature is not implemented ([`PS_ERR_UNSUPPORTED`]).
    Unsupported(Message),
    /// A bug in the library ([`PS_ERR_INTERNAL`]).
    Internal(Message),
}

impl Error {
    /// The status code this error maps to; never [`crate::status::PS_OK`].
    #[must_use]
    pub const fn code(&self) -> PsStatus {
        match self {
            Self::InvalidArgument(_) => PS_ERR_INVALID_ARGUMENT,
            Self::AbiMismatch(_) => PS_ERR_ABI_MISMATCH,
            Self::Decode(_) => PS_ERR_DECODE,
            Self::UnsupportedVersion(_) => PS_ERR_UNSUPPORTED_VERSION,
            Self::Limit(_) => PS_ERR_LIMIT,
            Self::OutOfMemory(_) => PS_ERR_OUT_OF_MEMORY,
            Self::Cancelled(_) => PS_ERR_CANCELLED,
            Self::Callback(_) => PS_ERR_CALLBACK,
            Self::Unsupported(_) => PS_ERR_UNSUPPORTED,
            Self::Internal(_) => PS_ERR_INTERNAL,
        }
    }

    /// The UTF-8 message that `last_error` reports.
    #[must_use]
    pub fn message(&self) -> &str {
        match self {
            Self::InvalidArgument(text)
            | Self::AbiMismatch(text)
            | Self::Decode(text)
            | Self::UnsupportedVersion(text)
            | Self::Limit(text)
            | Self::OutOfMemory(text)
            | Self::Cancelled(text)
            | Self::Callback(text)
            | Self::Unsupported(text)
            | Self::Internal(text) => text,
        }
    }

    /// [`Error::InvalidArgument`] with `message`.
    pub fn invalid_argument(message: impl Into<Message>) -> Self {
        Self::InvalidArgument(message.into())
    }

    /// [`Error::AbiMismatch`] with `message`.
    pub fn abi_mismatch(message: impl Into<Message>) -> Self {
        Self::AbiMismatch(message.into())
    }

    /// [`Error::Decode`] with `message`.
    pub fn decode(message: impl Into<Message>) -> Self {
        Self::Decode(message.into())
    }

    /// [`Error::UnsupportedVersion`] with `message`.
    pub fn unsupported_version(message: impl Into<Message>) -> Self {
        Self::UnsupportedVersion(message.into())
    }

    /// [`Error::Limit`] with `message`.
    pub fn limit(message: impl Into<Message>) -> Self {
        Self::Limit(message.into())
    }

    /// [`Error::OutOfMemory`] with `message`.
    pub fn out_of_memory(message: impl Into<Message>) -> Self {
        Self::OutOfMemory(message.into())
    }

    /// [`Error::Cancelled`] with `message`.
    pub fn cancelled(message: impl Into<Message>) -> Self {
        Self::Cancelled(message.into())
    }

    /// [`Error::Callback`] with `message`.
    pub fn callback(message: impl Into<Message>) -> Self {
        Self::Callback(message.into())
    }

    /// [`Error::Unsupported`] with `message`.
    pub fn unsupported(message: impl Into<Message>) -> Self {
        Self::Unsupported(message.into())
    }

    /// [`Error::Internal`] with `message`.
    pub fn internal(message: impl Into<Message>) -> Self {
        Self::Internal(message.into())
    }
}

impl fmt::Display for Error {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        formatter.write_str(self.message())
    }
}

impl std::error::Error for Error {}

/// The most recent failure message of one context (the error slot of FR-NAT-023).
///
/// The slot is written by [`crate::ffi::entry`] and read by `last_error`; both happen on the one thread that currently
/// owns the context (FR-NAT-031), so interior mutability without a lock is enough. Borrow conflicts are reported as
/// "nothing to do" instead of panicking (FR-NAT-032).
#[derive(Debug, Default)]
pub struct ErrorSlot {
    message: RefCell<String>,
}

impl ErrorSlot {
    /// An empty slot: no failure has been recorded.
    #[must_use]
    pub const fn new() -> Self {
        Self {
            message: RefCell::new(String::new()),
        }
    }

    /// Replaces the stored message with `text` (the most recent failure wins).
    ///
    /// The copy is fallible: when the memory for it cannot be reserved the slot is left empty, so a failed allocation
    /// loses the message but never aborts and never keeps a stale one.
    pub fn record(&self, text: &str) {
        let Ok(mut stored) = self.message.try_borrow_mut() else {
            return;
        };
        stored.clear();
        if stored.try_reserve_exact(text.len()).is_ok() {
            stored.push_str(text);
        }
    }

    /// Runs `read` on the stored message (the empty string when nothing was recorded).
    pub fn with_message<R>(&self, read: impl FnOnce(&str) -> R) -> R {
        match self.message.try_borrow() {
            Ok(stored) => read(&stored),
            Err(_) => read(""),
        }
    }

    /// `true` when no failure has been recorded.
    #[must_use]
    pub fn is_empty(&self) -> bool {
        self.with_message(str::is_empty)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn code_and_message_come_from_the_variant() {
        let error = Error::decode("bad magic");

        assert_eq!(error.code(), PS_ERR_DECODE);
        assert_eq!(error.message(), "bad magic");
        assert_eq!(error.to_string(), "bad magic");
    }

    #[test]
    fn the_slot_keeps_only_the_latest_message() {
        let slot = ErrorSlot::new();
        assert!(slot.is_empty());

        slot.record("first");
        slot.record("second, longer");
        slot.record("third");

        assert_eq!(slot.with_message(str::to_owned), "third");
    }
}
