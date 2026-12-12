import { Alert, Text, View } from 'react-native';
import CloudOff from 'lucide-react-native/icons/cloud-off';
import RefreshCw from 'lucide-react-native/icons/refresh-cw';
import type { Profile } from './api';
import { usePreferences, useUi } from './preferences';
import { discardBill, QueuedBill, retryBill, syncOutbox, useOutbox, useQueued } from './offline';
import { money, quantity, TradeKind } from './trade';
import { Body, Button, Card, Divider, ErrorText, layout } from './ui';

function time(value: string, timeZone: string, locale: string) {
  return new Intl.DateTimeFormat(locale, { dateStyle: 'short', timeStyle: 'short', timeZone }).format(new Date(value));
}

/** Bills saved on this phone for a branch: what is waiting, what the server refused and why, and a way to send now. */
export function WaitingBills({ profile, branchId, kind }: { profile: Profile; branchId: string; kind: TradeKind }) {
  const { t, color } = useUi();
  const language = usePreferences(state => state.language);
  const locale = language === 'ta' ? 'ta-IN' : 'en-IN';
  const items = useQueued(profile, branchId, kind);
  const syncing = useOutbox(state => state.syncing);
  const lastSync = useOutbox(state => state.lastSync);
  if (!items.length) return null;
  const confirmDiscard = (item: QueuedBill) => Alert.alert(t.confirmDiscardBill, undefined, [
    { text: t.cancel, style: 'cancel' },
    { text: t.discard, style: 'destructive', onPress: () => discardBill(item.id) },
  ]);
  return <Card style={{ gap: 10, borderColor: color.warning, borderWidth: 1 }}>
    <View style={layout.row}>
      <CloudOff color={color.warning} size={20} />
      <Text style={[layout.fill, { color: color.text, fontSize: 15.5, fontWeight: '800' }]}>
        {items.length} {t.billsWaiting}
      </Text>
    </View>
    <Body>{t.offlineHint}{lastSync ? ` ${t.lastSent} ${time(lastSync, profile.timeZone, locale)}.` : ''}</Body>
    {items.map(item => <View key={item.id} style={{ gap: 6 }}>
      <Divider />
      <View style={layout.between}>
        <View style={layout.fill}>
          <Text style={{ color: color.text, fontWeight: '700', fontSize: 15 }}>
            {item.partyName ?? (kind === 'sale' ? t.walkIn : t.noSupplier)}
          </Text>
          <Text style={{ color: color.muted, fontSize: 12.5 }}>
            {time(item.createdAt, profile.timeZone, locale)} · {item.lines.length} {t.items} · {item.failed ? t.notSent : t.waitingToSend}
          </Text>
        </View>
        <Text style={{ color: color.text, fontWeight: '800', fontSize: 15 }}>{money(item.total)}</Text>
      </View>
      {item.failed ? <>
        <ErrorText>{item.failed.shortages?.length ? `${t.notEnoughStock}\n${item.failed.shortages.map(shortage => {
          const line = item.lines.find(other => other.productId === shortage.productId);
          return line ? `${line.name}: ${quantity(shortage.available, line.unit)}` : null;
        }).filter(Boolean).join('\n')}` : t[item.failed.message]}</ErrorText>
        <View style={[layout.row, { gap: 8 }]}>
          <Button compact quiet label={t.retry} action={() => retryBill(item.id)} />
          <Button compact quiet label={t.discard} action={() => confirmDiscard(item)} />
        </View>
      </> : null}
    </View>)}
    {items.some(item => !item.failed) ? <Button compact tone="sage" label={t.sendNow} busy={syncing}
      action={() => void syncOutbox()} icon={<RefreshCw color={color.onSage} size={17} />} /> : null}
  </Card>;
}

/** One line for Home: how many bills wait on this phone. */
export function WaitingBanner({ profile }: { profile: Profile }) {
  const { t, color } = useUi();
  const count = useOutbox(state => state.items.filter(item => item.organizationId === profile.organizationId
    && item.userId === profile.id).length);
  const offline = useOutbox(state => state.offline);
  if (!count && !offline) return null;
  return <Card style={[layout.row, { borderColor: color.warning, borderWidth: 1 }]}>
    <CloudOff color={color.warning} size={20} />
    <Text style={[layout.fill, { color: color.text, fontSize: 14.5, fontWeight: '700' }]}>
      {count ? `${count} ${t.billsWaiting}` : t.offline}
    </Text>
  </Card>;
}
