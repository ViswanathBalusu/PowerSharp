//! The core through its C ABI, with callbacks that record what they are asked for.

use core::ffi::{c_char, c_void};
use core::ptr;
use core::sync::atomic::{AtomicU64, Ordering};

use powersharp_render::abi_types::{
    PS_ERR_CALLBACK, PS_FORMAT_RGBA8_PREMUL, PS_OK, PsApi, PsCallbacks, PsContext,
    PsContextOptions, PsDisplayList, PsImageDesc, PsIslandParams, PsPathSink, PsRenderParams,
    PsRenderResult, PsStatus, PsSurfaceDesc,
};
use powersharp_render::ps_get_api;

/// The lowest status that is defined, `PS_ERR_INTERNAL`.
const LAST_STATUS: PsStatus = -10;

/// How often each status came, by its number without the sign.
static SEEN: [AtomicU64; 10] = [const { AtomicU64::new(0) }; 10];

/// How often the calls that a target checks gave a status, since the program started. It tells a test that its inputs reach what
/// they are for.
#[must_use]
pub fn times(status: PsStatus) -> u64 {
    SEEN.get(status.unsigned_abs() as usize)
        .map_or(0, |count| count.load(Ordering::Relaxed))
}

/// The table of the library.
pub(crate) fn table() -> &'static PsApi {
    let mut out: *const PsApi = ptr::null();
    // SAFETY: `out` is a valid out pointer.
    assert_eq!(unsafe { ps_get_api(1, 0, &mut out) }, PS_OK);
    // SAFETY: after success it points to the immutable static table.
    unsafe { &*out }
}

/// Fails for a status that is not defined, and for `PS_ERR_INTERNAL`, which is a bug of the library by definition.
pub(crate) fn check(status: PsStatus) -> PsStatus {
    assert!(
        status <= PS_OK && status > LAST_STATUS,
        "the status is {status}"
    );
    SEEN[status.unsigned_abs() as usize].fetch_add(1, Ordering::Relaxed);
    status
}

/// A context.
#[derive(Debug)]
pub struct Context(*mut PsContext);

/// A display list that a context loaded.
#[derive(Debug)]
pub struct List(*mut PsDisplayList);

/// What the callbacks do, and what they were asked for.
#[derive(Debug, Default)]
pub struct Recorder {
    /// The number of the call that fails, counted from 1; 0 for none.
    pub failing_call: usize,
    /// Every call: a picture with its size, or an outline.
    pub calls: Vec<(u32, u32, u32)>,
    /// The pictures that the core has not given back.
    pub live_pictures: usize,
    /// Whether an outline was not valid, for which drawing has the status of a callback that failed.
    pub has_sent_invalid: bool,
}

/// Where a page or an island is drawn.
#[derive(Debug, Clone, Copy)]
pub struct Target {
    /// The width in pixels.
    pub width: u32,
    /// The height in pixels.
    pub height: u32,
    /// The bytes after each row that do not belong to the picture.
    pub padding: usize,
}

/// What is drawn.
#[derive(Debug, Clone, Copy)]
pub enum Part {
    /// The page, with the interpolation of `PsRenderParams`.
    Page(u32),
    /// The layer that a command opens, or the page for -1.
    Island(i32),
}

const PADDING: u8 = 0xA5;

impl Context {
    /// A context, or the status of the refusal.
    ///
    /// # Errors
    ///
    /// Returns the status when it is not `PS_OK`.
    pub fn new(options: &PsContextOptions) -> Result<Self, PsStatus> {
        let mut context = ptr::null_mut();
        // SAFETY: valid options and a valid out pointer.
        match check(unsafe { (table().context_create)(options, &mut context) }) {
            PS_OK => Ok(Self(context)),
            status => Err(status),
        }
    }

    /// Loads a list.
    ///
    /// # Errors
    ///
    /// Returns the status when it is not `PS_OK`.
    pub fn load(&self, bytes: &[u8]) -> Result<List, PsStatus> {
        let mut list = ptr::null_mut();
        // SAFETY: a live context, readable bytes and a valid out pointer.
        let status =
            unsafe { (table().display_list_load)(self.0, bytes.as_ptr(), bytes.len(), &mut list) };
        if check(status) == PS_OK {
            assert!(!list.is_null());
            return Ok(List(list));
        }
        assert!(list.is_null(), "a list with an error");
        assert!(!self.last_error().is_empty(), "status {status} has no text");
        Err(status)
    }

    /// The text of the latest error.
    #[must_use]
    pub fn last_error(&self) -> String {
        let mut buffer = [0_u8; 512];
        // SAFETY: a live context and a buffer of the length that is given.
        let length = unsafe {
            (table().last_error)(self.0, buffer.as_mut_ptr().cast::<c_char>(), buffer.len())
        };
        let end = length.min(buffer.len() - 1);
        core::str::from_utf8(&buffer[..end])
            .expect("the text is UTF-8")
            .to_owned()
    }

