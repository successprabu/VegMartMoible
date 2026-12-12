import { useEffect } from 'react';
import { AppState } from 'react-native';
import { File, Paths } from 'expo-file-system';
import type { PersistedClient, Persister } from '@tanstack/query-persist-client-core';
import { create } from 'zustand';
import { ApiError, api, errorMessage, onSessionEnd, Profile, useSession } from './api';
import type { Message } from './localization';
import { afterPosting, TradeKind, Unit } from './trade';

/** Small JSON files in the app's private documents folder. Failures are ignored: offline data is a convenience. */
async function readJson<T>(name: string): Promise<T | undefined> {
  try {
    const file = new File(Paths.document, name);
    return file.exists ? JSON.parse(await file.text()) as T : undefined;
  } catch {
    return undefined;
  }
}

async function writeJson(name: string, value: unknown) {
  try {
    await new File(Paths.document, name).write(JSON.stringify(value));
  } catch {
    // The next change writes again.
  }
}

function removeJson(name: string) {
  try {
    const file = new File(Paths.document, name);
    if (file.exists) file.delete();
  } catch {
    // Nothing to remove.
  }
}

/** True when the request never got an answer: no network, or the server did not reply in time. */
export const isOffline = (error: unknown) => errorMessage(error) === 'unavailable';

const cacheFile = 'vegmart-cache.json';
let pending: PersistedClient | undefined;
let timer: ReturnType<typeof setTimeout> | undefined;

/**
 * Keeps the last loaded branches, products, stock, bills and totals on the phone, so the app opens and shows them
 * without a connection. Writes at most once a second.
 */
export const cachePersister: Persister = {
  persistClient(client) {
    pending = client;
    timer ??= setTimeout(() => {
      timer = undefined;
      if (pending) void writeJson(cacheFile, pending);
    }, 1000);
  },
  restoreClient: () => readJson<PersistedClient>(cacheFile),
  removeClient() {
    pending = undefined;
    if (timer) clearTimeout(timer);
    timer = undefined;
    removeJson(cacheFile);
  },
};

onSessionEnd.add(() => cachePersister.removeClient());

export type QueuedLine = { productId: string; name: string; unit: Unit; quantity: number };
export type QueuedBill = {
  id: string; organizationId: string; userId: string; branchId: string; kind: TradeKind; body: Record<string, unknown>;
  total: number; partyName: string | null; lines: QueuedLine[]; createdAt: string;
  failed?: { message: Message; shortages?: { productId: string; available: number }[] };
};

type Outbox = { items: QueuedBill[]; loaded: boolean; syncing: boolean; offline: boolean; lastSync: string | null };
const outboxFile = 'vegmart-outbox.json';

/** Bills saved on the phone while offline, in the order they were made. */
export const useOutbox = create<Outbox>(() => ({ items: [], loaded: false, syncing: false, offline: false, lastSync: null }));

let loading: Promise<void> | undefined;
function loadOutbox() {
  loading ??= readJson<QueuedBill[]>(outboxFile).then(saved => {
    useOutbox.setState(state => ({ loaded: true, items: [...(saved ?? []), ...state.items.filter(item =>
      !saved?.some(other => other.id === item.id))] }));
  });
  return loading;
}

function change(update: (items: QueuedBill[]) => QueuedBill[]) {
  useOutbox.setState(state => ({ items: update(state.items) }));
  void writeJson(outboxFile, useOutbox.getState().items);
}

/** Saves a bill that could not reach the server. It keeps its request id, so sending it twice posts it once. */
export async function queueBill(bill: Omit<QueuedBill, 'createdAt'>) {
  await loadOutbox();
  useOutbox.setState({ offline: true });
  change(items => [...items.filter(item => item.id !== bill.id), { ...bill, createdAt: new Date().toISOString() }]);
}

export function discardBill(id: string) {
  change(items => items.filter(item => item.id !== id));
}

export function retryBill(id: string) {
  change(items => items.map(item => item.id === id ? { ...item, failed: undefined } : item));
  void syncOutbox();
}

/** Marks the connection as working again after any successful request made while offline. */
export function markOnline() {
  if (useOutbox.getState().offline) useOutbox.setState({ offline: false });
}

let running: Promise<void> | undefined;

/** Sends waiting bills one at a time, oldest first. Stops at the first network failure and tries again later. */
export function syncOutbox() {
  running ??= send().finally(() => { running = undefined; });
  return running;
}

async function send() {
  await loadOutbox();
  const profile = useSession.getState().profile;
  if (!profile) return;
  const mine = (item: QueuedBill) => item.organizationId === profile.organizationId && item.userId === profile.id;
  const waiting = useOutbox.getState().items.filter(item => mine(item) && !item.failed);
  if (!waiting.length) return;
  useOutbox.setState({ syncing: true });
  const branches = new Set<string>();
  try {
    for (const item of waiting) {
      try {
        await api(`/branches/${item.branchId}/${item.kind === 'sale' ? 'sales' : 'purchases'}`,
          { method: 'POST', body: JSON.stringify(item.body) });
        branches.add(item.branchId);
        change(items => items.filter(other => other.id !== item.id));
        useOutbox.setState({ offline: false, lastSync: new Date().toISOString() });
      } catch (error) {
        if (isOffline(error)) {
          useOutbox.setState({ offline: true });
          break;
        }
        if (error instanceof ApiError && (error.status === 401 || error.status === 503 || error.status === 0)) break;
        const shortages = error instanceof ApiError && error.status === 409
          ? (error.body as { shortages?: { productId: string; available: number }[] } | undefined)?.shortages
          : undefined;
        change(items => items.map(other => other.id === item.id
          ? { ...other, failed: { message: errorMessage(error), shortages } } : other));
      }
    }
  } finally {
    useOutbox.setState({ syncing: false });
    await Promise.all([...branches].map(branchId => afterPosting(profile, branchId)));
  }
}

/** Bills of this user waiting for a branch, newest first. */
export function useQueued(profile: Profile, branchId: string | undefined, kind?: TradeKind) {
  const items = useOutbox(state => state.items);
  return items.filter(item => item.organizationId === profile.organizationId && item.userId === profile.id
    && item.branchId === branchId && (!kind || item.kind === kind)).reverse();
}

export function waitingCount(profile: Profile) {
  return useOutbox.getState().items.filter(item => item.organizationId === profile.organizationId
    && item.userId === profile.id).length;
}

/** Sends waiting bills when the app opens, when it comes back to the front, and every 30 seconds while any wait. */
export function useOutboxSync(profile: Profile) {
  useEffect(() => {
    void loadOutbox().then(syncOutbox);
    const subscription = AppState.addEventListener('change', state => { if (state === 'active') void syncOutbox(); });
    const timer = setInterval(() => {
      if (useOutbox.getState().items.some(item => !item.failed)) void syncOutbox();
    }, 30_000);
    return () => {
      subscription.remove();
      clearInterval(timer);
    };
  }, [profile.id]);
}
