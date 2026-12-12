import { useMemo, useState } from 'react';
import { Pressable, Text, View } from 'react-native';
import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import * as Crypto from 'expo-crypto';
import ArrowLeftRight from 'lucide-react-native/icons/arrow-left-right';
import Plus from 'lucide-react-native/icons/plus';
import Trash2 from 'lucide-react-native/icons/trash-2';
import { ApiError, api, Branch, errorMessage, Profile, queryClient } from './api';
import { ProductPicker } from './Billing';
import { BranchSelector, useWorkingBranch } from './Branches';
import type { Message } from './localization';
import { usePreferences, useUi } from './preferences';
import { asNumber, fromUnits, money, quantity, StockItem, toUnits, Unit, unitShort } from './trade';
import {
  Amount, Body, Button, Card, Divider, ErrorText, Eyebrow, Field, Hero, IconButton, Segmented, Sheet, SmallField,
  layout,
} from './ui';

type Status = 'Requested' | 'Dispatched' | 'Received' | 'Cancelled';
type TransferLine = { lineNumber: number; productId: string; productCode: string; productName: string; unit: Unit;
  requested: number; dispatched: number | null; received: number | null; cost: number | null; shortage: number | null };
export type TransferDocument = { id: string; number: string; status: Status; fromBranchId: string; fromBranch: string;
  toBranchId: string; toBranch: string; note: string | null; receiptNote: string | null; requestedBy: string;
  requestedAt: string; dispatchedBy: string | null; dispatchedAt: string | null; receivedBy: string | null;
  receivedAt: string | null; value: number | null; shortageValue: number | null; lines: TransferLine[] };
type TransferSummary = { id: string; number: string; status: Status; fromBranchId: string; fromBranch: string;
  toBranchId: string; toBranch: string; items: number; value: number | null; requestedAt: string };
type TransferPage = { items: TransferSummary[]; nextBefore: string | null };
type BranchName = { id: string; code: string; name: string };

const statusLabel: Record<Status, Message> = {
  Requested: 'statusRequested', Dispatched: 'statusDispatched', Received: 'statusReceived', Cancelled: 'statusCancelled',
};
const transfersKey = (profile: Profile) => ['transfers', profile.organizationId] as const;

/** Refreshes transfers and both branches' stock after a step. */
async function afterTransfer(profile: Profile) {
  await Promise.all([
    queryClient.invalidateQueries({ queryKey: transfersKey(profile) }),
    queryClient.invalidateQueries({ queryKey: ['trade', profile.organizationId] }),
  ]);
}

function StatusChip({ status }: { status: Status }) {
  const { t, color } = useUi();
  const tone = status === 'Dispatched' ? color.warning : status === 'Received' ? color.primary : color.muted;
  return <View style={{ paddingHorizontal: 10, paddingVertical: 4, borderRadius: 999, borderWidth: 1, borderColor: tone }}>
    <Text style={{ color: tone, fontSize: 12, fontWeight: '800' }}>{t[statusLabel[status]]}</Text>
  </View>;
}

type Draft = { item: StockItem; quantity: string };

/**
 * New transfer from the working branch. "Send" takes the goods out now (owners and managers); "Ask" requests stock
 * from another branch, which that branch sends when it is ready.
 */
