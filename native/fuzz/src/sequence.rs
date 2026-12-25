//! The functions of the table in any order, as a caller with bugs would use them (FR-NAT-024, FR-NAT-032).
//!
//! A handle is a live one, null, one of the other kind, or a block of memory that is no handle. Never one that was freed: that is
//! a bug that the core cannot find. Sizes of structs, limits, pictures and pointers to results are right or wrong as well, and
//! for each call it is known which statuses are right. Half of the contexts and of the calls that draw have no mistake, because with
//! one in nearly every call the core would hardly ever draw.

use core::ffi::{c_char, c_void};
use core::ptr;

use powersharp_render::abi_types::{
    PS_ERR_CALLBACK, PS_ERR_CANCELLED, PS_ERR_DECODE, PS_ERR_INVALID_ARGUMENT, PS_ERR_LIMIT,
    PS_ERR_UNSUPPORTED, PS_ERR_UNSUPPORTED_VERSION, PS_OK, PsCallbacks, PsContext,
    PsContextOptions, PsDisplayList, PsImageDesc, PsIslandParams, PsPathSink, PsRenderParams,
    PsRenderResult, PsStatus,
};

use crate::api::{Recorder, check, table};
use crate::budget_alloc::within;
use crate::generate::scene;
use crate::pixels::{Description, affordable, check_refusal, fill};
use crate::source::Source;

/// The most memory of a context.
const BUDGET: usize = 16 << 20;
/// The most calls of an input.
const CALLS: usize = 24;
/// The most live handles of a kind.
const HANDLES: usize = 3;
/// What a call has not written.
const UNTOUCHED: u8 = 0xA5;
/// What the core says without a context.
const NO_CONTEXT: usize = "no context".len();
/// The first bytes of a block that is no handle: nothing, and what the core writes over a handle that it frees.
const FOREIGN: [u64; 2] = [0, 0xDEAD_5053_DEAD_5053];

/// A live context with its limit of pixels.
#[derive(Debug, Clone, Copy)]
struct Live {
    context: *mut PsContext,
    max_pixels: u64,
}

/// The handles of a caller.
struct Caller {
    contexts: Vec<Live>,
    lists: Vec<*mut PsDisplayList>,
    foreign: [Box<[u64; 64]>; 2],
}

/// Runs the calls that an input describes.
pub fn run(input: &[u8]) {
    let mut source = Source::new(input);
    let mut caller = Caller {
        contexts: Vec::new(),
        lists: Vec::new(),
        foreign: FOREIGN.map(|tag| {
            let mut block = Box::new([0; 64]);
            block[0] = tag;
            block
        }),
    };
    // Every context has a budget of its own.
    within(BUDGET * HANDLES, || {
        caller.create(&mut Source::new(&[]));
        for _ in 0..=source.below(CALLS) {
            match source.below(16) {
                0 | 1 => caller.create(&mut source),
                2 => caller.destroy(&mut source),
                3..=5 => caller.load(&mut source),
                6 => caller.release(&mut source),
                7..=9 => caller.render(&mut source, false),
                10 | 11 => caller.render(&mut source, true),
                12 => caller.resample(&mut source),
                13 => caller.blur(&mut source),
                14 => caller.sink(&mut source),
                _ => caller.last_error(&mut source),
            }
        }
        caller.end(source.flag());
    });
    assert!(
        caller
            .foreign
            .iter()
            .zip(FOREIGN)
            .all(|(block, tag)| { block[0] == tag && block[1..].iter().all(|&word| word == 0) }),
        "a block that is no handle was written"
    );
}

impl Caller {
    /// A pointer that is no live handle of a kind: null, a handle of the other kind when there is one, or a foreign block.
    fn wrong(&mut self, source: &mut Source<'_>, other: *mut c_void) -> *mut c_void {
        match source.below(4) {
            0 => ptr::null_mut(),
            1 | 2 if !other.is_null() => other,
            kind => self.foreign[kind & 1].as_mut_ptr().cast(),
        }
    }

    /// A context, mostly a live one; `None` beside a pointer that is none.
    fn context(&mut self, source: &mut Source<'_>) -> (*mut PsContext, Option<Live>) {
        if source.below(8) != 7 && !self.contexts.is_empty() {
            let live = self.contexts[source.below(self.contexts.len())];
            return (live.context, Some(live));
        }
        let other = self
            .lists
            .first()
            .map_or(ptr::null_mut(), |list| list.cast());
        (self.wrong(source, other).cast(), None)
    }

