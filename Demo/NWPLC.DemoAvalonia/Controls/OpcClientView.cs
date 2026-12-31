using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NWPLC.DemoShared;
using NWPLC.DemoAvalonia.Controls.Components.OpcUa;
using NWPLC.DemoAvalonia.Controls.Components.OpcDa;

namespace NWPLC.DemoAvalonia.Controls
{
    internal sealed class OpcClientView : UserControl
    {
        private readonly OpcClientSession session;
        private readonly OpcUaHowToPanel? howTo;
        private readonly OpcDaHowToPanel? daHowTo;
        private readonly TextBox endpoint = new TextBox { Width = 280, Text = "opc.tcp://127.0.0.1:48400" };
        private readonly AutoCompleteBox server = new AutoCompleteBox { Width = 255, MinimumPrefixLength = 0 };
        private readonly TextBox serverName = new TextBox { Width = 210, IsReadOnly = true };
        private readonly Button connect = new Button { Content = "Connect" };
        private readonly WrapPanel settings = new WrapPanel();
        private readonly TreeView tree = new TreeView();
        private readonly TextBox address = new TextBox { Width = 235 };
        private readonly TextBox input = new TextBox { Width = 190, Watermark = "Value" };
        private readonly ListBox watch = new ListBox();
        private readonly Grid attributesPanel = new Grid
        {
            IsVisible = false, RowDefinitions = new RowDefinitions("Auto,*")
        };
        private readonly ListBox attributes = new ListBox();
        private bool attributeMenuOpen;
        private string? attributeAddress;
        private object? attributeValue;
        private string? attributeQuality;
        private int attributeRequest;
        private readonly TextBlock status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        private readonly Grid body = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("32*,68*,0"), RowDefinitions = new RowDefinitions("Auto,*,Auto")
        };
        private bool renderingWatch;
        private bool closing;
        public bool IsConnected => session.IsConnected;

