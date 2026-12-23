import { $, h, fill, api, fa, price, duration, addDays, weekday, dayName, dayLetter, dayNumber, monthName, shortDate, longDate, clock, onSubmit } from './lib.js';

const small = matchMedia('(max-width: 860px)');
const state = { salon: null, service: null, person: null, days: [], page: 0, open: null, slot: null };
let loading;

// ------------------------------------------------------------------ the board

const pageDays = () => state.days.slice(state.page * 7, state.page * 7 + 7);
const able = () => state.salon.team.filter(p => p.serviceIds.includes(state.service.id) && (!state.person || p.id === state.person));

async function loadTimes() {
  loading?.abort();
  loading = new AbortController();
  const { signal } = loading;
  $('#week').setAttribute('aria-busy', 'true');
  try {
    state.days = await api(`/availability?serviceId=${state.service.id}${state.person ? `&specialistId=${state.person}` : ''}`, { signal });
  } catch (error) {
    if (error.name !== 'AbortError') {
      showNotice(error.message);
      $('#week').setAttribute('aria-busy', 'false');
      fill($('#week'), h('button', { class: 'button quiet', onclick: () => { showNotice(''); loadTimes(); } }, 'دوباره امتحان کن'));
    }
    return;
  }
  // Open the diary at the first page that has something to offer.
  const first = state.days.findIndex(d => d.slots.length);
  state.page = first < 0 ? 0 : Math.floor(first / 7);
  drawWeek();
}

function drawWeek() {
  const days = pageDays();
  if (!days.some(d => d.date === state.open)) state.open = (days.find(d => d.slots.length) ?? days[0]).date;
  $('#range').textContent = `${shortDate(days[0].date)} تا ${shortDate(days.at(-1).date)}`;
  $('#earlier').disabled = state.page === 0;
  $('#later').disabled = (state.page + 1) * 7 >= state.days.length;

  // One row per start time offered anywhere this week, so a gap in a column is a booked hour.
  const rows = [...new Set(days.flatMap(d => d.slots.map(s => s.time)))].sort();
  const workdays = new Set(able().flatMap(p => p.hours.map(x => x.day)));

  fill($('#week'), ...days.map((day, index) => {
    const free = new Map(day.slots.map(s => [s.time, s]));
    const inside = [
      h('span', { class: 'letter', 'aria-hidden': 'true' }, dayLetter(day.date)),
      h('span', { class: 'word' }, index === 0 && state.page === 0 ? 'امروز' : dayName(day.date)),
      h('b', {}, dayNumber(day.date)), h('span', { class: 'month' }, ' ' + monthName(day.date))
    ];
    const open = day.date === state.open;
    return h('div', { class: `day${free.size ? '' : ' none'}${open ? ' open' : ''}` },
      small.matches
        ? h('button', { type: 'button', class: 'day-head', 'aria-label': `${longDate(day.date)}${free.size ? '' : '، بدون وقت آزاد'}`, 'aria-pressed': String(open), onclick: () => { state.open = day.date; drawWeek(); $('.day.open .day-head').focus(); } }, inside)
        : h('h3', { class: 'day-head' }, inside),
      h('div', { class: 'times' },
        rows.map((time, i) => free.has(time)
          ? h('button', { type: 'button', class: 'slot', style: `grid-row:${i + 1}`, 'aria-label': `${longDate(day.date)} ساعت ${fa(time)}`, onclick: () => openDetails(day.date, free.get(time)) }, fa(time))
          : null),
        free.size ? null : h('p', { class: 'empty' }, workdays.has(weekday(day.date)) ? 'وقت آزاد ندارد' : 'تعطیل')));
  }));
  $('#week').setAttribute('aria-busy', 'false');
}

function showNotice(text) {
  $('#notice').textContent = text;
  $('#notice').hidden = !text;
}

// ------------------------------------------------------------------ choosing

function drawPeople() {
  const people = state.salon.team.filter(p => p.serviceIds.includes(state.service.id));
  if (!people.some(p => p.id === state.person)) state.person = null;
  const only = people.length === 1;
  const row = (value, title, note, checked) => h('label', { class: 'option' },
    h('input', { type: 'radio', name: 'person', value, checked }), h('span', {}, h('b', {}, title), h('small', {}, note)));
  fill($('#people'),
    ...(only ? [] : [row('', 'فرقی ندارد', 'همه‌ی وقت‌های خالی', !state.person)]),
    ...people.map(p => row(p.id, p.name, p.title, only || p.id === state.person)));
}

function chooseService(id) {
  state.service = state.salon.services.find(s => s.id === id);
  const input = $(`#services input[value="${id}"]`), strip = $('#services');
  input.checked = true;
  // On a phone the services are a sideways strip: bring the chosen one into it.
  strip.scrollBy({ left: input.parentElement.getBoundingClientRect().right - strip.getBoundingClientRect().right + 18 });
  showNotice('');
  drawPeople();
  return loadTimes();
}

// ------------------------------------------------------------------ booking

const dialog = $('#details');

function openDetails(date, slot) {
  state.slot = { date, time: slot.time };
  const person = state.salon.team.find(p => p.id === (state.person ?? (slot.specialistIds.length === 1 ? slot.specialistIds[0] : null)));
  fill($('#details-summary'),
    h('b', {}, `${longDate(date)}، ساعت ${fa(slot.time)}`),
    `${state.service.name}${person ? ` با ${person.name}` : ''}، ${duration(state.service.durationMinutes)}`, h('br'), price(state.service.priceToman));
  $('#details-form').hidden = false;
  $('#receipt').hidden = true;
  $('.form-error', dialog).textContent = '';
  dialog.showModal();
}

