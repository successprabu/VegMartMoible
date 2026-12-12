import { useEffect, useState } from 'react';
import { Pressable, Text, View } from 'react-native';
import { useInfiniteQuery } from '@tanstack/react-query';
import { useRoute } from '@react-navigation/native';
import ArrowDownLeft from 'lucide-react-native/icons/arrow-down-left';
import ArrowUpRight from 'lucide-react-native/icons/arrow-up-right';
import BellRing from 'lucide-react-native/icons/bell-ring';
import ClipboardCheck from 'lucide-react-native/icons/clipboard-check';
import Tag from 'lucide-react-native/icons/tag';
import * as Crypto from 'expo-crypto';
import { api, errorMessage, Profile } from './api';
import { BranchSelector, useWorkingBranch } from './Branches';
import { usePreferences, useUi } from './preferences';
import {
  AdjustmentReason, afterPosting, asNumber, money, Movement, MovementKind, quantity, StockItem, StockPage, toUnits,
  tradeKey, unitShort, useToday,
} from './trade';
import {
  Amount, Body, Button, Card, Divider, ErrorText, Eyebrow, Field, Heading, Hero, Row, Screen, Segmented, Sheet,
  ThemeToggle, layout,
} from './ui';

export type StockFilter = 'inStock' | 'low' | 'all';
const movementLabel: Record<MovementKind, 'sales' | 'purchase' | 'saleReturn' | 'purchaseReturn' | 'adjustment'
  | 'transferOut' | 'transferIn'> = {
  Sale: 'sales', Purchase: 'purchase', SaleReturn: 'saleReturn', PurchaseReturn: 'purchaseReturn', Adjustment: 'adjustment',
  TransferOut: 'transferOut', TransferIn: 'transferIn',
};
const quantityText = (value: number) => String(Number(value.toFixed(3)));
const priceText = (value: number | null | undefined) => value == null ? '' : value.toFixed(2);

/** Physical verification: enter what is actually on the shelf and the difference is posted at FIFO cost. */
function CountSheet({ profile, branchId, item, close }: {
  profile: Profile; branchId: string; item: StockItem; close: () => void;
}) {
  const { t, color } = useUi();
  const [requestId] = useState(() => Crypto.randomUUID());
  const [counted, setCounted] = useState(quantityText(item.quantity));
  const [reason, setReason] = useState<AdjustmentReason>('Count');
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();
  const milli = toUnits(counted, 3);
  const difference = milli == null ? null : milli - Math.round(item.quantity * 1000);
  async function save() {
    if (milli == null) return setError(t.invalidCount);
    if (reason === 'Other' && !note.trim()) return setError(t.noteRequired);
    setError(undefined);
    setBusy(true);
    try {
      await api(`/branches/${branchId}/stock-adjustments`, { method: 'POST', body: JSON.stringify({
        clientRequestId: requestId, reason, note: note.trim() || null,
        lines: [{ productId: item.productId, counted: asNumber(milli, 3) }],
      }) });
      await afterPosting(profile, branchId);
      close();
    } catch (failure) {
      setError(t[errorMessage(failure)]);
    } finally {
      setBusy(false);
    }
  }
  return <Sheet title={t.countStock} onClose={() => { if (!busy) close(); }}>
    <Eyebrow>{item.name}</Eyebrow>
    <Card>
      <Amount label={t.systemQuantity} value={quantity(item.quantity, item.unit)} />
      <Field label={`${t.counted} (${unitShort[item.unit]})`} keyboardType="decimal-pad" value={counted}
        onChangeText={setCounted} selectTextOnFocus />
      {difference != null ? <Text style={{ color: difference < 0 ? color.error : color.primary, fontSize: 15,
        fontWeight: '700' }}>
        {t.difference}: {difference > 0 ? '+' : difference < 0 ? '−' : ''}{quantity(Math.abs(difference) / 1000, item.unit)}
      </Text> : null}
      <Eyebrow>{t.reason}</Eyebrow>
      <Segmented label={t.reason} value={reason} change={setReason} options={[
        { value: 'Count', label: t.reasonCount }, { value: 'Damaged', label: t.reasonDamaged },
        { value: 'Other', label: t.reasonOther },
      ]} />
      <Field label={t.note} value={note} onChangeText={setNote} maxLength={300} />
    </Card>
    {error ? <ErrorText>{error}</ErrorText> : null}
    <Button label={t.saveCount} busy={busy} action={() => void save()} />
  </Sheet>;
}

