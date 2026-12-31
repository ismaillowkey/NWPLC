using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Media;
using NWPLC.DemoShared;

namespace NWPLC.DemoAvalonia.Controls
{
    internal sealed class OpcUaDiscoveryDialog : Window
    {
        private readonly OpcUaDiscovery discovery = new OpcUaDiscovery();
        private readonly OpcUaConnection? previous;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly TextBox url = new TextBox { Watermark = "opc.tcp://host:port" };
        private readonly Button search = new Button { Content = "Search", Width = 90 };
        private readonly TreeView results = new TreeView();
        private readonly ComboBox auth = new ComboBox { Width = 210 };
        private readonly TextBox user = new TextBox { Width = 160 };
        private readonly TextBox password = new TextBox { Width = 165, PasswordChar = '\u25cf' };
        private readonly StackPanel credentials = Bar();
        private readonly StackPanel certificateLogin = Bar();
        private readonly TextBox certificate = new TextBox { Width = 140, IsReadOnly = true };
        private readonly TextBox privateKey = new TextBox { Width = 140, IsReadOnly = true };
        private readonly TextBox keyPassword = new TextBox { Width = 195, PasswordChar = '\u25cf' };
        private readonly TextBox sessionName = new TextBox { Width = 310, Text = "NWPLC" };
        private readonly CheckBox certificateUri = new CheckBox { Content = "Parse ApplicationUri from client certificate" };
        private readonly RadioButton request = new RadioButton { Content = "Request", GroupName = "Updates", IsChecked = true };
        private readonly RadioButton subscribe = new RadioButton { Content = "Subscription", GroupName = "Updates" };
        private readonly TextBox interval = new TextBox { Width = 80, Text = "500", IsEnabled = false };
        private readonly TextBox policy = new TextBox { Width = 190, IsReadOnly = true };
        private readonly TextBox mode = new TextBox { Width = 165, IsReadOnly = true };
        private readonly TextBox serverCertificate = Details();
        private readonly TextBox clientCertificate = Details();
        private readonly CheckBox trust = new CheckBox { Content = "Trust server certificate for this tab" };
        private readonly Button apply = new Button { Content = "Apply", Width = 90 };
        private readonly TextBlock status = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxHeight = 48 };

