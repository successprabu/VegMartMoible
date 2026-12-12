import { fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { SafeAreaProvider } from 'react-native-safe-area-context';
import { api } from '../api';
import { strings } from '../localization';
import { SettlementComposer } from '../PartyAccount';
import { usePreferences } from '../preferences';
import { receiptHtml, statementHtml } from '../share';

jest.mock('../api', () => ({ ...jest.requireActual('../api'), api: jest.fn() }));
jest.mock('expo-crypto', () => ({ randomUUID: () => '0190b6f4-0000-7000-8000-000000000003' }));
jest.setTimeout(30_000);

const metrics = {
  frame: { x: 0, y: 0, width: 390, height: 844 },
  insets: { top: 0, left: 0, right: 0, bottom: 0 },
};
const branch = { id: 'b1', code: 'MAIN', name: 'Koyambedu', address: null, canEdit: false };
const profile = { id: 'u', organizationId: 'm', organizationName: 'Market', role: 'Staff', timeZone: 'Asia/Kolkata' };

function renderComposer(posted) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<SafeAreaProvider initialMetrics={metrics}>
    <QueryClientProvider client={client}>
      <SettlementComposer profile={profile} branch={branch} party={{ id: 'c1', name: 'Hotel & Mess', kind: 'Customer' }}
        billId="s1" owed={590} close={() => {}} posted={posted} />
    </QueryClientProvider>
  </SafeAreaProvider>);
}

test('collecting starts at the full balance in cash and settles the bill it was opened from', async () => {
  usePreferences.setState({ language: 'en' });
  const posted = jest.fn();
  api.mockImplementation(async () => ({ id: 'x', number: 'RC-00001' }));
  await renderComposer(posted);
  await fireEvent.press(screen.getByRole('button', { name: 'Save · ₹590.00' }));
  await waitFor(() => expect(posted).toHaveBeenCalled());
  const [path, request] = api.mock.calls[0];
  expect(path).toBe('/branches/b1/settlements');
  expect(JSON.parse(request.body)).toEqual({
    clientRequestId: '0190b6f4-0000-7000-8000-000000000003', partyId: 'c1', billId: 's1', note: null,
    payments: [{ mode: 'Cash', amount: 590 }],
  });
});

test('collecting more than is owed is stopped on the phone', async () => {
  usePreferences.setState({ language: 'en' });
  api.mockClear();
  await renderComposer(jest.fn());
  await fireEvent.changeText(screen.getByLabelText('UPI'), '100');
  await fireEvent.press(screen.getByRole('button', { name: 'Save · ₹690.00' }));
  expect(screen.getByText(/more than is owed/)).toBeTruthy();
  expect(api).not.toHaveBeenCalled();
});

test('receipts and statements escape names and show the running balance', () => {
  const receipt = receiptHtml({ id: 'x', number: 'RC-00001', kind: 'Customer', branchId: 'b1', partyId: 'c1',
    partyName: 'Hotel & Mess', businessDate: '2026-12-12', amount: 400, balanceAfter: 100, note: null, createdBy: 'Owner',
    createdAt: '2026-12-12T05:00:00Z', payments: [{ mode: 'Cash', amount: 400 }],
    allocations: [{ billId: 's1', billNumber: 'S-00001', amount: 400 }] }, 'Market', branch, strings.en, 'Asia/Kolkata', 'en-IN');
  expect(receipt).toContain('Hotel &amp; Mess');
  expect(receipt).toContain('S-00001');
  expect(receipt).toContain('₹100.00');
  const statement = statementHtml({ party: { id: 'c1', kind: 'Customer', name: 'Hotel & Mess', phone: null, address: null,
    active: true, balance: 100 }, openingBalance: 0, entries: [
    { kind: 'Collection', id: '2', branchId: 'b1', number: 'RC-00001', businessDate: '2026-12-12',
      createdAt: '2026-12-12T06:00:00Z', total: 400, change: -400, balanceAfter: 100 },
    { kind: 'Sale', id: '1', branchId: 'b1', number: 'S-00001', businessDate: '2026-12-12',
      createdAt: '2026-12-12T05:00:00Z', total: 500, change: 500, balanceAfter: 500 }] },
  'Market', strings.en, 'Asia/Kolkata', 'en-IN');
  expect(statement.indexOf('S-00001')).toBeLessThan(statement.indexOf('RC-00001'));
  expect(statement).toContain('−₹400.00');
});
