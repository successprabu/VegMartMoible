import { fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { SafeAreaProvider } from 'react-native-safe-area-context';
import { api } from '../api';
import { Catalog } from '../Catalog';
import { usePreferences } from '../preferences';

jest.mock('../api', () => ({ ...jest.requireActual('../api'), api: jest.fn() }));
jest.setTimeout(30_000);

const metrics = {
  frame: { x: 0, y: 0, width: 390, height: 844 },
  insets: { top: 0, left: 0, right: 0, bottom: 0 },
};

test('staff can search the catalog without seeing product editing controls', async () => {
  usePreferences.setState({ language: 'en' });
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
  const category = { id: 'vegetables', name: 'Vegetables' };
  const product = { id: 'tomato', name: 'Tomato', code: 'TOMATO-1', unit: 'Kilogram',
    active: true, categoryId: category.id };
  api.mockImplementation(async path => path === '/categories' ? [category] : { items: [product], nextAfter: null });
  await render(<SafeAreaProvider initialMetrics={metrics}>
    <QueryClientProvider client={client}>
      <Catalog profile={{ id: 'staff', organizationId: 'market', role: 'Staff' }} close={() => {}} />
    </QueryClientProvider>
  </SafeAreaProvider>);
  expect(await screen.findByText('Tomato')).toBeTruthy();
  expect(screen.queryByRole('button', { name: 'Add product' })).toBeNull();
  await fireEvent.changeText(screen.getByLabelText('Search by name or code'), 'tom');
  await waitFor(() => expect(api).toHaveBeenCalledWith('/products?search=tom', expect.anything()));
});
