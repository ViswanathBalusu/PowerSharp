// What a screen reader hears (FR-WEB-172, FR-WEB-173). A slide is told once with its title; steps are silent, because the text of the whole slide is there from the start.
const status = show.querySelector(".ps-status");
const announce = () => {
  const title = document.getElementById("slide-" + current().number + "-title").textContent.trim();
  status.textContent = "Slide " + (place.slide + 1) + " of " + slides.length + ": " + title;
};

// The focus does not stay in a slide that is gone.
const keepFocus = () => {
  const element = document.activeElement;
  if (element && stage.contains(element) && !current().section.contains(element)) {
    show.focus({ preventScroll: true });
  }
};
listeners.push(isNewSlide => {
  if (isNewSlide) {
    announce();
    keepFocus();
  }
});
