import { useEffect, useState } from 'react';
import { ActivityIndicator, Alert, Text, View } from 'react-native';
import { createBottomTabNavigator } from '@react-navigation/bottom-tabs';
import type { BottomTabNavigationProp } from '@react-navigation/bottom-tabs';
import { DarkTheme, DefaultTheme, NavigationContainer, useNavigation } from '@react-navigation/native';
import { PersistQueryClientProvider } from '@tanstack/react-query-persist-client';
import { SafeAreaProvider, useSafeAreaInsets } from 'react-native-safe-area-context';
import * as SystemUI from 'expo-system-ui';
import { StatusBar } from 'expo-status-bar';
import BellRing from 'lucide-react-native/icons/bell-ring';
import Boxes from 'lucide-react-native/icons/boxes';
import Building2 from 'lucide-react-native/icons/building-2';
import Ellipsis from 'lucide-react-native/icons/ellipsis';
import History from 'lucide-react-native/icons/history';
import House from 'lucide-react-native/icons/house';
import Languages from 'lucide-react-native/icons/languages';
import LogOut from 'lucide-react-native/icons/log-out';
import Package from 'lucide-react-native/icons/package';
import Palette from 'lucide-react-native/icons/palette';
import ReceiptText from 'lucide-react-native/icons/receipt-text';
import ShoppingBasket from 'lucide-react-native/icons/shopping-basket';
import Users from 'lucide-react-native/icons/users';
import Contact from 'lucide-react-native/icons/contact';
import Truck from 'lucide-react-native/icons/truck';
import Calculator from 'lucide-react-native/icons/calculator';
import PackageX from 'lucide-react-native/icons/package-x';
import Wallet from 'lucide-react-native/icons/wallet';
import ArrowLeftRight from 'lucide-react-native/icons/arrow-left-right';
import ChartColumn from 'lucide-react-native/icons/chart-column';
import { Accounts } from './src/Accounts';
import { Audit } from './src/Audit';
import { TradeScreen } from './src/Billing';
import { Branches, BranchSelector, useBranches, useWorkingBranch } from './src/Branches';
import { Catalog } from './src/Catalog';
import { Parties } from './src/Parties';
import { DailyClosingScreen, Expenses, Wastage } from './src/Operations';
import { Transfers } from './src/Transfers';
import { Reports, WeekCard } from './src/Reports';
import { cachePersister, useOutboxSync, waitingCount } from './src/offline';
import { WaitingBanner } from './src/OfflineBills';
import { StockFilter, StockScreen } from './src/Stock';
import { money, useToday } from './src/trade';
import { errorMessage, Profile, queryClient, restoreSession, signOut, useSession } from './src/api';
import { font, loadPreferences, usePreferences, useUi } from './src/preferences';
import { SignIn } from './src/SignIn';
import {
  Body, Brand, Button, Card, Divider, ErrorText, Eyebrow, Heading, Hero, IconBadge, QuickAction, Row, Screen,
  Segmented, ThemeToggle, layout,
} from './src/ui';

function TodayCard({ profile }: { profile: Profile }) {
  const { t, color } = useUi();
  const branch = useWorkingBranch(profile);
  const today = useToday(profile, branch?.id).data;
  if (!branch || !today) return null;
  const figures = [
    { label: t.sales, value: today.sales },
    { label: t.purchase, value: today.purchases },
    ...(today.grossProfit != null ? [{ label: t.grossProfit, value: today.grossProfit }] : []),
    { label: t.expenses, value: today.expenses + today.transportCharges },
    { label: t.collections, value: today.collections },
    ...(today.netProfit != null ? [{ label: t.netProfit, value: today.netProfit }] : []),
  ];
  return <Card style={[layout.row, { flexWrap: 'wrap', rowGap: 14 }]}>
    {figures.map(figure => <View key={figure.label} style={{ width: '31%', gap: 4 }}>
      <Text style={{ color: color.muted, fontSize: 12.5, fontWeight: '700' }}>{figure.label}</Text>
      <Text style={{ color: figure.value < 0 ? color.warning : color.text, fontSize: 16, fontWeight: '800' }}>
        {money(figure.value)}
      </Text>
    </View>)}
  </Card>;
}
import type { Message } from './src/localization';

