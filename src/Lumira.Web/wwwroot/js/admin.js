import { $, h, fill, api, fa, latin, amount, price, duration, addDays, dayName, shortDate, longDate, clock, WEEK, WEEKDAYS, onSubmit } from './lib.js';

const STATUS = { Pending: 'در انتظار تأیید', Confirmed: 'قطعی', Done: 'انجام شد', NoShow: 'نیامد', Cancelled: 'لغو شد' };
const view = $('#view'), dialog = $('#dialog');
let salon, services = [], team = [], today, shownDay;

async function call(path, options) {
  try { return await api('/admin' + path, options); }
  catch (error) {
    // Signed out in the middle of the day, or from another device.
    if (error.status === 401 && path !== '/login' && !$('#panel').hidden) {
      showLogin();
      $('#login .form-error').textContent = 'زمان ورودتان تمام شده است. دوباره وارد شوید.';
    }
    throw error;
  }
}
const post = (path, body, method = 'POST') => call(path, { method, body });
const get = path => call(path);

// Every change of view is a new turn. What a slow line brings for an earlier view is thrown away.
let turn = 0;
class Stale extends Error {}
async function load(path) {
  const mine = turn;
  try { return await get(path); }
  finally { if (mine !== turn) throw new Stale(); }
}
const minutes = time => Number(time.slice(0, 2)) * 60 + Number(time.slice(3, 5));
const timeOf = m => `${String(Math.floor(m / 60)).padStart(2, '0')}:${String(m % 60).padStart(2, '0')}`;

function toast(text) {
  $('#toast').textContent = text;
  clearTimeout(toast.timer);
  toast.timer = setTimeout(() => { $('#toast').textContent = ''; }, 4000);
}

// ------------------------------------------------------------------ small form parts

let ids = 0;
function field(label, input, hint) {
  const id = `f${++ids}`;
  if (input.tagName === 'DATE-FIELD') input.setAttribute('label', label); else input.id = id;
  return h('div', { class: 'field' }, h('label', { for: id }, label), input, hint && h('small', {}, hint));
}
const text = (name, value = '', more = {}) => h('input', { name, value: value ?? '', ...more });
const number = (name, value) => h('input', { name, value: String(value), inputmode: 'numeric', dir: 'ltr' });
const select = (name, options, value) => h('select', { name, value: value ?? undefined }, options.map(([v, label]) => h('option', { value: v }, label)));
const check = (name, label, checked, value = 'on') => h('label', { class: 'check' }, h('input', { type: 'checkbox', name, value, checked }), label);
const date = (name, value) => h('date-field', { name, value });
// Not <input type=time>: that shows AM/PM or not depending on the computer's language.
const QUARTERS = Array.from({ length: 18 * 4 }, (_, i) => timeOf(6 * 60 + i * 15));
function time(name, value = '', more = {}) {
  const times = !value || QUARTERS.includes(value) ? QUARTERS : [...QUARTERS, value].sort();
  return h('select', { name, value, ...more }, h('option', { value: '' }, '--'), times.map(t => h('option', { value: t }, fa(t))));
}
const errorLine = () => h('p', { class: 'form-error', role: 'alert' });
const int = (data, name) => {
  const digits = latin(data.get(name)).replace(/[,٬\s]/g, '');
  if (!/^\d+$/.test(digits)) throw new Error('در خانه‌های عددی فقط عدد بنویسید.');
  return Number(digits);
};

function openForm({ title, body, save, submit, wide }) {
  const form = h('form', { class: 'stack', novalidate: true }, h('h2', {}, title), body, errorLine(),
    h('div', { class: 'actions' }, h('button', { class: 'button', type: 'submit' }, submit),
      h('button', { class: 'button quiet', type: 'button', onclick: () => dialog.close() }, 'بستن')));
  onSubmit(form, async data => { await save(data); dialog.close(); });
  dialog.className = wide ? 'wide' : '';
  fill(dialog, form);
  dialog.showModal();
}

// ------------------------------------------------------------------ the day

