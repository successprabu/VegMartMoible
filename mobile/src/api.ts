import * as SecureStore from 'expo-secure-store';
import { QueryClient } from '@tanstack/react-query';
import { create } from 'zustand';
import type { Message } from './localization';

type Tokens = { accessToken: string; refreshToken: string };
export type Role = 'Owner' | 'Manager' | 'Staff';
export type Profile = { id: string; organizationId: string; organizationName: string; timeZone: string; name: string; role: Role };
export type Branch = { id: string; code: string; name: string; address: string | null; canEdit: boolean };
export type Assignment = { branchId: string; canEditBranch: boolean };
export type Account = { id: string; login: string; name: string; role: Role; active: boolean; branches: Assignment[] };
export type Credentials = { organization: string; login: string; password: string };

// Loaded data stays a day so the phone can keep it for opening the app without a connection.
export const queryClient = new QueryClient({
  defaultOptions: { queries: { staleTime: 30_000, gcTime: 24 * 60 * 60_000, retry: false } },
});

/** Run when the session ends, to remove anything kept on the phone for that account. */
export const onSessionEnd = new Set<() => void>();

export const useSession = create<{ profile: Profile | null; branchId: string | null }>(() => ({
  profile: null,
  branchId: null,
}));

export class ApiError extends Error {
  constructor(readonly status: number, readonly body?: unknown) {
    super(`Request failed (${status})`);
  }
}

export function errorMessage(error: unknown, login = false): Message {
  if (error instanceof ApiError) {
    if (error.status === 0) return 'configuration';
    if (error.status === 400) return 'invalidFields';
    if (error.status === 401) return login ? 'unauthorized' : 'sessionEnded';
    if (error.status === 403 || error.status === 404) return 'denied';
    if (error.status === 409) return 'conflict';
    if (error.status === 503) return 'busy';
  }
  if (error instanceof TypeError || (error instanceof Error && error.name === 'TimeoutError')) return 'unavailable';
  return 'genericError';
}

const baseUrl = process.env.EXPO_PUBLIC_API_URL?.replace(/\/+$/, '');
const key = 'vegmarket-refresh';
const profileKey = 'vegmarket-profile';
let accessToken: string | null = null;
let refreshing: Promise<void> | null = null;

async function request<T>(path: string, init: RequestInit = {}, token?: string): Promise<T> {
  if (!baseUrl || !/^https:\/\/[^/]+/i.test(baseUrl)) throw new ApiError(0);
  const response = await fetch(`${baseUrl}/api/v1${path}`, {
    ...init,
    signal: init.signal ? AbortSignal.any([init.signal, AbortSignal.timeout(15_000)]) : AbortSignal.timeout(15_000),
    headers: {
      Accept: 'application/json',
      ...(init.body ? { 'Content-Type': 'application/json' } : {}),
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
    },
  });
  if (!response.ok) {
    const problem = response.status === 409 ? await response.json().catch(() => undefined) : undefined;
    throw new ApiError(response.status, problem);
  }
  return response.status === 204 ? (undefined as T) : response.json();
}

async function store(tokens: Tokens) {
  await SecureStore.setItemAsync(key, tokens.refreshToken);
  accessToken = tokens.accessToken;
}

async function clear() {
  accessToken = null;
  useSession.setState({ profile: null, branchId: null });
  queryClient.clear();
  onSessionEnd.forEach(callback => callback());
  await SecureStore.deleteItemAsync(key);
  await SecureStore.deleteItemAsync(profileKey);
}

function refresh() {
  if (!refreshing) {
    refreshing = (async () => {
      const refreshToken = await SecureStore.getItemAsync(key);
      if (!refreshToken) throw new ApiError(401);
      try {
        await store(await request<Tokens>('/auth/refresh', { method: 'POST', body: JSON.stringify({ refreshToken }) }));
      } catch (error) {
        if (error instanceof ApiError && error.status === 401) await clear();
        throw error;
      }
    })().finally(() => { refreshing = null; });
  }
  return refreshing;
}

export async function api<T>(path: string, init?: RequestInit): Promise<T> {
  // An app opened offline has no access token yet: get one first.
  if (!accessToken) await refresh();
  const token = accessToken;
  if (!token) throw new ApiError(401);
  try {
    return await request<T>(path, init, token);
  } catch (error) {
    if (!(error instanceof ApiError) || error.status !== 401 || !accessToken) throw error;
  }
  if (token === accessToken) await refresh();
  return request<T>(path, init, accessToken ?? undefined);
}

async function loadProfile() {
  const profile = await api<Profile>('/auth/me');
  useSession.setState({ profile });
  await SecureStore.setItemAsync(profileKey, JSON.stringify(profile)).catch(() => {});
}

export async function restoreSession() {
  if (!await SecureStore.getItemAsync(key)) return;
  try {
    await refresh();
    await loadProfile();
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) return;
    // No connection: open with the account last seen on this phone and sign in again once online.
    const saved = errorMessage(error) === 'unavailable' ? await SecureStore.getItemAsync(profileKey) : null;
    if (!saved) throw error;
    useSession.setState({ profile: JSON.parse(saved) as Profile });
  }
}

export async function signIn(credentials: Credentials) {
  await store(await request<Tokens>('/auth/login', { method: 'POST', body: JSON.stringify(credentials) }));
  try {
    await loadProfile();
  } catch (error) {
    await clear();
    throw error;
  }
}

export async function signOut() {
  try {
    await api<void>('/auth/logout', { method: 'POST' });
  } catch (error) {
    if (!(error instanceof ApiError) || error.status !== 401) throw error;
  }
  await clear();
}
