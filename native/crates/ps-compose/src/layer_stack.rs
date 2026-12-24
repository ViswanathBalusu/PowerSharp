//! The open layers of a surface (FR-NAT-068, T26.09.01), as the managed `LayerStack`: where a layer is drawn, and what happens when
//! it ends.
//!
//! The clips around a layer are those of the surface around it. They do not apply to its content but to the finished layer, and so
//! does the clip path of the layer itself.

use ps_dl::{CompositeOperator, Layer, Segments};
use ps_geom::matrix::Matrix;
use ps_raster::{Budget, Buffer, ClipStack, FillRule, PixelBox, Plane, SurfaceMut};

use crate::clip_path::ClipPath;
use crate::effects::stack::EffectLayer;
use crate::executor::{ExecuteError, Executor, entry};
use crate::layer::{
    Compositor, LayerSurface, Under, device_bounds, finish, initialize, is_pass_through,
    opacity_factor,
};

/// An open layer.
#[derive(Debug)]
struct Frame<'a> {
    layer: Layer,
    /// The clips of the surface around the layer, when the content has its own.
    clip: Option<ClipStack<'a, ClipPath<'a>>>,
    /// The number of clips before that of the layer.
    clip_depth: usize,
    has_surface: bool,
}

/// The open layers.
#[derive(Debug)]
pub(crate) struct LayerStack<'a> {
    budget: &'a Budget,
    frames: Buffer<Frame<'a>>,
    surfaces: Buffer<LayerSurface<'a>>,
}

impl<'a> LayerStack<'a> {
    pub(crate) const fn new(budget: &'a Budget) -> Self {
        Self {
            budget,
            frames: Buffer::new(),
            surfaces: Buffer::new(),
        }
    }

    /// The surface that is drawn on: that of the innermost layer that has one, or `base`.
    pub(crate) fn target<'s>(&'s mut self, base: &'s mut SurfaceMut<'_>) -> SurfaceMut<'s> {
        self.split(base).0
    }

    /// The surface that is drawn on and what lies under it.
    fn split<'s>(&'s mut self, base: &'s mut SurfaceMut<'_>) -> (SurfaceMut<'s>, Under<'s, 'a>) {
        let layers: &'s mut [LayerSurface<'a>] = &mut self.surfaces;
        let split = layers.split_last_mut().and_then(|(top, layers)| {
            let bounds = top.is_group.then_some(top.bounds);
            let side = |length: usize| u32::try_from(length).unwrap_or(0);
            let (width, height) = (side(top.bounds.width()), side(top.bounds.height()));
            let bytes = top.content.values_mut().as_flattened_mut();
            Some((
                SurfaceMut::from_slice(bytes, width, height)?,
                bounds,
                layers,
            ))
        });
        match split {
            Some((target, bounds, layers)) => {
                let under = Under {
                    bounds,
                    layers,
                    base: base.as_image(),
                };
                (target, under)
            }
            None => {
                let under = Under {
                    bounds: None,
                    layers: &[],
                    base: ps_raster::ImageRef::EMPTY,
                };
                (base.reborrow(), under)
            }
        }
    }

    /// The pixels of the surface that is drawn on.
    pub(crate) fn pixels(&self, base: &SurfaceMut<'_>) -> PixelBox {
        match self.surfaces.last() {
            Some(layer) => layer.bounds.moved(
                layer.bounds.left.saturating_neg(),
                layer.bounds.top.saturating_neg(),
            ),
            None => PixelBox {
                left: 0,
                top: 0,
                right: i32::try_from(base.width()).unwrap_or(i32::MAX),
                bottom: i32::try_from(base.height()).unwrap_or(i32::MAX),
            },
        }
    }
}

impl Drop for LayerStack<'_> {
    fn drop(&mut self) {
        self.frames.release(self.budget);
        self.surfaces.release(self.budget);
    }
}

/// The transform from a surface to one of its parts, whose first pixel is at the given place.
pub(crate) fn into_part(x: i32, y: i32) -> Matrix {
    Matrix([1.0, 0.0, 0.0, 1.0, -(x as f32), -(y as f32)])
}

