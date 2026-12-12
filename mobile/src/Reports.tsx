import { useMemo, useState } from 'react';
import { Pressable, Text, View } from 'react-native';
import { useQuery } from '@tanstack/react-query';
import Svg, { Line, Path } from 'react-native-svg';
import Share2 from 'lucide-react-native/icons/share-2';
import { api, Profile } from './api';
import { useBranches, useWorkingBranch } from './Branches';
import type { Message } from './localization';
import { usePreferences, useUi } from './preferences';
import { sharePdf } from './share';
import { money, quantity, Unit } from './trade';
import { Amount, Body, Button, Card, Divider, ErrorText, Eyebrow, Heading, Hero, Segmented, Sheet, layout } from './ui';

type Totals = { bills: number; sales: number; salesReturns: number; netSales: number; costOfGoods: number | null;
  grossProfit: number | null; expenses: number; wastage: number | null; netProfit: number | null; purchases: number;
  purchaseReturns: number; collections: number; supplierPayments: number };
type Day = { date: string; netSales: number; grossProfit: number | null; expenses: number };
type BranchRow = { branchId: string; name: string; netSales: number; grossProfit: number | null; netProfit: number | null;
  receivable: number; stockValue: number | null };
type ProductRow = { productId: string; name: string; unit: Unit; quantity: number; amount: number };
export type BusinessReport = { from: string; to: string; branchId: string | null; totals: Totals; receivable: number;
  payable: number; stockValue: number | null; days: Day[]; branches: BranchRow[]; topProducts: ProductRow[] };
type Period = 'today' | 'week' | 'month' | 'year';

