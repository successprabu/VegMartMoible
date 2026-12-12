import { useEffect, useMemo, useState } from 'react';
import { FlatList, Pressable, Text, TextInput, View } from 'react-native';
import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import * as Crypto from 'expo-crypto';
import HandCoins from 'lucide-react-native/icons/hand-coins';
import Plus from 'lucide-react-native/icons/plus';
import ReceiptText from 'lucide-react-native/icons/receipt-text';
import ShoppingBasket from 'lucide-react-native/icons/shopping-basket';
import Trash2 from 'lucide-react-native/icons/trash-2';
import Undo2 from 'lucide-react-native/icons/undo-2';
import UserRound from 'lucide-react-native/icons/user-round';
import { ApiError, api, Branch, errorMessage, Profile } from './api';
import { BranchSelector, useWorkingBranch } from './Branches';
import { isOffline, markOnline, QueuedBill, queueBill, useQueued } from './offline';
import { WaitingBills } from './OfflineBills';
import { usePreferences, useUi } from './preferences';
import { Parties } from './Parties';
import { ReturnComposer, ReturnDetail, ShareButton } from './Returns';
import { SettlementComposer, SettlementDetail } from './PartyAccount';
import {
  afterPosting, asNumber, fromUnits, linePaise, money, Party, PaymentMode, quantity, ReturnDocument, ReturnPage,
  SettlementDocument, StockItem, StockPage, toUnits, TradeDocument, TradeKind, TradePage, tradeKey, Unit, unitShort,
  useToday,
} from './trade';
import {
  Amount, Body, Button, Card, Divider, ErrorText, Eyebrow, Field, Heading, Hero, IconButton, Row, Screen, Segmented,
  Sheet, SmallField, ThemeToggle, layout, radius,
} from './ui';

/** The quantities a vegetable shop sells most, as quick-tap chips under the quantity field. */
const quantityChips: Record<Unit, string[]> = {
  Kilogram: ['0.25', '0.5', '1', '2', '5'], Gram: ['100', '250', '500', '1000'],
  Piece: ['1', '2', '5', '10'], Bunch: ['1', '2', '5'], Bag: ['1', '2', '5'], Box: ['1', '2', '5'],
};

type Line = { key: string; item: StockItem; quantity: string; rate: string; discount: string };
type PriceList = 'retail' | 'wholesale';
const modes: Record<TradeKind, PaymentMode[]> = { sale: ['Cash', 'Upi', 'Card'], purchase: ['Cash', 'Upi', 'Bank'] };
const modeLabel = { Cash: 'cash', Upi: 'upi', Card: 'card', Bank: 'bank' } as const;

function priceText(value: number | null) {
  return value == null ? '' : value.toFixed(2);
}

function useDebounced(input: string) {
  const [value, setValue] = useState('');
  useEffect(() => {
    const timer = setTimeout(() => setValue(input.trim()), 250);
    return () => clearTimeout(timer);
  }, [input]);
  return value;
}

/**
 * Every product of a branch with its stock, kept on the phone for billing without a connection. Loaded in the
 * background when the Sales or Purchase tab opens.
 */
export function useBranchStock(profile: Profile, branchId: string | undefined, inStock: boolean) {
  return useQuery({
    queryKey: [...tradeKey(profile, branchId ?? ''), 'stock-all', inStock],
    staleTime: 5 * 60_000,
    enabled: !!branchId,
    queryFn: async ({ signal }) => {
      const items: StockItem[] = [];
      let after: string | null = null;
      for (let page = 0; page < 40; page++) {
        const params = new URLSearchParams();
        if (inStock) params.set('inStock', 'true');
        if (after) params.set('after', after);
        const result: StockPage = await api<StockPage>(`/branches/${branchId}/stock?${params.toString()}`, { signal });
        items.push(...result.items);
        after = result.nextAfter;
        if (!after) break;
      }
      return items;
    },
  });
}