    /// A list, mostly a live one, and whether it is one.
    fn list(&mut self, source: &mut Source<'_>) -> (*mut PsDisplayList, bool) {
        if source.below(8) != 7 && !self.lists.is_empty() {
            return (self.lists[source.below(self.lists.len())], true);
        }
        let other = self
            .contexts
            .first()
            .map_or(ptr::null_mut(), |live| live.context.cast());
        (self.wrong(source, other).cast(), false)
    }

    fn create(&mut self, source: &mut Source<'_>) {
        let mut none = Source::new(&[]);
        let is_right = source.flag();
        let max_threads = match source.below(8) {
            7 => source.word(),
            other => other as u32 % 4,
        };
        let simd_override = match source.below(8) {
            0..=4 => 0,
            5 => 1,
            6 => 2 + source.below(4) as u32,
            _ => source.word(),
        };
        // An input that is at its end makes no mistakes.
        let choices = if is_right { &mut none } else { &mut *source };
        let size = choices.struct_size(size_of::<PsContextOptions>());
        let radius = if choices.below(8) == 7 {
            choices.any_number()
        } else {
            100.0
        };
        let max_pixels = [1 << 16, 1 << 16, 1 << 10, 1][choices.below(4)];
        let mut limit = |usual: u32| match choices.below(4) {
            3 => choices.word(),
            2 => choices.below(4) as u32,
            _ => usual,
        };
        let options = PsContextOptions {
            size,
            max_threads,
            max_pixels,
            max_layer_depth: limit(0),
            max_layer_pixels: u64::from(limit(0)),
            max_island_pixels: max_pixels,
            memory_budget_bytes: [BUDGET, BUDGET, BUDGET, 1 << 20, 1 << 14, 1]
                [limit(0) as usize % 6] as u64,
            max_effect_radius_px: radius,
            simd_override,
            max_display_list_commands: limit(0),
            max_display_list_path_points: limit(0),
            max_display_list_resources_per_kind: limit(0),
            max_sub_list_depth: limit(0),
        };
        let mut refusals = Vec::new();
        if (size as usize) < size_of::<PsContextOptions>()
            || max_threads > 64
            || !radius.is_finite()
            || radius < 0.0
            || simd_override > 5
        {
            refusals.push(PS_ERR_INVALID_ARGUMENT);
        }
        let pointers = choices.below(32);
        let options_pointer = if pointers == 31 {
            ptr::null()
        } else {
            &raw const options
        };
        if pointers >= 30 {
            refusals.push(PS_ERR_INVALID_ARGUMENT);
        }
        let mut made: *mut PsContext = ptr::null_mut();
        let out = if pointers == 30 {
            ptr::null_mut()
        } else {
            &raw mut made
        };
        // SAFETY: both pointers are null or valid.
        let status = check(unsafe { (table().context_create)(options_pointer, out) });
        assert_eq!(status == PS_OK, !made.is_null(), "status {status}");
        if (2..=5).contains(&simd_override) {
            // Not every computer has the instructions, and this is found before or after the other mistakes.
            assert!(
                status == PS_ERR_UNSUPPORTED
                    || refusals.contains(&status)
                    || (status == PS_OK && refusals.is_empty()),
                "status {status}"
            );
        } else if refusals.is_empty() {
            assert_eq!(status, PS_OK);
        } else {
            assert!(refusals.contains(&status), "status {status}");
        }
        if status == PS_OK {
            let live = Live {
                context: made,
                max_pixels,
            };
            if self.contexts.len() < HANDLES {
                self.contexts.push(live);
            } else {
                let old = core::mem::replace(&mut self.contexts[source.below(HANDLES)], live);
                // SAFETY: the context is live, and nobody has it any more.
                unsafe { (table().context_destroy)(old.context) };
            }
        }
    }

    fn destroy(&mut self, source: &mut Source<'_>) {
        let (context, live) = self.context(source);
        // SAFETY: a live context, which is not used again, or a pointer to readable memory that is none.
        unsafe { (table().context_destroy)(context) };
        if live.is_some() {
            self.contexts.retain(|other| other.context != context);
        }
    }

    fn release(&mut self, source: &mut Source<'_>) {
        let (list, is_live) = self.list(source);
        // SAFETY: as in `destroy`.
        unsafe { (table().display_list_release)(list) };
        if is_live {
            self.lists.retain(|&other| other != list);
        }
    }

