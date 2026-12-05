import { useState } from 'react';
import { Alert, Switch, View } from 'react-native';
import { useInfiniteQuery } from '@tanstack/react-query';
import { z } from 'zod';
import { Account, api, Assignment, errorMessage, Profile, queryClient } from './api';
import { useBranches } from './Branches';
import { useUi } from './preferences';
import { Body, Button, Card, ErrorText, Field, Heading, Row, Sheet } from './ui';
import type { Message } from './localization';

const userKey = (profile: Profile) => ['users', profile.organizationId, profile.id] as const;
const roleName = { Owner: 'owner', Manager: 'manager', Staff: 'staff' } as const;
const pageSize = 50;
const createSchema = z.object({
  name: z.string().trim().min(1).max(100),
  login: z.string().trim().max(64).regex(/^[a-z\d]+(?:[._-][a-z\d]+)*$/i),
  password: z.string().min(12).max(128),
  role: z.enum(['Manager', 'Staff']),
});

function Toggle({ label, value, change }: { label: string; value: boolean; change: (value: boolean) => void }) {
  const { color } = useUi();
  return <View style={{ flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', minHeight: 48 }}>
    <View style={{ flex: 1 }}><Body>{label}</Body></View>
    <Switch value={value} accessibilityLabel={label} onValueChange={change}
      trackColor={{ true: color.primary, false: color.border }} />
  </View>;
}

function AccountEditor({ profile, account, close }: { profile: Profile; account: Account | null; close: () => void }) {
  const { t } = useUi();
  const branches = useBranches(profile);
  const [name, setName] = useState('');
  const [login, setLogin] = useState('');
  const [password, setPassword] = useState('');
  const [role, setRole] = useState<'Manager' | 'Staff'>('Staff');
  const [active, setActive] = useState(account?.active ?? true);
  const [assignments, setAssignments] = useState<Assignment[]>(account?.branches ?? []);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<Message>();

  async function save() {
    setError(undefined);
    const fields = createSchema.safeParse({ name, login, password, role });
    if (!account && !fields.success) {
      setError('accountInputError');
      return;
    }
    const input = account ? { active, branches: assignments } : { ...fields.data, branches: assignments };
    setBusy(true);
    try {
      await api(account ? `/users/${account.id}` : '/users',
        { method: account ? 'PUT' : 'POST', body: JSON.stringify(input) });
      await queryClient.invalidateQueries({ queryKey: userKey(profile) });
      close();
    } catch (failure) {
      setError(errorMessage(failure));
    } finally {
      setBusy(false);
    }
  }
  function submit() {
    if (account?.active && !active) {
      Alert.alert(t.confirmDeactivate, account.name, [
        { text: t.cancel, style: 'cancel' }, { text: t.save, style: 'destructive', onPress: () => void save() },
      ]);
    } else void save();
  }

  return <Sheet title={account ? t.editUser : t.addUser} onClose={() => { if (!busy) close(); }}>
    <Card>
      {account ? <>
        <Heading size={20}>{account.name}</Heading>
        <Toggle label={t.active} value={active} change={setActive} />
      </> : <>
        <Field label={t.name} autoCapitalize="words" maxLength={100} value={name} onChangeText={setName} />
        <Field label={t.login} autoCapitalize="none" autoCorrect={false} maxLength={64} value={login} onChangeText={setLogin} />
        <Field label={t.password} secureTextEntry autoComplete="new-password" maxLength={128}
          value={password} onChangeText={setPassword} />
        <Toggle label={t.manager} value={role === 'Manager'} change={on => setRole(on ? 'Manager' : 'Staff')} />
        <Body>{t.role} · {t[roleName[role]]}</Body>
      </>}
    </Card>
    <Heading size={20}>{t.permissions}</Heading>
    {branches.isError ? <ErrorText>{t[errorMessage(branches.error)]}</ErrorText> : null}
    {branches.data?.length === 0 ? <Body>{t.emptyBranches}</Body> : null}
    {branches.data?.map(branch => {
      const grant = assignments.find(item => item.branchId === branch.id);
      return <Card key={branch.id}>
        <Toggle label={branch.name} value={!!grant} change={on => setAssignments(current => on
          ? [...current, { branchId: branch.id, canEditBranch: false }]
          : current.filter(item => item.branchId !== branch.id))} />
        {grant ? <Toggle label={t.canEdit} value={grant.canEditBranch}
          change={on => setAssignments(current => current.map(item => item.branchId === branch.id
            ? { ...item, canEditBranch: on } : item))} /> : null}
      </Card>;
    })}
    {error ? <ErrorText>{t[error]}</ErrorText> : null}
    <Button label={t.save} action={submit} busy={busy} />
  </Sheet>;
}

export function Accounts({ profile, close }: { profile: Profile; close: () => void }) {
  const { t } = useUi();
  const [edit, setEdit] = useState<Account | null>();
  const query = useInfiniteQuery({
    queryKey: userKey(profile), initialPageParam: 0,
    queryFn: ({ pageParam, signal }) => api<Account[]>(`/users?offset=${pageParam}`, { signal }),
    getNextPageParam: (page, pages) => page.length === pageSize ? pages.length * pageSize : undefined,
  });
  return <Sheet title={t.users} onClose={close}>
    <Button label={t.addUser} action={() => setEdit(null)} />
    {query.isPending ? <Body>{t.loading}</Body> : null}
    {query.isError ? <Card>
      <ErrorText>{t[errorMessage(query.error)]}</ErrorText>
      <Button quiet label={t.retry} action={() => void query.refetch()} />
    </Card> : null}
    {query.data?.pages.flat().map(account => <Card key={account.id}>
      <Row label={account.name} value={`${account.login} · ${t[roleName[account.role]]} · ${account.active ? t.active : t.inactive}`}
        action={account.role === 'Owner' ? undefined : () => setEdit(account)} />
    </Card>)}
    {query.hasNextPage ? <Button quiet label={t.showMore} action={() => void query.fetchNextPage()}
      busy={query.isFetchingNextPage} /> : null}
    {edit !== undefined ? <AccountEditor account={edit} profile={profile} close={() => setEdit(undefined)} /> : null}
  </Sheet>;
}