/** Stock as the phone sees it: what the server last said, less sales and plus purchases still waiting to be sent. */
function withQueued(items: StockItem[], queued: QueuedBill[]) {
  return items.map(item => {
    const change = queued.reduce((sum, bill) => sum + bill.lines.filter(line => line.productId === item.productId)
      .reduce((total, line) => total + (bill.kind === 'sale' ? -line.quantity : line.quantity), 0), 0);
    return change ? { ...item, quantity: Math.round((item.quantity + change) * 1000) / 1000 } : item;
  });
}

/** Product search over branch stock. Sales list only products in stock, with the quantity available. */
export function ProductPicker({ profile, branchId, kind, close, pick }: {
  profile: Profile; branchId: string; kind: TradeKind; close: () => void; pick: (item: StockItem) => void;
}) {
  const { t, color } = useUi();
  const [input, setInput] = useState('');
  const search = useDebounced(input);
  const queued = useQueued(profile, branchId);
  const saved = useBranchStock(profile, branchId, kind === 'sale');
  const query = useInfiniteQuery({
    queryKey: [...tradeKey(profile, branchId), 'stock', search, kind === 'sale'],
    initialPageParam: null as string | null,
    queryFn: ({ pageParam, signal }) => {
      const params = new URLSearchParams();
      if (search) params.set('search', search);
      if (kind === 'sale') params.set('inStock', 'true');
      if (pageParam) params.set('after', pageParam);
      return api<StockPage>(`/branches/${branchId}/stock?${params.toString()}`, { signal });
    },
    getNextPageParam: page => page.nextAfter,
  });
  const offline = query.isError && isOffline(query.error) && !!saved.data;
  const items = useMemo(() => {
    if (!offline) return query.data ? withQueued(query.data.pages.flatMap(page => page.items), queued) : undefined;
    const term = search.toLocaleLowerCase();
    return withQueued(saved.data!.filter(item => !term || item.name.toLocaleLowerCase().includes(term)
      || item.code.toLocaleLowerCase().includes(term)), queued);
  }, [offline, query.data, saved.data, search, queued]);
  const shown = kind === 'sale' ? items?.filter(item => item.quantity > 0) : items;
  return <Sheet title={t.addItem} onClose={close} scroll={false}>
    <FlatList data={shown} keyExtractor={item => item.productId}
      keyboardShouldPersistTaps="handled" contentContainerStyle={layout.content}
      onEndReached={() => { if (query.hasNextPage && !query.isFetchingNextPage) void query.fetchNextPage(); }}
      ListHeaderComponent={<View style={{ gap: 12 }}>
        <Field label={t.searchProducts} maxLength={80} value={input} onChangeText={setInput} autoFocus
          placeholder={t.searchProductsHint} />
        {offline ? <Text style={{ color: color.warning, fontSize: 13.5, fontWeight: '700' }}>{t.offlineProducts}</Text>
          : query.isError ? <Card>
          <ErrorText>{t[errorMessage(query.error)]}</ErrorText>
          <Button quiet label={t.retry} action={() => void query.refetch()} />
        </Card> : null}
      </View>}
      ListEmptyComponent={query.isPending ? <Body>{t.loading}</Body> :
        query.isSuccess || offline ? <Body>{kind === 'sale' ? t.nothingInStock : t.noProducts}</Body> : undefined}
      renderItem={({ item }) => <Card>
        <Row label={item.name} action={() => pick(item)}
          value={[item.code.toLocaleUpperCase() === item.name.toLocaleUpperCase() ? null : item.code,
            `${t.inStock} ${quantity(item.quantity, item.unit)}`,
            item.retailPrice != null ? `${money(item.retailPrice)}/${unitShort[item.unit]}` : null].filter(Boolean).join(' · ')} />
      </Card>} />
  </Sheet>;
}

function shortageMessage(error: unknown, lines: Line[]) {
  if (!(error instanceof ApiError) || error.status !== 409) return null;
  const shortages = (error.body as { shortages?: { productId: string; available: number }[] } | undefined)?.shortages;
  if (!shortages?.length) return null;
  return shortages.map(shortage => {
    const item = lines.find(line => line.item.productId === shortage.productId)?.item;
    return item ? `${item.name}: ${quantity(shortage.available, item.unit)}` : null;
  }).filter(Boolean).join('\n');
}

