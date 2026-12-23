//! Solid fills and clips through the C ABI (T26.05.06, FR-NAT-061).
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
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

use core::ptr;

use powersharp_render::abi_types::{
    PS_ERR_CANCELLED, PS_ERR_UNSUPPORTED, PS_FORMAT_RGBA8_PREMUL, PS_ISLAND_INCLUDE_BACKDROP,
    PS_OK, PS_RENDER_ANTIALIAS, PS_RENDER_TRANSPARENT_BACKGROUND, PsCallbacks, PsContextOptions,
    PsIslandParams, PsRenderParams, PsStatus, PsSurfaceDesc,
};
use scene::{OPTIONS, Scene, table};
use support::*;

const WIDTH: usize = 20;
const HEIGHT: usize = 10;
const STRIDE: usize = 96;
const GUARD: usize = 64;
const RED: [u8; 4] = [255, 0, 0, 255];
const NONE_DRAWN: [u8; 4] = [0; 4];

const SMOOTH: PsRenderParams = PsRenderParams {
    flags: PS_RENDER_ANTIALIAS,
    ..calls::PAGE_PARAMS
};

fn transform(matrix: [f32; 6]) -> Bytes {
    op(1).f32(&matrix)
}

fn clip(path: u32, antialias: u8) -> Bytes {
    op(3).u32(path).u8(0).u8(antialias)
}

fn draw_moved(sub_list: u32, x: f32, y: f32) -> Bytes {
    op(12).u32(sub_list).f32(&[1.0, 0.0, 0.0, 1.0, x, y])
}

/// Paths 0 to 2: the rectangles (2, 1) to (6, 4), (3.5, 0) to (10, 10) and the unit square; paint 0 is opaque red, 1 is
/// blue of alpha 0.5, 2 is a sweep gradient when `with_sweep`.
fn file(with_sweep: bool) -> File {
    let mut file = File::full();
    let mut paths = Bytes::new();
    let mut verbs = Vec::new();
    let mut points = Bytes::new();
    let rectangles = [
        [2.0, 1.0, 6.0, 4.0],
        [3.5, 0.0, 10.0, 10.0],
        [0.0, 0.0, 1.0, 1.0],
    ];
    for (index, [left, top, right, bottom]) in rectangles.into_iter().enumerate() {
        let index = index as u32;
        paths = paths.u32(5 * index).u32(5).u32(4 * index).u32(4);
        verbs.extend([0, 1, 1, 1, 4]);
        points = points.f32(&[left, top, right, top, right, bottom, left, bottom]);
    }
    // The outline of the glyph is the first rectangle; its ranges follow those of the paths.
    verbs.extend([0, 1, 1, 1, 4]);
    points = points.f32(&[2.0, 1.0, 6.0, 1.0, 6.0, 4.0, 2.0, 4.0]);
    let outline = Bytes::new().u32(1).u32(15).u32(5).u32(12).u32(4).u32(0);
    file.put(GLYPH_OUTLINES, 24, outline);
    file.put(PATHS, 16, paths);
    file.put(PATH_VERBS, 1, Bytes(verbs));
    file.put(PATH_POINTS, 8, points);
    file.append(PAINTS, solid([0.0, 0.0, 1.0, 0.5]));
    if with_sweep {
        file.minor = 1;
        let mut stops = stop(0.0);
        stops.0.extend(stop(1.0).0);
        file.put(GRADIENT_STOPS, 20, stops);
        let turn = [0.0, 0.0, 0.0, 360.0, 0.0, 0.0, 0.0, 0.0];
        file.append(PAINTS, paint(7, [0; 6], (0, 2), 0, turn));
    }
    file
}

