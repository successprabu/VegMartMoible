import { memo } from 'react';
import type { ComponentPropsWithRef, ComponentType, PropsWithChildren, ReactNode } from 'react';
import {
  ActivityIndicator, Modal, Pressable, ScrollView, StyleSheet, Text, TextInput, View,
} from 'react-native';
import type { StyleProp, ViewStyle } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import Svg, { Defs, Ellipse, G, LinearGradient, Path, RadialGradient, Rect, Stop } from 'react-native-svg';
import ChevronRight from 'lucide-react-native/icons/chevron-right';
import Leaf from 'lucide-react-native/icons/leaf';
import Moon from 'lucide-react-native/icons/moon';
import Sun from 'lucide-react-native/icons/sun';
import X from 'lucide-react-native/icons/x';
import { font, usePreferences, useUi } from './preferences';

export const radius = { card: 24, hero: 30, field: 16, pill: 999 } as const;

export const layout = StyleSheet.create({
  content: { paddingHorizontal: 20, paddingTop: 12, paddingBottom: 32, gap: 16 },
  row: { flexDirection: 'row', alignItems: 'center', gap: 12 },
  between: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: 12 },
  fill: { flex: 1 },
  hero: { borderRadius: radius.hero, paddingHorizontal: 22, paddingVertical: 24, gap: 10, overflow: 'hidden' },
  card: { borderRadius: radius.card, borderWidth: 1, padding: 16, gap: 12 },
  center: { alignItems: 'center', justifyContent: 'center' },
});

const leafPath = 'M0 0 C 40 -30 110 -30 160 0 C 110 30 40 30 0 0 Z';

/** Soft glow and faint leaf outlines drawn once behind each screen; static SVG keeps scrolling cheap. */
export const Backdrop = memo(function Backdrop() {
  const { color, isDark } = useUi();
  return <View pointerEvents="none" style={StyleSheet.absoluteFill}>
    <Svg width="100%" height="100%" preserveAspectRatio="xMidYMin slice" viewBox="0 0 400 860">
      <Defs>
        <RadialGradient id="glow" cx="0.85" cy="0.05" r="0.75">
          <Stop offset="0" stopColor={color.glow} stopOpacity={isDark ? 0.9 : 1} />
          <Stop offset="1" stopColor={color.background} stopOpacity={0} />
        </RadialGradient>
        <RadialGradient id="low" cx="0.05" cy="0.95" r="0.6">
          <Stop offset="0" stopColor={color.glow} stopOpacity={isDark ? 0.55 : 0.7} />
          <Stop offset="1" stopColor={color.background} stopOpacity={0} />
        </RadialGradient>
      </Defs>
      <Rect width="400" height="860" fill={color.background} />
      <Rect width="400" height="860" fill="url(#glow)" />
      <Rect width="400" height="860" fill="url(#low)" />
      <G opacity={isDark ? 0.07 : 0.09} stroke={color.primary} strokeWidth={1.4} fill="none">
        <Path d={leafPath} transform="translate(250 90) rotate(-35)" />
        <Path d={leafPath} transform="translate(300 150) rotate(-70) scale(0.7)" />
        <Path d="M250 90 L 381 -2" />
        <Path d={leafPath} transform="translate(-30 760) rotate(-25) scale(1.1)" />
      </G>
    </Svg>
  </View>;
});

/** Layered leaves for hero cards. */
export function LeafArt({ size = 150 }: { size?: number }) {
  const { color } = useUi();
  return <Svg width={size} height={size} viewBox="0 0 160 160">
    <Defs>
      <LinearGradient id="leafA" x1="0" y1="0" x2="1" y2="1">
        <Stop offset="0" stopColor={color.sage} stopOpacity={0.95} />
        <Stop offset="1" stopColor={color.bannerGlow} stopOpacity={0.9} />
      </LinearGradient>
      <LinearGradient id="leafB" x1="1" y1="0" x2="0" y2="1">
        <Stop offset="0" stopColor={color.sage} stopOpacity={0.7} />
        <Stop offset="1" stopColor={color.banner} stopOpacity={0.6} />
      </LinearGradient>
    </Defs>
    <Ellipse cx="88" cy="88" rx="62" ry="62" fill={color.glass} />
    <G transform="translate(82 140)">
      <Path d="M0 0 C -6 -40 -10 -80 -4 -118" stroke={color.sage} strokeWidth={2.2} fill="none" opacity={0.8} />
      <Path d="M-3 -40 C -50 -50 -70 -90 -62 -118 C -30 -110 -6 -80 -3 -40 Z" fill="url(#leafB)" />
      <Path d="M-2 -62 C 42 -70 66 -104 62 -134 C 28 -128 2 -100 -2 -62 Z" fill="url(#leafA)" />
      <Path d="M-5 -100 C -30 -118 -32 -140 -22 -156 C -4 -146 2 -124 -5 -100 Z" fill="url(#leafA)" opacity={0.9} />
      <Path d="M-1 -20 C 34 -18 56 -40 60 -62 C 32 -64 8 -48 -1 -20 Z" fill="url(#leafB)" />
    </G>
  </Svg>;
}

