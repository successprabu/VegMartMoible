import { useQuery } from '@tanstack/react-query';
import { api, Profile, queryClient } from './api';

export type Unit = 'Kilogram' | 'Gram' | 'Piece' | 'Bag' | 'Box' | 'Bunch';
export type PartyKind = 'Customer' | 'Supplier';
export type PaymentMode = 'Cash' | 'Upi' | 'Card' | 'Bank';
export type TradeKind = 'sale' | 'purchase';
export type Party = { id: string; kind: PartyKind; name: string; phone: string | null; address: string | null;
  active: boolean; balance: number };
export type StockItem = { productId: string; code: string; name: string; unit: Unit; quantity: number; value: number;
  retailPrice: number | null; wholesalePrice: number | null };
export type StockPage = { items: StockItem[]; nextAfter: string | null };
export type TradeLine = { productId: string; productCode: string; productName: string; unit: Unit; quantity: number;
  rate: number; discount: number; amount: number; cost: number | null };
export type TradeDocument = { id: string; number: string; branchId: string; partyId: string | null;
  partyName: string | null; businessDate: string; total: number; paid: number; balance: number;
  transportCharges: number | null; costOfGoods: number | null; note: string | null; createdBy: string;
  createdAt: string; lines: TradeLine[]; payments: { mode: PaymentMode; amount: number }[] };
export type TradeSummary = { id: string; number: string; partyName: string | null; total: number; balance: number;
  items: number; createdAt: string };
export type TradePage = { items: TradeSummary[]; nextBefore: number | null };
export type Movement = { id: number; kind: 'Purchase' | 'Sale'; documentNumber: string; quantity: number; value: number;
  quantityAfter: number; businessDate: string; createdAt: string };
export type DaySummary = { businessDate: string; salesCount: number; sales: number; costOfGoods: number;
  grossProfit: number; creditSales: number; purchaseCount: number; purchases: number; transportCharges: number;
  creditPurchases: number; stockValue: number };

export const unitShort = { Kilogram: 'kg', Gram: 'g', Piece: 'pc', Bag: 'bag', Box: 'box', Bunch: 'bunch' } as const;

export const tradeKey = (profile: Profile, branchId: string) => ['trade', profile.organizationId, branchId] as const;
export const partiesKey = (profile: Profile) => ['parties', profile.organizationId] as const;

/** Refreshes everything a posted bill changes: bills, stock, today's totals and party balances. */
export async function afterPosting(profile: Profile, branchId: string) {
  await Promise.all([
    queryClient.invalidateQueries({ queryKey: tradeKey(profile, branchId) }),
    queryClient.invalidateQueries({ queryKey: partiesKey(profile) }),
  ]);
}

export function useToday(profile: Profile, branchId: string | undefined) {
  return useQuery({
    queryKey: [...tradeKey(profile, branchId ?? ''), 'today'],
    queryFn: ({ signal }) => api<DaySummary>(`/branches/${branchId}/today`, { signal }),
    enabled: !!branchId,
  });
}

const rupees = new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR', minimumFractionDigits: 2 });
const quantities = new Intl.NumberFormat('en-IN', { maximumFractionDigits: 3 });

export const money = (value: number) => rupees.format(value);
export const quantity = (value: number, unit: Unit) => `${quantities.format(value)} ${unitShort[unit]}`;

/**
 * Parses a typed decimal into an exact integer of 10^-scale units, or null when it has
 * more decimals than allowed. Integers keep the preview total free of floating point drift.
 */
export function toUnits(text: string, scale: number): number | null {
  const match = /^(\d{0,12})(?:[.,](\d*))?$/.exec(text.trim());
  if (!match || (!match[1] && !match[2]) || (match[2]?.length ?? 0) > scale) return null;
  return Number(match[1] || '0') * 10 ** scale + Number((match[2] ?? '').padEnd(scale, '0') || '0');
}

/** Line amount in paise, matching the API: quantity × rate rounded half away from zero, less the discount. */
export function linePaise(quantityMilli: number, ratePaise: number, discountPaise = 0) {
  return Math.round(quantityMilli * ratePaise / 1000) - discountPaise;
}

export const fromUnits = (units: number, scale: number) => units / 10 ** scale;

/** The decimal text as a JSON number. JSON numbers keep these short decimals exact for the API's decimal type. */
export const asNumber = (units: number, scale: number) => Number((units / 10 ** scale).toFixed(scale));
