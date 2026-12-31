// Copyright (c) 2026-present The Bitgem developers
// Distributed under the MIT software license, see the accompanying
// file COPYING or https://opensource.org/license/mit/.

using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bitgem.Wallet.App.Pages;

/// <summary>The Bitgem addresses of a wallet as accounts, each with its own balance: on Home, Send and Receive.</summary>
public static class Accounts
{
    private static Session S => App.Session;
    public const string All = "All accounts together";
    public const string AboutVault = "For savings and staking. Every payment from a vault needs two signatures of different kinds, so its coins stay safe even if one kind is broken one day. Its payments cost about three times the fee.";

    /// <summary>What would look different in a list of accounts.</summary>
    public static string Print(OpenWallet w) => string.Join("\n", w.Accounts) + S.Settings.HideBalances + S.Settings.HideEmpty + w.Info.Id;

    /// <summary>Whether it goes away when empty ones are hidden. One at the top stays.</summary>
    public static bool Empty(Account a) => a.Total + a.Pending == 0 && !a.Pinned;

    /// <summary>The accounts to list: those with GEM only when the person wants that, but always one at least.</summary>
    public static IReadOnlyList<Account> Listed(OpenWallet w) => [.. (S.Settings.HideEmpty && w.Accounts.Any(a => !Empty(a)) ? w.Accounts.Where(a => !Empty(a)) : w.Accounts).OrderByDescending(a => a.Pinned)];

    /// <summary>The words of the button that hides or shows the empty ones.</summary>
    public static string HideText(int empty) => $"{(S.Settings.HideEmpty ? "Show" : "Hide")} {empty} empty";

    public static void FlipEmpty()
    {
        S.Settings.HideEmpty = !S.Settings.HideEmpty;
        S.SaveSettings();
        App.Shell.Refresh();
    }

    private static string Under(Account a) => a.Maturing > 0 ? $"{S.Show(a.Maturing)} maturing" : a.Pending > 0 ? $"{S.Show(a.Pending)} on the way" : "";