/** Today's date in the business's time zone as YYYY-MM-DD, and that date moved by a number of days. */
export function businessDay(timeZone: string, offset = 0) {
  const today = new Intl.DateTimeFormat('en-CA', { timeZone, year: 'numeric', month: '2-digit', day: '2-digit' })
    .format(new Date());
  const date = new Date(`${today}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + offset);
  return date.toISOString().slice(0, 10);
}

export function useReport(profile: Profile, from: string, to: string, branchId: string | null) {
  return useQuery({
    queryKey: ['trade', profile.organizationId, 'report', branchId ?? 'all', from, to],
    queryFn: ({ signal }) => api<BusinessReport>(
      `/reports/summary?from=${from}&to=${to}${branchId ? `&branchId=${branchId}` : ''}`, { signal }),
  });
}

type Bar = { key: string; label: string; value: number };

/**
 * Single-series column chart: one hue, 4px rounded tops on a shared baseline, a recessive baseline and the selected
 * value as the only data label. Tapping a column selects it; the latest column is selected first.
 */
export function ColumnChart({ bars, format, title }: { bars: Bar[]; format: (value: number) => string; title: string }) {
  const { color } = useUi();
  const [selected, setSelected] = useState<number>();
  const [width, setWidth] = useState(0);
  const height = 120;
  const max = Math.max(...bars.map(bar => bar.value), 0);
  const active = selected ?? bars.length - 1;
  const gap = bars.length > 20 ? 2 : 6;
  const columnWidth = bars.length ? Math.max((width - gap * (bars.length - 1)) / bars.length, 2) : 0;
  const every = Math.ceil(bars.length / 7);
  return <View accessible accessibilityLabel={`${title}: ${bars.map(bar => `${bar.label} ${format(bar.value)}`).join(', ')}`}
    onLayout={event => setWidth(event.nativeEvent.layout.width)} style={{ gap: 6 }}>
    <Text style={{ color: color.text, fontSize: 15, fontWeight: '800' }}>
      {bars[active] ? `${bars[active].label} · ${format(bars[active].value)}` : ''}
    </Text>
    <View style={{ height }}>
      {width ? <Svg width={width} height={height}>
        {bars.map((bar, index) => {
          const h = max > 0 ? Math.max((bar.value / max) * (height - 4), bar.value > 0 ? 3 : 0) : 0;
          const x = index * (columnWidth + gap);
          const r = Math.min(4, columnWidth / 2, h);
          const y = height - h;
          const d = h <= 0 ? '' : `M${x},${height} L${x},${y + r} Q${x},${y} ${x + r},${y} L${x + columnWidth - r},${y} `
            + `Q${x + columnWidth},${y} ${x + columnWidth},${y + r} L${x + columnWidth},${height} Z`;
          return d ? <Path key={bar.key} d={d} fill={color.chart} opacity={index === active ? 1 : 0.55} /> : null;
        })}
        <Line x1={0} x2={width} y1={height - 0.5} y2={height - 0.5} stroke={color.border} strokeWidth={1} />
      </Svg> : null}
      <View style={{ position: 'absolute', left: 0, right: 0, top: 0, bottom: 0, flexDirection: 'row', gap }}>
        {bars.map((bar, index) => <Pressable key={bar.key} accessibilityLabel={`${bar.label} ${format(bar.value)}`}
          onPress={() => setSelected(index)} style={{ flex: 1 }} />)}
      </View>
    </View>
    <View style={{ flexDirection: 'row', gap }}>
      {bars.map((bar, index) => <Text key={bar.key} numberOfLines={1} style={{ flex: 1, textAlign: 'center', fontSize: 10.5,
        color: index === active ? color.text : color.muted, fontWeight: index === active ? '800' : '500' }}>
        {index % every === 0 || index === active ? bar.label : ''}
      </Text>)}
    </View>
  </View>;
}

/** Branch comparison: one row per branch with its name, a bar against the largest and the value as text. */
function BranchBars({ rows }: { rows: BranchRow[] }) {
  const { t, color } = useUi();
  const max = Math.max(...rows.map(row => row.netSales), 0);
  return <View style={{ gap: 12 }}>
    {rows.map(row => <View key={row.branchId} style={{ gap: 4 }}>
      <View style={layout.between}>
        <Text style={{ color: color.text, fontWeight: '700', flex: 1 }} numberOfLines={1}>{row.name}</Text>
        <Text style={{ color: color.text, fontWeight: '800' }}>{money(row.netSales)}</Text>
      </View>
      <View style={{ height: 10, borderRadius: 5, backgroundColor: color.soft, overflow: 'hidden' }}>
        <View style={{ height: 10, borderRadius: 4, width: `${max > 0 ? Math.max((row.netSales / max) * 100, 1) : 0}%`,
          backgroundColor: color.chart }} />
      </View>
      <Text style={{ color: color.muted, fontSize: 12 }}>
        {[row.netProfit != null ? `${t.netProfit} ${money(row.netProfit)}` : null,
          row.receivable ? `${t.receivable} ${money(row.receivable)}` : null].filter(Boolean).join(' · ')}
      </Text>
    </View>)}
  </View>;
}

function dayLabel(date: string, locale: string, period: Period) {
  const value = new Date(`${date}T00:00:00Z`);
  return new Intl.DateTimeFormat(locale, period === 'week' ? { weekday: 'short', timeZone: 'UTC' }
    : period === 'year' ? { month: 'short', timeZone: 'UTC' } : { day: 'numeric', timeZone: 'UTC' }).format(value);
}

/** Columns for the chart: a column per day, or per month for a year. */
function columns(report: BusinessReport, period: Period, locale: string): Bar[] {
  if (period !== 'year') return report.days.map(day => ({ key: day.date, label: dayLabel(day.date, locale, period),
    value: day.netSales }));
  const months = new Map<string, number>();
  for (const day of report.days) months.set(day.date.slice(0, 7), (months.get(day.date.slice(0, 7)) ?? 0) + day.netSales);
  return [...months].map(([month, value]) => ({ key: month, label: dayLabel(`${month}-01`, locale, period), value }));
}

const escape = (text: string) => text.replace(/[&<>"']/g, character =>
  ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[character]!);

function reportHtml(report: BusinessReport, business: string, scope: string, t: Record<Message, string>) {
  const rows: [string, number | null][] = [[t.netSales, report.totals.netSales], [t.grossProfit, report.totals.grossProfit],
    [t.expenses, report.totals.expenses], [t.wastage, report.totals.wastage], [t.netProfit, report.totals.netProfit],
    [t.purchase, report.totals.purchases], [t.collections, report.totals.collections],
    [t.receivable, report.receivable], [t.payable, report.payable], [t.stockValue, report.stockValue]];
  const line = (label: string, value: number) => `<tr><td>${escape(label)}</td><td class="n">${escape(money(value))}</td></tr>`;
  return `<!DOCTYPE html><html><head><meta charset="utf-8"><style>
  @page { margin: 14mm; } body { font-family: 'Noto Sans Tamil', 'Noto Sans', sans-serif; color: #12261d; font-size: 12px; }
  h1 { font-size: 20px; margin: 0; color: #1d4a35; } h2 { font-size: 14px; margin: 18px 0 6px; color: #1d4a35; }
  .muted { color: #5d6f64; } table { width: 100%; border-collapse: collapse; }
  td, th { padding: 5px 4px; border-bottom: 1px solid #eef2ee; text-align: left; } .n { text-align: right; }
  </style></head><body><h1>${escape(business)}</h1>
  <div class="muted">${escape(t.report)} · ${escape(scope)} · ${escape(report.from)} – ${escape(report.to)}</div>
  <h2>${escape(t.summary)}</h2><table>${rows.filter(([, v]) => v != null).map(([l, v]) => line(l, v!)).join('')}</table>
  <h2>${escape(t.dailySales)}</h2><table>${report.days.filter(d => d.netSales || d.expenses)
    .map(d => line(d.date, d.netSales)).join('')}</table>
  ${report.branches.length > 1 ? `<h2>${escape(t.branchComparison)}</h2><table>${report.branches
    .map(b => line(b.name, b.netSales)).join('')}</table>` : ''}
  ${report.topProducts.length ? `<h2>${escape(t.topProducts)}</h2><table>${report.topProducts
    .map(p => line(`${p.name} · ${quantity(p.quantity, p.unit)}`, p.amount)).join('')}</table>` : ''}
  </body></html>`;
}

/** Period reports: totals, a daily chart, branch comparison, best sellers and what is owed, shareable as a PDF. */
export function Reports({ profile, close }: { profile: Profile; close: () => void }) {
  const { t, color } = useUi();
  const language = usePreferences(state => state.language);
  const locale = language === 'ta' ? 'ta-IN' : 'en-IN';
  const working = useWorkingBranch(profile);
  const branches = useBranches(profile).data ?? [];
  const [period, setPeriod] = useState<Period>('week');
  const [scope, setScope] = useState<'branch' | 'all'>(working ? 'branch' : 'all');
  const [sharing, setSharing] = useState(false);
  const [failed, setFailed] = useState(false);
  const span = { today: 0, week: 6, month: 29, year: 364 }[period];
  const to = businessDay(profile.timeZone);
  const from = businessDay(profile.timeZone, -span);
  const branchId = scope === 'branch' && working ? working.id : null;
  const query = useReport(profile, from, to, branchId);
  const report = query.data;
  const bars = useMemo(() => report ? columns(report, period, locale) : [], [report, period, locale]);
  const scopeName = branchId ? working!.name : t.allBranches;
  async function share() {
    if (!report) return;
    setSharing(true);
    setFailed(false);
    try {
      await sharePdf(reportHtml(report, profile.organizationName, scopeName, t), `${t.report} ${from} ${to}`, t.shareReport);
    } catch {
      setFailed(true);
    } finally {
      setSharing(false);
    }
  }
  const tiles: [Message, number | null][] = report ? [
    ['grossProfit', report.totals.grossProfit], ['expenses', report.totals.expenses], ['wastage', report.totals.wastage],
    ['netProfit', report.totals.netProfit], ['purchase', report.totals.purchases], ['collections', report.totals.collections],
  ] : [];
  return <Sheet title={t.reports} onClose={close}>
    <Segmented label={t.period} value={period} change={setPeriod}
      options={(['today', 'week', 'month', 'year'] as const).map(value => ({ value, label: t[`period_${value}`] }))} />
    {branches.length > 1 && working ? <Segmented label={t.branches} value={scope} change={setScope}
      options={[{ value: 'branch', label: working.name }, { value: 'all', label: t.allBranches }]} /> : null}
    {query.isError ? <Card>
      <ErrorText>{t.genericError}</ErrorText>
      <Button quiet label={t.retry} action={() => void query.refetch()} />
    </Card> : null}
    {!report ? query.isPending ? <Body>{t.loading}</Body> : null : <>
      <Hero>
        <View style={{ gap: 6, paddingRight: 96, minHeight: 80 }}>
          <Eyebrow tone={color.bannerMuted}>{t.netSales} · {scopeName}</Eyebrow>
          <Text style={{ color: color.onBanner, fontSize: 32, fontWeight: '800' }}>{money(report.totals.netSales)}</Text>
          <Text style={{ color: color.bannerMuted, fontSize: 13.5 }}>
            {report.totals.bills} {t.bills}{report.totals.salesReturns ? ` · ${t.returns} ${money(report.totals.salesReturns)}` : ''}
          </Text>
        </View>
      </Hero>
      <Card style={[layout.row, { flexWrap: 'wrap', rowGap: 14 }]}>
        {tiles.filter(([, value]) => value != null).map(([label, value]) => <View key={label} style={{ width: '31%', gap: 4 }}>
          <Text style={{ color: color.muted, fontSize: 12.5, fontWeight: '700' }}>{t[label]}</Text>
          <Text style={{ color: value! < 0 ? color.warning : color.text, fontSize: 16, fontWeight: '800' }}>{money(value!)}</Text>
        </View>)}
      </Card>
      {bars.length > 1 ? <Card>
        <Eyebrow>{t.dailySales}</Eyebrow>
        <ColumnChart bars={bars} format={money} title={t.dailySales} />
      </Card> : null}
      <Card>
        <Amount label={t.receivable} value={money(report.receivable)} />
        <Amount label={t.payable} value={money(report.payable)} />
        {report.stockValue != null ? <Amount label={t.stockValue} value={money(report.stockValue)} /> : null}
      </Card>
      {report.branches.length > 1 ? <Card>
        <Eyebrow>{t.branchComparison}</Eyebrow>
        <BranchBars rows={report.branches} />
      </Card> : null}
      {report.topProducts.length ? <Card>
        <Eyebrow>{t.topProducts}</Eyebrow>
        {report.topProducts.map((product, index) => <View key={product.productId}>
          {index ? <Divider /> : null}
          <Amount label={`${index + 1}. ${product.name} · ${quantity(product.quantity, product.unit)}`} value={money(product.amount)} />
        </View>)}
      </Card> : null}
      <Button tone="sage" label={t.shareReport} busy={sharing} action={() => void share()}
        icon={<Share2 color={color.onSage} size={19} />} />
      {failed ? <ErrorText>{t.shareFailed}</ErrorText> : null}
    </>}
  </Sheet>;
}

/** Home card: the last seven days of sales for the working branch (or all branches) with a link to reports. */
export function WeekCard({ profile, open }: { profile: Profile; open: () => void }) {
  const { t, color } = useUi();
  const language = usePreferences(state => state.language);
  const working = useWorkingBranch(profile);
  const query = useReport(profile, businessDay(profile.timeZone, -6), businessDay(profile.timeZone), working?.id ?? null);
  if (!query.data) return null;
  const bars = columns(query.data, 'week', language === 'ta' ? 'ta-IN' : 'en-IN');
  return <Card>
    <View style={layout.between}>
      <Heading size={18}>{t.last7Days}</Heading>
      <Text style={{ color: color.text, fontSize: 16, fontWeight: '800' }}>{money(query.data.totals.netSales)}</Text>
    </View>
    <ColumnChart bars={bars} format={money} title={t.last7Days} />
    <Button quiet compact label={t.seeReports} action={open} />
  </Card>;
}
