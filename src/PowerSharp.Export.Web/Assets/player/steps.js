// Where the show is and what moves it on (FR-WEB-169, FR-WEB-175).
// A group is a transition, a step or a click on a trigger: animations that end together, and what to do then.
const groups = new Set();
const loops = new Map();
let place = { slide: -1, step: 0 };
let isPlaying = options.autoPlay;
let isPaused = false;
let wasHidden = false;
let timeUp = null;
let clicks = {};
const listeners = [];
const changed = isNewSlide => listeners.forEach(listener => listener(isNewSlide));
const current = () => slides[place.slide];

// A clock that stands still with the animations.
const startClock = (ms, action) => {
  const clock = new Animation(new KeyframeEffect(null, null, ms), document.timeline);
  clock.onfinish = action;
  clock.play();
  if (isPaused) {
    clock.pause();
  }
  return clock;
};

const startGroup = (animations, ms, done, extra) => {
  const group = {
    all: animations,
    end: () => {
      if (groups.delete(group)) {
        done();
        [...group.all, ...(extra || [])].forEach(animation => animation.cancel());
        group.clock.cancel();
        changed(false);
      }
    }
  };
  groups.add(group);
  if (isPaused) {
    animations.forEach(animation => animation.pause());
  }
  group.clock = startClock(ms, group.end);
  return group;
};

const stopLoop = key => {
  (loops.get(key) || []).forEach(animation => animation.cancel());
  loops.delete(key);
};

// The effect that ends last is started last, because the animation that started last is the one that shows.
const inOrder = effects => [...effects].sort((a, b) => endOf(a) - endOf(b));

const commit = effects => {
  for (const effect of effects) {
    partsOf(effect).forEach(part => set(part, lastOf(part)));
  }
};

const startEffects = (slide, all, done) => {
  const effects = inOrder(all);
  const finite = effects.filter(effect => effect.repeat !== null);
  const total = Math.max(0, ...finite.map(endOf));
  if (isReduced() || (total === 0 && finite.length === effects.length)) {
    effects.filter(effect => effect.command).forEach(effect => runMedia(slide, effect));
    effects.flatMap(partsOf).forEach(part => stopLoop(keyOf(part)));
    commit(effects);
    done();
    changed(false);
    return;
  }
  const animations = [];
  const extra = [];
  for (const effect of effects) {
    for (const part of partsOf(effect)) {
      stopLoop(keyOf(part));
      const own = animate(part, effect);
      if (effect.repeat === null) {
        loops.set(keyOf(part), own);
      } else {
        animations.push(...own);
      }
    }
    if (effect.command) {
      const command = startClock(effect.delayMs, () => { command.isDone = true; runMedia(slide, effect); });
      command.media = [slide, effect];
      extra.push(command);
    }
  }
  startGroup(animations, total, () => {
    // A click that ends a step early does not lose a command.
    extra.filter(command => !command.isDone).forEach(command => runMedia(...command.media));
    commit(finite);
    done();
  }, extra);
};

const settle = () => [...groups].forEach(group => group.end());

const clearSlide = slide => {
  [...loops.keys()].forEach(stopLoop);
  changesOf(slide).forEach(part => set(part, ""));
};

// Puts a slide in the state after a step; before the first step for -1.
const seek = (slide, step) => {
  clearSlide(slide);
  slide.initial.forEach(part => set(part, part.v));
  const endless = new Map();
  for (let i = 0; i <= step; i++) {
    for (const effect of inOrder(slide.steps[i].effects)) {
      for (const part of partsOf(effect)) {
        endless.delete(keyOf(part));
        if (effect.repeat === null && !isReduced()) {
          endless.set(keyOf(part), [part, effect]);
        } else {
          set(part, lastOf(part));
        }
      }
    }
  }
  endless.forEach((item, key) => loops.set(key, animate(...item)));
};

