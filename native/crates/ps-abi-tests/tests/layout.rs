//! Layout of the ABI structs and constants of the header against the Rust definitions (T26.01.05, TR-NAT-002, FR-NAT-021).
//!
//! `baseline/layout-ptr64.txt` and `baseline/layout-ptr32.txt` record `struct.field offset size align` for every field and
//! `struct 0 size align` for every struct. The tests check the baseline of the build target (by pointer width) against
//! `size_of`, `align_of` and `offset_of!` of the Rust definitions; `native/tests/c-harness/layout_checks.h` checks the same
//! numbers against the header with the platform C compiler. Every struct below is listed with an exhaustive field pattern,
//! so adding a field to a Rust struct breaks this file until the field is listed here and in both baselines.

use core::mem::{align_of, offset_of, size_of};
use std::collections::BTreeMap;

use powersharp_render::abi_types::{
    PS_CPU_AVX2, PS_CPU_AVX512, PS_CPU_NEON, PS_CPU_SIMD128, PS_CPU_SSE2, PS_CPU_SSE41,
    PS_DEGRADED_EFFECT_RADIUS, PS_DEGRADED_LAYER_DEPTH, PS_DEGRADED_LAYER_PIXELS,
    PS_ERR_ABI_MISMATCH, PS_ERR_CALLBACK, PS_ERR_CANCELLED, PS_ERR_DECODE, PS_ERR_INTERNAL,
    PS_ERR_INVALID_ARGUMENT, PS_ERR_LIMIT, PS_ERR_OUT_OF_MEMORY, PS_ERR_UNSUPPORTED,
    PS_ERR_UNSUPPORTED_VERSION, PS_FORMAT_RGBA8_PREMUL, PS_ISLAND_INCLUDE_BACKDROP, PS_OK,
    PS_RENDER_ANTIALIAS, PS_RENDER_TRANSPARENT_BACKGROUND, PsApi, PsCallbacks, PsContextOptions,
    PsImageDesc, PsIslandParams, PsRenderParams, PsRenderResult, PsSurfaceDesc,
};
use powersharp_render::version::{ABI_MAJOR, ABI_MINOR};
use ps_abi_tests::{
    BASELINE_PTR32, BASELINE_PTR64, HEADER, Layout, parse_baseline, parse_header_constants,
};

/// The baseline for the pointer width of the build target.
#[cfg(target_pointer_width = "64")]
const BASELINE: &str = BASELINE_PTR64;
#[cfg(target_pointer_width = "32")]
const BASELINE: &str = BASELINE_PTR32;
#[cfg(not(any(target_pointer_width = "64", target_pointer_width = "32")))]
compile_error!("the ABI has layout baselines for 32-bit and 64-bit pointers only");

/// Size and alignment of the type of the field that `field` selects.
fn field_layout<T, F>(_field: fn(&T) -> &F) -> (usize, usize) {
    (size_of::<F>(), align_of::<F>())
}

/// Adds the lines of one struct to `table`: the struct itself and every field with its offset, size and alignment.
/// The exhaustive pattern in `exhaustive` makes the compiler reject a field list that misses a field of the struct.
macro_rules! layout {
    ($table:ident, $strukt:ident { $($field:ident),+ $(,)? }) => {{
        #[allow(dead_code)]
        fn exhaustive(value: $strukt) {
            let $strukt { $($field: _),+ } = value;
        }
        $table.insert(
            stringify!($strukt).to_owned(),
            Layout { offset: 0, size: size_of::<$strukt>(), align: align_of::<$strukt>() },
        );
        $(
            let (size, align) = field_layout(|value: &$strukt| &value.$field);
            $table.insert(
                format!("{}.{}", stringify!($strukt), stringify!($field)),
                Layout { offset: offset_of!($strukt, $field), size, align },
            );
        )+
    }};
}

