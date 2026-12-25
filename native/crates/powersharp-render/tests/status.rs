//! Status codes, the `Error` mapping and `last_error` (T26.01.03, FR-NAT-023, FR-NAT-032, FR-NAT-033).

use core::ffi::{CStr, c_char};
use core::ptr;

use powersharp_render::abi_types::{PsApi, PsContext};
use powersharp_render::error::{Error, ErrorSlot};
use powersharp_render::ffi::{self, NO_CONTEXT_MESSAGE};
use powersharp_render::ps_get_api;
use powersharp_render::status::{
    self, PS_ERR_ABI_MISMATCH, PS_ERR_CALLBACK, PS_ERR_CANCELLED, PS_ERR_DECODE, PS_ERR_INTERNAL,
    PS_ERR_INVALID_ARGUMENT, PS_ERR_LIMIT, PS_ERR_OUT_OF_MEMORY, PS_ERR_UNSUPPORTED,
    PS_ERR_UNSUPPORTED_VERSION, PS_OK, PsStatus,
};

/// Filler that shows which buffer bytes the library did not touch.
const FILL: c_char = 0x55;

fn table() -> &'static PsApi {
    let mut out: *const PsApi = ptr::null();
    // SAFETY: `out` is a valid, aligned local pointer.
    let status = unsafe { ps_get_api(1, 0, &mut out) };
    assert_eq!(status, PS_OK);
    // SAFETY: a successful `ps_get_api` returns a pointer to the immutable `'static` table.
    unsafe { &*out }
}

/// A context whose error slot holds `message`.
fn context_with(message: &str) -> PsContext {
    let ctx = PsContext::new();
    ctx.error_slot().record(message);
    ctx
}

/// Calls `last_error` through the function table with a buffer of `capacity` filled with [`FILL`]; returns the reported
/// length and the buffer.
fn read_last_error(ctx: *const PsContext, capacity: usize) -> (usize, Vec<c_char>) {
    let mut buffer = vec![FILL; capacity];
    // SAFETY: `buffer` has `capacity` writable bytes; `ctx` is null or a live context of the caller.
    let length = unsafe { (table().last_error)(ctx, buffer.as_mut_ptr(), capacity) };
    (length, buffer)
}

/// `c_char` is `u8` on some targets and `i8` on others, so a cast would be needless on one of them.
fn bytes(buffer: &[c_char]) -> Vec<u8> {
    buffer.iter().map(|byte| byte.to_ne_bytes()[0]).collect()
}

// ----- status codes and the Error enum -----

#[test]
fn status_constants_match_the_names_and_values_of_spec_26_section_6_2() {
    let expected: [(PsStatus, PsStatus, &str); 11] = [
        (PS_OK, 0, "PS_OK"),
        (PS_ERR_INVALID_ARGUMENT, -1, "PS_ERR_INVALID_ARGUMENT"),
        (PS_ERR_ABI_MISMATCH, -2, "PS_ERR_ABI_MISMATCH"),
        (PS_ERR_DECODE, -3, "PS_ERR_DECODE"),
        (PS_ERR_UNSUPPORTED_VERSION, -4, "PS_ERR_UNSUPPORTED_VERSION"),
        (PS_ERR_LIMIT, -5, "PS_ERR_LIMIT"),
        (PS_ERR_OUT_OF_MEMORY, -6, "PS_ERR_OUT_OF_MEMORY"),
        (PS_ERR_CANCELLED, -7, "PS_ERR_CANCELLED"),
        (PS_ERR_CALLBACK, -8, "PS_ERR_CALLBACK"),
        (PS_ERR_UNSUPPORTED, -9, "PS_ERR_UNSUPPORTED"),
        (PS_ERR_INTERNAL, -10, "PS_ERR_INTERNAL"),
    ];

    for (constant, value, name) in expected {
        assert_eq!(constant, value, "{name}");
        assert_eq!(status::name(constant), Some(name));
    }
}

#[test]
fn every_error_variant_maps_to_its_code_and_keeps_its_message() {
    let cases: [(Error, PsStatus); 10] = [
        (Error::invalid_argument("a"), PS_ERR_INVALID_ARGUMENT),
        (Error::abi_mismatch("a"), PS_ERR_ABI_MISMATCH),
        (Error::decode("a"), PS_ERR_DECODE),
        (Error::unsupported_version("a"), PS_ERR_UNSUPPORTED_VERSION),
        (Error::limit("a"), PS_ERR_LIMIT),
        (Error::out_of_memory("a"), PS_ERR_OUT_OF_MEMORY),
        (Error::cancelled("a"), PS_ERR_CANCELLED),
        (Error::callback("a"), PS_ERR_CALLBACK),
        (Error::unsupported("a"), PS_ERR_UNSUPPORTED),
        (Error::internal("a"), PS_ERR_INTERNAL),
    ];

    for (error, code) in cases {
        assert_eq!(error.code(), code, "{error:?}");
        assert_eq!(error.message(), "a");
        assert_ne!(code, PS_OK);
    }
}

