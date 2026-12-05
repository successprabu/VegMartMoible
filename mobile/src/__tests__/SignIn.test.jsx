import { fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import { SafeAreaProvider } from 'react-native-safe-area-context';
import { signIn } from '../api';
import { usePreferences } from '../preferences';
import { SignIn } from '../SignIn';

jest.mock('../api', () => ({
  signIn: jest.fn(),
  errorMessage: () => 'unauthorized',
}));

const metrics = {
  frame: { x: 0, y: 0, width: 390, height: 844 },
  insets: { top: 0, left: 0, right: 0, bottom: 0 },
};

// The first render loads the native component shims on a cold Jest worker.
jest.setTimeout(30_000);

beforeEach(() => {
  usePreferences.setState({ language: 'en' });
  signIn.mockReset();
});

test('validates credentials before making an API request', async () => {
  await render(<SafeAreaProvider initialMetrics={metrics}><SignIn /></SafeAreaProvider>);
  await fireEvent.press(screen.getByRole('button', { name: 'Sign in' }));
  expect(await screen.findByText('Enter your business code, username and password.')).toBeTruthy();
  expect(signIn).not.toHaveBeenCalled();
});

test('submits credentials and displays the localized login failure', async () => {
  usePreferences.setState({ language: 'ta' });
  signIn.mockRejectedValueOnce(new Error('Test login failure'));
  await render(<SafeAreaProvider initialMetrics={metrics}><SignIn /></SafeAreaProvider>);
  await fireEvent.changeText(screen.getByLabelText('வணிகக் குறியீடு'), 'central-market');
  await fireEvent.changeText(screen.getByLabelText('பயனர் பெயர்'), 'manager');
  await fireEvent.changeText(screen.getByLabelText('கடவுச்சொல்'), 'test-only-passphrase');
  await fireEvent.press(screen.getByRole('button', { name: 'உள்நுழைக' }));
  await waitFor(() => expect(signIn).toHaveBeenCalledWith({
    organization: 'central-market', login: 'manager', password: 'test-only-passphrase',
  }));
  expect(await screen.findByText('வணிகக் குறியீடு, பயனர் பெயர் மற்றும் கடவுச்சொல்லை சரிபாருங்கள்.')).toBeTruthy();
});
