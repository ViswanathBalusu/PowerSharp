//! The header, the section table and the array headers (T26.02.01).
#![allow(
    clippy::expect_used,
    clippy::indexing_slicing,
    clippy::panic,
    clippy::unwrap_used,
    reason = "a helper of a test fails the test"
)]

mod support;

use ps_dl::{DecodeLimits, Error, ErrorKind, KNOWN_MINOR, Place, SectionKind};
use support::*;

// The minimal file: the header, two table entries at 16 and 40, PAGE at 64 and STRING_INDEX at 128.
const SECOND_ENTRY: usize = 40;

fn patched(at: usize, bytes: &[u8]) -> Error {
    let mut file = File::minimal().bytes();
    assert_eq!(file.len(), 144);
    file[at..at + bytes.len()].copy_from_slice(bytes);
    ps_dl::decode(&file, &DecodeLimits::default()).expect_err("the file is invalid")
}

#[test]
fn a_minimal_list_decodes() {
    let list = File::minimal().decode().unwrap();

    assert_eq!((list.page.width, list.page.height), (100.0, 50.0));
    assert_eq!(list.page.background, None);
    assert_eq!(list.page_commands().count(), 0);
}

#[test]
fn a_wrong_magic_is_malformed() {
    for magic in [b"PSDX", b"psdl", b"LDSP"] {
        let error = patched(0, magic);
        assert_eq!((error.kind, error.offset), (ErrorKind::Decode, 0));
        assert!(error.to_string().contains("PSDL"));
    }
}

#[test]
fn another_major_version_is_an_unsupported_version() {
    for major in [0_u16, 2, u16::MAX] {
        let error = patched(4, &major.to_le_bytes());
        assert_eq!(
            (error.kind, error.offset),
            (ErrorKind::UnsupportedVersion, 4)
        );
    }
}

#[test]
fn every_minor_version_is_accepted() {
    for minor in [0, 1, u16::MAX] {
        let mut file = File::minimal();
        file.minor = minor;
        assert_eq!(file.decode().unwrap().minor, minor);
    }
}

#[test]
fn unknown_flags_are_malformed_in_a_known_minor_and_unsupported_in_a_newer_file() {
    for at in [8, 20] {
        let mut file = File::minimal().bytes();
        file[at] |= 2;
        let old = ps_dl::decode(&file, &DecodeLimits::default()).unwrap_err();
        file[6..8].copy_from_slice(&(KNOWN_MINOR + 1).to_le_bytes());
        let new = ps_dl::decode(&file, &DecodeLimits::default()).unwrap_err();
        assert_eq!(
            (old.kind, new.kind),
            (ErrorKind::Decode, ErrorKind::Unsupported)
        );
        assert_eq!(old.offset, at as u64);
    }
}

#[test]
fn a_bad_section_offset_names_the_entry_and_the_field() {
    let cases: [(&str, u64); 5] = [
        ("unaligned", 129),
        ("out of range", 1 << 40),
        ("overlapping the previous section", 120),
        ("overlapping the table", 40),
        ("after a gap", 136),
    ];
    for (name, offset) in cases {
        let error = patched(SECOND_ENTRY + 8, &offset.to_le_bytes());
        assert_eq!(error.kind, ErrorKind::Decode, "{name}");
        assert_eq!(error.place, Place::Entry(1), "{name}");
        assert_eq!(error.offset, 48, "{name}");
    }
}

#[test]
fn a_bad_section_length_is_malformed() {
    for length in [17_u64, 24, 1 << 40, u64::MAX] {
        let error = patched(SECOND_ENTRY + 16, &length.to_le_bytes());
        assert_eq!(
            (error.kind, error.offset),
            (ErrorKind::Decode, 56),
            "{length}"
        );
    }
}

#[test]
fn a_section_count_that_does_not_fit_or_is_zero_is_malformed() {
    for count in [0, 6, u32::MAX] {
        let error = patched(12, &count.to_le_bytes());
        assert_eq!(
            (error.kind, error.offset),
            (ErrorKind::Decode, 12),
            "{count}"
        );
    }
}

#[test]
fn kinds_that_repeat_or_descend_are_malformed() {
    for kind in [0_u32, 1] {
        let error = patched(SECOND_ENTRY, &kind.to_le_bytes());
        assert_eq!((error.kind, error.offset), (ErrorKind::Decode, 40));
    }
}

