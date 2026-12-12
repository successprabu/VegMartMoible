# Business rules

An account belongs to one organization. An owner can see all its branches. A manager or staff member can see assigned branches and can only edit branch details when granted permission. Account deactivation revokes existing sessions. Branch code and username uniqueness is case-insensitive through canonicalization. The first owner is provisioned by the operator.

Owners can maintain product categories and products. Product codes and selling units remain fixed once created so later documents can reference stable catalog entries. Staff and managers with a branch assignment can browse active products. An inactive product stays available in the owner's catalog.

Round each invoice line to the nearest paise before totaling the invoice. Preserve the posted rounded amount on each line so receipts and returns reconcile to the original invoice. A line amount is quantity × rate rounded half away from zero to paise, less the line's discount. Discounts are per line only, so returns can reverse a line exactly. Quantities carry up to three decimals in the product's selling unit. Rates are per selling unit. There is no unit conversion on a bill.

Customers and suppliers are kept in one list per business. Any account with a branch can add one at the counter. Owners and managers can edit them or mark them inactive. A bill can be paid in cash, UPI, card or bank transfer, split across modes. Whatever is not paid stays on credit against the chosen customer or supplier, and a bill with credit must name one. Their outstanding balance is the sum of the unpaid parts of their bills until payments and collections arrive in Phase 3.

The business date of a bill is today's date in the business's time zone, set by the server. Bills cannot be backdated. Posted bills are immutable. Returns and corrections arrive as linked documents.

A return is always linked to its bill and can take back at most what is left on each line. Each returned line is valued at its share of the posted line amount (proportional, rounded to paise, with the last return of a line taking the remainder), so returns reconcile exactly to the bill. A return first comes off what is still owed on that bill; only the rest is paid back. Sale returns go back into stock at the FIFO cost they left with. Purchase returns take the purchase's own batch first, then the oldest stock, and can never take stock below zero. Spoiled returns are written off with a stock count.

A stock count records the quantity actually on hand. The difference posts to the ledger: losses at FIFO cost, oldest first, and gains at the branch's average cost (or the last purchase cost when nothing is on hand). Only owners and managers can count stock or set a branch's own prices and minimum stock. A product is low on stock when its quantity is at or below the branch minimum.

A sale cannot take more than the branch holds. Staff see quantities and selling figures but not stock cost, value or profit.

Record purchase-linked transport and loading charges as operating expenses. Exclude those charges from FIFO inventory cost and deduct them once in operating profit.

Post sales, purchases, wastage and transfers against a stock ledger. Allocate sales against FIFO layers and preserve cost on transfers and linked returns. Each purchase line opens a FIFO layer at its posted amount. A sale takes layers oldest first. A partial take costs the layer's remaining value × taken ÷ remaining quantity, rounded to paise, and the last unit takes whatever value remains, so a layer releases exactly what it was bought for. Each line's cost is stored on the sale line. Gross profit is recognized revenue minus cost of goods sold. Deduct operating expenses and recognized wastage once when calculating net operating profit.

Money received from a customer or paid to a supplier later is a settlement. It clears the oldest open bills first (or a chosen bill first), can never exceed what is owed, and keeps each bill's outstanding amount. The account statement lists bills (the credit part adds to the balance), returns (their credit comes off) and settlements (come off) with a running balance.

Wastage is written off at FIFO cost the moment an owner or manager records it, and cannot exceed what is on hand. Net profit for a day is gross profit less expenses, purchase transport and the value lost to wastage and stock counts, each counted once. The daily closing expects opening cash (what the last closing left after cash taken out) plus cash sales, cash collected from customers and cash back from suppliers, less cash refunds to customers, cash purchases, cash paid to suppliers, and cash expenses with purchase transport (taken as paid in cash). The counted cash and the difference are kept as they were at the count.

A stock transfer is asked for by either branch and sent by an owner or manager of the source branch. Sending takes the goods out of the source at FIFO cost; they are in transit until the destination confirms what arrived, which enters its stock at that cost. Anything sent but not received is a transit shortage, valued at its share of the cost and counted as wastage at the destination on the day of receipt. Each step happens once: repeating it changes nothing.

A sale or purchase made offline is posted when the phone reconnects, at the stock and FIFO cost of that moment, on the business day it was made (up to 7 days back). If that day is already closed it joins the current day. If stock is short by then, the bill is refused and stays on the phone until it is retried or discarded; it is never posted twice.
