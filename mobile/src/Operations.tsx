import { useMemo, useState } from 'react';
import { Alert, Pressable, Text, View } from 'react-native';
import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import * as Crypto from 'expo-crypto';
import Ban from 'lucide-react-native/icons/ban';
import PackageX from 'lucide-react-native/icons/package-x';
import Plus from 'lucide-react-native/icons/plus';
import Trash2 from 'lucide-react-native/icons/trash-2';
import Wallet from 'lucide-react-native/icons/wallet';
import { ApiError, api, Branch, errorMessage, Profile } from './api';
import { ProductPicker } from './Billing';
import { BranchSelector, useWorkingBranch } from './Branches';
import type { Message } from './localization';
import { usePreferences, useUi } from './preferences';
import {
  AdjustmentReason, afterPosting, asNumber, fromUnits, money, PaymentMode, quantity, StockItem, toUnits, tradeKey,
  unitShort, useToday,
} from './trade';
import {
  Amount, Body, Button, Card, Divider, ErrorText, Eyebrow, Field, Hero, IconButton, Segmented, Sheet, SmallField,
  layout,
} from './ui';

const modeLabel = { Cash: 'cash', Upi: 'upi', Card: 'card', Bank: 'bank' } as const;

export type ExpenseInfo = { id: string; number: string; branchId: string; businessDate: string; category: string;
  amount: number; mode: PaymentMode; note: string | null; createdBy: string; createdAt: string; voided: boolean };
type ExpensePage = { items: ExpenseInfo[]; nextBefore: number | null };
type AdjustmentSummary = { id: string; number: string; reason: AdjustmentReason; value: number | null;
  note: string | null; createdAt: string; items: { productName: string; unit: StockItem['unit']; difference: number }[] };
type AdjustmentPage = { items: AdjustmentSummary[]; nextBefore: number | null };
export type ClosingInfo = { businessDate: string; openingCash: number; cashSales: number; cashCollections: number;
  cashPurchaseRefunds: number; cashSaleRefunds: number; cashPurchases: number; cashSupplierPayments: number;
  cashExpenses: number; expectedCash: number; changed: boolean;
  closing: { expectedCash: number; countedCash: number; difference: number; takenOut: number; nextOpening: number;
    note: string | null; closedBy: string; closedAt: string } | null };

/** Built-in categories shown in the user's language; anything else is the business's own name. */
const categoryLabel: Record<string, Message> = {
  Transport: 'catTransport', Loading: 'catLoading', Rent: 'catRent', Electricity: 'catElectricity',
  Maintenance: 'catMaintenance', Salary: 'catSalary', 'Tea and snacks': 'catTea', Other: 'catOther',
};
export const reasonLabel: Record<AdjustmentReason, Message> = {
  Count: 'reasonCount', Damaged: 'reasonDamaged', Other: 'reasonOther', Spoiled: 'reasonSpoiled',
  WeightLoss: 'reasonWeightLoss',
};

function useTime(profile: Profile) {
  const language = usePreferences(state => state.language);
  return new Intl.DateTimeFormat(language === 'ta' ? 'ta-IN' : 'en-IN', {
    dateStyle: 'medium', timeStyle: 'short', timeZone: profile.timeZone,
  });
}

function NeedsBranch({ profile }: { profile: Profile }) {
  const { t } = useUi();
  return <>
    <BranchSelector profile={profile} />
    <Card><Body>{t.chooseBranchFirst}</Body></Card>
  </>;
}

// ----- Expenses -----

