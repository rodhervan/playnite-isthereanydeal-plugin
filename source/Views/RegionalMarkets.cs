using IsThereAnyDeal.Models.ApiWebsite;
using IsThereAnyDeal.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace IsThereAnyDeal.Views
{
    public partial class RegionalPricesView
    {
        private List<Country> countries;
        private bool restoringMarket;
        private List<MarketChoice> Extras => Model.Settings.AdditionalMarkets;

        private sealed class Pin
        {
            public MarketChoice Choice { get; set; }
            public List<Country> Countries { get; set; }
        }

        private static MarketChoice Choice(int shop, string name, string code) =>
            new MarketChoice { ShopId = shop, ShopName = name, CountryCode = code };

        private void InitializeMarkets(IsThereAnyDealSettings settings)
        {
            countries = settings.Countries.Where(c => !string.IsNullOrWhiteSpace(c.Currency) &&
                c.Alpha2?.Length == 2).OrderBy(c => c.Name).ToList();
            SteamMarket.ItemsSource = countries;
            EpicMarket.ItemsSource = countries.ToList();
            OtherMarket.ItemsSource = new[] { new Country { Alpha2 = "-", Name = "Off" } }.Concat(countries).ToList();
            NewCountry.ItemsSource = countries.ToList();
            SteamMarket.SelectedValue = settings.SteamPriceCountry ?? "CO";
            EpicMarket.SelectedValue = settings.EpicPriceCountry ?? "UA";
            OtherMarket.SelectedValue = settings.OtherPriceCountry ?? settings.CountrySelected?.Alpha2 ?? "US";
            var saved = settings.AdditionalMarkets;
            settings.AdditionalMarkets = new List<MarketChoice>();
            if (saved == null) return;
            foreach (var item in saved)
            {
                if (item == null || item.ShopId < 0 || string.IsNullOrWhiteSpace(item.ShopName) ||
                    !countries.Any(c => c.Alpha2 == item.CountryCode) || Exists(item.ShopId, item.CountryCode)) continue;
                PinMarket(item);
            }
        }

        private List<MarketChoice> CurrentMarkets()
        {
            // Copy selections before dispatching work. An edit may cancel a request
            // while its per-country offer tasks are still finishing.
            var result = new List<MarketChoice>
            {
                Choice(61, "Steam", (string)SteamMarket.SelectedValue),
                Choice(16, "Epic Games Store", (string)EpicMarket.SelectedValue)
            };
            var other = (string)OtherMarket.SelectedValue;
            if (other != "-") result.Add(Choice(0, "Other stores", other));
            result.AddRange(Extras.Select(x => Choice(x.ShopId, x.ShopName, x.CountryCode)));
            return result;
        }

        private bool Exists(int id, string code) =>
            CurrentMarkets().Any(x => x.ShopId == id && x.CountryCode == code);

        private static readonly string[] SuggestedMarkets = { "US", "CO", "UA", "GB", "DE", "CA", "JP" };

        private void ToggleMarketEditor(object sender, RoutedEventArgs e)
        {
            if (MarketEditor.IsVisible) { CloseEditor(); return; }
            MarketMessage.Visibility = Visibility.Collapsed;
            var choices = new List<MarketChoice>
            {
                Choice(61, "Steam", null), Choice(16, "Epic Games Store", null), Choice(0, "Other stores", null)
            };
            // Preserve the original full directory. Add common shop aliases even
            // when a particular store is absent from the default country's feed.
            var shops = new Dictionary<int, string>
            {
                { 35, "GOG" }, { 4, "Battle.net (Blizzard)" }, { 52, "EA Store" },
                { 62, "Ubisoft Store" }, { 48, "Microsoft Store" }
            };
            if (Model.Settings.Stores != null)
                foreach (var shop in Model.Settings.Stores)
                    if (int.TryParse(shop.Id, out int id) && id > 0 && id != 61 && id != 16 &&
                        !shops.ContainsKey(id) && !string.IsNullOrWhiteSpace(shop.Title))
                        shops.Add(id, shop.Title);
            choices.AddRange(shops.OrderBy(x => x.Value).Select(x => Choice(x.Key, x.Value, null)));
            NewShop.ItemsSource = choices;
            NewShop.SelectedIndex = 0;
            NewCountry.SelectedValue = SuggestedMarkets.Concat(countries.Select(c => c.Alpha2))
                .FirstOrDefault(code => !Exists(61, code));
            MarketEditor.Visibility = Visibility.Visible;
            CheckDraft();
            NewShop.Focus();
        }

        private void CheckDraft()
        {
            var shop = NewShop.SelectedItem as MarketChoice;
            var country = NewCountry.SelectedItem as Country;
            bool duplicate = shop != null && country != null && Exists(shop.ShopId, country.Alpha2);
            ConfirmMarket.IsEnabled = shop != null && country != null && !duplicate;
            DuplicateWarning.Visibility = duplicate ? Visibility.Visible : Visibility.Collapsed;
        }

        private void DraftChanged(object sender, SelectionChangedEventArgs e)
        {
            if (initialized) CheckDraft();
        }

        private void CloseEditor()
        {
            MarketEditor.Visibility = Visibility.Collapsed;
            AddMarketButton.Focus();
        }

        private void CancelMarket(object sender, RoutedEventArgs e) => CloseEditor();

        private void EditorKeyDown(object sender, KeyEventArgs e)
        {
            if (NewShop.IsDropDownOpen || NewCountry.IsDropDownOpen) return;
            if (e.Key == Key.Escape) { CloseEditor(); e.Handled = true; }
            else if (e.Key == Key.Enter && ConfirmMarket.IsEnabled) { AddMarket(sender, e); e.Handled = true; }
        }

        private void AddMarket(object sender, RoutedEventArgs e)
        {
            var shop = NewShop.SelectedItem as MarketChoice;
            var code = NewCountry.SelectedValue as string;
            if (shop == null || code == null || Exists(shop.ShopId, code)) return;
            PinMarket(Choice(shop.ShopId, shop.ShopName, code));
            CloseEditor();
            SaveMarkets();
            AddMarketButton.BringIntoView();
        }

        private void PinMarket(MarketChoice choice)
        {
            Extras.Add(choice);
            var pin = new Pin { Choice = choice, Countries = countries };
            MarketBar.Children.Insert(MarketBar.Children.IndexOf(AddMarketButton), new ContentPresenter
            {
                ContentTemplate = (DataTemplate)FindResource("ExtraMarketTemplate"),
                Content = pin, VerticalAlignment = VerticalAlignment.Bottom
            });
        }

        private void RemoveMarket(object sender, RoutedEventArgs e)
        {
            var pin = (sender as FrameworkElement)?.DataContext as Pin;
            if (pin == null || !Extras.Remove(pin.Choice)) return;
            var control = MarketBar.Children.OfType<ContentPresenter>().First(x => x.Content == pin);
            MarketBar.Children.Remove(control);
            SaveMarkets();
        }

        private void AdditionalCountryChanged(object sender, SelectionChangedEventArgs e)
        {
            var selector = (ComboBox)sender;
            var pin = selector.DataContext as Pin;
            var code = selector.SelectedValue as string;
            if (!initialized || restoringMarket || pin == null || code == null || pin.Choice.CountryCode == code) return;
            if (Exists(pin.Choice.ShopId, code)) { RestoreMarket(selector, pin.Choice.CountryCode); return; }
            pin.Choice.CountryCode = code;
            SaveMarkets();
        }

        private void RestoreMarket(ComboBox selector, string code)
        {
            restoringMarket = true;
            try { selector.SetCurrentValue(ComboBox.SelectedValueProperty, code); }
            finally { restoringMarket = false; }
            MarketMessage.Text = "This store and country are already in the comparison.";
            MarketMessage.Visibility = Visibility.Visible;
        }

        private void MarketChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!initialized || restoringMarket || SteamMarket.SelectedItem == null ||
                EpicMarket.SelectedItem == null || OtherMarket.SelectedItem == null) return;
            var selector = (ComboBox)sender;
            int shop = selector == SteamMarket ? 61 : selector == EpicMarket ? 16 : 0;
            if (Extras.Any(x => x.ShopId == shop && x.CountryCode == (string)selector.SelectedValue))
            {
                var previous = e.RemovedItems.OfType<Country>().FirstOrDefault();
                if (previous != null) RestoreMarket(selector, previous.Alpha2);
                return;
            }
            SaveMarkets();
        }

        private void SaveMarkets()
        {
            MarketMessage.Visibility = Visibility.Collapsed;
            var settings = Model.Settings;
            settings.SteamPriceCountry = (string)SteamMarket.SelectedValue;
            settings.EpicPriceCountry = (string)EpicMarket.SelectedValue;
            settings.OtherPriceCountry = (string)OtherMarket.SelectedValue;
            Model.Plugin.SavePluginSettings(settings);
            CheckDraft();
            Compare();
        }
    }
}
