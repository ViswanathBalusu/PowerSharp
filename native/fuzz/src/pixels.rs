//! Pictures with right and wrong descriptions, and the calls `resample` and `blur` on them.
//!
//! What is wrong with a description is worked out here a second time, from the text of the ABI. A description that has to be
//! refused may promise more memory than there is: the core has to find out before it reads any of it. The memory of all others is
//! exactly as large as they say, so a sanitizer finds an access outside it, and the bytes between the rows are checked.

use core::ptr;

use powersharp_render::abi_types::{
    PS_ERR_INVALID_ARGUMENT, PS_ERR_LIMIT, PS_FORMAT_RGBA8_PREMUL, PS_OK, PsContext,
    PsContextOptions, PsImageDesc, PsStatus, PsSurfaceDesc,
};

use crate::api::{check, table};
use crate::budget_alloc::within;
use crate::source::Source;
use crate::targets::options;

/// The memory of a context.
const BUDGET: usize = 16 << 20;
/// The most pixels of a picture that the core may take.
const MAX_PIXELS: u64 = 1 << 16;
/// The most bytes that a picture with a wide stride gets.
const MOST_BYTES: u128 = 4 << 20;
/// The memory behind a description that has to be refused.
const SHORT: usize = 64;

/// What a caller says about a picture, and which statuses are right for it.
#[derive(Debug, Clone)]
pub(crate) struct Description {
    pub(crate) width: u32,
    pub(crate) height: u32,
    pub(crate) stride: usize,
    pub(crate) format: u32,
    pub(crate) is_null: bool,
    /// The refusals that are right; a call may give any of them, because it checks one after the other.
    pub(crate) refusals: Vec<PsStatus>,
}

impl Description {
    /// A description: mostly a right one of a small picture.
    pub(crate) fn new(source: &mut Source<'_>, max_pixels: u64) -> Self {
        let (width, height) = (side(source), side(source));
        let row = width as usize * 4;
        let stride = match source.below(16) {
            0..=7 => row,
            8..=11 => row + source.below(40),
            12 => row + source.word() as usize % 4096,
            13 => row.saturating_sub(1 + source.below(4)),
            14 => source.word() as usize,
            _ => usize::MAX - source.below(256),
        };
        let format = match source.below(32) {
            31 => source.word(),
            _ => PS_FORMAT_RGBA8_PREMUL,
        };
        let mut made = Self {
            width,
            height,
            stride,
            format,
            is_null: source.below(32) == 31,
            refusals: Vec::new(),
        };
        if made.bytes() > MOST_BYTES && made.find_refusals(max_pixels).is_empty() {
            made.stride = row;
        }
        made.refusals = made.find_refusals(max_pixels);
        made
    }

    /// A right description of a picture with at most this many pixels.
    pub(crate) fn right(source: &mut Source<'_>, max_pixels: u64) -> Self {
        let most = max_pixels.clamp(1, MAX_PIXELS) as u32;
        let width = (1 + u32::from(source.byte())).min(most);
        Self {
            width,
            height: (1 + u32::from(source.byte())).min(most / width),
            stride: width as usize * 4 + source.below(3) * 5,
            format: PS_FORMAT_RGBA8_PREMUL,
            is_null: false,
            refusals: Vec::new(),
        }
    }

    pub(crate) const fn is_empty(&self) -> bool {
        self.width == 0 || self.height == 0
    }

    /// The bytes from the first to the last pixel.
    fn bytes(&self) -> u128 {
        if self.is_empty() {
            return 0;
        }
        u128::from(self.height - 1) * self.stride as u128 + u128::from(self.width) * 4
    }

    fn find_refusals(&self, max_pixels: u64) -> Vec<PsStatus> {
        let is_invalid = self.format != PS_FORMAT_RGBA8_PREMUL
            || (self.is_null && !self.is_empty())
            || (self.stride as u128) < u128::from(self.width) * 4;
        let is_too_large = self.bytes() > isize::MAX as u128
            || u64::from(self.width) * u64::from(self.height) > max_pixels;
        let mut refusals = Vec::new();
        if is_invalid {
            refusals.push(PS_ERR_INVALID_ARGUMENT);
        }
        if is_too_large {
            refusals.push(PS_ERR_LIMIT);
        }
        refusals
    }

