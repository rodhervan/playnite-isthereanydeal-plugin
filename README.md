# Regional prices for Playnite

Compare a game across stores and countries in **Playnite Desktop**. Each offer shows the original store price alongside a USD estimate calculated from daily exchange rates. Search for any game, save it locally, or start from an imported wishlist.

**[Download the latest release](https://github.com/rodhervan/playnite-isthereanydeal-plugin/releases/latest)** · [Setup and data sources](REGIONAL-PRICES.md) · [Report a problem](https://github.com/rodhervan/playnite-isthereanydeal-plugin/issues)

## Install

1. Back up your IsThereAnyDeal add-on settings if you use the original version.
2. Download the `.pext` file from the release assets and open it with Playnite Desktop.
3. Confirm the installation and restart Playnite when prompted. Open the price-tag icon and select **Regional prices**.

This fork shares the original extension ID. Installing it **replaces the original add-on** and keeps its settings. An update from the upstream Playnite catalog can replace the fork.

## Compare the same store in two countries

Set **Steam** to Colombia. Choose **+ Add store**, select **Steam** again, choose **United States**, then click **Add**. Search for a game and select its edition. Where both offers are available, compare the Colombian price in COP, its USD estimate, and the US store price in dollars.

You can add more stores or countries the same way. **Other stores** keeps the rest of the available offers visible. Remove an extra comparison with **×**. Playnite remembers your choices across restarts.

| To do this | Use |
| --- | --- |
| Check a game without wishlisting it | **Find a game** → **Search** |
| Track a game locally | **Save game** on a result or **Add by title** for a typed name |
| Compare an imported game | **My wishlist** or **Compare in USD** on its wishlist card |
| Update the displayed offers | **Refresh prices** |

Store wishlist imports, alerts and price histories retain the original single-country settings. See the [guide](REGIONAL-PRICES.md) for authentication, refreshing a wishlist, and building and testing the extension.

## Prices and credits

Offers come from [IsThereAnyDeal](https://isthereanydeal.com/), [Steam](https://store.steampowered.com/) and [Lootwatch](https://lootwatch.cc/). Check the **Source** column for currency differences. Store coverage varies by country. Confirm the final price and availability at the store.

[Rates By Exchange Rate API](https://www.exchangerate-api.com)

This is a community fork of [Lacro59’s IsThereAnyDeal for Playnite](https://github.com/Lacro59/playnite-isthereanydeal-plugin/tree/v3.5). [MIT license](LICENSE).
