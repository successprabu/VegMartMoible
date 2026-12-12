import { fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { SafeAreaProvider } from 'react-native-safe-area-context';
import { api, useSession } from '../api';
import { TradeScreen } from '../Billing';
import { usePreferences } from '../preferences';
import { linePaise, toUnits } from '../trade';

jest.mock('../api', () => ({ ...jest.requireActual('../api'), api: jest.fn() }));
jest.mock('expo-crypto', () => ({ randomUUID: () => '0190b6f4-0000-7000-8000-000000000001' }));
jest.setTimeout(30_000);

const metrics = {
  frame: { x: 0, y: 0, width: 390, height: 844 },
  insets: { top: 0, left: 0, right: 0, bottom: 0 },
};

test('decimal entry is exact and line amounts round to paise like the API', () => {
  expect(toUnits('0.250', 3)).toBe(250);
  expect(toUnits('1,75', 3)).toBe(1750);
  expect(toUnits('1.0005', 3)).toBeNull();
  expect(toUnits('', 2)).toBeNull();
  expect(linePaise(250, 4250)).toBe(1063);
  expect(linePaise(2000, 5000, 500)).toBe(9500);
});

test('a cashier bills a decimal quantity paid in cash with one tap per step', async () => {
  usePreferences.setState({ language: 'en' });
  useSession.setState({ branchId: null });
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
  const branch = { id: 'b1', code: 'MAIN', name: 'Main market', address: null, canEdit: false };
  const tomato = { productId: 'p1', code: 'TOMATO', name: 'Tomato', unit: 'Kilogram', quantity: 12.5, value: null,
    retailPrice: 40, wholesalePrice: 35 };
  const posted = { id: 's1', number: 'S-00001', branchId: 'b1', partyId: null, partyName: null, businessDate: '2026-12-10',
    total: 60, paid: 60, balance: 0, transportCharges: null, costOfGoods: null, note: null, createdBy: 'Cashier',
    createdAt: '2026-12-10T10:00:00Z', payments: [{ mode: 'Cash', amount: 60 }], outstanding: 0, returns: [],
    lines: [{ productId: 'p1', productCode: 'TOMATO', productName: 'Tomato', unit: 'Kilogram', quantity: 1.5, rate: 40,
      discount: 0, amount: 60, cost: null, lineNumber: 1, returned: 0, returnedAmount: 0 }] };
  api.mockImplementation(async (path, init) => {
    if (path === '/branches') return [branch];
    if (path.endsWith('/today')) return { salesCount: 0, sales: 0, purchases: 0, purchaseCount: 0, grossProfit: null,
      creditSales: 0, creditPurchases: 0, transportCharges: 0, stockValue: null };
    if (path.startsWith('/branches/b1/stock')) return { items: [tomato], nextAfter: null };
    if ((path === '/branches/b1/sales' && init?.method === 'POST') || path === '/branches/b1/sales/s1') return posted;
    if (path.startsWith('/branches/b1/sales')) return { items: [], nextBefore: null };
    throw new Error(`Unexpected ${path}`);
  });
  await render(<SafeAreaProvider initialMetrics={metrics}>
    <QueryClientProvider client={client}>
      <TradeScreen profile={{ id: 'staff', organizationId: 'market', role: 'Staff', timeZone: 'Asia/Kolkata' }} kind="sale" />
    </QueryClientProvider>
  </SafeAreaProvider>);
  await fireEvent.press(await screen.findByRole('button', { name: 'New sale' }));
  await fireEvent.press(screen.getByRole('button', { name: 'Add item' }));
  await fireEvent.press(await screen.findByText('Tomato'));
  // A quantity chip fills the field in one tap, for the amounts a vegetable sale uses most.
  await fireEvent.press(screen.getByText('2 kg'));
  expect(screen.getByDisplayValue('2')).toBeTruthy();
  await fireEvent.changeText(screen.getByLabelText('Quantity'), '1.5');
  await fireEvent.press(screen.getByRole('button', { name: 'Save bill · ₹60.00' }));
  await waitFor(() => expect(api).toHaveBeenCalledWith('/branches/b1/sales', expect.objectContaining({ method: 'POST' })));
  const [, request] = api.mock.calls.find(([path, init]) => path === '/branches/b1/sales' && init?.method === 'POST');
  expect(JSON.parse(request.body)).toEqual({
    clientRequestId: '0190b6f4-0000-7000-8000-000000000001', customerId: null,
    lines: [{ productId: 'p1', quantity: 1.5, rate: 40, discount: 0 }],
    payments: [{ mode: 'Cash', amount: 60 }],
  });
  expect(await screen.findByText('S-00001')).toBeTruthy();
});
