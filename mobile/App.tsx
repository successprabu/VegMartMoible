import { useEffect, useState } from 'react';
import { ActivityIndicator, Alert, Text, View } from 'react-native';
import { createBottomTabNavigator } from '@react-navigation/bottom-tabs';
import { DarkTheme, DefaultTheme, NavigationContainer } from '@react-navigation/native';
import { QueryClientProvider } from '@tanstack/react-query';
import { SafeAreaProvider } from 'react-native-safe-area-context';
import { StatusBar } from 'expo-status-bar';
import Boxes from 'lucide-react-native/icons/boxes';
import Building2 from 'lucide-react-native/icons/building-2';
import Ellipsis from 'lucide-react-native/icons/ellipsis';
import History from 'lucide-react-native/icons/history';
import House from 'lucide-react-native/icons/house';
import LogOut from 'lucide-react-native/icons/log-out';
import Package from 'lucide-react-native/icons/package';
import ReceiptText from 'lucide-react-native/icons/receipt-text';
import ShoppingBasket from 'lucide-react-native/icons/shopping-basket';
import Users from 'lucide-react-native/icons/users';
import { Accounts } from './src/Accounts';
import { Audit } from './src/Audit';
import { Branches, BranchSelector, useBranches } from './src/Branches';
import { Catalog } from './src/Catalog';
import { errorMessage, Profile, queryClient, restoreSession, signOut, useSession } from './src/api';
import { loadPreferences, usePreferences, useUi } from './src/preferences';
import { SignIn } from './src/SignIn';
import { Body, Brand, Button, Card, ErrorText, Heading, Row, Screen, layout } from './src/ui';
import type { Message } from './src/localization';

type Tabs = { Home: undefined; Sales: undefined; Purchase: undefined; Stock: undefined; More: undefined };
const Tab = createBottomTabNavigator<Tabs>();
const tabIcons = { Home: House, Sales: ReceiptText, Purchase: ShoppingBasket, Stock: Boxes, More: Ellipsis };

function Home({ profile }: { profile: Profile }) {
  const { t, color } = useUi();
  const branches = useBranches(profile);
  const [manage, setManage] = useState(false);
  return <Screen>
    <Brand />
    <View style={[layout.hero, { backgroundColor: color.banner }]}>
      <Text style={{ color: color.bannerMuted, fontSize: 14, fontWeight: '700' }}>{profile.organizationName}</Text>
      <Text accessibilityRole="header" style={{ color: color.onBanner, fontSize: 31, fontWeight: '800' }}>
        {t.hello}, {profile.name}
      </Text>
    </View>
    <Heading size={20}>{t.workspace}</Heading>
    <BranchSelector profile={profile} />
    {branches.isError ? <Card>
      <ErrorText>{t[errorMessage(branches.error)]}</ErrorText>
      <Button quiet label={t.retry} action={() => void branches.refetch()} />
    </Card> : null}
    {branches.data?.length === 0 ? <Card>
      <Heading size={19}>{t.emptyBranches}</Heading>
      <Body>{profile.role === 'Owner' ? t.emptyBranchesOwner : t.emptyBranchesStaff}</Body>
    </Card> : null}
    <Card><Row label={t.branches} icon={<Building2 color={color.primary} size={22} />} action={() => setManage(true)} /></Card>
    {manage ? <Branches profile={profile} close={() => setManage(false)} /> : null}
  </Screen>;
}

