import { useEffect, useState } from 'react';
import { FlatList, View } from 'react-native';
import { useQuery } from '@tanstack/react-query';
import Plus from 'lucide-react-native/icons/plus';
import UserRound from 'lucide-react-native/icons/user-round';
import { z } from 'zod';
import { api, errorMessage, Profile, queryClient } from './api';
import type { Message } from './localization';
import { useUi } from './preferences';
import { money, Party, PartyKind, partiesKey } from './trade';
import { Body, Button, Card, ErrorText, Field, Row, Sheet, layout } from './ui';
import { PartyAccount } from './PartyAccount';

const details = z.object({
  name: z.string().trim().min(1).max(100),
  phone: z.string().trim().regex(/^(\+?[0-9 ]{6,20})?$/),
  address: z.string().trim().max(300),
});

export function useParties(profile: Profile, kind: PartyKind, search: string) {
  return useQuery({
    queryKey: [...partiesKey(profile), kind, search],
    queryFn: ({ signal }) => api<Party[]>(`/parties?kind=${kind}${search ? `&search=${encodeURIComponent(search)}` : ''}`,
      { signal }),
  });
}

function useDebounced(input: string) {
  const [value, setValue] = useState('');
  useEffect(() => {
    const timer = setTimeout(() => setValue(input.trim()), 250);
    return () => clearTimeout(timer);
  }, [input]);
  return value;
}

export function PartyEditor({ profile, kind, party, close, saved }: {
  profile: Profile; kind: PartyKind; party: Party | null; close: () => void; saved?: (party: Party) => void;
}) {
  const { t } = useUi();
  const [name, setName] = useState(party?.name ?? '');
  const [phone, setPhone] = useState(party?.phone ?? '');
  const [address, setAddress] = useState(party?.address ?? '');
  const [active, setActive] = useState(party?.active ?? true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<Message>();
  async function save() {
    const fields = details.safeParse({ name, phone, address });
    if (!fields.success) {
      setError('invalidParty');
      return;
    }
    setError(undefined);
    setBusy(true);
    try {
      const body = { name: fields.data.name, phone: fields.data.phone || null, address: fields.data.address || null };
      const result = party
        ? await api<void>(`/parties/${party.id}`, { method: 'PUT', body: JSON.stringify({ ...body, active }) })
        : await api<Party>('/parties', { method: 'POST', body: JSON.stringify({ ...body, kind }) });
      await queryClient.invalidateQueries({ queryKey: partiesKey(profile) });
      if (result) saved?.(result);
      close();
    } catch (failure) {
      setError(errorMessage(failure));
    } finally {
      setBusy(false);
    }
  }
  const title = party ? t.editDetails : kind === 'Customer' ? t.addCustomer : t.addSupplier;
  return <Sheet title={title} onClose={() => { if (!busy) close(); }}>
    <Card>
      <Field label={t.name} autoCapitalize="words" maxLength={100} value={name} onChangeText={setName} autoFocus={!party} />
      <Field label={t.phone} keyboardType="phone-pad" maxLength={20} value={phone} onChangeText={setPhone} />
      <Field label={t.address} maxLength={300} value={address} onChangeText={setAddress} />
      {party ? <Row label={active ? t.active : t.inactive} action={() => setActive(!active)} /> : null}
      {error ? <ErrorText>{t[error]}</ErrorText> : null}
      <Button label={t.save} action={() => void save()} busy={busy} />
    </Card>
  </Sheet>;
}

/** Customer or supplier list. With `pick`, tapping a row chooses it for a bill instead of editing it. */
export function Parties({ profile, kind, close, pick }: {
  profile: Profile; kind: PartyKind; close: () => void; pick?: (party: Party | null) => void;
}) {
  const { t, color } = useUi();
  const [input, setInput] = useState('');
  const search = useDebounced(input);
  const query = useParties(profile, kind, search);
  const [edit, setEdit] = useState<Party | null>();
  const [account, setAccount] = useState<Party>();
  const customers = kind === 'Customer';
  const balanceLabel = customers ? t.receivable : t.payable;
  const rows = pick ? query.data?.filter(party => party.active) : query.data;
  return <Sheet title={customers ? t.customers : t.suppliers} onClose={close} scroll={false}>
    <FlatList data={rows} keyExtractor={item => item.id} keyboardShouldPersistTaps="handled"
      contentContainerStyle={layout.content}
      ListHeaderComponent={<View style={{ gap: 12 }}>
        <Field label={t.searchNamePhone} maxLength={80} value={input} onChangeText={setInput} />
        <Button label={customers ? t.addCustomer : t.addSupplier} action={() => setEdit(null)}
          icon={<Plus color={color.onPrimary} size={20} />} />
        {pick ? <Button quiet label={customers ? t.walkIn : t.noSupplier} action={() => pick(null)} /> : null}
        {query.isError ? <Card>
          <ErrorText>{t[errorMessage(query.error)]}</ErrorText>
          <Button quiet label={t.retry} action={() => void query.refetch()} />
        </Card> : null}
      </View>}
      ListEmptyComponent={query.isPending ? <Body>{t.loading}</Body> : query.isSuccess ? <Body>{t.noParties}</Body> : undefined}
      renderItem={({ item }) => <Card>
        <Row label={item.name} icon={<UserRound color={color.primary} size={20} />}
          value={[item.phone, item.balance ? `${balanceLabel} ${money(item.balance)}` : null,
            item.active ? null : t.inactive].filter(Boolean).join(' · ')}
          action={pick ? () => pick(item) : () => setAccount(item)} />
      </Card>} />
    {edit !== undefined ? <PartyEditor profile={profile} kind={kind} party={edit} close={() => setEdit(undefined)}
      saved={party => pick?.(party)} /> : null}
    {account ? <PartyAccount profile={profile} party={account} close={() => setAccount(undefined)} /> : null}
  </Sheet>;
}
