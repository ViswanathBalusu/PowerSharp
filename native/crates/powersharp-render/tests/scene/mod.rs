//! A context with a display list, for the tests that render hand-built files.
#![allow(dead_code, reason = "each test file uses a part")]

use core::ffi::{CStr, c_char};
use core::ptr;

use powersharp_render::abi_types::{
    PS_FORMAT_RGBA8_PREMUL, PS_OK, PsApi, PsCallbacks, PsContext, PsContextOptions, PsDisplayList,
    PsRenderParams, PsStatus, PsSurfaceDesc,
};
use powersharp_render::ps_get_api;

use crate::support::File;
pub fn table() -> &'static PsApi {
    let mut out: *const PsApi = ptr::null();
    // SAFETY: `out` is a valid, aligned local pointer.
    assert_eq!(unsafe { ps_get_api(1, 0, &mut out) }, PS_OK);
    // SAFETY: a successful `ps_get_api` returns a pointer to the immutable `'static` table.
    unsafe { &*out }
}

pub const OPTIONS: PsContextOptions = PsContextOptions {
    size: size_of::<PsContextOptions>() as u32,
    max_threads: 0,
    max_pixels: 0,
    max_layer_depth: 0,
    max_layer_pixels: 0,
    max_island_pixels: 0,
    memory_budget_bytes: 0,
    max_effect_radius_px: 0.0,
    simd_override: 0,
    ..PsContextOptions::DEFAULT
};

/// A context and a list, freed on drop.
pub struct Scene {
    pub ctx: *mut PsContext,
    pub list: *mut PsDisplayList,
}

impl Scene {
    pub fn new(file: &File) -> Self {
        Self::with(file, &OPTIONS)
    }

    pub fn with(file: &File, options: &PsContextOptions) -> Self {
        let mut scene = Self {
            ctx: ptr::null_mut(),
            list: ptr::null_mut(),
        };
        let bytes = file.bytes();
        // SAFETY: valid options, bytes and out pointers.
        let (created, loaded) = unsafe {
            let created = (table().context_create)(options, &mut scene.ctx);
            let load = table().display_list_load;
            let loaded = load(scene.ctx, bytes.as_ptr(), bytes.len(), &mut scene.list);
            (created, loaded)
        };
        assert_eq!((created, loaded), (PS_OK, PS_OK), "{}", scene.last_error());
        scene
    }

    pub fn last_error(&self) -> String {
        let mut buffer = [0 as c_char; 256];
        // SAFETY: the context is live, and the library writes a NUL-terminated string into the buffer.
        unsafe {
            (table().last_error)(self.ctx, buffer.as_mut_ptr(), buffer.len());
            CStr::from_ptr(buffer.as_ptr()).to_str().unwrap().to_owned()
        }
    }

    /// Renders a page on a 100 x 50 target.
    pub fn page(&self, params: *const PsRenderParams, callbacks: *const PsCallbacks) -> PsStatus {
        on_target(|target| {
            // SAFETY: live handles and a valid target; the other pointers are valid or the case under test.
            unsafe {
                (table().render_page)(
                    self.ctx,
                    self.list,
                    params,
                    callbacks,
                    target,
                    ptr::null_mut(),
                )
            }
        })
    }
}

impl Drop for Scene {
    fn drop(&mut self) {
        // SAFETY: each handle is null or live and freed once.
        unsafe {
            (table().display_list_release)(self.list);
            (table().context_destroy)(self.ctx);
        }
    }
}

pub fn on_target(render: impl FnOnce(*mut PsSurfaceDesc) -> PsStatus) -> PsStatus {
    let mut pixels = vec![0x5A_u8; 100 * 50 * 4];
    let mut target = PsSurfaceDesc {
        pixels: pixels.as_mut_ptr(),
        width: 100,
        height: 50,
        stride: 400,
        format: PS_FORMAT_RGBA8_PREMUL,
    };
    let status = render(&mut target);
    // Only a call that succeeds draws.
    assert!(
        status == PS_OK || pixels.iter().all(|byte| *byte == 0x5A),
        "the target is untouched"
    );
    status
}