export function Screen({ children }: PropsWithChildren) {
  const { color } = useUi();
  return <SafeAreaView edges={['top']} style={{ flex: 1, backgroundColor: color.background }}>
    <Backdrop />
    <ScrollView contentContainerStyle={layout.content} keyboardShouldPersistTaps="handled">
      {children}
    </ScrollView>
  </SafeAreaView>;
}

export function Heading({ children, size = 30 }: PropsWithChildren<{ size?: number }>) {
  const { color } = useUi();
  const display = size >= 20;
  return <Text accessibilityRole="header" style={{
    color: color.text, fontSize: size, lineHeight: Math.round(size * 1.25),
    fontFamily: display ? font.display : undefined, fontWeight: display ? '500' : '700',
  }}>
    {children}
  </Text>;
}

export function Body({ children }: PropsWithChildren) {
  const { color } = useUi();
  return <Text style={{ color: color.muted, fontSize: 15, lineHeight: 23 }}>{children}</Text>;
}

export function Eyebrow({ children, tone }: PropsWithChildren<{ tone?: string }>) {
  const { color } = useUi();
  return <Text style={{ color: tone ?? color.muted, fontSize: 13, fontWeight: '700', letterSpacing: 0.6 }}>
    {children}
  </Text>;
}

export function Card({ children, style }: PropsWithChildren<{ style?: StyleProp<ViewStyle> }>) {
  const { color, isDark } = useUi();
  return <View style={[layout.card, {
    backgroundColor: color.surface, borderColor: color.border,
    shadowColor: color.shadow, shadowOpacity: isDark ? 0 : 0.06, shadowRadius: 18,
    shadowOffset: { width: 0, height: 8 }, elevation: 0,
  }, style]}>{children}</View>;
}

/**
 * Deep green feature card with a soft glow, used for welcome and summary panels in both themes.
 * `compact` trims the padding for a working screen (Sales, Purchase, Stock) where a list sits right below,
 * so the real work stays above the fold on small phones; Home keeps the full-size hero.
 */
export function Hero({ children, art = true, compact = false }: PropsWithChildren<{ art?: boolean; compact?: boolean }>) {
  const { color } = useUi();
  return <View style={[layout.hero, { backgroundColor: color.banner, borderWidth: 1, borderColor: color.glassBorder },
    compact ? { paddingVertical: 14, gap: 4 } : null]}>
    <View pointerEvents="none" style={StyleSheet.absoluteFill}>
      <Svg width="100%" height="100%">
        <Defs>
          <RadialGradient id="heroGlow" cx="0.9" cy="0.15" r="0.8">
            <Stop offset="0" stopColor={color.bannerGlow} stopOpacity={0.85} />
            <Stop offset="1" stopColor={color.banner} stopOpacity={0} />
          </RadialGradient>
        </Defs>
        <Rect width="100%" height="100%" fill="url(#heroGlow)" />
      </Svg>
    </View>
    {art && !compact ? <View pointerEvents="none" style={{ position: 'absolute', right: -14, bottom: -18 }}>
      <LeafArt size={150} />
    </View> : null}
    {children}
  </View>;
}

export function BrandMark({ size = 48, onBanner }: { size?: number; onBanner?: boolean }) {
  const { color } = useUi();
  return <View style={[layout.center, { width: size, height: size, borderRadius: size / 2, borderWidth: 1,
    backgroundColor: onBanner ? color.glass : color.soft, borderColor: onBanner ? color.glassBorder : color.border }]}>
    <Leaf size={size / 2} color={onBanner ? color.sage : color.primary} />
  </View>;
}

export function Brand({ trailing }: { trailing?: ReactNode }) {
  const { color, t } = useUi();
  return <View style={layout.row}>
    <BrandMark />
    <View style={layout.fill}>
      <Text style={{ color: color.text, fontSize: 20, fontFamily: font.display, fontWeight: '500' }}>{t.brand}</Text>
      <Text style={{ color: color.muted, fontSize: 12 }}>{t.company}</Text>
    </View>
    {trailing}
  </View>;
}

type Tone = 'primary' | 'quiet' | 'sage';

