using IsThereAnyDeal.Models;
using IsThereAnyDeal.Models.ApiWebsite;
using IsThereAnyDeal.Services;
using IsThereAnyDeal.ViewModels;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace IsThereAnyDeal.Views
{
    public partial class RegionalPricesView : UserControl
    {
        private IsThereAnyDealViewModel Model => DataContext as IsThereAnyDealViewModel;
        private CancellationTokenSource active;
        private Wishlist pending;
        private bool initialized;
        private bool showingWishlist;
        private bool showingSaved;
        private bool changing;
        private List<RegionalGame> Saved => Model.Settings.SavedPriceGames;

        public RegionalPricesView()
        {
            InitializeComponent();
            Loaded += PanelLoaded;
            Unloaded += PanelUnloaded;
        }

        private void PanelLoaded(object sender, RoutedEventArgs e)
        {
            if (Model == null) return;
            if (!initialized)
            {
                var settings = Model.Settings;
                if (settings.SavedPriceGames == null) settings.SavedPriceGames = new List<RegionalGame>();
                var countries = settings.Countries.Where(c => !string.IsNullOrWhiteSpace(c.Currency) &&
                    c.Alpha2?.Length == 2).OrderBy(c => c.Name).ToList();
                SteamMarket.ItemsSource = countries;
                EpicMarket.ItemsSource = countries.ToList();
                OtherMarket.ItemsSource = new[] { new Country { Alpha2 = "-", Name = "Steam and Epic only" } }
                    .Concat(countries).ToList();
                SteamMarket.SelectedValue = settings.SteamPriceCountry ?? "CO";
                EpicMarket.SelectedValue = settings.EpicPriceCountry ?? "UA";
                OtherMarket.SelectedValue = settings.OtherPriceCountry ?? settings.CountrySelected?.Alpha2 ?? "US";
                initialized = true;
                if (Saved.Count > 0) ShowSaved();
                else ShowWishlist(null);
            }
            else if (showingWishlist && Games.SelectedItem == null) ShowWishlist(null);
            else if (Games.SelectedItem != null && Prices.ItemsSource == null) Compare();

            Model.PropertyChanged += ModelUpdated;
            if (pending != null)
            {
                var item = pending;
                pending = null;
                ShowWishlist(item);
            }
        }

        private void PanelUnloaded(object sender, RoutedEventArgs e)
        {
            if (Model != null) Model.PropertyChanged -= ModelUpdated;
            Cancel();
        }

        private void ModelUpdated(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Model.WishlistItems) && showingWishlist && Games.SelectedItem == null)
                ShowWishlist(null);
        }

        private void Cancel()
        {
            active?.Cancel();
            active?.Dispose();
            active = null;
        }

        private CancellationToken Begin(string heading, string info)
        {
            Cancel();
            active = new CancellationTokenSource();
            Prices.ItemsSource = null;
            Heading.Text = heading;
            Info.Text = info;
            RateDate.Text = "USD estimates use daily exchange rates.";
            return active.Token;
        }

        private void Populate(List<RegionalGame> games)
        {
            changing = true;
            Games.ItemsSource = games;
            Games.SelectedIndex = -1;
            changing = false;
            ResultCount.Text = (showingSaved ? "Saved" : showingWishlist ? "Wishlist" : "Results") + "  ·  " + games.Count;
            UpdateSaveButton();
        }

        private RegionalGame SavedMatch(RegionalGame game) => Saved.FirstOrDefault(row =>
            !string.IsNullOrWhiteSpace(row.Id) && !string.IsNullOrWhiteSpace(game.Id)
                ? string.Equals(row.Id, game.Id, StringComparison.OrdinalIgnoreCase)
                : string.Equals(row.Title?.Trim(), game.Title?.Trim(), StringComparison.OrdinalIgnoreCase));

        private void UpdateSaveButton()
        {
            var current = Games.SelectedItem as RegionalGame;
            SavedButton.Content = "Saved games (" + Saved.Count + ")";
            SaveButton.Visibility = current == null ? Visibility.Collapsed : Visibility.Visible;
            if (current == null) return;
            bool exists = SavedMatch(current) != null;
            SaveButton.Content = exists ? "Remove from saved" : "Save game";
            SaveButton.ToolTip = exists ? "Only removes the local price entry. Store wishlists are unchanged."
                : "Keep this game in Playnite for future price checks.";
        }

        private void SaveClick(object sender, RoutedEventArgs e)
        {
            var current = Games.SelectedItem as RegionalGame;
            if (current == null) return;
            var match = SavedMatch(current);
            if (match == null) Saved.Add(current);
            else Saved.Remove(match);
            Model.Plugin.SavePluginSettings(Model.Settings);
            if (showingSaved) ShowSaved();
            else UpdateSaveButton();
        }

        private void CustomClick(object sender, RoutedEventArgs e)
        {
            var title = Query.Text.Trim();
            if (title.Length == 0)
            {
                Query.Focus();
                Info.Text = "Type a game title in the search box, then choose Add by title.";
                return;
            }
            var game = Games.Items.OfType<RegionalGame>().FirstOrDefault(g =>
                string.Equals(g.Title, title, StringComparison.OrdinalIgnoreCase)) ?? new RegionalGame { Title = title };
            var match = SavedMatch(game);
            if (match == null)
            {
                Saved.Add(game);
                Model.Plugin.SavePluginSettings(Model.Settings);
            }
            ShowSaved(match ?? game);
        }

        private void SavedClick(object sender, RoutedEventArgs e) => ShowSaved();

        private void ShowSaved(RegionalGame selected = null)
        {
            showingWishlist = false;
            showingSaved = true;
            Begin("Saved games", Saved.Count == 0
                ? "Search for a title and choose Save game, or type a name and choose Add by title."
                : "Select a game to check its latest prices. Saving and removing games here leaves your store wishlists unchanged.");
            Query.Text = "";
            Populate(Saved.OrderBy(x => x.Title).ToList());
            if (selected != null)
            {
                Games.SelectedItem = selected;
                Games.ScrollIntoView(selected);
            }
        }

        public void ShowWishlistItem(Wishlist item)
        {
            if (initialized && IsLoaded) ShowWishlist(item);
            else pending = item;
        }

        private void ShowWishlist(Wishlist selected)
        {
            showingWishlist = true;
            showingSaved = false;
            var entries = Model.WishlistItems.Cast<Wishlist>().ToList();
            if (selected != null && !entries.Contains(selected)) entries.Insert(0, selected);
            var games = entries.Select(x => new RegionalGame
            {
                Title = string.IsNullOrWhiteSpace(x.Game?.Title) ? x.Name : x.Game.Title,
                Id = x.Game?.Id, Slug = x.Game?.Slug
            }).Where(x => !string.IsNullOrWhiteSpace(x.Title)).OrderBy(x => x.Title).ToList();
            Begin("Compare store prices", games.Count == 0
                ? "Search for a title and choose Save game. For store imports, connect your account in the add-on’s Libraries settings, then refresh data on the Wishlist tab."
                : "Choose a wishlist game or search for another title. Prices are sorted from lowest to highest in USD.");
            Query.Text = "";
            Populate(games);
            if (selected != null)
            {
                var match = games.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.Id) && x.Id == selected.Game?.Id)
                    ?? games.FirstOrDefault(x => x.Title == selected.Name);
                Games.SelectedItem = match;
                if (match != null) Games.ScrollIntoView(match);
            }
        }

        private void SearchClick(object sender, RoutedEventArgs e) => Search(Query.Text);
        private void SearchKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { e.Handled = true; Search(Query.Text); }
        }
        private void RefreshClick(object sender, RoutedEventArgs e)
        {
            if (Games.SelectedItem != null) Compare();
            else if (!string.IsNullOrWhiteSpace(Query.Text)) Search(Query.Text);
            else if (showingSaved) ShowSaved();
            else ShowWishlist(null);
        }
        private void WishlistClick(object sender, RoutedEventArgs e) => ShowWishlist(null);

        private async void Search(string query)
        {
            query = query?.Trim();
            if (string.IsNullOrEmpty(query)) { Query.Focus(); return; }
            showingWishlist = false;
            showingSaved = false;
            var ct = Begin("Searching…", "Looking up titles on IsThereAnyDeal.");
            Populate(new List<RegionalGame>());
            try
            {
                var results = await Task.Run(() => IsThereAnyDealApi.SearchRegional(query, ct), ct);
                if (ct.IsCancellationRequested) return;
                Populate(results);
                if (results.Count == 0)
                {
                    Heading.Text = "No matching games";
                    Info.Text = "Try a shorter title or choose Add by title to save this name and check Steam and Epic directly.";
                    return;
                }
                Games.SelectedItem = results.FirstOrDefault(r => string.Equals(query, r.Title,
                    StringComparison.OrdinalIgnoreCase)) ?? results[0];
                Games.ScrollIntoView(Games.SelectedItem);
            }
            catch (Exception)
            {
                if (!ct.IsCancellationRequested)
                {
                    Heading.Text = "Search unavailable";
                    Info.Text = "IsThereAnyDeal did not return titles. Retry or choose a game from your wishlist.";
                }
            }
        }

        private void MarketChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!initialized || SteamMarket.SelectedItem == null || EpicMarket.SelectedItem == null ||
                OtherMarket.SelectedItem == null) return;
            var settings = Model.Settings;
            settings.SteamPriceCountry = (string)SteamMarket.SelectedValue;
            settings.EpicPriceCountry = (string)EpicMarket.SelectedValue;
            settings.OtherPriceCountry = (string)OtherMarket.SelectedValue;
            Model.Plugin.SavePluginSettings(settings);
            Compare();
        }

        private void GameChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!changing && Games.SelectedItem != null) Compare();
        }

        private async void Compare()
        {
            var game = Games.SelectedItem as RegionalGame;
            if (game == null) return;
            UpdateSaveButton();
            var steam = SteamMarket.SelectedItem as Country;
            var epic = EpicMarket.SelectedItem as Country;
            var other = OtherMarket.SelectedItem as Country;
            if (steam == null || epic == null || other == null) return;
            if (other.Alpha2 == "-") other = null;
            var ct = Begin(game.Title, "Checking store prices and today's exchange rates…");
            try
            {
                // Rapid selection changes must not show stale offers or queue a catalog crawl.
                await Task.Delay(280, ct);
                if (!Guid.TryParse(game.Id, out _))
                {
                    var exact = await Task.Run(() => IsThereAnyDealApi.ResolveExact(game, ct), ct);
                    if (ct.IsCancellationRequested) return;
                    if (exact != game)
                    {
                        game.Id = exact.Id;
                        game.Slug = exact.Slug;
                        if (Saved.Contains(game)) Model.Plugin.SavePluginSettings(Model.Settings);
                    }
                }
                var data = await Task.Run(() => PriceComparison.LoadAsync(game, steam, epic, other, ct), ct);
                if (ct.IsCancellationRequested) return;
                Prices.ItemsSource = data.Rows;
                int count = data.Rows.Count(x => x.Usd.HasValue);
                Info.Text = count + (count == 1 ? " USD price" : " USD prices") + "  ·  " +
                    "Lowest first  ·  Checked " + DateTime.Now.ToShortTimeString() + "    " + data.Status;
                RateDate.Text = data.Rates != null
                    ? "USD exchange rates for " + data.Rates.DateUtc.ToString("dd MMM yyyy") + " UTC  ·"
                    : "No current rate available  ·";
            }
            catch (Exception)
            {
                if (!ct.IsCancellationRequested) Info.Text = "Could not load this comparison. Try refreshing the prices.";
            }
        }

        private void OpenOffer(object sender, RoutedEventArgs e)
        {
            var offer = (sender as FrameworkElement)?.DataContext as StorePrice;
            if (offer?.HasLink == true) OpenLink(offer.Link);
        }

        private void RateSource(object sender, RoutedEventArgs e) => OpenLink("https://www.exchangerate-api.com");
        private void OpenLink(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception) { Info.Text = "Could not open the link in your default browser."; }
        }
    }
}
