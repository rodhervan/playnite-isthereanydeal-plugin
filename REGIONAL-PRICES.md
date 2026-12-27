# Regional prices for Playnite Desktop

This fork of [Lacro59’s IsThereAnyDeal 3.5](https://github.com/Lacro59/playnite-isthereanydeal-plugin/tree/v3.5) adds a **Regional prices** tab. The fork retains the original extension ID and uses the original settings. Updating from the upstream catalog can replace these changes. Keep a copy of the [installer](https://github.com/rodhervan/playnite-isthereanydeal-plugin/releases/latest) and back up your settings before updating. The upstream MIT license is included.

## Compare a game

1. Open the price-tag icon in Playnite. Choose **Regional prices**.
2. Pick a country for Steam, Epic Games Store and the remaining stores. The country sets the market. Its currency appears in parentheses. **Other stores** includes all available offers from the remaining stores in the selected country. **Off** disables that group without hiding individually added comparisons.
3. Enter a title and press Enter. Choose the intended edition. The table sorts available prices by their estimated USD amount and shows the original currency, price, discount and source.
4. Use **Save game** to keep the selected game locally. **Add by title** saves the typed name even without a catalog match. Explicit names can be resolved to a unique exact match when checked. Select a saved game to refresh its prices. **Remove from saved** affects this local list only.

Use **My wishlist** to pick an imported game or **Compare in USD** on its Wishlist card. The original Wishlist tab, alerts and price histories retain their original single-country behavior. The comparison does not submit purchases or change store account settings. It has no recommendation feed.

## Compare the same store in multiple countries

Use **+ Add store** in the country bar. Pick a store and a country, then choose **Add**. For example, keep Steam set to Colombia and add a second Steam selector for the United States. One row shows the Colombian offer and its USD equivalent. The other shows the US store price. Both use the same game and exchange-rate snapshot.

Use the new selector to change its country or **×** to remove that comparison. The add-on remembers the selectors across restarts. You can add individual stores, such as GOG, or another **Other stores** group. Existing offers stay in the table. When a group and an individual choice cover the same offer, the table lists it once. Battle.net offers appear as **Battle.net (Blizzard)**.

The country menu shows the expected local currency. If IsThereAnyDeal quotes a different currency, check **Source** for the currency notice. An unavailable offer is never treated as a zero price.

## Setup and data sources

- Enable the relevant wishlist in the extension’s **Wishlist** settings. For Steam, open **Libraries → Steam** and choose **Authenticate** if necessary. Save, then use **Refresh → Refresh data** in the original Wishlist view. A price-only refresh uses the existing game list. Manual entries and title searches do not require Steam authentication.
- Search terms go to [IsThereAnyDeal](https://docs.isthereanydeal.com/). Other-store prices use the selected shared market and the currency reported by the service. The service may quote USD for countries it does not cover directly.
- Steam checks its store search by name and country. Epic uses the selected game’s public [Lootwatch](https://lootwatch.cc/) price page, also used when Steam has no matching offer. The comparison requests one game at a time, with throttling and a five-minute in-memory cache. It checks title, country, currency and store. Missing offers, different slugs or page layout changes can prevent a match. Confirm cost and eligibility in the store.
- [Rates By Exchange Rate API](https://www.exchangerate-api.com) supplies one USD-based daily table. Divide the original major-unit price by the number of local currency units per USD. Round only for display. The app reuses the table in memory until the next scheduled update. Missing rates leave the original amounts visible. USD quotes need no conversion. No currency data is included in this repository.

## Build and test

Use Windows, Visual Studio Build Tools with WPF, Git, .NET Framework 4.8, Playnite Desktop and PowerShell. Run from the repository root.

```powershell
.\build-regional.ps1
.\test-regional.ps1
.\test-regional.ps1 -Live
```

The build uses the pinned common submodule and NuGet reference assemblies. The installer is written under `source/bin/packages`. Supply `-Playnite` with a portable Playnite path if needed. The offline checks load the WPF control and verify display and links. The optional live test requests one sample game in three currencies and depends on current availability.

To check persistence, save a search result, add the same title again, and add a different title without searching. Restart Playnite and verify both games appear once in **Saved games**. Select each game and check the converted prices. Remove the two entries and verify store wishlists are unchanged.
