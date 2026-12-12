import { Platform, useColorScheme } from 'react-native';
import * as SecureStore from 'expo-secure-store';
import { create } from 'zustand';
import { Language, strings } from './localization';

export type Appearance = 'system' | 'light' | 'dark';

export const usePreferences = create<{
  language: Language;
  appearance: Appearance;
  setLanguage: (language: Language) => Promise<void>;
  setAppearance: (appearance: Appearance) => Promise<void>;
}>(set => ({
  language: 'en',
  appearance: 'system',
  setLanguage: async language => {
    await SecureStore.setItemAsync('language', language);
    set({ language });
  },
  setAppearance: async appearance => {
    await SecureStore.setItemAsync('appearance', appearance);
    set({ appearance });
  },
}));

export async function loadPreferences() {
  const [language, appearance] = await Promise.all([
    SecureStore.getItemAsync('language'),
    SecureStore.getItemAsync('appearance'),
  ]);
  usePreferences.setState({
    language: language === 'ta' ? 'ta' : 'en',
    appearance: appearance === 'dark' || appearance === 'light' ? appearance : 'system',
  });
}

// "Morning sage" and "Forest night": deep forest heroes, frosted glass cards and sage accents.
const light = {
  background: '#EDF1E8', glow: '#D3E2C6', surface: 'rgba(255,255,255,0.78)', raised: '#FFFFFF',
  text: '#15281D', muted: '#55695A', border: 'rgba(28,56,40,0.11)',
  primary: '#2C4E3A', onPrimary: '#F3F8EF', soft: 'rgba(44,78,58,0.09)', accent: '#7E9F6C',
  banner: '#22402E', bannerGlow: '#4F7A5C', onBanner: '#F3F8EF', bannerMuted: '#BDD1B7',
  glass: 'rgba(255,255,255,0.10)', glassBorder: 'rgba(255,255,255,0.16)', sage: '#B7D0A3', onSage: '#16291D',
  tabBar: 'rgba(255,255,255,0.94)', shadow: '#1F3A2A', error: '#A3302A', warning: '#9A5B0B', chart: '#2E7D4F',
};

const dark: typeof light = {
  background: '#0B1510', glow: '#1E3A2A', surface: 'rgba(226,242,220,0.065)', raised: '#17261D',
  text: '#EDF4E9', muted: '#A6B9A6', border: 'rgba(214,236,204,0.13)',
  primary: '#B7D0A3', onPrimary: '#13251A', soft: 'rgba(183,208,163,0.13)', accent: '#B7D0A3',
  banner: '#1A3124', bannerGlow: '#3D6A4B', onBanner: '#F3F8EF', bannerMuted: '#B4C8AF',
  glass: 'rgba(255,255,255,0.08)', glassBorder: 'rgba(255,255,255,0.14)', sage: '#B7D0A3', onSage: '#13251A',
  tabBar: 'rgba(20,35,27,0.96)', shadow: '#000000', error: '#FFA9A1', warning: '#F5C26B', chart: '#4FAF70',
};

export type Palette = typeof light;

export const font = {
  display: Platform.select({ android: 'serif', web: 'Georgia, "Times New Roman", serif', default: 'Georgia' }),
};

export function useUi() {
  const language = usePreferences(state => state.language);
  const appearance = usePreferences(state => state.appearance);
  const scheme = useColorScheme();
  const isDark = appearance === 'system' ? scheme === 'dark' : appearance === 'dark';
  return { t: strings[language], color: isDark ? dark : light, isDark };
}
