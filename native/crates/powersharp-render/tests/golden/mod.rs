//! Renders the golden display lists of `tests/fixtures/psdl` through the C ABI, with pictures that the callback makes up.
#![allow(dead_code, reason = "each test file uses a part")]

use core::ffi::{CStr, c_char, c_void};
use core::ptr;

use powersharp_render::abi_types::{
    PS_FORMAT_RGBA8_PREMUL, PS_OK, PS_RENDER_ANTIALIAS, PsApi, PsCallbacks, PsContext,
    PsContextOptions, PsDisplayList, PsImageDesc, PsIslandParams, PsPathSink, PsRenderParams,
    PsStatus, PsSurfaceDesc,
};
use powersharp_render::ps_get_api;
use ps_dl::{Command, DecodeLimits, DisplayList};

const FOLDER: &str = concat!(env!("CARGO_MANIFEST_DIR"), "/../../../tests/fixtures/psdl");

/// A golden file.
pub struct Golden {
    pub name: String,
    pub bytes: Vec<u8>,
    pub list: DisplayList,
}

/// All golden files in the order of their names.
pub fn golden() -> Vec<Golden> {
    let mut files: Vec<_> = std::fs::read_dir(FOLDER)
        .unwrap()
        .map(|entry| entry.unwrap().path())
        .filter(|path| {
            path.extension()
                .is_some_and(|extension| extension == "psdl")
        })
        .collect();
    files.sort();
    assert!(files.len() >= 70, "{} files", files.len());
    let read = |path: &std::path::PathBuf| {
        let bytes = std::fs::read(path).unwrap();
        Golden {
            name: path.file_stem().unwrap().to_str().unwrap().to_owned(),
            list: ps_dl::decode(&bytes, &DecodeLimits::default()).unwrap(),
            bytes,
        }
    };
    files.iter().map(read).collect()
}

impl Golden {
    /// The size of the page in pixels at a scale.
    pub fn size(&self, scale: f32) -> [u32; 2] {
        let side = |points: f32| ((points * scale).ceil() as u32).max(1);
        [side(self.list.page.width), side(self.list.page.height)]
    }

    /// The indices of the `PushLayer` commands of the page.
    pub fn layers(&self) -> Vec<i32> {
        let commands = (0..).zip(self.list.page_commands());
        commands
            .filter(|(_, command)| matches!(command, Command::PushLayer(_)))
            .map(|(index, _)| index)
            .collect()
    }
}

/// The table of the ABI.
pub fn table() -> &'static PsApi {
    let mut out: *const PsApi = ptr::null();
    // SAFETY: `out` is a valid, aligned local pointer.
    assert_eq!(unsafe { ps_get_api(1, 0, &mut out) }, PS_OK);
    // SAFETY: a successful `ps_get_api` returns a pointer to the immutable `'static` table.
    unsafe { &*out }
}

/// The options with their defaults and a number of threads.
pub fn options(max_threads: u32) -> PsContextOptions {
    PsContextOptions {
        size: size_of::<PsContextOptions>() as u32,
        max_threads,
        ..PsContextOptions::DEFAULT
    }
}

