import { useEffect, useMemo, useState } from 'react';
import { FlatList, View } from 'react-native';
import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import { z } from 'zod';
import { ApiError, api, errorMessage, Profile, queryClient } from './api';
import { asNumber, money, toUnits } from './trade';
import type { Message } from './localization';
import { useUi } from './preferences';
import { Body, Button, Card, ErrorText, Field, Row, Sheet, layout } from './ui';

const unitLabels = {
  Kilogram: 'kilogram', Gram: 'gram', Piece: 'piece', Bag: 'bag', Box: 'box', Bunch: 'bunch',
} as const;
type Unit = keyof typeof unitLabels;
type Category = { id: string; name: string };
type Product = { id: string; categoryId: string; name: string; code: string; unit: Unit; active: boolean;
  retailPrice: number | null; wholesalePrice: number | null };
type Page = { items: Product[]; nextAfter: string | null };
const categoriesKey = (profile: Profile) => ['categories', profile.organizationId, profile.id] as const;
const productsKey = (profile: Profile) => ['products', profile.organizationId, profile.id] as const;
const validName = z.string().trim().min(1);
const validCode = z.string().trim().max(32).regex(/^[a-z\d]+(?:[._-][a-z\d]+)*$/i);

function catalogError(error: unknown): Message {
  return error instanceof ApiError && error.status === 409 ? 'catalogConflict' : errorMessage(error);
}

function CategoryOptions({ categories, select, selected, close, allowAll }: {
  categories: Category[]; selected: string | null; select: (id: string | null) => void;
  close: () => void; allowAll?: boolean;
}) {
  const { t } = useUi();
  return <Sheet title={t.categories} onClose={close} scroll={false}>
    <FlatList data={categories} keyExtractor={category => category.id} contentContainerStyle={layout.content}
      ListHeaderComponent={allowAll ?
        <Button label={t.allCategories} quiet={selected !== null} action={() => select(null)} /> : undefined}
      renderItem={({ item }) => <Button label={item.name} quiet={item.id !== selected} action={() => select(item.id)} />} />
  </Sheet>;
}

function CategoryEditor({ category, profile, close }: {
  category: Category | null; profile: Profile; close: () => void;
}) {
  const { t } = useUi();
  const [name, setName] = useState(category?.name ?? '');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<Message>();
  async function save() {
    const parsed = validName.max(80).safeParse(name);
    if (!parsed.success) {
      setError('invalidCategory');
      return;
    }
    setError(undefined);
    setBusy(true);
    try {
      await api(category ? `/categories/${category.id}` : '/categories',
        { method: category ? 'PUT' : 'POST', body: JSON.stringify({ name: parsed.data }) });
      await queryClient.invalidateQueries({ queryKey: categoriesKey(profile) });
      close();
    } catch (failure) {
      setError(catalogError(failure));
    } finally {
      setBusy(false);
    }
  }
  return <Sheet title={category ? t.editCategory : t.addCategory} onClose={() => { if (!busy) close(); }}>
    <Card>
      <Field label={t.name} maxLength={80} value={name} onChangeText={setName} autoFocus />
      {error ? <ErrorText>{t[error]}</ErrorText> : null}
      <Button label={t.save} action={() => void save()} busy={busy} />
    </Card>
  </Sheet>;
}

function ManageCategories({ profile, categories, close }: { profile: Profile; categories: Category[]; close: () => void }) {
  const { t } = useUi();
  const [edit, setEdit] = useState<Category | null>();
  return <Sheet title={t.categories} onClose={close} scroll={false}>
    <FlatList data={categories} keyExtractor={category => category.id} contentContainerStyle={layout.content}
      ListHeaderComponent={<Button label={t.addCategory} action={() => setEdit(null)} />}
      ListEmptyComponent={<Body>{t.noCategories}</Body>}
      renderItem={({ item }) => <Card><Row label={item.name} action={() => setEdit(item)} /></Card>} />
    {edit !== undefined ? <CategoryEditor profile={profile} category={edit} close={() => setEdit(undefined)} /> : null}
  </Sheet>;
}

