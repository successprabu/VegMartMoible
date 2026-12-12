import { useQuery } from '@tanstack/react-query';
import { api, Profile, queryClient } from './api';

export type Unit = 'Kilogram' | 'Gram' | 'Piece' | 'Bag' | 'Box' | 'Bunch';
export type PartyKind = 'Customer' | 'Supplier';
export type PaymentMode = 'Cash' | 'Upi' | 'Card' | 'Bank';
export type TradeKind = 'sale' | 'purchase';
export type Party = { id: string; kind: PartyKind; name: string; phone: string | null; address: string | null;
  active: boolean; balance: number };
/** Prices are what this branch bills at. branchRetailPrice and branchWholesalePrice are its own overrides. */
export type StockItem = { productId: string; code: string; name: string; unit: Unit; quantity: number;
  value: number | null; retailPrice: number | null; wholesalePrice: number | null; branchRetailPrice?: number | null;
  branchWholesalePrice?: number | null; minimumStock?: number | null; low?: boolean };
export type StockPage = { items: StockItem[]; nextAfter: string | null };
export type TradeLine = { productId: string; productCode: string; productName: string; unit: Unit; quantity: number;
  rate: number; discount: number; amount: number; cost: number | null; lineNumber: number; returned: number;
  returnedAmount: number };
export type ReturnKind = 'SaleReturn' | 'PurchaseReturn';
export type ReturnSummary = { id: string; number: string; kind: ReturnKind; sourceNumber: string;
  partyName: string | null; total: number; refunded: number; credit: number; items: number; createdAt: string };
export type ReturnPage = { items: ReturnSummary[]; nextBefore: number | null };
export type ReturnDocument = { id: string; number: string; kind: ReturnKind; branchId: string; sourceId: string;
  sourceNumber: string; partyId: string | null; partyName: string | null; businessDate: string; total: number;
  refunded: number; credit: number; cost: number | null; note: string | null; createdBy: string; createdAt: string;
  lines: TradeLine[]; payments: { mode: PaymentMode; amount: number }[] };
export type AdjustmentReason = 'Count' | 'Damaged' | 'Other' | 'Spoiled' | 'WeightLoss';
export type TradeDocument = { id: string; number: string; branchId: string; partyId: string | null;
  partyName: string | null; businessDate: string; total: number; paid: number; balance: number;
  transportCharges: number | null; costOfGoods: number | null; note: string | null; createdBy: string;
  createdAt: string; lines: TradeLine[]; payments: { mode: PaymentMode; amount: number }[]; outstanding: number;
  returns: ReturnSummary[]; settledLater: number };
export type SettlementDocument = { id: string; number: string; kind: PartyKind; branchId: string; partyId: string;
  partyName: string; businessDate: string; amount: number; balanceAfter: number; note: string | null;
  createdBy: string; createdAt: string; payments: { mode: PaymentMode; amount: number }[];
  allocations: { billId: string; billNumber: string; amount: number }[] };
export type SettlementSummary = { id: string; number: string; kind: PartyKind; partyId: string; partyName: string;
  amount: number; createdAt: string };
export type SettlementPage = { items: SettlementSummary[]; nextBefore: number | null };
export type EntryKind = 'Sale' | 'Purchase' | 'SaleReturn' | 'PurchaseReturn' | 'Collection' | 'SupplierPayment';
export type StatementEntry = { kind: EntryKind; id: string; branchId: string; number: string; businessDate: string;
  createdAt: string; total: number; change: number; balanceAfter: number };
export type PartyStatement = { party: Party; openingBalance: number; entries: StatementEntry[] };
export type TradeSummary = { id: string; number: string; partyName: string | null; total: number; balance: number;
  items: number; createdAt: string };
export type TradePage = { items: TradeSummary[]; nextBefore: number | null };
export type MovementKind = 'Purchase' | 'Sale' | 'SaleReturn' | 'PurchaseReturn' | 'Adjustment' | 'TransferOut'
  | 'TransferIn';
export type Movement = { id: number; kind: MovementKind; documentNumber: string; quantity: number; value: number;
  quantityAfter: number; businessDate: string; createdAt: string };
export type DaySummary = { businessDate: string; salesCount: number; sales: number; costOfGoods: number;
  grossProfit: number; creditSales: number; purchaseCount: number; purchases: number; transportCharges: number;
  creditPurchases: number; stockValue: number; salesReturns: number; purchaseReturns: number; lowStock: number;
  collections: number; supplierPayments: number; expenses: number; wastage: number | null; netProfit: number | null;
  closed: boolean };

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

/**
 * A returned quantity's share of a posted line amount, in paise, matching the API: proportional and rounded,
 * with the return that takes the last of the line taking whatever is left.
 */
export function returnSharePaise(line: TradeLine, quantityMilli: number) {
  const lineMilli = Math.round(line.quantity * 1000);
  const remaining = Math.round(line.amount * 100) - Math.round(line.returnedAmount * 100);
  if (Math.round(line.returned * 1000) + quantityMilli === lineMilli) return remaining;
  return Math.min(remaining, Math.round(Math.round(line.amount * 100) * quantityMilli / lineMilli));
}

/** Line amount in paise, matching the API: quantity × rate rounded half away from zero, less the discount. */
export function linePaise(quantityMilli: number, ratePaise: number, discountPaise = 0) {
  return Math.round(quantityMilli * ratePaise / 1000) - discountPaise;
}

export const fromUnits = (units: number, scale: number) => units / 10 ** scale;

/** The decimal text as a JSON number. JSON numbers keep these short decimals exact for the API's decimal type. */
export const asNumber = (units: number, scale: number) => Number((units / 10 ** scale).toFixed(scale));
