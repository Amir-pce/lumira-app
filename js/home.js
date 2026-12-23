import { $, h, fill, api, fa, addDays, longDate } from './lib.js';

// The first screen shows real free hours. The server draws them for the first service; choosing
// another asks for that one's.
const days = $('#now-days'), services = $('#now-services');
let loading, shown = $('option[selected]', services ?? document)?.value;

const select = $('select', services ?? document);
services?.addEventListener('change', draw);
// Coming back to this page, the browser puts the earlier choice back in the list without telling anyone.
addEventListener('pageshow', () => { if (services && select.value !== shown) draw(); });

async function draw() {
  const id = shown = select.value;
  loading?.abort();
  loading = new AbortController();
  days.setAttribute('aria-busy', 'true');
  try {
    const all = await api(`/availability?serviceId=${id}`, { signal: loading.signal });
    const today = all[0].date, name = day => day === today ? 'امروز' : day === addDays(today, 1) ? 'فردا' : longDate(day);
    const open = all.filter(d => d.slots.length).slice(0, 3);
    fill(days, open.length ? open.map(d => h('div', {},
      h('h3', {}, name(d.date)),
      h('p', { class: 'times-row' }, spread(d.slots, 4).map(s =>
        h('a', { class: 'slot', href: `booking.html?service=${id}&at=${d.date}T${s.time}`, 'aria-label': `${name(d.date)} ساعت ${fa(s.time)}` }, fa(s.time))))))
      : h('p', { class: 'now-none' }, 'این روزها وقت خالی ندارد. خدمت دیگری را ببینید یا با سالن تماس بگیرید.'));
  } catch (error) {
    if (error.name === 'AbortError') return;
    fill(days, h('p', { class: 'now-none' }, error.message));
  }
  days.removeAttribute('aria-busy');
}
if (services) services.hidden = false;

// Every service, or one kind of it.
const tabs = $('#finder-tabs');
tabs.hidden = false;
tabs.addEventListener('click', event => {
  const tab = event.target.closest('button');
  if (!tab) return;
  for (const other of tabs.children) other.setAttribute('aria-pressed', String(other === tab));
  for (const item of tabs.parentElement.querySelectorAll('li')) item.hidden = Boolean(tab.dataset.category) && item.dataset.category !== tab.dataset.category;
});

// A few times across the whole day say more than the first four of the morning.
const spread = (list, n) => list.length <= n ? list : Array.from({ length: n }, (_, i) => list[Math.floor(i * (list.length - 1) / (n - 1))]);

// Online demo: the page is a saved copy, so its free hours are asked for again.
if (services) draw();