async function dayView(day = shownDay ?? today) {
  shownDay = day;
  const [data, summary] = await Promise.all([load(`/day/${day}`), load('/summary')]);
  today = summary.today;
  setPending(summary.pending);

  const active = data.appointments.filter(a => a.status !== 'Cancelled');
  const cancelled = data.appointments.filter(a => a.status === 'Cancelled');
  const starts = [...data.team.flatMap(p => p.hours.map(x => minutes(x.start))), ...active.map(a => minutes(a.startsAt.slice(11)))];
  const ends = [...data.team.flatMap(p => p.hours.map(x => minutes(x.end))), ...active.map(a => endOf(a))];
  const from = Math.floor(Math.min(...starts, 10 * 60) / 60) * 60, to = Math.ceil(Math.max(...ends, 18 * 60) / 60) * 60;
  const place = (start, end) => `top:${(start - from) * 1.25}px;height:${(end - start) * 1.25 - 1}px`;
  const hours = Array.from({ length: (to - from) / 60 }, (_, i) => from + i * 60);

  const column = person => {
    const closed = data.closures.filter(c => c.specialistId === null || c.specialistId === person.id);
    return h('div', { class: 'column', title: 'برای ثبت نوبت تلفنی روی یک ساعت خالی بزنید', onclick: event => {
      if (event.target !== event.currentTarget) return;
      const minute = from + Math.floor(event.offsetY / 1.25 / 15) * 15;
      newBooking({ day, time: timeOf(minute), specialistId: person.id });
    } },
      person.hours.map(x => h('div', { class: 'open', style: place(minutes(x.start), minutes(x.end)) })),
      closed.map(c => {
        const start = Math.max(from, c.startsAt.slice(0, 10) < day ? 0 : minutes(c.startsAt.slice(11)));
        const end = Math.min(to, c.endsAt.slice(0, 10) > day ? 1440 : minutes(c.endsAt.slice(11)));
        return end > start && h('div', { class: 'closed', style: place(start, end) }, c.reason || 'تعطیل');
      }),
      day === today && nowLine(summary.now),
      active.filter(a => a.specialistId === person.id).map(a => h('button', {
        type: 'button', class: `block ${a.status}`, style: place(minutes(a.startsAt.slice(11)), endOf(a)),
        'aria-label': `${clock(a.startsAt)}، ${a.customerName}، ${a.service}، ${STATUS[a.status]}`, onclick: () => openAppointment(a)
      }, h('b', {}, a.customerName), `${clock(a.startsAt)} ${a.service}`)));
  };
  const nowLine = now => minutes(now) > from && minutes(now) < to && h('div', { class: 'now', style: `top:${(minutes(now) - from) * 1.25}px` });

  fill(view,
    h('div', { class: 'head' },
      h('h1', {}, day === today ? `امروز، ${longDate(day)}` : longDate(day)),
      h('button', { class: 'button quiet small', onclick: () => go(dayView, addDays(day, -1)) }, 'روز قبل'),
      day !== today && h('button', { class: 'button quiet small', onclick: () => go(dayView, today) }, 'امروز'),
      h('button', { class: 'button quiet small', onclick: () => go(dayView, addDays(day, 1)) }, 'روز بعد'),
      h('date-field', { value: day, label: 'رفتن به روز', onchange: event => go(dayView, event.target.value) }),
      h('button', { class: 'button small', onclick: () => newBooking({ day }) }, 'ثبت نوبت تلفنی')),
    h('p', { class: 'figures' },
      h('span', {}, 'نوبت‌های امروز: ', h('b', {}, amount(summary.todayCount))),
      h('span', {}, 'انجام‌شده در این ماه: ', h('b', {}, amount(summary.monthDone))),
      h('span', {}, 'درآمد این ماه: ', h('b', {}, price(summary.monthIncome))),
      h('span', {}, 'نیامده در این ماه: ', h('b', {}, amount(summary.monthNoShow)))),
    data.team.length ? h('div', { class: 'sheet', tabindex: '0', role: 'region', 'aria-label': 'برنامه‌ی روز' },
      h('div', { class: 'sheet-grid', style: `--team:${data.team.length};--minutes:${to - from}` },
        h('div', { class: 'sheet-corner' }), data.team.map(p => h('div', { class: 'sheet-name' }, p.name)),
        h('div', { class: 'ruler' }, hours.map(m => h('span', { style: `top:${(m - from) * 1.25}px` }, fa(timeOf(m))))),
        data.team.map(column)))
      : h('p', { class: 'empty' }, 'اول از بخش «تیم» یک متخصص اضافه کنید.'),
    cancelled.length > 0 && h('div', { class: 'under' }, h('h2', {}, 'لغوشده‌های این روز'), h('ul', { class: 'list' }, cancelled.map(row))));
}
const endOf = a => a.endsAt.slice(0, 10) > a.startsAt.slice(0, 10) ? 1440 : minutes(a.endsAt.slice(11));

function row(a) {
  return h('li', {},
    h('div', { class: 'main' }, h('b', {}, a.customerName), h('span', {}, `${longDate(a.startsAt)}، ساعت ${clock(a.startsAt)}، ${a.service} با ${a.specialist}`)),
    h('span', { class: `tag ${a.status}` }, STATUS[a.status]),
    a.status === 'Pending' && h('button', { class: 'button small', onclick: event => setStatus(a, 'Confirmed', event.target) }, 'تأیید نوبت'),
    h('button', { class: 'button quiet small', onclick: () => openAppointment(a) }, 'جزئیات'));
}

async function setStatus(a, status, button) {
  if (button) button.disabled = true;
  try {
    await post(`/appointments/${a.id}`, { status, seen: a.status }, 'PATCH');
    toast(`${a.customerName}: ${STATUS[status]}`);
    await refresh();
    // After confirming or cancelling, the customer has to be told: offer the message straight away.
    if (status === 'Confirmed' || status === 'Cancelled') openAppointment({ ...a, status });
    else dialog.close();
  } catch (error) {
    if (error.status === 409) await refresh(); // the screen was behind
    if (dialog.open) $('.form-error', dialog).textContent = error.message; else toast(error.message);
    if (button) button.disabled = false;
  }
}