/** New sale or purchase. One request id per bill makes a retry after a dropped connection safe. */
function BillComposer({ profile, branch, kind, close, posted, queued }: {
  profile: Profile; branch: Branch; kind: TradeKind; close: () => void; posted: (bill: TradeDocument) => void;
  queued: () => void;
}) {
  const { t, color } = useUi();
  const [requestId] = useState(() => Crypto.randomUUID());
  const [lines, setLines] = useState<Line[]>([]);
  const [party, setParty] = useState<Party | null>(null);
  const [prices, setPrices] = useState<PriceList>('retail');
  const [payments, setPayments] = useState<Partial<Record<PaymentMode, string>>>();
  const [transport, setTransport] = useState('');
  const [dialog, setDialog] = useState<'product' | 'party'>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();
  const sale = kind === 'sale';

  const parsed = lines.map(line => {
    const q = toUnits(line.quantity, 3);
    const r = toUnits(line.rate, 2);
    const d = line.discount ? toUnits(line.discount, 2) : 0;
    const valid = q != null && q > 0 && r != null && d != null && d <= linePaise(q, r)
      && (!sale || fromUnits(q, 3) <= line.item.quantity);
    return { line, q, r, d, valid, paise: valid ? linePaise(q!, r!, d!) : 0 };
  });
  const total = parsed.reduce((sum, line) => sum + line.paise, 0);
  // Until a payment is typed, the bill is treated as paid in full in cash.
  const entered = payments ?? { Cash: (total / 100).toFixed(2) };
  const paidParts = modes[kind].map(mode => ({ mode, units: entered[mode] ? toUnits(entered[mode]!, 2) : 0 }));
  const paid = paidParts.reduce((sum, part) => sum + (part.units ?? 0), 0);
  const balance = total - paid;
  const transportPaise = transport ? toUnits(transport, 2) : 0;

  function add(item: StockItem) {
    setDialog(undefined);
    if (lines.some(line => line.item.productId === item.productId)) return;
    const price = sale ? (prices === 'retail' ? item.retailPrice : item.wholesalePrice ?? item.retailPrice) : null;
    setLines(current => [...current, { key: item.productId, item, quantity: '1', rate: priceText(price), discount: '' }]);
  }
  const update = (key: string, change: Partial<Line>) =>
    setLines(current => current.map(line => line.key === key ? { ...line, ...change } : line));

  async function save() {
    if (!lines.length) return setError(t.addItemsFirst);
    if (parsed.some(line => !line.valid)) return setError(sale ? t.invalidSaleLines : t.invalidLines);
    if (paidParts.some(part => part.units == null) || transportPaise == null) return setError(t.invalidAmounts);
    if (balance < 0) return setError(t.overpaid);
    if (balance > 0 && !party) return setError(sale ? t.creditNeedsCustomer : t.creditNeedsSupplier);
    setError(undefined);
    setBusy(true);
    const body = {
        clientRequestId: requestId,
        lines: parsed.map(({ line, q, r, d }) => ({ productId: line.item.productId, quantity: asNumber(q!, 3),
          rate: asNumber(r!, 2), discount: asNumber(d!, 2) })),
        payments: paidParts.filter(part => part.units).map(part => ({ mode: part.mode, amount: asNumber(part.units!, 2) })),
        ...(sale ? { customerId: party?.id ?? null } : { supplierId: party?.id ?? null,
          transportCharges: asNumber(transportPaise, 2) }),
      };
    try {
      const bill = await api<TradeDocument>(`/branches/${branch.id}/${sale ? 'sales' : 'purchases'}`,
        { method: 'POST', body: JSON.stringify(body) });
      markOnline();
      await afterPosting(profile, branch.id);
      posted(bill);
    } catch (failure) {
      if (isOffline(failure)) {
        // Kept with the same request id: if the first attempt did reach the server, sending again returns that bill.
        await queueBill({ id: requestId, organizationId: profile.organizationId, userId: profile.id, branchId: branch.id,
          kind, body: { ...body, billedAt: new Date().toISOString() }, total: total / 100, partyName: party?.name ?? null,
          lines: parsed.map(({ line, q }) => ({ productId: line.item.productId, name: line.item.name,
            unit: line.item.unit, quantity: asNumber(q!, 3) })) });
        return queued();
      }
      const shortage = shortageMessage(failure, lines);
      setError(shortage ? `${t.notEnoughStock}\n${shortage}` : t[errorMessage(failure)]);
    } finally {
      setBusy(false);
    }
  }

  return <Sheet title={sale ? t.newSale : t.newPurchase} onClose={() => { if (!busy) close(); }}>
    <Eyebrow>{branch.name}</Eyebrow>
    <Card style={{ paddingVertical: 6 }}>
      <Row label={party?.name ?? (sale ? t.walkIn : t.noSupplier)} value={sale ? t.customer : t.supplier}
        icon={<UserRound color={color.primary} size={20} />} action={() => setDialog('party')} />
    </Card>
    {sale ? <Segmented label={t.priceList} value={prices} change={setPrices}
      options={[{ value: 'retail', label: t.retail }, { value: 'wholesale', label: t.wholesale }]} /> : null}
    {parsed.map(({ line, valid, paise }) => <Card key={line.key} style={{ gap: 10 }}>
      <View style={layout.between}>
        <View style={layout.fill}>
          <Text style={{ color: color.text, fontSize: 16, fontWeight: '800' }}>{line.item.name}</Text>
          {sale ? <Text style={{ color: color.muted, fontSize: 12.5 }}>
            {t.inStock} {quantity(line.item.quantity, line.item.unit)}
          </Text> : null}
        </View>
        <IconButton label={`${t.remove} ${line.item.name}`}
          action={() => setLines(current => current.filter(other => other.key !== line.key))}>
          <Trash2 size={18} color={color.error} />
        </IconButton>
      </View>
      <View style={[layout.row, { alignItems: 'flex-start' }]}>
        <SmallField label={t.quantity} value={line.quantity} suffix={unitShort[line.item.unit]} error={!valid}
          change={text => update(line.key, { quantity: text })} />
        <SmallField label={`${t.rate} ₹`} value={line.rate} error={!valid} placeholder="0.00"
          change={text => update(line.key, { rate: text })} />
        <SmallField label={`${t.discount} ₹`} value={line.discount} placeholder="0.00"
          change={text => update(line.key, { discount: text })} />
      </View>
      <View style={[layout.row, { flexWrap: 'wrap', gap: 6 }]}>
        {quantityChips[line.item.unit].map(value => <Pressable key={value} accessibilityRole="button"
          onPress={() => update(line.key, { quantity: value })}
          style={({ pressed }) => [{ paddingHorizontal: 12, paddingVertical: 6, borderRadius: radius.pill,
            backgroundColor: line.quantity === value ? color.primary : color.soft, opacity: pressed ? 0.7 : 1 }]}>
          <Text style={{ color: line.quantity === value ? color.onPrimary : color.text, fontSize: 13, fontWeight: '700' }}>
            {value} {unitShort[line.item.unit]}
          </Text>
        </Pressable>)}
      </View>
      <Amount label={t.amount} value={valid ? money(paise / 100) : '—'} />
    </Card>)}
    <Button quiet label={t.addItem} action={() => setDialog('product')} icon={<Plus color={color.primary} size={20} />} />
    <Card>
      <Amount label={t.billTotal} value={money(total / 100)} strong />
      <Divider />
      <Eyebrow>{t.payment}</Eyebrow>
      <View style={[layout.row, { flexWrap: 'wrap', gap: 8 }]}>
        {modes[kind].map(mode => <Button key={mode} compact quiet label={`${t.full} ${t[modeLabel[mode]]}`}
          action={() => setPayments({ [mode]: (total / 100).toFixed(2) })} />)}
        <Button compact quiet label={t.credit} action={() => setPayments({})} />
      </View>
      <View style={[layout.row, { alignItems: 'flex-start' }]}>
        {modes[kind].map(mode => <SmallField key={mode} label={t[modeLabel[mode]]} value={entered[mode] ?? ''}
          change={text => setPayments({ ...entered, [mode]: text })} />)}
      </View>
      <Amount label={balance > 0 ? t.creditBalance : t.paid} value={money((balance > 0 ? balance : paid) / 100)} />
      {sale ? null : <Field label={t.transportCharges} keyboardType="decimal-pad" value={transport}
        onChangeText={setTransport} placeholder="0.00" />}
      {sale ? null : <Body>{t.transportHint}</Body>}
    </Card>
    {error ? <ErrorText>{error}</ErrorText> : null}
    <Button label={`${t.saveBill} · ${money(total / 100)}`} action={() => void save()} busy={busy} />
    {dialog === 'product' ? <ProductPicker profile={profile} branchId={branch.id} kind={kind}
      close={() => setDialog(undefined)} pick={add} /> : null}
    {dialog === 'party' ? <Parties profile={profile} kind={sale ? 'Customer' : 'Supplier'}
      close={() => setDialog(undefined)} pick={chosen => { setParty(chosen); setDialog(undefined); }} /> : null}
  </Sheet>;
}