type Tabs = {
  Home: undefined; Sales: undefined; Purchase: undefined; Stock: { filter?: StockFilter; at?: number } | undefined;
  More: undefined;
};
const Tab = createBottomTabNavigator<Tabs>();
const roleName = { Owner: 'owner', Manager: 'manager', Staff: 'staff' } as const;
const tabIcons = { Home: House, Sales: ReceiptText, Purchase: ShoppingBasket, Stock: Boxes, More: Ellipsis };

/** Shown on Home when products in the working branch are at or below their minimum stock. */
function LowStockCard({ profile, open }: { profile: Profile; open: () => void }) {
  const { t, color } = useUi();
  const branch = useWorkingBranch(profile);
  const count = useToday(profile, branch?.id).data?.lowStock ?? 0;
  if (!count) return null;
  return <Card style={{ paddingVertical: 6, borderColor: color.error }}>
    <Row label={`${count} ${count === 1 ? t.lowStockOne : t.lowStockAlert}`} value={t.checkStock}
      icon={<BellRing color={color.error} size={20} />} action={open} />
  </Card>;
}

function Home({ profile }: { profile: Profile }) {
  const { t, color } = useUi();
  const navigation = useNavigation<BottomTabNavigationProp<Tabs>>();
  const branches = useBranches(profile);
  const [dialog, setDialog] = useState<'branches' | 'catalog' | 'expenses' | 'wastage' | 'closing' | 'customers'
    | 'transfers' | 'reports'>();
  const catalog = profile.role === 'Owner' || !!branches.data?.length;
  const actions = [
    { label: t.sales, icon: ReceiptText, action: () => navigation.navigate('Sales') },
    { label: t.purchase, icon: ShoppingBasket, action: () => navigation.navigate('Purchase') },
    { label: t.expenses, icon: Wallet, action: () => setDialog('expenses') },
    { label: t.dailyClosing, icon: Calculator, action: () => setDialog('closing') },
    { label: t.customers, icon: Contact, action: () => setDialog('customers') },
    { label: t.wastage, icon: PackageX, action: () => setDialog('wastage') },
    catalog ? { label: t.transfers, icon: ArrowLeftRight, action: () => setDialog('transfers') }
      : { label: t.branches, icon: Building2, action: () => setDialog('branches') },
    { label: t.stock, icon: Boxes, action: () => navigation.navigate('Stock') },
  ];
  return <Screen>
    <Brand trailing={<ThemeToggle />} />
    <Hero>
      <View style={{ gap: 10, paddingRight: 92, minHeight: 104 }}>
        <Eyebrow tone={color.bannerMuted}>{profile.organizationName}</Eyebrow>
        <Text accessibilityRole="header" style={{ color: color.onBanner, fontSize: 30, lineHeight: 38,
          fontFamily: font.display }}>
          {t.hello}, {profile.name}
        </Text>
      </View>
      <BranchSelector profile={profile} onBanner />
    </Hero>
    <WaitingBanner profile={profile} />
    <TodayCard profile={profile} />
    {catalog ? <WeekCard profile={profile} open={() => setDialog('reports')} /> : null}
    <LowStockCard profile={profile} open={() => navigation.navigate('Stock', { filter: 'low', at: Date.now() })} />
    <Heading size={21}>{t.quickActions}</Heading>
    <View style={[layout.row, { alignItems: 'flex-start', flexWrap: 'wrap', gap: 0, rowGap: 14 }]}>
      {actions.map(item => <View key={item.label} style={{ width: '25%' }}>
        <QuickAction label={item.label} icon={item.icon} action={item.action} />
      </View>)}
    </View>
    {branches.isError ? <Card>
      <ErrorText>{t[errorMessage(branches.error)]}</ErrorText>
      <Button quiet label={t.retry} action={() => void branches.refetch()} />
    </Card> : null}
    {branches.data?.length === 0 ? <Card>
      <Heading size={20}>{t.emptyBranches}</Heading>
      <Body>{profile.role === 'Owner' ? t.emptyBranchesOwner : t.emptyBranchesStaff}</Body>
    </Card> : null}
    <Heading size={21}>{t.workspace}</Heading>
    <Card>
      <Row label={t.branches} value={branches.data ? String(branches.data.length) : undefined}
        icon={<Building2 color={color.primary} size={20} />} action={() => setDialog('branches')} />
    </Card>
    {dialog === 'branches' ? <Branches profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'catalog' ? <Catalog profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'expenses' ? <Expenses profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'wastage' ? <Wastage profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'closing' ? <DailyClosingScreen profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'customers' ? <Parties profile={profile} kind="Customer" close={() => setDialog(undefined)} /> : null}
    {dialog === 'transfers' ? <Transfers profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'reports' ? <Reports profile={profile} close={() => setDialog(undefined)} /> : null}
  </Screen>;
}