function smsText(a) {
  const when = `${longDate(a.startsAt)} ساعت ${clock(a.startsAt)}`;
  if (a.status === 'Cancelled') return `سلام ${a.customerName}، نوبت ${a.service} شما در ${salon.name} (${when}) لغو شد. برای نوبت تازه: ${location.origin}`;
  if (a.status === 'Pending') return `سلام ${a.customerName}، درباره‌ی نوبت ${a.service} شما در ${salon.name} (${when}) پیام می‌دهیم.`;
  return `سلام ${a.customerName}، نوبت ${a.service} شما در ${salon.name} قطعی است: ${when}. کد پیگیری: ${a.code}`;
}

function openAppointment(a) {
  const message = smsText(a);
  const changes = {
    Pending: [['Confirmed', 'تأیید نوبت'], ...(a.startsAt.slice(0, 10) <= today ? [['Done', 'انجام شد'], ['NoShow', 'نیامد']] : []), ['Cancelled', 'لغو نوبت']],
    Confirmed: [['Done', 'انجام شد'], ['NoShow', 'نیامد'], ['Cancelled', 'لغو نوبت']],
    Done: [['Confirmed', 'برگرداندن به قطعی']],
    NoShow: [['Confirmed', 'برگرداندن به قطعی']],
    Cancelled: [['Confirmed', 'برگرداندن نوبت']]
  }[a.status];

  const note = h('form', { class: 'stack part', novalidate: true },
    field('یادداشت داخلی سالن', h('textarea', { name: 'note', maxlength: 500, value: a.staffNote ?? '' }), 'مشتری این یادداشت را نمی‌بیند.'),
    errorLine(), h('div', {}, h('button', { class: 'button quiet small', type: 'submit' }, 'ذخیره‌ی یادداشت')));
  onSubmit(note, async data => {
    await post(`/appointments/${a.id}`, { staffNote: data.get('note') }, 'PATCH');
    a.staffNote = data.get('note');
    toast('یادداشت ذخیره شد');
    refresh();
  });

  const move = h('form', { class: 'stack part', novalidate: true },
    h('div', { class: 'pair' }, field('روز تازه', date('day', a.startsAt.slice(0, 10))), field('ساعت تازه', time('time', a.startsAt.slice(11, 16)))),
    field('متخصص', select('person', team.filter(p => p.isActive || p.id === a.specialistId).map(p => [p.id, p.name]), a.specialistId)),
    errorLine(), h('div', {}, h('button', { class: 'button quiet small', type: 'submit' }, 'جابه‌جا کردن نوبت')));
  onSubmit(move, async data => {
    if (!data.get('time')) throw new Error('ساعت را وارد کنید.');
    await post(`/appointments/${a.id}`, { startsAt: `${data.get('day')}T${data.get('time')}:00`, specialistId: Number(data.get('person')), seen: a.status }, 'PATCH');
    dialog.close();
    toast('نوبت جابه‌جا شد');
    refresh();
  });

  dialog.className = '';
  fill(dialog,
    h('h2', { tabindex: '-1' }, a.customerName),
    h('span', { class: `tag ${a.status}` }, STATUS[a.status]),
    h('dl', { class: 'facts' },
      h('dt', {}, 'زمان'), h('dd', {}, `${longDate(a.startsAt)}، ${clock(a.startsAt)} تا ${clock(a.endsAt)}`),
      h('dt', {}, 'خدمت'), h('dd', {}, `${a.service} با ${a.specialist}`),
      h('dt', {}, 'قیمت'), h('dd', {}, price(a.priceToman)),
      h('dt', {}, 'موبایل'), h('dd', {}, h('a', { href: `tel:${a.phone}`, class: 'ltr' }, fa(a.phone))),
      h('dt', {}, 'کد'), h('dd', {}, h('span', { class: 'ltr' }, a.code)),
      h('dt', {}, 'ثبت از'), h('dd', {}, a.source === 'Online' ? 'سایت' : 'سالن'),
      a.customerNote && [h('dt', {}, 'توضیح مشتری'), h('dd', {}, a.customerNote)]),
    h('div', { class: 'actions' }, changes.map(([status, label], i) =>
      h('button', { class: `button small${i ? ' quiet' : ''}`, type: 'button', onclick: event => setStatus(a, status, event.target) }, label))),
    errorLine(),
    h('div', { class: 'part stack' },
      field('پیام به مشتری', h('textarea', { readonly: true, value: message })),
      h('div', { class: 'actions' },
        h('a', { class: 'button quiet small', href: `sms:${a.phone}?body=${encodeURIComponent(message)}` }, 'باز کردن در پیامک'),
        h('button', { class: 'button quiet small', type: 'button', onclick: async () => {
          try { await navigator.clipboard.writeText(message); toast('متن پیام کپی شد'); }
          catch { toast('کپی نشد؛ متن را خودتان انتخاب و کپی کنید.'); }
        } }, 'کپی متن'))),
    ...(['Pending', 'Confirmed'].includes(a.status) ? [move] : []), note,
    h('div', { class: 'part' }, h('button', { class: 'button quiet', type: 'button', onclick: () => dialog.close() }, 'بستن')));
  if (!dialog.open) dialog.showModal();
  dialog.scrollTop = 0;
}

