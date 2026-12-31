using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using NWPLC.DemoShared;

namespace NWPLC.Demo.Controls
{
    internal sealed class OpcUaDiscoveryDialog : Form
    {
        private readonly OpcUaDiscovery discovery = new OpcUaDiscovery();
        private readonly OpcUaConnection? previous;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly TextBox url = new TextBox { Dock = DockStyle.Fill };
        private readonly Button search = ActionButton("Search");
        private readonly TreeView results = new TreeView { Dock = DockStyle.Fill, HideSelection = false };
        private readonly ComboBox auth = new ComboBox { Width = 188, DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly TextBox user = new TextBox { Width = 140 };
        private readonly TextBox password = new TextBox { Width = 150, UseSystemPasswordChar = true };
        private readonly FlowLayoutPanel credentials = Bar();
        private readonly FlowLayoutPanel certificateLogin = Bar();
        private readonly TextBox certificate = new TextBox { Width = 155, ReadOnly = true };
        private readonly TextBox privateKey = new TextBox { Width = 155, ReadOnly = true };
        private readonly TextBox keyPassword = new TextBox { Width = 175, UseSystemPasswordChar = true };
        private readonly TextBox sessionName = new TextBox { Width = 310, Text = "NWPLC" };
        private readonly CheckBox certificateUri = new CheckBox { Text = "Parse ApplicationUri from client certificate", AutoSize = true };
        private readonly RadioButton request = new RadioButton { Text = "Request", Checked = true, AutoSize = true };
        private readonly RadioButton subscribe = new RadioButton { Text = "Subscription", AutoSize = true };
        private readonly TextBox interval = new TextBox { Width = 75, Text = "500", Enabled = false };
        private readonly TextBox policy = new TextBox { Width = 178, ReadOnly = true };
        private readonly TextBox mode = new TextBox { Width = 135, ReadOnly = true };
        private readonly TextBox serverCertificate = Details();
        private readonly TextBox clientCertificate = Details();
        private readonly CheckBox trust = new CheckBox { Text = "Trust server certificate for this tab", AutoSize = true };
        private readonly Button apply = ActionButton("Apply");
        private readonly Label status = new Label
        {
            Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft
        };
        public OpcUaConnection? Selection { get; private set; }

        public OpcUaDiscoveryDialog(string address, OpcUaConnection? current)
        {
            previous = current;
            Text = "Discover Server";
            Font = new Font("Segoe UI", 9);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            ShowInTaskbar = false;
            MinimumSize = new Size(650, 520);
            ClientSize = new Size(770, 710);
            Padding = new Padding(12);
            url.Text = address;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 165));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 1 };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.Controls.Add(Caption("Endpoint URL"), 0, 0);
            top.Controls.Add(url, 1, 0);
            top.Controls.Add(search, 2, 0);
            layout.Controls.Add(top, 0, 0);
            layout.Controls.Add(results, 0, 1);
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var settings = new TableLayoutPanel
            {
                ColumnCount = 1, Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            scroll.Controls.Add(settings);
            layout.Controls.Add(scroll, 0, 2);
            settings.Controls.Add(Line(Caption("Security policy"), policy, Caption("Message security mode"), mode));
            settings.Controls.Add(Line(Caption("Authentication"), auth));
            credentials.Controls.AddRange(new Control[] { Caption("Username"), user, Caption("Password"), password });
            settings.Controls.Add(credentials);
            var importCertificate = ActionButton("Import...");
            var importKey = ActionButton("Import...");
            importCertificate.Click += (_, __) => PickFile(certificate);
            importKey.Click += (_, __) => PickFile(privateKey);
            certificateLogin.Controls.AddRange(new Control[]
            {
                Caption("Certificate"), certificate, importCertificate, Caption("Private key"), privateKey, importKey
            });
            var certificateDetails = Section(settings, "Certificate", out var certificateSection);
            certificateDetails.Controls.Add(certificateLogin);
            var keyRow = Line(Caption("Private key password"), keyPassword);
            certificateDetails.Controls.Add(keyRow);
            var certificates = new TableLayoutPanel { Dock = DockStyle.Top, Height = 141, ColumnCount = 2, RowCount = 1 };
            certificates.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            certificates.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            certificates.Controls.Add(CertificateBox("Server certificate", serverCertificate), 0, 0);
            certificates.Controls.Add(CertificateBox("Client certificate", clientCertificate), 1, 0);
            certificateDetails.Controls.Add(certificates);
            var importTrust = ActionButton("Import...");
            importTrust.Click += (_, __) =>
            {
                using var file = new OpenFileDialog { Filter = CertificateFilter };
                if (file.ShowDialog(this) != DialogResult.OK) return;
                trust.Checked = discovery.VerifyServerFile(file.FileName);
                status.Text = discovery.Status;
            };
            certificateDetails.Controls.Add(Line(importTrust, trust));
            var sessionDetails = Section(settings, "Session", out _);
            sessionDetails.Controls.Add(Line(Caption("Session name"), sessionName));
            sessionDetails.Controls.Add(Line(certificateUri));
            var updateDetails = Section(settings, "Update Mode", out _);
            updateDetails.Controls.Add(Line(request, subscribe, interval, Caption("ms   (100 – 60000)")));
            subscribe.CheckedChanged += (_, __) => interval.Enabled = subscribe.Checked;
            if (current != null)
            {
                sessionName.Text = current.SessionName;
                certificateUri.Checked = current.UseCertificateUri;
                subscribe.Checked = current.Subscribe;
                interval.Text = current.Interval.ToString();
            }
            layout.Controls.Add(status, 0, 3);
            var actions = Bar();
            actions.FlowDirection = FlowDirection.RightToLeft;
            var exit = ActionButton("Exit");
            exit.DialogResult = DialogResult.Cancel;
            actions.Controls.AddRange(new Control[] { exit, apply });
            layout.Controls.Add(actions, 0, 4);
            Controls.Add(layout);
            CancelButton = exit;
            AcceptButton = search;

            url.TextChanged += (_, __) =>
            {
                results.Nodes.Clear();
                SelectEndpoint(null);
                status.Text = "Click Search to discover servers.";
            };
            search.Click += async (_, __) => await SearchAsync();
            Shown += async (_, __) => await SearchAsync();
            results.AfterSelect += (_, e) => SelectEndpoint(e.Node.Tag as OpcUaEndpoint);
            auth.SelectedIndexChanged += (_, __) =>
            {
                credentials.Visible = auth.SelectedItem as string == OpcUaDiscovery.Credentials;
                certificateLogin.Visible = keyRow.Visible = auth.SelectedItem as string == OpcUaDiscovery.Certificate;
                if (certificateLogin.Visible)
                    certificateSection.Expand();
                if (!certificateLogin.Visible)
                    keyPassword.Clear();
                if (!credentials.Visible)
                    password.Clear();
            };
            apply.Click += (_, __) =>
            {
                Selection = discovery.Apply(auth.SelectedItem as string, user.Text, password.Text, trust.Checked,
                    certificate.Text, privateKey.Text, keyPassword.Text, sessionName.Text, certificateUri.Checked,
                    subscribe.Checked, interval.Text);
                status.Text = discovery.Status;
                if (Selection != null)
                    DialogResult = DialogResult.OK;
            };
            SelectEndpoint(null);
            keyRow.Visible = false;
            trust.VisibleChanged += (_, __) => importTrust.Visible = trust.Visible;
            importTrust.Visible = false;
        }

