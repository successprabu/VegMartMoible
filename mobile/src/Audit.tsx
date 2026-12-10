import { useInfiniteQuery } from '@tanstack/react-query';
import { api, errorMessage, Profile } from './api';
import { usePreferences, useUi } from './preferences';
import { Body, Button, Card, ErrorText, Row, Sheet } from './ui';
import type { Message } from './localization';

type Entry = { id: string; action: string; actorName: string; entityName: string | null; createdAt: string };
type Page = { entries: Entry[]; nextBefore: string | null };
const labels: Record<string, Message> = {
  'branch.created': 'branchCreated',
  'branch.updated': 'branchUpdated',
  'user.created': 'userCreated',
  'user.updated': 'userUpdated',
  'product.created': 'productCreated',
  'product.updated': 'productUpdated',
  'category.created': 'categoryCreated',
  'category.updated': 'categoryUpdated',
  'party.created': 'partyCreated',
  'party.updated': 'partyUpdated',
  'sale.posted': 'salePosted',
  'purchase.posted': 'purchasePosted',
};
export function Audit({ profile, close }: { profile: Profile; close: () => void }) {
  const { t } = useUi();
  const language = usePreferences(state => state.language);
  const formatter = new Intl.DateTimeFormat(language === 'ta' ? 'ta-IN' : 'en-IN', {
    dateStyle: 'medium', timeStyle: 'short', timeZone: profile.timeZone,
  });
  const query = useInfiniteQuery({
    queryKey: ['audit', profile.organizationId, profile.id], initialPageParam: null as string | null,
    queryFn: ({ pageParam, signal }) => api<Page>(pageParam ? `/audit?before=${pageParam}` : '/audit', { signal }),
    getNextPageParam: page => page.nextBefore,
  });
  return <Sheet title={t.audit} onClose={close}>
    {query.isPending ? <Body>{t.loading}</Body> : null}
    {query.isError ? <Card>
      <ErrorText>{t[errorMessage(query.error)]}</ErrorText>
      <Button quiet label={t.retry} action={() => void query.refetch()} />
    </Card> : null}
    {query.data?.pages[0]?.entries.length === 0 ? <Body>{t.auditEmpty}</Body> : null}
    {query.data?.pages.flatMap(page => page.entries).map(entry => <Card key={entry.id}>
      <Row label={t[labels[entry.action] ?? 'auditEvent']}
        value={[entry.entityName, entry.actorName, formatter.format(new Date(entry.createdAt))].filter(Boolean).join(' · ')} />
    </Card>)}
    {query.hasNextPage ? <Button label={t.showMore} quiet busy={query.isFetchingNextPage}
      action={() => void query.fetchNextPage()} /> : null}
  </Sheet>;
}
