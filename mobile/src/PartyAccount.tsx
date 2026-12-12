import { useState } from 'react';
import { Text, View } from 'react-native';
import { useQuery } from '@tanstack/react-query';
import * as Crypto from 'expo-crypto';
import ArrowDownLeft from 'lucide-react-native/icons/arrow-down-left';
import ArrowUpRight from 'lucide-react-native/icons/arrow-up-right';
import HandCoins from 'lucide-react-native/icons/hand-coins';
import Pencil from 'lucide-react-native/icons/pencil';
import Share2 from 'lucide-react-native/icons/share-2';
import Undo2 from 'lucide-react-native/icons/undo-2';
import { api, Branch, errorMessage, Profile } from './api';
import { useWorkingBranch } from './Branches';
import type { Message } from './localization';
import { usePreferences, useUi } from './preferences';
import { receiptHtml, sharePdf, statementHtml } from './share';
import {
  afterPosting, asNumber, EntryKind, money, Party, PartyStatement, partiesKey, PaymentMode, SettlementDocument,
  toUnits,
} from './trade';
import { Amount, Body, Button, Card, Divider, ErrorText, Eyebrow, Field, Hero, SmallField, Sheet, layout } from './ui';
import { PartyEditor } from './Parties';

const modeLabel = { Cash: 'cash', Upi: 'upi', Card: 'card', Bank: 'bank' } as const;
const settlementModes = { Customer: ['Cash', 'Upi', 'Card'], Supplier: ['Cash', 'Upi', 'Bank'] } as const;
export const entryLabel: Record<EntryKind, Message> = {
  Sale: 'bill', Purchase: 'purchase', SaleReturn: 'saleReturn', PurchaseReturn: 'purchaseReturn',
  Collection: 'collection', SupplierPayment: 'supplierPayment',
};

export const statementKey = (profile: Profile, partyId: string) => [...partiesKey(profile), 'statement', partyId] as const;

function useLocale() {
  return usePreferences(state => state.language) === 'ta' ? 'ta-IN' : 'en-IN';
}

/**
 * Receive money from a customer or pay a supplier. The amount starts at the full balance (or the bill's balance when
 * opened from a bill) so the common case is one tap on Save. One request id per screen makes a retry safe.
 */
export function SettlementComposer({ profile, branch, party, billId, owed, close, posted }: {
  profile: Profile; branch: Branch; party: { id: string; name: string; kind: Party['kind'] }; billId?: string;
  owed: number; close: () => void; posted: (document: SettlementDocument) => void;
}) {
  const { t, color } = useUi();
  const [requestId] = useState(() => Crypto.randomUUID());
  const customer = party.kind === 'Customer';
  const modes = settlementModes[party.kind];
  const [entered, setEntered] = useState<Partial<Record<PaymentMode, string>>>({ Cash: owed.toFixed(2) });
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();
  const parts = modes.map(mode => ({ mode, units: entered[mode] ? toUnits(entered[mode]!, 2) : 0 }));
  const total = parts.reduce((sum, part) => sum + (part.units ?? 0), 0);
  const owedPaise = Math.round(owed * 100);

  async function save() {
    if (parts.some(part => part.units == null)) return setError(t.invalidAmounts);
    if (!total) return setError(t.enterAmount);
    if (total > owedPaise) return setError(`${t.moreThanOwed} ${money(owed)}`);
    setError(undefined);
    setBusy(true);
    try {
      const document = await api<SettlementDocument>(`/branches/${branch.id}/settlements`, {
        method: 'POST',
        body: JSON.stringify({
          clientRequestId: requestId, partyId: party.id, billId: billId ?? null, note: note.trim() || null,
          payments: parts.filter(part => part.units).map(part => ({ mode: part.mode, amount: asNumber(part.units!, 2) })),
        }),
      });
      await afterPosting(profile, branch.id);
      posted(document);
    } catch (failure) {
      setError(t[errorMessage(failure)]);
    } finally {
      setBusy(false);
    }
  }

  return <Sheet title={customer ? t.receivePayment : t.paySupplier} onClose={() => { if (!busy) close(); }}>
    <Hero art={false}>
      <Eyebrow tone={color.bannerMuted}>{party.name}</Eyebrow>
      <Text style={{ color: color.onBanner, fontSize: 32, fontWeight: '800' }}>{money(total / 100)}</Text>
      <Text style={{ color: color.bannerMuted, fontSize: 13.5 }}>
        {customer ? t.receivable : t.payable} {money(owed)}
      </Text>
    </Hero>
    <Card>
      <Eyebrow>{customer ? t.howReceived : t.howPaid}</Eyebrow>
      <View style={[layout.row, { flexWrap: 'wrap', gap: 8 }]}>
        {modes.map(mode => <Button key={mode} compact quiet label={`${t.full} ${t[modeLabel[mode]]}`}
          action={() => setEntered({ [mode]: owed.toFixed(2) })} />)}
      </View>
      <View style={[layout.row, { alignItems: 'flex-start' }]}>
        {modes.map(mode => <SmallField key={mode} label={t[modeLabel[mode]]} value={entered[mode] ?? ''}
          change={text => setEntered({ ...entered, [mode]: text })} />)}
      </View>
      <Amount label={t.leftAfter} value={money(Math.max(owedPaise - total, 0) / 100)} />
      <Field label={t.noteOptional} maxLength={300} value={note} onChangeText={setNote} />
    </Card>
    {error ? <ErrorText>{error}</ErrorText> : null}
    <Button label={`${t.save} · ${money(total / 100)}`} action={() => void save()} busy={busy} />
  </Sheet>;
}

