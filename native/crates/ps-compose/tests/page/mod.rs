//! Draws a display list for the tests.

use ps_compose::{ExecuteError, Execution, ImageKey, Interpolation, Scratch, execute};
use ps_dl::DisplayList;
use ps_geom::matrix::Matrix;
use ps_raster::{Budget, Cancel, ImageRef, SurfaceMut};

/// Draws a page on a transparent square. Every image that is asked for is `image`.
pub fn draw<'a>(
    list: &'a DisplayList,
    transform: Matrix,
    side: u32,
    scratch: &mut Scratch,
    image: Option<ImageRef<'a>>,
    interpolation: Option<Interpolation>,
) -> Result<Vec<u8>, ExecuteError> {
    let budget = Budget::new(1 << 30);
    let mut pixels = vec![0; (side * side * 4) as usize];
    let mut target = SurfaceMut::from_slice(&mut pixels, side, side).unwrap();
    let images = |_: ImageKey| image;
    let execution = Execution {
        list,
        outlines: &|_| None,
        images: &images,
        interpolation,
        transform,
        antialias: true,
        skip_background: false,
        island: None,
        max_depth: 64,
        max_commands: 1 << 20,
        max_pixels: 1 << 28,
        max_layer_pixels: 1 << 28,
        max_effect_radius: 65_536.0,
        budget: &budget,
        cancel: Cancel::NEVER,
    };
    let result = execute(&execution, scratch, &mut target);
    scratch.release(&budget);
    assert_eq!(budget.used(), 0);
    result.map(|()| pixels)
}