        public OpcClientView(string key)
        {
            session = new OpcClientSession(key);
            var layout = new Grid { Margin = new Thickness(10), RowDefinitions = new RowDefinitions("Auto,*,Auto") };
            if (session.IsUa)
            {
                var discover = new Button { Content = "\U0001F50D", MinWidth = 35 };
                ToolTip.SetTip(discover, "Discover Server");
                discover.Click += async (_, _) => await DiscoverServerAsync();
                settings.Children.Add(LabelFor("Endpoint URL"));
                settings.Children.Add(endpoint);
                settings.Children.Add(discover);
                settings.Children.Add(LabelFor("Server name"));
                settings.Children.Add(serverName);
                endpoint.TextChanged += (_, _) =>
                {
                    if (session.Connection?.Endpoint.Url != endpoint.Text)
                    {
                        session.Connection = null;
                        serverName.Text = "";
                    }
                };
            }
            else
            {
                var scan = new Button { Content = "Scan" };
                scan.Click += async (_, _) =>
                {
                    scan.IsEnabled = false;
                    string[] names = await session.ScanAsync();
                    if (closing) return;
                    server.ItemsSource = names;
                    if (names.Length > 0)
                    {
                        server.Text = names[0];
                        server.IsDropDownOpen = true;
                    }
                    scan.IsEnabled = true;
                };
                settings.Children.Add(LabelFor("ProgID"));
                settings.Children.Add(server);
                settings.Children.Add(scan);
            }
            foreach (Control field in settings.Children)
                field.Margin = new Thickness(3);
            var header = new DockPanel();
            connect.Margin = new Thickness(3);
            DockPanel.SetDock(connect, Dock.Left);
            header.Children.Add(connect);
            header.Children.Add(settings);
            Place(layout, header, 0, 0);
            var browse = new Button { Content = "Browse" };
            var add = new Button { Content = "Add" };
            var write = new Button { Content = "Write" };
            var remove = new Button { Content = "Delete Monitor" };
            Place(body, Bar(browse), 0, 0);
            Place(body, Bar(LabelFor(session.AddressLabel), address, add), 1, 0);
            Place(body, tree, 0, 1);
            var table = new DockPanel();
            string[] headers = session.IsUa
                ? new[] { "Node Id", "Display Name", "Value", "Datatype",
                    "Source Timestamp", "Server Timestamp", "Statuscode" }
                : new[] { session.AddressLabel, "Type", "Value", "Quality", "Time" };
            var headings = Row(headers);
            headings.Margin = new Thickness(10, 4, 10, 6);
            foreach (TextBlock cell in headings.Children)
                cell.FontWeight = FontWeight.SemiBold;
            DockPanel.SetDock(headings, Dock.Top);
            table.Children.Add(headings);
            table.Children.Add(watch);
            Place(body, table, 1, 1);
            if (session.IsUa)
            {
                var attributeTitle = new TextBlock
                {
                    Text = "Attributes", FontWeight = FontWeight.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var attributeHeader = new DockPanel();
                attributeHeader.Children.Add(attributeTitle);
                attributesPanel.IsVisible = true;
                body.ColumnDefinitions[0].Width = new GridLength(24, GridUnitType.Star);
                body.ColumnDefinitions[1].Width = new GridLength(51, GridUnitType.Star);
                body.ColumnDefinitions[2].Width = new GridLength(25, GridUnitType.Star);
                attributesPanel.Children.Add(attributeHeader);
                Grid.SetRow(attributes, 1);
                attributesPanel.Children.Add(attributes);
                attributes.KeyDown += async (_, e) =>
                {
                    if (e.Key == Key.C && e.KeyModifiers.HasFlag(KeyModifiers.Control) &&
                        attributes.SelectedItem is ListBoxItem selected)
                    {
                        e.Handled = true;
                        await CopyAttributeValueAsync(selected);
                    }
                };
                Place(body, attributesPanel, 2, 0);
                Grid.SetRowSpan(attributesPanel, 3);
                watch.SelectionChanged += async (_, _) => await SyncSelectedAttributesAsync();
                watch.Tapped += async (_, e) =>
                {
                    if (e.Source is Button)
                        return;
                    await SyncSelectedAttributesAsync();
                };
            }
            var writeBar = Bar(input, write);
            Place(body, writeBar, 1, 2);
            Place(layout, body, 0, 1);
            if (session.IsUa)
            {
                layout.RowDefinitions = new RowDefinitions("Auto,3*,2*,Auto");
                howTo = new OpcUaHowToPanel();
                Place(layout, howTo, 0, 2);
                endpoint.TextChanged += (_, _) => UpdateCodeExamples();
                address.TextChanged += (_, _) => UpdateCodeExamples();
                UpdateCodeExamples();
            }
            else
            {
                layout.RowDefinitions = new RowDefinitions("Auto,3*,2*,Auto");
                daHowTo = new OpcDaHowToPanel();
                Place(layout, daHowTo, 0, 2);
                server.PropertyChanged += (_, e) =>
                {
                    if (e.Property == AutoCompleteBox.TextProperty)
                        UpdateDaCodeExamples();
                };
                address.TextChanged += (_, _) => UpdateDaCodeExamples();
                watch.SelectionChanged += (_, _) =>
                {
                    int index = watch.SelectedIndex;
                    if (!renderingWatch && index >= 0 && index < session.Tags.Count)
                        daHowTo.UpdateExamples(server.Text ?? "", session.Tags[index].Address);
                };
                UpdateDaCodeExamples();
            }
            int statusRow = layout.RowDefinitions.Count - 1;
            Place(layout, status, 0, statusRow);
            Content = layout;

            connect.Click += async (_, _) => await ToggleConnectionAsync();
            browse.Click += async (_, _) => await BrowseAsync();
            tree.SelectionChanged += (_, _) =>
            {
                var item = (tree.SelectedItem as TreeViewItem)?.Tag as OpcBrowseItem;
                if (item?.IsVariable == true)
                    address.Text = item.Address;
            };
            tree.DoubleTapped += async (_, _) =>
            {
                if (tree.SelectedItem is TreeViewItem node && node.Tag is OpcBrowseItem item && item.IsVariable)
                    await session.AddAsync(item.Address);
            };
            add.Click += async (_, _) => await session.AddAsync(address.Text ?? "");
            write.Click += async (_, _) =>
            {
                var tag = Selection();
                if (tag != null) await session.WriteAsync(tag, input.Text ?? "");
            };
            remove.Click += async (_, _) =>
            {
                var tag = Selection();
                if (tag != null) await session.RemoveAsync(tag);
            };
            timer.Tick += async (_, _) => await session.RefreshAsync();
            session.Changed += Render;
            Render();
        }

        private void UpdateDaCodeExamples()
        {
            daHowTo?.UpdateExamples(server.Text ?? "", address.Text ?? "");
        }

        private void UpdateCodeExamples()
        {
            howTo?.UpdateExamples(endpoint.Text ?? "", address.Text ?? "", session.Connection);
        }

        private static TextBlock LabelFor(string text) => new TextBlock
        {
            Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
        };

        private static StackPanel Bar(params Control[] controls)
        {
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            foreach (var control in controls)
                bar.Children.Add(control);
            return bar;
        }

        private static void Place(Grid grid, Control control, int column, int row)
        {
            control.Margin = new Thickness(3);
            Grid.SetColumn(control, column);
            Grid.SetRow(control, row);
            grid.Children.Add(control);
        }

        private static Grid Row(string[] columns)
        {
            string widths = "3*,1.5*,2*,1.5*,2*,110";
            if (columns.Length == 7)
                widths = "2.5*,1.7*,1.2*,1.2*,1.8*,1.8*,1.3*,110";
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(widths) };
            for (int i = 0; i < columns.Length; i++)
                Place(grid, LabelFor(columns[i]), i, 0);
            return grid;
        }