/// Renders on a transparent target of 20 x 10 with padding in each row and guard bytes around it, which must stay.
fn render(
    scene: &Scene,
    params: &PsRenderParams,
    callbacks: &PsCallbacks,
) -> (PsStatus, Vec<[u8; 4]>) {
    let length = STRIDE * (HEIGHT - 1) + WIDTH * 4;
    let mut memory = vec![0xA5_u8; length + 2 * GUARD];
    for row in memory[GUARD..GUARD + length].chunks_mut(STRIDE) {
        row[..WIDTH * 4].fill(0);
    }
    let mut target = PsSurfaceDesc {
        pixels: memory[GUARD..].as_mut_ptr(),
        width: WIDTH as u32,
        height: HEIGHT as u32,
        stride: STRIDE,
        format: PS_FORMAT_RGBA8_PREMUL,
    };
    // SAFETY: live handles, valid structs and a target inside `memory`.
    let status = unsafe {
        let render = table().render_page;
        let list = scene.list;
        render(
            scene.ctx,
            list,
            params,
            callbacks,
            &mut target,
            ptr::null_mut(),
        )
    };
    let mut pixels = Vec::new();
    for (at, byte) in memory.iter().enumerate() {
        let inside = at.checked_sub(GUARD).filter(|&at| at < length);
        match inside.filter(|at| at % STRIDE < WIDTH * 4) {
            Some(_) => pixels.push(*byte),
            None => assert_eq!(*byte, 0xA5, "a byte outside the pixels, {at}"),
        }
    }
    let (pixels, _) = pixels.as_chunks::<4>();
    (status, pixels.to_vec())
}

fn draw_with(
    page: &[Bytes],
    sub_lists: &[&[Bytes]],
    params: &PsRenderParams,
) -> impl Fn(usize, usize) -> [u8; 4] + use<> {
    let mut file = file(false);
    file.streams(page, sub_lists);
    let scene = Scene::new(&file);
    let (status, pixels) = render(&scene, params, &calls::callbacks());
    assert_eq!(status, PS_OK, "{}", scene.last_error());
    // The buffers that the first call left in the context change nothing.
    let (_, again) = render(&scene, params, &calls::callbacks());
    assert_eq!(again, pixels);
    move |x, y| pixels[y * WIDTH + x]
}

fn draw(page: &[Bytes], sub_lists: &[&[Bytes]]) -> impl Fn(usize, usize) -> [u8; 4] + use<> {
    draw_with(page, sub_lists, &SMOOTH)
}

/// The pixels that `is_red` names are red, and nothing else is drawn.
fn assert_red(at: impl Fn(usize, usize) -> [u8; 4], is_red: impl Fn(usize, usize) -> bool) {
    for y in 0..HEIGHT {
        for x in 0..WIDTH {
            let expected = if is_red(x, y) { RED } else { NONE_DRAWN };
            assert_eq!(at(x, y), expected, "({x}, {y})");
        }
    }
}

#[test]
fn a_rectangle_fills_its_pixels_and_keeps_the_guard_bytes() {
    let at = draw(&[fill_path(0, 0)], &[&[]]);

    assert_red(at, |x, y| (2..6).contains(&x) && (1..4).contains(&y));
}

#[test]
fn a_fill_beyond_the_target_stays_inside() {
    let page = [
        transform([100.0, 0.0, 0.0, 100.0, -50.0, -50.0]),
        fill_path(2, 0),
        op(2),
    ];

    assert_red(draw(&page, &[&[]]), |_, _| true);
}

#[test]
fn colors_are_composited_in_order() {
    let at = draw(&[fill_path(0, 0), fill_path(1, 1)], &[&[]]);

    // Blue of alpha 128 over nothing, over red, and with half a pixel of coverage over red: 128 * 128 / 255 = 64.
    assert_eq!(at(8, 5), [0, 0, 128, 128]);
    assert_eq!(at(5, 2), [127, 0, 128, 255]);
    assert_eq!(at(3, 2), [191, 0, 64, 255]);
    assert_eq!(at(2, 2), RED);
}

#[test]
fn transforms_nest_and_are_restored() {
    // The unit square scaled by 2 at (4, 1), then a list that moves it, then the plain square again.
    let page = [
        transform([1.0, 0.0, 0.0, 1.0, 4.0, 1.0]),
        transform([2.0, 0.0, 0.0, 2.0, 0.0, 0.0]),
        fill_path(2, 0),
        draw_moved(0, 3.0, 2.0),
        op(2),
        op(2),
        fill_path(2, 0),
    ];
    let list = [
        transform([0.5, 0.0, 0.0, 0.5, 0.0, 0.0]),
        fill_path(2, 0),
        op(2),
    ];

    let at = draw(&page, &[&list]);

    assert_red(at, |x, y| {
        let scaled = (4..6).contains(&x) && (1..3).contains(&y);
        scaled || (x, y) == (10, 5) || (x, y) == (0, 0)
    });
}

