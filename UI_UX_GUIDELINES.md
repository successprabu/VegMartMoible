# Android UI guidelines

Use the "Morning sage" (light) and "Forest night" (dark) palettes in `mobile/src/preferences.ts`: deep forest hero cards with a soft glow and leaf art, frosted translucent cards, sage accents, serif display headings (Android `serif`), pill-shaped buttons and selectors, and a floating rounded bottom bar. Build screens from the shared components in `mobile/src/ui.tsx` (Screen, Hero, Card, Button, Segmented, Row, QuickAction, Sheet) instead of styling ad hoc, and keep semantic Lucide symbols. Appearance defaults to the device setting; the sun/moon button on each main screen switches light and dark directly, and More > Settings > Appearance returns to System. Use left-aligned labels, a 48 dp minimum primary touch target, meaningful accessibility names and color contrast in both themes. Keep business data and names flexible enough for Tamil text and Android font scaling.

The foundation uses Home, Sales, Purchase, Stock and More tabs. Home contains the current business and branch selector. More contains branch and account administration, audit history and device settings. Owners can select all branches, administer accounts and review audit history. Other roles see assigned branches and their permitted actions.

More also provides the product catalog for owners and branch-assigned accounts. Use a virtualized list with debounced name/code search and a category filter. Expose product and category editing to owners.

Use a visible localized error and a retry path when a request fails. Use a confirmation for account deactivation and sign-out. Later finance screens should prioritize product search, numeric keyboards, automatic totals and the ability to retain unfinished input.
