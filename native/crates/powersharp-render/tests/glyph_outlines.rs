//! The glyph outline sink and cache (T26.03.03, FR-NAT-028). The managed encoder embeds every outline, so the lists here are
//! built by hand: outline 0 is embedded, the others are requested.
#![allow(
    clippy::expect_used,
    clippy::indexing_slicing,
    clippy::panic,
    clippy::unwrap_used,
    reason = "a helper of a test fails the test"
)]

mod calls;
mod scene;
#[path = "../../ps-dl/tests/support/mod.rs"]
mod support;

use core::ffi::c_void;
use core::ptr;

use powersharp_render::abi_types::{
    PS_ERR_CALLBACK, PS_ERR_CANCELLED, PS_ERR_LIMIT, PS_OK, PsCallbacks, PsContextOptions,
    PsPathSink, PsStatus,
};
use powersharp_render::context::acquire;
use ps_dl::{Point, Verb};
use scene::{OPTIONS, Scene, table};
use support::*;

type Draw = fn(*mut PsPathSink);

/// The caller's side: `draw` delivers every outline.
struct Host {
    draw: Draw,
    asked: Vec<u32>,
    sink: *mut PsPathSink,
    status: PsStatus,
    cancel: i32,
    cancels: bool,
}

impl Host {
    fn new(draw: Draw) -> Self {
        Self {
            draw,
            asked: Vec::new(),
            sink: ptr::null_mut(),
            status: PS_OK,
            cancel: 0,
            cancels: false,
        }
    }

    fn render(&mut self, scene: &Scene) -> PsStatus {
        let host: *mut Self = self;
        let callbacks = PsCallbacks {
            user: host.cast(),
            get_glyph_outline: Some(get_glyph_outline),
            // SAFETY: `host` is valid; only the address is taken.
            cancel_flag: unsafe { &raw const (*host).cancel },
            ..calls::callbacks()
        };
        scene.page(&calls::PAGE_PARAMS, &callbacks)
    }

    /// Renders and returns the outlines that were asked for.
    fn asked(&mut self, scene: &Scene) -> Vec<u32> {
        assert_eq!(self.render(scene), PS_OK, "{}", scene.last_error());
        core::mem::take(&mut self.asked)
    }
}

unsafe extern "C" fn get_glyph_outline(
    user: *mut c_void,
    outline: u32,
    sink: *mut PsPathSink,
) -> PsStatus {
    // SAFETY: `user` is the `Host` of the test, which nothing else borrows during the call.
    let host = unsafe { &mut *user.cast::<Host>() };
    host.asked.push(outline);
    host.sink = sink;
    (host.draw)(sink);
    host.cancel = i32::from(host.cancels);
    host.status
}

fn move_to(sink: *mut PsPathSink, x: f32, y: f32) {
    // SAFETY: the sink is one that a live context passed to the callback.
    unsafe { (table().path_sink_move_to)(sink, x, y) };
}

fn line_to(sink: *mut PsPathSink, x: f32, y: f32) {
    // SAFETY: as for `move_to`.
    unsafe { (table().path_sink_line_to)(sink, x, y) };
}

fn close(sink: *mut PsPathSink) {
    // SAFETY: as for `move_to`.
    unsafe { (table().path_sink_close)(sink) };
}

fn every_verb(sink: *mut PsPathSink) {
    move_to(sink, 1.0, 2.0);
    line_to(sink, 3.0, 4.0);
    // SAFETY: as for `move_to`.
    unsafe {
        (table().path_sink_quad_to)(sink, 5.0, 6.0, 7.0, 8.0);
        (table().path_sink_cubic_to)(sink, 9.0, 10.0, 11.0, 12.0, 13.0, 14.0);
    }
    close(sink);
}

/// A list whose run i has the glyphs of `runs[i]`, given by their outlines; outline 0 is embedded.
fn glyphs(outlines: u32, runs: &[&[u32]], page: &[Bytes], sub_lists: &[&[Bytes]]) -> File {
    let mut file = File::full();
    for _ in 1..outlines {
        file.append(GLYPH_OUTLINES, Bytes::new().zeros(24));
    }
    let mut records = Vec::new();
    let mut all = Vec::new();
    let mut first = 0;
    for run in runs {
        records.extend(glyph_run(first, run.len() as u32).0);
        all.extend(run.iter().flat_map(|&outline| glyph(outline).0));
        first += run.len() as u32;
    }
    file.put(GLYPH_RUNS, 24, Bytes(records));
    file.put(GLYPHS, 32, Bytes(all));
    file.streams(page, sub_lists);
    file
}