/** This branch's own selling prices and the stock level that raises a low-stock alert. */
function SettingsSheet({ profile, branchId, item, close }: {
  profile: Profile; branchId: string; item: StockItem; close: () => void;
}) {
  const { t } = useUi();
  const [retail, setRetail] = useState(priceText(item.branchRetailPrice));
  const [wholesale, setWholesale] = useState(priceText(item.branchWholesalePrice));
  const [minimum, setMinimum] = useState(item.minimumStock == null ? '' : quantityText(item.minimumStock));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();
  async function save() {
    const r = retail.trim() ? toUnits(retail, 2) : null;
    const w = wholesale.trim() ? toUnits(wholesale, 2) : null;
    const m = minimum.trim() ? toUnits(minimum, 3) : null;
    if ((retail.trim() && r == null) || (wholesale.trim() && w == null) || (minimum.trim() && !m))
      return setError(t.invalidSettings);
    setError(undefined);
    setBusy(true);
    try {
      await api(`/branches/${branchId}/products/${item.productId}/settings`, { method: 'PUT', body: JSON.stringify({
        retailPrice: r == null ? null : asNumber(r, 2), wholesalePrice: w == null ? null : asNumber(w, 2),
        minimumStock: m == null ? null : asNumber(m, 3),
      }) });
      await afterPosting(profile, branchId);
      close();
    } catch (failure) {
      setError(t[errorMessage(failure)]);
    } finally {
      setBusy(false);
    }
  }
  return <Sheet title={t.branchPrices} onClose={() => { if (!busy) close(); }}>
    <Eyebrow>{item.name}</Eyebrow>
    <Card>
      <Field label={`${t.branchRetail} ₹`} keyboardType="decimal-pad" value={retail} onChangeText={setRetail}
        placeholder={item.branchRetailPrice == null ? priceText(item.retailPrice) : undefined} />
      <Field label={`${t.branchWholesale} ₹`} keyboardType="decimal-pad" value={wholesale} onChangeText={setWholesale}
        placeholder={item.branchWholesalePrice == null ? priceText(item.wholesalePrice) : undefined} />
      <Field label={`${t.minimumStock} (${unitShort[item.unit]})`} keyboardType="decimal-pad" value={minimum}
        onChangeText={setMinimum} />
      <Body>{t.catalogPriceHint}</Body>
    </Card>
    {error ? <ErrorText>{error}</ErrorText> : null}
    <Button label={t.save} busy={busy} action={() => void save()} />
  </Sheet>;
}

