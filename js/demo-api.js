// Online demo: the same booking rules as the server (BookingService.cs, Slots.cs), run in the visitor's browser.
// Nothing is sent anywhere. Bookings stay in this browser's storage.

const ALPHABET = 'ACDEFGHJKMNPQRTUVWXY34679';
const KEY = 'lumira-demo-bookings';
const RULES = { step: 30, daysAhead: 30, minNotice: 120, cancelHours: 24, maxOpen: 3 };

const services = [
  [1, 'میکاپ عروس', 'میکاپ', 150, 3900000, 'زیرسازی پوست، میکاپ و مژه. یک جلسه تست هم دارد.'],
  [2, 'میکاپ مجلسی', 'میکاپ', 75, 1900000, 'میکاپ سبک و ماندگار برای مهمانی و عکاسی.'],
  [3, 'لیفت و لمینت مژه', 'میکاپ', 60, 890000, 'فرم طبیعی مژه‌های خودتان، بدون کاشت.'],
  [4, 'بالیاژ و رنگ مو', 'مو', 180, 2800000, 'مشاوره‌ی رنگ، بالیاژ و ماسک بعد از رنگ.'],
  [5, 'براشینگ', 'مو', 45, 650000, 'شست‌وشو و حالت‌دهی.'],
  [6, 'ژلیش و طراحی ناخن', 'ناخن', 90, 750000, 'مانیکور، ژلیش و طرح ساده.'],
  [7, 'فیشیال پوست', 'پوست', 75, 1100000, 'پاک‌سازی، آبرسانی و ماساژ صورت.']
].map(([id, name, category, durationMinutes, priceToman, description]) => ({ id, name, category, description, durationMinutes, priceToman }));

// 0 is Sunday. Lunch break at 13; Thursday closes early, Friday is off.
const week = (open, close, ...off) => [0, 1, 2, 3, 4, 6].filter(d => !off.includes(d)).flatMap(day => [
  { day, start: `${String(open).padStart(2, '0')}:00`, end: '13:00' },
  ...(day === 4 ? [] : [{ day, start: '14:00', end: `${close}:00` }])
]);
const team = [
  { id: 1, name: 'رها نیک‌فر', title: 'میکاپ عروس و مجلسی', serviceIds: [1, 2, 3], hours: week(9, 18) },
  { id: 2, name: 'مینا اردلان', title: 'رنگ و لایت', serviceIds: [4, 5], hours: week(10, 19, 0) },
  { id: 3, name: 'سارا کیانی', title: 'ناخن', serviceIds: [6], hours: week(10, 19) },
  { id: 4, name: 'نیکا مهر', title: 'پوست و مژه', serviceIds: [7, 3], hours: week(9, 17, 2) }
];

// ------------------------------------------------------------------ time: the salon's own wall clock, held as if it were UTC

const tehran = new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Tehran', hourCycle: 'h23', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit' });
const now = () => {
  const p = Object.fromEntries(tehran.formatToParts(new Date()).map(x => [x.type, x.value]));
  return Date.UTC(p.year, p.month - 1, p.day, p.hour, p.minute, p.second);
};
const MINUTE = 60000, DAY = 86400000;
const iso = ms => new Date(ms).toISOString().slice(0, 19);
const ms = text => Date.parse(text.slice(0, 16) + ':00Z');
const midnight = t => Math.floor(t / DAY) * DAY;

// ------------------------------------------------------------------ storage

let memory = [];
const load = () => { try { return JSON.parse(localStorage.getItem(KEY)) ?? memory; } catch { return memory; } };
const save = list => { memory = list; try { localStorage.setItem(KEY, JSON.stringify(list)); } catch { /* private window: this page only */ } };

// ------------------------------------------------------------------ rules

class UserError extends Error { constructor(message, status = 400) { super(message); this.status = status; } }

function freeFor(person, day, minutes, booked, earliest) {
  const taken = booked.filter(b => b.specialistId === person.id && b.status !== 'Cancelled').map(b => [ms(b.startsAt), ms(b.endsAt)]);
  const free = [], at = time => day + (Number(time.slice(0, 2)) * 60 + Number(time.slice(3))) * MINUTE;
  for (const h of person.hours.filter(x => x.day === new Date(day).getUTCDay()))
    for (let t = at(h.start); t + minutes * MINUTE <= at(h.end); t += RULES.step * MINUTE)
      if (t >= earliest && !taken.some(([a, b]) => t < b && a < t + minutes * MINUTE)) free.push(t);
  return free;
}

function candidates(serviceId, specialistId) {
  const service = services.find(s => s.id === Number(serviceId));
  if (!service) throw new UserError('این خدمت دیگر ارائه نمی‌شود.', 404);
  const people = team.filter(p => p.serviceIds.includes(service.id) && (!specialistId || p.id === Number(specialistId)));
  if (!people.length) throw new UserError('این متخصص این خدمت را انجام نمی‌دهد.');
  return { service, people };
}

function availability(serviceId, specialistId) {
  const { service, people } = candidates(serviceId, specialistId);
  const booked = load(), today = midnight(now()), earliest = now() + RULES.minNotice * MINUTE;
  return Array.from({ length: RULES.daysAhead + 1 }, (_, i) => {
    const day = today + i * DAY, times = new Map();
    for (const p of people) for (const t of freeFor(p, day, service.durationMinutes, booked, earliest)) {
      const key = iso(t).slice(11, 16);
      times.set(key, [...(times.get(key) ?? []), p.id]);
    }
    return { date: iso(day).slice(0, 10), slots: [...times].sort(([a], [b]) => a < b ? -1 : 1).map(([time, specialistIds]) => ({ time, specialistIds })) };
  });
}

