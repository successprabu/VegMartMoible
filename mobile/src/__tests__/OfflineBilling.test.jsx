import { fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { SafeAreaProvider } from 'react-native-safe-area-context';
import { api, useSession } from '../api';
import { TradeScreen } from '../Billing';
import { useOutbox } from '../offline';
import { usePreferences } from '../preferences';

jest.mock('../api', () => ({ ...jest.requireActual('../api'), api: jest.fn() }));
jest.mock('expo-crypto', () => ({ randomUUID: () => '0190b6f4-0000-7000-8000-0000000000aa' }));
jest.setTimeout(30_000);

const metrics = {
  frame: { x: 0, y: 0, width: 390, height: 844 },
  insets: { top: 0, left: 0, right: 0, bottom: 0 },
};
const profile = { id: 'staff', organizationId: 'market', organizationName: 'Market', name: 'Kavi', role: 'Staff',
  timeZone: 'Asia/Kolkata' };
const branch = { id: 'b1', code: 'MAIN', name: 'Main market', address: null, canEdit: false };
const tomato = { productId: 'p1', code: 'TOMATO', name: 'Tomato', unit: 'Kilogram', quantity: 10, value: null,
  retailPrice: 40, wholesalePrice: 35 };

test('a bill made without a connection waits on the phone and is sent once the connection is back', async () => {
  usePreferences.setState({ language: 'en' });
  useSession.setState({ profile, branchId: null });
  let online = true;
  const posts = [];
  api.mockImplementation(async (path, init) => {
    if (init?.method === 'POST') {
      posts.push(JSON.parse(init.body));
      if (!online) throw new TypeError('Network request failed');
      return { id: 's1' };
    }
    if (!online && path.startsWith('/branches/b1/stock')) throw new TypeError('Network request failed');
    if (path === '/branches') return [branch];
    if (path.endsWith('/today')) return { salesCount: 0, sales: 0 };
    if (path.startsWith('/branches/b1/stock')) return { items: [tomato], nextAfter: null };
    if (path.startsWith('/branches/b1/sales')) return { items: [], nextBefore: null };
    throw new Error(`Unexpected ${path}`);
  });
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
  const view = await render(<SafeAreaProvider initialMetrics={metrics}>
    <QueryClientProvider client={client}><TradeScreen profile={profile} kind="sale" /></QueryClientProvider>
  </SafeAreaProvider>);
  await fireEvent.press(await screen.findByRole('button', { name: 'New sale' }));
  online = false;
  await fireEvent.press(screen.getByRole('button', { name: 'Add item' }));
  await fireEvent.changeText(screen.getByLabelText('Search by name or code'), 'tom');
  // The search cannot reach the server, so the picker falls back to the products saved on the phone.
  expect(await screen.findByText(/showing products saved on this phone/)).toBeTruthy();
  await fireEvent.press(screen.getByText('Tomato'));
  await fireEvent.changeText(screen.getByLabelText('Quantity'), '4');
  await fireEvent.press(screen.getByRole('button', { name: 'Save bill · ₹160.00' }));
  expect(await screen.findByText(/The bill is saved on this phone/)).toBeTruthy();
  expect(screen.getByText('1 bills waiting to send')).toBeTruthy();
  expect(useOutbox.getState().items[0].lines).toEqual([{ productId: 'p1', name: 'Tomato', unit: 'Kilogram', quantity: 4 }]);

  online = true;
  await fireEvent.press(screen.getByRole('button', { name: 'Send now' }));
  await waitFor(() => expect(useOutbox.getState().items).toHaveLength(0));
  expect(posts).toHaveLength(2);
  // Same bill and request id, now with the time it was made so it lands on that day.
  expect(posts[1]).toEqual({ ...posts[0], billedAt: expect.any(String) });
  expect(posts[1].clientRequestId).toBe('0190b6f4-0000-7000-8000-0000000000aa');
  view.unmount();
  client.clear();
});
