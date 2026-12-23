import { $, h, fill, api, fa, price, longDate, clock, onSubmit } from './lib.js';

const STATUS = { Pending: 'در انتظار تأیید سالن', Confirmed: 'قطعی', Done: 'انجام شده', NoShow: 'مراجعه نشده', Cancelled: 'لغو شده' };
let salon, key;

api('/salon').then(s => { salon = s; $('#salon-name').textContent = s.name; }).catch(() => {});

onSubmit($('#find'), async data => {
  key = { code: data.get('code'), phone: data.get('phone') };
  show(await api('/bookings/find', { method: 'POST', body: key }));
});

function show(b) {
  $('#find').hidden = true;
  const box = $('#result');
  const error = h('p', { class: 'form-error', role: 'alert' });
  const over = !['Pending', 'Confirmed'].includes(b.status);
  const back = h('button', { class: 'button quiet', type: 'button', onclick: () => { box.hidden = true; $('#find').hidden = false; $('#code').focus(); } }, 'دیدن نوبت دیگر');

  const cancel = b.canCancel && h('button', { class: 'button', type: 'button', onclick: () => {
    // Ask once, in place, before letting go of the slot.
    fill(actions,
      h('p', { style: 'width:100%' }, 'نوبت لغو شود؟ این ساعت به دیگران پیشنهاد می‌شود و برنمی‌گردد.'),
      h('button', { class: 'button', type: 'button', onclick: async event => {
        event.target.disabled = true;
        try { show(await api('/bookings/cancel', { method: 'POST', body: key })); }
        catch (e) { error.textContent = e.message; event.target.disabled = false; }
      } }, 'بله، لغو کن'),
      h('button', { class: 'button quiet', type: 'button', onclick: () => show(b) }, 'نه، نگه دار'));
  } }, 'لغو نوبت');
  const actions = h('div', { class: 'actions' }, cancel, back);

  box.hidden = false;
  fill(box,
    h('h2', { tabindex: '-1' }, `${longDate(b.startsAt)}، ساعت ${clock(b.startsAt)}`),
    h('span', { class: `status ${b.status}` }, STATUS[b.status]),
    h('dl', { class: 'facts' },
      h('dt', {}, 'به نام'), h('dd', {}, b.customerName),
      h('dt', {}, 'خدمت'), h('dd', {}, b.service),
      h('dt', {}, 'با'), h('dd', {}, b.specialist),
      h('dt', {}, 'قیمت'), h('dd', {}, price(b.priceToman))),
    !b.canCancel && !over && salon && h('p', { style: 'margin-bottom:1rem' }, 'مهلت لغو آنلاین گذشته است. برای تغییر با سالن تماس بگیرید: ', h('a', { href: `tel:${salon.phone}`, class: 'ltr' }, fa(salon.phone))),
    error, actions);
  $('h2', box).focus();
}