function newBooking({ day = today, time: at = '', specialistId } = {}) {
  const active = team.filter(p => p.isActive && p.serviceIds.length);
  if (!active.length) return toast('اول برای یک متخصص، خدمت تعریف کنید.');
  const person = select('person', active.map(p => [p.id, p.name]), active.some(p => p.id === specialistId) ? specialistId : active[0].id);
  const service = h('select', { name: 'service' });
  const listServices = () => {
    const can = active.find(p => p.id === Number(person.value)).serviceIds;
    fill(service, ...services.filter(s => s.isActive && can.includes(s.id)).map(s => h('option', { value: s.id }, `${s.name}، ${duration(s.durationMinutes)}`)));
  };
  person.addEventListener('change', listServices);
  listServices();
  openForm({
    title: 'ثبت نوبت تلفنی', submit: 'ثبت نوبت',
    body: [
      h('div', { class: 'pair' }, field('روز', date('day', day)), field('ساعت', time('time', at))),
      h('div', { class: 'pair' }, field('متخصص', person), field('خدمت', service)),
      field('نام مشتری', text('name', '', { maxlength: 80 })),
      field('موبایل', text('phone', '', { type: 'tel', dir: 'ltr', maxlength: 20 })),
      field('یادداشت داخلی (اختیاری)', text('note', '', { maxlength: 500 }))
    ],
    save: async data => {
      if (!data.get('time')) throw new Error('ساعت را وارد کنید.');
      await post('/appointments', {
        serviceId: Number(data.get('service')), specialistId: Number(data.get('person')), startsAt: `${data.get('day')}T${data.get('time')}:00`,
        name: data.get('name'), phone: data.get('phone'), note: data.get('note')
      });
      toast('نوبت ثبت شد');
      location.hash = '#day';
      go(dayView, data.get('day'));
    }
  });
}

// ------------------------------------------------------------------ waiting, search

async function pendingView() {
  const rows = await load('/pending');
  setPending(rows.length);
  fill(view,
    h('div', { class: 'head' }, h('h1', {}, 'در انتظار تأیید')),
    rows.length ? h('ul', { class: 'list' }, rows.map(row)) : h('p', { class: 'empty' }, 'همه‌ی نوبت‌ها رسیدگی شده‌اند. نوبت تازه‌ی سایت اینجا می‌آید.'));
}

async function searchView() {
  const results = h('div');
  const form = h('form', { class: 'head', novalidate: true },
    h('h1', {}, 'جست‌وجوی نوبت'),
    h('div', { class: 'field' }, h('input', { name: 'q', type: 'search', 'aria-label': 'نام، موبایل یا کد پیگیری', placeholder: 'نام، موبایل یا کد' })),
    h('button', { class: 'button small', type: 'submit' }, 'جست‌وجو'), errorLine());
  onSubmit(form, async data => {
    const rows = await post('/search', { query: data.get('q') });
    fill(results, rows.length ? h('ul', { class: 'list' }, rows.map(row)) : h('p', { class: 'empty' }, 'نوبتی پیدا نشد. بخشی از نام یا شماره را امتحان کنید.'));
  });
  fill(view, form, results);
  $('input', form).focus();
}

// ------------------------------------------------------------------ services and team

function servicesView() {
  const edit = s => openForm({
    title: s ? 'ویرایش خدمت' : 'خدمت تازه', submit: 'ذخیره‌ی خدمت',
    body: [
      field('نام', text('name', s?.name, { maxlength: 80 })),
      h('div', { class: 'pair' }, field('دسته', text('category', s?.category, { maxlength: 40, list: 'categories' })), field('ترتیب نمایش', number('order', s?.sortOrder ?? services.length + 1))),
      h('datalist', { id: 'categories' }, [...new Set(services.map(x => x.category))].map(c => h('option', { value: c }))),
      h('div', { class: 'pair' }, field('مدت (دقیقه)', number('minutes', s?.durationMinutes ?? 60)), field('قیمت (تومان)', number('price', s?.priceToman ?? 0))),
      field('توضیح کوتاه', h('textarea', { name: 'description', maxlength: 300, value: s?.description ?? '' })),
      check('active', 'در سایت قابل رزرو باشد', s?.isActive ?? true)
    ],
    save: async data => {
      const body = { name: data.get('name'), category: data.get('category'), description: data.get('description'), sortOrder: int(data, 'order'), durationMinutes: int(data, 'minutes'), priceToman: int(data, 'price'), isActive: data.has('active') };
      await (s ? post(`/services/${s.id}`, body, 'PUT') : post('/services', body));
      await loadCatalogue();
      toast(s ? 'خدمت ذخیره شد' : 'خدمت اضافه شد. حالا در بخش تیم مشخص کنید چه کسی انجامش می‌دهد.');
      servicesView();
    }
  });
  fill(view,
    h('div', { class: 'head' }, h('h1', {}, 'خدمات و قیمت'), h('button', { class: 'button small', onclick: () => edit() }, 'افزودن خدمت')),
    h('ul', { class: 'list' }, services.map(s => h('li', { class: s.isActive ? '' : 'off' },
      h('div', { class: 'main' }, h('b', {}, s.name), h('span', {}, `${s.category}، ${duration(s.durationMinutes)}، ${price(s.priceToman)}`)),
      !s.isActive ? h('span', { class: 'tag off' }, 'در سایت نیست')
        : !team.some(p => p.isActive && p.serviceIds.includes(s.id)) && h('span', { class: 'tag off' }, 'هنوز متخصصی ندارد'),
      h('button', { class: 'button quiet small', onclick: () => edit(s) }, 'ویرایش')))));
}

