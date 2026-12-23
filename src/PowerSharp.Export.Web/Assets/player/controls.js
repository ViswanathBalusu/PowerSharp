// Buttons, keys, clicks, links and the address (FR-WEB-170, FR-WEB-171, FR-WEB-176, FR-WEB-180).
const button = name => bar && bar.querySelector("[data-do=" + name + "]");
const toggleFull = () => {
  const change = document.fullscreenElement ? document.exitFullscreen() : show.requestFullscreen && show.requestFullscreen();
  if (change) {
    change.catch(() => {});
  }
};
const actions = {
  previous,
  next: () => next(false),
  play: togglePlay,
  restart: () => goTo(0, -1, false),
  notes: toggleNotes,
  full: toggleFull,
  first: () => goTo(0, -1, true),
  last: () => goTo(slides.length - 1, -1, true),
  end: goToEnd
};

const icons = { play: "M8 5v14l11-7z", pause: "M8 5v14M16 5v14" };
const setButtons = () => {
  if (!bar) {
    return;
  }
  const isFirst = place.slide === 0 && place.step === 0;
  const isLast = place.slide === slides.length - 1 && place.step === current().steps.length - 1 && !options.loop;
  button("previous").setAttribute("aria-disabled", isFirst);
  button("next").setAttribute("aria-disabled", isLast);
  const play = button("play");
  play.setAttribute("aria-label", isActive() ? "Pause" : "Play");
  play.querySelector("path").setAttribute("d", isActive() ? icons.pause : icons.play);
  if (button("notes")) {
    button("notes").setAttribute("aria-pressed", !panel.hidden);
  }
  bar.querySelector(".ps-counter").textContent = place.slide + 1 + " / " + slides.length;
};

let written = "";
const writeAddress = () => {
  const address = "#slide=" + current().number + "&step=" + place.step;
  if (options.hash && address !== written) {
    written = address;
    try {
      history.replaceState(null, "", address);
    } catch {
      // A page inside another one can have an address that cannot change.
    }
  }
};
const readAddress = () => {
  const match = /^#slide[=-](\d{1,9})(?:&step=(\d{1,9}))?$/.exec(location.hash);
  const index = match ? slides.findIndex(slide => slide.number === Number(match[1])) : -1;
  return index < 0 ? null : [index, match[2] === undefined ? -1 : Math.min(Number(match[2]), slides[index].steps.length - 1)];
};
listeners.push(setButtons, writeAddress);

if (bar) {
  bar.addEventListener("click", event => {
    const pressed = event.target.closest("button");
    if (pressed && pressed.getAttribute("aria-disabled") !== "true") {
      actions[pressed.dataset.do]();
    }
  });
}

show.addEventListener("click", event => {
  const link = event.target.closest("a");
  if (link) {
    const action = link.dataset.action;
    const match = /^#slide-(\d{1,9})$/.exec(link.getAttribute("href") || "");
    const index = match ? slides.findIndex(slide => slide.number === Number(match[1])) : -1;
    if (action || index >= 0) {
      event.preventDefault();
      if (action) {
        actions[action]();
      } else {
        goTo(index, -1, true);
      }
    }
    return;
  }
  const trigger = event.target.closest(".ps-trigger");
  if (trigger) {
    pull(trigger.id);
  } else if (stage.contains(event.target) && !event.target.closest("button,video,audio,summary")) {
    show.focus({ preventScroll: true });
    next(true);
  }
});

// FR-WEB-171: the keys of a slide show, only while the focus is in it. Space and Enter stay with the button or link that has the focus, and sounds and videos keep theirs.
let digits = "";
const last = slides.length - 1;
const keys = {
  ArrowRight: actions.next,
  " ": actions.next,
  PageDown: actions.next,
  n: actions.next,
  ArrowLeft: previous,
  Backspace: previous,
  PageUp: previous,
  p: previous,
  Home: () => goTo(0, -1, false),
  End: () => goTo(last, -1, false),
  f: toggleFull,
  s: toggleNotes,
  Enter: () => {
    const number = Number(digits);
    if (digits === "") {
      next(false);
    } else if (number >= 1 && number <= slides.length) {
      goTo(number - 1, -1, false);
    }
  }
};
show.addEventListener("keydown", event => {
  const key = event.key.length === 1 ? event.key.toLowerCase() : event.key;
  if (!options.keyboard || event.ctrlKey || event.altKey || event.metaKey || event.target.closest("video,audio,input,textarea,select")) {
    return;
  }
  if (/^\d$/.test(key)) {
    digits = (digits + key).slice(-4);
    return;
  }
  const isOwn = (key === " " || (key === "Enter" && digits === "")) && event.target.closest("a,button");
  const isScroll = panel && panel.contains(event.target) && key !== "s";
  if (Object.keys(keys).includes(key) && !isOwn && !isScroll) {
    event.preventDefault();
    keys[key]();
  }
  digits = "";
});
addEventListener("hashchange", () => {
  const target = readAddress();
  if (target && (target[0] !== place.slide || target[1] !== place.step)) {
    goTo(target[0], target[1], false);
  }
});
