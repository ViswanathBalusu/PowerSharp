//! Valid parameters and callbacks for the tests that render lists without images.
#![allow(dead_code, reason = "each test file uses a part")]

use core::ffi::c_void;
use core::mem::size_of;
use core::ptr;

use powersharp_render::abi_types::{
    PS_ERR_UNSUPPORTED, PsCallbacks, PsImageDesc, PsIslandParams, PsPathSink, PsRenderParams,
    PsStatus,
};

const IDENTITY: [f32; 6] = [1.0, 0.0, 0.0, 1.0, 0.0, 0.0];

pub const PAGE_PARAMS: PsRenderParams = PsRenderParams {
    size: size_of::<PsRenderParams>() as u32,
    flags: 0,
    device_transform: IDENTITY,
    interpolation_override: 0,
};

pub const ISLAND_PARAMS: PsIslandParams = PsIslandParams {
    size: size_of::<PsIslandParams>() as u32,
    flags: 0,
    layer_command_index: -1,
    device_transform: IDENTITY,
};

unsafe extern "C" fn no_image(
    _user: *mut c_void,
    _image: u32,
    _width: u32,
    _height: u32,
    _out: *mut PsImageDesc,
) -> PsStatus {
    PS_ERR_UNSUPPORTED
}

unsafe extern "C" fn ignore_release(_user: *mut c_void, _image: u32, _desc: *const PsImageDesc) {}

unsafe extern "C" fn no_outline(
    _user: *mut c_void,
    _outline: u32,
    _sink: *mut PsPathSink,
) -> PsStatus {
    PS_ERR_UNSUPPORTED
}

/// Callbacks that supply nothing.
pub fn callbacks() -> PsCallbacks {
    PsCallbacks {
        size: size_of::<PsCallbacks>() as u32,
        user: ptr::null_mut(),
        get_image: Some(no_image),
        release_image: Some(ignore_release),
        get_glyph_outline: Some(no_outline),
        cancel_flag: ptr::null(),
    }
}
