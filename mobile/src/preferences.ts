import { useColorScheme } from 'react-native';
import * as SecureStore from 'expo-secure-store';
import { create } from 'zustand';
import { Language, strings } from './localization';

type Appearance = 'system' | 'light' | 'dark';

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

const light = {
  background: '#F3F6F0', surface: '#FFFFFF', text: '#102B20', muted: '#506353',
  border: '#DFE8DA', primary: '#166534', onPrimary: '#FFFFFF', soft: '#E3F3DA',
  banner: '#102F24', onBanner: '#F2FBEF', bannerMuted: '#C1D8C2', error: '#AB2823',
};

const dark: typeof light = {
  background: '#101812', surface: '#19251D', text: '#ECF8EF', muted: '#B1C5B6',
  border: '#38483C', primary: '#AAE9B2', onPrimary: '#103D25', soft: '#273D2D',
  banner: '#203B2A', onBanner: '#F2FBEF', bannerMuted: '#C1D8C2', error: '#FFABA4',
};

export function useUi() {
  const language = usePreferences(state => state.language);
  const appearance = usePreferences(state => state.appearance);
  const scheme = useColorScheme();
  const isDark = appearance === 'system' ? scheme === 'dark' : appearance === 'dark';
  return { t: strings[language], color: isDark ? dark : light, isDark };
}