function ExpenseComposer({ profile, branch, close, posted }: {
  profile: Profile; branch: Branch; close: () => void; posted: () => void;
}) {
  const { t, color } = useUi();
  const [requestId] = useState(() => Crypto.randomUUID());
  const categories = useQuery({
    queryKey: ['expense-categories', profile.organizationId],
    queryFn: ({ signal }) => api<string[]>('/expense-categories', { signal }),
  });
  const [category, setCategory] = useState('');
  const [custom, setCustom] = useState(false);
  const [amount, setAmount] = useState('');
  const [mode, setMode] = useState<PaymentMode>('Cash');
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();
  const units = toUnits(amount, 2);
  async function save() {
    if (!category.trim()) return setError(t.chooseCategory);
    if (!units) return setError(t.enterAmount);
    setError(undefined);
    setBusy(true);
    try {
      await api<ExpenseInfo>(`/branches/${branch.id}/expenses`, { method: 'POST', body: JSON.stringify({
        clientRequestId: requestId, category: category.trim(), amount: asNumber(units, 2), mode, note: note.trim() || null,
      }) });
      await afterPosting(profile, branch.id);
      posted();
    } catch (failure) {
      setError(t[errorMessage(failure)]);
    } finally {
      setBusy(false);
    }
  }
  return <Sheet title={t.addExpense} onClose={() => { if (!busy) close(); }}>
    <Eyebrow>{branch.name}</Eyebrow>
    <Card>
      <Eyebrow>{t.whatFor}</Eyebrow>
      <View style={[layout.row, { flexWrap: 'wrap', gap: 8 }]}>
        {(categories.data ?? Object.keys(categoryLabel)).map(name => {
          const selected = !custom && category === name;
          return <Pressable key={name} accessibilityRole="radio" accessibilityState={{ selected }}
            onPress={() => { setCustom(false); setCategory(name); }}
            style={{ minHeight: 44, paddingHorizontal: 16, justifyContent: 'center', borderRadius: 999, borderWidth: 1,
              borderColor: color.border, backgroundColor: selected ? color.primary : color.soft }}>
            <Text style={{ color: selected ? color.onPrimary : color.text, fontWeight: '700' }}>
              {categoryLabel[name] ? t[categoryLabel[name]] : name}
            </Text>
          </Pressable>;
        })}
        <Pressable accessibilityRole="radio" accessibilityState={{ selected: custom }}
          onPress={() => { setCustom(true); setCategory(''); }}
          style={{ minHeight: 44, paddingHorizontal: 16, justifyContent: 'center', borderRadius: 999, borderWidth: 1,
            borderColor: color.border, backgroundColor: custom ? color.primary : color.soft }}>
          <Text style={{ color: custom ? color.onPrimary : color.text, fontWeight: '700' }}>+ {t.newCategory}</Text>
        </Pressable>
      </View>
      {custom ? <Field label={t.categoryName} maxLength={60} value={category} onChangeText={setCategory} autoFocus /> : null}
      <Field label={`${t.amount} ₹`} keyboardType="decimal-pad" value={amount} onChangeText={setAmount} placeholder="0.00" />
      <Segmented label={t.payment} value={mode} change={setMode}
        options={(['Cash', 'Upi', 'Bank'] as const).map(value => ({ value, label: t[modeLabel[value]] }))} />
      <Field label={t.noteOptional} maxLength={300} value={note} onChangeText={setNote} />
    </Card>
    {error ? <ErrorText>{error}</ErrorText> : null}
    <Button label={`${t.save} · ${money(units ? units / 100 : 0)}`} action={() => void save()} busy={busy} />
  </Sheet>;
}