export function BillDetail({ profile, branch, kind, id, initial, close, again }: {
  profile: Profile; branch: Branch; kind: TradeKind; id: string; initial?: TradeDocument; close: () => void;
  again?: () => void;
}) {
  const { t, color } = useUi();
  const language = usePreferences(state => state.language);
  const [returning, setReturning] = useState(0);
  const [openReturn, setOpenReturn] = useState<{ id: string; initial?: ReturnDocument }>();
  const [settling, setSettling] = useState(false);
  const [receipt, setReceipt] = useState<SettlementDocument>();
  const query = useQuery({
    queryKey: [...tradeKey(profile, branch.id), kind, id],
    queryFn: ({ signal }) => api<TradeDocument>(`/branches/${branch.id}/${kind === 'sale' ? 'sales' : 'purchases'}/${id}`,
      { signal }),
    initialData: initial,
  });
  const bill = query.data;
  const returnable = !!bill?.lines.some(line => line.returned < line.quantity);
  const time = bill ? new Intl.DateTimeFormat(language === 'ta' ? 'ta-IN' : 'en-IN', {
    dateStyle: 'medium', timeStyle: 'short', timeZone: profile.timeZone,
  }).format(new Date(bill.createdAt)) : '';
  return <Sheet title={bill?.number ?? t.bill} onClose={close}>
    {query.isError ? <Card>
      <ErrorText>{t[errorMessage(query.error)]}</ErrorText>
      <Button quiet label={t.retry} action={() => void query.refetch()} />
    </Card> : null}
    {bill ? <>
      <Hero art={false}>
        <Eyebrow tone={color.bannerMuted}>{bill.partyName ?? (kind === 'sale' ? t.walkIn : t.noSupplier)}</Eyebrow>
        <Text style={{ color: color.onBanner, fontSize: 34, fontWeight: '800' }}>{money(bill.total)}</Text>
        <Text style={{ color: color.bannerMuted, fontSize: 13 }}>{time} · {bill.createdBy}</Text>
      </Hero>
      <Card>
        {bill.lines.map((line, index) => <View key={`${line.productId}-${index}`} style={{ gap: 2 }}>
          <View style={layout.between}>
            <Text style={{ color: color.text, fontWeight: '700', fontSize: 15, flex: 1 }}>{line.productName}</Text>
            <Text style={{ color: color.text, fontWeight: '700', fontSize: 15 }}>{money(line.amount)}</Text>
          </View>
          <Text style={{ color: color.muted, fontSize: 13 }}>
            {quantity(line.quantity, line.unit)} × {money(line.rate)}{line.discount ? ` − ${money(line.discount)}` : ''}
          </Text>
        </View>)}
        <Divider />
        {bill.payments.map(payment => <Amount key={payment.mode} label={t[modeLabel[payment.mode]]} value={money(payment.amount)} />)}
        {bill.balance > 0 ? <Amount label={t.creditBalance} value={money(bill.balance)} /> : null}
        {bill.transportCharges ? <Amount label={t.transportCharges} value={money(bill.transportCharges)} /> : null}
        {bill.costOfGoods != null && !bill.returns.length
          ? <Amount label={t.grossProfit} value={money(bill.total - bill.costOfGoods)} /> : null}
      </Card>
      {bill.returns.length ? <Card style={{ paddingVertical: 6, gap: 0 }}>
        <Eyebrow>{t.returns}</Eyebrow>
        {bill.returns.map(entry => <Row key={entry.id} label={entry.number} value={money(entry.total)}
          icon={<Undo2 color={color.primary} size={19} />} action={() => setOpenReturn({ id: entry.id })} />)}
      </Card> : null}
      {bill.balance > 0 && (bill.returns.length || bill.settledLater) ? <Card>
        {bill.settledLater ? <Amount label={kind === 'sale' ? t.collectedLater : t.paidLater} value={money(bill.settledLater)} /> : null}
        <Amount label={t.stillOwed} value={money(bill.outstanding)} strong />
      </Card> : null}
      {bill.outstanding > 0 && bill.partyId ? <Button label={kind === 'sale' ? t.receivePayment : t.paySupplier}
        action={() => setSettling(true)} icon={<HandCoins color={color.onPrimary} size={20} />} /> : null}
      <ShareButton profile={profile} branch={branch} item={{ type: 'bill', kind, document: bill }} />
      {returnable ? <Button quiet label={t.returnItems} action={() => setReturning(value => value + 1)}
        icon={<Undo2 color={color.primary} size={19} />} /> : null}
      {again ? <Button label={kind === 'sale' ? t.newSale : t.newPurchase} action={again}
        icon={<Plus color={color.onPrimary} size={20} />} /> : null}
    </> : <Body>{t.loading}</Body>}
    {bill && returning ? <ReturnComposer key={returning} profile={profile} branch={branch} kind={kind} bill={bill}
      close={() => setReturning(0)}
      posted={document => { setReturning(0); setOpenReturn({ id: document.id, initial: document }); }} /> : null}
    {openReturn ? <ReturnDetail profile={profile} branch={branch} id={openReturn.id} initial={openReturn.initial}
      close={() => setOpenReturn(undefined)} /> : null}
    {bill?.partyId && settling ? <SettlementComposer profile={profile} branch={branch}
      party={{ id: bill.partyId, name: bill.partyName ?? '', kind: kind === 'sale' ? 'Customer' : 'Supplier' }}
      billId={bill.id} owed={bill.outstanding} close={() => setSettling(false)}
      posted={document => { setSettling(false); setReceipt(document); }} /> : null}
    {receipt ? <SettlementDetail profile={profile} branch={branch} document={receipt}
      close={() => setReceipt(undefined)} /> : null}
  </Sheet>;
}

