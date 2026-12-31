// Copyright (c) 2026-present The Bitgem developers
// Distributed under the MIT software license, see the accompanying
// file COPYING or https://opensource.org/license/mit/.

using System.Text.Json;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bitgem.Wallet.App.Pages;

public partial class ActivityPage : UserControl, IRefresh
{
    private string _coin = "", _chips = "";
    public ActivityPage() => InitializeComponent();
    private void Filter(object sender, TextChangedEventArgs e) => Refresh();

    public void Refresh()
    {
        if (App.Session.Current is not { } w) return;
        // A button for every coin that has activity.
        var used = EvmService.AssetsOf(w.Info).Where(a => a.IsGem ? w.Activity.Count > 0 : a.IsBitcoin ? w.Info.Btc.Txs.Count > 0 : w.Info.Evm.Any(e => e.Coin == a.Id)).ToList();
        if (used.All(a => a.Id != _coin)) _coin = "";
        var chips = string.Join(",", used.Select(a => a.Id)) + _coin;
        if (chips != _chips)
        {
            _chips = chips;
            Chips.Children.Clear();
            Chips.Visibility = used.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            void Chip(string id, string text)
            {
                var b = new Button { Style = (Style)FindResource("Chip"), Content = text, Tag = id == _coin ? "on" : null };
                b.Click += (_, _) => { _coin = id; Refresh(); };
                Chips.Children.Add(b);
            }
            Chip("", "All");
            foreach (var a in used) Chip(a.Id, used.Count(o => o.Symbol == a.Symbol) > 1 ? $"{a.Symbol} on {a.NetworkName}" : a.Symbol);
        }
        var rows = ActivityRow.From(w, App.Session, int.MaxValue, Search.Text.Trim(), _coin);
        ActivityRow.Show(Rows, rows);
        Empty.Text = rows.Count > 0 ? "" : used.Count == 0 ? "Nothing here yet." : "Nothing matches this search.";
    }
}

public partial class WalletsPage : UserControl, IRefresh
{
    private string _shown = "";
    public WalletsPage() => InitializeComponent();
    private void Restore(object sender, RoutedEventArgs e) => App.Shell.Go("Restore");

    private void Filter(object sender, TextChangedEventArgs e) { if (IsInitialized) Refresh(); }

    /// <summary>Whether the search finds this wallet: its name, one of its accounts, or an address of it on any network.</summary>
    private static bool Found(OpenWallet w, string find) => Accounts.Found(find, w.Info.Name, "") || w.Accounts.Any(a => Accounts.Found(find, a.Name, a.Address)) || w.Watches(find.ToLowerInvariant())
        || new[] { w.EvmAddress, w.TronAddress, w.SolAddress }.Concat(w.BtcOwn.Keys).Any(a => Accounts.Found(find, "", a));

    private static string LastUse(OpenWallet w)
    {
        if (w.Problem is not null) return w.Problem;
        if (w.Searching) return w.Info.Restored ? "Looking for your coins..." : "Loading...";
        var last = new[] { w.Activity.Count > 0 ? w.Activity[0].Time : (DateTimeOffset?)null, w.Info.Evm.Count > 0 ? w.Info.Evm.Max(e => e.Time).ToLocalTime() : null, w.Info.Btc.Txs.Count > 0 ? w.Info.Btc.Txs.Max(t => t.Time).ToLocalTime() : null }.Max();
        var key = w.Info.KeyNetwork switch { AddressKind.Bitcoin => "Bitcoin", AddressKind.Tron => "Tron", AddressKind.Solana => "Solana", _ => "Ethereum" };
        return (w.Info.HasGem ? "" : $"{key} key · ") + (last is null ? "Not used yet" : $"Used {ActivityRow.Day(last.Value).Replace("Yesterday", "yesterday")}");
    }

    /// <summary>What the wallet still has, so that nobody removes it by mistake.</summary>
    private static async Task<string> LeftAsync(OpenWallet w)
    {
        var s = App.Session;
        var left = new List<string>();
        if (w.Info.HasGem)
        {
            const string unknown = "What is in it is not known yet, because the wallet is still loading.";
            if (!w.Ready || w.Searching || w.Problem is not null) return unknown;
            if (w.Total + w.Pending > 0) left.Add(s.Settings.HideBalances ? "GEM" : s.Show(w.Total + w.Pending));
            try
            {
                var tickets = await s.Service!.TicketsAsync(w);
                if (tickets.Count > 0) left.Add(s.Settings.HideBalances ? "GEM in tickets" : $"{s.Show(tickets.Sum(t => t.Amount))} in tickets");
                if (await s.Service!.ValidatorAsync(w) is not null) left.Add("the bond of a validator");
            }
            catch (Exception e) when (e is RpcException or HttpRequestException or IOException or JsonException or KeyNotFoundException) { return unknown; }
        }
        if (w.Coins.Any(c => c.Value > 0) || w.Info.Btc.Txs.Count > 0) left.Add("coins on other networks");
        return left.Count == 0 ? "" : $"It still has {(left.Count == 1 ? left[0] : string.Join(", ", left.Take(left.Count - 1)) + " and " + left[^1])}.";
    }

