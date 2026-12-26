//! The effects of a layer in their order (spec 03 section 4.5, FR-NAT-070, T26.09.05), as the managed `EffectPipeline`: the soft
//! edge and the blur change the content; the inner shadow and the fill overlay change it at 16 bits; the reflection, the outer
//! shadow, the glow and the content are drawn over each other in this order.

use ps_dl::{Effect, EffectKind, Rect};
use ps_raster::bands::HEAVY;
use ps_raster::{Cancelled, PixelBox, Plane};

use super::frame::{Frame, Placement, effect_bounds};
use super::inner_shadow::InnerShadow;
use super::reflection::Reflection;
use super::shadow::Shadow;
use super::{Content, Content16, Framed, Steps, blur, device_scale, draw_over, fill_overlay};
use super::{glow, soft_edge};
use crate::executor::{ExecuteError, Executor};
use crate::layer_stack::into_part;
use crate::paint::Place;
use crate::sizes;

/// The effects of a layer and where it is.
#[derive(Debug, Clone, Copy)]
pub(crate) struct EffectLayer<'s> {
    pub(crate) effects: &'s [Effect],
    /// The bounds of the content in the space of the layer.
    pub(crate) hint: Option<Rect>,
    /// The pixels of the layer.
    pub(crate) bounds: PixelBox,
    /// The pixels that the result is used for.
    pub(crate) visible: PixelBox,
}

/// An effect that is drawn under the content.
#[derive(Debug, Clone, Copy)]
enum Output {
    Reflection(Reflection),
    Shadow(Shadow),
    Glow { radius: f32, color: [f32; 4] },
}

fn output(effect: &Effect) -> Option<Output> {
    match *effect {
        Effect::Reflection {
            blur_radius,
            opacity,
            position,
            distance,
            direction,
            fade_direction,
            scale,
            skew,
            alignment,
            ..
        } => Some(Output::Reflection(Reflection {
            blur_radius,
            opacity,
            position,
            fade_direction,
            placement: Placement {
                scale,
                skew,
                alignment,
                distance,
                direction,
            },
        })),
        Effect::OuterShadow {
            color,
            blur_radius,
            distance,
            direction,
            scale,
            skew,
            alignment,
            ..
        } => Some(Output::Shadow(Shadow {
            color,
            blur_radius,
            placement: Placement {
                scale,
                skew,
                alignment,
                distance,
                direction,
            },
        })),
        Effect::Glow { color, radius } => Some(Output::Glow { radius, color }),
        Effect::InnerShadow { .. }
        | Effect::SoftEdge { .. }
        | Effect::Blur { .. }
        | Effect::FillOverlay { .. } => None,
    }
}

/// The effects of a kind.
fn of_kind(effects: &[Effect], kind: EffectKind) -> impl Iterator<Item = &Effect> {
    effects.iter().filter(move |effect| effect.kind() == kind)
}

/// The effects that are drawn under the content, the lowest first.
fn outputs(effects: &[Effect]) -> impl Iterator<Item = Output> {
    let kinds = [
        EffectKind::Reflection,
        EffectKind::OuterShadow,
        EffectKind::Glow,
    ];
    kinds
        .into_iter()
        .flat_map(move |kind| of_kind(effects, kind))
        .filter_map(output)
}

/// The pixels of the result: the content and what the effects add to it, cut to the visible ones.
fn result_pixels(layer: &EffectLayer<'_>, source: &Framed<'_, '_>, steps: &Steps<'_>) -> PixelBox {
    let content = *source.content.pixels();
    let visible = &layer.visible;
    let mut result = content;
    if let Some(hint) = layer.hint {
        let bounds = effect_bounds(&sizes::area(hint), layer.effects);
        result = result.union(&source.frame.pixels(&bounds, visible));
    }
    for output in outputs(layer.effects) {
        result = result.union(&match output {
            Output::Reflection(reflection) => reflection.reach(source, visible, steps),
            Output::Shadow(shadow) => shadow.reach(source, visible, steps),
            Output::Glow { radius, .. } => glow::reach(&content, visible, radius, steps),
        });
    }
    let cut = result.intersect(visible);
    if cut.is_empty() { content } else { cut }
}