const latin = v => String(v ?? '').replace(/[۰-۹]/g, d => d.charCodeAt(0) - 0x06F0).replace(/[٠-٩]/g, d => d.charCodeAt(0) - 0x0660);
function normalise(phone) {
  let d = latin(phone).replace(/\D/g, '');
  if (d.startsWith('0098')) d = '0' + d.slice(4);
  else if (d.startsWith('98') && d.length === 12) d = '0' + d.slice(2);
  else if (d.startsWith('9') && d.length === 10) d = '0' + d;
  return /^09\d{9}$/.test(d) ? d : null;
}

const canCancel = b => ['Pending', 'Confirmed'].includes(b.status) && ms(b.startsAt) >= now() + RULES.cancelHours * 60 * MINUTE;
const receipt = b => ({
  code: b.code, customerName: b.customerName, service: services.find(s => s.id === b.serviceId).name, specialist: team.find(p => p.id === b.specialistId).name,
  startsAt: b.startsAt, endsAt: b.endsAt, priceToman: b.priceToman, status: b.status, canCancel: canCancel(b)
});

function book(r) {
  if (r.website) throw new UserError('ثبت نوبت انجام نشد.');
  const name = String(r.name ?? '').replace(/[يى]/g, 'ی').replace(/ك/g, 'ک').trim().slice(0, 80);
  if (name.length < 2) throw new UserError('نام و نام خانوادگی را وارد کنید.');
  const phone = normalise(r.phone);
  if (!phone) throw new UserError('شماره‌ی موبایل درست نیست. نمونه: 09123456789');
  const { service, people } = candidates(r.serviceId, r.specialistId);
  const list = load(), start = ms(r.startsAt), day = midnight(start);
  if (list.filter(b => b.phone === phone && ms(b.startsAt) > now() && ['Pending', 'Confirmed'].includes(b.status)).length >= RULES.maxOpen)
    throw new UserError('با این شماره سه نوبت باز دارید. برای نوبت بیشتر با سالن تماس بگیرید.', 409);
  const load_ = p => list.filter(b => b.specialistId === p.id && b.status !== 'Cancelled' && midnight(ms(b.startsAt)) === day).length;
  const person = people
    .filter(p => day <= midnight(now()) + RULES.daysAhead * DAY && freeFor(p, day, service.durationMinutes, list, now() + RULES.minNotice * MINUTE).includes(start))
    .sort((a, b) => load_(a) - load_(b))[0];
  if (!person) throw new UserError('این ساعت دیگر آزاد نیست. یک ساعت دیگر انتخاب کنید.', 409);
  let code;
  do code = [...crypto.getRandomValues(new Uint8Array(6))].map(n => ALPHABET[n % ALPHABET.length]).join(''); while (list.some(b => b.code === code));
  const booking = {
    code, customerName: name, phone, serviceId: service.id, specialistId: person.id, startsAt: iso(start),
    endsAt: iso(start + service.durationMinutes * MINUTE), priceToman: service.priceToman, status: 'Pending'
  };
  save([...list, booking]);
  return receipt(booking);
}

function find(r, change) {
  const list = load(), code = latin(r.code).trim().toUpperCase(), phone = normalise(r.phone);
  const b = list.find(x => x.code === code && x.phone === phone);
  if (!b) throw new UserError('نوبتی با این کد و شماره پیدا نشد. هر دو را دوباره نگاه کنید.', 404);
  if (change) {
    if (!canCancel(b)) throw new UserError('این نوبت را دیگر نمی‌شود آنلاین لغو کرد. با سالن تماس بگیرید.', 409);
    b.status = 'Cancelled';
    save(list);
  }
  return receipt(b);
}

export async function demo(path, { method = 'GET', body } = {}) {
  const [route, query] = path.split('?'), q = new URLSearchParams(query);
  if (route === '/salon') return {
    name: 'لومیرا', phone: '02100000000', address: 'تهران، نشانی نمونه', instagram: null, cancelNoticeHours: RULES.cancelHours, autoConfirm: false,
    today: iso(now()).slice(0, 10), services, team
  };
  if (route === '/availability') return availability(q.get('serviceId'), q.get('specialistId'));
  if (method === 'POST' && route === '/bookings') return book(body);
  if (route === '/bookings/find') return find(body);
  if (route === '/bookings/cancel') return find(body, true);
  throw new UserError('پیدا نشد.', 404);
}

/** What the server would have written into the page today. */
export function today() {
  const t = now(), hours = team.flatMap(p => p.hours).filter(h => h.day === new Date(t).getUTCDay());
  const next = team.map(p => {
    const s = services.filter(x => p.serviceIds.includes(x.id)).sort((a, b) => a.durationMinutes - b.durationMinutes)[0];
    const day = availability(s.id, p.id).find(d => d.slots.length);
    return day && { person: p.id, service: s.id, date: day.date, time: day.slots[0].time };
  });
  return {
    date: iso(t).slice(0, 10), day: new Date(t).getUTCDay(), time: iso(t).slice(11, 16), next,
    open: hours.length ? [hours.map(h => h.start).sort()[0], hours.map(h => h.end).sort().at(-1)] : null,
    bridal: availability(1).find(d => d.slots.length)?.date
  };
}