/** A receipt for a collection or supplier payment, with the bills it cleared and a PDF to share. */
export function SettlementDetail({ profile, branch, document, close }: {
  profile: Profile; branch: Branch; document: SettlementDocument; close: () => void;
}) {
  const { t, color } = useUi();
  const locale = useLocale();
  const customer = document.kind === 'Customer';
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);
  const time = new Intl.DateTimeFormat(locale, { dateStyle: 'medium', timeStyle: 'short', timeZone: profile.timeZone })
    .format(new Date(document.createdAt));
  async function share() {
    setBusy(true);
    setFailed(false);
    try {
      await sharePdf(receiptHtml(document, profile.organizationName, branch, t, profile.timeZone, locale),
        document.number, t.shareReceipt);
    } catch {
      setFailed(true);
    } finally {
      setBusy(false);
    }
  }
  return <Sheet title={document.number} onClose={close}>
    <Hero art={false}>
      <Eyebrow tone={color.bannerMuted}>{customer ? t.receivedFrom : t.paidTo} {document.partyName}</Eyebrow>
      <Text style={{ color: color.onBanner, fontSize: 34, fontWeight: '800' }}>{money(document.amount)}</Text>
      <Text style={{ color: color.bannerMuted, fontSize: 13 }}>{time} · {document.createdBy}</Text>
    </Hero>
    <Card>
      {document.payments.map(payment => <Amount key={payment.mode} label={t[modeLabel[payment.mode]]}
        value={money(payment.amount)} />)}
      <Divider />
      <Eyebrow>{t.clearedBills}</Eyebrow>
      {document.allocations.map(a => <Amount key={a.billId} label={a.billNumber} value={money(a.amount)} />)}
      <Divider />
      <Amount label={customer ? t.receivable : t.payable} value={money(document.balanceAfter)} strong />
      {document.note ? <Body>{document.note}</Body> : null}
    </Card>
    <Button tone="sage" label={t.shareReceipt} busy={busy} action={() => void share()}
      icon={<Share2 color={color.onSage} size={19} />} />
    {failed ? <ErrorText>{t.shareFailed}</ErrorText> : null}
  </Sheet>;
}

