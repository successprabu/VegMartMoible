import { fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { SafeAreaProvider } from 'react-native-safe-area-context';
import { api } from '../api';
import { strings } from '../localization';
import { usePreferences } from '../preferences';
import { ReturnComposer } from '../Returns';
import { billHtml } from '../share';
import { returnSharePaise } from '../trade';

jest.mock('../api', () => ({ ...jest.requireActual('../api'), api: jest.fn() }));
jest.mock('expo-crypto', () => ({ randomUUID: () => '0190b6f4-0000-7000-8000-000000000002' }));
jest.setTimeout(30_000);

const metrics = {
  frame: { x: 0, y: 0, width: 390, height: 844 },
  insets: { top: 0, left: 0, right: 0, bottom: 0 },
};
const branch = { id: 'b1', code: 'MAIN', name: 'Koyambedu', address: 'Shop 12 <A block>', canEdit: false };
const line = { productId: 'p1', productCode: 'TOMATO', productName: 'தக்காளி', unit: 'Kilogram', quantity: 15, rate: 40,
  discount: 0, amount: 600, cost: 350, lineNumber: 1, returned: 0, returnedAmount: 0 };
const bill = { id: 's1', number: 'S-00007', branchId: 'b1', partyId: 'c1', partyName: 'Hotel & Mess', businessDate: '2026-12-11',
  total: 600, paid: 100, balance: 500, outstanding: 500, transportCharges: null, costOfGoods: 350, note: null,
  createdBy: 'Owner', createdAt: '2026-12-11T05:00:00Z', payments: [{ mode: 'Cash', amount: 100 }], returns: [],
  lines: [line] };

test('return shares match the API: proportional, with the last return taking what is left', () => {
  const thirds = { ...line, quantity: 3, amount: 10 };
  expect(returnSharePaise(thirds, 1000)).toBe(333);
  expect(returnSharePaise({ ...thirds, returned: 2, returnedAmount: 6.66 }, 1000)).toBe(334);
});

test('the PDF bill escapes names, keeps Tamil text and never shows cost', () => {
  const html = billHtml({ type: 'bill', kind: 'sale', document: bill }, 'Sri Murugan Vegetables', branch, strings.en,
    'Asia/Kolkata', 'en-IN');
  expect(html).toContain('Hotel &amp; Mess');
  expect(html).toContain('Shop 12 &lt;A block&gt;');
  expect(html).toContain('தக்காளி');
  expect(html).toContain('S-00007');
  expect(html).toContain('₹600.00');
  expect(html).not.toContain('350');
});

test('a return comes off the credit first and pays back only the rest', async () => {
  usePreferences.setState({ language: 'en' });
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const posted = jest.fn();
  api.mockImplementation(async () => ({ id: 'r1', number: 'SR-00001' }));
  await render(<SafeAreaProvider initialMetrics={metrics}>
    <QueryClientProvider client={client}>
      <ReturnComposer profile={{ id: 'u', organizationId: 'm', organizationName: 'Market', role: 'Staff',
        timeZone: 'Asia/Kolkata' }} branch={branch} kind="sale" bill={bill} close={() => {}} posted={posted} />
    </QueryClientProvider>
  </SafeAreaProvider>);
  await fireEvent.press(screen.getByRole('button', { name: 'All' }));
  expect(screen.getByText('Comes off what they owe')).toBeTruthy();
  await fireEvent.press(screen.getByRole('button', { name: 'Save return · ₹600.00' }));
  await waitFor(() => expect(posted).toHaveBeenCalled());
  const [path, request] = api.mock.calls[0];
  expect(path).toBe('/branches/b1/sales/s1/returns');
  expect(JSON.parse(request.body)).toEqual({
    clientRequestId: '0190b6f4-0000-7000-8000-000000000002',
    lines: [{ lineNumber: 1, quantity: 15 }],
    payments: [{ mode: 'Cash', amount: 100 }],
  });
});