export function Button({ label, action, quiet, tone, busy, icon, compact }: {
  label: string; action: () => void; quiet?: boolean; tone?: Tone; busy?: boolean; icon?: ReactNode; compact?: boolean;
}) {
  const { color } = useUi();
  const kind: Tone = tone ?? (quiet ? 'quiet' : 'primary');
  const background = { primary: color.primary, quiet: color.soft, sage: color.sage }[kind];
  const foreground = { primary: color.onPrimary, quiet: color.primary, sage: color.onSage }[kind];
  return <Pressable accessibilityRole="button" accessibilityState={{ disabled: busy, busy }} disabled={busy}
    onPress={action} style={({ pressed }) => ({
      minHeight: compact ? 44 : 52, paddingHorizontal: compact ? 16 : 22, paddingVertical: 10,
      borderRadius: radius.pill, backgroundColor: background,
      borderWidth: kind === 'quiet' ? 1 : 0, borderColor: color.border,
      flexDirection: 'row', alignItems: 'center', justifyContent: 'center', gap: 9,
      opacity: pressed ? 0.82 : 1, transform: [{ scale: pressed ? 0.98 : 1 }],
    })}>
    {busy ? <ActivityIndicator color={foreground} size="small" /> : icon}
    <Text style={{ color: foreground, fontSize: 15, fontWeight: '700', flexShrink: 1 }}>{label}</Text>
  </Pressable>;
}

export function IconButton({ label, action, children, onBanner }: PropsWithChildren<{
  label: string; action: () => void; onBanner?: boolean;
}>) {
  const { color } = useUi();
  return <Pressable accessibilityRole="button" accessibilityLabel={label} onPress={action} hitSlop={4}
    style={({ pressed }) => [layout.center, {
      width: 48, height: 48, borderRadius: 24, borderWidth: 1,
      backgroundColor: onBanner ? color.glass : color.surface, borderColor: onBanner ? color.glassBorder : color.border,
      opacity: pressed ? 0.75 : 1,
    }]}>
    {children}
  </Pressable>;
}

/** One-tap light/dark switch. Choosing System again is in More > Settings. */
export function ThemeToggle() {
  const { color, t, isDark } = useUi();
  const setAppearance = usePreferences(state => state.setAppearance);
  const Icon = isDark ? Sun : Moon;
  return <IconButton label={t.switchTheme} action={() => void setAppearance(isDark ? 'light' : 'dark').catch(() => {})}>
    <Icon size={20} color={color.primary} />
  </IconButton>;
}

export function Segmented<T extends string>({ options, value, change, label }: {
  options: { value: T; label: string }[]; value: T; change: (value: T) => void; label: string;
}) {
  const { color } = useUi();
  return <View accessibilityRole="radiogroup" accessibilityLabel={label} style={{
    flexDirection: 'row', padding: 4, gap: 4, borderRadius: radius.pill,
    backgroundColor: color.soft, borderWidth: 1, borderColor: color.border,
  }}>
    {options.map(option => {
      const selected = option.value === value;
      return <Pressable key={option.value} accessibilityRole="radio" accessibilityState={{ selected }}
        onPress={() => change(option.value)} style={[layout.center, {
          flex: 1, minHeight: 44, paddingHorizontal: 8, borderRadius: radius.pill,
          backgroundColor: selected ? color.primary : 'transparent',
        }]}>
        <Text numberOfLines={1} style={{ color: selected ? color.onPrimary : color.text, fontWeight: '700', fontSize: 14 }}>
          {option.label}
        </Text>
      </Pressable>;
    })}
  </View>;
}

export function IconBadge({ icon: Icon, size = 42 }: { icon: ComponentType<{ size?: number; color?: string }>; size?: number }) {
  const { color } = useUi();
  return <View style={[layout.center, { width: size, height: size, borderRadius: size / 2, backgroundColor: color.soft }]}>
    <Icon size={Math.round(size * 0.48)} color={color.primary} />
  </View>;
}

export function QuickAction({ label, icon, action }: {
  label: string; icon: ComponentType<{ size?: number; color?: string }>; action: () => void;
}) {
  const { color } = useUi();
  return <Pressable accessibilityRole="button" accessibilityLabel={label} onPress={action}
    style={({ pressed }) => ({ flex: 1, alignItems: 'center', gap: 8, opacity: pressed ? 0.75 : 1 })}>
    <View style={[layout.center, { width: 62, height: 62, borderRadius: 22, borderWidth: 1,
      backgroundColor: color.surface, borderColor: color.border }]}>
      <IconBadge icon={icon} size={44} />
    </View>
    <Text numberOfLines={2} style={{ color: color.text, fontSize: 12.5, fontWeight: '600', textAlign: 'center' }}>{label}</Text>
  </Pressable>;
}