fn draw_run(run: u32) -> Bytes {
    op(11).u32(run).u32(0).u32(NONE).u32(NONE)
}

fn two_runs() -> File {
    let clip = op(4).u32(1);
    glyphs(
        4,
        &[&[2, 0, 1, 2], &[3, 1]],
        &[draw_run(0), clip, op(5), draw_run(0)],
        &[&[]],
    )
}

#[test]
fn a_context_requests_each_outline_once_and_another_context_again() {
    let first = Scene::new(&two_runs());
    let second = Scene::new(&two_runs());
    let mut host = Host::new(every_verb);

    // Outline 0 is embedded; 1 is in both runs and 3 only in the run of the clip.
    assert_eq!(host.asked(&first), [1, 2, 3]);
    assert_eq!(host.asked(&first), []);
    assert_eq!(host.asked(&second), [1, 2, 3]);

    // SAFETY: the context is live.
    let held = unsafe { acquire(first.ctx) }.unwrap();
    // SAFETY: the list is live.
    let list = unsafe { &*first.list };
    let outline = held.glyphs().get(list, 2).unwrap();
    use Verb::{Close, CubicTo, LineTo, MoveTo, QuadTo};
    assert_eq!(outline.verbs, [MoveTo, LineTo, QuadTo, CubicTo, Close]);
    let points: Vec<Point> = (0..7)
        .map(|index| [2.0 * index as f32 + 1.0, 2.0 * index as f32 + 2.0])
        .collect();
    assert_eq!(outline.points, points);
    assert!(held.glyphs().get(list, 0).is_none());
}

#[test]
fn a_page_requests_only_the_outlines_that_it_draws() {
    let page = [draw_run(0), draw_list(0)];
    let file = glyphs(
        5,
        &[&[1], &[2], &[3], &[4]],
        &page,
        &[&[draw_run(1)], &[draw_run(2)]],
    );

    assert_eq!(Host::new(every_verb).asked(&Scene::new(&file)), [1, 2]);
}

#[test]
fn the_same_ids_of_two_lists_are_different_outlines() {
    let mut scene = Scene::new(&two_runs());
    let other = Scene::new(&two_runs());
    let mut host = Host::new(every_verb);
    let render = |host: &mut Host, scene: &mut Scene, list| {
        let own = core::mem::replace(&mut scene.list, list);
        let asked = host.asked(scene);
        scene.list = own;
        asked
    };
    let own = scene.list;

    assert_eq!(render(&mut host, &mut scene, own), [1, 2, 3]);
    assert_eq!(render(&mut host, &mut scene, other.list), [1, 2, 3]);
    assert_eq!(render(&mut host, &mut scene, own), []);

    // The outlines of a released list go at the next render, and with them the others.
    drop(other);
    assert_eq!(host.asked(&scene), [1, 2, 3]);
    // SAFETY: the context is live.
    assert_eq!(unsafe { acquire(scene.ctx) }.unwrap().glyphs().len(), 3);
}

#[test]
fn sink_calls_after_the_callback_returned_are_ignored() {
    let scene = Scene::new(&two_runs());
    let mut host = Host::new(every_verb);
    host.asked(&scene);

    line_to(host.sink, f32::NAN, 0.0);
    close(host.sink);
    move_to(ptr::null_mut(), 0.0, 0.0);

    // SAFETY: the context is live.
    let held = unsafe { acquire(scene.ctx) }.unwrap();
    assert_eq!(held.sink().ignored_calls(), 2);
    drop(held);
    assert_eq!(host.asked(&scene), []);
}