    /// The memory of the picture. A refused one has less than it says, but never none.
    pub(crate) fn memory(&self) -> usize {
        if self.refusals.is_empty() {
            self.bytes() as usize
        } else {
            SHORT
        }
    }

    pub(crate) fn surface(&self, pixels: *mut u8) -> PsSurfaceDesc {
        PsSurfaceDesc {
            pixels: if self.is_null {
                ptr::null_mut()
            } else {
                pixels
            },
            width: self.width,
            height: self.height,
            stride: self.stride,
            format: self.format,
        }
    }

    fn image(&self, pixels: *const u8) -> PsImageDesc {
        PsImageDesc {
            pixels: if self.is_null { ptr::null() } else { pixels },
            width: self.width,
            height: self.height,
            stride: self.stride,
            format: self.format,
        }
    }

    /// Whether two memories are the same outside the rows of this picture, the first of which starts at `start`.
    pub(crate) fn is_same_outside(&self, start: usize, before: &[u8], after: &[u8]) -> bool {
        let row = self.width as usize * 4;
        before
            .iter()
            .zip(after)
            .enumerate()
            .all(|(at, (old, new))| {
                let is_inside = !self.is_empty()
                    && at.checked_sub(start).is_some_and(|at| {
                        at / self.stride < self.height as usize && at % self.stride < row
                    });
                is_inside || old == new
            })
    }
}

/// A width or a height: mostly small, sometimes 0 or any number.
fn side(source: &mut Source<'_>) -> u32 {
    match source.below(16) {
        0..=9 => 1 + source.below(48) as u32,
        10..=12 => 1 + u32::from(source.byte()) * 3,
        13 => 1 + (source.word() & 0x3_FFFF),
        14 => 0,
        _ => source.word(),
    }
}

/// Fills a memory with pixels. Mostly they are premultiplied, as the ABI asks for; others may give any picture, but nothing worse.
pub(crate) fn fill(source: &mut Source<'_>, pixels: &mut [u8]) {
    let kind = source.below(4);
    let mut state = u64::from(source.word()) | 1 << 40;
    for pixel in pixels.chunks_mut(4) {
        state ^= state << 13;
        state ^= state >> 7;
        state ^= state << 17;
        let bytes = (state as u32).to_le_bytes();
        let alpha = match kind {
            0 => 255,
            1 => bytes[3],
            _ => 255 * (bytes[3] & 1),
        };
        for (channel, value) in pixel.iter_mut().enumerate() {
            *value = match (kind, channel) {
                (3, _) => bytes[channel],
                (_, 3) => alpha,
                _ => (u32::from(bytes[channel]) * u32::from(alpha) / 255) as u8,
            };
        }
    }
}

/// Runs a call with a context of its own.
fn with_context(scalar: bool, call: impl FnOnce(*mut PsContext) -> PsStatus) -> PsStatus {
    within(BUDGET, || {
        let options = PsContextOptions {
            max_pixels: MAX_PIXELS,
            simd_override: u32::from(scalar),
            ..options(BUDGET)
        };
        let mut context = ptr::null_mut();
        // SAFETY: valid options and a valid out pointer.
        let made = unsafe { (table().context_create)(&options, &mut context) };
        assert_eq!(made, PS_OK);
        let status = check(call(context));
        // SAFETY: a live context, and no buffer.
        let text = unsafe { (table().last_error)(context, ptr::null_mut(), 0) };
        assert_eq!(
            text == 0,
            status == PS_OK,
            "status {status}, {text} bytes of text"
        );
        // SAFETY: the context is live and destroyed once.
        unsafe { (table().context_destroy)(context) };
        status
    })
}

/// Checks a status against the refusals that are right for the arguments.
pub(crate) fn check_refusal(status: PsStatus, refusals: &[PsStatus], what: &str) {
    if refusals.is_empty() {
        // The buffers of a large picture can be above the memory budget.
        assert!(
            status == PS_OK || status == PS_ERR_LIMIT,
            "{what}: status {status}"
        );
    } else {
        assert!(
            refusals.contains(&status),
            "{what}: status {status} and not one of {refusals:?}"
        );
    }
}

