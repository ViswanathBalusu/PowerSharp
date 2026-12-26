//! From a paint of the list to a shader (T26.07.01 to T26.07.06), as the managed `ShaderFactory`.
//!
//! A paint is prepared first, which may build a color table, a map, a tile or smaller copies of an image in the caches of the
//! call, and is then bound to what the caches hold. Only one paint is prepared at a time, because the preparation of the next
//! one may empty a cache.

use ps_dl::{
    Alignment, AlphaInterpolation, ExtendMode, Gradient, GradientSpace, Image, ImageTileMode,
    Paint, PaintSource, Point, Tile,
};
use ps_geom::bounds::Rect;
use ps_geom::matrix::Matrix;
use ps_image::mip::level_for;
use ps_image::sample::{Interpolation, edge_lengths};
use ps_image::{ImageLevel, Sampling};
use ps_paint::image_paint::{ImagePaint, ImageShader, TileMode};
use ps_paint::linear::{LinearGradient, LinearShader};
use ps_paint::lut::{Interpolation as Colors, LAST_INDEX, Stop};
use ps_paint::pattern::{Layout, PatternShader, draw_image};
use ps_paint::radial::{Circle, Radial, RadialGradient, RadialShader};
use ps_paint::rect::{RectGradient, RectShader};
use ps_paint::shape::{Placement, ShapeMap, ShapeShader, bounds_of, place};
use ps_paint::sweep::{SweepGradient, SweepShader};
use ps_paint::{Extend, GradientTable, PaintSpace, solid};
use ps_raster::{ImageRef, PixelBox, PixelColor, Source, SurfaceMut};

use crate::caches::{Caches, ImageKey, TileKey, TilePixels};
use crate::executor::{ExecuteError, Executor, entry};
use crate::image_cmd::DrawnImageShader;
use crate::sizes;

/// The colors of a gradient.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Table(usize);

/// The pixels of an image, or of a smaller copy of it.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Texture<'a> {
    pub(crate) image: ImageRef<'a>,
    /// The pyramid in the caches and the level of it, when it is a smaller copy.
    pub(crate) level: Option<(usize, u32)>,
}

impl Texture<'_> {
    /// The pixels and how many times smaller they are, as a power of 2.
    pub(crate) fn bind<'s>(&'s self, caches: &'s Caches<'_>) -> ImageLevel<'s> {
        let smaller = self.level.and_then(|(pyramid, level)| {
            let image = caches.pyramids.get(pyramid)?.level(level)?;
            Some(ImageLevel { image, level })
        });
        smaller.unwrap_or(ImageLevel {
            image: self.image,
            level: 0,
        })
    }
}

/// A paint that waits for its caches.
#[derive(Debug, Clone, Copy)]
pub(crate) enum Prepared<'a> {
    Solid(PixelColor),
    Linear(LinearGradient, PaintSpace, Table),
    Radial(RadialGradient, PaintSpace, Table),
    /// With the color of the first stop.
    Sweep(SweepGradient, PaintSpace, Table, [u8; 4]),
    Rect(RectGradient, PaintSpace, Table),
    Shape(usize, Table),
    Pattern(Layout, usize),
    Image(ImagePaint, Texture<'a>, Sampling),
}