    /// After a call that failed the context has a text, and after one that did not it is as it was.
    fn check_text(live: Option<Live>, status: PsStatus) {
        if let (Some(live), true) = (live, status != PS_OK) {
            // SAFETY: a live context, and no buffer.
            let length = unsafe { (table().last_error)(live.context, ptr::null_mut(), 0) };
            assert!(length > 0, "status {status} has no text");
        }
    }

    fn load(&mut self, source: &mut Source<'_>) {
        let (context, live) = self.context(source);
        let pointers = source.below(32);
        let mut length = None;
        let bytes = match source.below(8) {
            6 => (0..source.below(64)).map(|_| source.byte()).collect(),
            7 => {
                // The core has to refuse the length before it reads anything.
                length = Some(isize::MAX as usize + 1 + source.word() as usize);
                vec![0; 16]
            }
            _ => scene(source),
        };
        let mut refusals = Vec::new();
        if live.is_none() || pointers >= 30 {
            refusals.push(PS_ERR_INVALID_ARGUMENT);
        }
        if length.is_some() {
            refusals.push(PS_ERR_LIMIT);
        }
        let data = if pointers == 31 {
            ptr::null()
        } else {
            bytes.as_ptr()
        };
        // A stale value has to be gone after a call that failed.
        let mut list: *mut PsDisplayList = ptr::dangling_mut();
        let out = if pointers == 30 {
            ptr::null_mut()
        } else {
            &raw mut list
        };
        // SAFETY: the handle is live or points to readable memory, and the other pointers are null or valid, but for the length
        // that is refused.
        let status = check(unsafe {
            (table().display_list_load)(context, data, length.unwrap_or(bytes.len()), out)
        });
        if refusals.is_empty() {
            assert!(
                [
                    PS_OK,
                    PS_ERR_DECODE,
                    PS_ERR_LIMIT,
                    PS_ERR_UNSUPPORTED,
                    PS_ERR_UNSUPPORTED_VERSION
                ]
                .contains(&status),
                "status {status}"
            );
        } else {
            assert!(refusals.contains(&status), "status {status}");
        }
        if pointers != 30 {
            assert_eq!(status == PS_OK, !list.is_null(), "status {status}");
        }
        Self::check_text(live, status);
        if status == PS_OK {
            if self.lists.len() < HANDLES {
                self.lists.push(list);
            } else {
                let old = core::mem::replace(&mut self.lists[source.below(HANDLES)], list);
                // SAFETY: the list is live, and nobody has it any more.
                unsafe { (table().display_list_release)(old) };
            }
        }
    }