#[test]
fn an_invalid_outline_is_a_callback_error_and_is_not_kept() {
    let cases: [(Draw, &str); 5] = [
        (|sink| move_to(sink, f32::NAN, 0.0), "not finite"),
        (
            |sink| {
                move_to(sink, 0.0, 0.0);
                line_to(sink, 0.0, f32::INFINITY);
                line_to(sink, 1.0, 1.0);
            },
            "not finite",
        ),
        (|sink| line_to(sink, 1.0, 1.0), "no move_to"),
        (close, "no move_to"),
        (
            |sink| {
                every_verb(sink);
                line_to(sink, 1.0, 1.0);
            },
            "no move_to",
        ),
    ];
    for (draw, message) in cases {
        let scene = Scene::new(&two_runs());
        let mut host = Host::new(draw);

        assert_eq!(host.render(&scene), PS_ERR_CALLBACK);

        let text = scene.last_error();
        assert!(text.starts_with("get_glyph_outline: outline 1: "), "{text}");
        assert!(text.contains(message), "{text}");
        assert_eq!(Host::new(every_verb).asked(&scene), [1, 2, 3]);
    }
}

#[test]
fn a_move_to_without_a_segment_is_dropped() {
    let scene = Scene::new(&two_runs());
    let mut host = Host::new(|sink| {
        move_to(sink, 9.0, 9.0);
        move_to(sink, 1.0, 1.0);
        close(sink);
        move_to(sink, 8.0, 8.0);
    });
    host.asked(&scene);

    // SAFETY: the context and the list are live.
    let (held, list) = unsafe { (acquire(scene.ctx).unwrap(), &*scene.list) };
    let outline = held.glyphs().get(list, 1).unwrap();
    assert_eq!(outline.verbs, [Verb::MoveTo, Verb::Close]);
    assert_eq!(outline.points, [[1.0, 1.0]]);
}

#[test]
fn a_failing_callback_and_a_cancellation_keep_what_was_delivered() {
    let scene = Scene::new(&two_runs());
    let mut host = Host::new(every_verb);
    host.status = -3;
    assert_eq!(host.render(&scene), PS_ERR_CALLBACK);
    assert_eq!(
        scene.last_error(),
        "get_glyph_outline returned status -3 for outline 1"
    );

    let mut host = Host::new(every_verb);
    host.cancels = true;
    assert_eq!(host.render(&scene), PS_ERR_CANCELLED);
    assert_eq!(host.asked, [1]);
}

/// 1,000 lines: 8,192 bytes of points and 1,024 of verbs in the cache, or twice as many while a buffer has grown.
/// An outline of about 9 KB. All of it is within one step of the pixel grid, so that drawing it takes no memory.
fn long(sink: *mut PsPathSink) {
    move_to(sink, 0.0, 0.0);
    for index in 1..1000 {
        line_to(sink, index as f32 * 1e-9, 0.0);
    }
}

#[test]
fn outlines_that_do_not_fit_clear_the_cache_between_pages() {
    // Each run has two outlines of about 9 KB; the budget has room for three.
    let file = |run: u32| glyphs(5, &[&[1, 2], &[3, 4]], &[draw_run(run)], &[&[]]);
    let options = PsContextOptions {
        memory_budget_bytes: 36_000,
        ..OPTIONS
    };
    let mut scene = Scene::with(&file(0), &options);
    let mut other = Scene::new(&file(1));
    let mut host = Host::new(long);

    assert_eq!(host.asked(&scene), [1, 2]);
    // SAFETY: the context is live.
    let used = |scene: &Scene| unsafe { &*scene.ctx }.budget().used();
    let two = used(&scene);
    // The outlines, and the 4 KB in which the context keeps what it knows of drawn glyphs.
    assert!((18_432..24_000).contains(&two), "{two}");

    core::mem::swap(&mut scene.list, &mut other.list);
    // Outline 3 still fits, outline 4 does not: the cache is cleared and the page starts over.
    assert_eq!(host.asked(&scene), [3, 4, 3, 4]);
    assert_eq!(used(&scene), two);
    assert_eq!(host.asked(&scene), []);

    core::mem::swap(&mut scene.list, &mut other.list);
    assert_eq!(host.asked(&scene), [1, 2, 1, 2]);

    // A page whose own outlines are too large is an error, and the next page finds the memory free.
    let small = PsContextOptions {
        memory_budget_bytes: 15_000,
        ..OPTIONS
    };
    let scene = Scene::with(&file(0), &small);
    assert_eq!(host.render(&scene), PS_ERR_LIMIT);
    let text = scene.last_error();
    assert!(
        text.starts_with("memory_budget_bytes: requested ")
            && text.ends_with("allowed 15000 (glyph outlines)"),
        "{text}"
    );
}