/** Today's expenses for the branch, a one-tap new expense and, for owners and managers, voiding a mistake. */
export function Expenses({ profile, close }: { profile: Profile; close: () => void }) {
  const { t, color } = useUi();
  const branch = useWorkingBranch(profile);
  const time = useTime(profile);
  const today = useToday(profile, branch?.id).data;
  const [composer, setComposer] = useState(0);
  const [error, setError] = useState<Message>();
  const list = useInfiniteQuery({
    queryKey: [...tradeKey(profile, branch?.id ?? ''), 'expenses'],
    initialPageParam: null as number | null,
    queryFn: ({ pageParam, signal }) =>
      api<ExpensePage>(`/branches/${branch!.id}/expenses${pageParam ? `?before=${pageParam}` : ''}`, { signal }),
    getNextPageParam: page => page.nextBefore,
    enabled: !!branch,
  });
  const items = useMemo(() => list.data?.pages.flatMap(page => page.items) ?? [], [list.data]);
  const manager = profile.role !== 'Staff';
  function confirmVoid(expense: ExpenseInfo) {
    Alert.alert(t.voidExpense, `${expense.category} · ${money(expense.amount)}`, [
      { text: t.cancel, style: 'cancel' },
      { text: t.voidExpense, style: 'destructive', onPress: async () => {
        try {
          await api(`/branches/${branch!.id}/expenses/${expense.id}/void`, { method: 'POST', body: '{}' });
          await afterPosting(profile, branch!.id);
        } catch (failure) {
          setError(errorMessage(failure));
        }
      } },
    ]);
  }
  return <Sheet title={t.expenses} onClose={close}>
    {!branch ? <NeedsBranch profile={profile} /> : <>
      <Hero>
        <View style={{ gap: 6, paddingRight: 96, minHeight: 80 }}>
          <Eyebrow tone={color.bannerMuted}>{t.todayExpenses} · {branch.name}</Eyebrow>
          <Text style={{ color: color.onBanner, fontSize: 32, fontWeight: '800' }}>{today ? money(today.expenses) : '—'}</Text>
          {today?.transportCharges ? <Text style={{ color: color.bannerMuted, fontSize: 13.5 }}>
            + {t.transport} {money(today.transportCharges)}
          </Text> : null}
        </View>
      </Hero>
      <Button label={t.addExpense} action={() => setComposer(value => value + 1)}
        icon={<Plus color={color.onPrimary} size={20} />} />
      {error ? <ErrorText>{t[error]}</ErrorText> : null}
      {list.isError ? <Card>
        <ErrorText>{t[errorMessage(list.error)]}</ErrorText>
        <Button quiet label={t.retry} action={() => void list.refetch()} />
      </Card> : null}
      {list.isSuccess && !items.length ? <Card><Body>{t.noExpenses}</Body></Card> : null}
      {items.length ? <Card style={{ paddingVertical: 6, gap: 0 }}>
        {items.map((expense, index) => <View key={expense.id}>
          {index ? <Divider /> : null}
          <View style={[layout.row, { minHeight: 62, opacity: expense.voided ? 0.5 : 1 }]}>
            <View style={[layout.center, { width: 42, height: 42, borderRadius: 21, backgroundColor: color.soft }]}>
              <Wallet size={19} color={color.primary} />
            </View>
            <View style={layout.fill}>
              <Text style={{ color: color.text, fontWeight: '700', fontSize: 15,
                textDecorationLine: expense.voided ? 'line-through' : 'none' }}>
                {categoryLabel[expense.category] ? t[categoryLabel[expense.category]] : expense.category}
              </Text>
              <Text style={{ color: color.muted, fontSize: 12.5 }}>
                {[time.format(new Date(expense.createdAt)), t[modeLabel[expense.mode]], expense.voided ? t.voided : null,
                  expense.note].filter(Boolean).join(' · ')}
              </Text>
            </View>
            <Text style={{ color: color.text, fontWeight: '800', fontSize: 15 }}>{money(expense.amount)}</Text>
            {manager && !expense.voided ? <IconButton label={t.voidExpense} action={() => confirmVoid(expense)}>
              <Ban size={18} color={color.error} />
            </IconButton> : null}
          </View>
        </View>)}
      </Card> : null}
      {list.hasNextPage ? <Button quiet label={t.showMore} busy={list.isFetchingNextPage}
        action={() => void list.fetchNextPage()} /> : null}
      {composer ? <ExpenseComposer key={composer} profile={profile} branch={branch} close={() => setComposer(0)}
        posted={() => setComposer(0)} /> : null}
    </>}
  </Sheet>;
}

// ----- Wastage -----

type WasteLine = { item: StockItem; quantity: string };