/// A shader of any kind.
#[derive(Debug, Clone, Copy)]
pub(crate) enum Bound<'s> {
    Solid(PixelColor),
    Linear(LinearShader<'s>),
    Radial(RadialShader<'s>),
    Sweep(SweepShader<'s>),
    Rect(RectShader<'s>),
    Shape(ShapeShader<'s>),
    Pattern(PatternShader<'s>),
    Image(ImageShader<'s>),
    Drawn(DrawnImageShader<'s>),
}

impl Bound<'_> {
    pub(crate) const fn source(&self) -> Source<'_> {
        match self {
            Self::Solid(color) => Source::Solid(*color),
            Self::Linear(shader) => Source::Shader(shader),
            Self::Radial(shader) => Source::Shader(shader),
            Self::Sweep(shader) => Source::Shader(shader),
            Self::Rect(shader) => Source::Shader(shader),
            Self::Shape(shader) => Source::Shader(shader),
            Self::Pattern(shader) => Source::Shader(shader),
            Self::Image(shader) => Source::Shader(shader),
            Self::Drawn(shader) => Source::Shader(shader),
        }
    }
}

impl Prepared<'_> {
    /// The shader; `None` when a cache lost its part, which does not happen.
    pub(crate) fn bind<'s>(&'s self, caches: &'s Caches<'_>) -> Option<Bound<'s>> {
        let table = |table: &Table| caches.tables.get(table.0);
        Some(match self {
            Self::Solid(color) => Bound::Solid(*color),
            Self::Linear(gradient, space, colors) => {
                Bound::Linear(gradient.shader(*space, table(colors)?))
            }
            Self::Radial(gradient, space, colors) => {
                Bound::Radial(gradient.shader(*space, table(colors)?))
            }
            Self::Sweep(gradient, space, colors, first) => {
                Bound::Sweep(gradient.shader(*space, table(colors)?, *first))
            }
            Self::Rect(gradient, space, colors) => {
                Bound::Rect(gradient.shader(*space, table(colors)?))
            }
            Self::Shape(map, colors) => Bound::Shape(ShapeShader {
                map: caches.maps.get(*map)?,
                table: table(colors)?,
            }),
            Self::Pattern(layout, tile) => {
                Bound::Pattern(layout.shader(caches.tiles.get(*tile)?.image()?))
            }
            Self::Image(paint, texture, sampling) => {
                Bound::Image(paint.shader(texture.bind(caches).image, *sampling))
            }
        })
    }
}

/// The box that an image paint is placed in.
#[derive(Debug, Clone, Copy)]
pub(crate) enum Place {
    /// In the current space.
    Box(Rect),
    /// The surface that is drawn on.
    Surface,
    /// Pixels, which are the ones that are painted.
    Pixels(PixelBox),
}

/// The transform that a paint is used under and the pixels that it is used for.
#[derive(Debug, Clone, Copy)]
struct Use<'t> {
    transform: &'t Matrix,
    pixels: PixelBox,
}

fn extend(mode: ExtendMode) -> Extend {
    match mode {
        ExtendMode::Pad => Extend::Pad,
        ExtendMode::Repeat => Extend::Repeat,
        ExtendMode::Reflect => Extend::Reflect,
    }
}

fn colors(gradient: &Gradient) -> Colors {
    Colors {
        linear: gradient.space == GradientSpace::LinearSrgb,
        premultiplied: gradient.alpha == AlphaInterpolation::Premultiplied,
    }
}

fn tile_mode(mode: ImageTileMode) -> TileMode {
    match mode {
        ImageTileMode::None => TileMode::None,
        ImageTileMode::Tile => TileMode::Tile,
        ImageTileMode::FlipX => TileMode::FlipX,
        ImageTileMode::FlipY => TileMode::FlipY,
        ImageTileMode::FlipXy => TileMode::FlipXy,
    }
}

/// `None` for a color that changes nothing.
fn color(color: PixelColor) -> Option<Prepared<'static>> {
    (!color.is_transparent()).then_some(Prepared::Solid(color))
}

