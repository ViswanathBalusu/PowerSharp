//! Images (spec 25 section 6.6, T26.08.03), as the managed `ImageDrawer` and `VectorImageDrawer`.
//!
//! An image is drawn by filling the unit square under its transform with a shader. A vector image is its sub-list, clipped to
//! the same square, but with effects it is an image like the others, whose pixels the caller draws.

use ps_dl::{BlendMode, CompositeOperator, Image, ImageInterpolation, Layer, Range, Rect};
use ps_geom::bounds::path_bounds;
use ps_geom::flatten::flatten;
use ps_geom::matrix::Matrix;
use ps_image::mip::level_for;
use ps_image::sample::{Interpolation, Mapping, edge_lengths};
use ps_image::{Axis, ImageLevel, Outside, Sampling, Texels};
use ps_raster::div255::multiply;
use ps_raster::{FillOptions, FillRule, Shader};
use ps_simd::Kernels;

use crate::clip_path::ClipPath;
use crate::draw::{Parts, parts};
use crate::executor::{ExecuteError, Executor, entry};
use crate::paint::Bound;
use crate::sizes;
use crate::state::Scopes;

const UNIT: ps_geom::bounds::Rect = ps_geom::bounds::Rect {
    x: 0.0,
    y: 0.0,
    width: 1.0,
    height: 1.0,
};

const CORNERS: [[f32; 2]; 4] = [[0.0, 0.0], [1.0, 0.0], [1.0, 1.0], [0.0, 1.0]];

/// The interpolation of a record of the list.
#[must_use]
pub const fn interpolation(mode: ImageInterpolation) -> Interpolation {
    match mode {
        ImageInterpolation::Bilinear => Interpolation::Bilinear,
        ImageInterpolation::Nearest => Interpolation::Nearest,
        ImageInterpolation::Bicubic => Interpolation::Bicubic,
        ImageInterpolation::HighQuality => Interpolation::HighQuality,
    }
}

/// The pixels of a `DrawImage`.
#[derive(Debug, Clone, Copy)]
pub(crate) struct DrawnImageShader<'a> {
    mapping: Mapping,
    texels: Texels<'a>,
    sampling: Sampling,
    /// The first texel of a smaller copy, and its size in relation to the image.
    origin: [f64; 2],
    scale: f64,
    opacity: u8,
}

impl Shader for DrawnImageShader<'_> {
    fn shade(&self, kernels: &Kernels, x: i32, y: i32, pixels: &mut [[u8; 4]]) {
        let [first_column, first_row] = self.origin;
        let places = (x..).map(|x| {
            let [u, v] = self.mapping.map(x, y);
            Some([
                (u - first_column) * self.scale,
                (v - first_row) * self.scale,
            ])
        });
        self.sampling.row(kernels, &self.texels, places, pixels);
        if self.opacity != u8::MAX {
            for pixel in pixels {
                *pixel = pixel.map(|channel| multiply(channel, self.opacity));
            }
        }
    }
}

/// An image command.
#[derive(Debug, Clone, Copy)]
pub(crate) struct ImageCommand {
    pub(crate) image: u32,
    pub(crate) transform: Matrix,
    pub(crate) source: Rect,
    pub(crate) opacity: f32,
    pub(crate) interpolation: ImageInterpolation,
}

