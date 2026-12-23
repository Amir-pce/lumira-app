import { $ } from './lib.js';

// Without this file a photo simply opens on its own.
const viewer = $('#viewer'), photos = [...document.querySelectorAll('.view')];
let at = 0;

function show(index) {
  at = (index + photos.length) % photos.length;
  const { href, dataset } = photos[at], book = $('a.button', viewer);
  const image = $('img', viewer);
  image.src = href;
  image.alt = $('h2', viewer).textContent = dataset.title;
  $('p', viewer).textContent = dataset.service ?? '';
  book.hidden = !dataset.book;
  if (dataset.book) book.href = dataset.book;
}

photos.forEach((photo, i) => photo.addEventListener('click', event => {
  if (event.ctrlKey || event.metaKey || event.shiftKey) return;
  event.preventDefault();
  show(i);
  viewer.showModal();
}));
viewer.addEventListener('click', event => {
  if (event.target === viewer || event.target.closest('[data-close]')) viewer.close();
  const step = event.target.closest('[data-step]');
  if (step) show(at + Number(step.dataset.step));
});
viewer.addEventListener('keydown', event => {
  if (event.key === 'ArrowLeft') show(at + 1); // right to left: onward is to the left
  if (event.key === 'ArrowRight') show(at - 1);
});
