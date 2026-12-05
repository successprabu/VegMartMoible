import type { ComponentPropsWithRef, PropsWithChildren, ReactNode } from 'react';
import {
  ActivityIndicator, Modal, Pressable, ScrollView, StyleSheet, Text, TextInput, View,
} from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import ArrowRight from 'lucide-react-native/icons/arrow-right';
import Leaf from 'lucide-react-native/icons/leaf';
import X from 'lucide-react-native/icons/x';
import { useUi } from './preferences';

export const layout = StyleSheet.create({
  content: { paddingHorizontal: 20, paddingTop: 16, paddingBottom: 32, gap: 16 },
  row: { flexDirection: 'row', alignItems: 'center', gap: 12 },
  fill: { flex: 1 },
  hero: { borderRadius: 28, paddingHorizontal: 24, paddingVertical: 26, gap: 12 },
  card: { borderRadius: 20, borderWidth: 1, padding: 16, gap: 12 },
});

export function Screen({ children }: PropsWithChildren) {
  const { color } = useUi();
  return <SafeAreaView edges={['top']} style={{ flex: 1, backgroundColor: color.background }}>
    <ScrollView contentContainerStyle={layout.content} keyboardShouldPersistTaps="handled">
      {children}
    </ScrollView>
  </SafeAreaView>;
}

export function Heading({ children, size = 28 }: PropsWithChildren<{ size?: number }>) {
  const { color } = useUi();
  return <Text accessibilityRole="header" style={{ color: color.text, fontSize: size, fontWeight: '800' }}>
    {children}
  </Text>;
}

export function Body({ children }: PropsWithChildren) {
  const { color } = useUi();
  return <Text style={{ color: color.muted, fontSize: 15, lineHeight: 23 }}>{children}</Text>;
}

export function Card({ children }: PropsWithChildren) {
  const { color } = useUi();
  return <View style={[layout.card, { backgroundColor: color.surface, borderColor: color.border }]}>{children}</View>;
}

export function Brand() {
  const { color, t } = useUi();
  return <View style={layout.row}>
    <View style={{ width: 48, height: 48, borderRadius: 16, backgroundColor: color.soft,
      alignItems: 'center', justifyContent: 'center' }}>
      <Leaf size={24} color={color.primary} />
    </View>
    <View style={layout.fill}>
      <Text style={{ color: color.text, fontSize: 19, fontWeight: '800' }}>{t.brand}</Text>
      <Text style={{ color: color.muted, fontSize: 12 }}>{t.company}</Text>
    </View>
  </View>;
}

export function Button({ label, action, quiet, busy, icon }: {
  label: string; action: () => void; quiet?: boolean; busy?: boolean; icon?: ReactNode;
}) {
  const { color } = useUi();
  const foreground = quiet ? color.primary : color.onPrimary;
  return <Pressable accessibilityRole="button" accessibilityState={{ disabled: busy, busy }} disabled={busy}
    onPress={action} style={({ pressed }) => ({
      minHeight: 50, paddingHorizontal: 16, paddingVertical: 10, borderRadius: 15,
      backgroundColor: quiet ? color.soft : color.primary, flexDirection: 'row',
      alignItems: 'center', justifyContent: 'center', gap: 9, opacity: pressed ? 0.8 : 1,
    })}>
    {busy ? <ActivityIndicator color={foreground} size="small" /> : icon}
    <Text style={{ color: foreground, fontSize: 15, fontWeight: '700', flexShrink: 1 }}>{label}</Text>
  </Pressable>;
}

export function Row({ label, value, action, icon }: {
  label: string; value?: string | null; action?: () => void; icon?: ReactNode;
}) {
  const { color } = useUi();
  const content = <>
    {icon}
    <View style={layout.fill}>
      <Text style={{ color: color.text, fontWeight: '700', fontSize: 16 }}>{label}</Text>
      {value ? <Text style={{ color: color.muted, fontSize: 13, marginTop: 4 }}>{value}</Text> : null}
    </View>
    {action ? <ArrowRight color={color.primary} size={18} /> : null}
  </>;
  const style = [layout.row, { minHeight: 54, paddingVertical: 8 }];
  return action
    ? <Pressable style={style} accessibilityRole="button" onPress={action}>{content}</Pressable>
    : <View style={style}>{content}</View>;
}

export function Field({ label, ...props }: ComponentPropsWithRef<typeof TextInput> & { label: string }) {
  const { color } = useUi();
  return <View style={{ gap: 6 }}>
    <Text style={{ color: color.text, fontWeight: '700', fontSize: 14 }}>{label}</Text>
    <TextInput {...props} accessibilityLabel={label} placeholderTextColor={color.muted}
      style={{ backgroundColor: color.background, color: color.text, borderColor: color.border,
        borderWidth: 1, borderRadius: 13, minHeight: 50, fontSize: 16, paddingHorizontal: 13 }} />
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
      <View style={[layout.row, { paddingHorizontal: 20, marginBottom: 4 }]}>
        <View style={layout.fill}><Heading>{title}</Heading></View>
        <Pressable accessibilityRole="button" accessibilityLabel={t.close} onPress={onClose}
          style={{ minWidth: 48, minHeight: 48, alignItems: 'center', justifyContent: 'center' }}>
          <X color={color.text} size={24} />
        </Pressable>
      </View>
      {scroll ? <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={layout.content}>
        {children}
      </ScrollView> : children}
    </SafeAreaView>
  </Modal>;
}