function ProductEditor({ product, profile, categories, close }: {
  product: Product | null; profile: Profile; categories: Category[]; close: () => void;
}) {
  const { t } = useUi();
  const [name, setName] = useState(product?.name ?? '');
  const [code, setCode] = useState(product?.code ?? '');
  const [categoryId, setCategoryId] = useState<string | null>(product?.categoryId ?? categories[0]?.id ?? null);
  const [unit, setUnit] = useState<Unit>(product?.unit ?? 'Kilogram');
  const [active, setActive] = useState(product?.active ?? true);
  const [retail, setRetail] = useState(product?.retailPrice?.toFixed(2) ?? '');
  const [wholesale, setWholesale] = useState(product?.wholesalePrice?.toFixed(2) ?? '');
  const [chooser, setChooser] = useState<'category' | 'unit'>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<Message>();
  async function save() {
    const parsedName = validName.max(100).safeParse(name);
    const parsedCode = validCode.safeParse(code);
    if (!parsedName.success || !parsedCode.success || !categoryId) {
      setError('invalidProduct');
      return;
    }
    const retailPrice = retail.trim() ? toUnits(retail, 2) : undefined;
    const wholesalePrice = wholesale.trim() ? toUnits(wholesale, 2) : undefined;
    if (retailPrice === null || wholesalePrice === null) {
      setError('invalidAmounts');
      return;
    }
    setError(undefined);
    setBusy(true);
    try {
      const data = { name: parsedName.data, categoryId,
        retailPrice: retailPrice === undefined ? null : asNumber(retailPrice, 2),
        wholesalePrice: wholesalePrice === undefined ? null : asNumber(wholesalePrice, 2) };
      await api(product ? `/products/${product.id}` : '/products', {
        method: product ? 'PUT' : 'POST',
        body: JSON.stringify(product ? { ...data, active } : { ...data, code: parsedCode.data, unit }),
      });
      await queryClient.invalidateQueries({ queryKey: productsKey(profile) });
      close();
    } catch (failure) {
      setError(catalogError(failure));
    } finally {
      setBusy(false);
    }
  }
  return <Sheet title={product ? t.editProduct : t.addProduct} onClose={() => { if (!busy) close(); }}>
    <Card>
      <Field label={t.name} maxLength={100} value={name} onChangeText={setName} />
      {product ? <Row label={t.productCode} value={code} /> :
        <Field label={t.productCode} maxLength={32} value={code} onChangeText={setCode}
          autoCorrect={false} autoCapitalize="characters" />}
      <Row label={t.category} value={categories.find(category => category.id === categoryId)?.name}
        action={() => setChooser('category')} />
      <Row label={t.unit} value={t[unitLabels[unit]]} action={product ? undefined : () => setChooser('unit')} />
      <Field label={t.retailPrice} keyboardType="decimal-pad" value={retail} onChangeText={setRetail} placeholder="0.00" />
      <Field label={t.wholesalePrice} keyboardType="decimal-pad" value={wholesale} onChangeText={setWholesale}
        placeholder="0.00" />
      {product ? <Row label={active ? t.active : t.inactive} action={() => setActive(!active)} /> : null}
      {error ? <ErrorText>{t[error]}</ErrorText> : null}
      <Button label={t.save} action={() => void save()} busy={busy} />
    </Card>
    {chooser === 'category' ? <CategoryOptions categories={categories} selected={categoryId}
      close={() => setChooser(undefined)} select={id => { setCategoryId(id); setChooser(undefined); }} /> : null}
    {chooser === 'unit' ? <Sheet title={t.unit} onClose={() => setChooser(undefined)}>
      {(Object.keys(unitLabels) as Unit[]).map(item => <Button key={item} label={t[unitLabels[item]]} quiet={item !== unit}
        action={() => { setUnit(item); setChooser(undefined); }} />)}
    </Sheet> : null}
  </Sheet>;
}