impl<'a> Executor<'a, '_, '_> {
    /// Prepares a paint of the list that is used under the current transform. `None` when it draws nothing.
    pub(crate) fn prepare(
        &mut self,
        index: u32,
        place: Place,
    ) -> Result<Option<Prepared<'a>>, ExecuteError> {
        let transform = *self.state.transform();
        self.prepare_under(index, place, &transform)
    }

    /// [`Self::prepare`] under another transform.
    pub(crate) fn prepare_under(
        &mut self,
        index: u32,
        place: Place,
        transform: &Matrix,
    ) -> Result<Option<Prepared<'a>>, ExecuteError> {
        let Some(paint) = entry(&self.execution.list.paints, index) else {
            return Ok(None);
        };
        if let PaintSource::Solid(value) = paint.source {
            return Ok(color(solid::pixel(value)));
        }
        let matrix = Matrix(paint.transform);
        let Some(space) = PaintSpace::new(&matrix, transform) else {
            return Ok(None);
        };
        let used = Use {
            transform,
            pixels: match place {
                Place::Pixels(pixels) => pixels,
                Place::Box(_) | Place::Surface => self.layers.pixels(self.target),
            },
        };
        match paint.source {
            PaintSource::Solid(_) => Ok(None),
            PaintSource::Linear {
                start,
                end,
                gradient,
            } => {
                let table = self.table(index, &gradient)?;
                let line = LinearGradient::new(start, end, extend(gradient.extend));
                Ok(match line {
                    Some(line) => Some(Prepared::Linear(line, space, table)),
                    None => self.last_color(table),
                })
            }
            PaintSource::Radial {
                focal_center,
                focal_radius,
                center,
                radius,
                gradient,
            } => {
                let circle = |center: Point, radius| Circle { center, radius };
                let table = self.table(index, &gradient)?;
                let radial = Radial::new(
                    circle(focal_center, focal_radius),
                    circle(center, radius),
                    extend(gradient.extend),
                );
                Ok(match radial {
                    Radial::Gradient(radial) => Some(Prepared::Radial(radial, space, table)),
                    Radial::LastColor => self.last_color(table),
                    Radial::Nothing => None,
                })
            }
            PaintSource::Rect {
                focus,
                bounds,
                gradient,
            } => {
                let table = self.table(index, &gradient)?;
                let gradient = RectGradient::new(&sizes::area(focus), &sizes::area(bounds));
                Ok(Some(Prepared::Rect(gradient, space, table)))
            }
            PaintSource::Shape {
                boundary,
                focus,
                gradient,
            } => self.shape(
                index,
                boundary,
                &sizes::area(focus),
                &gradient,
                (&space, &used.pixels),
            ),
            PaintSource::Pattern { tile, rect } => self.pattern(tile, &sizes::area(rect), space),
            PaintSource::Image { .. } => self.image_paint(paint, &space, place, &used),
            PaintSource::Sweep {
                center,
                start_angle,
                end_angle,
                gradient,
            } => {
                let mode = extend(gradient.extend);
                let Some(sweep) = SweepGradient::new(center, [start_angle, end_angle], mode) else {
                    return Ok(None);
                };
                let table = self.table(index, &gradient)?;
                let stops = gradient.stops.of(&self.execution.list.stops);
                let first = stops
                    .first()
                    .map(|stop| colors(&gradient).pixel(stop.color));
                let first = first.unwrap_or_default();
                Ok(Some(Prepared::Sweep(sweep, space, table, first)))
            }
        }
    }

    fn table(&mut self, paint: u32, gradient: &Gradient) -> Result<Table, ExecuteError> {
        if let Some(table) = self.caches.tables.find(&paint) {
            return Ok(Table(table));
        }
        let budget = self.execution.budget;
        self.caches.before_table()?;
        let stops = gradient.stops.of(&self.execution.list.stops);
        let stops = stops.iter().map(|stop| Stop {
            offset: stop.offset,
            color: stop.color,
        });
        let table = GradientTable::new(stops, colors(gradient), budget)?;
        Ok(Table(self.caches.tables.push(paint, table, budget)?))
    }

    fn last_color(&self, table: Table) -> Option<Prepared<'a>> {
        let table = self.caches.tables.get(table.0)?;
        color(PixelColor::from_premultiplied(table.at(LAST_INDEX)))
    }

    fn shape(
        &mut self,
        paint: u32,
        boundary: u32,
        focus: &Rect,
        gradient: &Gradient,
        (space, surface): (&PaintSpace, &PixelBox),
    ) -> Result<Option<Prepared<'a>>, ExecuteError> {
        let (list, budget) = (self.execution.list, self.execution.budget);
        let Some(path) = entry(&list.paths, boundary) else {
            return Ok(None);
        };
        let to_device = space.to_device();
        let PixelBox {
            left,
            top,
            right,
            bottom,
        } = *surface;
        let key = (
            paint,
            to_device.0.map(f32::to_bits),
            [left, top, right, bottom],
        );
        let map = match self.caches.maps.find(&key) {
            Some(map) => map,
            None => {
                let (bounds, is_empty) = bounds_of(list.segments(path));
                let most = self.execution.max_layer_pixels;
                let pixels = match place(&bounds, is_empty, to_device, most) {
                    Placement::NotFinite => return Ok(None),
                    Placement::TooLarge => {
                        return Err(ExecuteError::Unsupported("shape gradients of this size"));
                    }
                    Placement::Pixels(pixels) => pixels,
                };

                self.caches.before_map()?;
                let map = ShapeMap::new(
                    focus,
                    list.segments(path),
                    to_device,
                    &pixels,
                    surface,
                    &mut self.scratch.shape,
                    (budget, self.execution.crew, self.execution.cancel),
                )?;
                let Some(map) = map else {
                    return Ok(None);
                };
                self.caches.maps.push(key, map, budget)?
            }
        };
        let table = self.table(paint, gradient)?;
        Ok(Some(Prepared::Shape(map, table)))
    }

    fn pattern(
        &mut self,
        tile: Tile,
        rect: &Rect,
        space: PaintSpace,
    ) -> Result<Option<Prepared<'a>>, ExecuteError> {
        let layout = Layout::new(rect, space);
        if !sizes::is_tile_small(&layout) {
            return Err(ExecuteError::Unsupported("pattern tiles of this size"));
        }
        let (is_image, content) = match tile {
            Tile::SubList(sub_list) => (false, sub_list),
            Tile::Image(image) => (true, image),
        };
        let key = TileKey {
            is_image,
            content,
            rect: [rect.x, rect.y, rect.width, rect.height].map(f32::to_bits),
            size: [layout.width, layout.height],
            flip: [layout.flip_x, layout.flip_y],
        };
        let index = match self.caches.tiles.find(&key) {
            Some(index) => index,
            None => {
                let Some(tile) = self.draw_tile(tile, &layout)? else {
                    return Ok(None);
                };
                self.caches.before_tile(tile.pixels.len())?;
                self.caches.tiles.push(key, tile, self.execution.budget)?
            }
        };
        let is_empty = self
            .caches
            .tiles
            .get(index)
            .is_none_or(|tile| tile.is_empty);
        Ok((!is_empty).then_some(Prepared::Pattern(layout, index)))
    }

    /// The pixels of a tile; `None` when its content does not exist.
    fn draw_tile(
        &mut self,
        tile: Tile,
        layout: &Layout,
    ) -> Result<Option<TilePixels<'a>>, ExecuteError> {
        let (width, height) = (layout.width, layout.height);
        let mut pixels = self.execution.budget.alloc_surface(width, height)?;
        let Some(mut target) = SurfaceMut::from_slice(&mut pixels, width, height) else {
            return Ok(None);
        };
        match tile {
            Tile::SubList(sub_list) => {
                self.draw_sub_list(sub_list, &layout.transform(), [0; 2], &mut target)?;
            }
            Tile::Image(image) => {
                let Some(image) = entry(&self.execution.list.images, image) else {
                    return Ok(None);
                };
                let image = self.image(sizes::tile_image(image, layout))?;
                draw_image(&image, layout, &mut target, self.execution.cancel)?;
            }
        }
        let (bytes, _) = pixels.as_chunks::<4>();
        let is_empty = bytes.iter().all(|&[_, _, _, alpha]| alpha == 0);
        Ok(Some(TilePixels {
            pixels,
            size: [width, height],
            is_empty,
        }))
    }

    /// The pixels of an image that the walk before the call asked for.
    pub(crate) fn image(&self, key: ImageKey) -> Result<ImageRef<'a>, ExecuteError> {
        (self.execution.images)(key).ok_or(ExecuteError::MissingImage(key))
    }

    /// The image, or a smaller copy of the texels of a part of it, for a scale that `level` tells.
    pub(crate) fn texture(
        &mut self,
        key: ImageKey,
        image: ImageRef<'a>,
        part: [core::ops::RangeInclusive<i32>; 2],
        level: u32,
    ) -> Result<Texture<'a>, ExecuteError> {
        let level = if level == 0 {
            None
        } else {
            let (pyramid, last) = self.caches.pyramid((key, part), image, level)?;
            (last > 0).then_some((pyramid, last))
        };
        Ok(Texture { image, level })
    }

    fn image_paint(
        &mut self,
        paint: &Paint,
        space: &PaintSpace,
        place: Place,
        used: &Use<'_>,
    ) -> Result<Option<Prepared<'a>>, ExecuteError> {
        let PaintSource::Image {
            image,
            tile_mode: mode,
            alignment,
            scale,
        } = paint.source
        else {
            return Ok(None);
        };
        let Some(image) = entry(&self.execution.list.images, image) else {
            return Ok(None);
        };
        let area = match place {
            Place::Box(area) => area,
            Place::Surface | Place::Pixels(_) => {
                let surface = Rect {
                    x: used.pixels.left as f32,
                    y: used.pixels.top as f32,
                    width: used.pixels.width() as f32,
                    height: used.pixels.height() as f32,
                };
                match used.transform.inverse() {
                    Some(inverse) => surface.transformed(&inverse),
                    None => return Ok(None),
                }
            }
        };
        self.placed_image(image, scale, space, paint, &area, (mode, alignment))
    }

    fn placed_image(
        &mut self,
        image: &Image,
        scale: [f32; 2],
        space: &PaintSpace,
        paint: &Paint,
        area: &Rect,
        (mode, alignment): (ImageTileMode, Alignment),
    ) -> Result<Option<Prepared<'a>>, ExecuteError> {
        let tile = sizes::natural_tile(image, scale);
        let most = self.execution.max_pixels;
        let matrix = Matrix(paint.transform);
        let alignment = alignment as u8;
        let placed = ImagePaint::new(space, &matrix, area, tile, tile_mode(mode), alignment);
        let size = sizes::painted_image(image, scale, space, most);
        let (Some(placed), Some((key, device))) = (placed, size) else {
            return Ok(None);
        };
        let pixels = self.image(key)?;
        // A paint has no interpolation of its own.
        let interpolation = self.execution.interpolation;
        let interpolation = interpolation.unwrap_or(Interpolation::Bilinear);
        let (width, height) = (pixels.width(), pixels.height());
        let level = if interpolation == Interpolation::HighQuality {
            let [across, down] = edge_lengths(&device);
            level_for((across / f64::from(width)).min(down / f64::from(height)))
        } else {
            0
        };
        let last = |count: u32| 0..=i32::try_from(count).unwrap_or(i32::MAX).saturating_sub(1);
        let texture = self.texture(key, pixels, [last(width), last(height)], level)?;
        Ok(Some(Prepared::Image(
            placed,
            texture,
            interpolation.sampling(),
        )))
    }
}