        public OpcUaDiscoveryDialog(string address, OpcUaConnection? current)
        {
            previous = current;
            Title = "Discover Server";
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Width = 790;
            Height = 760;
            MinWidth = 660;
            MinHeight = 560;
            url.Text = address;
            var layout = new Grid
            {
                Margin = new Thickness(15), RowDefinitions = new RowDefinitions("Auto,165,*,Auto,Auto")
            };
            var top = new DockPanel();
            var title = Caption("Endpoint URL");
            DockPanel.SetDock(title, Dock.Left);
            DockPanel.SetDock(search, Dock.Right);
            top.Children.Add(title);
            top.Children.Add(search);
            url.Margin = new Thickness(10, 0);
            top.Children.Add(url);
            Place(layout, top, 0);
            Place(layout, new Border
            {
                BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3), Child = results
            }, 1);
            var settings = new StackPanel { Spacing = 9, Margin = new Thickness(0, 4, 14, 4) };
            Place(layout, new ScrollViewer { Content = settings }, 2);
            settings.Children.Add(Line(Caption("Security policy"), policy, Caption("Message security mode"), mode));
            settings.Children.Add(Line(Caption("Authentication"), auth));
            credentials.Children.Add(Caption("Username"));
            credentials.Children.Add(user);
            credentials.Children.Add(Caption("Password"));
            credentials.Children.Add(password);
            settings.Children.Add(credentials);
            var importCertificate = new Button { Content = "Import..." };
            var importKey = new Button { Content = "Import..." };
            importCertificate.Click += async (_, _) => certificate.Text = await ChooseFileAsync(false) ?? certificate.Text;
            importKey.Click += async (_, _) => privateKey.Text = await ChooseFileAsync(true) ?? privateKey.Text;
            certificateLogin.Children.Add(Caption("Certificate"));
            certificateLogin.Children.Add(certificate);
            certificateLogin.Children.Add(importCertificate);
            certificateLogin.Children.Add(Caption("Private key"));
            certificateLogin.Children.Add(privateKey);
            certificateLogin.Children.Add(importKey);
            var certificateDetails = new StackPanel { Spacing = 9, Margin = new Thickness(12, 3, 0, 6) };
            var certificateSection = new Expander { Header = "Certificate", Content = certificateDetails };
            settings.Children.Add(certificateSection);
            certificateDetails.Children.Add(certificateLogin);
            var keyRow = Line(Caption("Private key password"), keyPassword);
            keyRow.IsVisible = false;
            certificateDetails.Children.Add(keyRow);
            var certificates = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
            var serverPanel = CertificateBox("Server certificate", serverCertificate);
            var clientPanel = CertificateBox("Client certificate", clientCertificate);
            serverPanel.Margin = new Thickness(0, 0, 5, 0);
            clientPanel.Margin = new Thickness(5, 0, 0, 0);
            Grid.SetColumn(clientPanel, 1);
            certificates.Children.Add(serverPanel);
            certificates.Children.Add(clientPanel);
            certificateDetails.Children.Add(certificates);
            var importTrust = new Button { Content = "Import..." };
            importTrust.Click += async (_, _) =>
            {
                var file = await ChooseFileAsync(false);
                if (file == null) return;
                trust.IsChecked = discovery.VerifyServerFile(file);
                status.Text = discovery.Status;
            };
            var trustRow = Line(importTrust, trust);
            trustRow.Bind(IsVisibleProperty, trust.GetObservable(IsVisibleProperty));
            certificateDetails.Children.Add(trustRow);
            var sessionDetails = new StackPanel { Spacing = 9, Margin = new Thickness(12, 3, 0, 6) };
            settings.Children.Add(new Expander { Header = "Session", Content = sessionDetails });
            sessionDetails.Children.Add(Line(Caption("Session name"), sessionName));
            sessionDetails.Children.Add(certificateUri);
            var updateDetails = new StackPanel { Spacing = 9, Margin = new Thickness(12, 3, 0, 6) };
            settings.Children.Add(new Expander { Header = "Update Mode", Content = updateDetails });
            updateDetails.Children.Add(Line(request, subscribe, interval, Caption("ms   (100 – 60000)")));
            subscribe.IsCheckedChanged += (_, _) => interval.IsEnabled = subscribe.IsChecked == true;
            if (current != null)
            {
                sessionName.Text = current.SessionName;
                certificateUri.IsChecked = current.UseCertificateUri;
                subscribe.IsChecked = current.Subscribe;
                interval.Text = current.Interval.ToString();
            }
            Place(layout, status, 3);
            var actions = Bar();
            actions.HorizontalAlignment = HorizontalAlignment.Right;
            var exit = new Button { Content = "Exit", IsCancel = true, Width = 90 };
            actions.Children.Add(apply);
            actions.Children.Add(exit);
            Place(layout, actions, 4);
            Content = layout;