#[test]
fn clips_apply_inside_sub_lists_and_end_with_their_scope() {
    let page = [clip(0, 1), draw_list(0), op(5), draw_moved(1, 15.0, 5.0)];
    let everything = [
        transform([100.0, 0.0, 0.0, 100.0, -50.0, -50.0]),
        fill_path(2, 0),
        op(2),
    ];

    let at = draw(&page, &[&everything, &[fill_path(2, 0)]]);

    assert_red(at, |x, y| {
        (2..6).contains(&x) && (1..4).contains(&y) || (x, y) == (15, 5)
    });
}

#[test]
fn a_clip_through_pixels_has_smooth_edges_unless_the_clip_or_the_page_is_aliased() {
    let page = |antialias| [clip(1, antialias), fill_path(0, 0), op(5)];
    let smooth = draw(&page(1), &[&[]]);
    let hard_clip = draw_with(&page(0), &[&[]], &SMOOTH);
    let hard_page = draw_with(&page(1), &[&[]], &calls::PAGE_PARAMS);

    assert_eq!(smooth(3, 2), [128, 0, 0, 128]);
    assert_eq!(smooth(4, 2), RED);
    for at in [hard_clip, hard_page] {
        assert!([RED, NONE_DRAWN].contains(&at(3, 2)));
        assert_eq!((at(2, 2), at(4, 2)), (NONE_DRAWN, RED));
    }
}

#[test]
fn a_glyph_clip_leaves_the_outline_of_the_run() {
    let mut file = file(false);
    // One em is one point.
    let glyph = Bytes::new()
        .u32(0)
        .f32(&[1.0, 0.0, 0.0, 1.0, 1.0, 2.0])
        .zeros(4);
    file.put(GLYPHS, 32, glyph);
    file.streams(
        &[
            op(4).u32(0),
            transform([100.0, 0.0, 0.0, 100.0, -50.0, -50.0]),
            fill_path(2, 0),
            op(2),
            op(5),
        ],
        &[&[]],
    );
    let scene = Scene::new(&file);

    let (status, pixels) = render(&scene, &SMOOTH, &calls::callbacks());

    assert_eq!(status, PS_OK, "{}", scene.last_error());
    assert_red(
        |x, y| pixels[y * WIDTH + x],
        |x, y| (3..7).contains(&x) && (3..6).contains(&y),
    );
}

#[test]
fn the_background_is_left_out_for_a_transparent_page() {
    let page = [
        op(15).u8(0),
        draw_moved(0, 5.0, 5.0),
        op(15).u8(1),
        op(16),
        fill_path(0, 0),
        op(16),
        fill_path(2, 0),
        op(15).u8(1),
        draw_moved(0, 9.0, 9.0),
        op(16),
    ];
    let transparent = PsRenderParams {
        flags: PS_RENDER_ANTIALIAS | PS_RENDER_TRANSPARENT_BACKGROUND,
        ..calls::PAGE_PARAMS
    };
    let list: [Bytes; 1] = [fill_path(2, 0)];

    let whole = draw(&page, &[&list]);
    let at = draw_with(&page, &[&list], &transparent);

    assert_eq!((whole(5, 5), whole(3, 2)), (RED, RED));
    assert_red(at, |x, y| (x, y) == (0, 0) || (x, y) == (9, 9));
}

#[test]
fn a_sweep_gradient_and_a_solid_paint_are_drawn() {
    let mut file = file(true);
    file.streams(&[fill_path(0, 0), fill_path(1, 2)], &[&[]]);
    let scene = Scene::new(&file);

    let (status, pixels) = render(&scene, &SMOOTH, &calls::callbacks());

    assert_eq!(status, PS_OK, "{}", scene.last_error());
    // Both stops have this color.
    assert_eq!(pixels[5 * WIDTH + 8], [64, 128, 191, 255]);
    assert_eq!(pixels[2 * WIDTH + 2], RED);
}