/// The layout of every ABI struct as the Rust compiler sees it on the build target.
fn rust_layouts() -> BTreeMap<String, Layout> {
    let mut table = BTreeMap::new();
    layout!(
        table,
        PsSurfaceDesc {
            pixels,
            width,
            height,
            stride,
            format
        }
    );
    layout!(
        table,
        PsImageDesc {
            pixels,
            width,
            height,
            stride,
            format
        }
    );
    layout!(
        table,
        PsCallbacks {
            size,
            user,
            get_image,
            release_image,
            get_glyph_outline,
            cancel_flag
        }
    );
    layout!(
        table,
        PsContextOptions {
            size,
            max_threads,
            max_pixels,
            max_layer_depth,
            max_layer_pixels,
            max_island_pixels,
            memory_budget_bytes,
            max_effect_radius_px,
            simd_override,
            max_display_list_commands,
            max_display_list_path_points,
            max_display_list_resources_per_kind,
            max_sub_list_depth,
        }
    );
    layout!(
        table,
        PsRenderParams {
            size,
            flags,
            device_transform,
            interpolation_override
        }
    );
    layout!(
        table,
        PsIslandParams {
            size,
            flags,
            layer_command_index,
            device_transform
        }
    );
    layout!(
        table,
        PsRenderResult {
            size,
            degraded_flags
        }
    );
    layout!(
        table,
        PsApi {
            size,
            abi_major,
            abi_minor,
            display_list_major,
            display_list_max_minor,
            version,
            cpu_features,
            context_create,
            context_destroy,
            display_list_load,
            display_list_release,
            render_page,
            render_island,
            resample,
            blur,
            last_error,
            path_sink_move_to,
            path_sink_line_to,
            path_sink_quad_to,
            path_sink_cubic_to,
            path_sink_close,
        }
    );
    table
}

/// On 32-bit x86 System V (Linux, Android) a `u64` is 4-byte aligned, whereas the 32-bit baseline is written for targets
/// where it is 8-byte aligned. Offsets and sizes are the same in both cases (every `u64` field sits at a multiple of 8).
fn adjust_for_u64_alignment(layout: Layout) -> Layout {
    if cfg!(target_pointer_width = "32") && layout.align == 8 {
        Layout {
            align: layout.align.min(align_of::<u64>()),
            ..layout
        }
    } else {
        layout
    }
}

#[test]
fn rust_definitions_match_the_baseline_of_the_build_target() {
    let baseline = parse_baseline(BASELINE).expect("the baseline of the build target parses");
    let actual = rust_layouts();

    let mut problems = Vec::new();
    for (name, expected) in &baseline {
        let expected = adjust_for_u64_alignment(*expected);
        match actual.get(name) {
            None => problems.push(format!(
                "{name}: in the baseline but not in the Rust definitions"
            )),
            Some(found) if *found != expected => {
                problems.push(format!("{name}: baseline {expected:?}, Rust {found:?}"));
            }
            Some(_) => {}
        }
    }
    for name in actual.keys() {
        if !baseline.contains_key(name) {
            problems.push(format!(
                "{name}: in the Rust definitions but not in the baseline"
            ));
        }
    }

    assert!(
        problems.is_empty(),
        "layout drift:\n{}",
        problems.join("\n")
    );
}

#[test]
fn both_baselines_describe_the_same_fields() {
    let ptr64 = parse_baseline(BASELINE_PTR64).expect("the 64-bit baseline parses");
    let ptr32 = parse_baseline(BASELINE_PTR32).expect("the 32-bit baseline parses");

    let names64: Vec<&String> = ptr64.keys().collect();
    let names32: Vec<&String> = ptr32.keys().collect();
    assert_eq!(
        names64, names32,
        "the two baselines must describe the same fields"
    );
}

#[test]
fn baseline_sanity_every_field_fits_in_its_struct_and_is_aligned() {
    for (label, text) in [("ptr64", BASELINE_PTR64), ("ptr32", BASELINE_PTR32)] {
        let baseline = parse_baseline(text).expect("the baseline parses");
        for (name, field) in baseline.iter().filter(|(name, _)| name.contains('.')) {
            let owner = name.split('.').next().expect("a field name has an owner");
            let whole = baseline
                .get(owner)
                .unwrap_or_else(|| panic!("{label}: struct line of {owner} is missing"));
            assert!(
                field.offset + field.size <= whole.size,
                "{label}: {name} ends outside {owner}"
            );
            assert_eq!(
                field.offset % field.align,
                0,
                "{label}: {name} is misaligned"
            );
            assert!(
                field.align <= whole.align,
                "{label}: {name} is more aligned than {owner}"
            );
        }
    }
}

#[test]
fn the_1_0_struct_sizes_are_the_documented_ones() {
    let pointer = size_of::<usize>();
    // The options struct is 72 bytes (T26.01.04) and the function table is 20 header bytes plus 16 pointers, padded.
    assert_eq!(size_of::<PsContextOptions>(), 72);
    assert_eq!(size_of::<PsRenderParams>(), 36);
    assert_eq!(size_of::<PsIslandParams>(), 36);
    assert_eq!(size_of::<PsRenderResult>(), 8);
    assert_eq!(size_of::<PsCallbacks>(), 6 * pointer);
    assert_eq!(size_of::<PsApi>(), if pointer == 8 { 144 } else { 76 });
}