function teamView() {
  const edit = p => {
    const cells = WEEK.map(day => {
      const hours = p ? p.hours.filter(x => x.day === day) : day === 5 ? [] : [{ start: '10:00', end: '18:00' }];
      const range = i => h('div', { class: 'range' },
        time(`s${day}-${i}`, hours[i]?.start, { 'aria-label': `${WEEKDAYS[day]}، شروع بازه‌ی ${fa(i + 1)}` }), 'تا',
        time(`e${day}-${i}`, hours[i]?.end, { 'aria-label': `${WEEKDAYS[day]}، پایان بازه‌ی ${fa(i + 1)}` }));
      return h('div', {}, h('b', {}, WEEKDAYS[day]), range(0), range(1));
    });
    openForm({
      title: p ? 'ویرایش متخصص' : 'متخصص تازه', submit: 'ذخیره‌ی متخصص', wide: true,
      body: [
        h('div', { class: 'pair' }, field('نام', text('name', p?.name, { maxlength: 80 })), field('تخصص', text('title', p?.title, { maxlength: 120 }))),
        h('div', { class: 'field' }, h('span', { class: 'label' }, 'خدماتی که انجام می‌دهد'),
          h('div', { class: 'checks' }, services.map(s => check('service', s.name, p?.serviceIds.includes(s.id) ?? false, String(s.id))))),
        h('div', { class: 'field' }, h('span', { class: 'label' }, 'ساعت کار'),
          h('small', {}, 'بازه‌ی دوم برای بعد از استراحت است. روز خالی یعنی آن روز نیست.'), h('div', { class: 'week-hours' }, cells)),
        h('div', { class: 'pair' }, field('ترتیب نمایش', number('order', p?.sortOrder ?? team.length + 1)), check('active', 'مشغول به کار است', p?.isActive ?? true))
      ],
      save: async data => {
        const hours = [];
        for (const day of WEEK) for (const i of [0, 1]) {
          const start = data.get(`s${day}-${i}`), end = data.get(`e${day}-${i}`);
          if (!start && !end) continue;
          if (!start || !end) throw new Error(`${WEEKDAYS[day]}: هم شروع و هم پایان را بنویسید.`);
          hours.push({ day, start, end });
        }
        const body = { name: data.get('name'), title: data.get('title'), sortOrder: int(data, 'order'), isActive: data.has('active'), serviceIds: data.getAll('service').map(Number), hours };
        const saved = await (p ? post(`/specialists/${p.id}`, body, 'PUT') : post('/specialists', body));
        await loadCatalogue();
        toast(saved?.affected ? `ذخیره شد. ${amount(saved.affected)} نوبت با ${body.name} مانده است؛ جابه‌جا کنید یا به مشتری‌ها خبر بدهید.` : 'متخصص ذخیره شد');
        teamView();
      }
    });
  };
  const does = p => services.filter(s => p.serviceIds.includes(s.id)).map(s => s.name).join('، ') || 'هنوز خدمتی ندارد';
  fill(view,
    h('div', { class: 'head' }, h('h1', {}, 'تیم و ساعت کار'), h('button', { class: 'button small', onclick: () => edit() }, 'افزودن متخصص')),
    h('ul', { class: 'list' }, team.map(p => h('li', { class: p.isActive ? '' : 'off' },
      h('div', { class: 'main' }, h('b', {}, p.name), h('span', {}, `${p.title}. ${does(p)}`)),
      !p.isActive && h('span', { class: 'tag off' }, 'غیرفعال'),
      h('button', { class: 'button quiet small', onclick: () => edit(p) }, 'ویرایش')))));
}

// ------------------------------------------------------------------ photos

const PLACES = { Gallery: 'نمونه‌کار', Hero: 'عکس بزرگ صفحه‌ی اول', Bride: 'بخش عروس', Room: 'فضای سالن', Detail: 'عکس صفحه‌ی خدمات و درباره‌ی ما', Team: 'عکس یک متخصص' };

/** Draws a picture into the given box. Drawing it again also drops what a phone writes in the file, such as where it was taken. */
function shrink(picture, width, height) {
  const scale = Math.min(1, width / picture.width, height / picture.height);
  const canvas = h('canvas', { width: Math.round(picture.width * scale), height: Math.round(picture.height * scale) });
  const context = canvas.getContext('2d');
  context.imageSmoothingQuality = 'high';
  context.fillStyle = '#fff'; // a transparent PNG would turn black
  context.fillRect(0, 0, canvas.width, canvas.height);
  context.drawImage(picture, 0, 0, canvas.width, canvas.height);
  return new Promise(resolve => canvas.toBlob(blob => resolve({ blob, width: canvas.width, height: canvas.height }), 'image/jpeg', .84));
}