    private static async Task RemoveAsync(OpenWallet w)
    {
        var s = App.Session;
        var left = await LeftAsync(w);
        if (s.Service?.Wallets.Contains(w) != true) return; // locked meanwhile
        var what = w.Info.SingleKey ? "private key" : $"{w.Info.WordCount} recovery words";
        var body = new StackPanel { Children = { new TextBlock { Text = $"It goes away from this computer. Its coins stay on the network, but only its {what} can open them again.", TextWrapping = TextWrapping.Wrap } } };
        if (left.Length > 0)
        {
            var warn = new TextBlock { Text = left, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) };
            warn.SetResourceReference(TextBlock.ForegroundProperty, "Warn");
            body.Children.Add(warn);
        }
        var sure = new CheckBox { Content = new TextBlock { Text = $"I have its {what}", TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 16, 0, 16), VerticalContentAlignment = VerticalAlignment.Center };
        sure.SetResourceReference(Control.ForegroundProperty, "Ink");
        AutomationProperties.SetName(sure, $"I have its {what}");
        body.Children.Add(sure);
        body.Children.Add(new TextBlock { Text = "App password", Style = (Style)Application.Current.FindResource("Label") });
        var box = new PasswordBox();
        body.Children.Add(box);
        App.Shell.ShowDialog($"Remove {w.Info.Name}?", body, "Remove wallet", async () =>
        {
            if (sure.IsChecked != true) throw new WalletException($"First make sure that you have its {what}. You find them under Settings while this wallet is open.");
            await MainWindow.CheckPasswordAsync(box.Password);
            try { s.RemoveWallet(w); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new WalletException(e.Message); }
            return true;
        });
    }

    public void Refresh()
    {
        var s = App.Session;
        if (s.Service is null) return;
        var find = Search.Text.Trim();
        var wallets = s.Service.Wallets.Where(w => Found(w, find)).ToList();
        // The addresses themselves, those with the text in the name first. More than a page of them is no help.
        var found = find.Length == 0 ? [] : wallets.SelectMany(w => w.Accounts.Where(a => Accounts.Found(find, a.Name, a.Address)).Select(a => (Wallet: w, Account: a)))
            .OrderByDescending(f => f.Account.Name.Contains(find, StringComparison.OrdinalIgnoreCase)).Take(30).ToList();
        // Make the tiles again only when something changed, so that the keyboard focus stays where it is.
        var now = string.Join("\n", s.Service.Wallets.Select(w => $"{w.Info.Name}|{w.Info.Color}|{s.Balance(w)}|{LastUse(w)}")) + $".{find}|" + string.Join("|", found.Select(f => $"{f.Wallet.Info.Id} {f.Account}")) + s.Settings.HideBalances;
        if (now == _shown) return;
        _shown = now;
        Tiles.Children.Clear();
        Rows.Children.Clear();
        foreach (var (w, a) in found)
            Rows.Children.Add(Accounts.Row(a, () => { s.Select(w); App.Shell.Go("Home"); Accounts.Open(a); }, s.Service.Wallets.Count > 1 ? w.Info.Name : ""));
        FoundTitle.Visibility = found.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        None.Visibility = wallets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var w in wallets)
        {
            var last = new TextBlock { Text = LastUse(w), FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis };
            last.SetResourceReference(TextBlock.ForegroundProperty, "Mute");
            var text = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Children =
                {
                    new TextBlock { Text = w.Info.Name, FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = s.Balance(w), FontSize = 20, TextTrimming = TextTrimming.CharacterEllipsis },
                    last,
                },
            };
            var gem = new Gem { Color = w.Info.Color, Width = 64, Height = 72, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            var tile = new Button { Style = (Style)FindResource("Tile"), Content = new Grid { Children = { gem, text } } };
            AutomationProperties.SetName(tile, w.Info.Name);
            tile.Click += (_, _) => { s.Select(w); App.Shell.Go("Home"); };
            var remove = new Button { Style = (Style)FindResource("Link"), Content = "Remove", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 26, 0) };
            AutomationProperties.SetName(remove, $"Remove {w.Info.Name}");
            remove.Click += async (_, _) => { remove.IsEnabled = false; try { await RemoveAsync(w); } finally { remove.IsEnabled = true; } };
            Tiles.Children.Add(new Grid { Children = { tile, remove } });
        }
        if (find.Length > 0) return;
        var hint = new TextBlock { Text = "One set of words for every network", FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Mute");
        var icon = MainWindow.IconText("Plus", "", 0);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var title = new TextBlock { Text = "New wallet", FontSize = 16, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 6) };
        var add = new Button { Style = (Style)FindResource("Tile"), Background = Brushes.Transparent, Content = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { icon, title, hint } } };
        AutomationProperties.SetName(add, "New wallet");
        add.Click += (_, _) => App.Shell.Go("New");
        Tiles.Children.Add(add);
    }
}