function TransferComposer({ profile, branch, close, posted }: {
  profile: Profile; branch: Branch; close: () => void; posted: (document: TransferDocument) => void;
}) {
  const { t, color } = useUi();
  const [requestId] = useState(() => Crypto.randomUUID());
  const manager = profile.role !== 'Staff';
  const [mode, setMode] = useState<'send' | 'ask'>(manager ? 'send' : 'ask');
  const [other, setOther] = useState<BranchName>();
  const [lines, setLines] = useState<Draft[]>([]);
  const [picking, setPicking] = useState(false);
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();
  const branches = useQuery({
    queryKey: [...transfersKey(profile), 'branches'],
    queryFn: ({ signal }) => api<BranchName[]>('/transfers/branches', { signal }),
  });
  const others = branches.data?.filter(candidate => candidate.id !== branch.id) ?? [];
  const sending = mode === 'send';
  const parsed = lines.map(line => {
    const q = toUnits(line.quantity, 3);
    return { line, q, valid: q != null && q > 0 && (!sending || fromUnits(q, 3) <= line.item.quantity) };
  });
  async function save() {
    if (!other) return setError(t.chooseOtherBranch);
    if (!lines.length) return setError(t.addItemsFirst);
    if (parsed.some(line => !line.valid)) return setError(sending ? t.invalidWastage : t.invalidLines);
    setError(undefined);
    setBusy(true);
    try {
      const document = await api<TransferDocument>('/transfers', { method: 'POST', body: JSON.stringify({
        clientRequestId: requestId, fromBranchId: sending ? branch.id : other.id, toBranchId: sending ? other.id : branch.id,
        note: note.trim() || null, dispatchNow: sending,
        lines: parsed.map(({ line, q }) => ({ productId: line.item.productId, quantity: asNumber(q!, 3) })),
      }) });
      await afterTransfer(profile);
      posted(document);
    } catch (failure) {
      setError(failure instanceof ApiError && failure.status === 409 ? t.notEnoughStock : t[errorMessage(failure)]);
    } finally {
      setBusy(false);
    }
  }
  return <Sheet title={t.newTransfer} onClose={() => { if (!busy) close(); }}>
    {manager ? <Segmented label={t.newTransfer} value={mode} change={value => { setMode(value); setLines([]); }}
      options={[{ value: 'send', label: t.sendStock }, { value: 'ask', label: t.askForStock }]} /> : null}
    <Body>{sending ? `${t.from} ${branch.name}` : `${t.to} ${branch.name}`}</Body>
    <Card>
      <Eyebrow>{sending ? t.sendTo : t.askFrom}</Eyebrow>
      {branches.isPending ? <Body>{t.loading}</Body> : null}
      {branches.isSuccess && !others.length ? <Body>{t.noOtherBranch}</Body> : null}
      <View style={[layout.row, { flexWrap: 'wrap', gap: 8 }]}>
        {others.map(candidate => {
          const selected = other?.id === candidate.id;
          return <Pressable key={candidate.id} accessibilityRole="radio" accessibilityState={{ selected }}
            onPress={() => setOther(candidate)} style={{ minHeight: 44, paddingHorizontal: 16, justifyContent: 'center',
              borderRadius: 999, borderWidth: 1, borderColor: color.border,
              backgroundColor: selected ? color.primary : color.soft }}>
            <Text style={{ color: selected ? color.onPrimary : color.text, fontWeight: '700' }}>{candidate.name}</Text>
          </Pressable>;
        })}
      </View>
    </Card>
    {parsed.map(({ line, valid }) => <Card key={line.item.productId} style={{ gap: 10 }}>
      <View style={layout.between}>
        <View style={layout.fill}>
          <Text style={{ color: color.text, fontSize: 16, fontWeight: '800' }}>{line.item.name}</Text>
          {sending ? <Text style={{ color: color.muted, fontSize: 12.5 }}>
            {t.inStock} {quantity(line.item.quantity, line.item.unit)}
          </Text> : null}
        </View>
        <IconButton label={t.remove}
          action={() => setLines(current => current.filter(entry => entry.item.productId !== line.item.productId))}>
          <Trash2 size={18} color={color.error} />
        </IconButton>
      </View>
      <SmallField label={t.quantity} value={line.quantity} suffix={unitShort[line.item.unit]} error={!valid}
        change={text => setLines(current => current.map(entry =>
          entry.item.productId === line.item.productId ? { ...entry, quantity: text } : entry))} />
    </Card>)}
    <Button quiet label={t.addItem} action={() => setPicking(true)} icon={<Plus color={color.primary} size={20} />} />
    <Field label={t.noteOptional} maxLength={300} value={note} onChangeText={setNote} />
    {error ? <ErrorText>{error}</ErrorText> : null}
    <Button label={sending ? t.sendNow : t.sendRequest} action={() => void save()} busy={busy} />
    {picking ? <ProductPicker profile={profile} branchId={branch.id} kind={sending ? 'sale' : 'purchase'}
      close={() => setPicking(false)} pick={item => {
        setPicking(false);
        if (!lines.some(line => line.item.productId === item.productId)) setLines(current => [...current, { item, quantity: '' }]);
      }} /> : null}
  </Sheet>;
}

