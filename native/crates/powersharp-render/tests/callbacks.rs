//! Image callbacks and the prefetch phase (T26.03.02, FR-NAT-027, FR-NAT-029, FR-NAT-030, FR-NAT-072).
#![allow(
    clippy::expect_used,
    clippy::indexing_slicing,
    clippy::panic,
    clippy::unwrap_used,
    reason = "a helper of a test fails the test"
)]

mod calls;
#[path = "../../ps-dl/tests/support/mod.rs"]
mod support;

use core::ffi::{CStr, c_char, c_void};
use core::mem::size_of;
use core::ptr;
use std::thread::ThreadId;

use powersharp_render::abi_types::{
    PS_ERR_CALLBACK, PS_ERR_CANCELLED, PS_ERR_DECODE, PS_ERR_INVALID_ARGUMENT, PS_ERR_LIMIT,
    PS_ERR_UNSUPPORTED, PS_FORMAT_RGBA8_PREMUL, PS_ISLAND_INCLUDE_BACKDROP, PS_OK, PsApi,
    PsCallbacks, PsContext, PsContextOptions, PsDisplayList, PsImageDesc, PsIslandParams,
    PsRenderParams, PsStatus, PsSurfaceDesc,
};
use powersharp_render::callbacks::{Callbacks, ImageTable};
use powersharp_render::prefetch::ImageRequest;
use powersharp_render::ps_get_api;
use support::*;

/// What `render_page` returns after the prefetch while nothing rasterizes.
const DONE: PsStatus = PS_ERR_UNSUPPORTED;

type Size = (u32, u32, u32);

/// The caller's side of the callbacks: 4 x 4 pixels for every image.
struct Host {
    pixels: [u8; 64],
    got: Vec<Size>,
    released: Vec<u32>,
    threads: Vec<ThreadId>,
    /// The call that fails, from 0, and how.
    fails_at: Option<usize>,
    status: PsStatus,
    stride: usize,
    cancels_at: Option<usize>,
    cancel: i32,
}

impl Host {
    fn new() -> Self {
        Self {
            pixels: [9; 64],
            got: Vec::new(),
            released: Vec::new(),
            threads: Vec::new(),
            fails_at: None,
            status: PS_OK,
            stride: 16,
            cancels_at: None,
            cancel: 0,
        }
    }

    fn callbacks(&mut self) -> PsCallbacks {
        let host: *mut Self = self;
        PsCallbacks {
            user: host.cast(),
            get_image: Some(get_image),
            release_image: Some(release_image),
            // SAFETY: `host` is valid; only the address is taken.
            cancel_flag: unsafe { &raw const (*host).cancel },
            ..calls::callbacks()
        }
    }
}

unsafe extern "C" fn get_image(
    user: *mut c_void,
    image: u32,
    width: u32,
    height: u32,
    out: *mut PsImageDesc,
) -> PsStatus {
    // SAFETY: `user` is the `Host` of the test, which nothing else borrows during the call.
    let host = unsafe { &mut *user.cast::<Host>() };
    let call = host.got.len();
    host.got.push((image, width, height));
    host.threads.push(std::thread::current().id());
    if host.cancels_at == Some(call) {
        host.cancel = 1;
    }
    let fails = host.fails_at == Some(call);
    let desc = PsImageDesc {
        pixels: host.pixels.as_ptr(),
        width: 4,
        height: 4,
        stride: if fails { host.stride } else { 16 },
        format: PS_FORMAT_RGBA8_PREMUL,
    };
    // SAFETY: `out` is a valid out pointer (the ABI contract).
    unsafe { out.write(desc) };
    if fails { host.status } else { PS_OK }
}

unsafe extern "C" fn release_image(user: *mut c_void, image: u32, desc: *const PsImageDesc) {
    // SAFETY: as for `get_image`.
    let host = unsafe { &mut *user.cast::<Host>() };
    // SAFETY: the library passes a valid description.
    let desc = unsafe { *desc };
    assert_eq!(desc.pixels, host.pixels.as_ptr());
    assert_eq!((desc.width, desc.height), (4, 4));
    host.released.push(image);
    host.threads.push(std::thread::current().id());
}

