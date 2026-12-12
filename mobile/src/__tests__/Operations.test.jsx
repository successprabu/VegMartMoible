import { fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { SafeAreaProvider } from 'react-native-safe-area-context';
import { api, useSession } from '../api';
import { DailyClosingScreen } from '../Operations';
import { usePreferences } from '../preferences';

jest.mock('../api', () => ({ ...jest.requireActual('../api'), api: jest.fn() }));
jest.setTimeout(30_000);

const metrics = {
  frame: { x: 0, y: 0, width: 390, height: 844 },
  insets: { top: 0, left: 0, right: 0, bottom: 0 },
};
const profile = { id: 'u', organizationId: 'm', organizationName: 'Market', role: 'Staff', timeZone: 'Asia/Kolkata' };
const day = { businessDate: '2026-12-12', openingCash: 500, cashSales: 2000, cashCollections: 300, cashPurchaseRefunds: 0,
  cashSaleRefunds: 50, cashPurchases: 1200, cashSupplierPayments: 0, cashExpenses: 150, expectedCash: 1400,
  changed: false, closing: null };

test('the closing shows the expected cash and the shortfall as the cashier types the count', async () => {
  usePreferences.setState({ language: 'en' });
  useSession.setState({ branchId: 'b1' });
  api.mockImplementation(async path => {
    if (path === '/branches') return [{ id: 'b1', code: 'MAIN', name: 'Koyambedu', address: null, canEdit: false }];
    if (path === '/branches/b1/closing') return day;
    return {};
  });
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
  const view = await render(<SafeAreaProvider initialMetrics={metrics}>
    <QueryClientProvider client={client}><DailyClosingScreen profile={profile} close={() => {}} /></QueryClientProvider>
  </SafeAreaProvider>);
  await waitFor(() => expect(screen.getAllByText('₹1,400.00').length).toBeGreaterThan(0));
  expect(screen.getByText('− ₹1,200.00')).toBeTruthy();
  await fireEvent.changeText(screen.getByLabelText('Cash counted in the drawer ₹'), '1380');
  expect(screen.getByText('Cash short by ₹20.00')).toBeTruthy();
  await fireEvent.press(screen.getByRole('button', { name: 'Close the day' }));
  await waitFor(() => expect(api).toHaveBeenCalledWith('/branches/b1/closing', expect.objectContaining({ method: 'POST' })));
  const request = api.mock.calls.find(([path, init]) => path === '/branches/b1/closing' && init?.method === 'POST')[1];
  expect(JSON.parse(request.body)).toEqual({ countedCash: 1380, takenOut: 0, note: null });
  view.unmount();
  client.clear();
});