        private const string CertificateFilter = "X.509 certificate|*.der;*.cer;*.crt;*.pem";

        private void PickFile(TextBox target)
        {
            using var file = new OpenFileDialog { Filter = CertificateFilter };
            if (target == privateKey)
                file.Filter = "PEM private key|*.pem;*.key";
            if (file.ShowDialog(this) == DialogResult.OK)
                target.Text = file.FileName;
        }

        private static FlowLayoutPanel Line(params Control[] items)
        {
            var line = Bar();
            line.Controls.AddRange(items);
            return line;
        }

        private static TableLayoutPanel Section(TableLayoutPanel settings, string title, out CollapsibleSection section)
        {
            section = new CollapsibleSection(title);
            settings.Controls.Add(section);
            return section.Details;
        }

        private sealed class CollapsibleSection : TableLayoutPanel
        {
            private readonly Button header;
            private readonly string title;

            public TableLayoutPanel Details { get; } = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Visible = false,
                Margin = new Padding(12, 0, 0, 6)
            };

            public CollapsibleSection(string title)
            {
                this.title = title;
                Dock = DockStyle.Top;
                AutoSize = true;
                AutoSizeMode = AutoSizeMode.GrowAndShrink;
                ColumnCount = 1;
                ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                header = new Button
                {
                    Text = "▸ " + title,
                    Dock = DockStyle.Top,
                    TextAlign = ContentAlignment.MiddleLeft,
                    FlatStyle = FlatStyle.Flat,
                    Height = 30,
                    Margin = new Padding(0, 4, 0, 0)
                };
                header.FlatAppearance.BorderColor = SystemColors.ControlDark;
                header.Click += (_, __) => SetExpanded(!Details.Visible);
                Controls.Add(header);
                Controls.Add(Details);
            }

