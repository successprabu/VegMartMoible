# Android UI guidelines

Use green, forest and neutral surfaces with consistent typography, rounded cards and semantic Lucide symbols. Use left-aligned labels, a 48 dp minimum primary touch target, meaningful accessibility names and color contrast in both themes. Keep business data and names flexible enough for Tamil text and Android font scaling.

The foundation uses Home, Sales, Purchase, Stock and More tabs. Home contains the current business and branch selector. More contains branch and account administration, audit history and device settings. Owners can select all branches, administer accounts and review audit history. Other roles see assigned branches and their permitted actions.

More also provides the product catalog for owners and branch-assigned accounts. Use a virtualized list with debounced name/code search and a category filter. Expose product and category editing to owners.

Use a visible localized error and a retry path when a request fails. Use a confirmation for account deactivation and sign-out. Later finance screens should prioritize product search, numeric keyboards, automatic totals and the ability to retain unfinished input.