/// Every numeric constant of the header with the value of its Rust counterpart.
fn rust_constants() -> [(&'static str, i128); 26] {
    [
        ("PS_ABI_MAJOR", i128::from(ABI_MAJOR)),
        ("PS_ABI_MINOR", i128::from(ABI_MINOR)),
        ("PS_OK", i128::from(PS_OK)),
        (
            "PS_ERR_INVALID_ARGUMENT",
            i128::from(PS_ERR_INVALID_ARGUMENT),
        ),
        ("PS_ERR_ABI_MISMATCH", i128::from(PS_ERR_ABI_MISMATCH)),
        ("PS_ERR_DECODE", i128::from(PS_ERR_DECODE)),
        (
            "PS_ERR_UNSUPPORTED_VERSION",
            i128::from(PS_ERR_UNSUPPORTED_VERSION),
        ),
        ("PS_ERR_LIMIT", i128::from(PS_ERR_LIMIT)),
        ("PS_ERR_OUT_OF_MEMORY", i128::from(PS_ERR_OUT_OF_MEMORY)),
        ("PS_ERR_CANCELLED", i128::from(PS_ERR_CANCELLED)),
        ("PS_ERR_CALLBACK", i128::from(PS_ERR_CALLBACK)),
        ("PS_ERR_UNSUPPORTED", i128::from(PS_ERR_UNSUPPORTED)),
        ("PS_ERR_INTERNAL", i128::from(PS_ERR_INTERNAL)),
        ("PS_FORMAT_RGBA8_PREMUL", i128::from(PS_FORMAT_RGBA8_PREMUL)),
        ("PS_RENDER_ANTIALIAS", i128::from(PS_RENDER_ANTIALIAS)),
        (
            "PS_RENDER_TRANSPARENT_BACKGROUND",
            i128::from(PS_RENDER_TRANSPARENT_BACKGROUND),
        ),
        (
            "PS_ISLAND_INCLUDE_BACKDROP",
            i128::from(PS_ISLAND_INCLUDE_BACKDROP),
        ),
        (
            "PS_DEGRADED_LAYER_DEPTH",
            i128::from(PS_DEGRADED_LAYER_DEPTH),
        ),
        (
            "PS_DEGRADED_LAYER_PIXELS",
            i128::from(PS_DEGRADED_LAYER_PIXELS),
        ),
        (
            "PS_DEGRADED_EFFECT_RADIUS",
            i128::from(PS_DEGRADED_EFFECT_RADIUS),
        ),
        ("PS_CPU_SSE2", i128::from(PS_CPU_SSE2)),
        ("PS_CPU_SSE41", i128::from(PS_CPU_SSE41)),
        ("PS_CPU_AVX2", i128::from(PS_CPU_AVX2)),
        ("PS_CPU_AVX512", i128::from(PS_CPU_AVX512)),
        ("PS_CPU_NEON", i128::from(PS_CPU_NEON)),
        ("PS_CPU_SIMD128", i128::from(PS_CPU_SIMD128)),
    ]
}

#[test]
fn header_constants_equal_the_rust_constants() {
    let header = parse_header_constants(HEADER);
    for (name, value) in rust_constants() {
        assert_eq!(
            header.get(name),
            Some(&value),
            "{name} in powersharp_render.h"
        );
    }
}

#[test]
fn header_constants_equal_the_spec_literals() {
    // Literals from spec 26 sections 3.2 and 6.2, so that a typo made in the header and in Rust together cannot pass.
    let header = parse_header_constants(HEADER);
    let literals: [(&str, i128); 9] = [
        ("PS_ABI_MAJOR", 1),
        ("PS_ABI_MINOR", 0),
        ("PS_OK", 0),
        ("PS_ERR_ABI_MISMATCH", -2),
        ("PS_ERR_UNSUPPORTED", -9),
        ("PS_ERR_INTERNAL", -10),
        ("PS_CPU_AVX512", 8),
        ("PS_CPU_NEON", 1 << 16),
        ("PS_CPU_SIMD128", 1 << 24),
    ];
    for (name, value) in literals {
        assert_eq!(
            header.get(name),
            Some(&value),
            "{name} in powersharp_render.h"
        );
    }
}

#[test]
fn every_numeric_constant_of_the_header_has_a_rust_counterpart() {
    // A constant added to the header without a Rust definition is drift waiting to happen.
    let known: Vec<&str> = rust_constants().iter().map(|(name, _)| *name).collect();
    let header = parse_header_constants(HEADER);
    let unchecked: Vec<&String> = header
        .keys()
        .filter(|name| !known.contains(&name.as_str()))
        .collect();
    assert!(
        unchecked.is_empty(),
        "constants of the header without a Rust counterpart: {unchecked:?}"
    );
}