        private Grid WatchRow(string[] values)
        {
            if (!session.IsUa)
                return new OpcDaWatchRow(values, session);
            var grid = Row(values);

            if (grid.Children[0] is TextBlock nodeId)
                nodeId.Margin = new Thickness(37, 3, 3, 3);
            var copy = new Button
            {
                Content = "⧉", Width = 29, Height = 23,
                Padding = new Thickness(0), Margin = new Thickness(3),
                HorizontalAlignment = HorizontalAlignment.Left,
                Tag = values[0]
            };
            ToolTip.SetTip(copy, "Copy NodeId");
            copy.Click += async (_, _) =>
            {
                if (copy.Tag is not string address)
                    return;
                var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                if (clipboard == null)
                    return;
                try
                {
                    await clipboard.SetTextAsync(address);
                    session.Report("NodeId copied");
                }
                catch (Exception ex)
                {
                    session.Report(ex.Message);
                }
            };
            Grid.SetColumn(copy, 0);
            grid.Children.Add(copy);
            var remove = new Button
            {
                Content = "Delete Monitor", Tag = values[0],
                Margin = new Thickness(3), Padding = new Thickness(5, 1),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            remove.Click += async (_, e) =>
            {
                e.Handled = true;
                if (remove.Tag is not string nodeId)
                    return;
                var tag = session.Tags.Find(item => item.Address == nodeId);
                if (tag == null)
                    return;
                remove.IsEnabled = false;
                try
                {
                    await session.RemoveAsync(tag);
                }
                finally
                {
                    remove.IsEnabled = true;
                }
            };
            Grid.SetColumn(remove, 7);
            grid.Children.Add(remove);
            return grid;
        }

        private OpcTagValue? Selection()
        {
            int index = watch.SelectedIndex;
            if (index < 0 || index >= session.Tags.Count)
            {
                session.Report("Select a watch item.");
                return null;
            }
            return session.Tags[index];
        }

        private async Task DiscoverServerAsync()
        {
            if (!(TopLevel.GetTopLevel(this) is Window owner))
                return;
            var dialog = new OpcUaDiscoveryDialog(endpoint.Text ?? "", session.Connection);
            var selected = await dialog.ShowDialog<OpcUaConnection?>(owner);
            if (selected == null || closing)
                return;
            endpoint.Text = selected.Endpoint.Url;
            session.Connection = selected;
            serverName.Text = selected.Endpoint.ServerName;
            UpdateCodeExamples();
        }

        private async Task ToggleConnectionAsync()
        {
            connect.IsEnabled = false;
            timer.Stop();
            tree.Items.Clear();
            try
            {
                if (IsConnected)
                    await session.DisconnectAsync();
                else
                {
                    if (session.IsUa && session.Connection == null)
                    {
                        await DiscoverServerAsync();
                        if (session.Connection == null || closing)
                            return;
                    }
                    string? target = session.IsUa ? endpoint.Text : server.Text;
                    bool ok = await session.ConnectAsync(target ?? "");
                    if (closing) return;
                    if (ok)
                    {
                        if (!session.UsesSubscription)
                            timer.Start();
                        await BrowseAsync();
                    }
                }
            }
            finally { if (!closing) connect.IsEnabled = true; }
        }

        private async Task BrowseAsync(TreeViewItem? parent = null, string? id = null)
        {
            var nodes = parent?.Items ?? tree.Items;
            nodes.Clear();
            foreach (var item in await session.BrowseAsync(id))
            {
                var node = new TreeViewItem { Header = item.Name, Tag = item };
                if (item.IsVariable)
                    ToolTip.SetTip(node, item.Address);
                if (item.MayHaveChildren)
                {
                    node.Items.Add("...");
                    node.PropertyChanged += async (_, e) =>
                    {
                        if (e.Property == TreeViewItem.IsExpandedProperty && node.IsExpanded &&
                            node.Items.Count == 1 && node.Items[0] is string)
                            await BrowseAsync(node, item.Address);
                    };
                }
                nodes.Add(node);
            }
        }

        private void ClearAttributes()
        {
            attributeRequest++;
            attributeAddress = null;
            attributeValue = null;
            attributeQuality = null;
            attributes.Items.Clear();

        }

        private async Task SyncSelectedAttributesAsync()
        {
            if (renderingWatch || closing || !session.IsUa)
                return;
            int index = watch.SelectedIndex;
            if (!IsConnected || index < 0 || index >= session.Tags.Count)
            {
                if (attributeAddress != null)
                    ClearAttributes();
                return;
            }
            if (attributeAddress != session.Tags[index].Address)
                await ShowAttributesAsync();
        }

        private async Task ShowAttributesAsync(bool refresh = false)
        {
            int index = watch.SelectedIndex;
            if (closing || !IsConnected || index < 0 || index >= session.Tags.Count)
                return;
            var tag = session.Tags[index];
            string nodeId = tag.Address;
            if (!refresh && attributeAddress == nodeId && attributesPanel.IsVisible)
                return;
            bool sameNode = attributeAddress == nodeId;
            attributeAddress = nodeId;
            attributeValue = tag.Value;
            attributeQuality = tag.Quality;
            int request = ++attributeRequest;
            if (!sameNode)
                attributes.Items.Clear();
            if (!sameNode)
                attributes.Items.Add(AttributeItem("NodeId", nodeId, 0));
            var result = await session.ReadAttributesAsync(nodeId);
            if (closing || !IsConnected || request != attributeRequest || attributeAddress != nodeId)
                return;
            if (!result.IsSuccess)
            {
                session.Report(result.ErrorMessage);
                return;
            }
            UpdateAttributeRows(result.Data.Rows);
        }

        private void UpdateAttributeRows(IReadOnlyList<OpcUaAttributeRow> rows)
        {
            string? selectedKey = (attributes.SelectedItem as ListBoxItem)?.DataContext as string;
            var keys = new List<string>();
            string parent = "";
            foreach (var item in rows)
            {
                if (item.Level == 0)
                    parent = item.Attribute;
                keys.Add(parent + "/" + item.Level + "/" + item.Attribute);
            }

            bool sameRows = attributes.Items.Count == rows.Count;
            for (int i = 0; sameRows && i < rows.Count; i++)
                sameRows = attributes.Items[i] is ListBoxItem row && Equals(row.DataContext, keys[i]);

            if (!sameRows)
            {
                attributes.Items.Clear();
                for (int i = 0; i < rows.Count; i++)
                {
                    var item = AttributeItem(rows[i].Attribute, rows[i].Value, rows[i].Level);
                    item.DataContext = keys[i];
                    attributes.Items.Add(item);
                    if (keys[i] == selectedKey)
                        attributes.SelectedItem = item;
                }
                return;
            }

            for (int i = 0; i < rows.Count; i++)
            {
                if (attributes.Items[i] is ListBoxItem item && item.Content is Grid grid &&
                    grid.Children[1] is TextBlock value)
                {
                    if (value.Text != rows[i].Value)
                        value.Text = rows[i].Value;
                    item.Tag = rows[i].Value;
                }
            }
        }

        private ListBoxItem AttributeItem(string name, string value, int level)
        {
            var item = new ListBoxItem
            {
                Content = AttributeRow(name, value, level),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Tag = value
            };
            var copy = new MenuItem { Header = "Copy" };
            copy.Click += async (_, _) => await CopyAttributeValueAsync(item);
            var menu = new ContextMenu();
            menu.Items.Add(copy);
            menu.Opened += (_, _) =>
            {
                attributeMenuOpen = true;
                attributes.SelectedItem = item;
            };
            menu.Closed += (_, _) => attributeMenuOpen = false;
            item.ContextMenu = menu;
            return item;
        }

        private async Task CopyAttributeValueAsync(ListBoxItem item)
        {
            if (item.Tag is not string value)
                return;
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard == null)
                return;
            try
            {
                await clipboard.SetTextAsync(value);
                session.Report("Value copied");
            }
            catch (Exception ex)
            {
                session.Report(ex.Message);
            }
        }

