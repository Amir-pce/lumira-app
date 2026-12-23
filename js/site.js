// Every public page: parts of the page come into focus the first time they are scrolled to.
// Only what is still below the window waits, so nothing on screen blinks and nothing stays
// hidden when this file does not load.
if (matchMedia('(prefers-reduced-motion: no-preference)').matches) {
  const seen = new IntersectionObserver(entries => entries.forEach(({ target, isIntersecting }) => {
    if (!isIntersecting) return;
    seen.unobserve(target);
    target.classList.remove('wait');
    target.classList.add('arrive');
    target.addEventListener('animationend', () => target.classList.remove('arrive'), { once: true });
  }), { rootMargin: '0px 0px -8%' });

  const parts = '.welcome > *, .bride > *, .promise > :not(ul), .promise li, .section-head, .popular article > *, .finder-box > :not(ul), .finder li, .strip li, .team-card, .team li, .ask > :first-child, .faq details, .doors a, .reach-card, .price-block, .wall li, .crew article, .foot-top > *, .foot-cards > *';
  for (const part of document.querySelectorAll(parts)) {
    if (part.getBoundingClientRect().top < innerHeight) continue;
    part.style.setProperty('--i', Math.min([...part.parentElement.children].indexOf(part), 5));
    part.classList.add('wait');
    seen.observe(part);
  }
}

// The menu of a phone closes when it has been used on the page already open.
document.querySelector('#menu')?.addEventListener('click', event => event.target.closest('a') && event.currentTarget.hidePopover());
