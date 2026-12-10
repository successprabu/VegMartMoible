import { useState } from 'react';
import { Pressable, Text, View } from 'react-native';
import { useQuery } from '@tanstack/react-query';
import Building2 from 'lucide-react-native/icons/building-2';
import ChevronDown from 'lucide-react-native/icons/chevron-down';
import MapPin from 'lucide-react-native/icons/map-pin';
import Plus from 'lucide-react-native/icons/plus';
import { z } from 'zod';
import { api, Branch, errorMessage, Profile, queryClient, useSession } from './api';
import { useUi } from './preferences';
import { Body, Button, Card, ErrorText, Field, Heading, Row, Sheet, layout, radius } from './ui';
import type { Message } from './localization';

export const branchKey = (profile: Profile) => ['branches', profile.organizationId, profile.id] as const;

export function useBranches(profile: Profile) {
  return useQuery({ queryKey: branchKey(profile), queryFn: ({ signal }) => api<Branch[]>('/branches', { signal }) });
}

/** The branch that sales, purchases and stock work in: the selected one, or the only one available. */
export function useWorkingBranch(profile: Profile) {
  const { data } = useBranches(profile);
  const branchId = useSession(state => state.branchId);
  const branches = data ?? [];
  return branches.find(branch => branch.id === branchId)
    ?? (profile.role !== 'Owner' || branches.length === 1 ? branches[0] : undefined);
}

export function BranchSelector({ profile, onBanner }: { profile: Profile; onBanner?: boolean }) {
  const { t, color } = useUi();
  const { data } = useBranches(profile);
  const branches = data ?? [];
  const branchId = useSession(state => state.branchId);
  const selected = branches.find(branch => branch.id === branchId);
  const current = selected ?? (profile.role !== 'Owner' || branches.length === 1 ? branches[0] : undefined);
  const [open, setOpen] = useState(false);
  const select = (id: string | null) => {
    useSession.setState({ branchId: id });
    setOpen(false);
  };
  const label = current?.name ?? (profile.role === 'Owner' && branches.length ? t.allBranches : t.noBranch);
  return <>
    <Pressable accessibilityRole="button" accessibilityLabel={`${t.selectBranch}: ${label}`} onPress={() => setOpen(true)}
      style={({ pressed }) => [layout.row, {
        minHeight: 52, paddingLeft: 8, paddingRight: 16, borderRadius: radius.pill, borderWidth: 1, gap: 10,
        backgroundColor: onBanner ? color.glass : color.surface, borderColor: onBanner ? color.glassBorder : color.border,
        opacity: pressed ? 0.8 : 1, alignSelf: onBanner ? 'flex-start' : 'stretch',
      }]}>
      <View style={[layout.center, { width: 36, height: 36, borderRadius: 18, backgroundColor: onBanner ? color.sage : color.soft }]}>
        <MapPin size={17} color={onBanner ? color.onSage : color.primary} />
      </View>
      <Text numberOfLines={1} style={{ flexShrink: 1, flexGrow: onBanner ? 0 : 1, fontSize: 15, fontWeight: '700',
        color: onBanner ? color.onBanner : color.text }}>{label}</Text>
      <ChevronDown size={18} color={onBanner ? color.bannerMuted : color.muted} />
    </Pressable>
    {open ? <Sheet title={t.selectBranch} onClose={() => setOpen(false)}>
      {profile.role === 'Owner' && branches.length > 0 ?
        <Button quiet label={t.allBranches} action={() => select(null)} /> : null}
      {branches.map(branch => <Card key={branch.id} style={branch.id === current?.id ? { borderColor: color.primary } : undefined}>
        <Row label={branch.name} value={branch.code} action={() => select(branch.id)}
          icon={<Building2 color={color.primary} size={20} />} />
      </Card>)}
      {branches.length === 0 ? <Body>{t.emptyBranches}</Body> : null}
    </Sheet> : null}
  </>;
}

const details = z.object({
  name: z.string().trim().min(1).max(100),
  address: z.string().trim().max(300),
});
const branchCode = z.string().trim().max(24).regex(/^[a-z\d]+(?:-[a-z\d]+)*$/i);

function BranchEditor({ branch, profile, close }: { branch: Branch | null; profile: Profile; close: () => void }) {
  const { t } = useUi();
  const [name, setName] = useState(branch?.name ?? '');
  const [code, setCode] = useState(branch?.code ?? '');
  const [address, setAddress] = useState(branch?.address ?? '');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<Message>();
  async function save() {
    const fields = details.safeParse({ name, address });
    const identifier = branchCode.safeParse(code);
    if (!fields.success || !identifier.success) {
      setError('branchInputError');
      return;
    }
    setError(undefined);
    setBusy(true);
    try {
      const input = branch ? fields.data : { ...fields.data, code: identifier.data };
      await api(branch ? `/branches/${branch.id}` : '/branches',
        { method: branch ? 'PUT' : 'POST', body: JSON.stringify(input) });
      await queryClient.invalidateQueries({ queryKey: branchKey(profile) });
      close();
    } catch (failure) {
      setError(errorMessage(failure));
    } finally {
      setBusy(false);
    }
  }
  return <Sheet title={branch ? t.editBranch : t.addBranch} onClose={() => { if (!busy) close(); }}>
    <Card>
      <Field label={t.name} autoCapitalize="words" autoFocus maxLength={100} value={name} onChangeText={setName} />
      {branch ? null : <Field label={t.code} autoCapitalize="characters" autoCorrect={false}
        maxLength={24} value={code} onChangeText={setCode} />}
      <Field label={t.address} autoCapitalize="sentences" maxLength={300} value={address} onChangeText={setAddress} />
      {error ? <ErrorText>{t[error]}</ErrorText> : null}
      <Button label={t.save} action={() => void save()} busy={busy} />
    </Card>
  </Sheet>;
}

export function Branches({ profile, close }: { profile: Profile; close: () => void }) {
  const { t, color } = useUi();
  const query = useBranches(profile);
  const [edit, setEdit] = useState<Branch | null>();
  return <Sheet title={t.branches} onClose={close}>
    {profile.role === 'Owner' ?
      <Button label={t.addBranch} action={() => setEdit(null)} icon={<Plus color={color.onPrimary} size={20} />} /> : null}
    {query.isPending ? <Body>{t.loading}</Body> : null}
    {query.isError ? <Card>
      <ErrorText>{t[errorMessage(query.error)]}</ErrorText>
      <Button quiet label={t.retry} action={() => void query.refetch()} />
    </Card> : null}
    {query.data?.length === 0 ? <Card>
      <Heading size={19}>{t.emptyBranches}</Heading>
      <Body>{profile.role === 'Owner' ? t.emptyBranchesOwner : t.emptyBranchesStaff}</Body>
    </Card> : null}
    {query.data?.map(branch => <Card key={branch.id}>
      <Row label={branch.name} value={branch.address ? `${branch.code} · ${branch.address}` : branch.code}
        icon={<Building2 color={color.primary} size={21} />} action={branch.canEdit ? () => setEdit(branch) : undefined} />
    </Card>)}
    {edit !== undefined ? <BranchEditor branch={edit} profile={profile} close={() => setEdit(undefined)} /> : null}
  </Sheet>;
}