        private static Grid AttributeRow(string name, string value, int level)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,3*") };
            var label = new TextBlock
            {
                Text = name, Margin = new Thickness(level * 14, 2, 4, 2),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            if (level == 0)
                label.FontWeight = FontWeight.SemiBold;
            var content = new TextBlock
            {
                Text = value, Margin = new Thickness(2),
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(content, 1);
            row.Children.Add(label);
            row.Children.Add(content);
            return row;
        }

        private void Render()
        {
            status.Text = session.Status;
            settings.IsEnabled = !IsConnected;
            body.IsEnabled = IsConnected;
            connect.Content = IsConnected ? "Disconnect" : "Connect";
            if (attributeAddress != null && (!IsConnected ||
                !session.Tags.Exists(tag => tag.Address == attributeAddress)))
                ClearAttributes();
            renderingWatch = true;
            try
            {
                while (watch.Items.Count > session.Tags.Count)
                    watch.Items.RemoveAt(watch.Items.Count - 1);
                for (int i = 0; i < session.Tags.Count; i++)
                {
                    var values = session.Columns(session.Tags[i]);
                    if (i == watch.Items.Count)
                    {
                        watch.Items.Add(new ListBoxItem
                        {
                            Content = WatchRow(values), HorizontalContentAlignment = HorizontalAlignment.Stretch
                        });
                    }
                    else if (!session.IsUa && watch.Items[i] is ListBoxItem daItem &&
                        daItem.Content is OpcDaWatchRow daRow)
                    {
                        daRow.UpdateValues(values);
                    }
                    else if (watch.Items[i] is ListBoxItem row && row.Content is Grid grid)
                    {
                        for (int column = 0; column < values.Length; column++)
                            ((TextBlock)grid.Children[column]).Text = values[column];
                        if (session.IsUa)
                        {
                            if (grid.Children[values.Length] is Button copy)
                                copy.Tag = values[0];
                            if (grid.Children[values.Length + 1] is Button remove)
                                remove.Tag = values[0];
                        }
                    }
                }
                if (session.IsUa && session.Tags.Count > 0 && watch.SelectedIndex < 0)
                    watch.SelectedIndex = 0;
            }
            finally
            {
                renderingWatch = false;
            }
            _ = SyncSelectedAttributesAsync();
            if (attributeAddress != null && attributesPanel.IsVisible && !attributeMenuOpen)
            {
                int index = session.Tags.FindIndex(tag => tag.Address == attributeAddress);
                if (index >= 0)
                {
                    var tag = session.Tags[index];
                    if (!Equals(attributeValue, tag.Value) || attributeQuality != tag.Quality)
                    {
                        watch.SelectedIndex = index;
                        _ = ShowAttributesAsync(true);
                    }
                }
            }
        }

        public void CloseSession()
        {
            if (closing) return;
            closing = true;
            ClearAttributes();
            timer.Stop();
            session.CloseSession();
        }
    }
}
