# Changelog

## Unreleased

- Quick wins for billing: tap a quantity chip (¼, ½, 1, 2, 5 kg or similar for other units) instead of typing it, hint text in the product search and rate/discount fields, product codes that just repeat the name are hidden, and the Sales/Purchase/Stock heroes are more compact so the list below is not pushed off screen.
- Added offline billing: sales and purchases made without a connection are saved on the phone and sent automatically when it returns, without ever posting twice. The app opens offline with the last seen data, the product picker searches products saved on the phone, and waiting or refused bills are listed with Send now, Retry and Discard. Bills keep the business day they were made. No migration; needs a new APK build.
- Added reports: today, last 7 days, 30 days or a year for one branch or all branches, with net sales, profit, expenses, wastage, a sales-by-day chart, branch comparison, best sellers and what is owed both ways, shareable as a PDF. Home shows a 7-day sales chart. No migration.
- Added stock transfers between branches: ask another branch for stock or send it straight away, see what is on the way, and confirm what arrived. Stock moves at its purchase cost and anything lost on the way counts as wastage. New migration: StockTransfers.
- Added expenses (common categories or your own, cancel a mistake), wastage (spoiled, damaged or weight loss, written off at purchase cost) and the daily cash closing (expected cash from every cash movement, counted cash, shortfall or excess, cash taken out). Home now shows expenses, collections and net profit, and has quick actions for them. New migration: ExpensesWastageClosing.
- Added payments against credit: receive money from customers and pay suppliers from their account or straight from a bill. Each payment clears the oldest bills first, cannot exceed what is owed, and gives a receipt to share as a PDF. Customer and supplier accounts now show a statement with a running balance that can be shared on WhatsApp. New migration: PartySettlements.
- Credit amounts on bill lists are shown in amber instead of error red.
- Database migrations now apply automatically: the deploy workflow keeps `Database__MigrateOnStartup=true` on the Azure app, so each deploy migrates before it serves requests.
- Added sale and purchase returns linked to the original bill. Each returned line is reversed at its posted amount and FIFO cost, comes off what is still owed on the bill first, and the rest is paid back. Returns cannot exceed what is left on a line, and a purchase return cannot take stock below zero.
- Added stock counts (physical verification): the counted quantity replaces the system quantity and the difference posts at FIFO cost.
- Added branch-specific retail and wholesale prices and a minimum stock per branch, with low-stock alerts on Home and a Low stock filter on the Stock tab.
- Bills and returns can be shared as PDFs through the phone's share list, including WhatsApp. New migration: ReturnsAdjustmentsBranchPrices.
- Added customers and suppliers, purchase and sale bills with split payments and credit, FIFO stock costing, a stock ledger and today's branch totals. The Sales, Purchase and Stock tabs now work, and products can carry retail and wholesale prices.
- Pinned Microsoft.Bcl.Cryptography 10.0.16 to clear advisory GHSA-jhxf-6qff-p2jg, which failed the API build.

- Restyled the Android app with premium light and dark themes (forest glass cards, serif headings, pill controls, floating bottom bar), a one-tap theme switch and a dashboard with quick actions.
- Added first-time setup from Swagger, optional migrations on startup and password change for signed-in accounts.
- Added the ASP.NET Core 10 and React Native Android foundation.
- Added tenant onboarding, branch administration, account grants, audit history and revocable rotating sessions.
- Added English and Tamil, system/light/dark appearance and branch selection.
- Added category and product administration, searchable catalog pages and inactive product controls.
- Added PostgreSQL migrations, API and unit coverage, and setup and deployment documentation.