impl Executor<'_, '_, '_> {
    pub(crate) fn draw_image(&mut self, command: &ImageCommand) -> Result<(), ExecuteError> {
        let Some(image) = entry(&self.execution.list.images, command.image) else {
            return Ok(());
        };
        let device = command.transform.compose(self.state.transform());
        if image.vector.is_some() && !image.has_effects {
            return self.enter_vector_image(image, command, &device);
        }
        let factor = (f64::from(command.opacity.clamp(0.0, 1.0)) * 255.0 + 0.5) as u8;
        let region = self.clip.reach(&UNIT, &device, 0.0);
        let most = self.execution.max_pixels;
        let key = sizes::drawn_image(image, &device, command.source, most);
        let Some(key) = key.filter(|_| factor > 0 && !region.is_empty()) else {
            return Ok(());
        };
        let pixels = self.image(key)?;
        let (width, height) = (pixels.width(), pixels.height());
        let source = sizes::area(command.source);
        let Some(mapping) = Mapping::new(&device, &source, width, height) else {
            return Ok(());
        };
        let mode = self.execution.interpolation;
        let mode = mode.unwrap_or(interpolation(command.interpolation));
        let level = if mode == Interpolation::HighQuality {
            let [across, down] = edge_lengths(&device);
            let across = across / (f64::from(source.width) * f64::from(width));
            level_for(across.min(down / (f64::from(source.height) * f64::from(height))))
        } else {
            0
        };
        let [columns, rows] = mapping.texels(width, height);
        let origin = [*columns.start(), *rows.start()].map(f64::from);
        let texture = self.texture(key, pixels, [columns.clone(), rows.clone()], level)?;
        let ImageLevel { image, level } = texture.bind(self.caches);
        let is_whole = level > 0;
        let shader = DrawnImageShader {
            mapping,
            texels: Texels {
                image,
                columns: if is_whole {
                    Axis::whole(image.width(), Outside::Clamp)
                } else {
                    Axis::new(&columns, Outside::Clamp)
                },
                rows: if is_whole {
                    Axis::whole(image.height(), Outside::Clamp)
                } else {
                    Axis::new(&rows, Outside::Clamp)
                },
            },
            sampling: mode.sampling(),
            origin: if is_whole { origin } else { [0.0, 0.0] },
            scale: 1.0 / f64::from(1_u32.checked_shl(level).unwrap_or(1)),
            opacity: factor,
        };
        // The rest of the square is the padding of a part that goes beyond the image, which stays transparent.
        let [left, top, right, bottom] = mapping.covered(width, height);
        if left >= right || top >= bottom {
            return Ok(());
        }
        let corners = [[left, top], [right, top], [right, bottom], [left, bottom]];
        let budget = self.execution.budget;
        self.scratch.fill.begin();
        flatten(ClipPath::quad(corners), &device, |edge| {
            self.scratch.fill.add_edge(edge, budget)
        })?;
        let options = FillOptions {
            clip: region,
            rule: FillRule::NonZero,
            antialias: self.execution.antialias,
        };
        let bound = Bound::Drawn(shader);
        let Parts {
            fill, mut canvas, ..
        } = parts!(self);
        Ok(canvas.fill(fill, &options, &bound.source())?)
    }

    /// Goes on with the sub-list of a vector image in a clip to its parallelogram.
    fn enter_vector_image(
        &mut self,
        image: &Image,
        command: &ImageCommand,
        device: &Matrix,
    ) -> Result<(), ExecuteError> {
        let list = self.execution.list;
        let Some(vector) = image.vector else {
            return Ok(());
        };
        let source = sizes::area(command.source);
        let commands = list.sub_list_commands(vector.sub_list);
        let commands = commands.filter(|_| {
            command.opacity > 0.0
                && self.is_level_allowed()
                && Mapping::is_drawable(device, &source)
        });
        let Some(commands) = commands else {
            return Ok(());
        };
        let corners = CORNERS.map(|corner| command.transform.map(corner));
        let quad = ClipPath::quad(corners);
        let transform = *self.state.transform();
        self.clip
            .push_path(quad.clone(), &transform, FillRule::NonZero, true)?;
        let matrix =
            sizes::vector_transform(image, vector.size, command.source, &command.transform);
        let mut closes = Scopes::Clip;
        if command.opacity < 1.0 {
            let bounds = path_bounds(quad);
            self.push_layer(&Layer {
                opacity: command.opacity,
                blend: BlendMode::Normal,
                isolated: true,
                clip_path: None,
                mask: None,
                effects: Range::default(),
                bounds: Some([bounds.x, bounds.y, bounds.width, bounds.height]),
                composite: CompositeOperator::SourceOver,
            })?;
            closes = Scopes::Layer;
        }
        Ok(self.state.enter(commands, &matrix, closes)?)
    }
}