function WastageComposer({ profile, branch, close, posted }: {
  profile: Profile; branch: Branch; close: () => void; posted: () => void;
}) {
  const { t, color } = useUi();
  const [requestId] = useState(() => Crypto.randomUUID());
  const [reason, setReason] = useState<AdjustmentReason>('Spoiled');
  const [lines, setLines] = useState<WasteLine[]>([]);
  const [picking, setPicking] = useState(false);
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();
  const parsed = lines.map(line => {
    const q = toUnits(line.quantity, 3);
    return { line, q, valid: q != null && q > 0 && fromUnits(q, 3) <= line.item.quantity };
  });
  async function save() {
    if (!lines.length) return setError(t.addItemsFirst);
    if (parsed.some(line => !line.valid)) return setError(t.invalidWastage);
    if (reason === 'Other' && !note.trim()) return setError(t.noteRequired);
    setError(undefined);
    setBusy(true);
    try {
      await api(`/branches/${branch.id}/wastage`, { method: 'POST', body: JSON.stringify({
        clientRequestId: requestId, reason, note: note.trim() || null,
        lines: parsed.map(({ line, q }) => ({ productId: line.item.productId, quantity: asNumber(q!, 3) })),
      }) });
      await afterPosting(profile, branch.id);
      posted();
    } catch (failure) {
      setError(failure instanceof ApiError && failure.status === 409 ? t.notEnoughStock : t[errorMessage(failure)]);
    } finally {
      setBusy(false);
    }
  }
  return <Sheet title={t.recordWastage} onClose={() => { if (!busy) close(); }}>
    <Eyebrow>{branch.name}</Eyebrow>
    <Segmented label={t.reason} value={reason} change={setReason}
      options={(['Spoiled', 'Damaged', 'WeightLoss', 'Other'] as const).map(value => ({ value, label: t[reasonLabel[value]] }))} />
    {parsed.map(({ line, valid }) => <Card key={line.item.productId} style={{ gap: 10 }}>
      <View style={layout.between}>
        <View style={layout.fill}>
          <Text style={{ color: color.text, fontSize: 16, fontWeight: '800' }}>{line.item.name}</Text>
          <Text style={{ color: color.muted, fontSize: 12.5 }}>{t.inStock} {quantity(line.item.quantity, line.item.unit)}</Text>
        </View>
        <IconButton label={t.remove}
          action={() => setLines(current => current.filter(other => other.item.productId !== line.item.productId))}>
          <Trash2 size={18} color={color.error} />
        </IconButton>
      </View>
      <SmallField label={t.wastedQuantity} value={line.quantity} suffix={unitShort[line.item.unit]} error={!valid}
        change={text => setLines(current => current.map(other =>
          other.item.productId === line.item.productId ? { ...other, quantity: text } : other))} />
    </Card>)}
    <Button quiet label={t.addItem} action={() => setPicking(true)} icon={<Plus color={color.primary} size={20} />} />
    <Field label={reason === 'Other' ? t.note : t.noteOptional} maxLength={300} value={note} onChangeText={setNote} />
    <Body>{t.wastageHint}</Body>
    {error ? <ErrorText>{error}</ErrorText> : null}
    <Button label={t.saveWastage} action={() => void save()} busy={busy} />
    {picking ? <ProductPicker profile={profile} branchId={branch.id} kind="sale" close={() => setPicking(false)}
      pick={item => {
        setPicking(false);
        if (!lines.some(line => line.item.productId === item.productId)) setLines(current => [...current, { item, quantity: '' }]);
      }} /> : null}
  </Sheet>;
}

