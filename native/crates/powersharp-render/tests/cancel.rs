//! Cancellation of a render call through the ABI (T26.03.04, FR-NAT-030).
#![allow(
    clippy::disallowed_methods,
    clippy::expect_used,
    clippy::indexing_slicing,
    clippy::unwrap_used,
    reason = "a helper of a test fails the test, and the test measures time"
)]

mod calls;
mod scene;
#[path = "../../ps-dl/tests/support/mod.rs"]
mod support;

use core::ffi::c_void;
use core::ptr;
use core::sync::atomic::{AtomicI32, AtomicU32, Ordering};
use std::time::{Duration, Instant};

use powersharp_render::abi_types::{
    PS_ERR_CANCELLED, PS_FORMAT_RGBA8_PREMUL, PS_OK, PsCallbacks, PsImageDesc, PsStatus,
};
use scene::Scene;
use support::*;

static PIXEL: [u8; 4] = [0; 4];

#[derive(Default)]
struct Host {
    flag: AtomicI32,
    got: AtomicU32,
    released: AtomicU32,
}

impl Host {
    fn callbacks(&self) -> PsCallbacks {
        PsCallbacks {
            user: ptr::from_ref(self).cast_mut().cast(),
            get_image: Some(get_image),
            release_image: Some(release_image),
            cancel_flag: self.flag.as_ptr(),
            ..calls::callbacks()
        }
    }
}

/// Delivers one pixel after a millisecond of work.
unsafe extern "C" fn get_image(
    user: *mut c_void,
    _image: u32,
    _width: u32,
    _height: u32,
    out: *mut PsImageDesc,
) -> PsStatus {
    // SAFETY: `user` is the `Host` of the test.
    let host = unsafe { &*user.cast::<Host>() };
    host.got.fetch_add(1, Ordering::Relaxed);
    let start = Instant::now();
    while start.elapsed() < Duration::from_millis(1) {
        core::hint::spin_loop();
    }
    // SAFETY: `out` is a valid out pointer (the ABI contract).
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

unsafe extern "C" fn release_image(user: *mut c_void, _image: u32, _desc: *const PsImageDesc) {
    // SAFETY: as for `get_image`.
    let host = unsafe { &*user.cast::<Host>() };
    host.released.fetch_add(1, Ordering::Relaxed);
}

/// A page that draws `count` images.
fn many_images(count: u32) -> Scene {
    let mut file = File::minimal();
    let records = (0..count).flat_map(|handle| raster_image(handle).0);
    file.put(IMAGES, 128, Bytes(records.collect()));
    let page: Vec<Bytes> = (0..count).map(draw_image).collect();
    file.streams(&page, &[]);
    Scene::new(&file)
}

#[test]
fn a_flag_set_before_the_call_ends_it_without_a_callback() {
    let scene = many_images(3);
    let host = Host::default();
    host.flag.store(1, Ordering::Relaxed);

    let status = scene.page(&calls::PAGE_PARAMS, &host.callbacks());

    assert_eq!(status, PS_ERR_CANCELLED);
    assert_eq!(scene.last_error(), "the cancel flag was set");
    assert_eq!(host.got.load(Ordering::Relaxed), 0);
}

#[test]
fn a_flag_set_by_another_thread_ends_the_call_within_10_ms() {
    let scene = many_images(10_000);
    // The time includes whatever else the machine does, so the best of a few calls counts.
    let best = (0..10)
        .map(|_| {
            let host = Host::default();
            let (status, stored, returned) = std::thread::scope(|scope| {
                let setter = scope.spawn(|| {
                    while host.got.load(Ordering::Relaxed) < 5 {
                        std::thread::yield_now();
                    }
                    let now = Instant::now();
                    host.flag.store(1, Ordering::Relaxed);
                    now
                });
                let status = scene.page(&calls::PAGE_PARAMS, &host.callbacks());
                let returned = Instant::now();
                (status, setter.join().unwrap(), returned)
            });
            assert_eq!(status, PS_ERR_CANCELLED);
            let got = host.got.load(Ordering::Relaxed);
            assert!((5..10_000).contains(&got), "{got}");
            assert_eq!(host.released.load(Ordering::Relaxed), got);
            returned.duration_since(stored)
        })
        .min()
        .unwrap();

    assert!(best < Duration::from_millis(10), "{best:?}");
}
