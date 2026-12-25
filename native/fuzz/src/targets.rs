//! What each target does with an input.

use powersharp_render::abi_types::{
    PS_ERR_ABI_MISMATCH, PS_ERR_CALLBACK, PS_ERR_CANCELLED, PS_ERR_DECODE, PS_ERR_INVALID_ARGUMENT,
    PS_ERR_LIMIT, PS_ERR_UNSUPPORTED, PS_ISLAND_INCLUDE_BACKDROP, PS_OK, PS_RENDER_ANTIALIAS,
    PS_RENDER_TRANSPARENT_BACKGROUND, PsContextOptions, PsStatus,
};

use crate::api::{Context, Part, Recorder, Target};
use crate::budget_alloc::within;
use crate::generate::scene;
use crate::source::Source;

/// The memory of a context for loading.
const LOAD_BUDGET: usize = 16 << 20;
/// The memory of a context for drawing.
const DRAW_BUDGET: usize = 64 << 20;
/// The side of the page that is drawn.
const SIDE: u32 = 256;

pub(crate) fn options(budget: usize) -> PsContextOptions {
    PsContextOptions {
        size: size_of::<PsContextOptions>() as u32,
        max_threads: 1,
        memory_budget_bytes: budget as u64,
        ..PsContextOptions::DEFAULT
    }
}

/// Loads any bytes as a display list.
pub fn decode(input: &[u8]) {
    within(LOAD_BUDGET, || {
        let context = Context::new(&options(LOAD_BUDGET)).expect("the options are valid");
        if let Err(status) = context.load(input) {
            assert!(
                ![
                    PS_ERR_INVALID_ARGUMENT,
                    PS_ERR_ABI_MISMATCH,
                    PS_ERR_CANCELLED,
                    PS_ERR_CALLBACK
                ]
                .contains(&status),
                "loading has no status {status}"
            );
        }
    });
}

/// Draws a list that is made from the input, and draws it again with the scalar kernels or on more threads, which gives the same
/// pixels (FR-NAT-151, FR-NAT-068).
pub fn render_commands(input: &[u8]) {
    let mut source = Source::new(input);
    let placement = source.matrix();
    let choices = source.byte();
    let padding = source.below(3) * 5;
    let failing_call = if source.below(16) == 15 {
        1 + source.below(4)
    } else {
        0
    };
    let (part, flags) = if choices & 1 == 0 {
        let interpolation = if choices & 2 == 0 {
            0
        } else {
            1 + (u32::from(choices) >> 6)
        };
        let background = if choices & 4 == 0 {
            0
        } else {
            PS_RENDER_TRANSPARENT_BACKGROUND
        };
        (Part::Page(interpolation), background)
    } else {
        let backdrop = if choices & 4 == 0 {
            0
        } else {
            PS_ISLAND_INCLUDE_BACKDROP
        };
        (Part::Island(source.below(24) as i32 - 1), backdrop)
    };
    // Only a page has this flag.
    let is_smooth = choices & 8 == 0 && matches!(part, Part::Page(_));
    let flags = flags | if is_smooth { PS_RENDER_ANTIALIAS } else { 0 };
    let bytes = scene(&mut source);

    let draw = |options: &PsContextOptions| {
        let mut recorder = Recorder {
            failing_call,
            ..Recorder::default()
        };
        let (status, pixels, error) = within(DRAW_BUDGET, || {
            let context = Context::new(options).expect("the options are valid");
            let list = context.load(&bytes).unwrap_or_else(|status| {
                panic!("the list is valid, but: {status}, {}", context.last_error())
            });
            let target = Target {
                width: SIDE,
                height: SIDE,
                padding,
            };
            let (status, pixels) =
                context.draw(&list, part, flags, placement, target, &mut recorder);
            (status, pixels, context.last_error())
        });
        check_draw(
            status,
            part,
            failing_call != 0 || recorder.has_sent_invalid,
            &error,
        );
        (status, pixels)
    };
    let first = draw(&options(DRAW_BUDGET));
    let second = match choices >> 4 & 3 {
        0 => draw(&PsContextOptions {
            simd_override: 1,
            ..options(DRAW_BUDGET)
        }),
        1 => draw(&PsContextOptions {
            max_threads: 3,
            ..options(DRAW_BUDGET)
        }),
        _ => return,
    };
    // After an error the pixels are not defined, and more threads need more memory.
    if first.0 == PS_OK && second.0 == PS_OK {
        assert!(first.1 == second.1, "the pixels differ");
    }
}

fn check_draw(status: PsStatus, part: Part, may_callback_fail: bool, error: &str) {
    let is_expected = match status {
        PS_OK | PS_ERR_LIMIT => true,
        PS_ERR_CALLBACK => may_callback_fail,
        // What the managed backend draws instead: too many layers or commands, a tile or a shape gradient that is too large
        // (FR-NAT-072). Not a picture that the page needs and that was not asked for, or a feature that is said to be there.
        PS_ERR_UNSUPPORTED => ![
            "was not requested",
            "not implemented",
            "not drawn by the core",
        ]
        .iter()
        .any(|bug| error.contains(bug)),
        // The command does not open a layer of the page, or a transform has a number that is too large.
        PS_ERR_INVALID_ARGUMENT => matches!(part, Part::Island(_)),
        _ => false,
    };
    assert!(is_expected, "drawing has no status {status}: {error}");
    assert!(status != PS_ERR_DECODE);
}