    fn render(&mut self, source: &mut Source<'_>, is_island: bool) {
        let (context, live) = self.context(source);
        let (list, is_list) = self.list(source);
        let max_pixels = live.map_or(1, |live| live.max_pixels);
        let mut none = Source::new(&[]);
        let is_right = source.flag();
        let target = if is_right {
            Description::right(source, max_pixels)
        } else {
            Description::new(source, max_pixels)
        };
        let mut refusals = target.refusals.clone();
        let mut refuse = |is_wrong: bool| {
            if is_wrong {
                refusals.push(PS_ERR_INVALID_ARGUMENT);
            }
        };
        refuse(live.is_none() || !is_list);

        let mut transform = source.matrix();
        let flags = source.word();
        let layer_command_index = if source.flag() {
            source.below(16) as i32
        } else {
            -1
        };
        let failing_call = if source.below(8) == 7 {
            1 + source.below(3)
        } else {
            0
        };
        let cancel = i32::from(source.below(8) == 7);
        let has_flag = source.flag();
        let mut before = vec![0; target.memory()];
        fill(source, &mut before);

        // An input that is at its end makes no mistakes.
        let source = if is_right { &mut none } else { source };
        if source.below(16) == 15 {
            transform[source.below(6)] = source.any_number();
        }
        refuse(transform.iter().any(|value| !value.is_finite()));
        let page = PsRenderParams {
            size: source.struct_size(size_of::<PsRenderParams>()),
            flags,
            device_transform: transform,
            interpolation_override: if source.below(16) == 15 {
                source.word()
            } else {
                source.below(5) as u32
            },
        };
        let island = PsIslandParams {
            size: source.struct_size(size_of::<PsIslandParams>()),
            flags: page.flags,
            layer_command_index,
            device_transform: transform,
        };
        let has_params = source.below(32) != 31;
        refuse(!has_params);
        if is_island {
            refuse((island.size as usize) < size_of::<PsIslandParams>());
        } else {
            refuse(
                (page.size as usize) < size_of::<PsRenderParams>()
                    || page.interpolation_override > 4,
            );
        }

        let mut recorder = Recorder {
            failing_call,
            ..Recorder::default()
        };
        let mut callbacks = PsCallbacks {
            size: source.struct_size(size_of::<PsCallbacks>()),
            cancel_flag: if has_flag {
                &raw const cancel
            } else {
                ptr::null()
            },
            ..recorder.callbacks()
        };
        let mut has_callbacks = true;
        match source.below(32) {
            28 => callbacks.get_image = None,
            29 => callbacks.release_image = None,
            30 => callbacks.get_glyph_outline = None,
            31 => has_callbacks = false,
            _ => {}
        }
        refuse(
            !has_callbacks
                || (callbacks.size as usize) < size_of::<PsCallbacks>()
                || callbacks.get_image.is_none()
                || callbacks.release_image.is_none()
                || callbacks.get_glyph_outline.is_none(),
        );
        let is_cancelled = cancel != 0 && !callbacks.cancel_flag.is_null();
        let mut result = PsRenderResult {
            size: source.struct_size(size_of::<PsRenderResult>()),
            degraded_flags: 0,
        };
        let has_result = source.below(4) != 3;
        refuse(has_result && (result.size as usize) < size_of::<PsRenderResult>());

        let mut memory = before.clone();
        let has_target = source.below(32) != 31;
        refuse(!has_target);
        let mut surface = target.surface(memory.as_mut_ptr());
        let surface = if has_target {
            &raw mut surface
        } else {
            ptr::null_mut()
        };
        let callbacks = if has_callbacks {
            &raw const callbacks
        } else {
            ptr::null()
        };
        let result = if has_result {
            &raw mut result
        } else {
            ptr::null_mut()
        };
        // SAFETY: the handles are live or point to readable memory; the other pointers are null or valid for the call, but for
        // the memory of a target that is refused.
        let status = check(unsafe {
            if is_island {
                let params = if has_params {
                    &raw const island
                } else {
                    ptr::null()
                };
                (table().render_island)(context, list, params, callbacks, surface, result)
            } else {
                let params = if has_params {
                    &raw const page
                } else {
                    ptr::null()
                };
                (table().render_page)(context, list, params, callbacks, surface, result)
            }
        });
        assert_eq!(recorder.live_pictures, 0, "pictures were not released");
        if refusals.is_empty() {
            let is_right = match status {
                PS_OK | PS_ERR_LIMIT | PS_ERR_UNSUPPORTED => true,
                PS_ERR_CANCELLED => is_cancelled,
                PS_ERR_CALLBACK => recorder.failing_call != 0 || recorder.has_sent_invalid,
                // The command does not open a layer, or a transform has a number that is too large.
                PS_ERR_INVALID_ARGUMENT => is_island,
                _ => false,
            };
            assert!(is_right, "status {status}");
            assert!(
                target.is_same_outside(0, &before, &memory),
                "bytes outside the target were written"
            );
        } else {
            // An island can have a wrong layer too.
            assert!(
                refusals.contains(&status) || (is_island && status == PS_ERR_INVALID_ARGUMENT),
                "status {status}"
            );
            assert!(memory == before, "a refused call wrote to the target");
        }
        Self::check_text(live, status);
    }

    fn resample(&mut self, source: &mut Source<'_>) {
        let (context, live) = self.context(source);
        let max_pixels = live.map_or(1, |live| live.max_pixels);
        let (from, to) = (
            Description::new(source, max_pixels),
            Description::new(source, max_pixels),
        );
        let filter = source.below(7) as u32;
        let mut refusals = [&from.refusals[..], &to.refusals].concat();
        if live.is_none() || filter > 5 || from.is_empty() || to.is_empty() {
            refusals.push(PS_ERR_INVALID_ARGUMENT);
        }
        let mut pixels = vec![0; from.memory()];
        fill(source, &mut pixels);
        let mut memory = vec![UNTOUCHED; to.memory()];
        let image = from.surface(pixels.as_mut_ptr());
        let image = PsImageDesc {
            pixels: image.pixels,
            width: image.width,
            height: image.height,
            stride: image.stride,
            format: image.format,
        };
        let mut surface = to.surface(memory.as_mut_ptr());
        // SAFETY: as in `render`.
        let status = check(unsafe { (table().resample)(context, &image, &mut surface, filter) });
        check_refusal(status, &refusals, "resample");
        assert!(
            status == PS_OK || memory.iter().all(|&byte| byte == UNTOUCHED),
            "a refused call wrote to the target"
        );
        Self::check_text(live, status);
    }