function More({ profile }: { profile: Profile }) {
  const { t, color } = useUi();
  const preferences = usePreferences();
  const branches = useBranches(profile);
  const [dialog, setDialog] = useState<'branches' | 'users' | 'audit' | 'catalog' | 'customers' | 'suppliers'
    | 'expenses' | 'wastage' | 'closing' | 'transfers' | 'reports'>();
  const [error, setError] = useState<Message>();
  const [leaving, setLeaving] = useState(false);
  const onFailure = (failure: unknown) => setError(errorMessage(failure));
  const owner = profile.role === 'Owner';
  const working = owner || !!branches.data?.length;
  const operations = [
    { key: 'expenses', label: t.expenses, icon: Wallet, show: working },
    { key: 'wastage', label: t.wastage, icon: PackageX, show: working },
    { key: 'transfers', label: t.transfers, icon: ArrowLeftRight, show: working },
    { key: 'closing', label: t.dailyClosing, icon: Calculator, show: working },
  ] as const;
  const rows = [
    { key: 'reports', label: t.reports, icon: ChartColumn, show: working },
    { key: 'branches', label: t.branches, icon: Building2, show: true },
    { key: 'catalog', label: t.products, icon: Package, show: owner || !!branches.data?.length },
    { key: 'customers', label: t.customers, icon: Contact, show: owner || !!branches.data?.length },
    { key: 'suppliers', label: t.suppliers, icon: Truck, show: owner || !!branches.data?.length },
    { key: 'users', label: t.users, icon: Users, show: owner },
    { key: 'audit', label: t.audit, icon: History, show: owner },
  ] as const;

  function confirmSignOut() {
    Alert.alert(t.confirmLogout, waitingCount(profile) ? t.unsentOnSignOut : undefined, [
      { text: t.cancel, style: 'cancel' },
      { text: t.signOut, style: 'destructive', onPress: async () => {
        setError(undefined);
        setLeaving(true);
        try { await signOut(); } catch (failure) { onFailure(failure); } finally { setLeaving(false); }
      } },
    ]);
  }
  return <Screen>
    <View style={layout.between}>
      <Heading>{t.more}</Heading>
      <ThemeToggle />
    </View>
    <Card style={layout.row}>
      <View style={[layout.center, { width: 52, height: 52, borderRadius: 26, backgroundColor: color.primary }]}>
        <Text style={{ color: color.onPrimary, fontSize: 21, fontFamily: font.display }}>
          {profile.name.trim().charAt(0).toUpperCase()}
        </Text>
      </View>
      <View style={layout.fill}>
        <Text style={{ color: color.text, fontSize: 17, fontWeight: '700' }}>{profile.name}</Text>
        <Text style={{ color: color.muted, fontSize: 13, marginTop: 2 }}>{t[roleName[profile.role]]} · {profile.organizationName}</Text>
      </View>
    </Card>
    {working ? <>
      <Heading size={21}>{t.operations}</Heading>
      <Card style={{ gap: 4, paddingVertical: 8 }}>
        {operations.filter(row => row.show).map((row, index) => <View key={row.key}>
          {index ? <Divider /> : null}
          <Row label={row.label} action={() => setDialog(row.key)} icon={<row.icon color={color.primary} size={20} />} />
        </View>)}
      </Card>
    </> : null}
    <Heading size={21}>{t.business}</Heading>
    <Card style={{ gap: 4, paddingVertical: 8 }}>
      {rows.filter(row => row.show).map((row, index) => <View key={row.key}>
        {index ? <Divider /> : null}
        <Row label={row.label} action={() => setDialog(row.key)} icon={<row.icon color={color.primary} size={20} />} />
      </View>)}
    </Card>
    <Heading size={21}>{t.settings}</Heading>
    <Card style={{ gap: 14 }}>
      <View style={layout.row}><IconBadge icon={Languages} size={36} /><Eyebrow>{t.language}</Eyebrow></View>
      <Segmented label={t.language} value={preferences.language}
        options={[{ value: 'en', label: t.english }, { value: 'ta', label: t.tamil }]}
        change={language => void preferences.setLanguage(language).catch(onFailure)} />
      <View style={layout.row}><IconBadge icon={Palette} size={36} /><Eyebrow>{t.theme}</Eyebrow></View>
      <Segmented label={t.theme} value={preferences.appearance}
        options={(['system', 'light', 'dark'] as const).map(value => ({ value, label: t[value] }))}
        change={appearance => void preferences.setAppearance(appearance).catch(onFailure)} />
    </Card>
    {error ? <ErrorText>{t[error]}</ErrorText> : null}
    <Button quiet label={t.signOut} action={confirmSignOut} busy={leaving} icon={<LogOut size={18} color={color.primary} />} />
    {dialog === 'branches' ? <Branches profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'catalog' ? <Catalog profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'users' ? <Accounts profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'audit' ? <Audit profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'customers' || dialog === 'suppliers' ? <Parties profile={profile}
      kind={dialog === 'customers' ? 'Customer' : 'Supplier'} close={() => setDialog(undefined)} /> : null}
    {dialog === 'expenses' ? <Expenses profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'wastage' ? <Wastage profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'closing' ? <DailyClosingScreen profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'transfers' ? <Transfers profile={profile} close={() => setDialog(undefined)} /> : null}
    {dialog === 'reports' ? <Reports profile={profile} close={() => setDialog(undefined)} /> : null}
  </Screen>;
}