export function Catalog({ profile, close }: { profile: Profile; close: () => void }) {
  const { t } = useUi();
  const owner = profile.role === 'Owner';
  const [input, setInput] = useState('');
  const [search, setSearch] = useState('');
  const [categoryId, setCategoryId] = useState<string | null>(null);
  const [dialog, setDialog] = useState<'filter' | 'categories'>();
  const [edit, setEdit] = useState<Product | null>();
  useEffect(() => {
    const timer = setTimeout(() => setSearch(input.trim()), 250);
    return () => clearTimeout(timer);
  }, [input]);
  const categories = useQuery({
    queryKey: categoriesKey(profile),
    queryFn: ({ signal }) => api<Category[]>('/categories', { signal }),
  });
  const byId = useMemo(() => new Map(categories.data?.map(category => [category.id, category.name])), [categories.data]);
  const products = useInfiniteQuery({
    queryKey: [...productsKey(profile), search, categoryId], initialPageParam: null as string | null,
    queryFn: ({ pageParam, signal }) => {
      const params = new URLSearchParams();
      if (search) params.set('search', search);
      if (categoryId) params.set('categoryId', categoryId);
      if (pageParam) params.set('after', pageParam);
      return api<Page>(`/products?${params.toString()}`, { signal });
    },
    getNextPageParam: page => page.nextAfter,
  });
  const failure = categories.error ?? products.error;
  return <Sheet title={t.products} onClose={close} scroll={false}>
    <FlatList data={products.data?.pages.flatMap(page => page.items)} keyExtractor={item => item.id}
      keyboardShouldPersistTaps="handled" contentContainerStyle={layout.content}
      ListHeaderComponent={<View style={{ gap: 12 }}>
        <Field label={t.searchProducts} maxLength={80} value={input} onChangeText={setInput} />
        <Button quiet label={categoryId ? byId.get(categoryId) ?? t.category : t.allCategories}
          action={() => setDialog('filter')} />
        {owner ? <Button quiet label={t.categories} action={() => setDialog('categories')} /> : null}
        {owner && categories.data?.length ? <Button label={t.addProduct} action={() => setEdit(null)} /> : null}
        {owner && categories.data?.length === 0 ? <Body>{t.noCategories}</Body> : null}
        {failure ? <Card>
          <ErrorText>{t[catalogError(failure)]}</ErrorText>
          <Button label={t.retry} quiet action={() => {
            if (categories.isError) void categories.refetch();
            if (products.isError) void products.refetch();
          }} />
        </Card> : null}
      </View>}
      ListEmptyComponent={products.isPending ? <Body>{t.loading}</Body> :
        products.isSuccess ? <Body>{t.noProducts}</Body> : undefined}
      renderItem={({ item }) => <Card>
        <Row label={item.name} value={[item.code, byId.get(item.categoryId), t[unitLabels[item.unit]],
          item.retailPrice != null ? money(item.retailPrice) : null, item.active ? null : t.inactive].filter(Boolean).join(' · ')} action={owner ? () => setEdit(item) : undefined} />
      </Card>}
      ListFooterComponent={products.hasNextPage ? <Button label={t.showMore} quiet busy={products.isFetchingNextPage}
        action={() => void products.fetchNextPage()} /> : undefined} />
    {dialog === 'filter' ? <CategoryOptions selected={categoryId} categories={categories.data ?? []}
      allowAll close={() => setDialog(undefined)} select={id => { setCategoryId(id); setDialog(undefined); }} /> : null}
    {dialog === 'categories' ? <ManageCategories profile={profile} categories={categories.data ?? []}
      close={() => setDialog(undefined)} /> : null}
    {edit !== undefined ? <ProductEditor product={edit} profile={profile} categories={categories.data ?? []}
      close={() => setEdit(undefined)} /> : null}
  </Sheet>;
}