/// Scales a picture to another size, with the kernels of the computer and with the scalar ones, which give the same pixels.
pub fn resample(input: &[u8]) {
    let mut choices = Source::new(input);
    let from = Description::new(&mut choices, MAX_PIXELS);
    let to = Description::new(&mut choices, MAX_PIXELS);
    let filter = match choices.below(16) {
        15 => choices.word(),
        other => other as u32 % 7,
    };
    // Mostly the target is behind the source; else it begins somewhere in it, or in front of it.
    let gap = match choices.below(8) {
        6 => Some(choices.word() as usize % (from.memory() + 1)),
        _ => None,
    };
    let is_swapped = choices.below(8) == 7;
    let (read, written, length) = match gap {
        Some(offset) => (0, offset, from.memory().max(offset + to.memory())),
        None if is_swapped => (to.memory(), 0, from.memory() + to.memory()),
        None => (0, from.memory(), from.memory() + to.memory()),
    };
    let mut refusals = [&from.refusals[..], &to.refusals].concat();
    if from.is_empty() || to.is_empty() || filter > 5 {
        refusals.push(PS_ERR_INVALID_ARGUMENT);
    }
    if read < written + to.memory() && written < read + from.memory() {
        refusals.push(PS_ERR_INVALID_ARGUMENT);
    }
    let mut before = vec![0; length];
    fill(&mut choices, &mut before);

    let run = |scalar: bool| {
        let mut memory = before.clone();
        let start = memory.as_mut_ptr();
        // SAFETY: both offsets are within the memory or at its end.
        let (source, mut target) =
            unsafe { (from.image(start.add(read)), to.surface(start.add(written))) };
        let status = with_context(scalar, |context| {
            // SAFETY: a live context, and descriptions whose memory is there, or which have to be refused before it is used.
            unsafe { (table().resample)(context, &source, &mut target, filter) }
        });
        check_refusal(status, &refusals, "resample");
        if status == PS_OK {
            assert!(
                to.is_same_outside(written, &before, &memory),
                "bytes outside the target were written"
            );
        } else {
            assert!(memory == before, "a refused call wrote to the target");
        }
        (status, memory)
    };
    assert!(run(false) == run(true), "the kernels give other pixels");
}

/// A standard deviation that takes no longer than a fuzzer waits. A line costs its samples and those that a pixel of it needs, so a
/// call with many lines and a large deviation runs for minutes: it is as slow as the text of the contract lets it be, and the caller
/// bounds it (`RasterLimits.MaxEffectRadiusPoints` of the managed side). Large values stay in pictures of few lines.
pub(crate) fn affordable(sigma: f32, lines: u32) -> f32 {
    /// The most samples that all lines take together.
    const MOST: f32 = (1 << 20) as f32;
    let largest = MOST / (6.0 * lines.max(1) as f32);
    if sigma.is_finite() && sigma.abs().min(65_536.0) > largest {
        sigma % largest
    } else {
        sigma
    }
}

/// Blurs a picture, with the kernels of the computer and with the scalar ones, which give the same pixels.
pub fn blur(input: &[u8]) {
    let mut choices = Source::new(input);
    let image = Description::new(&mut choices, MAX_PIXELS);
    let mut sigma = || {
        let value = choices.any_number();
        if choices.flag() {
            value.abs() / 16.0
        } else {
            value
        }
    };
    let (sigma_x, sigma_y) = (sigma(), sigma());
    let (sigma_x, sigma_y) = (
        affordable(sigma_x, image.height),
        affordable(sigma_y, image.width),
    );
    let mut refusals = image.refusals.clone();
    if [sigma_x, sigma_y]
        .iter()
        .any(|value| !value.is_finite() || *value < 0.0)
    {
        refusals.push(PS_ERR_INVALID_ARGUMENT);
    }
    let mut before = vec![0; image.memory()];
    fill(&mut choices, &mut before);

    let run = |scalar: bool| {
        let mut memory = before.clone();
        let mut surface = image.surface(memory.as_mut_ptr());
        let status = with_context(scalar, |context| {
            // SAFETY: as in `resample`.
            unsafe { (table().blur)(context, &mut surface, sigma_x, sigma_y) }
        });
        check_refusal(status, &refusals, "blur");
        if status == PS_OK {
            assert!(
                image.is_same_outside(0, &before, &memory),
                "bytes outside the picture were written"
            );
            assert!(
                sigma_x > 0.0 || sigma_y > 0.0 || memory == before,
                "a blur by nothing changed the picture"
            );
        } else {
            assert!(memory == before, "a refused call changed the picture");
        }
        (status, memory)
    };
    assert!(run(false) == run(true), "the kernels give other pixels");
}