#[test]
fn the_ten_error_codes_are_distinct() {
    let mut codes: Vec<PsStatus> = [
        Error::invalid_argument(""),
        Error::abi_mismatch(""),
        Error::decode(""),
        Error::unsupported_version(""),
        Error::limit(""),
        Error::out_of_memory(""),
        Error::cancelled(""),
        Error::callback(""),
        Error::unsupported(""),
        Error::internal(""),
    ]
    .iter()
    .map(Error::code)
    .collect();
    codes.sort_unstable();
    codes.dedup();

    assert_eq!(codes, (-10..=-1).collect::<Vec<_>>());
}

#[test]
fn an_owned_message_is_carried_like_a_static_one() {
    let error = Error::decode(format!("section {} is cut off", 3));

    assert_eq!(error.message(), "section 3 is cut off");
    assert_eq!(error.to_string(), "section 3 is cut off");
}

// ----- ffi::entry -----

#[test]
fn entry_returns_ok_for_success_and_the_code_for_failure() {
    assert_eq!(ffi::entry(None, || Ok(42_u8)), PS_OK);
    assert_eq!(
        ffi::entry::<()>(None, || Err(Error::cancelled("stop"))),
        PS_ERR_CANCELLED
    );
}

#[test]
fn entry_records_the_message_of_the_latest_failure_and_a_success_does_not_clear_it() {
    let ctx = PsContext::new();
    let slot = Some(ctx.error_slot());

    assert_eq!(ctx.error_slot().with_message(str::to_owned), "");
    ffi::entry::<()>(slot, || Err(Error::limit("first failure")));
    ffi::entry::<()>(slot, || Err(Error::decode("second failure")));
    assert_eq!(
        ctx.error_slot().with_message(str::to_owned),
        "second failure"
    );

    assert_eq!(ffi::entry(slot, || Ok(())), PS_OK);
    assert_eq!(
        ctx.error_slot().with_message(str::to_owned),
        "second failure",
        "a success leaves the slot unchanged"
    );
}

#[test]
fn entry_without_a_slot_records_nothing() {
    let slot = ErrorSlot::new();

    ffi::entry::<()>(None, || Err(Error::internal("lost")));

    assert!(slot.is_empty());
}

// ----- last_error through the function table -----

#[test]
fn last_error_with_capacity_zero_writes_nothing_and_returns_the_length() {
    let ctx = context_with("limit exceeded");

    let (length, buffer) = read_last_error(&ctx, 0);

    assert_eq!(length, "limit exceeded".len());
    assert!(buffer.is_empty());
    // A one-byte sentinel proves that a zero capacity does not write even when the pointer is valid.
    let mut guard = [FILL; 1];
    // SAFETY: the pointer is valid; the capacity of 0 forbids writing.
    let again = unsafe { (table().last_error)(&ctx, guard.as_mut_ptr(), 0) };
    assert_eq!(again, length);
    assert_eq!(guard, [FILL]);
}

#[test]
fn last_error_with_capacity_one_writes_only_the_nul() {
    let ctx = context_with("abc");

    let (length, buffer) = read_last_error(&ctx, 1);

    assert_eq!(length, 3);
    assert_eq!(buffer, [0]);
}

#[test]
fn last_error_with_a_null_buffer_returns_the_length_and_writes_nothing() {
    let ctx = context_with("abcdef");

    // SAFETY: a null buffer is the case under test; `ctx` is live.
    let length = unsafe { (table().last_error)(&ctx, ptr::null_mut(), 64) };

    assert_eq!(length, 6);
}

#[test]
fn last_error_truncates_to_capacity_minus_one_and_terminates() {
    let ctx = context_with("abcdef");

    for (capacity, expected) in [(2, "a"), (3, "ab"), (6, "abcde")] {
        let (length, buffer) = read_last_error(&ctx, capacity);

        assert_eq!(length, 6, "capacity {capacity}");
        let mut want = expected.as_bytes().to_vec();
        want.push(0);
        assert_eq!(bytes(&buffer), want, "capacity {capacity}");
    }
}

#[test]
fn last_error_with_exact_length_capacity_drops_the_last_byte() {
    let ctx = context_with("abcdef");

    let (length, buffer) = read_last_error(&ctx, 6);

    assert_eq!(length, 6);
    assert_eq!(bytes(&buffer), b"abcde\0");
}

#[test]
fn last_error_with_capacity_above_the_length_copies_everything_and_leaves_the_rest_alone() {
    let ctx = context_with("abcdef");

    for capacity in [7, 8, 64] {
        let (length, buffer) = read_last_error(&ctx, capacity);

        assert_eq!(length, 6, "capacity {capacity}");
        assert_eq!(bytes(&buffer).get(..7), Some(&b"abcdef\0"[..]));
        assert!(
            buffer.iter().skip(7).all(|&byte| byte == FILL),
            "bytes after the NUL must not be written (capacity {capacity})"
        );
    }
}

