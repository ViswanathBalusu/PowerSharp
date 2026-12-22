//! One call per context, lists shared by contexts (T26.03.06, FR-NAT-031, FR-NAT-033).
#![allow(
    clippy::expect_used,
    clippy::indexing_slicing,
    clippy::unwrap_used,
    reason = "a helper of a test fails the test"
)]

mod calls;
mod scene;
#[path = "../../ps-dl/tests/support/mod.rs"]
mod support;

use core::ffi::{CStr, c_char, c_void};
use core::ptr;
use std::sync::Barrier;

use powersharp_render::abi_types::{
    PS_ERR_CALLBACK, PS_ERR_INVALID_ARGUMENT, PS_ERR_UNSUPPORTED, PS_FORMAT_RGBA8_PREMUL, PS_OK,
    PsCallbacks, PsContext, PsDisplayList, PsImageDesc, PsStatus, PsSurfaceDesc,
};
use scene::{OPTIONS, Scene, on_target, table};
use support::*;

/// What `render_page` returns after the prefetch of a list with images, which are not drawn yet.
const DONE: PsStatus = PS_ERR_UNSUPPORTED;

static PIXEL: [u8; 4] = [0; 4];

/// Handles that a test uses from several threads.
#[derive(Clone, Copy)]
struct Handles {
    ctx: *mut PsContext,
    list: *const PsDisplayList,
}

// SAFETY: this is what the tests check: a list may be used from any thread, and a context in use refuses the call.
unsafe impl Send for Handles {}
// SAFETY: as above.
unsafe impl Sync for Handles {}

impl Handles {
    fn of(scene: &Scene) -> Self {
        Self {
            ctx: scene.ctx,
            list: scene.list,
        }
    }

    fn render(self, callbacks: &PsCallbacks) -> PsStatus {
        on_target(|target| self.render_to(callbacks, target))
    }

    fn render_to(self, callbacks: &PsCallbacks, target: *mut PsSurfaceDesc) -> PsStatus {
        // SAFETY: live handles, valid structs and a valid target.
        unsafe {
            (table().render_page)(
                self.ctx,
                self.list,
                &calls::PAGE_PARAMS,
                callbacks,
                target,
                ptr::null_mut(),
            )
        }
    }

    fn last_error(self) -> String {
        let mut buffer = [0 as c_char; 256];
        // SAFETY: the context is live, and the library writes a NUL-terminated string into the buffer.
        unsafe {
            (table().last_error)(self.ctx, buffer.as_mut_ptr(), buffer.len());
            CStr::from_ptr(buffer.as_ptr()).to_str().unwrap().to_owned()
        }
    }
}

fn one_image() -> Scene {
    let mut file = File::full();
    file.streams(&[draw_image(0)], &[&[]]);
    Scene::new(&file)
}

fn deliver(out: *mut PsImageDesc) -> PsStatus {
    // SAFETY: `out` is the valid out pointer of `get_image` (the ABI contract).
    unsafe {
        out.write(PsImageDesc {
            pixels: PIXEL.as_ptr(),
            width: 1,
            height: 1,
            stride: 4,
            format: PS_FORMAT_RGBA8_PREMUL,
        });
    }
    PS_OK
}

unsafe extern "C" fn get_pixel(
    _user: *mut c_void,
    _image: u32,
    _width: u32,
    _height: u32,
    out: *mut PsImageDesc,
) -> PsStatus {
    deliver(out)
}

#[test]
fn eight_contexts_on_eight_threads_share_a_list() {
    let shared = one_image();
    let list = Handles::of(&shared);
    std::thread::scope(|scope| {
        for _ in 0..8 {
            scope.spawn(move || {
                let list = list;
                let mut ctx = ptr::null_mut();
                // SAFETY: valid options and out pointer.
                let status = unsafe { (table().context_create)(&OPTIONS, &mut ctx) };
                assert_eq!(status, PS_OK);
                let own = Handles { ctx, ..list };
                let callbacks = PsCallbacks {
                    get_image: Some(get_pixel),
                    ..calls::callbacks()
                };
                for _ in 0..1000 {
                    assert_eq!(own.render(&callbacks), DONE);
                }
                assert!(own.last_error().contains("not implemented"));
                // SAFETY: the context is live and destroyed once.
                unsafe { (table().context_destroy)(ctx) };
            });
        }
    });
}

unsafe extern "C" fn get_image_at_barrier(
    user: *mut c_void,
    _image: u32,
    _width: u32,
    _height: u32,
    out: *mut PsImageDesc,
) -> PsStatus {
    // SAFETY: `user` is the barrier of the test.
    let barrier = unsafe { &*user.cast::<Barrier>() };
    barrier.wait();
    barrier.wait();
    deliver(out)
}

#[test]
fn a_second_thread_is_refused_while_a_callback_blocks() {
    let scene = one_image();
    let handles = Handles::of(&scene);
    let barrier = Barrier::new(2);
    std::thread::scope(|scope| {
        let barrier = &barrier;
        let first = scope.spawn(move || {
            handles.render(&PsCallbacks {
                user: ptr::from_ref(barrier).cast_mut().cast(),
                get_image: Some(get_image_at_barrier),
                ..calls::callbacks()
            })
        });
        barrier.wait();
        let status = handles.render(&calls::callbacks());
        let text = handles.last_error();
        let mut list = ptr::null_mut();
        let bytes = File::minimal().bytes();
        // SAFETY: a live context and valid pointers.
        let load = unsafe {
            // A context in use is not destroyed either.
            (table().context_destroy)(handles.ctx);
            (table().display_list_load)(handles.ctx, bytes.as_ptr(), bytes.len(), &mut list)
        };
        // SAFETY: a live context; the entry reads no other argument.
        let blur = unsafe { (table().blur)(handles.ctx, ptr::null_mut(), 1.0, 1.0) };
        barrier.wait();

        assert_eq!(first.join().unwrap(), DONE);
        assert_eq!([status, load, blur], [PS_ERR_INVALID_ARGUMENT; 3]);
        assert_eq!(text, "context in use");
        assert!(list.is_null());
    });

    // The refused calls left nothing behind.
    let callbacks = PsCallbacks {
        get_image: Some(get_pixel),
        ..calls::callbacks()
    };
    assert_eq!(handles.render(&callbacks), DONE);
}

struct Nested {
    handles: Handles,
    statuses: Vec<PsStatus>,
}

unsafe extern "C" fn get_image_that_renders(
    user: *mut c_void,
    _image: u32,
    _width: u32,
    _height: u32,
    _out: *mut PsImageDesc,
) -> PsStatus {
    // SAFETY: `user` is the `Nested` of the test, which nothing else borrows during the call.
    let nested = unsafe { &mut *user.cast::<Nested>() };
    let status = nested.handles.render(&calls::callbacks());
    nested.statuses.push(status);
    status
}

#[test]
fn a_callback_that_renders_on_its_own_context_is_refused() {
    let scene = one_image();
    let mut nested = Nested {
        handles: Handles::of(&scene),
        statuses: Vec::new(),
    };
    let handles = nested.handles;

    let status = handles.render(&PsCallbacks {
        user: (&raw mut nested).cast(),
        get_image: Some(get_image_that_renders),
        ..calls::callbacks()
    });

    assert_eq!(status, PS_ERR_CALLBACK);
    assert_eq!(nested.statuses, [PS_ERR_INVALID_ARGUMENT]);
    assert!(
        handles
            .last_error()
            .starts_with("get_image returned status -1")
    );
}