            public void Expand() => SetExpanded(true);

            private void SetExpanded(bool expanded)
            {
                Details.Visible = expanded;
                header.Text = (expanded ? "▾ " : "▸ ") + title;
            }
        }

        private static Button ActionButton(string text) => new Button { Text = text, Width = 85, Height = 29 };
        private static Label Caption(string text) => new Label
        {
            Text = text, AutoSize = true, Margin = new Padding(3, 7, 7, 4)
        };

        private static FlowLayoutPanel Bar() => new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink
        };

        private static TextBox Details() => new TextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical,
            BackColor = SystemColors.Window, BorderStyle = BorderStyle.None
        };

        private static GroupBox CertificateBox(string name, TextBox details)
        {
            var box = new GroupBox { Dock = DockStyle.Fill, Text = name, Padding = new Padding(8) };
            box.Controls.Add(details);
            return box;
        }

        private async Task SearchAsync()
        {
            if (!search.Enabled) return;
            results.Nodes.Clear();
            SelectEndpoint(null);
            search.Enabled = url.Enabled = false;
            status.Text = "Searching...";
            try
            {
                var endpoints = await discovery.SearchAsync(url.Text, lifetime.Token);
                if (lifetime.IsCancellationRequested) return;
                status.Text = discovery.Status;
                foreach (var group in endpoints.GroupBy(item => item.Url))
                {
                    var root = results.Nodes.Add(group.Key);
                    foreach (var server in group.GroupBy(item => item.ServerName))
                    {
                        var branch = root.Nodes.Add(server.Key);
                        foreach (var item in server)
                        {
                            var leaf = branch.Nodes.Add(item.SecurityPolicy + " - " + item.SecurityMode);
                            leaf.Tag = item;
                            if (previous?.Matches(item) == true)
                                results.SelectedNode = leaf;
                        }
                    }
                    root.ExpandAll();
                }
                results.Focus();
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception ex) { if (!IsDisposed) status.Text = ex.Message; }
            finally
            {
                if (!IsDisposed) search.Enabled = url.Enabled = true;
            }
        }

        private void SelectEndpoint(OpcUaEndpoint? item)
        {
            string[] choices = discovery.Select(item);
            auth.Items.Clear();
            auth.Items.AddRange(choices);
            auth.Enabled = choices.Length > 0;
            apply.Enabled = auth.Enabled;
            policy.Text = item?.SecurityPolicy;
            mode.Text = item?.SecurityMode;
            credentials.Visible = false;
            certificateLogin.Visible = false;
            certificate.Clear();
            privateKey.Clear();
            keyPassword.Clear();
            user.Clear();
            password.Clear();
            trust.Checked = false;
            trust.Visible = item?.IsSecure == true && item.ServerCertificate != null;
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
                trust.Checked = previous.TrustedThumbprint != null;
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

        protected override void Dispose(bool disposing)
        {
            if (disposing && !lifetime.IsCancellationRequested)
            {
                lifetime.Cancel();
                lifetime.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
