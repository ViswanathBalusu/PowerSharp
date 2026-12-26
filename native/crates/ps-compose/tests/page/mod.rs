//! Draws a display list for the tests.
#![allow(dead_code, reason = "each test file uses a part")]

use ps_compose::pool::{Pool, Threads};
use ps_compose::{ExecuteError, Execution, ImageKey, Interpolation, Scratch, execute};
use ps_dl::DisplayList;
use ps_geom::matrix::Matrix;
use ps_raster::simd::Kernels;
use ps_raster::{Alone, Budget, Cancel, Crew, ImageRef, SurfaceMut};

/// Threads that share every step, however few pixels it has.
pub struct Eager<'p>(pub Threads<'p>);

impl Crew for Eager<'_> {
    fn threads(&self) -> usize {
        self.0.threads()
    }

    fn kernels(&self) -> &'static Kernels {
        self.0.kernels()
    }

    fn run(&self, count: usize, task: &(dyn Fn(usize) + Sync)) {
        self.0.run(count, task);
    }

    fn lanes(&self, _pixels: usize, _least: usize) -> usize {
        self.threads()
    }
}

/// Draws a page on a transparent square, once on one thread and once on three. Every image that is asked for is `image`.
pub fn draw<'a>(
    list: &'a DisplayList,
    transform: Matrix,
    side: u32,
    scratch: &mut Scratch,
    image: Option<ImageRef<'a>>,
    interpolation: Option<Interpolation>,
) -> Result<Vec<u8>, ExecuteError> {
    let mut pool = Pool::new(3);
    let threads = Eager(Threads::new(&mut pool, Kernels::best()));
    let size = [side, side];
    let shared = draw_with(
        &threads,
        list,
        transform,
        size,
        scratch,
        image,
        interpolation,
    );
    let alone = draw_with(&Alone, list, transform, size, scratch, image, interpolation);
    assert!(shared == alone, "three threads draw something else");
    alone
}

/// Draws a page on a transparent surface with the given threads.
pub fn draw_with<'a>(
    crew: &dyn Crew,
    list: &'a DisplayList,
    transform: Matrix,
    [width, height]: [u32; 2],
    scratch: &mut Scratch,
    image: Option<ImageRef<'a>>,
    interpolation: Option<Interpolation>,
) -> Result<Vec<u8>, ExecuteError> {
    let budget = Budget::new(1 << 30);
    let mut pixels = vec![0; (width * height * 4) as usize];
    let mut target = SurfaceMut::from_slice(&mut pixels, width, height).unwrap();
    let images = |_: ImageKey| image;
    let execution = Execution {
        list,
        outlines: &|_| None,
        images: &images,
        interpolation,
        transform,
        grid: [0; 2],
        antialias: true,
        skip_background: false,
        island: None,
        max_depth: 64,
        max_commands: 1 << 20,
        max_pixels: 1 << 28,
        max_layer_pixels: 1 << 28,
        max_effect_radius: 65_536.0,
        crew,
        budget: &budget,
        cancel: Cancel::NEVER,
    };
    let result = execute(&execution, scratch, &mut target);
    scratch.release(&budget);
    assert_eq!(budget.used(), 0);
    result.map(|()| pixels)
}
