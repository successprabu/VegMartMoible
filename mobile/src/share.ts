import * as Print from 'expo-print';
import * as Sharing from 'expo-sharing';
import { File, Paths } from 'expo-file-system';
import type { Branch } from './api';
import type { Message } from './localization';
import { money, quantity, ReturnDocument, TradeDocument, TradeKind } from './trade';

type Copy = Record<Message, string>;
const modeLabel = { Cash: 'cash', Upi: 'upi', Card: 'card', Bank: 'bank' } as const;

export type Printable =
  | { type: 'bill'; kind: TradeKind; document: TradeDocument }
  | { type: 'return'; document: ReturnDocument };

const escape = (text: string) => text.replace(/[&<>"']/g, character =>
  ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[character]!);

/**
 * A printable A5-style bill. It shows selling figures only: stock cost and profit never leave the app.
 * The WebView that prints it shapes Tamil text, so names print as typed.
 */
export function billHtml(item: Printable, business: string, branch: Branch, t: Copy, timeZone: string,
  locale: string) {
  const document = item.document;
  const sale = item.type === 'bill' ? item.kind === 'sale' : item.document.kind === 'SaleReturn';
  const title = item.type === 'bill' ? (sale ? t.bill : t.purchase) : (sale ? t.saleReturn : t.purchaseReturn);
  const when = new Intl.DateTimeFormat(locale, { dateStyle: 'medium', timeStyle: 'short', timeZone })
    .format(new Date(document.createdAt));
  const party = document.partyName ?? (sale ? t.walkIn : t.noSupplier);
  const rows = document.lines.map(line => `<tr>
    <td>${escape(line.productName)}</td>
    <td class="n">${escape(quantity(line.quantity, line.unit))}</td>
    <td class="n">${escape(money(line.rate))}</td>
    <td class="n">${line.discount ? escape(money(line.discount)) : ''}</td>
    <td class="n">${escape(money(line.amount))}</td></tr>`).join('');
  const totals: [string, number][] = [[t.total, document.total]];
  if (item.type === 'bill') {
    for (const payment of item.document.payments) totals.push([t[modeLabel[payment.mode]], payment.amount]);
    if (item.document.balance > 0) totals.push([t.creditBalance, item.document.balance]);
    for (const returned of item.document.returns) totals.push([`${t.returnedAlready} ${returned.number}`, -returned.total]);
    if (item.document.returns.length && item.document.outstanding > 0) totals.push([t.stillOwed, item.document.outstanding]);
  } else {
    for (const payment of item.document.payments) totals.push([`${t.refunded} · ${t[modeLabel[payment.mode]]}`, payment.amount]);
    if (item.document.credit > 0) totals.push([sale ? t.offCredit : t.offOurCredit, item.document.credit]);
  }
  return `<!DOCTYPE html><html><head><meta charset="utf-8"><style>
  @page { margin: 14mm; }
  body { font-family: 'Noto Sans Tamil', 'Noto Sans', sans-serif; color: #12261d; font-size: 12px; }
  h1 { font-size: 20px; margin: 0; color: #1d4a35; }
  .muted { color: #5d6f64; }
  .head { display: flex; justify-content: space-between; border-bottom: 2px solid #1d4a35; padding-bottom: 10px; }
  .meta { margin: 12px 0; display: flex; justify-content: space-between; }
  table { width: 100%; border-collapse: collapse; }
  th { text-align: left; font-size: 11px; color: #5d6f64; border-bottom: 1px solid #cfd9d1; padding: 6px 4px; }
  td { padding: 6px 4px; border-bottom: 1px solid #eef2ee; }
  .n { text-align: right; white-space: nowrap; }
  .totals { margin-top: 10px; margin-left: auto; width: 60%; }
  .totals td { border: none; padding: 3px 4px; }
  .totals tr:first-child td { font-size: 15px; font-weight: 700; border-top: 2px solid #1d4a35; padding-top: 8px; }
  .foot { margin-top: 22px; text-align: center; color: #5d6f64; }
  </style></head><body>
  <div class="head"><div><h1>${escape(business)}</h1>
    <div class="muted">${escape(branch.name)}${branch.address ? ` · ${escape(branch.address)}` : ''}</div></div>
    <div style="text-align:right"><strong>${escape(title)}</strong><div>${escape(document.number)}</div>
    ${item.type === 'return' ? `<div class="muted">${escape(t.againstBill)} ${escape(item.document.sourceNumber)}</div>` : ''}</div></div>
  <div class="meta"><div><span class="muted">${escape(sale ? t.billTo : t.supplierLabel)}</span><br><strong>${escape(party)}</strong></div>
    <div style="text-align:right"><span class="muted">${escape(t.date)}</span><br>${escape(when)}</div></div>
  <table><thead><tr><th>${escape(t.item)}</th><th class="n">${escape(t.quantity)}</th><th class="n">${escape(t.rate)}</th>
    <th class="n">${escape(t.discount)}</th><th class="n">${escape(t.amount)}</th></tr></thead><tbody>${rows}</tbody></table>
  <table class="totals">${totals.map(([label, value]) =>
    `<tr><td>${escape(label)}</td><td class="n">${value < 0 ? '−' : ''}${escape(money(Math.abs(value)))}</td></tr>`).join('')}</table>
  ${sale ? `<div class="foot">${escape(t.thankYou)}</div>` : ''}
  </body></html>`;
}

/** Renders the bill to a PDF named after its number and opens the share sheet, where WhatsApp is one tap. */
export async function shareBill(item: Printable, business: string, branch: Branch, t: Copy, timeZone: string,
  locale: string) {
  const { uri } = await Print.printToFileAsync({ html: billHtml(item, business, branch, t, timeZone, locale) });
  const target = new File(Paths.cache, `${item.document.number}.pdf`);
  if (target.exists) target.delete();
  new File(uri).moveSync(target);
  await Sharing.shareAsync(target.uri, { mimeType: 'application/pdf', UTI: 'com.adobe.pdf', dialogTitle: t.shareBill });
}