    /// Draws a part of a list on transparent pixels; the status and the pixels.
    pub fn draw(
        &self,
        list: &List,
        part: Part,
        flags: u32,
        transform: [f32; 6],
        target: Target,
        recorder: &mut Recorder,
    ) -> (PsStatus, Vec<u8>) {
        let row = target.width as usize * 4;
        let stride = row + target.padding;
        let mut pixels = vec![PADDING; stride * target.height as usize];
        for line in pixels.chunks_mut(stride) {
            line[..row].fill(0);
        }
        let mut surface = PsSurfaceDesc {
            pixels: pixels.as_mut_ptr(),
            width: target.width,
            height: target.height,
            stride,
            format: PS_FORMAT_RGBA8_PREMUL,
        };
        let callbacks = recorder.callbacks();
        let mut result = PsRenderResult {
            size: size_of::<PsRenderResult>() as u32,
            degraded_flags: 0,
        };
        let status = match part {
            Part::Page(interpolation_override) => {
                let params = PsRenderParams {
                    size: size_of::<PsRenderParams>() as u32,
                    flags,
                    device_transform: transform,
                    interpolation_override,
                };
                // SAFETY: live handles, valid structs, and a surface that describes `pixels`.
                unsafe {
                    (table().render_page)(
                        self.0,
                        list.0,
                        &params,
                        &callbacks,
                        &mut surface,
                        &mut result,
                    )
                }
            }
            Part::Island(layer_command_index) => {
                let params = PsIslandParams {
                    size: size_of::<PsIslandParams>() as u32,
                    flags,
                    layer_command_index,
                    device_transform: transform,
                };
                // SAFETY: as for a page.
                unsafe {
                    (table().render_island)(
                        self.0,
                        list.0,
                        &params,
                        &callbacks,
                        &mut surface,
                        &mut result,
                    )
                }
            }
        };
        assert_eq!(recorder.live_pictures, 0, "pictures were not released");
        assert!(
            pixels
                .chunks(stride)
                .all(|line| line[row..].iter().all(|&byte| byte == PADDING)),
            "bytes after a row were written"
        );
        (check(status), pixels)
    }
}

impl Drop for Context {
    fn drop(&mut self) {
        // SAFETY: the context is live and destroyed once.
        unsafe { (table().context_destroy)(self.0) };
    }
}

impl Drop for List {
    fn drop(&mut self) {
        // SAFETY: the list is live and released once.
        unsafe { (table().display_list_release)(self.0) };
    }
}

impl Recorder {
    /// The callbacks that record in this recorder, which has to live as long as they are used.
    pub(crate) fn callbacks(&mut self) -> PsCallbacks {
        PsCallbacks {
            size: size_of::<PsCallbacks>() as u32,
            user: ptr::from_mut(self).cast(),
            get_image: Some(get_image),
            release_image: Some(release_image),
            get_glyph_outline: Some(get_outline),
            cancel_flag: ptr::null(),
        }
    }

    /// Records a call; whether it fails.
    fn record(&mut self, call: (u32, u32, u32)) -> bool {
        self.calls.push(call);
        self.calls.len() == self.failing_call
    }
}

/// The pixels of a picture are in front of their length, which `release_image` needs; the core sees only the pixels.
unsafe extern "C" fn get_image(
    user: *mut c_void,
    image: u32,
    width: u32,
    height: u32,
    out: *mut PsImageDesc,
) -> PsStatus {
    // SAFETY: `user` is the recorder of the call that is running, which nothing else uses meanwhile.
    let recorder = unsafe { &mut *user.cast::<Recorder>() };
    assert!(width > 0 && height > 0, "a picture without pixels");
    // The picture need not have the size that is asked for.
    let (width, height) = (width.min(300), height.min(200));
    if recorder.record((image, width, height)) {
        return PS_ERR_CALLBACK;
    }
    let mut pixels = vec![0_u8; width as usize * height as usize * 4];
    for (index, pixel) in (0_u32..).zip(pixels.as_chunks_mut::<4>().0) {
        let (x, y) = (index % width, index / width);
        let alpha = (x * 5 + y * 3 + image).min(255);
        *pixel = [x % (alpha + 1), y % (alpha + 1), alpha / 2, alpha].map(|value| value as u8);
    }
    let pixels = Box::leak(pixels.into_boxed_slice());
    recorder.live_pictures += 1;
    // SAFETY: `out` is the valid out pointer of the callback.
    unsafe {
        out.write(PsImageDesc {
            pixels: pixels.as_ptr(),
            width,
            height,
            stride: width as usize * 4,
            format: PS_FORMAT_RGBA8_PREMUL,
        });
    }
    PS_OK
}

unsafe extern "C" fn release_image(user: *mut c_void, _image: u32, image: *const PsImageDesc) {
    // SAFETY: as in `get_image`; the description is the one that it wrote, and each is released once.
    unsafe {
        (*user.cast::<Recorder>()).live_pictures -= 1;
        let length = (*image).stride * (*image).height as usize;
        drop(Box::from_raw(ptr::slice_from_raw_parts_mut(
            (*image).pixels.cast_mut(),
            length,
        )));
    }
}

/// An outline that depends on its number; some numbers have an empty one, one that is not closed, or an invalid one.
unsafe extern "C" fn get_outline(
    user: *mut c_void,
    outline: u32,
    sink: *mut PsPathSink,
) -> PsStatus {
    // SAFETY: as in `get_image`.
    let recorder = unsafe { &mut *user.cast::<Recorder>() };
    if recorder.record((outline, 0, 0)) {
        return PS_ERR_CALLBACK;
    }
    let api = table();
    let size = (outline % 5) as f32 * 0.3;
    // SAFETY: the sink is live during the callback.
    unsafe {
        if !outline.is_multiple_of(5) {
            (api.path_sink_move_to)(sink, 0.0, 0.0);
            (api.path_sink_line_to)(sink, size, 0.0);
            (api.path_sink_quad_to)(sink, size, size, 0.2, size);
            (api.path_sink_cubic_to)(sink, size, 0.3, -0.3, 0.7, 0.0, 0.7);
        }
        // To close what was not begun is an error of the callback.
        let is_invalid = outline.is_multiple_of(50);
        recorder.has_sent_invalid |= is_invalid;
        if is_invalid || (outline.is_multiple_of(2) && !outline.is_multiple_of(5)) {
            (api.path_sink_close)(sink);
        }
    }
    PS_OK
}