async function photosView() {
  const photos = await load('/photos');
  const edit = p => {
    const file = h('input', { type: 'file', name: 'file', accept: 'image/jpeg,image/png,image/webp' });
    const place = select('place', Object.entries(PLACES), p?.place ?? 'Gallery');
    const person = field('عکس چه کسی است', select('specialist', team.map(x => [x.id, x.name]), p?.specialistId ?? team[0]?.id));
    const service = field('کدام خدمت', select('service', [['', 'هیچ‌کدام'], ...services.map(s => [s.id, s.name])], p?.serviceId ?? ''), 'قیمت و دکمه‌ی رزرو همین خدمت زیر عکس می‌آید.');
    const adapt = () => { person.hidden = place.value !== 'Team'; service.hidden = place.value !== 'Gallery'; };
    place.addEventListener('change', adapt);
    adapt();
    openForm({
      title: p ? 'ویرایش عکس' : 'عکس تازه', submit: p ? 'ذخیره‌ی عکس' : 'گذاشتن در سایت',
      body: [
        p ? h('img', { class: 'preview', src: p.url, alt: p.title }) : field('فایل عکس', file, 'JPG، PNG یا WebP. اندازه و حجمش خودکار مناسب سایت می‌شود.'),
        field('توضیح کوتاه', text('title', p?.title, { maxlength: 120 }), 'مثلاً «بافت باز با تاج گل». زیر عکس دیده می‌شود.'),
        field('جای عکس', place), person, service,
        h('div', { class: 'pair' }, field('ترتیب نمایش', number('order', p?.sortOrder ?? 0), 'عدد کوچک‌تر جلوتر است.'), p && check('visible', 'در سایت دیده شود', p.isVisible))
      ],
      save: async data => {
        const more = { place: place.value, title: data.get('title'), sortOrder: int(data, 'order'), serviceId: place.value === 'Gallery' ? Number(data.get('service')) || null : null, specialistId: place.value === 'Team' ? Number(data.get('specialist')) : null };
        if (p) await post(`/photos/${p.id}`, { ...more, isVisible: data.has('visible') }, 'PUT');
        else {
          if (!file.files[0]) throw new Error('یک عکس انتخاب کنید.');
          let picture;
          try { picture = await createImageBitmap(file.files[0]); }
          catch { throw new Error('این فایل باز نشد. عکس را به شکل JPG یا PNG ذخیره کنید و دوباره بفرستید.'); }
          const [large, small] = await Promise.all([shrink(picture, 1500, 1700), shrink(picture, 720, 900)]);
          const form = new FormData();
          form.set('large', large.blob, 'large.jpg');
          form.set('small', small.blob, 'small.jpg');
          form.set('width', large.width);
          form.set('height', large.height);
          for (const [key, value] of Object.entries(more)) if (value !== null) form.set(key, value);
          await post('/photos', form);
        }
        toast(p ? 'عکس ذخیره شد' : 'عکس در سایت است');
        go(photosView);
      }
    });
  };
  const remove = p => openForm({
    title: 'این عکس برای همیشه پاک شود؟', submit: 'پاک کردن عکس',
    body: [h('img', { class: 'preview', src: p.url, alt: p.title }), h('p', {}, 'برگرداندنی نیست. اگر فقط نمی‌خواهید دیده شود، از «ویرایش» آن را از سایت بردارید.')],
    save: async () => { await post(`/photos/${p.id}`, undefined, 'DELETE'); toast('عکس پاک شد'); go(photosView); }
  });
  const samples = photos.filter(p => p.isSample).length;
  const about = p => [p.place === 'Gallery' ? services.find(s => s.id === p.serviceId)?.name : PLACES[p.place], p.place === 'Team' && team.find(x => x.id === p.specialistId)?.name].filter(Boolean).join('، ');
  fill(view,
    h('div', { class: 'head' }, h('h1', {}, 'عکس‌های سایت'), h('button', { class: 'button small', onclick: () => edit() }, 'افزودن عکس')),
    samples > 0 && h('p', { class: 'figures' }, `${amount(samples)} عکس نمونه است و کار سالن شما نیست. پیش از باز کردن سایت برای مشتری‌ها، عکس‌های خودتان را بگذارید و این‌ها را پاک کنید.`),
    photos.length ? h('ul', { class: 'photos' }, photos.map(p => h('li', { class: p.isVisible ? '' : 'off' },
      h('img', { src: p.url, alt: '', loading: 'lazy' }),
      h('b', {}, p.title), h('span', {}, about(p)),
      h('div', { class: 'actions' },
        h('button', { class: 'button quiet small', 'aria-label': `ویرایش ${p.title}`, onclick: () => edit(p) }, 'ویرایش'),
        h('button', { class: 'button quiet small', 'aria-label': `پاک کردن ${p.title}`, onclick: () => remove(p) }, 'پاک کردن'),
        p.isSample && h('span', { class: 'tag off' }, 'نمونه'), !p.isVisible && h('span', { class: 'tag off' }, 'در سایت نیست')))))
      : h('p', { class: 'empty' }, 'هنوز عکسی نیست. اولین نمونه‌کارتان را اضافه کنید.'));
}