/// A picture of the size that the core asks for: color ramps, with a transparent disc in the middle.
unsafe extern "C" fn get_image(
    _user: *mut c_void,
    image: u32,
    width: u32,
    height: u32,
    out: *mut PsImageDesc,
) -> PsStatus {
    let mut pixels = Vec::with_capacity((width * height * 4) as usize);
    for y in 0..height {
        for x in 0..width {
            let (u, v) = ((2 * x + 1) as i64, (2 * y + 1) as i64);
            let (w, h) = (i64::from(width), i64::from(height));
            let (dx, dy) = ((u - w) * 256 / w, (v - h) * 256 / h);
            let alpha = (((dx * dx) + (dy * dy)) / 128).min(255) as u32;
            let ramp = |value: u32, length: u32| value * alpha / length;
            let blue = (x / 8 + y / 8 + image) % 2 * alpha;
            pixels.extend([ramp(x, width), ramp(y, height), blue, alpha].map(|value| value as u8));
        }
    }
    let pixels = Box::leak(pixels.into_boxed_slice());
    // SAFETY: `out` is the valid out pointer of `get_image` (the ABI contract).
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

unsafe extern "C" fn release_image(_user: *mut c_void, _image: u32, image: *const PsImageDesc) {
    // SAFETY: the description is the one that `get_image` wrote, and it is released once.
    unsafe {
        let length = (*image).stride * (*image).height as usize;
        let pixels = ptr::slice_from_raw_parts_mut((*image).pixels.cast_mut(), length);
        drop(Box::from_raw(pixels));
    }
}

/// A triangle for every outline that the list does not have.
unsafe extern "C" fn get_outline(
    _user: *mut c_void,
    _outline: u32,
    sink: *mut PsPathSink,
) -> PsStatus {
    let api = table();
    // SAFETY: the sink is live during the callback.
    unsafe {
        (api.path_sink_move_to)(sink, 0.0, 0.0);
        (api.path_sink_line_to)(sink, 0.5, 0.0);
        (api.path_sink_cubic_to)(sink, 0.5, 0.3, 0.3, 0.7, 0.0, 0.7);
        (api.path_sink_close)(sink);
    }
    PS_OK
}

/// Callbacks that supply made-up pictures and outlines.
pub fn callbacks() -> PsCallbacks {
    PsCallbacks {
        size: size_of::<PsCallbacks>() as u32,
        user: ptr::null_mut(),
        get_image: Some(get_image),
        release_image: Some(release_image),
        get_glyph_outline: Some(get_outline),
        cancel_flag: ptr::null(),
    }
}

/// A context.
pub struct Context(*mut PsContext);

/// A loaded list.
pub struct List(*mut PsDisplayList);

impl Context {
    pub fn new(options: &PsContextOptions) -> Self {
        Self::try_new(options).unwrap()
    }

    pub fn try_new(options: &PsContextOptions) -> Result<Self, PsStatus> {
        let mut ctx = ptr::null_mut();
        // SAFETY: valid options and out pointer.
        let status = unsafe { (table().context_create)(options, &mut ctx) };
        if status == PS_OK {
            Ok(Self(ctx))
        } else {
            Err(status)
        }
    }

    pub fn load(&self, bytes: &[u8]) -> List {
        let mut list = ptr::null_mut();
        let load = table().display_list_load;
        // SAFETY: a live context, readable bytes and a valid out pointer.
        let status = unsafe { load(self.0, bytes.as_ptr(), bytes.len(), &mut list) };
        assert_eq!(status, PS_OK, "{}", self.last_error());
        List(list)
    }

    pub fn last_error(&self) -> String {
        let mut buffer = [0 as c_char; 256];
        // SAFETY: the context is live, and the library writes a NUL-terminated string into the buffer.
        unsafe {
            (table().last_error)(self.0, buffer.as_mut_ptr(), buffer.len());
            CStr::from_ptr(buffer.as_ptr()).to_str().unwrap().to_owned()
        }
    }

    /// Renders the page over white.
    pub fn page(&self, list: &List, [width, height]: [u32; 2], scale: f32) -> (PsStatus, Vec<u8>) {
        let params = PsRenderParams {
            size: size_of::<PsRenderParams>() as u32,
            flags: PS_RENDER_ANTIALIAS,
            device_transform: [scale, 0.0, 0.0, scale, 0.0, 0.0],
            interpolation_override: 0,
        };
        render([width, height], 255, |target, callbacks| {
            // SAFETY: live handles, valid structs and a valid target.
            unsafe {
                (table().render_page)(self.0, list.0, &params, callbacks, target, ptr::null_mut())
            }
        })
    }

    /// Renders an island over nothing.
    pub fn island(
        &self,
        list: &List,
        size: [u32; 2],
        scale: f32,
        (layer_command_index, flags): (i32, u32),
    ) -> (PsStatus, Vec<u8>) {
        let params = PsIslandParams {
            size: size_of::<PsIslandParams>() as u32,
            flags,
            layer_command_index,
            device_transform: [scale, 0.0, 0.0, scale, 0.0, 0.0],
        };
        render(size, 0, |target, callbacks| {
            // SAFETY: as in `page`.
            unsafe {
                (table().render_island)(self.0, list.0, &params, callbacks, target, ptr::null_mut())
            }
        })
    }
}

fn render(
    [width, height]: [u32; 2],
    background: u8,
    call: impl FnOnce(*mut PsSurfaceDesc, *const PsCallbacks) -> PsStatus,
) -> (PsStatus, Vec<u8>) {
    let mut pixels = vec![background; (width * height * 4) as usize];
    let mut target = PsSurfaceDesc {
        pixels: pixels.as_mut_ptr(),
        width,
        height,
        stride: width as usize * 4,
        format: PS_FORMAT_RGBA8_PREMUL,
    };
    let status = call(&mut target, &callbacks());
    (status, pixels)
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
