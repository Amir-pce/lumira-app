// Shared by the public pages and the panel: DOM building, the API, Persian dates.

export const $ = (selector, root = document) => root.querySelector(selector);

/** h('button', { class: 'x', onclick: fn }, 'text', node). Text is never parsed as HTML. */
export function h(tag, props = {}, ...children) {
  const el = document.createElement(tag);
  for (const [key, value] of Object.entries(props ?? {})) {
    if (value === false || value === null || value === undefined) continue;
    if (key.startsWith('on')) el.addEventListener(key.slice(2), value);
    else if (key === 'value') el.value = value;
    else if (key === 'checked') el.checked = value;
    else el.setAttribute(key, value === true ? '' : value);
  }
  el.append(...present(children));
  // A select can only take its value once its options exist.
  if (tag === 'select' && props?.value !== undefined && props.value !== null) el.value = props.value;
  return el;
}

const present = children => children.flat(3).filter(c => c !== null && c !== undefined && c !== false);

/** Replaces what is inside an element. Like h(), it skips the "condition && node" that did not apply. */
export const fill = (el, ...children) => el.replaceChildren(...present(children));

export async function api(path, { method = 'GET', body, signal } = {}) {
  let response;
  try {
    response = await fetch('/api' + path, {
      method, signal,
      headers: body && !(body instanceof FormData) ? { 'Content-Type': 'application/json' } : {},
      body: body instanceof FormData ? body : body ? JSON.stringify(body) : undefined
    });
  } catch (error) {
    if (error.name === 'AbortError') throw error;
    throw new Error('ارتباط برقرار نشد. اینترنت را بررسی کنید و دوباره امتحان کنید.');
  }
  const text = await response.text();
  let data = null;
  try { data = text ? JSON.parse(text) : null; } catch { /* not JSON: handled by the status below */ }
  if (!response.ok) {
    const error = new Error(data?.detail ?? 'مشکلی پیش آمد. دوباره امتحان کنید.');
    error.status = response.status;
    throw error;
  }
  return data;
}

// ------------------------------------------------------------------ numbers

export const fa = value => String(value).replace(/\d/g, d => '۰۱۲۳۴۵۶۷۸۹'[d]);
export const latin = value => String(value ?? '')
  .replace(/[۰-۹]/g, d => d.charCodeAt(0) - 0x06F0)
  .replace(/[٠-٩]/g, d => d.charCodeAt(0) - 0x0660);
export const amount = n => Number(n).toLocaleString('fa-IR');
export const price = n => `${amount(n)} تومان`;

export function duration(minutes) {
  const hours = Math.floor(minutes / 60), rest = minutes % 60;
  return [hours && `${fa(hours)} ساعت`, rest && `${fa(rest)} دقیقه`].filter(Boolean).join(' و ');
}

// ------------------------------------------------------------------ dates
// A day is an ISO string, "2027-01-02". The Date behind it sits at noon UTC, so no
// time zone on the visitor's device can move it to another day.

const at = iso => new Date(iso.slice(0, 10) + 'T12:00:00Z');
const persian = options => {
  const format = new Intl.DateTimeFormat('fa-IR-u-ca-persian', { timeZone: 'UTC', ...options });
  return iso => format.format(at(iso));
};

export const addDays = (iso, n) => {
  const date = at(iso);
  date.setUTCDate(date.getUTCDate() + n);
  return date.toISOString().slice(0, 10);
};
export const weekday = iso => at(iso).getUTCDay(); // 0 is Sunday, like the server
export const dayName = persian({ weekday: 'long' });
export const dayLetter = persian({ weekday: 'narrow' });
export const dayNumber = persian({ day: 'numeric' });
export const monthName = persian({ month: 'long' });
export const monthYear = iso => `${monthName(iso)} ${persian({ year: 'numeric' })(iso).replace(/[^۰-۹]/g, '')}`;
export const shortDate = iso => `${dayNumber(iso)} ${monthName(iso)}`;
export const longDate = iso => `${dayName(iso)} ${shortDate(iso)}`;
export const clock = dateTime => fa(dateTime.slice(11, 16));
export const WEEK = [6, 0, 1, 2, 3, 4, 5]; // Saturday first
export const WEEKDAYS = ['یکشنبه', 'دوشنبه', 'سه‌شنبه', 'چهارشنبه', 'پنجشنبه', 'جمعه', 'شنبه'];