#[test]
fn a_cancelled_page_and_sub_lists_beyond_the_limit_are_not_drawn() {
    let mut file = file(false);
    let (inner, leaf) = ([draw_list(1)], [fill_path(0, 0)]);
    file.streams(&[draw_list(0)], &[&inner, &leaf]);
    let cancelled = 1;
    let callbacks = PsCallbacks {
        cancel_flag: &cancelled,
        ..calls::callbacks()
    };
    let limited = |max_layer_depth| {
        let options = PsContextOptions {
            max_layer_depth,
            ..OPTIONS
        };
        let scene = Scene::with(&file, &options);
        let (status, _) = render(&scene, &SMOOTH, &calls::callbacks());
        (status, scene.last_error())
    };

    let (status, pixels) = render(&Scene::new(&file), &SMOOTH, &callbacks);
    let (allowed, _) = limited(2);
    let (refused, message) = limited(1);

    assert_eq!(status, PS_ERR_CANCELLED);
    assert!(pixels.iter().all(|pixel| *pixel == NONE_DRAWN));
    assert_eq!((allowed, refused), (PS_OK, PS_ERR_UNSUPPORTED));
    assert!(
        message.starts_with("max_layer_depth: requested 2, allowed 1"),
        "{message}"
    );
}

/// An island is drawn under the transform around its layer and without the layer around that, whose clip would hide it.
#[test]
fn an_island_is_the_subtree_of_its_layer_on_what_lies_under_it() {
    let mut file = file(false);
    file.put(LAYERS, 40, layer(2, NONE, 0, 0));
    file.append(LAYERS, layer(NONE, NONE, 0, 0));
    let page = [
        fill_path(1, 0),
        transform([1.0, 0.0, 0.0, 1.0, 1.0, 1.0]),
        op(6).u32(0),
        fill_path(0, 1),
        op(6).u32(1),
        fill_path(2, 0),
        op(7),
        fill_path(0, 0),
        op(7),
        op(2),
        fill_path(0, 0),
    ];
    file.streams(&page, &[&[]]);
    let scene = Scene::new(&file);
    let island = |flags| {
        let mut pixels = vec![0_u8; WIDTH * HEIGHT * 4];
        let mut target = PsSurfaceDesc {
            pixels: pixels.as_mut_ptr(),
            width: WIDTH as u32,
            height: HEIGHT as u32,
            stride: WIDTH * 4,
            format: PS_FORMAT_RGBA8_PREMUL,
        };
        let params = PsIslandParams {
            layer_command_index: 4,
            flags,
            ..calls::ISLAND_PARAMS
        };
        // SAFETY: live handles, valid structs and a target of the size of `pixels`.
        let status = unsafe {
            let render = table().render_island;
            let callbacks = calls::callbacks();
            render(
                scene.ctx,
                scene.list,
                &params,
                &callbacks,
                &mut target,
                ptr::null_mut(),
            )
        };
        assert_eq!(status, PS_OK, "{}", scene.last_error());
        move |x: usize, y: usize| <[u8; 4]>::try_from(&pixels[(y * WIDTH + x) * 4..][..4]).unwrap()
    };

    // The opacity of the layer is 0.5.
    let half = [128, 0, 0, 128];
    let at = island(0);
    for (x, y) in (0..WIDTH).flat_map(|x| (0..HEIGHT).map(move |y| (x, y))) {
        let expected = if (x, y) == (1, 1) { half } else { NONE_DRAWN };
        assert_eq!(at(x, y), expected, "({x}, {y})");
    }
    let at = island(PS_ISLAND_INCLUDE_BACKDROP);
    assert_eq!([at(1, 1), at(8, 8)], [half, RED]);
    assert_eq!(
        [at(3, 2), at(5, 3)],
        [[64, 0, 128, 192], [127, 0, 128, 255]]
    );
    assert_eq!([at(2, 2), at(0, 0)], [NONE_DRAWN; 2]);
}