onSubmit($('#details-form'), async data => {
  try {
    const booking = await api('/bookings', {
      method: 'POST',
      body: {
        serviceId: state.service.id, specialistId: state.person, startsAt: `${state.slot.date}T${state.slot.time}:00`,
        name: data.get('name'), phone: data.get('phone'), note: data.get('note'), website: data.get('website')
      }
    });
    showReceipt(booking);
    loadTimes();
  } catch (error) {
    // Someone else took it, or it is now too soon: back to a fresh page of the diary.
    if (error.status === 409) loadTimes();
    throw error;
  }
});

function showReceipt(b) {
  const waiting = b.status === 'Pending';
  $('#details-form').hidden = true;
  $('#receipt').hidden = false;
  fill($('#receipt'),
    h('h2', { tabindex: '-1' }, 'نوبت شما ثبت شد'),
    h('p', {}, waiting ? 'این ساعت برای شما نگه داشته شد. سالن آن را بررسی و تأیید می‌کند.' : 'نوبت شما قطعی است. منتظرتان هستیم.'),
    h('p', { style: 'margin-top:1rem' }, 'کد پیگیری را نگه دارید؛ برای دیدن یا لغو نوبت لازم است.'),
    h('strong', { class: 'code' }, b.code),
    h('dl', { class: 'facts' },
      h('dt', {}, 'زمان'), h('dd', {}, `${longDate(b.startsAt)}، ساعت ${clock(b.startsAt)}`),
      h('dt', {}, 'خدمت'), h('dd', {}, b.service),
      h('dt', {}, 'با'), h('dd', {}, b.specialist),
      h('dt', {}, 'قیمت'), h('dd', {}, price(b.priceToman))),
    h('div', { class: 'actions' },
      h('a', { class: 'button', download: `${b.code}.ics`, href: calendarFile(b) }, 'افزودن به تقویم گوشی'),
      h('button', { class: 'button quiet', type: 'button', onclick: () => dialog.close() }, 'بستن')));
  $('#receipt h2').focus();
}

function calendarFile(b) {
  const utc = local => new Date(local + '+03:30').toISOString().replace(/[-:]|\.\d+/g, '');
  const text = value => value.replace(/[\\;,]/g, c => '\\' + c);
  const lines = ['BEGIN:VCALENDAR', 'VERSION:2.0', 'PRODID:-//Lumira//Booking//FA', 'BEGIN:VEVENT', `UID:${b.code}@lumira`,
    `DTSTAMP:${utc(b.startsAt)}`, `DTSTART:${utc(b.startsAt)}`, `DTEND:${utc(b.endsAt)}`,
    `SUMMARY:${text(`${b.service}، ${state.salon.name}`)}`, `LOCATION:${text(state.salon.address)}`,
    `DESCRIPTION:${text(`با ${b.specialist}. کد پیگیری ${b.code}`)}`, 'END:VEVENT', 'END:VCALENDAR'];
  return 'data:text/calendar;charset=utf-8,' + encodeURIComponent(lines.join('\r\n'));
}

// ------------------------------------------------------------------ start

/** A link from another page can name the service, the person and even the hour. */
async function followLink() {
  const link = new URLSearchParams(location.search);
  const service = state.salon.services.find(s => s.id === Number(link.get('service'))) ?? state.salon.services[0];
  state.person = Number(link.get('person')) || null;
  await chooseService(service.id);

  const [date, time] = (link.get('at') ?? '').split('T');
  if (!time || !state.days.length) return;
  const index = state.days.findIndex(d => d.date === date);
  const slot = state.days[index]?.slots.find(s => s.time === time);
  if (!slot) return showNotice('این ساعت همین حالا گرفته شد. یکی از ساعت‌های زیر را انتخاب کنید.');
  state.page = Math.floor(index / 7);
  state.open = date;
  drawWeek();
  openDetails(date, slot);
}

$('#choose').addEventListener('change', event => {
  if (event.target.name === 'service') return chooseService(Number(event.target.value));
  state.person = Number(event.target.value) || null;
  loadTimes();
});
$('#choose').addEventListener('submit', event => event.preventDefault());
$('#earlier').addEventListener('click', () => { state.page--; drawWeek(); });
$('#later').addEventListener('click', () => { state.page++; drawWeek(); });
$('[data-close]').addEventListener('click', () => dialog.close());
small.addEventListener('change', () => state.days.length && drawWeek());

try {
  state.salon = await api('/salon');
  fill($('#services'), ...state.salon.services.map(s => h('label', { class: 'option' },
    h('input', { type: 'radio', name: 'service', value: s.id }),
    h('span', {}, h('b', {}, s.name), h('small', {}, `${price(s.priceToman)}، ${duration(s.durationMinutes)}`)))));
  if (state.salon.services.length) await followLink();
  else {
    $('#choose').hidden = $('.board-head').hidden = $('#week').hidden = true;
    showNotice('هنوز خدمتی برای رزرو آنلاین ثبت نشده است. با سالن تماس بگیرید.');
  }
} catch (error) {
  showNotice(error.message);
}