export function Row({ label, value, action, icon }: {
  label: string; value?: string | null; action?: () => void; icon?: ReactNode;
}) {
  const { color } = useUi();
  const content = <>
    {icon ? <View style={[layout.center, { width: 42, height: 42, borderRadius: 21, backgroundColor: color.soft }]}>
      {icon}
    </View> : null}
    <View style={layout.fill}>
      <Text style={{ color: color.text, fontWeight: '700', fontSize: 16 }}>{label}</Text>
      {value ? <Text style={{ color: color.muted, fontSize: 13, marginTop: 3 }}>{value}</Text> : null}
    </View>
    {action ? <ChevronRight color={color.muted} size={20} /> : null}
  </>;
  const style = [layout.row, { minHeight: 54, paddingVertical: 6 }];
  return action
    ? <Pressable style={({ pressed }) => [style, { opacity: pressed ? 0.7 : 1 }]} accessibilityRole="button" onPress={action}>
      {content}
    </Pressable>
    : <View style={style}>{content}</View>;
}

export function Divider() {
  const { color } = useUi();
  return <View style={{ height: StyleSheet.hairlineWidth, backgroundColor: color.border, marginLeft: 54 }} />;
}

export function Field({ label, ...props }: ComponentPropsWithRef<typeof TextInput> & { label: string }) {
  const { color } = useUi();
  return <View style={{ gap: 7 }}>
    <Text style={{ color: color.text, fontWeight: '700', fontSize: 14 }}>{label}</Text>
    <TextInput {...props} accessibilityLabel={label} placeholderTextColor={color.muted}
      style={{ backgroundColor: color.soft, color: color.text, borderColor: color.border,
        borderWidth: 1, borderRadius: radius.field, minHeight: 52, fontSize: 16, paddingHorizontal: 16 }} />
  </View>;
}

export function ErrorText({ children }: PropsWithChildren) {
  const { color } = useUi();
  return <Text accessibilityLiveRegion="polite" style={{ color: color.error, fontSize: 14, lineHeight: 21 }}>
    {children}
  </Text>;
}

export function Sheet({ title, onClose, children, scroll = true }: PropsWithChildren<{
  title: string; onClose: () => void; scroll?: boolean;
}>) {
  const { t, color } = useUi();
  return <Modal animationType="slide" onRequestClose={onClose} statusBarTranslucent>
    <SafeAreaView style={{ backgroundColor: color.background, flex: 1 }}>
      <Backdrop />
      <View style={[layout.row, { paddingHorizontal: 20, paddingTop: 6, paddingBottom: 4 }]}>
        <View style={layout.fill}><Heading>{title}</Heading></View>
        <IconButton label={t.close} action={onClose}><X color={color.text} size={22} /></IconButton>
      </View>
      {scroll ? <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={layout.content}>
        {children}
      </ScrollView> : children}
    </SafeAreaView>
  </Modal>;
}

/** A label and an amount on one line; strong for totals. */
export function Amount({ label, value, strong }: { label: string; value: string; strong?: boolean }) {
  const { color } = useUi();
  return <View style={layout.between}>
    <Text style={{ color: strong ? color.text : color.muted, fontSize: strong ? 17 : 15, fontWeight: strong ? '800' : '600' }}>
      {label}
    </Text>
    <Text style={{ color: color.text, fontSize: strong ? 20 : 15, fontWeight: strong ? '800' : '600' }}>{value}</Text>
  </View>;
}

export function SmallField({ label, value, change, suffix, error, placeholder }: {
  label: string; value: string; change: (text: string) => void; suffix?: string; error?: boolean; placeholder?: string;
}) {
  const { color } = useUi();
  return <View style={{ flex: 1, gap: 5 }}>
    <Text style={{ color: color.muted, fontSize: 12.5, fontWeight: '700' }}>{label}</Text>
    <View style={[layout.row, { gap: 6, minHeight: 48, paddingHorizontal: 12, borderRadius: radius.field, borderWidth: 1,
      backgroundColor: color.soft, borderColor: error ? color.error : color.border }]}>
      <TextInput accessibilityLabel={label} value={value} onChangeText={change} keyboardType="decimal-pad"
        selectTextOnFocus placeholder={placeholder} placeholderTextColor={color.muted}
        style={{ flex: 1, minWidth: 0, color: color.text, fontSize: 17, fontWeight: '700',
          paddingVertical: 8 }} />
      {suffix ? <Text style={{ color: color.muted, fontSize: 13 }}>{suffix}</Text> : null}
    </View>
  </View>;
}