function More({ profile }: { profile: Profile }) {
  const { t, color } = useUi();
  const preferences = usePreferences();
  const branches = useBranches(profile);
  const [dialog, setDialog] = useState<'branches' | 'users' | 'audit' | 'catalog'>();
  const [error, setError] = useState<Message>();
  const [leaving, setLeaving] = useState(false);
  const onFailure = (failure: unknown) => setError(errorMessage(failure));

  function confirmSignOut() {
    Alert.alert(t.confirmLogout, undefined, [
      { text: t.cancel, style: 'cancel' },
      { text: t.signOut, style: 'destructive', onPress: async () => {
        setError(undefined);
        setLeaving(true);
        try { await signOut(); } catch (failure) { onFailure(failure); } finally { setLeaving(false); }
      } },
    ]);
  }
  return <Screen>
    <Heading>{t.more}</Heading>
    <Heading size={20}>{t.workspace}</Heading>
    <Card>
      <Row label={t.branches} action={() => setDialog('branches')} icon={<Building2 color={color.primary} size={21} />} />
      {profile.role === 'Owner' || !!branches.data?.length ? <Row label={t.products} action={() => setDialog('catalog')}
        icon={<Package color={color.primary} size={21} />} /> : null}
      {profile.role === 'Owner' ? <Row label={t.users} action={() => setDialog('users')}
        icon={<Users color={color.primary} size={21} />} /> : null}
      {profile.role === 'Owner' ? <Row label={t.audit} action={() => setDialog('audit')}
        icon={<History color={color.primary} size={21} />} /> : null}
    </Card>
    <Heading size={20}>{t.settings}</Heading>
    <Card>
      <Heading size={17}>{t.language}</Heading>
      <View style={[layout.row, { flexWrap: 'wrap' }]}>
        <Button quiet={preferences.language !== 'en'} label={t.english}
          action={() => void preferences.setLanguage('en').catch(onFailure)} />
        <Button quiet={preferences.language !== 'ta'} label={t.tamil}
          action={() => void preferences.setLanguage('ta').catch(onFailure)} />
      </View>
      <Heading size={17}>{t.theme}</Heading>
      <View style={[layout.row, { flexWrap: 'wrap' }]}>
        {(['system', 'light', 'dark'] as const).map(appearance => <Button key={appearance}
          quiet={preferences.appearance !== appearance} label={t[appearance]}
          action={() => void preferences.setAppearance(appearance).catch(onFailure)} />)}
      </View>
    </Card>
    {error ? <ErrorText>{t[error]}</ErrorText> : null}
    <Button quiet label={t.signOut} action={confirmSignOut} busy={leaving} icon={<LogOut size={18} color={color.primary} />} />
    {dialog === 'branches' ? <Branches profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'catalog' ? <Catalog profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'users' ? <Accounts profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'audit' ? <Audit profile={profile} close={() => setDialog(undefined)} /> : null}
  </Screen>;
}

function Operations({ profile, title }: { profile: Profile; title: string }) {
  const { t } = useUi();
  return <Screen>
    <Heading>{title}</Heading>
    <BranchSelector profile={profile} />
    <Card><Body>{t.noOperations}</Body></Card>
  </Screen>;
}

function Workspace({ profile }: { profile: Profile }) {
  const { t, color, isDark } = useUi();
  const base = isDark ? DarkTheme : DefaultTheme;
  return <NavigationContainer theme={{ ...base, colors: { ...base.colors, background: color.background,
    card: color.surface, text: color.text, border: color.border, primary: color.primary } }}>
    <Tab.Navigator screenOptions={({ route }) => ({
      headerShown: false,
      tabBarActiveTintColor: color.primary, tabBarInactiveTintColor: color.muted,
      tabBarStyle: { minHeight: 60 },
      tabBarIcon: ({ color: tint, size }) => {
        const Icon = tabIcons[route.name];
        return <Icon size={size} color={tint} />;
      },
    })}>
      <Tab.Screen name="Home" options={{ title: t.home }}>{() => <Home profile={profile} />}</Tab.Screen>
      <Tab.Screen name="Sales" options={{ title: t.sales }}>
        {() => <Operations profile={profile} title={t.sales} />}
      </Tab.Screen>
      <Tab.Screen name="Purchase" options={{ title: t.purchase }}>
        {() => <Operations profile={profile} title={t.purchase} />}
      </Tab.Screen>
      <Tab.Screen name="Stock" options={{ title: t.stock }}>
        {() => <Operations profile={profile} title={t.stock} />}
      </Tab.Screen>
      <Tab.Screen name="More" options={{ title: t.more }}>{() => <More profile={profile} />}</Tab.Screen>
    </Tab.Navigator>
  </NavigationContainer>;
}

function Root() {
  const { t, color, isDark } = useUi();
  const profile = useSession(state => state.profile);
  const [ready, setReady] = useState(false);
  const [error, setError] = useState<Message>();
  async function initialize() {
    setError(undefined);
    try {
      await loadPreferences();
      await restoreSession();
      setReady(true);
    } catch (failure) {
      setError(errorMessage(failure));
    }
  }
  useEffect(() => { void initialize(); }, []);
  return <>
    <StatusBar style={isDark ? 'light' : 'dark'} />
    {ready ? profile ? <Workspace profile={profile} /> : <SignIn /> : <Screen>
      <Brand />
      {error ? <Card>
        <ErrorText>{t[error]}</ErrorText>
        <Button quiet label={t.retry} action={() => void initialize()} />
      </Card> : <ActivityIndicator color={color.primary} accessibilityLabel={t.loading} />}
    </Screen>}
  </>;
}

export default function App() {
  return <SafeAreaProvider>
    <QueryClientProvider client={queryClient}><Root /></QueryClientProvider>
  </SafeAreaProvider>;
}