/** One transfer with the step the working branch can take next: send, receive or cancel. */
export function TransferDetail({ profile, branch, id, initial, close }: {
  profile: Profile; branch: Branch; id: string; initial?: TransferDocument; close: () => void;
}) {
  const { t, color } = useUi();
  const language = usePreferences(state => state.language);
  const query = useQuery({
    queryKey: [...transfersKey(profile), 'detail', id],
    queryFn: ({ signal }) => api<TransferDocument>(`/transfers/${id}`, { signal }),
    initialData: initial,
  });
  const transfer = query.data;
  const [entered, setEntered] = useState<Record<number, string>>({});
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();
  const time = new Intl.DateTimeFormat(language === 'ta' ? 'ta-IN' : 'en-IN', {
    dateStyle: 'medium', timeStyle: 'short', timeZone: profile.timeZone,
  });
  if (!transfer) return <Sheet title={t.transfer} onClose={close}>
    {query.isError ? <ErrorText>{t[errorMessage(query.error)]}</ErrorText> : <Body>{t.loading}</Body>}
  </Sheet>;
  const source = transfer.fromBranchId === branch.id;
  const canSend = source && transfer.status === 'Requested' && profile.role !== 'Staff';
  const canReceive = !source && transfer.status === 'Dispatched';
  const canCancel = transfer.status === 'Requested';
  const defaultFor = (line: TransferLine) => String(canSend ? line.requested : line.dispatched ?? 0);
  const text = (line: TransferLine) => entered[line.lineNumber] ?? defaultFor(line);
  async function step(action: 'dispatch' | 'receive' | 'cancel') {
    const lines = transfer!.lines.map(line => ({ line, q: toUnits(text(line), 3) }));
    if (action !== 'cancel' && lines.some(({ line, q }) => q == null
      || (action === 'receive' && fromUnits(q, 3) > (line.dispatched ?? 0)))) return setError(t.invalidTransferLines);
    setError(undefined);
    setBusy(true);
    try {
      const body = action === 'cancel' ? {} : {
        note: note.trim() || null, lines: lines.map(({ line, q }) => ({ lineNumber: line.lineNumber, quantity: asNumber(q!, 3) })),
      };
      await api<TransferDocument>(`/transfers/${transfer!.id}/${action}`, { method: 'POST', body: JSON.stringify(body) });
      await afterTransfer(profile);
      setEntered({});
    } catch (failure) {
      setError(failure instanceof ApiError && failure.status === 409 ? t.transferConflict : t[errorMessage(failure)]);
    } finally {
      setBusy(false);
    }
  }
  return <Sheet title={transfer.number} onClose={() => { if (!busy) close(); }}>
    <Hero art={false}>
      <Eyebrow tone={color.bannerMuted}>{t[statusLabel[transfer.status]]}</Eyebrow>
      <Text style={{ color: color.onBanner, fontSize: 24, fontWeight: '800' }}>
        {transfer.fromBranch} → {transfer.toBranch}
      </Text>
      <Text style={{ color: color.bannerMuted, fontSize: 13 }}>
        {t.askedBy} {transfer.requestedBy} · {time.format(new Date(transfer.requestedAt))}
      </Text>
    </Hero>
    <Card>
      {transfer.lines.map((line, index) => <View key={line.lineNumber} style={{ gap: 6 }}>
        {index ? <Divider /> : null}
        <Text style={{ color: color.text, fontWeight: '800', fontSize: 15 }}>{line.productName}</Text>
        <Text style={{ color: color.muted, fontSize: 13 }}>
          {[`${t.asked} ${quantity(line.requested, line.unit)}`,
            line.dispatched != null ? `${t.sent} ${quantity(line.dispatched, line.unit)}` : null,
            line.received != null ? `${t.receivedQty} ${quantity(line.received, line.unit)}` : null,
            line.shortage ? `${t.shortage} ${quantity(line.shortage, line.unit)}` : null].filter(Boolean).join(' · ')}
        </Text>
        {canSend || canReceive ? <SmallField label={canSend ? t.sendQuantity : t.receivedQuantity}
          value={text(line)} suffix={unitShort[line.unit]}
          change={value => setEntered(current => ({ ...current, [line.lineNumber]: value }))} /> : null}
      </View>)}
      {transfer.value != null ? <>
        <Divider />
        <Amount label={t.stockValue} value={money(transfer.value)} />
        {transfer.shortageValue ? <Amount label={t.shortageValue} value={money(transfer.shortageValue)} /> : null}
      </> : null}
      {transfer.note ? <Body>{transfer.note}</Body> : null}
      {transfer.receiptNote ? <Body>{transfer.receiptNote}</Body> : null}
    </Card>
    {transfer.dispatchedBy ? <Body>{t.sentBy} {transfer.dispatchedBy} · {time.format(new Date(transfer.dispatchedAt!))}</Body> : null}
    {transfer.receivedBy ? <Body>{t.receivedBy} {transfer.receivedBy} · {time.format(new Date(transfer.receivedAt!))}</Body> : null}
    {canReceive ? <Field label={t.noteOptional} maxLength={300} value={note} onChangeText={setNote} /> : null}
    {error ? <ErrorText>{error}</ErrorText> : null}
    {canSend ? <Button label={t.sendNow} action={() => void step('dispatch')} busy={busy} /> : null}
    {canReceive ? <Button label={t.confirmReceipt} action={() => void step('receive')} busy={busy} /> : null}
    {source && transfer.status === 'Requested' && profile.role === 'Staff' ? <Card><Body>{t.managerSends}</Body></Card> : null}
    {canCancel ? <Button quiet label={t.cancelRequest} action={() => void step('cancel')} busy={busy} /> : null}
  </Sheet>;
}