#[test]
fn a_file_without_page_is_malformed() {
    let error = patched(16, &0_u32.to_le_bytes());
    // Kind 0 is unknown and has the required bit.
    assert_eq!(error.kind, ErrorKind::Unsupported);
    let mut file = File::minimal().bytes();
    file[16] = 0;
    file[20] = 0;
    let error = ps_dl::decode(&file, &DecodeLimits::default()).unwrap_err();
    assert_eq!(error.kind, ErrorKind::Decode);
    assert!(error.to_string().contains("PAGE"));
}

#[test]
fn an_unknown_optional_section_is_skipped_and_a_required_one_rejected() {
    let mut file = File::minimal();
    file.put_flagged(500, 0, 3, Bytes(vec![1, 2, 3]));
    assert!(file.decode().is_ok());

    file.put_flagged(500, 1, 3, Bytes(vec![1, 2, 3]));
    let error = file.decode().unwrap_err();
    assert_eq!(error.kind, ErrorKind::Unsupported);
    assert_eq!((error.place, error.offset), (Place::Entry(2), 64));
}

#[test]
fn a_known_section_with_the_wrong_required_bit_is_malformed() {
    let mut file = File::minimal();
    file.put_flagged(STRING_INDEX, 0, 8, Bytes::new().zeros(8));
    let error = file.decode().unwrap_err();
    assert_eq!((error.kind, error.offset), (ErrorKind::Decode, 44));
}

#[test]
fn a_larger_stride_is_read_to_the_known_fields() {
    let mut file = File::minimal();
    file.put(PATHS, 20, Bytes::new().zeros(20));
    assert_eq!(file.decode().unwrap().paths.len(), 1);

    file.put(PATHS, 20, Bytes::new().zeros(18).u8(1).u8(0));
    file.assert_error(ErrorKind::Unsupported, PATHS, 18);
}

#[test]
fn a_bad_stride_or_count_is_malformed() {
    // STRING_INDEX: count at 128, stride at 132.
    for (at, value, offset) in [
        (132, 4_u32, 132),
        (132, 10, 132),
        (128, 2, 128),
        (128, 0, 128),
    ] {
        let error = patched(at, &value.to_le_bytes());
        assert_eq!((error.kind, error.offset), (ErrorKind::Decode, offset));
        assert_eq!(error.place, Place::Section(SectionKind::StringIndex));
    }
}

#[test]
fn a_size_that_overflows_is_a_limit_error() {
    let mut file = File::minimal().bytes();
    file[128..132].copy_from_slice(&u32::MAX.to_le_bytes());
    file[132..136].copy_from_slice(&(u32::MAX - 3).to_le_bytes());
    let error = ps_dl::decode(&file, &DecodeLimits::default()).unwrap_err();
    assert_eq!((error.kind, error.offset), (ErrorKind::Limit, 128));
}

#[test]
fn padding_and_trailing_bytes_are_malformed() {
    let mut file = File::minimal();
    file.put(STRING_BYTES, 1, Bytes(vec![b'a']));
    let mut bytes = file.bytes();
    let padding = bytes.len() - 7;
    bytes[padding] = 1;
    let error = ps_dl::decode(&bytes, &DecodeLimits::default()).unwrap_err();
    assert_eq!(
        (error.kind, error.offset),
        (ErrorKind::Decode, padding as u64)
    );

    let mut bytes = File::minimal().bytes();
    bytes.extend([0; 8]);
    let error = ps_dl::decode(&bytes, &DecodeLimits::default()).unwrap_err();
    assert_eq!((error.kind, error.offset), (ErrorKind::Decode, 144));
}

#[test]
fn every_truncation_is_malformed() {
    let bytes = File::minimal().bytes();
    for length in 0..bytes.len() {
        let error = ps_dl::decode(&bytes[..length], &DecodeLimits::default()).unwrap_err();
        assert_eq!(error.kind, ErrorKind::Decode, "{length} bytes");
    }
}

#[test]
fn limits_are_checked_with_their_numbers() {
    let limits = DecodeLimits {
        max_resources_per_kind: 0,
        ..DecodeLimits::default()
    };
    let error = ps_dl::decode(&File::full().bytes(), &limits).unwrap_err();
    assert_eq!(error.kind, ErrorKind::Limit);
    assert!(
        error
            .to_string()
            .starts_with("max_display_list_resources_per_kind: requested 1, allowed 0"),
        "{error}"
    );

    let limits = DecodeLimits {
        max_path_points: 2,
        ..DecodeLimits::default()
    };
    let error = ps_dl::decode(&File::full().bytes(), &limits).unwrap_err();
    assert_eq!(error.kind, ErrorKind::Limit);
    assert_eq!(error.place, Place::Section(SectionKind::PathPoints));
}
