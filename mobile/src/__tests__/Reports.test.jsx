import { render, screen, waitFor } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { SafeAreaProvider } from 'react-native-safe-area-context';
import { api } from '../api';
import { usePreferences } from '../preferences';
import { Reports } from '../Reports';

jest.mock('../api', () => ({ ...jest.requireActual('../api'), api: jest.fn() }));
jest.setTimeout(30_000);

const metrics = {
  frame: { x: 0, y: 0, width: 390, height: 844 },
  insets: { top: 0, left: 0, right: 0, bottom: 0 },
};
const day = (date, netSales) => ({ date, netSales, grossProfit: null, expenses: 0 });
const report = { from: '2026-12-06', to: '2026-12-12', branchId: null, receivable: 1200, payable: 800, stockValue: null,
  totals: { bills: 9, sales: 5400, salesReturns: 0, netSales: 5400, costOfGoods: null, grossProfit: null, expenses: 300,
    wastage: null, netProfit: null, purchases: 4000, purchaseReturns: 0, collections: 600, supplierPayments: 0 },
  days: [day('2026-12-10', 1000), day('2026-12-11', 2000), day('2026-12-12', 2400)],
  branches: [], topProducts: [{ productId: 'p1', name: 'Tomato', unit: 'Kilogram', quantity: 120, amount: 3000 }] };

test('staff see sales, a daily chart and best sellers but no profit figures', async () => {
  usePreferences.setState({ language: 'en' });
  api.mockImplementation(async path => path.startsWith('/reports/summary') ? report : []);
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity, staleTime: Infinity } } });
  const view = await render(<SafeAreaProvider initialMetrics={metrics}>
    <QueryClientProvider client={client}>
      <Reports profile={{ id: 'u', organizationId: 'm', organizationName: 'Market', role: 'Staff',
        timeZone: 'Asia/Kolkata' }} close={() => {}} />
    </QueryClientProvider>
  </SafeAreaProvider>);
  await waitFor(() => expect(screen.getByText(/Tomato/)).toBeTruthy());
  expect(api).toHaveBeenCalledWith(expect.stringMatching(/^\/reports\/summary\?from=\d{4}-\d\d-\d\d&to=/), expect.anything());
  expect(screen.queryByText('Gross profit')).toBeNull();
  expect(screen.queryByText('Net profit')).toBeNull();
  expect(screen.getByText('Sales by day')).toBeTruthy();
  view.unmount();
  client.clear();
});