function Movements({ profile, branchId, item, close }: {
  profile: Profile; branchId: string; item: StockItem; close: () => void;
}) {
  const { t, color } = useUi();
  const [dialog, setDialog] = useState<'count' | 'settings'>();
  const manager = profile.role !== 'Staff';
  const language = usePreferences(state => state.language);
  const format = new Intl.DateTimeFormat(language === 'ta' ? 'ta-IN' : 'en-IN', {
    dateStyle: 'medium', timeStyle: 'short', timeZone: profile.timeZone,
  });
  const query = useInfiniteQuery({
    queryKey: [...tradeKey(profile, branchId), 'movements', item.productId],
    initialPageParam: null as number | null,
    queryFn: ({ pageParam, signal }) => api<{ items: Movement[]; nextBefore: number | null }>(
      `/branches/${branchId}/stock/${item.productId}/movements${pageParam ? `?before=${pageParam}` : ''}`, { signal }),
    getNextPageParam: page => page.nextBefore,
  });
  const rows = query.data?.pages.flatMap(page => page.items) ?? [];
  return <Sheet title={item.name} onClose={close}>
    <Hero art={false}>
      <Eyebrow tone={color.bannerMuted}>{t.onHand}</Eyebrow>
      <Text style={{ color: color.onBanner, fontSize: 32, fontWeight: '800' }}>{quantity(item.quantity, item.unit)}</Text>
      {item.value != null ? <Text style={{ color: color.bannerMuted, fontSize: 13.5 }}>{t.stockValue} {money(item.value)}</Text> : null}
      {item.low ? <Text style={{ color: color.onBanner, fontSize: 13.5, fontWeight: '700' }}>
        {t.lowStock} · {t.minimum} {quantity(item.minimumStock ?? 0, item.unit)}
      </Text> : null}
    </Hero>
    {manager ? <Card style={{ paddingVertical: 6, gap: 0 }}>
      <Row label={t.countStock} value={t.reasonCount + ' · ' + t.reasonDamaged}
        icon={<ClipboardCheck color={color.primary} size={20} />} action={() => setDialog('count')} />
      <Divider />
      <Row label={t.branchPrices} icon={<Tag color={color.primary} size={20} />} action={() => setDialog('settings')}
        value={[item.retailPrice != null ? `${t.retail} ${money(item.retailPrice)}` : null,
          item.wholesalePrice != null ? `${t.wholesale} ${money(item.wholesalePrice)}` : null,
          item.minimumStock != null ? `${t.minimum} ${quantity(item.minimumStock, item.unit)}` : null]
          .filter(Boolean).join(' · ') || undefined} />
    </Card> : null}
    <Heading size={21}>{t.history}</Heading>
    {query.isError ? <Card>
      <ErrorText>{t[errorMessage(query.error)]}</ErrorText>
      <Button quiet label={t.retry} action={() => void query.refetch()} />
    </Card> : null}
    {query.isSuccess && !rows.length ? <Card><Body>{t.noMovements}</Body></Card> : null}
    {rows.length ? <Card style={{ paddingVertical: 6, gap: 0 }}>
      {rows.map((row, index) => {
        const incoming = row.quantity > 0;
        const Icon = incoming ? ArrowDownLeft : ArrowUpRight;
        return <View key={row.id}>
          {index ? <Divider /> : null}
          <View style={[layout.row, { minHeight: 58 }]}>
            <View style={[layout.center, { width: 42, height: 42, borderRadius: 21, backgroundColor: color.soft }]}>
              <Icon size={19} color={incoming ? color.primary : color.error} />
            </View>
            <View style={layout.fill}>
              <Text style={{ color: color.text, fontWeight: '700', fontSize: 15 }}>
                {t[movementLabel[row.kind]]} · {row.documentNumber}
              </Text>
              <Text style={{ color: color.muted, fontSize: 12.5 }}>{format.format(new Date(row.createdAt))}</Text>
            </View>
            <View style={{ alignItems: 'flex-end' }}>
              <Text style={{ color: incoming ? color.primary : color.error, fontWeight: '800', fontSize: 15 }}>
                {incoming ? '+' : '−'}{quantity(Math.abs(row.quantity), item.unit)}
              </Text>
              <Text style={{ color: color.muted, fontSize: 12 }}>{t.balanceAfter} {quantity(row.quantityAfter, item.unit)}</Text>
            </View>
          </View>
        </View>;
      })}
    </Card> : null}
    {query.hasNextPage ? <Button quiet label={t.showMore} busy={query.isFetchingNextPage}
      action={() => void query.fetchNextPage()} /> : null}
    {dialog === 'count' ? <CountSheet profile={profile} branchId={branchId} item={item} close={() => setDialog(undefined)} /> : null}
    {dialog === 'settings' ? <SettingsSheet profile={profile} branchId={branchId} item={item}
      close={() => setDialog(undefined)} /> : null}
  </Sheet>;
}