#[test]
fn last_error_cuts_inside_a_three_byte_character_back_to_its_start() {
    // "ab" + U+20AC (E2 82 AC) is five bytes; the euro sign occupies bytes 2..5.
    let ctx = context_with("ab\u{20AC}");

    for (capacity, expected) in [
        (3, &b"ab\0"[..]),
        (4, &b"ab\0"[..]),
        (5, &b"ab\0"[..]),
        (6, &b"ab\xE2\x82\xAC\0"[..]),
    ] {
        let (length, buffer) = read_last_error(&ctx, capacity);

        assert_eq!(length, 5, "capacity {capacity}");
        assert_eq!(
            bytes(&buffer).get(..expected.len()),
            Some(expected),
            "capacity {capacity}"
        );
        assert!(
            buffer.iter().skip(expected.len()).all(|&byte| byte == FILL),
            "capacity {capacity}"
        );
    }
}

#[test]
fn last_error_never_returns_invalid_utf8_whatever_the_capacity() {
    let message = "\u{1F4A5} boom \u{20AC} \u{00E9}";
    let ctx = context_with(message);

    for capacity in 1..=message.len() + 2 {
        let (_, buffer) = read_last_error(&ctx, capacity);
        let bytes = bytes(&buffer);
        let end = bytes.iter().position(|&byte| byte == 0).unwrap();

        assert!(
            core::str::from_utf8(&bytes[..end]).is_ok(),
            "capacity {capacity}"
        );
        assert!(message.starts_with(core::str::from_utf8(&bytes[..end]).unwrap()));
    }
}

#[test]
fn last_error_of_a_fresh_context_is_empty_and_terminates_the_buffer() {
    let ctx = PsContext::new();

    let (length, buffer) = read_last_error(&ctx, 4);

    assert_eq!(length, 0);
    assert_eq!(buffer.first().copied(), Some(0));
}

#[test]
fn last_error_with_a_null_context_reports_the_fixed_text() {
    assert_eq!(NO_CONTEXT_MESSAGE, "no context");

    let (length, buffer) = read_last_error(ptr::null(), 32);

    assert_eq!(length, 10);
    // SAFETY: the library wrote a NUL-terminated string into `buffer`.
    let text = unsafe { CStr::from_ptr(buffer.as_ptr()) };
    assert_eq!(text.to_str(), Ok("no context"));
    // SAFETY: a null buffer with a null context is the case under test.
    let null_buffer_length = unsafe { (table().last_error)(ptr::null(), ptr::null_mut(), 0) };
    assert_eq!(null_buffer_length, 10);
}

// ----- the table entries use the slot -----

#[test]
fn a_failing_table_entry_stores_its_message_in_the_context_that_was_passed() {
    let api = table();
    let mut ctx = PsContext::new();

    // SAFETY: `ctx` is a live local context; the list is refused before any other argument is read.
    let status = unsafe {
        (api.render_page)(
            &mut ctx,
            ptr::null(),
            ptr::null(),
            ptr::null(),
            ptr::null_mut(),
            ptr::null_mut(),
        )
    };

    assert_eq!(status, PS_ERR_INVALID_ARGUMENT);
    let (length, buffer) = read_last_error(&ctx, 128);
    assert!(length > 0);
    // SAFETY: the library wrote a NUL-terminated string into `buffer`.
    let text = unsafe { CStr::from_ptr(buffer.as_ptr()) }.to_str().unwrap();
    assert!(text.contains("list is null"), "{text}");
}

#[test]
fn the_most_recent_table_failure_wins() {
    let api = table();
    let mut ctx = PsContext::new();

    // SAFETY: `ctx` is a live local context; the other arguments are unused by the placeholder entries.
    unsafe {
        (api.blur)(&mut ctx, ptr::null_mut(), 1.0, 1.0);
        (api.resample)(&mut ctx, ptr::null(), ptr::null_mut(), 0);
    }

    let (_, buffer) = read_last_error(&ctx, 128);
    // SAFETY: the library wrote a NUL-terminated string into `buffer`.
    let text = unsafe { CStr::from_ptr(buffer.as_ptr()) }.to_str().unwrap();
    assert!(text.contains("resample"), "{text}");
}

#[test]
fn a_failed_negotiation_reports_through_the_status_only() {
    // `ps_get_api` has no context: there is nothing to read back and nothing global is written.
    let mut out: *const PsApi = ptr::null();
    // SAFETY: `out` is a valid, aligned local pointer.
    let status = unsafe { ps_get_api(2, 0, &mut out) };

    assert_eq!(status, PS_ERR_ABI_MISMATCH);
    assert!(out.is_null());
    let (length, _) = read_last_error(ptr::null(), 0);
    assert_eq!(length, NO_CONTEXT_MESSAGE.len());
}
