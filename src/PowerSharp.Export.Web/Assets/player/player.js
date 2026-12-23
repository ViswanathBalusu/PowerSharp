// Turns the document into a show and starts it. Until this line the page is a document with every slide.
root.classList.add("ps-on");
if (bar) {
  bar.hidden = false;
}
stage.querySelectorAll(".ps-trigger").forEach(trigger => { trigger.hidden = false; });
new ResizeObserver(fit).observe(show);
fit();
if (document.activeElement === document.body && self === top) {
  show.focus({ preventScroll: true });
}
goTo(...(readAddress() || [0, -1]), false);