impl<'a> Executor<'a, '_, '_> {
    /// Opens a layer.
    pub(crate) fn push_layer(&mut self, layer: &Layer) -> Result<(), ExecuteError> {
        let (list, budget) = (self.execution.list, self.execution.budget);
        let clip_depth = self.clip.depth();
        let transform = *self.state.transform();
        if let Some(path) = layer.clip_path {
            let path = entry(&list.paths, path);
            let path = path.map_or(Segments::new(&[], &[]), |path| list.segments(path));
            let rule = FillRule::NonZero;
            self.clip
                .push_path(ClipPath::List(path), &transform, rule, true)?;
        }
        let surface = self.layers.pixels(self.target);
        let clip = self.clip.bounds();
        let bounds = device_bounds(&clip, layer.bounds, &transform, &surface);
        let mut frame = Frame {
            layer: *layer,
            clip: None,
            clip_depth,
            has_surface: false,
        };
        if bounds.is_empty() {
            // Nothing of the content shows.
            let outer = core::mem::replace(&mut self.clip, ClipStack::new(budget, 0, 0));
            frame.clip = Some(outer);
        } else if is_pass_through(layer) {
            self.clip.narrow(bounds)?;
        } else {
            let (width, height) = (bounds.width(), bounds.height());
            let side = |length: usize| i32::try_from(length).unwrap_or(i32::MAX);
            let pixels = PixelBox {
                left: 0,
                top: 0,
                right: side(width),
                bottom: side(height),
            };
            let mut surface = LayerSurface {
                content: Plane::new(budget, pixels, [0; 4])?,
                bounds,
                is_group: !layer.isolated,
            };
            if surface.is_group {
                let (crew, cancel) = (self.execution.crew, self.execution.cancel);
                let parent = self.layers.target(self.target);
                initialize(&mut surface, &parent.as_image(), crew, cancel)?;
            }
            self.layers.surfaces.push(budget, surface)?;
            let side = |length: usize| u32::try_from(length).unwrap_or(0);
            let (x, y) = (bounds.left, bounds.top);
            let inner = self.clip.inner(x, y, side(width), side(height));
            frame.clip = Some(core::mem::replace(&mut self.clip, inner));
            frame.has_surface = true;
            self.state.append(&into_part(x, y))?;
        }
        Ok(self.layers.frames.push(budget, frame)?)
    }

    /// Ends the innermost layer.
    pub(crate) fn pop_layer(&mut self) -> Result<(), ExecuteError> {
        let Some(frame) = self.layers.frames.pop() else {
            return Ok(());
        };
        if let Some(clip) = frame.clip {
            self.clip = clip;
        }
        if frame.has_surface {
            if let Some(surface) = self.layers.surfaces.pop() {
                self.composite(&frame.layer, surface)?;
            }
            self.state.pop_transform();
        }
        while self.clip.depth() > frame.clip_depth {
            self.clip.pop();
        }
        Ok(())
    }

    /// Draws a finished layer. The transform is still that of its content.
    fn composite(&mut self, layer: &Layer, surface: LayerSurface<'a>) -> Result<(), ExecuteError> {
        let execution = self.execution;
        let coverage = &mut self.scratch.clip;
        let is_open = self.clip.resolve(
            coverage,
            execution.antialias,
            execution.crew,
            execution.cancel,
        )?;
        let opacity = opacity_factor(layer.opacity);
        let is_plain = layer.composite == CompositeOperator::SourceOver;
        let draws = layer.composite != CompositeOperator::Destination && (opacity > 0 || !is_plain);
        if !is_open || !draws {
            return Ok(());
        }
        let bounds = surface.bounds;
        let mut content = surface.content.moved(bounds.left, bounds.top);
        if surface.is_group {
            let parent = self.layers.target(self.target);
            finish(
                &mut content,
                &parent.as_image(),
                execution.crew,
                execution.cancel,
            )?;
        }
        let visible = self.clip.pixels();
        let effects = EffectLayer {
            effects: layer.effects.of(&execution.list.effects),
            hint: layer.bounds,
            bounds,
            visible,
        };
        content = self.apply_effects(&effects, content)?;
        if let Some(mask) = layer.mask
            && let Some(mask) = entry(&execution.list.masks, mask)
        {
            self.apply_mask(mask, &mut content, &bounds)?;
        }
        let (target, under) = self.layers.split(self.target);
        let compositor = Compositor {
            content: &content,
            opacity,
            blend: layer.blend,
            operator: layer.composite,
            region: visible,
            clip: self.clip.mask(),
            under,
        };
        Ok(compositor.draw_bands(target, execution.crew, execution.cancel)?)
    }
}
