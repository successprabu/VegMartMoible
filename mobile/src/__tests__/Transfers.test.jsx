import { fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { SafeAreaProvider } from 'react-native-safe-area-context';
import { api } from '../api';
import { usePreferences } from '../preferences';
import { TransferDetail } from '../Transfers';

jest.mock('../api', () => ({ ...jest.requireActual('../api'), api: jest.fn() }));
jest.setTimeout(30_000);

const metrics = {
  frame: { x: 0, y: 0, width: 390, height: 844 },
  insets: { top: 0, left: 0, right: 0, bottom: 0 },
};
const shop = { id: 'b2', code: 'SHOP', name: 'T. Nagar', address: null, canEdit: false };
const transfer = { id: 't1', number: 'T-00001', status: 'Dispatched', fromBranchId: 'b1', fromBranch: 'Koyambedu',
  toBranchId: 'b2', toBranch: 'T. Nagar', note: null, receiptNote: null, requestedBy: 'Owner',
  requestedAt: '2026-12-12T05:00:00Z', dispatchedBy: 'Owner', dispatchedAt: '2026-12-12T05:10:00Z', receivedBy: null,
  receivedAt: null, value: null, shortageValue: null,
  lines: [{ lineNumber: 1, productId: 'p1', productCode: 'BEANS', productName: 'Beans', unit: 'Kilogram', requested: 15,
    dispatched: 12, received: null, cost: null, shortage: null }] };

test('the receiving branch starts from what was sent and records what arrived', async () => {
  usePreferences.setState({ language: 'en' });
  api.mockImplementation(async () => transfer);
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity, staleTime: Infinity } } });
  const view = await render(<SafeAreaProvider initialMetrics={metrics}>
    <QueryClientProvider client={client}>
      <TransferDetail profile={{ id: 'u', organizationId: 'm', organizationName: 'Market', role: 'Staff',
        timeZone: 'Asia/Kolkata' }} branch={shop} id="t1" initial={transfer} close={() => {}} />
    </QueryClientProvider>
  </SafeAreaProvider>);
  expect(screen.getByDisplayValue('12')).toBeTruthy();
  await fireEvent.changeText(screen.getByLabelText('Quantity that arrived'), '13');
  await fireEvent.press(screen.getByRole('button', { name: 'Confirm received' }));
  expect(screen.getByText(/no more than was sent/)).toBeTruthy();
  await fireEvent.changeText(screen.getByLabelText('Quantity that arrived'), '11.5');
  await fireEvent.press(screen.getByRole('button', { name: 'Confirm received' }));
  await waitFor(() => expect(api).toHaveBeenCalledWith('/transfers/t1/receive', expect.anything()));
  const request = api.mock.calls.find(([path]) => path === '/transfers/t1/receive')[1];
  expect(JSON.parse(request.body)).toEqual({ note: null, lines: [{ lineNumber: 1, quantity: 11.5 }] });
  view.unmount();
  client.clear();
});