// ------------------------------------------------------------------ closures

async function closuresView() {
  const rows = await load('/closures');
  const who = c => c.specialist ?? 'کل سالن';
  const when = c => {
    const whole = c.startsAt.slice(11, 16) === '00:00' && c.endsAt.slice(11, 16) === '00:00';
    const last = whole ? addDays(c.endsAt, -1) : c.endsAt;
    if (whole) return last.slice(0, 10) === c.startsAt.slice(0, 10) ? longDate(c.startsAt) : `${longDate(c.startsAt)} تا ${longDate(last)}`;
    return c.startsAt.slice(0, 10) === c.endsAt.slice(0, 10)
      ? `${longDate(c.startsAt)}، ${clock(c.startsAt)} تا ${clock(c.endsAt)}`
      : `${longDate(c.startsAt)} ساعت ${clock(c.startsAt)} تا ${longDate(c.endsAt)} ساعت ${clock(c.endsAt)}`;
  };
  const add = () => openForm({
    title: 'تعطیلی یا مرخصی تازه', submit: 'بستن این زمان',
    body: [
      field('برای', select('who', [['', 'کل سالن'], ...team.filter(p => p.isActive).map(p => [p.id, p.name])])),
      h('div', { class: 'pair' }, field('از روز', date('from', shownDay ?? today)), field('تا پایان روز', date('to', shownDay ?? today))),
      h('div', { class: 'pair' }, field('از ساعت (اختیاری)', time('start')), field('تا ساعت (اختیاری)', time('end'))),
      field('دلیل (اختیاری)', text('reason', '', { maxlength: 200 }), 'فقط در پنل دیده می‌شود.')
    ],
    save: async data => {
      const start = data.get('start'), end = data.get('end');
      const { affected } = await post('/closures', {
        specialistId: Number(data.get('who')) || null, reason: data.get('reason'),
        startsAt: `${data.get('from')}T${start || '00:00'}:00`,
        endsAt: end ? `${data.get('to')}T${end}:00` : `${addDays(data.get('to'), 1)}T00:00:00`
      });
      await go(closuresView);
      toast(affected ? `بسته شد. ${amount(affected)} نوبت در این زمان هست؛ به مشتری‌ها خبر بدهید.` : 'این زمان بسته شد');
    }
  });
  fill(view,
    h('div', { class: 'head' }, h('h1', {}, 'تعطیلی و مرخصی'), h('button', { class: 'button small', onclick: add }, 'افزودن تعطیلی')),
    rows.length ? h('ul', { class: 'list' }, rows.map(c => h('li', {},
      h('div', { class: 'main' }, h('b', {}, when(c)), h('span', {}, [who(c), c.reason].filter(Boolean).join('، '))),
      h('button', { class: 'button quiet small', onclick: async event => {
        event.target.disabled = true;
        try { await post(`/closures/${c.id}`, undefined, 'DELETE'); toast('این زمان دوباره باز شد'); go(closuresView); }
        catch (error) { toast(error.message); event.target.disabled = false; }
      } }, 'باز کردن این زمان'))))
      : h('p', { class: 'empty' }, 'تعطیلی پیش رو ندارید. روزهای تعطیل رسمی و مرخصی‌ها را اینجا ببندید.'));
}

// ------------------------------------------------------------------ settings