fn table() -> &'static PsApi {
    let mut out: *const PsApi = ptr::null();
    // SAFETY: `out` is a valid, aligned local pointer.
    assert_eq!(unsafe { ps_get_api(1, 0, &mut out) }, PS_OK);
    // SAFETY: a successful `ps_get_api` returns a pointer to the immutable `'static` table.
    unsafe { &*out }
}

const OPTIONS: PsContextOptions = PsContextOptions {
    size: size_of::<PsContextOptions>() as u32,
    max_threads: 0,
    max_pixels: 0,
    max_layer_depth: 0,
    max_layer_pixels: 0,
    max_island_pixels: 0,
    memory_budget_bytes: 0,
    max_effect_radius_px: 0.0,
    simd_override: 0,
};

/// A context and a list, freed on drop.
struct Scene {
    ctx: *mut PsContext,
    list: *mut PsDisplayList,
}

impl Scene {
    fn new(file: &File) -> Self {
        Self::with(file, &OPTIONS)
    }

    fn with(file: &File, options: &PsContextOptions) -> Self {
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

    fn last_error(&self) -> String {
        let mut buffer = [0 as c_char; 256];
        // SAFETY: the context is live, and the library writes a NUL-terminated string into the buffer.
        unsafe {
            (table().last_error)(self.ctx, buffer.as_mut_ptr(), buffer.len());
            CStr::from_ptr(buffer.as_ptr()).to_str().unwrap().to_owned()
        }
    }

    /// Renders a page on a 100 x 50 target.
    fn page(&self, params: *const PsRenderParams, callbacks: *const PsCallbacks) -> PsStatus {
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

    fn island(&self, params: &PsIslandParams, host: &mut Host) -> PsStatus {
        on_target(|target| {
            // SAFETY: live handles, valid structs and a valid target.
            unsafe {
                (table().render_island)(
                    self.ctx,
                    self.list,
                    params,
                    &host.callbacks(),
                    target,
                    ptr::null_mut(),
                )
            }
        })
    }

    /// The requests of a page render at `scale`.
    fn requests(&self, scale: f32) -> Vec<Size> {
        let mut host = Host::new();
        let params = PsRenderParams {
            device_transform: [scale, 0.0, 0.0, scale, 0.0, 0.0],
            ..calls::PAGE_PARAMS
        };
        let status = self.page(&params, &host.callbacks());
        assert_eq!(status, DONE);
        assert!(
            self.last_error().contains("not implemented"),
            "{}",
            self.last_error()
        );
        let asked: Vec<u32> = host.got.iter().map(|&(image, ..)| image).collect();
        assert_eq!(host.released, asked);
        host.got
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

fn on_target(render: impl FnOnce(*mut PsSurfaceDesc) -> PsStatus) -> PsStatus {
    let mut pixels = vec![0x5A_u8; 100 * 50 * 4];
    let mut target = PsSurfaceDesc {
        pixels: pixels.as_mut_ptr(),
        width: 100,
        height: 50,
        stride: 400,
        format: PS_FORMAT_RGBA8_PREMUL,
    };
    let status = render(&mut target);
    assert!(
        pixels.iter().all(|byte| *byte == 0x5A),
        "the target is untouched"
    );
    status
}

/// A list whose image 0 is raster image 7 (40 x 20 pixels at 96 dpi).
fn scene(page: &[Bytes]) -> Scene {
    let mut file = File::full();
    file.streams(page, &[&[]]);
    Scene::new(&file)
}

fn image(index: u32, matrix: [f32; 6]) -> Bytes {
    image_part(index, matrix, [0.0, 0.0, 1.0, 1.0])
}

fn image_part(index: u32, matrix: [f32; 6], source: [f32; 4]) -> Bytes {
    op(10)
        .u32(index)
        .f32(&matrix)
        .f32(&source)
        .f32(&[1.0])
        .u8(0)
}

/// An image of `width` x `height` points at (1, 1).
fn sized(width: f32, height: f32) -> Bytes {
    image(0, [width, 0.0, 0.0, height, 1.0, 1.0])
}

fn push_layer(layer: u32) -> Bytes {
    op(6).u32(layer)
}

fn two_images() -> Scene {
    scene(&[
        sized(10.0, 5.0),
        sized(10.0, 5.0),
        sized(20.0, 10.0),
        sized(10.0, 5.0),
    ])
}

// ----- one call per image and size -----

#[test]
fn an_image_drawn_three_times_at_one_size_and_once_at_another_is_requested_twice() {
    let scene = two_images();
    let mut host = Host::new();

    let status = scene.page(&calls::PAGE_PARAMS, &host.callbacks());

    assert_eq!(status, DONE);
    assert_eq!(host.got, [(7, 10, 5), (7, 20, 10)]);
    assert_eq!(host.released, [7, 7]);
}

#[test]
fn every_callback_runs_on_the_thread_of_the_call() {
    let (caller, seen) = std::thread::spawn(|| {
        let scene = two_images();
        let mut host = Host::new();
        scene.page(&calls::PAGE_PARAMS, &host.callbacks());
        (std::thread::current().id(), host.threads)
    })
    .join()
    .unwrap();

    assert_eq!(seen, [caller; 4]);
}

// ----- the pairing with release_image -----

#[test]
fn images_are_released_after_a_success() {
    let mut host = Host::new();
    let raw = host.callbacks();
    // SAFETY: valid callbacks whose host outlives the table.
    let callbacks = unsafe { Callbacks::read("test", &raw) }.unwrap();
    let requests = [1, 2].map(|image| ImageRequest {
        image,
        width: 8,
        height: 8,
    });

    let table = ImageTable::fetch(&callbacks, &requests).unwrap();

    assert_eq!(table.len(), 2);
    // The host may deliver another size than the requested one.
    let view = table.get(requests[1]).unwrap();
    assert_eq!((view.width(), view.height()), (4, 4));
    let other = ImageRequest {
        width: 9,
        ..requests[1]
    };
    assert!(table.get(other).is_none());
    drop(table);
    assert_eq!(host.released, [1, 2]);
}

#[test]
fn a_failing_get_image_releases_the_images_before_it() {
    let scene = two_images();
    let mut host = Host::new();
    host.fails_at = Some(1);
    host.status = PS_ERR_DECODE;

    let status = scene.page(&calls::PAGE_PARAMS, &host.callbacks());

    assert_eq!(status, PS_ERR_CALLBACK);
    assert_eq!(
        scene.last_error(),
        "get_image returned status -3 for image 7 at 20 x 10"
    );
    assert_eq!((host.got.len(), host.released.len()), (2, 1));
}

#[test]
fn an_invalid_description_is_an_error_and_its_image_is_released_too() {
    let scene = two_images();
    let mut host = Host::new();
    host.fails_at = Some(1);
    host.stride = 15;

    let status = scene.page(&calls::PAGE_PARAMS, &host.callbacks());

    assert_eq!(status, PS_ERR_INVALID_ARGUMENT);
    assert!(
        scene.last_error().contains("stride 15"),
        "{}",
        scene.last_error()
    );
    assert_eq!((host.got.len(), host.released.len()), (2, 2));
}

#[test]
fn cancellation_stops_the_prefetch_and_releases_what_it_has() {
    let scene = two_images();
    for (cancels_at, calls) in [(0, 1), (1, 2)] {
        let mut host = Host::new();
        host.cancels_at = Some(cancels_at);

        let status = scene.page(&calls::PAGE_PARAMS, &host.callbacks());

        assert_eq!(status, PS_ERR_CANCELLED);
        assert_eq!((host.got.len(), host.released.len()), (calls, calls));
    }

    let mut host = Host::new();
    host.cancel = 1;
    let status = scene.page(&calls::PAGE_PARAMS, &host.callbacks());
    assert_eq!((status, host.got.len()), (PS_ERR_CANCELLED, 0));
}

// ----- sizes -----

#[test]
fn a_destination_is_measured_in_device_pixels_and_capped_by_the_image() {
    let half = [0.0, 0.0, 0.5, 1.0];
    for (command, scale, expected) in [
        (sized(10.0, 5.0), 2.0, (7, 20, 10)),
        // Rounded up, but a thousandth above a whole number is that number.
        (sized(10.2, 5.0005), 1.0, (7, 11, 5)),
        // A 3-4-5 rotation has the edges of the unrotated image; a flip does not count.
        (image(0, [6.0, 8.0, -4.0, 3.0, 20.0, 20.0]), 1.0, (7, 10, 5)),
        (
            image(0, [-10.0, 0.0, 0.0, -5.0, 30.0, 30.0]),
            1.0,
            (7, 10, 5),
        ),
        // Half of the source fills 10 pixels, so the whole of it is needed at 20.
        (
            image_part(0, [10.0, 0.0, 0.0, 5.0, 0.0, 0.0], half),
            1.0,
            (7, 20, 5),
        ),
        (sized(90.0, 45.0), 3.0, (7, 40, 20)),
        (sized(0.25, 5.0), 1.0, (7, 1, 5)),
    ] {
        assert_eq!(scene(&[command]).requests(scale), [expected]);
    }
}

#[test]
fn an_image_that_shows_nothing_is_not_requested() {
    let transparent = op(10)
        .u32(0)
        .f32(&[10.0, 0.0, 0.0, 5.0, 0.0, 0.0])
        .f32(&[0.0, 0.0, 1.0, 1.0, 0.0])
        .u8(0);
    let no_source = image_part(0, [10.0, 0.0, 0.0, 5.0, 0.0, 0.0], [0.0; 4]);
    let outside = image(0, [10.0, 0.0, 0.0, 5.0, 200.0, 0.0]);
    let flat = image(0, [10.0, 0.0, 20.0, 0.0, 1.0, 1.0]);

    assert_eq!(
        scene(&[transparent, no_source, outside, flat]).requests(1.0),
        []
    );
    // The path of the clip is a triangle in (0, 0) to (9, 9).
    let clip = op(3).u32(0).u8(0).u8(1);
    let clipped = [
        clip,
        image(0, [10.0, 0.0, 0.0, 5.0, 30.0, 0.0]),
        sized(8.0, 4.0),
        op(5),
        sized(6.0, 3.0),
    ];
    assert_eq!(scene(&clipped).requests(1.0), [(7, 6, 3), (7, 8, 4)]);
}

// ----- where images hide -----

/// Paint 0 is solid, paint 1 what the caller gives; image 0 is raster image 7, image 1 vector image 8 drawn by sub-list 0.
fn rich_file(record: Bytes, page: &[Bytes], sub_lists: &[&[Bytes]]) -> File {
    let mut file = File::full();
    file.append(PAINTS, record);
    file.append(IMAGES, vector_image(8, 0));
    file.streams(page, sub_lists);
    file
}

fn pattern(on_image: bool, reference: u32, rect: [f32; 4]) -> Bytes {
    let [x, y, width, height] = rect;
    let geometry = [x, y, width, height, 0.0, 0.0, 0.0, 0.0];
    let modes = [0, 0, 0, 0, 0, u8::from(on_image)];
    paint(5, modes, (0, 0), reference, geometry)
}

fn image_paint(scale: [f32; 2]) -> Bytes {
    let geometry = [scale[0], scale[1], 0.0, 0.0, 0.0, 0.0, 0.0, 0.0];
    paint(6, [0; 6], (0, 0), 0, geometry)
}

#[test]
fn sub_lists_and_vector_images_are_walked_with_their_transforms() {
    let double = op(12).u32(0).f32(&[2.0, 0.0, 0.0, 2.0, 0.0, 0.0]);
    let file = rich_file(solid([0.0; 4]), &[double], &[&[sized(6.0, 3.0)]]);
    assert_eq!(Scene::new(&file).requests(1.0), [(7, 12, 6)]);

    // The vector image is 30 x 15 points; at 60 x 30 its content is twice as large.
    let vector = image(1, [60.0, 0.0, 0.0, 30.0, 0.0, 0.0]);
    let file = rich_file(solid([0.0; 4]), &[vector], &[&[sized(6.0, 3.0)]]);
    assert_eq!(Scene::new(&file).requests(1.0), [(7, 12, 6)]);
}

#[test]
fn image_paints_and_pattern_tiles_are_requested_at_their_device_size() {
    // 40 x 20 pixels at 96 dpi are 30 x 15 points; the tile is 6.4 x 3.6 points.
    let fill = [fill_path(0, 1)];
    let text = [op(11).u32(0).u32(0).u32(0).u32(1)];
    for (record, page, scale, expected) in [
        (image_paint([1.0, 1.0]), &fill, 1.0, (7, 30, 15)),
        (image_paint([0.5, 0.25]), &fill, 2.0, (7, 30, 8)),
        (image_paint([1.0, 1.0]), &text, 4.0, (7, 40, 20)),
        (
            pattern(true, 0, [0.0, 0.0, 6.4, 3.6]),
            &fill,
            1.0,
            (7, 6, 4),
        ),
        // A tile has no cap at the size of the image.
        (
            pattern(true, 0, [0.0, 0.0, 50.0, 30.0]),
            &fill,
            1.0,
            (7, 50, 30),
        ),
    ] {
        let file = rich_file(record, page, &[&[]]);
        assert_eq!(Scene::new(&file).requests(scale), [expected]);
    }

    // The tile of 10 x 10 points is a surface of 20 x 20 pixels, and the image fills half of it. It lies outside the
    // target, not outside the tile.
    let content = [image(0, [5.0, 0.0, 0.0, 5.0, 500.0, 500.0])];
    let tile = pattern(false, 0, [500.0, 500.0, 10.0, 10.0]);
    let file = rich_file(tile, &fill, &[&content]);
    assert_eq!(Scene::new(&file).requests(2.0), [(7, 10, 10)]);
}

#[test]
fn masks_and_fill_overlays_of_layers_are_walked() {
    let mut file = rich_file(image_paint([1.0, 1.0]), &[], &[&[]]);
    file.put(LAYERS, 40, layer(NONE, 0, 0, 1));
    file.put(MASKS, 288, alpha_mask(0));
    // A fill overlay with paint 1.
    file.put(EFFECTS, 56, Bytes::new().u8(6).zeros(3).u32(1).zeros(48));
    let page = [push_layer(0), sized(10.0, 5.0), op(7)];
    file.streams(&page, &[&[sized(6.0, 3.0)]]);

    assert_eq!(
        Scene::new(&file).requests(1.0),
        [(7, 6, 3), (7, 10, 5), (7, 30, 15)]
    );
}

// ----- limits, before any callback -----

#[track_caller]
fn assert_refused(file: &File, options: &PsContextOptions, status: PsStatus, message: &str) {
    let scene = Scene::with(file, options);
    let mut host = Host::new();

    let actual = scene.page(&calls::PAGE_PARAMS, &host.callbacks());

    assert_eq!(actual, status, "{}", scene.last_error());
    assert!(
        scene.last_error().starts_with(message),
        "{}",
        scene.last_error()
    );
    assert_eq!(host.got, [], "no callback ran");
}

#[test]
fn layers_beyond_the_limits_are_unsupported_before_any_callback() {
    let mut file = File::full();
    file.put(LAYERS, 40, layer(NONE, NONE, 0, 0));
    file.append(LAYERS, layer(NONE, NONE, 0, 0));
    file.streams(
        &[sized(10.0, 5.0), push_layer(0), push_layer(1), op(7), op(7)],
        &[&[]],
    );
    let deep = PsContextOptions {
        max_layer_depth: 1,
        ..OPTIONS
    };
    assert_refused(
        &file,
        &deep,
        PS_ERR_UNSUPPORTED,
        "max_layer_depth: requested 2, allowed 1",
    );
    // Each layer covers the target of 5,000 pixels, and both are open at once.
    let large = PsContextOptions {
        max_layer_pixels: 9_999,
        ..OPTIONS
    };
    let message = "max_layer_pixels: requested 10000, allowed 9999";
    assert_refused(&file, &large, PS_ERR_UNSUPPORTED, message);

    let enough = PsContextOptions {
        max_layer_depth: 2,
        max_layer_pixels: 10_000,
        ..OPTIONS
    };
    assert_eq!(Scene::with(&file, &enough).requests(1.0), [(7, 10, 5)]);

    // The bounds hint (2.5, 2.5) to (12, 7.5) covers 10 x 6 whole pixels.
    let hint = Bytes::new().f32(&[2.5, 2.5, 9.5, 5.0]);
    let mut hinted = File::full();
    hinted.patch(LAYERS, 6, Bytes::new().u8(1));
    hinted.patch(LAYERS, 24, hint);
    hinted.streams(&[push_layer(0), op(7)], &[&[]]);
    let small = PsContextOptions {
        max_layer_pixels: 59,
        ..OPTIONS
    };
    let message = "max_layer_pixels: requested 60, allowed 59";
    assert_refused(&hinted, &small, PS_ERR_UNSUPPORTED, message);
}

#[test]
fn a_render_call_charges_the_display_list_while_it_runs() {
    // 2,000 lines are more than the 4 KB below which a buffer is not accounted.
    let mut file = File::minimal();
    let points = 2_001_u32;
    file.put(
        PATHS,
        16,
        Bytes::new().u32(0).u32(points).u32(0).u32(points),
    );
    file.put(PATH_VERBS, 1, Bytes::new().u8(0).fill(1, 2_000));
    file.put(PATH_POINTS, 8, Bytes::new().zeros(8 * 2_001));
    let large = Scene::new(&file);
    let small = PsContextOptions {
        memory_budget_bytes: 8_192,
        ..OPTIONS
    };
    let other = Scene::with(&File::minimal(), &small);

    let render = |scene: &Scene| {
        on_target(|target| {
            // SAFETY: live handles (a list may be used by any context), valid structs and a valid target.
            unsafe {
                (table().render_page)(
                    scene.ctx,
                    large.list,
                    &calls::PAGE_PARAMS,
                    &calls::callbacks(),
                    target,
                    ptr::null_mut(),
                )
            }
        })
    };

    assert_eq!(render(&large), DONE);
    // SAFETY: the context is live.
    assert_eq!(unsafe { &*large.ctx }.budget().used(), 0);
    assert_eq!(render(&other), PS_ERR_LIMIT);
    let message = other.last_error();
    assert!(
        message.starts_with("memory_budget_bytes: requested "),
        "{message}"
    );
    assert!(
        message.ends_with("allowed 8192 (display list)"),
        "{message}"
    );
}

#[test]
fn sub_lists_that_double_the_work_at_each_level_are_refused_quickly() {
    // 2^24 images from 25 short streams.
    let streams: Vec<Vec<Bytes>> = (1..=24)
        .map(|next| vec![draw_list(next), draw_list(next)])
        .chain([vec![draw_image(0)]])
        .collect();
    let streams: Vec<&[Bytes]> = streams.iter().map(Vec::as_slice).collect();
    let mut file = File::full();
    file.streams(&[draw_list(0)], &streams);

    assert_refused(
        &file,
        &OPTIONS,
        PS_ERR_UNSUPPORTED,
        "the page executes more than 4194304",
    );
}

// ----- islands -----

#[test]
fn an_island_needs_the_images_of_its_layer_and_with_the_backdrop_those_before_it() {
    let mut file = File::full();
    file.append(LAYERS, layer(NONE, NONE, 0, 0));
    let double = op(1).f32(&[2.0, 0.0, 0.0, 2.0, 0.0, 0.0]);
    let page = [
        sized(4.0, 4.0),
        double,
        push_layer(0),
        sized(6.0, 3.0),
        push_layer(1),
        op(7),
        sized(7.0, 3.0),
        op(7),
        op(2),
        sized(9.0, 9.0),
    ];
    file.streams(&page, &[&[]]);
    let scene = Scene::new(&file);
    let island = |index: i32, flags: u32| {
        let mut host = Host::new();
        let params = PsIslandParams {
            layer_command_index: index,
            flags,
            ..calls::ISLAND_PARAMS
        };
        let status = scene.island(&params, &mut host);
        assert_eq!(host.got.len(), host.released.len());
        (status, host.got)
    };

    assert_eq!(island(2, 0), (DONE, vec![(7, 12, 6), (7, 14, 6)]));
    let backdrop = island(2, PS_ISLAND_INCLUDE_BACKDROP);
    assert_eq!(backdrop, (DONE, vec![(7, 4, 4), (7, 12, 6), (7, 14, 6)]));
    assert_eq!(island(4, 0), (DONE, vec![]));
    assert_eq!(island(-1, 0).1.len(), 4);
    for index in [-2, 0, 1, 10, i32::MAX] {
        assert_eq!(
            island(index, 0),
            (PS_ERR_INVALID_ARGUMENT, vec![]),
            "{index}"
        );
    }
}

// ----- validation -----

#[test]
fn callbacks_and_parameters_are_validated() {
    let scene = two_images();
    let mut host = Host::new();
    let good = host.callbacks();
    let small = PsCallbacks {
        size: size_of::<PsCallbacks>() as u32 - 1,
        ..good
    };
    let no_get = PsCallbacks {
        get_image: None,
        ..good
    };
    let no_release = PsCallbacks {
        release_image: None,
        ..good
    };
    let no_outline = PsCallbacks {
        get_glyph_outline: None,
        ..good
    };
    let cases: [(*const PsCallbacks, &str); 5] = [
        (ptr::null(), "callbacks is null"),
        (&small, "callbacks: size"),
        (&no_get, "callbacks.get_image is null"),
        (&no_release, "callbacks.release_image is null"),
        (&no_outline, "callbacks.get_glyph_outline is null"),
    ];
    for (callbacks, message) in cases {
        let status = scene.page(&calls::PAGE_PARAMS, callbacks);
        assert_eq!(status, PS_ERR_INVALID_ARGUMENT, "{message}");
        assert!(
            scene.last_error().contains(message),
            "{}",
            scene.last_error()
        );
    }

    let small = PsRenderParams {
        size: 4,
        ..calls::PAGE_PARAMS
    };
    let infinite = PsRenderParams {
        device_transform: [f32::INFINITY, 0.0, 0.0, 1.0, 0.0, 0.0],
        ..calls::PAGE_PARAMS
    };
    let unknown = PsRenderParams {
        interpolation_override: 5,
        ..calls::PAGE_PARAMS
    };
    let cases: [(*const PsRenderParams, &str); 4] = [
        (ptr::null(), "params is null"),
        (&small, "params: size 4"),
        (&infinite, "device_transform"),
        (&unknown, "interpolation_override 5"),
    ];
    for (params, message) in cases {
        assert_eq!(
            scene.page(params, &good),
            PS_ERR_INVALID_ARGUMENT,
            "{message}"
        );
        assert!(
            scene.last_error().contains(message),
            "{}",
            scene.last_error()
        );
    }

    // A newer binding passes larger structs, and the cancel flag is optional.
    let newer = PsCallbacks {
        size: size_of::<PsCallbacks>() as u32 + 64,
        cancel_flag: ptr::null(),
        ..good
    };
    assert_eq!(scene.page(&calls::PAGE_PARAMS, &newer), DONE);
    assert_eq!(host.got.len(), 2);
}
