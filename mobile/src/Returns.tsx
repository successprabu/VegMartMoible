import { useState } from 'react';
import { Text, View } from 'react-native';
import { useQuery } from '@tanstack/react-query';
import * as Crypto from 'expo-crypto';
import Share2 from 'lucide-react-native/icons/share-2';
import { ApiError, api, Branch, errorMessage, Profile } from './api';
import { usePreferences, useUi } from './preferences';
import { Printable, shareBill } from './share';
import {
  afterPosting, asNumber, money, PaymentMode, quantity, returnSharePaise, ReturnDocument, toUnits, TradeDocument,
  TradeKind, tradeKey, unitShort,
} from './trade';
import { Amount, Body, Button, Card, Divider, ErrorText, Eyebrow, Hero, Segmented, Sheet, SmallField, layout } from './ui';

const refundModes: Record<TradeKind, PaymentMode[]> = { sale: ['Cash', 'Upi', 'Card'], purchase: ['Cash', 'Upi', 'Bank'] };
const modeLabel = { Cash: 'cash', Upi: 'upi', Card: 'card', Bank: 'bank' } as const;

/** Shares a bill or return as a PDF. Sharing opens the phone's share list, where WhatsApp is one tap away. */
export function ShareButton({ profile, branch, item }: { profile: Profile; branch: Branch; item: Printable }) {
  const { t, color } = useUi();
  const language = usePreferences(state => state.language);
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);
  async function share() {
    setBusy(true);
    setFailed(false);
    try {
      await shareBill(item, profile.organizationName, branch, t, profile.timeZone, language === 'ta' ? 'ta-IN' : 'en-IN');
    } catch {
      setFailed(true);
    } finally {
      setBusy(false);
    }
  }
  return <View style={{ gap: 6 }}>
    <Button tone="sage" label={t.shareBill} busy={busy} action={() => void share()}
      icon={<Share2 color={color.onSage} size={19} />} />
    <Text style={{ color: color.muted, fontSize: 12.5, textAlign: 'center' }}>{t.shareHint}</Text>
    {failed ? <ErrorText>{t.shareFailed}</ErrorText> : null}
  </View>;
}

/**
 * Takes items back against a bill. Each line can return up to what is left of it. The return first comes off
 * whatever is still owed on the bill; the rest is paid back in the chosen mode.
 */
export function ReturnComposer({ profile, branch, kind, bill, close, posted }: {
  profile: Profile; branch: Branch; kind: TradeKind; bill: TradeDocument; close: () => void;
  posted: (document: ReturnDocument) => void;
}) {
  const { t, color } = useUi();
  const sale = kind === 'sale';
  const [requestId] = useState(() => Crypto.randomUUID());
  const [entered, setEntered] = useState<Record<number, string>>({});
  const [mode, setMode] = useState<PaymentMode>('Cash');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();
  const open = bill.lines.filter(line => line.returned < line.quantity);
  const parsed = open.map(line => {
    const text = entered[line.lineNumber] ?? '';
    const milli = text.trim() ? toUnits(text, 3) : 0;
    const left = Math.round(line.quantity * 1000) - Math.round(line.returned * 1000);
    const valid = milli != null && milli <= left;
    return { line, text, milli, left, valid, paise: valid && milli ? returnSharePaise(line, milli) : 0 };
  });
  const total = parsed.reduce((sum, line) => sum + line.paise, 0);
  const owed = Math.max(0, Math.round(bill.outstanding * 100));
  const credit = Math.min(total, owed);
  const refund = total - credit;

  async function save() {
    if (parsed.some(line => !line.valid)) return setError(t.invalidReturnLines);
    const lines = parsed.filter(line => line.milli);
    if (!lines.length) return setError(t.enterReturnQuantity);
    setError(undefined);
    setBusy(true);
    try {
      const document = await api<ReturnDocument>(`/branches/${branch.id}/${sale ? 'sales' : 'purchases'}/${bill.id}/returns`, {
        method: 'POST',
        body: JSON.stringify({
          clientRequestId: requestId,
          lines: lines.map(({ line, milli }) => ({ lineNumber: line.lineNumber, quantity: asNumber(milli!, 3) })),
          payments: refund ? [{ mode, amount: asNumber(refund, 2) }] : [],
        }),
      });
      await afterPosting(profile, branch.id);
      posted(document);
    } catch (failure) {
      const shortage = failure instanceof ApiError && failure.status === 409;
      setError(shortage ? `${t.notEnoughStock}` : t[errorMessage(failure)]);
    } finally {
      setBusy(false);
    }
  }

  return <Sheet title={t.returnItems} onClose={() => { if (!busy) close(); }}>
    <Eyebrow>{bill.number} · {bill.partyName ?? (sale ? t.walkIn : t.noSupplier)}</Eyebrow>
    {!open.length ? <Card><Body>{t.nothingToReturn}</Body></Card> : null}
    {parsed.map(({ line, text, valid, paise, left }) => <Card key={line.lineNumber} style={{ gap: 10 }}>
      <View style={layout.between}>
        <View style={layout.fill}>
          <Text style={{ color: color.text, fontSize: 16, fontWeight: '800' }}>{line.productName}</Text>
          <Text style={{ color: color.muted, fontSize: 12.5 }}>
            {sale ? t.sold : t.bought} {quantity(line.quantity, line.unit)} × {money(line.rate)}
            {line.returned ? ` · ${t.returnedAlready} ${quantity(line.returned, line.unit)}` : ''}
          </Text>
        </View>
      </View>
      <View style={[layout.row, { alignItems: 'flex-end' }]}>
        <SmallField label={`${t.returnQuantity} (${t.canReturn} ${quantity(left / 1000, line.unit)})`} value={text}
          suffix={unitShort[line.unit]} error={!valid}
          change={value => setEntered(current => ({ ...current, [line.lineNumber]: value }))} />
        <Button compact quiet label={t.all}
          action={() => setEntered(current => ({ ...current, [line.lineNumber]: String(left / 1000) }))} />
      </View>
      {paise ? <Amount label={t.amount} value={money(paise / 100)} /> : null}
    </Card>)}
    {open.length ? <Card>
      <Amount label={t.returnTotal} value={money(total / 100)} strong />
      <Divider />
      {credit ? <Amount label={sale ? t.offCredit : t.offOurCredit} value={money(credit / 100)} /> : null}
      <Amount label={sale ? t.payBack : t.supplierPaysBack} value={money(refund / 100)} />
      {refund ? <>
        <Eyebrow>{t.refundMode}</Eyebrow>
        <Segmented label={t.refundMode} value={mode} change={setMode}
          options={refundModes[kind].map(value => ({ value, label: t[modeLabel[value]] }))} />
      </> : null}
      {sale ? <Body>{t.returnRestocks}</Body> : null}
    </Card> : null}
    {error ? <ErrorText>{error}</ErrorText> : null}
    {open.length ? <Button label={`${t.saveReturn} · ${money(total / 100)}`} busy={busy} action={() => void save()} /> : null}
  </Sheet>;
}