    private static Grid Line(string name, string address, string value, string state, UIElement? end = null)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }, Coins.Muted(address) } };
        var amount = new TextBlock { Text = value, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
        amount.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 4, 0), Children = { amount } };
        if (state.Length > 0) { var t = Coins.Muted(state); t.HorizontalAlignment = HorizontalAlignment.Right; right.Children.Add(t); }
        var g = new Grid { ColumnDefinitions = { new(), new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto } }, Children = { words, right } };
        Grid.SetColumn(right, 1);
        if (end is not null) { Grid.SetColumn(end, 2); g.Children.Add(end); }
        return g;
    }

    private static Button Row(string name, string address, string value, string state, Action press)
    {
        var b = new Button { Style = (Style)Application.Current.FindResource("CoinRow"), Content = Line(name, address, value, state) };
        AutomationProperties.SetName(b, name);
        AutomationProperties.SetHelpText(b, value);
        b.Click += (_, _) => press();
        return b;
    }

    /// <param name="wallet">The name of its wallet, where accounts of several are in one list.</param>
    public static Button Row(Account a, Action press, string wallet = "") => Row(a.Name, (wallet.Length > 0 ? wallet + " · " : "") + ActivityRow.Brief(a.Address), S.Show(a.Total), Under(a), press);

    /// <summary>The same with a pin beside it, which puts the account at the top.</summary>
    public static Grid PinRow(OpenWallet w, Account a, Action press, Action again)
    {
        var icon = new System.Windows.Shapes.Path { Style = (Style)Application.Current.FindResource("Icon"), Data = (Geometry)Application.Current.FindResource("IconPin"), Width = 18, Height = 18, Stretch = Stretch.Uniform };
        if (a.Pinned) icon.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "In");
        var pin = new Button { Style = (Style)Application.Current.FindResource("Link"), Content = icon, Width = 34, Height = 34, Padding = new Thickness(0), Margin = new Thickness(4, 0, 0, 0), ToolTip = a.Pinned ? "Unpin" : "Pin to the top" };
        pin.SetResourceReference(Control.ForegroundProperty, a.Pinned ? "In" : "Mute");
        AutomationProperties.SetName(pin, (a.Pinned ? "Unpin " : "Pin ") + a.Name);
        pin.Click += (_, _) =>
        {
            if (S.Service is not { } service) return;
            try { service.PinAccount(w, a.Address, !a.Pinned); }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { App.Shell.Tell("The pin was not saved", x.Message); return; }
            App.Shell.Refresh();
            again();
        };
        var g = new Grid { ColumnDefinitions = { new(), new() { Width = GridLength.Auto } }, Children = { Row(a, press), pin } };
        Grid.SetColumn(pin, 1);
        return g;
    }

    /// <summary>The field on Send and Receive that shows the chosen account and opens the list.</summary>
    /// <param name="spend">For Send: what can be sent now, and all accounts together as a choice.</param>
    public static void Field(Button b, OpenWallet w, bool spend) => Field(b, w, spend, !spend ? S.OnAccount : S.AllAccounts ? null : S.FromAccount, spend && S.AllAccounts, spend ? "From account" : "Account");

    /// <summary>The same on Stake: the account that locks GEM.</summary>
    public static void StakeField(Button b, OpenWallet w) => Field(b, w, true, S.StakeAccount, S.StakeAll, "Stake from account");

    private static void Field(Button b, OpenWallet w, bool spend, Account? a, bool together, string called)
    {
        var down = new System.Windows.Shapes.Path { Style = (Style)Application.Current.FindResource("Icon"), Data = (Geometry)Application.Current.FindResource("IconDown"), Margin = new Thickness(8, 0, 0, 0) };
        var name = a?.Name ?? (together ? All : "Loading...");
        b.Content = Line(name, a is null ? "" : ActivityRow.Brief(a.Address), a is null ? together ? S.Show(w.Together) : "" : S.Show(spend ? a.Available : a.Total), "", down);
        AutomationProperties.SetName(b, called);
        AutomationProperties.SetHelpText(b, name);
    }

    public static void Choose(OpenWallet w, bool spend, Action done) => Choose(w, w.Accounts, spend, spend ? "Send from" : "Receive on", "For a payment that is larger than one account", a => { if (spend) S.PayFrom(a); else S.ReceiveOn(a!); done(); });
    public static void ChooseStake(OpenWallet w, Action done) => Choose(w, w.Accounts, true, "Stake from", "For tickets that are larger than one account", a => { S.StakeFrom(a); done(); });

    private static void Choose(OpenWallet w, IReadOnlyList<Account> accounts, bool spend, string title, string together, Action<string?> chosen)
    {
        var rows = new List<(Account? Account, FrameworkElement Row)>();
        void Pick(string? address) { App.Shell.CloseDialog(); chosen(address); }
        // The pinned ones first, and for Send then the accounts that can pay.
        foreach (var a in accounts.OrderByDescending(a => a.Pinned).ThenByDescending(a => spend && a.Available > 0))
            rows.Add((a, Row(a.Name, ActivityRow.Brief(a.Address), S.Show(spend ? a.Available : a.Total), spend ? Under(a) : "", () => Pick(a.Address))));
        if (spend && accounts.Count(a => a.Available > 0 && !a.Vault) > 1) rows.Add((null, Row(All, together, S.Show(w.Together), "", () => Pick(null))));
        Show(title, rows, spend);
    }

    /// <summary>Whether a search finds an account: by a part of its name, or by three or more characters of its address.</summary>
    public static bool Found(string find, string name, string address) => find.Length == 0 || name.Contains(find, StringComparison.OrdinalIgnoreCase) || find.Length >= 3 && address.Contains(find, StringComparison.OrdinalIgnoreCase);

    /// <summary>The list in a dialog. With more than a few accounts a search is above it.</summary>
    /// <param name="words">Gets what tells the words of the search now, for a list that is made again.</param>
    /// <param name="hides">Whether empty ones can be hidden here. To receive, every address is of use.</param>
    private static void Show(string title, List<(Account? Account, FrameworkElement Row)> rows, bool hides, Action<Func<string>>? words = null, string start = "")
    {
        var list = new StackPanel();
        foreach (var (_, row) in rows) list.Children.Add(row);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, MaxHeight = 400, Margin = new Thickness(0, 0, -12, 0), Padding = new Thickness(0, 0, 12, 0), Content = list };
        var empty = rows.Count(r => r.Account is { } a && Empty(a));
        // Not when all are empty: then there would be nothing to see.
        hides = hides && empty > 0 && rows.Any(r => r.Account is { } a && !Empty(a));
        var find = "";
        words?.Invoke(() => find);
        void Filter()
        {
            // A search looks through the hidden ones too.
            foreach (var (a, row) in rows) row.Visibility = (a is null ? find.Length == 0 : find.Length > 0 ? Found(find, a.Name, a.Address) : !(hides && S.Settings.HideEmpty && Empty(a))) ? Visibility.Visible : Visibility.Collapsed;
        }
        Filter();
        Button? flip = null;
        if (hides)
        {
            flip = new Button { Style = (Style)Application.Current.FindResource("Link"), Content = HideText(empty), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-8, 0, 0, 4) };
            flip.Click += (_, _) => { FlipEmpty(); flip.Content = HideText(empty); Filter(); scroll.ScrollToTop(); };
        }
        if (rows.Count(r => r.Account is not null) <= 5)
        {
            var few = new StackPanel();
            if (flip is not null) few.Children.Add(flip);
            few.Children.Add(scroll);
            App.Shell.ShowList(title, few);
            return;
        }
        // The dialog keeps its size while the list gets shorter.
        scroll.Height = 340;
        var none = new TextBlock { Text = "No address matches this search.", Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
        none.SetResourceReference(TextBlock.ForegroundProperty, "Mute");
        list.Children.Add(none);
        var search = new TextBox { Tag = "Search name or address", MaxLength = 100, Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetName(search, "Search addresses");
        search.TextChanged += (_, _) =>
        {
            find = search.Text.Trim();
            Filter();
            none.Visibility = rows.Any(r => r.Row.Visibility == Visibility.Visible) ? Visibility.Collapsed : Visibility.Visible;
            scroll.ScrollToTop();
        };
        var all = new StackPanel { Children = { search } };
        if (flip is not null) all.Children.Add(flip);
        all.Children.Add(scroll);
        App.Shell.ShowList(title, all);
        if (start.Length > 0) search.Text = start;
        // After the window has put the focus on its button.
        _ = search.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, () => search.Focus());
    }

    /// <summary>Asks for a name and makes a new address.</summary>
    public static void New(Action done)
    {
        if (S.Current is not { } w || S.Service is not { } service) return;
        var box = new TextBox { MaxLength = 24, Tag = "Optional, such as Savings" };
        AutomationProperties.SetName(box, "Account name");
        var text = new TextBlock { Text = "It gets its own balance. Your recovery words bring back its coins too.", Style = (Style)Application.Current.FindResource("Hint"), Margin = new Thickness(0, 10, 0, 0) };
        var body = new StackPanel();
        RadioButton? closed = null;
        if (service.CanAddVault(w))
        {
            RadioButton Kind(string name, string about, bool on)
            {
                var words = new StackPanel { Margin = new Thickness(4, 0, 0, 0), Children = { new TextBlock { Text = name, FontWeight = FontWeights.SemiBold }, new TextBlock { Text = about, Style = (Style)Application.Current.FindResource("Hint"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) } } };
                var b = new RadioButton { Content = words, GroupName = "Kind", IsChecked = on, Margin = new Thickness(0, 0, 0, 12), VerticalContentAlignment = VerticalAlignment.Top };
                b.SetResourceReference(Control.ForegroundProperty, "Ink");
                AutomationProperties.SetName(b, name);
                return b;
            }
            body.Children.Add(Kind($"Everyday, {Session.Net.Hrp}1z...", "For mining, contracts and payments.", true));
            body.Children.Add(closed = Kind($"Vault, {Session.Net.Hrp}2z...", AboutVault, false));
        }
        body.Children.Add(new TextBlock { Text = "Name", Style = (Style)Application.Current.FindResource("Label") });
        body.Children.Add(box);
        body.Children.Add(text);
        App.Shell.ShowDialog("New address", body, "Make address", () =>
        {
            try { S.ReceiveOn((closed?.IsChecked == true ? service.AddVault(w, box.Text) : service.NewAccount(w, box.Text)).Address); }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { throw new WalletException(x.Message); }
            App.Shell.CloseDialog();
            done();
            return Task.FromResult(false);
        });
        // After the window has put the focus on its button.
        _ = box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, () => box.Focus());
    }

    /// <summary>One account: its whole address, what is on it, and its name.</summary>
    public static void Open(Account a)
    {
        if (S.Current is not { } w || S.Service is not { } service) return;
        var body = new StackPanel();
        var address = new TextBox { Style = (Style)Application.Current.FindResource("Copyable"), Text = a.Address, FontSize = 13 };
        AutomationProperties.SetName(address, "Address");
        body.Children.Add(address);
        void Fact(string name, string value)
        {
            var n = new TextBlock { Text = name };
            n.SetResourceReference(TextBlock.ForegroundProperty, "Mute");
            body.Children.Add(new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { n, new TextBlock { Text = value, TextAlignment = TextAlignment.Right } } });
        }
        Fact("Available now", S.Show(a.Available));
        if (a.Maturing > 0) Fact("Maturing", S.Show(a.Maturing));
        if (a.Pending > 0) Fact("On the way", S.Show(a.Pending));
        Button Act(string icon, string text, Func<bool> press, double gap)
        {
            var b = new Button { Margin = new Thickness(0, 0, gap, 0) };
            MainWindow.Label(b, icon, text);
            b.Click += (_, _) => press();
            return b;
        }
        var copy = new Button { Margin = new Thickness(0, 0, 8, 0) };
        MainWindow.Label(copy, "Copy", "Copy");
        copy.Click += (_, _) => { try { Clipboard.SetDataObject(a.Address, true); MainWindow.Label(copy, "Copy", "Copied"); } catch (COMException) { } };
        bool Go(string page) { S.CoinId = Asset.Gem.Id; S.PayFrom(a.Address); S.ReceiveOn(a.Address); App.Shell.Go(page); return true; }
        var send = Act("Send", "Send", () => Go("Send"), 8);
        send.IsEnabled = a.Available > 0;
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0), Children = { send, Act("Receive", "Receive", () => Go("Receive"), 8), copy } });
        var name = new TextBox { Text = a.Name, MaxLength = 24 };
        AutomationProperties.SetName(name, "Account name");
        body.Children.Add(new TextBlock { Text = "Name", Style = (Style)Application.Current.FindResource("Label"), Margin = new Thickness(0, 18, 0, 6) });
        body.Children.Add(name);
        App.Shell.ShowDialog(a.Name, body, "Save name", () =>
        {
            try { if (name.Text.Trim() != a.Name) service.RenameAccount(w, a.Address, name.Text); }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { throw new WalletException(x.Message); }
            App.Shell.CloseDialog();
            App.Shell.Refresh();
            return Task.FromResult(false);
        }, "Close");
    }

    /// <summary>All accounts, when Home has no room for them.</summary>
    public static void ShowAll(OpenWallet w, string find = "")
    {
        Func<string> now = () => "";
        Show("Your addresses", [.. w.Accounts.OrderByDescending(a => a.Pinned).Select(a => ((Account?)a, (FrameworkElement)PinRow(w, a, () => Open(a), () => ShowAll(w, now()))))], true, words: f => now = f, start: find);
    }
}