/** A customer's or supplier's account: what is owed, one-tap collect or pay, and every bill, return and payment. */
export function PartyAccount({ profile, party, close }: { profile: Profile; party: Party; close: () => void }) {
  const { t, color } = useUi();
  const locale = useLocale();
  const branch = useWorkingBranch(profile);
  const [dialog, setDialog] = useState<'settle' | 'edit'>();
  const [receipt, setReceipt] = useState<SettlementDocument>();
  const [sharing, setSharing] = useState(false);
  const [failed, setFailed] = useState(false);
  const query = useQuery({
    queryKey: statementKey(profile, party.id),
    queryFn: ({ signal }) => api<PartyStatement>(`/parties/${party.id}/statement`, { signal }),
  });
  const current = query.data?.party ?? party;
  const customer = party.kind === 'Customer';
  const day = new Intl.DateTimeFormat(locale, { dateStyle: 'medium', timeZone: profile.timeZone });
  async function share() {
    if (!query.data) return;
    setSharing(true);
    setFailed(false);
    try {
      await sharePdf(statementHtml(query.data, profile.organizationName, t, profile.timeZone, locale),
        `${current.name} ${t.statement}`, t.shareStatement);
    } catch {
      setFailed(true);
    } finally {
      setSharing(false);
    }
  }
  return <Sheet title={current.name} onClose={close}>
    <Hero>
      <View style={{ gap: 6, paddingRight: 96, minHeight: 92 }}>
        <Eyebrow tone={color.bannerMuted}>{customer ? t.receivable : t.payable}</Eyebrow>
        <Text style={{ color: color.onBanner, fontSize: 32, fontWeight: '800' }}>{money(current.balance)}</Text>
        <Text style={{ color: color.bannerMuted, fontSize: 13.5 }}>
          {[current.phone, current.active ? null : t.inactive].filter(Boolean).join(' · ') || (customer ? t.customer : t.supplier)}
        </Text>
      </View>
    </Hero>
    {current.balance > 0 && branch ? <Button label={customer ? t.receivePayment : t.paySupplier}
      action={() => setDialog('settle')} icon={<HandCoins color={color.onPrimary} size={20} />} /> : null}
    {current.balance > 0 && !branch ? <Card><Body>{t.chooseBranchFirst}</Body></Card> : null}
    <View style={[layout.row, { gap: 10 }]}>
      <View style={layout.fill}>
        <Button quiet compact label={t.shareStatement} busy={sharing} action={() => void share()}
          icon={<Share2 color={color.primary} size={18} />} />
      </View>
      {profile.role !== 'Staff' ? <View style={layout.fill}>
        <Button quiet compact label={t.editDetails} action={() => setDialog('edit')}
          icon={<Pencil color={color.primary} size={18} />} />
      </View> : null}
    </View>
    {failed ? <ErrorText>{t.shareFailed}</ErrorText> : null}
    {query.isError ? <Card>
      <ErrorText>{t[errorMessage(query.error)]}</ErrorText>
      <Button quiet label={t.retry} action={() => void query.refetch()} />
    </Card> : null}
    {query.isPending ? <Body>{t.loading}</Body> : null}
    {query.data && !query.data.entries.length ? <Card><Body>{t.noEntries}</Body></Card> : null}
    {query.data?.entries.length ? <Card style={{ paddingVertical: 6, gap: 0 }}>
      {query.data.entries.map((entry, index) => {
        const Icon = entry.kind === 'Collection' || entry.kind === 'SupplierPayment' ? ArrowDownLeft
          : entry.kind.endsWith('Return') ? Undo2 : ArrowUpRight;
        return <View key={entry.id}>
          {index ? <Divider /> : null}
          <View style={[layout.row, { minHeight: 60 }]}>
            <View style={[layout.center, { width: 42, height: 42, borderRadius: 21, backgroundColor: color.soft }]}>
              <Icon size={19} color={color.primary} />
            </View>
            <View style={layout.fill}>
              <Text style={{ color: color.text, fontWeight: '700', fontSize: 15 }}>
                {t[entryLabel[entry.kind]]} · {entry.number}
              </Text>
              <Text style={{ color: color.muted, fontSize: 12.5 }}>
                {day.format(new Date(entry.createdAt))} · {t.total} {money(entry.total)}
              </Text>
            </View>
            <View style={{ alignItems: 'flex-end' }}>
              <Text style={{ color: entry.change > 0 ? color.warning : color.text, fontWeight: '800', fontSize: 15 }}>
                {entry.change > 0 ? '+' : entry.change < 0 ? '−' : ''}{money(Math.abs(entry.change))}
              </Text>
              <Text style={{ color: color.muted, fontSize: 12 }}>{t.balanceAfter} {money(entry.balanceAfter)}</Text>
            </View>
          </View>
        </View>;
      })}
    </Card> : null}
    {dialog === 'settle' && branch ? <SettlementComposer profile={profile} branch={branch} party={current}
      owed={current.balance} close={() => setDialog(undefined)}
      posted={document => { setDialog(undefined); setReceipt(document); }} /> : null}
    {dialog === 'edit' ? <PartyEditor profile={profile} kind={party.kind} party={current}
      close={() => setDialog(undefined)} /> : null}
    {receipt && branch ? <SettlementDetail profile={profile} branch={branch} document={receipt}
      close={() => setReceipt(undefined)} /> : null}
  </Sheet>;
}