impl<'a> Executor<'a, '_, '_> {
    /// The content of a layer, in the space of the surface around it, with its effects. The transform is that of the layer.
    pub(crate) fn apply_effects(
        &mut self,
        layer: &EffectLayer<'_>,
        mut content: Content<'a>,
    ) -> Result<Content<'a>, ExecuteError> {
        let effects = layer.effects;
        if effects.is_empty() {
            return Ok(content);
        }
        let transform = *self.state.transform();
        let origin = [layer.bounds.left, layer.bounds.top];
        let hint = layer.hint.map(sizes::area);
        let Some(frame) = Frame::new(hint, &content, &transform, origin) else {
            return Ok(content);
        };
        let steps = Steps {
            budget: self.execution.budget,
            crew: self.execution.crew,
            cancel: self.execution.cancel,
            scale: device_scale(&transform),
            most: self.execution.max_effect_radius,
            grid: self.execution.grid,
        };
        for effect in of_kind(effects, EffectKind::SoftEdge) {
            if let Effect::SoftEdge { radius } = *effect {
                soft_edge::apply(&mut content, radius, &steps)?;
            }
        }
        for effect in of_kind(effects, EffectKind::Blur) {
            if let Effect::Blur { radius, grow } = *effect
                && let Some(blurred) =
                    blur::apply(&content, (radius, grow), &layer.visible, &steps)?
            {
                content = blurred;
            }
        }
        let is_wide =
            |effect: &Effect| !matches!(effect.kind(), EffectKind::SoftEdge | EffectKind::Blur);
        if !effects.iter().any(is_wide) {
            return Ok(content);
        }
        let mut wide = blur::wide(&content, &steps)?;
        let mut is_changed = false;
        for effect in of_kind(effects, EffectKind::InnerShadow) {
            if let Effect::InnerShadow {
                color,
                blur_radius,
                distance,
                direction,
            } = *effect
            {
                let shadow = InnerShadow {
                    color,
                    blur_radius,
                    distance,
                    direction,
                };
                is_changed |= shadow.apply(&mut wide, &frame, &steps)?;
            }
        }
        for effect in of_kind(effects, EffectKind::FillOverlay) {
            if let Effect::FillOverlay { paint, blend } = *effect {
                is_changed |= self.overlay(&mut wide, paint, blend, origin)?;
            }
        }
        if outputs(effects).next().is_none() {
            return if is_changed {
                drop(content);
                Ok(blur::narrowed(&wide, &steps)?)
            } else {
                Ok(content)
            };
        }
        let source = Framed {
            content: &wide,
            frame: &frame,
        };
        let pixels = result_pixels(layer, &source, &steps);
        let mut result = Plane::new(steps.budget, pixels, [0; 4])?;
        for output in outputs(effects) {
            match output {
                Output::Reflection(reflection) => reflection.draw(&mut result, &source, &steps)?,
                Output::Shadow(shadow) => shadow.draw(&mut result, &source, &steps)?,
                // The filters at 16 bits keep the alpha, which is all that the glow reads.
                Output::Glow { radius, color } => {
                    glow::draw(&mut result, &content, (radius, color), &steps)?;
                }
            }
        }
        drop(content);
        draw_content(&mut result, &wide, &steps)?;
        drop(wide);
        Ok(blur::narrowed(&result, &steps)?)
    }

    /// Blends a paint of the list with the content; whether it may have changed.
    fn overlay(
        &mut self,
        content: &mut Content16<'_>,
        paint: u32,
        blend: ps_dl::BlendMode,
        [x, y]: [i32; 2],
    ) -> Result<bool, ExecuteError> {
        let transform = self
            .state
            .transform()
            .compose(&into_part(x.saturating_neg(), y.saturating_neg()));
        let place = Place::Pixels(*content.pixels());
        let Some(paint) = self.prepare_under(paint, place, &transform)? else {
            return Ok(false);
        };
        let Some(paint) = paint.bind(self.caches) else {
            return Ok(false);
        };
        let (crew, cancel) = (self.execution.crew, self.execution.cancel);
        fill_overlay::apply(content, &paint.source(), blend, crew, cancel)?;
        Ok(true)
    }
}

/// Draws the content over what lies under it.
fn draw_content(
    target: &mut Content16<'_>,
    content: &Content16<'_>,
    steps: &Steps<'_>,
) -> Result<(), Cancelled> {
    let pixels = content.pixels().intersect(target.pixels());
    let threads = (steps.crew, HEAVY);
    target.each_row(&pixels, threads, steps.cancel, |y, row| {
        let content = content.cut(y, pixels.left, pixels.right);
        for (pixel, &color) in row.iter_mut().zip(content) {
            draw_over(pixel, color.map(u32::from));
        }
    })
}
