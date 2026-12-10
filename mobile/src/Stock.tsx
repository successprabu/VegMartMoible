import { useEffect, useState } from 'react';
import { Pressable, Text, View } from 'react-native';
import { useInfiniteQuery } from '@tanstack/react-query';
import ArrowDownLeft from 'lucide-react-native/icons/arrow-down-left';
import ArrowUpRight from 'lucide-react-native/icons/arrow-up-right';
import { api, errorMessage, Profile } from './api';
import { BranchSelector, useWorkingBranch } from './Branches';
import { usePreferences, useUi } from './preferences';
import { money, Movement, quantity, StockItem, StockPage, tradeKey, useToday } from './trade';
import { Body, Button, Card, Divider, ErrorText, Eyebrow, Field, Heading, Hero, Screen, Sheet, ThemeToggle, layout } from './ui';

function Movements({ profile, branchId, item, close }: {
  profile: Profile; branchId: string; item: StockItem; close: () => void;
}) {
  const { t, color } = useUi();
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
    </Hero>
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
                {row.kind === 'Sale' ? t.sales : t.purchase} · {row.documentNumber}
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
  </Sheet>;
}

/** Stock tab: quantity and value on hand per product in the working branch, with each product's ledger. */
export function StockScreen({ profile }: { profile: Profile }) {
  const { t, color } = useUi();
  const branch = useWorkingBranch(profile);
  const today = useToday(profile, branch?.id).data;
  const [input, setInput] = useState('');
  const [search, setSearch] = useState('');
  const [inStock, setInStock] = useState(true);
  const [open, setOpen] = useState<StockItem>();
  useEffect(() => {
    const timer = setTimeout(() => setSearch(input.trim()), 250);
    return () => clearTimeout(timer);
  }, [input]);
  const stock = useInfiniteQuery({
    queryKey: [...tradeKey(profile, branch?.id ?? ''), 'stock', search, inStock],
    initialPageParam: null as string | null,
    queryFn: ({ pageParam, signal }) => {
      const params = new URLSearchParams();
      if (search) params.set('search', search);
      if (inStock) params.set('inStock', 'true');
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
      {today?.stockValue != null ? <Hero>
        <View style={{ gap: 6, paddingRight: 96, minHeight: 80 }}>
          <Eyebrow tone={color.bannerMuted}>{t.stockValue}</Eyebrow>
          <Text style={{ color: color.onBanner, fontSize: 32, fontWeight: '800' }}>{money(today.stockValue)}</Text>
          <Text style={{ color: color.bannerMuted, fontSize: 13.5 }}>{t.fifoCost}</Text>
        </View>
      </Hero> : null}
      <Field label={t.searchProducts} maxLength={80} value={input} onChangeText={setInput} />
      <Button quiet compact label={inStock ? t.showAllProducts : t.showInStock} action={() => setInStock(!inStock)} />
      {stock.isError ? <Card>
        <ErrorText>{t[errorMessage(stock.error)]}</ErrorText>
        <Button quiet label={t.retry} action={() => void stock.refetch()} />
      </Card> : null}
      {stock.isSuccess && !items.length ? <Card><Body>{inStock ? t.nothingInStock : t.noProducts}</Body></Card> : null}
      {items.length ? <Card style={{ paddingVertical: 6, gap: 0 }}>
        {items.map((item, index) => <View key={item.productId}>
          {index ? <Divider /> : null}
          <Pressable accessibilityRole="button" onPress={() => setOpen(item)}
            style={({ pressed }) => [layout.row, { minHeight: 58, opacity: pressed ? 0.7 : 1 }]}>
            <View style={layout.fill}>
              <Text style={{ color: color.text, fontWeight: '700', fontSize: 15 }}>{item.name}</Text>
              <Text style={{ color: color.muted, fontSize: 12.5 }}>{item.code}</Text>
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
    {branch && open ? <Movements profile={profile} branchId={branch.id} item={open} close={() => setOpen(undefined)} /> : null}
  </Screen>;
}