function Workspace({ profile }: { profile: Profile }) {
  const { t, color, isDark } = useUi();
  const insets = useSafeAreaInsets();
  const base = isDark ? DarkTheme : DefaultTheme;
  useOutboxSync(profile);
  return <NavigationContainer theme={{ ...base, colors: { ...base.colors, background: color.background,
    card: color.tabBar, text: color.text, border: color.border, primary: color.primary } }}>
    <Tab.Navigator safeAreaInsets={{ bottom: 0 }} screenOptions={({ route }) => ({
      headerShown: false,
      tabBarActiveTintColor: color.primary, tabBarInactiveTintColor: color.muted,
      tabBarStyle: {
        height: 70, marginHorizontal: 14, marginBottom: insets.bottom + 10, paddingTop: 6, paddingBottom: 8,
        borderRadius: 35, borderTopWidth: 1, borderWidth: 1, borderColor: color.border, borderTopColor: color.border,
        backgroundColor: color.tabBar, elevation: 0, shadowColor: color.shadow, shadowOpacity: isDark ? 0 : 0.08,
        shadowRadius: 20, shadowOffset: { width: 0, height: 8 },
      },
      tabBarLabelStyle: { fontSize: 11.5, fontWeight: '700' },
      tabBarIcon: ({ color: tint, focused }) => {
        const Icon = tabIcons[route.name];
        return <View style={[layout.center, { width: 52, height: 30, borderRadius: 15,
          backgroundColor: focused ? color.soft : 'transparent' }]}>
          <Icon size={21} color={tint} />
        </View>;
      },
    })}>
      <Tab.Screen name="Home" options={{ title: t.home }}>{() => <Home profile={profile} />}</Tab.Screen>
      <Tab.Screen name="Sales" options={{ title: t.sales }}>
        {() => <TradeScreen profile={profile} kind="sale" />}
      </Tab.Screen>
      <Tab.Screen name="Purchase" options={{ title: t.purchase }}>
        {() => <TradeScreen profile={profile} kind="purchase" />}
      </Tab.Screen>
      <Tab.Screen name="Stock" options={{ title: t.stock }}>
        {() => <StockScreen profile={profile} />}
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
  useEffect(() => { void SystemUI.setBackgroundColorAsync(color.background).catch(() => {}); }, [color.background]);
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
    <PersistQueryClientProvider client={queryClient}
      persistOptions={{ persister: cachePersister, maxAge: 7 * 24 * 60 * 60_000, buster: 'v1' }}>
      <Root />
    </PersistQueryClientProvider>
  </SafeAreaProvider>;
}