            url.TextChanged += (_, _) =>
            {
                results.Items.Clear();
                SelectEndpoint(null);
                status.Text = "Click Search to discover servers.";
            };
            url.KeyDown += async (_, e) =>
            {
                if (e.Key == Avalonia.Input.Key.Enter)
                {
                    e.Handled = true;
                    await SearchAsync();
                }
            };
            search.Click += async (_, _) => await SearchAsync();
            Opened += async (_, _) => await SearchAsync();
            Closed += (_, _) =>
            {
                lifetime.Cancel();
                lifetime.Dispose();
            };
            results.SelectionChanged += (_, _) =>
            {
                var node = results.SelectedItem as TreeViewItem;
                SelectEndpoint(node?.Tag as OpcUaEndpoint);
            };
            auth.SelectionChanged += (_, _) =>
            {
                credentials.IsVisible = auth.SelectedItem as string == OpcUaDiscovery.Credentials;
                certificateLogin.IsVisible = keyRow.IsVisible = auth.SelectedItem as string == OpcUaDiscovery.Certificate;
                if (certificateLogin.IsVisible)
                    certificateSection.IsExpanded = true;
                if (!certificateLogin.IsVisible)
                    keyPassword.Text = "";
                if (!credentials.IsVisible)
                    password.Text = "";
            };
            apply.Click += (_, _) =>
            {
                var selection = discovery.Apply(auth.SelectedItem as string, user.Text, password.Text, trust.IsChecked == true,
                    certificate.Text, privateKey.Text, keyPassword.Text, sessionName.Text, certificateUri.IsChecked == true,
                    subscribe.IsChecked == true, interval.Text);
                status.Text = discovery.Status;
                if (selection != null)
                    Close(selection);
            };
            exit.Click += (_, _) => Close();
            SelectEndpoint(null);
        }

        private async Task<string?> ChooseFileAsync(bool key)
        {
            var type = new FilePickerFileType("X.509 certificate") { Patterns = new[] { "*.der", "*.cer", "*.crt", "*.pem" } };
            if (key)
                type = new FilePickerFileType("PEM private key") { Patterns = new[] { "*.key", "*.pem" } };
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = false, FileTypeFilter = new[] { type }
            });
            if (files.Count == 0)
                return null;
            using var file = files[0];
            return file.TryGetLocalPath();
        }

        private static StackPanel Line(params Control[] items)
        {
            var line = Bar();
            foreach (var child in items)
                line.Children.Add(child);
            return line;
        }

        private static void Place(Grid grid, Control control, int row)
        {
            control.Margin = new Thickness(0, 4);
            Grid.SetRow(control, row);
            grid.Children.Add(control);
        }

        private static TextBlock Caption(string text) => new TextBlock
        {
            Text = text, VerticalAlignment = VerticalAlignment.Center
        };

        private static StackPanel Bar() => new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        private static TextBox Details() => new TextBox
        {
            IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 128
        };

        private static StackPanel CertificateBox(string name, TextBox details)
        {
            var panel = new StackPanel { Spacing = 4 };
            var label = Caption(name);
            label.FontWeight = FontWeight.SemiBold;
            panel.Children.Add(label);
            panel.Children.Add(details);
            return panel;
        }

        private async Task SearchAsync()
        {
            if (!search.IsEnabled) return;
            results.Items.Clear();
            SelectEndpoint(null);
            search.IsEnabled = url.IsEnabled = false;
            status.Text = "Searching...";
            try
            {
                var endpoints = await discovery.SearchAsync(url.Text ?? "", lifetime.Token);
                if (lifetime.IsCancellationRequested) return;
                status.Text = discovery.Status;
                foreach (var group in endpoints.GroupBy(item => item.Url))
                {
                    var root = new TreeViewItem { Header = group.Key, IsExpanded = true };
                    results.Items.Add(root);
                    foreach (var server in group.GroupBy(item => item.ServerName))
                    {
                        var branch = new TreeViewItem { Header = server.Key, IsExpanded = true };
                        root.Items.Add(branch);
                        foreach (var item in server)
                        {
                            var leaf = new TreeViewItem
                            {
                                Header = item.SecurityPolicy + " - " + item.SecurityMode, Tag = item
                            };
                            branch.Items.Add(leaf);
                            if (previous?.Matches(item) == true)
                                results.SelectedItem = leaf;
                        }
                    }
                }
                results.Focus();
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception ex) { if (!lifetime.IsCancellationRequested) status.Text = ex.Message; }
            finally
            {
                if (!lifetime.IsCancellationRequested) search.IsEnabled = url.IsEnabled = true;
            }
        }

        private void SelectEndpoint(OpcUaEndpoint? item)
        {
            string[] choices = discovery.Select(item);
            auth.ItemsSource = choices;
            auth.IsEnabled = choices.Length > 0;
            apply.IsEnabled = auth.IsEnabled;
            policy.Text = item?.SecurityPolicy;
            mode.Text = item?.SecurityMode;
            credentials.IsVisible = false;
            certificateLogin.IsVisible = false;
            certificate.Text = "";
            privateKey.Text = "";
            keyPassword.Text = "";
            user.Text = "";
            password.Text = "";
            trust.IsChecked = false;
            trust.IsVisible = item?.IsSecure == true && item.ServerCertificate != null;
            serverCertificate.Text = "";
            clientCertificate.Text = "";
            status.Text = discovery.Status;
            if (item == null) return;

            serverCertificate.Text = OpcUaDiscovery.Describe(item.ServerCertificate);
            clientCertificate.Text = item.IsSecure ? discovery.ClientCertificate : "Not used for this endpoint.";
            if (choices.Length > 0)
                auth.SelectedIndex = 0;
            if (previous != null && previous.Matches(item))
            {
                trust.IsChecked = previous.TrustedThumbprint != null;
                if (previous.CertificatePath != null && item.SupportsCertificate)
                {
                    auth.SelectedItem = OpcUaDiscovery.Certificate;
                    certificate.Text = previous.CertificatePath;
                    privateKey.Text = previous.KeyPath;
                    keyPassword.Text = previous.KeyPassword;
                }
                else if (previous.UserName != null && item.SupportsUserName)
                {
                    auth.SelectedItem = OpcUaDiscovery.Credentials;
                    user.Text = previous.UserName;
                    password.Text = previous.Password;
                }
            }
        }
    }
}