/** Recent wastage and stock counts. Owners and managers record wastage; it comes off stock at once at FIFO cost. */
export function Wastage({ profile, close }: { profile: Profile; close: () => void }) {
  const { t, color } = useUi();
  const branch = useWorkingBranch(profile);
  const time = useTime(profile);
  const today = useToday(profile, branch?.id).data;
  const [composer, setComposer] = useState(0);
  const manager = profile.role !== 'Staff';
  const list = useInfiniteQuery({
    queryKey: [...tradeKey(profile, branch?.id ?? ''), 'adjustments'],
    initialPageParam: null as number | null,
    queryFn: ({ pageParam, signal }) =>
      api<AdjustmentPage>(`/branches/${branch!.id}/adjustments${pageParam ? `?before=${pageParam}` : ''}`, { signal }),
    getNextPageParam: page => page.nextBefore,
    enabled: !!branch,
  });
  const items = useMemo(() => list.data?.pages.flatMap(page => page.items) ?? [], [list.data]);
  return <Sheet title={t.wastage} onClose={close}>
    {!branch ? <NeedsBranch profile={profile} /> : <>
      {today?.wastage != null ? <Hero>
        <View style={{ gap: 6, paddingRight: 96, minHeight: 80 }}>
          <Eyebrow tone={color.bannerMuted}>{t.todayWastage} · {branch.name}</Eyebrow>
          <Text style={{ color: color.onBanner, fontSize: 32, fontWeight: '800' }}>{money(today.wastage)}</Text>
          <Text style={{ color: color.bannerMuted, fontSize: 13.5 }}>{t.atCost}</Text>
        </View>
      </Hero> : null}
      {manager ? <Button label={t.recordWastage} action={() => setComposer(value => value + 1)}
        icon={<PackageX color={color.onPrimary} size={20} />} /> : <Card><Body>{t.wastageManagersOnly}</Body></Card>}
      {list.isError ? <Card>
        <ErrorText>{t[errorMessage(list.error)]}</ErrorText>
        <Button quiet label={t.retry} action={() => void list.refetch()} />
      </Card> : null}
      {list.isSuccess && !items.length ? <Card><Body>{t.noWastage}</Body></Card> : null}
      {items.length ? <Card style={{ paddingVertical: 6, gap: 0 }}>
        {items.map((entry, index) => <View key={entry.id}>
          {index ? <Divider /> : null}
          <View style={[layout.row, { minHeight: 62 }]}>
            <View style={[layout.center, { width: 42, height: 42, borderRadius: 21, backgroundColor: color.soft }]}>
              <PackageX size={19} color={color.primary} />
            </View>
            <View style={layout.fill}>
              <Text style={{ color: color.text, fontWeight: '700', fontSize: 15 }}>
                {t[reasonLabel[entry.reason]]} · {entry.number}
              </Text>
              <Text style={{ color: color.muted, fontSize: 12.5 }}>
                {entry.items.map(item => `${item.productName} ${item.difference > 0 ? '+' : '−'}${
                  quantity(Math.abs(item.difference), item.unit)}`).join(', ')}
              </Text>
              <Text style={{ color: color.muted, fontSize: 12 }}>{time.format(new Date(entry.createdAt))}</Text>
            </View>
            {entry.value != null ? <Text style={{ color: entry.value < 0 ? color.warning : color.text, fontWeight: '800' }}>
              {entry.value < 0 ? '−' : ''}{money(Math.abs(entry.value))}
            </Text> : null}
          </View>
        </View>)}
      </Card> : null}
      {list.hasNextPage ? <Button quiet label={t.showMore} busy={list.isFetchingNextPage}
        action={() => void list.fetchNextPage()} /> : null}
      {composer ? <WastageComposer key={composer} profile={profile} branch={branch} close={() => setComposer(0)}
        posted={() => setComposer(0)} /> : null}
    </>}
  </Sheet>;
}

// ----- Daily closing -----

/**
 * End-of-day cash count. The app shows every cash movement of the day and what should be in the drawer; the cashier
 * types what is actually there and how much is taken out, and the difference is recorded.
 */