// FR-WEB-169: a show that plays by itself goes on where the slide has a time for that, after its steps.
const goOn = () => {
  const slide = current();
  if (!isPlaying || isPaused || groups.size > 0 || slide.advance.afterMs === null) {
    return;
  }
  if (place.step < slide.steps.length - 1) {
    runStep(place.step + 1);
  } else if (timeUp && timeUp.isOver) {
    if (place.slide < slides.length - 1 || options.loop) {
      goTo((place.slide + 1) % slides.length, -1, true);
    } else {
      isPlaying = false;
      changed(false);
    }
  }
};
const startTime = () => {
  if (timeUp) {
    timeUp.cancel();
  }
  const slide = current();
  timeUp = slide.advance.afterMs === null ? null : startClock(slide.advance.afterMs, () => {
    timeUp.isOver = true;
    goOn();
  });
};

const runStep = step => {
  place = { slide: place.slide, step };
  startEffects(current(), current().steps[step].effects, () => queueMicrotask(goOn));
  changed(false);
};

const goTo = (index, step, isAnimated) => {
  settle();
  const from = current();
  const to = slides[index];
  if (from) {
    stopMedia(from);
  }
  to.section.classList.add("ps-current");
  if (from && from !== to) {
    from.section.classList.remove("ps-current");
  }
  seek(to, step);
  place = { slide: index, step: Math.max(0, step) };
  clicks = {};
  const arrive = () => {
    if (from && from !== to) {
      from.section.classList.remove("ps-leaving");
      changesOf(from).forEach(part => set(part, ""));
    }
    startTime();
    if (step < 0) {
      runStep(0);
    } else {
      queueMicrotask(goOn);
    }
  };
  if (isAnimated && from && from !== to && to.transition && !isReduced()) {
    from.section.classList.add("ps-leaving");
    const animations = startTransition(from, to);
    startGroup(animations, to.transition.durationMs, () => {
      endTransition(from, to);
      arrive();
    }).isTransition = true;
  } else {
    arrive();
  }
  changed(true);
};

const resume = () => {
  isPaused = false;
  for (const animation of allAnimations()) {
    if (animation.playState === "paused") {
      animation.play();
    }
  }
  goOn();
};
const allAnimations = () => [...[...groups].flatMap(group => [...group.all, group.clock]), ...[...loops.values()].flat(), ...(timeUp ? [timeUp] : [])];
const pause = () => {
  isPaused = true;
  allAnimations().filter(animation => animation.playState === "running").forEach(animation => animation.pause());
};

// A click first ends what is still running, as it does in PowerPoint, and then goes on.
const next = isClick => {
  if (isPaused) {
    resume();
  }
  const isTransition = [...groups].some(group => group.isTransition);
  settle();
  const slide = current();
  if (isTransition) {
    return;
  }
  if (place.step < slide.steps.length - 1) {
    runStep(place.step + 1);
  } else if (!isClick || slide.advance.onClick) {
    if (place.slide < slides.length - 1) {
      goTo(place.slide + 1, -1, true);
    } else if (options.loop) {
      goTo(0, -1, true);
    }
  }
};
const previous = () => {
  settle();
  if (place.step > 0) {
    seek(current(), place.step - 1);
    place = { slide: place.slide, step: place.step - 1 };
    changed(false);
  } else if (place.slide > 0) {
    goTo(place.slide - 1, slides[place.slide - 1].steps.length - 1, false);
  }
};
const goToEnd = () => goTo(slides.length - 1, slides[slides.length - 1].steps.length - 1, false);

const pull = target => {
  const list = current().triggers.filter(trigger => trigger.target === target);
  const count = clicks[target] || 0;
  if (count < list.length || (list.length > 0 && list[0].repeats)) {
    clicks[target] = count + 1;
    startEffects(current(), list[count % list.length].effects, () => {});
  }
};

const isActive = () => !isPaused && (isPlaying || groups.size > 0 || loops.size > 0);
const togglePlay = () => {
  if (isActive()) {
    pause();
    isPlaying = false;
  } else {
    isPlaying = true;
    if (isPaused) {
      resume();
    } else if (current().advance.afterMs === null) {
      next(false);
    } else {
      goOn();
    }
  }
  changed(false);
};

// A page that no one sees stands still.
document.addEventListener("visibilitychange", () => {
  if (document.hidden) {
    wasHidden = !isPaused;
    pause();
  } else if (wasHidden) {
    wasHidden = false;
    resume();
  }
});