/** Stock tab: quantity and value on hand per product in the working branch, with each product's ledger. */
export function StockScreen({ profile }: { profile: Profile }) {
  const { t, color } = useUi();
  const branch = useWorkingBranch(profile);
  const today = useToday(profile, branch?.id).data;
  const [input, setInput] = useState('');
  const [search, setSearch] = useState('');
  const route = useRoute<{ key: string; name: string; params?: { filter?: StockFilter; at?: number } }>();
  const [filter, setFilter] = useState<StockFilter>(route.params?.filter ?? 'inStock');
  useEffect(() => { if (route.params?.filter) setFilter(route.params.filter); }, [route.params?.filter, route.params?.at]);
  const [open, setOpen] = useState<StockItem>();
  useEffect(() => {
    const timer = setTimeout(() => setSearch(input.trim()), 250);
    return () => clearTimeout(timer);
  }, [input]);
  const stock = useInfiniteQuery({
    queryKey: [...tradeKey(profile, branch?.id ?? ''), 'stock', search, filter],
    initialPageParam: null as string | null,
    queryFn: ({ pageParam, signal }) => {
      const params = new URLSearchParams();
      if (search) params.set('search', search);
      if (filter === 'inStock') params.set('inStock', 'true');
      if (filter === 'low') params.set('low', 'true');
      if (pageParam) params.set('after', pageParam);
      return api<StockPage>(`/branches/${branch!.id}/stock?${params.toString()}`, { signal });
    },
    getNextPageParam: page => page.nextAfter,
    enabled: !!branch,
  });
  const items = stock.data?.pages.flatMap(page => page.items) ?? [];
  return <Screen>
    <View style={layout.between}>
      <Heading>{t.stock}</Heading>
      <ThemeToggle />
    </View>
    <BranchSelector profile={profile} />
    {!branch ? <Card><Body>{t.chooseBranchFirst}</Body></Card> : <>
      {today?.stockValue != null ? <Hero compact>
        <View style={{ gap: 4, paddingRight: 96 }}>
          <Eyebrow tone={color.bannerMuted}>{t.stockValue}</Eyebrow>
          <Text style={{ color: color.onBanner, fontSize: 26, fontWeight: '800' }}>{money(today.stockValue)}</Text>
          <Text style={{ color: color.bannerMuted, fontSize: 13 }}>{t.fifoCost}</Text>
        </View>
      </Hero> : null}
      <Field label={t.searchProducts} maxLength={80} value={input} onChangeText={setInput}
        placeholder={t.searchProductsHint} />
      <Segmented label={t.stock} value={filter} change={setFilter} options={[
        { value: 'inStock', label: t.inStockFilter },
        { value: 'low', label: today?.lowStock ? `${t.lowStock} (${today.lowStock})` : t.lowStock },
        { value: 'all', label: t.all },
      ]} />
      {stock.isError ? <Card>
        <ErrorText>{t[errorMessage(stock.error)]}</ErrorText>
        <Button quiet label={t.retry} action={() => void stock.refetch()} />
      </Card> : null}
      {stock.isSuccess && !items.length ? <Card><Body>{filter === 'inStock' ? t.nothingInStock : t.noProducts}</Body></Card> : null}
      {items.length ? <Card style={{ paddingVertical: 6, gap: 0 }}>
        {items.map((item, index) => <View key={item.productId}>
          {index ? <Divider /> : null}
          <Pressable accessibilityRole="button" onPress={() => setOpen(item)}
            style={({ pressed }) => [layout.row, { minHeight: 58, opacity: pressed ? 0.7 : 1 }]}>
            <View style={layout.fill}>
              <Text style={{ color: color.text, fontWeight: '700', fontSize: 15 }}>{item.name}</Text>
              <View style={[layout.row, { gap: 6 }]}>
                <Text style={{ color: color.muted, fontSize: 12.5 }}>{item.code}</Text>
                {item.low ? <View style={[layout.row, { gap: 4 }]}>
                  <BellRing size={13} color={color.error} />
                  <Text style={{ color: color.error, fontSize: 12.5, fontWeight: '700' }}>{t.lowStock}</Text>
                </View> : null}
              </View>
            </View>
            <View style={{ alignItems: 'flex-end' }}>
              <Text style={{ color: item.quantity > 0 ? color.text : color.error, fontWeight: '800', fontSize: 15 }}>
                {quantity(item.quantity, item.unit)}
              </Text>
              {item.value != null ? <Text style={{ color: color.muted, fontSize: 12 }}>{money(item.value)}</Text> : null}
            </View>
          </Pressable>
        </View>)}
      </Card> : null}
      {stock.hasNextPage ? <Button quiet label={t.showMore} busy={stock.isFetchingNextPage}
        action={() => void stock.fetchNextPage()} /> : null}
    </>}
    {branch && open ? <Movements profile={profile} branchId={branch.id}
      item={items.find(item => item.productId === open.productId) ?? open} close={() => setOpen(undefined)} /> : null}
  </Screen>;
}