/** Transfers into and out of the working branch, with what is waiting to be sent or received first. */
export function Transfers({ profile, close }: { profile: Profile; close: () => void }) {
  const { t, color } = useUi();
  const branch = useWorkingBranch(profile);
  const [filter, setFilter] = useState<'open' | 'all'>('open');
  const [composer, setComposer] = useState(0);
  const [open, setOpen] = useState<{ id: string; initial?: TransferDocument }>();
  const list = useInfiniteQuery({
    queryKey: [...transfersKey(profile), branch?.id ?? '', filter],
    initialPageParam: null as string | null,
    queryFn: ({ pageParam, signal }) => {
      const params = new URLSearchParams();
      if (filter === 'open') params.set('open', 'true');
      if (pageParam) params.set('before', pageParam);
      return api<TransferPage>(`/branches/${branch!.id}/transfers?${params.toString()}`, { signal });
    },
    getNextPageParam: page => page.nextBefore,
    enabled: !!branch,
  });
  const items = useMemo(() => list.data?.pages.flatMap(page => page.items) ?? [], [list.data]);
  return <Sheet title={t.transfers} onClose={close}>
    {!branch ? <>
      <BranchSelector profile={profile} />
      <Card><Body>{t.chooseBranchFirst}</Body></Card>
    </> : <>
      <Eyebrow>{branch.name}</Eyebrow>
      <Button label={t.newTransfer} action={() => setComposer(value => value + 1)}
        icon={<Plus color={color.onPrimary} size={20} />} />
      <Segmented label={t.transfers} value={filter} change={setFilter}
        options={[{ value: 'open', label: t.waiting }, { value: 'all', label: t.all }]} />
      {list.isError ? <Card>
        <ErrorText>{t[errorMessage(list.error)]}</ErrorText>
        <Button quiet label={t.retry} action={() => void list.refetch()} />
      </Card> : null}
      {list.isSuccess && !items.length ? <Card><Body>{filter === 'open' ? t.noOpenTransfers : t.noTransfers}</Body></Card> : null}
      {items.length ? <Card style={{ paddingVertical: 6, gap: 0 }}>
        {items.map((entry, index) => {
          const outgoing = entry.fromBranchId === branch.id;
          return <View key={entry.id}>
            {index ? <Divider /> : null}
            <Pressable accessibilityRole="button" onPress={() => setOpen({ id: entry.id })}
              style={({ pressed }) => [layout.row, { minHeight: 64, opacity: pressed ? 0.7 : 1 }]}>
              <View style={[layout.center, { width: 42, height: 42, borderRadius: 21, backgroundColor: color.soft }]}>
                <ArrowLeftRight size={19} color={color.primary} />
              </View>
              <View style={layout.fill}>
                <Text style={{ color: color.text, fontWeight: '700', fontSize: 15 }}>
                  {outgoing ? `${t.to} ${entry.toBranch}` : `${t.from} ${entry.fromBranch}`}
                </Text>
                <Text style={{ color: color.muted, fontSize: 12.5 }}>
                  {entry.number} · {entry.items} {t.items}{entry.value != null ? ` · ${money(entry.value)}` : ''}
                </Text>
              </View>
              <StatusChip status={entry.status} />
            </Pressable>
          </View>;
        })}
      </Card> : null}
      {list.hasNextPage ? <Button quiet label={t.showMore} busy={list.isFetchingNextPage}
        action={() => void list.fetchNextPage()} /> : null}
      {composer ? <TransferComposer key={composer} profile={profile} branch={branch} close={() => setComposer(0)}
        posted={document => { setComposer(0); setOpen({ id: document.id, initial: document }); }} /> : null}
      {open ? <TransferDetail profile={profile} branch={branch} id={open.id} initial={open.initial}
        close={() => setOpen(undefined)} /> : null}
    </>}
  </Sheet>;
}