    fn blur(&mut self, source: &mut Source<'_>) {
        let (context, live) = self.context(source);
        let image = Description::new(source, live.map_or(1, |live| live.max_pixels));
        let (sigma_x, sigma_y) = (
            affordable(source.any_number(), image.height),
            affordable(source.any_number(), image.width),
        );
        let mut refusals = image.refusals.clone();
        if live.is_none()
            || [sigma_x, sigma_y]
                .iter()
                .any(|value| !value.is_finite() || *value < 0.0)
        {
            refusals.push(PS_ERR_INVALID_ARGUMENT);
        }
        let mut before = vec![0; image.memory()];
        fill(source, &mut before);
        let mut memory = before.clone();
        let mut surface = image.surface(memory.as_mut_ptr());
        // SAFETY: as in `render`.
        let status = check(unsafe { (table().blur)(context, &mut surface, sigma_x, sigma_y) });
        check_refusal(status, &refusals, "blur");
        assert!(
            status == PS_OK || memory == before,
            "a refused call changed the picture"
        );
        Self::check_text(live, status);
    }

    fn last_error(&mut self, source: &mut Source<'_>) {
        let (context, live) = self.context(source);
        let mut buffer = [UNTOUCHED; 300];
        let capacity = if source.flag() {
            source.below(16)
        } else {
            source.below(256)
        };
        let is_null = source.below(8) == 7;
        let start = if is_null {
            ptr::null_mut()
        } else {
            buffer.as_mut_ptr().cast::<c_char>()
        };
        // SAFETY: a live context or readable memory, and null or a buffer that is larger than it says.
        let length = unsafe { (table().last_error)(context, start, capacity) };
        if live.is_none() {
            assert_eq!(length, NO_CONTEXT);
        }
        let written = if is_null || capacity == 0 {
            0
        } else {
            let text = buffer
                .iter()
                .position(|&byte| byte == 0)
                .expect("the text ends with 0");
            assert!(
                text <= length && text < capacity,
                "{text} bytes of {length} in {capacity}"
            );
            // It is cut only where it has to be, by at most the rest of a character.
            assert!(
                text == length || text + 4 >= capacity,
                "{text} bytes of {length} in {capacity}"
            );
            assert!(
                core::str::from_utf8(&buffer[..text]).is_ok(),
                "the text is not UTF-8"
            );
            text + 1
        };
        assert!(
            buffer[written..].iter().all(|&byte| byte == UNTOUCHED),
            "more than the text was written"
        );
    }

    /// Writes an outline into what is no sink: null, a context, a list or a foreign block. The core has to leave it as it is, which
    /// the later calls with the handle show.
    fn sink(&mut self, source: &mut Source<'_>) {
        let context = self.contexts.first().map(|live| live.context.cast());
        let list = self.lists.first().map(|list| list.cast());
        let other = if source.flag() { context } else { list };
        let sink: *mut PsPathSink = self.wrong(source, other.unwrap_or(ptr::null_mut())).cast();
        for _ in 0..=source.below(4) {
            let [a, b, c, d, e, f] = core::array::from_fn(|_| source.any_number());
            // SAFETY: a live handle, or a pointer to readable memory that is none.
            unsafe {
                match source.below(5) {
                    0 => (table().path_sink_move_to)(sink, a, b),
                    1 => (table().path_sink_line_to)(sink, a, b),
                    2 => (table().path_sink_quad_to)(sink, a, b, c, d),
                    3 => (table().path_sink_cubic_to)(sink, a, b, c, d, e, f),
                    _ => (table().path_sink_close)(sink),
                }
            }
        }
    }

    /// Frees everything: lists first, or the contexts that made them.
    fn end(&mut self, contexts_first: bool) {
        for turn in [contexts_first, !contexts_first] {
            if turn {
                for live in self.contexts.drain(..) {
                    // SAFETY: the context is live and destroyed once.
                    unsafe { (table().context_destroy)(live.context) };
                }
            } else {
                for list in self.lists.drain(..) {
                    // SAFETY: the list is live and released once.
                    unsafe { (table().display_list_release)(list) };
                }
            }
        }
    }
}