function TodayHero({ profile, branchId, kind }: { profile: Profile; branchId: string; kind: TradeKind }) {
  const { t, color } = useUi();
  const today = useToday(profile, branchId).data;
  const sale = kind === 'sale';
  const lines = today ? sale
    ? [`${today.salesCount} ${t.bills}`, today.grossProfit != null ? `${t.grossProfit} ${money(today.grossProfit)}` : null,
      today.creditSales ? `${t.credit} ${money(today.creditSales)}` : null,
      today.salesReturns ? `${t.returns} ${money(today.salesReturns)}` : null]
    : [`${today.purchaseCount} ${t.bills}`, today.creditPurchases ? `${t.credit} ${money(today.creditPurchases)}` : null,
      today.transportCharges ? `${t.transport} ${money(today.transportCharges)}` : null,
      today.purchaseReturns ? `${t.returns} ${money(today.purchaseReturns)}` : null] : [];
  return <Hero compact>
    <View style={{ gap: 4, paddingRight: 96 }}>
      <Eyebrow tone={color.bannerMuted}>{sale ? t.todaySales : t.todayPurchases}</Eyebrow>
      <Text style={{ color: color.onBanner, fontSize: 26, fontWeight: '800' }}>
        {today ? money(sale ? today.sales : today.purchases) : '—'}
      </Text>
      <Text style={{ color: color.bannerMuted, fontSize: 13 }}>{lines.filter(Boolean).join(' · ')}</Text>
    </View>
  </Hero>;
}

