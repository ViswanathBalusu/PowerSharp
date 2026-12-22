// PowerSharp slide show: shows one slide at a time. Without this script the page shows all slides below each other.
(() => {
    'use strict';
    const show = document.querySelector('.ps-show');
    const slides = show ? [...show.querySelectorAll('.ps-slide')] : [];
    if (slides.length === 0) {
        return;
    }

    const previous = show.querySelector('.ps-previous');
    const next = show.querySelector('.ps-next');
    const position = show.querySelector('.ps-position');
    const status = show.querySelector('.ps-status');
    let current = -1;

    const indexOfAddress = () => {
        const target = location.hash.length > 1 ? document.getElementById(location.hash.slice(1)) : null;
        const slide = target ? target.closest('.ps-slide') : null;
        return slide ? slides.indexOf(slide) : -1;
    };

    const select = (index, announce) => {
        index = Math.max(0, Math.min(slides.length - 1, index));
        if (index === current) {
            return;
        }

        current = index;
        slides.forEach((slide, i) => slide.classList.toggle('ps-current', i === index));
        previous.setAttribute('aria-disabled', String(index === 0));
        next.setAttribute('aria-disabled', String(index === slides.length - 1));
        position.textContent = `${index + 1} / ${slides.length}`;
        if (announce) {
            status.textContent = slides[index].getAttribute('aria-label');
        }
    };

    const go = (index) => {
        select(index, true);
        history.replaceState(null, '', '#' + slides[current].id);
    };

    previous.addEventListener('click', () => go(current - 1));
    next.addEventListener('click', () => go(current + 1));
    addEventListener('hashchange', () => {
        const index = indexOfAddress();
        if (index >= 0) {
            select(index, true);
        }
    });
    addEventListener('keydown', (event) => {
        if (event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) {
            return;
        }

        const targets = { ArrowLeft: current - 1, PageUp: current - 1, ArrowRight: current + 1, PageDown: current + 1, Home: 0, End: slides.length - 1 };
        if (Object.hasOwn(targets, event.key)) {
            event.preventDefault();
            go(targets[event.key]);
        }
    });

    document.documentElement.classList.add('ps-script');
    show.querySelector('.ps-controls').hidden = false;
    select(Math.max(0, indexOfAddress()), false);
})();