const numericDay = new Intl.DateTimeFormat('en-US-u-ca-persian-nu-latn', { timeZone: 'UTC', day: 'numeric' });
const dayOfMonth = iso => parseInt(numericDay.format(at(iso)), 10);
export const monthStart = iso => addDays(iso, 1 - dayOfMonth(iso));

/** <date-field name="day" value="2027-01-02">: a Persian calendar that submits an ISO date. */
class DateField extends HTMLElement {
  static formAssociated = true;
  #internals = this.attachInternals();
  #value = '';
  #month = '';

  connectedCallback() {
    if (this.button) return;
    this.button = h('button', { type: 'button', class: 'date-button', 'aria-haspopup': 'dialog', 'aria-expanded': 'false', onclick: () => this.#toggle() });
    if (this.getAttribute('label')) this.button.setAttribute('aria-label', this.getAttribute('label'));
    this.panel = h('div', { class: 'date-panel', hidden: true });
    this.append(this.button, this.panel);
    this.addEventListener('keydown', event => {
      if (event.key === 'Escape' && !this.panel.hidden) { event.preventDefault(); event.stopPropagation(); this.#toggle(false); this.button.focus(); }
    });
    this.addEventListener('focusout', event => { if (event.relatedTarget && !this.contains(event.relatedTarget)) this.#toggle(false); });
    this.value = this.#value || (this.getAttribute('value') ?? '');
  }
  get value() { return this.#value; }
  set value(iso) {
    this.#value = iso;
    this.#internals.setFormValue(iso);
    if (this.button) this.button.textContent = iso ? `${longDate(iso)}` : 'انتخاب روز';
  }
  #toggle(open = this.panel.hidden) {
    this.panel.hidden = !open;
    this.button.setAttribute('aria-expanded', String(open));
    if (!open) return;
    this.#show(monthStart(this.#value || new Date().toISOString()));
    // Keep the calendar inside the window or dialog when the field sits near its edge.
    this.panel.style.translate = '';
    const box = (this.closest('dialog') ?? document.documentElement).getBoundingClientRect();
    const { left } = this.panel.getBoundingClientRect();
    if (left < box.left + 8) this.panel.style.translate = `${box.left + 8 - left}px`;
  }
  #show(month) {
    this.#month = month;
    const next = monthStart(addDays(month, 32));
    const days = [];
    for (let day = month; day < next; day = addDays(day, 1)) days.push(day);
    this.panel.replaceChildren(
      h('div', { class: 'date-head' },
        h('button', { type: 'button', onclick: () => this.#show(monthStart(addDays(month, -1))) }, 'ماه قبل'),
        h('strong', {}, monthYear(month)),
        h('button', { type: 'button', onclick: () => this.#show(next) }, 'ماه بعد')),
      h('div', { class: 'date-grid' },
        WEEK.map(d => h('span', {}, WEEKDAYS[d][0])),
        days.map((day, i) => h('button', {
          type: 'button', 'aria-label': longDate(day), 'aria-pressed': String(day === this.#value),
          style: i === 0 ? `grid-column-start:${WEEK.indexOf(weekday(day)) + 1}` : null,
          onclick: () => {
            this.value = day;
            this.#toggle(false);
            this.button.focus();
            this.dispatchEvent(new Event('change', { bubbles: true }));
          }
        }, dayNumber(day)))));
  }
}
customElements.define('date-field', DateField);

/** Runs a form's work once at a time and shows its error next to the button. */
export function onSubmit(form, work) {
  const message = $('.form-error', form);
  form.addEventListener('submit', async event => {
    event.preventDefault();
    const button = event.submitter ?? $('button[type=submit]', form);
    button.disabled = true;
    message.textContent = '';
    try { await work(new FormData(form), event); }
    catch (error) { message.textContent = error.message; }
    finally { button.disabled = false; }
  });
}
