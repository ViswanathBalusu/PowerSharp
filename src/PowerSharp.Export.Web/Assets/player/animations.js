// The layers of the slides and their values (FR-WEB-163, SR-WEB-042, SR-WEB-043).
const drawn = "path,rect,text,tspan,use,circle,ellipse,polygon,line";
const found = new Map();
const keyOf = part => part.target + " " + part.property + " " + (part.on || "");

// The elements that a value is set on. A color goes to what is drawn, because each path has a color of its own.
const find = part => {
  const key = keyOf(part);
  let elements = found.get(key);
  if (!elements) {
    elements = [...stage.querySelectorAll("[data-layer=\"" + part.target + "\"]")];
    if (part.on) {
      elements = elements.flatMap(layer => [...layer.querySelectorAll(drawn)])
        .filter(element => !!element.closest("[data-text]") === (part.on === "text") && getComputedStyle(element)[part.property] !== "none");
    }
    found.set(key, elements);
  }
  return elements;
};

// A layer that shows is hidden with the layer around it.
const css = (property, value) => property === "visibility" && value === "visible" ? "inherit" : value;

// Sets a value; the empty one is that of the drawing.
const set = (part, value) => {
  for (const element of find(part)) {
    element.style[part.property] = css(part.property, value);
  }
};

const partsOf = effect => effect.tracks.map(track => ({ target: effect.target, property: track.property, on: track.on, frames: track.keyframes }));
const lastOf = part => part.frames[part.frames.length - 1].v;
const endOf = effect => effect.delayMs + effect.durationMs;

// Everything that a slide changes, so that it can be taken back.
const changesOf = slide => {
  if (!slide.changes) {
    const parts = [...slide.initial, ...[...slide.steps, ...slide.triggers].flatMap(step => step.effects).flatMap(partsOf)];
    slide.changes = [...new Map(parts.map(part => [keyOf(part), part])).values()];
  }
  return slide.changes;
};

const animate = (part, effect) => {
  const frames = part.frames.map(frame => frame.v === "" ? { offset: frame.t, easing: frame.easing } : { offset: frame.t, easing: frame.easing, [part.property]: css(part.property, frame.v) });
  const last = frames[frames.length - 1];
  if (last.offset < 1) {
    frames.push({ ...last, offset: 1 });
  }
  const timing = { delay: effect.delayMs, duration: effect.durationMs, iterations: effect.repeat === null ? Infinity : 1, fill: "forwards" };
  return find(part).map(element => element.animate(frames, timing));
};
