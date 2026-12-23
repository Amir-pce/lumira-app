// Online demo: refreshes what the server normally writes into a page for the current day.
import { $, fa, addDays, longDate, WEEK } from './lib.js';
import { today } from './demo-api.js';

const t = today();
const near = day => day === t.date ? 'امروز' : day === addDays(t.date, 1) ? 'فردا' : longDate(day);
const hour = time => fa(time.endsWith(':00') ? Number(time.slice(0, 2)) : time.replace(/^0/, ''));
const span = t.open && `${hour(t.open[0])} تا ${hour(t.open[1])}`;
const set = (name, text) => document.querySelectorAll(`[data-live=${name}]`).forEach(el => { el.textContent = text; });

set('today', span ? `امروز ${span}` : 'امروز تعطیل');
set('open', span ?? 'تعطیل');
if (t.bridal) set('bridal', near(t.bridal));
if ($('#room-title')) $('#room-title').textContent = !t.open ? 'امروز تعطیلیم. روز دیگری می‌بینیمتان'
  : t.time >= t.open[1] ? `امروز تا ساعت ${hour(t.open[1])} باز بودیم. ساعت بعدی را آنلاین بگیرید` : `امروز از ${hour(t.open[0])} تا ${hour(t.open[1])} منتظر شما هستیم`;
document.querySelectorAll('.week-hours dl > div').forEach((row, i) => row.classList.toggle('today', WEEK[i] === t.day));
document.querySelectorAll('a.next').forEach((link, i) => {
  const n = t.next[i];
  if (!n) return link.remove();
  link.href = `booking.html?service=${n.service}&person=${n.person}&at=${n.date}T${n.time}`;
  link.querySelector('[data-live=next]').textContent = `${near(n.date)}، ${fa(n.time)}`;
});

// The gallery's categories: the server filters these by address.
const wall = $('.wall');
if (wall) {
  const chosen = new URLSearchParams(location.search).get('category');
  const chips = [...document.querySelectorAll('nav.chips .chip')];
  if (chosen && chips.some(c => c.textContent.trim() === chosen)) {
    chips.forEach(c => c.textContent.trim() === chosen ? c.setAttribute('aria-current', 'true') : c.removeAttribute('aria-current'));
    wall.querySelectorAll('li').forEach(li => { if (li.dataset.category !== chosen) li.remove(); });
  }
}