/** Sales or Purchase tab: today's total, a one-tap new bill and recent bills for the working branch. */
export function TradeScreen({ profile, kind }: { profile: Profile; kind: TradeKind }) {
  const { t, color } = useUi();
  const branch = useWorkingBranch(profile);
  const [composer, setComposer] = useState(0);
  const [open, setOpen] = useState<{ id: string; initial?: TradeDocument; fresh?: boolean }>();
  const [list, setList] = useState<'bills' | 'returns'>('bills');
  const [openReturn, setOpenReturn] = useState<string>();
  const [notice, setNotice] = useState(false);
  // Keeps this branch's products on the phone so a bill can still be made if the connection drops.
  useBranchStock(profile, branch?.id, kind === 'sale');
  const sale = kind === 'sale';
  const path = sale ? 'sales' : 'purchases';
  const bills = useInfiniteQuery({
    queryKey: [...tradeKey(profile, branch?.id ?? ''), path],
    initialPageParam: null as number | null,
    queryFn: ({ pageParam, signal }) =>
      api<TradePage>(`/branches/${branch!.id}/${path}${pageParam ? `?before=${pageParam}` : ''}`, { signal }),
    getNextPageParam: page => page.nextBefore,
    enabled: !!branch,
  });
  const items = useMemo(() => bills.data?.pages.flatMap(page => page.items) ?? [], [bills.data]);
  const returns = useInfiniteQuery({
    queryKey: [...tradeKey(profile, branch?.id ?? ''), 'returns', kind],
    initialPageParam: null as number | null,
    queryFn: ({ pageParam, signal }) => api<ReturnPage>(`/branches/${branch!.id}/returns?kind=${
      sale ? 'SaleReturn' : 'PurchaseReturn'}${pageParam ? `&before=${pageParam}` : ''}`, { signal }),
    getNextPageParam: page => page.nextBefore,
    enabled: !!branch && list === 'returns',
  });
  const returned = useMemo(() => returns.data?.pages.flatMap(page => page.items) ?? [], [returns.data]);
  const Icon = sale ? ReceiptText : ShoppingBasket;
  return <Screen>
    <View style={layout.between}>
      <Heading>{sale ? t.sales : t.purchase}</Heading>
      <ThemeToggle />
    </View>
    <BranchSelector profile={profile} />
    {!branch ? <Card><Body>{t.chooseBranchFirst}</Body></Card> : <>
      <TodayHero profile={profile} branchId={branch.id} kind={kind} />
      <Button label={sale ? t.newSale : t.newPurchase} action={() => { setNotice(false); setComposer(value => value + 1); }}
        icon={<Plus color={color.onPrimary} size={20} />} />
      {notice ? <Text accessibilityLiveRegion="polite" style={{ color: color.warning, fontSize: 14, fontWeight: '700' }}>
        {t.savedOffline}
      </Text> : null}
      <WaitingBills profile={profile} branchId={branch.id} kind={kind} />
      <Segmented label={t.recentBills} value={list} change={setList}
        options={[{ value: 'bills', label: t.recentBills }, { value: 'returns', label: t.returns }]} />
      {list === 'returns' ? <>
        {returns.isError ? <Card>
          <ErrorText>{t[errorMessage(returns.error)]}</ErrorText>
          <Button quiet label={t.retry} action={() => void returns.refetch()} />
        </Card> : null}
        {returns.isSuccess && !returned.length ? <Card><Body>{t.noReturns}</Body></Card> : null}
        {returned.length ? <Card style={{ paddingVertical: 6, gap: 0 }}>
          {returned.map((entry, index) => <View key={entry.id}>
            {index ? <Divider /> : null}
            <Pressable accessibilityRole="button" onPress={() => setOpenReturn(entry.id)}
              style={({ pressed }) => [layout.row, { minHeight: 60, opacity: pressed ? 0.7 : 1 }]}>
              <View style={[layout.center, { width: 42, height: 42, borderRadius: 21, backgroundColor: color.soft }]}>
                <Undo2 size={19} color={color.primary} />
              </View>
              <View style={layout.fill}>
                <Text style={{ color: color.text, fontWeight: '700', fontSize: 15 }}>
                  {entry.partyName ?? (sale ? t.walkIn : t.noSupplier)}
                </Text>
                <Text style={{ color: color.muted, fontSize: 12.5 }}>{entry.number} · {t.againstBill} {entry.sourceNumber}</Text>
              </View>
              <Text style={{ color: color.text, fontWeight: '800', fontSize: 15 }}>{money(entry.total)}</Text>
            </Pressable>
          </View>)}
        </Card> : null}
        {returns.hasNextPage ? <Button quiet label={t.showMore} busy={returns.isFetchingNextPage}
          action={() => void returns.fetchNextPage()} /> : null}
      </> : <>
      {bills.isError ? <Card>
        <ErrorText>{t[errorMessage(bills.error)]}</ErrorText>
        <Button quiet label={t.retry} action={() => void bills.refetch()} />
      </Card> : null}
      {bills.isSuccess && !items.length ? <Card><Body>{sale ? t.noSales : t.noPurchases}</Body></Card> : null}
      {items.length ? <Card style={{ paddingVertical: 6, gap: 0 }}>
        {items.map((bill, index) => <View key={bill.id}>
          {index ? <Divider /> : null}
          <Pressable accessibilityRole="button" onPress={() => setOpen({ id: bill.id })}
            style={({ pressed }) => [layout.row, { minHeight: 60, opacity: pressed ? 0.7 : 1 }]}>
            <View style={[layout.center, { width: 42, height: 42, borderRadius: 21, backgroundColor: color.soft }]}>
              <Icon size={19} color={color.primary} />
            </View>
            <View style={layout.fill}>
              <Text style={{ color: color.text, fontWeight: '700', fontSize: 15 }}>
                {bill.partyName ?? (sale ? t.walkIn : t.noSupplier)}
              </Text>
              <Text style={{ color: color.muted, fontSize: 12.5 }}>{bill.number} · {bill.items} {t.items}</Text>
            </View>
            <View style={{ alignItems: 'flex-end' }}>
              <Text style={{ color: color.text, fontWeight: '800', fontSize: 15 }}>{money(bill.total)}</Text>
              {bill.balance > 0 ? <Text style={{ color: color.warning, fontSize: 12 }}>{t.credit} {money(bill.balance)}</Text> : null}
            </View>
          </Pressable>
        </View>)}
      </Card> : null}
      {bills.hasNextPage ? <Button quiet label={t.showMore} busy={bills.isFetchingNextPage}
        action={() => void bills.fetchNextPage()} /> : null}
      </>}
    </>}
    {branch && composer ? <BillComposer key={composer} profile={profile} branch={branch} kind={kind}
      close={() => setComposer(0)} posted={bill => { setComposer(0); setOpen({ id: bill.id, initial: bill, fresh: true }); }}
      queued={() => { setComposer(0); setNotice(true); }} /> : null}
    {branch && openReturn ? <ReturnDetail profile={profile} branch={branch} id={openReturn}
      close={() => setOpenReturn(undefined)} /> : null}
    {branch && open ? <BillDetail profile={profile} branch={branch} kind={kind} id={open.id} initial={open.initial}
      close={() => setOpen(undefined)}
      again={open.fresh ? () => { setOpen(undefined); setComposer(value => value + 1); } : undefined} /> : null}
  </Screen>;
}