async function settingsView() {
  const s = await load('/settings');
  const form = h('form', { class: 'form-page stack', novalidate: true },
    h('h2', {}, 'مشخصات سالن'),
    h('div', { class: 'pair' }, field('نام سالن', text('name', s.name, { maxlength: 80 })), field('نام انگلیسی (اختیاری)', text('latin', s.latinName, { dir: 'ltr', maxlength: 24 }), 'درشت روی صفحه‌ی اول می‌آید.')),
    h('div', { class: 'pair' }, field('تلفن', text('phone', s.phone, { dir: 'ltr', maxlength: 20 })), field('واتساپ (اختیاری)', text('whatsapp', s.whatsApp, { dir: 'ltr', maxlength: 20 }))),
    field('اینستاگرام (اختیاری)', text('instagram', s.instagram, { dir: 'ltr', maxlength: 60 })),
    field('نشانی', h('textarea', { name: 'address', maxlength: 300, value: s.address })),
    field('پیوند نقشه (اختیاری)', text('map', s.mapUrl, { dir: 'ltr', maxlength: 500, type: 'url' }), 'در نشان، بلد یا گوگل‌مپ جای سالن را باز کنید و پیوند اشتراک‌گذاری را اینجا بگذارید.'),
    field('معرفی سالن (اختیاری)', h('textarea', { name: 'about', maxlength: 1500, rows: 5, value: s.about ?? '' }), 'در صفحه‌ی «درباره‌ی ما» می‌آید. هر خط، یک بند.'),
    h('h2', { class: 'part' }, 'قانون‌های رزرو آنلاین'),
    h('div', { class: 'pair' },
      field('فاصله‌ی ساعت‌های پیشنهادی', select('step', [15, 30, 45, 60].map(m => [m, `${fa(m)} دقیقه`]), s.slotStepMinutes)),
      field('تا چند روز جلوتر', number('days', s.daysAhead)),
      field('حداقل فاصله تا نوبت (دقیقه)', number('notice', s.minNoticeMinutes), 'نوبت نزدیک‌تر از این، فقط تلفنی.'),
      field('مهلت لغو آنلاین (ساعت)', number('cancel', s.cancelNoticeHours), 'تا چند ساعت قبل از نوبت.')),
    check('auto', 'نوبت‌های سایت بدون تأیید من قطعی شوند', s.autoConfirm),
    errorLine(), h('div', {}, h('button', { class: 'button', type: 'submit' }, 'ذخیره‌ی تنظیمات')));
  onSubmit(form, async data => {
    await post('/settings', {
      name: data.get('name'), latinName: data.get('latin'), phone: data.get('phone'), instagram: data.get('instagram'), address: data.get('address'),
      whatsApp: data.get('whatsapp'), mapUrl: data.get('map'), about: data.get('about'),
      slotStepMinutes: Number(data.get('step')), daysAhead: int(data, 'days'), minNoticeMinutes: int(data, 'notice'), cancelNoticeHours: int(data, 'cancel'), autoConfirm: data.has('auto')
    }, 'PUT');
    await loadCatalogue();
    toast('تنظیمات ذخیره شد');
  });
  const password = h('form', { class: 'form-page stack', novalidate: true },
    h('h2', {}, 'رمز ورود'),
    field('رمز فعلی', h('input', { type: 'password', name: 'current', autocomplete: 'current-password', dir: 'ltr' })),
    field('رمز تازه', h('input', { type: 'password', name: 'next', autocomplete: 'new-password', dir: 'ltr' }), 'دست‌کم ۸ نویسه.'),
    errorLine(), h('div', {}, h('button', { class: 'button quiet', type: 'submit' }, 'عوض کردن رمز')));
  onSubmit(password, async data => {
    await post('/password', { current: data.get('current'), next: data.get('next') });
    password.reset();
    toast('رمز عوض شد');
  });
  fill(view, h('div', { class: 'head' }, h('h1', {}, 'تنظیمات')), form, password);
}

// ------------------------------------------------------------------ moving around

const TABS = { day: ['برنامه‌ی روز', dayView], pending: ['در انتظار تأیید', pendingView], search: ['جست‌وجو', searchView], services: ['خدمات', servicesView], team: ['تیم', teamView], photos: ['عکس‌ها', photosView], closures: ['تعطیلی', closuresView], settings: ['تنظیمات', settingsView] };
const current = () => TABS[location.hash.slice(1)] ? location.hash.slice(1) : 'day';

$('#tabs').append(...Object.entries(TABS).map(([key, [label]]) => h('a', { href: `#${key}` }, label, key === 'pending' && h('b', { id: 'pending-count', hidden: true }))));
function setPending(count) {
  $('#pending-count').hidden = !count;
  $('#pending-count').textContent = fa(count);
}

async function go(show, ...args) {
  turn++;
  try { await show(...args); }
  catch (error) {
    if (error instanceof Stale || error.status === 401) return;
    fill(view, h('p', { class: 'empty' }, error.message, ' ', h('button', { class: 'text-button', onclick: () => go(show, ...args) }, 'دوباره امتحان کن')));
  }
}
function openTab() {
  for (const link of $('#tabs').children) link.hash === `#${current()}` ? link.setAttribute('aria-current', 'page') : link.removeAttribute('aria-current');
  dialog.close();
  return go(TABS[current()][1]);
}
/** Redraws what a change to an appointment can affect, without disturbing the open dialog. */
async function refresh() {
  if (current() === 'day') await go(dayView, shownDay);
  else if (current() === 'pending') await go(pendingView);
}

async function loadCatalogue() {
  [salon, services, team] = await Promise.all([get('/settings'), get('/services'), get('/specialists')]);
  $('#salon-name').textContent = salon.name;
}

function showLogin() {
  dialog.close();
  $('#panel').hidden = true;
  $('#login').hidden = false;
  $('#password').focus();
}
async function start() {
  try {
    await loadCatalogue();
    ({ today } = await get('/summary'));
  } catch (error) {
    if (error.status === 401) return showLogin();
    throw error;
  }
  $('#login').hidden = true;
  $('#panel').hidden = false;
  await openTab();
}

onSubmit($('#login form'), async data => {
  await post('/login', { password: data.get('password') });
  $('#login form').reset();
  await start();
});
$('#logout').addEventListener('click', async () => { await post('/logout').catch(() => {}); showLogin(); });
addEventListener('hashchange', () => { if (!$('#panel').hidden) openTab(); });
// The panel stays open on the reception desk all day: keep it current while nobody is using it.
setInterval(() => { if (!document.hidden && !$('#panel').hidden && !dialog.open && !$('.date-panel:not([hidden])')) refresh(); }, 60_000);

start().catch(error => { $('#login').hidden = false; $('#login .form-error').textContent = error.message; });