export function ReturnDetail({ profile, branch, id, initial, close }: {
  profile: Profile; branch: Branch; id: string; initial?: ReturnDocument; close: () => void;
}) {
  const { t, color } = useUi();
  const language = usePreferences(state => state.language);
  const query = useQuery({
    queryKey: [...tradeKey(profile, branch.id), 'return', id],
    queryFn: ({ signal }) => api<ReturnDocument>(`/branches/${branch.id}/returns/${id}`, { signal }),
    initialData: initial,
  });
  const document = query.data;
  const sale = document?.kind === 'SaleReturn';
  const time = document ? new Intl.DateTimeFormat(language === 'ta' ? 'ta-IN' : 'en-IN', {
    dateStyle: 'medium', timeStyle: 'short', timeZone: profile.timeZone,
  }).format(new Date(document.createdAt)) : '';
  return <Sheet title={document?.number ?? t.returns} onClose={close}>
    {query.isError ? <Card>
      <ErrorText>{t[errorMessage(query.error)]}</ErrorText>
      <Button quiet label={t.retry} action={() => void query.refetch()} />
    </Card> : null}
    {document ? <>
      <Hero art={false}>
        <Eyebrow tone={color.bannerMuted}>
          {sale ? t.saleReturn : t.purchaseReturn} · {t.againstBill} {document.sourceNumber}
        </Eyebrow>
        <Text style={{ color: color.onBanner, fontSize: 34, fontWeight: '800' }}>{money(document.total)}</Text>
        <Text style={{ color: color.bannerMuted, fontSize: 13 }}>
          {document.partyName ?? (sale ? t.walkIn : t.noSupplier)} · {time} · {document.createdBy}
        </Text>
      </Hero>
      <Card>
        {document.lines.map(line => <View key={line.lineNumber} style={{ gap: 2 }}>
          <View style={layout.between}>
            <Text style={{ color: color.text, fontWeight: '700', fontSize: 15, flex: 1 }}>{line.productName}</Text>
            <Text style={{ color: color.text, fontWeight: '700', fontSize: 15 }}>{money(line.amount)}</Text>
          </View>
          <Text style={{ color: color.muted, fontSize: 13 }}>{quantity(line.quantity, line.unit)} × {money(line.rate)}</Text>
        </View>)}
        <Divider />
        {document.payments.map(payment => <Amount key={payment.mode}
          label={`${t.refunded} · ${t[modeLabel[payment.mode]]}`} value={money(payment.amount)} />)}
        {document.credit ? <Amount label={sale ? t.offCredit : t.offOurCredit} value={money(document.credit)} /> : null}
      </Card>
      <ShareButton profile={profile} branch={branch} item={{ type: 'return', document }} />
    </> : <Body>{t.loading}</Body>}
  </Sheet>;
}