export function DailyClosingScreen({ profile, close }: { profile: Profile; close: () => void }) {
  const { t, color } = useUi();
  const branch = useWorkingBranch(profile);
  const time = useTime(profile);
  const query = useQuery({
    queryKey: [...tradeKey(profile, branch?.id ?? ''), 'closing'],
    queryFn: ({ signal }) => api<ClosingInfo>(`/branches/${branch!.id}/closing`, { signal }),
    enabled: !!branch,
  });
  const [counted, setCounted] = useState('');
  const [takenOut, setTakenOut] = useState('');
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();
  const day = query.data;
  const countedUnits = toUnits(counted, 2);
  const takenUnits = takenOut ? toUnits(takenOut, 2) : 0;
  const difference = day && countedUnits != null ? countedUnits - Math.round(day.expectedCash * 100) : null;
  async function save() {
    if (countedUnits == null || takenUnits == null) return setError(t.invalidAmounts);
    if (takenUnits > countedUnits) return setError(t.takenOutTooMuch);
    setError(undefined);
    setBusy(true);
    try {
      await api(`/branches/${branch!.id}/closing`, { method: 'POST', body: JSON.stringify({
        countedCash: asNumber(countedUnits, 2), takenOut: asNumber(takenUnits, 2), note: note.trim() || null,
      }) });
      await afterPosting(profile, branch!.id);
    } catch (failure) {
      setError(failure instanceof ApiError && failure.status === 409 ? t.alreadyClosed : t[errorMessage(failure)]);
    } finally {
      setBusy(false);
    }
  }
  const differenceText = (value: number) => value === 0 ? t.cashMatches
    : value > 0 ? `${t.cashExcess} ${money(value / 100)}` : `${t.cashShort} ${money(-value / 100)}`;
  const rows: [Message, number, 1 | -1][] = day ? [
    ['openingCash', day.openingCash, 1], ['cashSales', day.cashSales, 1], ['cashCollections', day.cashCollections, 1],
    ['cashPurchaseRefunds', day.cashPurchaseRefunds, 1], ['cashSaleRefunds', day.cashSaleRefunds, -1],
    ['cashPurchases', day.cashPurchases, -1], ['cashSupplierPayments', day.cashSupplierPayments, -1],
    ['cashExpenses', day.cashExpenses, -1],
  ] : [];
  return <Sheet title={t.dailyClosing} onClose={() => { if (!busy) close(); }}>
    {!branch ? <NeedsBranch profile={profile} /> : <>
      {query.isError ? <Card>
        <ErrorText>{t[errorMessage(query.error)]}</ErrorText>
        <Button quiet label={t.retry} action={() => void query.refetch()} />
      </Card> : null}
      {!day ? query.isPending ? <Body>{t.loading}</Body> : null : <>
        <Hero>
          <View style={{ gap: 6, paddingRight: 96, minHeight: 80 }}>
            <Eyebrow tone={color.bannerMuted}>{t.expectedCash} · {branch.name}</Eyebrow>
            <Text style={{ color: color.onBanner, fontSize: 32, fontWeight: '800' }}>{money(day.expectedCash)}</Text>
            <Text style={{ color: color.bannerMuted, fontSize: 13.5 }}>{t.inTheDrawer}</Text>
          </View>
        </Hero>
        <Card>
          {rows.filter(([, value], index) => index === 0 || value !== 0).map(([label, value, sign]) =>
            <Amount key={label} label={t[label]} value={`${sign < 0 ? '− ' : index0(label) ? '' : '+ '}${money(value)}`} />)}
          <Divider />
          <Amount label={t.expectedCash} value={money(day.expectedCash)} strong />
        </Card>
        {day.closing ? <Card>
          <Eyebrow>{t.dayClosed} · {day.closing.closedBy} · {time.format(new Date(day.closing.closedAt))}</Eyebrow>
          <Amount label={t.countedCash} value={money(day.closing.countedCash)} />
          <Text style={{ color: day.closing.difference === 0 ? color.primary : color.warning, fontWeight: '800', fontSize: 16 }}>
            {differenceText(Math.round(day.closing.difference * 100))}
          </Text>
          {day.closing.takenOut ? <Amount label={t.takenOut} value={money(day.closing.takenOut)} /> : null}
          <Amount label={t.nextOpening} value={money(day.closing.nextOpening)} />
          {day.closing.note ? <Body>{day.closing.note}</Body> : null}
          {day.changed ? <ErrorText>{t.changedSinceClosing}</ErrorText> : null}
        </Card> : <Card>
          <Field label={`${t.countedCash} ₹`} keyboardType="decimal-pad" value={counted} onChangeText={setCounted}
            placeholder="0.00" />
          {difference != null ? <Text style={{ color: difference === 0 ? color.primary : color.warning, fontWeight: '800',
            fontSize: 16 }}>{differenceText(difference)}</Text> : null}
          <Field label={`${t.takenOut} ₹`} keyboardType="decimal-pad" value={takenOut} onChangeText={setTakenOut}
            placeholder="0.00" />
          <Body>{t.takenOutHint}</Body>
          <Field label={t.noteOptional} maxLength={300} value={note} onChangeText={setNote} />
          {error ? <ErrorText>{error}</ErrorText> : null}
          <Button label={t.closeDay} action={() => void save()} busy={busy} />
        </Card>}
      </>}
    </>}
  </Sheet>;
}

const index0 = (label: Message) => label === 'openingCash';
