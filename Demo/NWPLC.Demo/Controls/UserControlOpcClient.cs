using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using NWPLC.DemoShared;
using NWPLC.Demo.Controls.Components.OpcUa;
using NWPLC.Demo.Controls.Components.OpcDa;

namespace NWPLC.Demo.Controls
{
    internal sealed class UserControlOpcClient : UserControl
    {
        private readonly OpcClientSession session;
        private readonly OpcUaHowToPanel? howTo;
        private readonly OpcDaHowToPanel? daHowTo;
        private readonly TextBox endpoint = new TextBox { Width = 275, Text = "opc.tcp://127.0.0.1:48400" };
        private readonly ComboBox server = new ComboBox { Width = 270 };
        private readonly TextBox serverName = new TextBox { Width = 210, ReadOnly = true };
        private readonly Button connect = new Button { Text = "Connect", AutoSize = true };
        private readonly FlowLayoutPanel settings = Bar();
        private readonly TreeView tree = new TreeView { Dock = DockStyle.Fill, HideSelection = false };
        private readonly TextBox address = new TextBox { Width = 240 };
        private readonly TextBox input = new TextBox { Width = 195 };
        private readonly Label status = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        private readonly Timer timer = new Timer { Interval = 500 };
        private readonly DataGridView watch = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, MultiSelect = false,
            RowHeadersVisible = false, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = Color.White,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect
        };
        private readonly TableLayoutPanel body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 3 };
        private readonly Panel attributesPanel = new Panel { Dock = DockStyle.Fill, Visible = false };
        private readonly DataGridView attributes = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, RowHeadersVisible = false,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Color.White, SelectionMode = DataGridViewSelectionMode.CellSelect,
            MultiSelect = false, ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText
        };
        private readonly ContextMenuStrip attributeMenu = new ContextMenuStrip();
        private string? selectedAttributeValue;
        private string? attributeAddress;
        private object? attributeValue;
        private string? attributeQuality;
        private int attributeRequest;
        private bool renderingWatch;
        private bool closing;
        public bool IsConnected => session.IsConnected;

        public UserControlOpcClient(string key)
        {
            session = new OpcClientSession(key);
            Padding = new Padding(8);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            var header = Bar();
            if (session.IsUa)
            {
                var discover = new Button
                {
                    Text = "\U0001F50D", Font = new Font("Segoe UI Symbol", 10), Size = new Size(34, 26),
                    AccessibleName = "Discover Server"
                };
                discover.Click += (_, __) => DiscoverServer();
                settings.Controls.AddRange(new Control[]
                {
                    LabelFor("Endpoint URL"), endpoint, discover, LabelFor("Server name"), serverName
                });
                endpoint.TextChanged += (_, __) =>
                {
                    session.Connection = null;
                    serverName.Clear();
                };
            }
            else
            {
                var scan = ActionButton("Scan");
                scan.Click += async (_, __) =>
                {
                    scan.Enabled = false;
                    string[] names = await session.ScanAsync();
                    if (closing) return;
                    server.Items.Clear();
                    server.Items.AddRange(names);
                    if (names.Length > 0) server.SelectedIndex = 0;
                    scan.Enabled = true;
                };
                settings.Controls.AddRange(new Control[] { LabelFor("ProgID"), server, scan });
            }
            header.Controls.Add(connect);
            header.Controls.Add(settings);
            layout.Controls.Add(header, 0, 0);
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 0));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var browseBar = Bar();
            var browse = ActionButton("Browse");
            browseBar.Controls.Add(browse);
            var addBar = Bar();
            var add = ActionButton("Add");
            addBar.Controls.AddRange(new Control[] { LabelFor(session.AddressLabel), address, add });
            body.Controls.Add(browseBar, 0, 0);
            body.Controls.Add(addBar, 1, 0);
            body.Controls.Add(tree, 0, 1);
            string[] headers = session.IsUa
                ? new[] { "Node Id", "Display Name", "Value", "Datatype",
                    "Source Timestamp", "Server Timestamp", "Statuscode" }
                : new[] { session.AddressLabel, "Type", "Value", "Quality", "Time" };
            if (session.IsUa)
            {
                var copyColumn = new DataGridViewButtonColumn
                {
                    Name = "CopyNodeId", HeaderText = "", Text = "⧉",
                    UseColumnTextForButtonValue = true,
                    AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                    Width = 32, MinimumWidth = 32
                };
                watch.Columns.Add(copyColumn);
            }
            else
                OpcDaWatchColumns.AddCopyColumn(watch);
            foreach (string name in headers)
            {
                int n = watch.Columns.Add(name, name);
                watch.Columns[n].SortMode = DataGridViewColumnSortMode.NotSortable;
                watch.Columns[n].MinimumWidth = 75;
            }
            if (session.IsUa)
            {
                watch.Columns[1].FillWeight = 190;
                watch.Columns[2].FillWeight = 125;
                watch.Columns[3].FillWeight = 145;
                watch.Columns[5].FillWeight = 140;
                watch.Columns[6].FillWeight = 140;
                watch.Columns.Add(new DataGridViewButtonColumn
                {
                    Name = "DeleteMonitor", HeaderText = "", Text = "Delete Monitor",
                    UseColumnTextForButtonValue = true,
                    AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                    Width = 105, MinimumWidth = 105
                });
            }
            else
            {
                OpcDaWatchColumns.Configure(watch, session);
            }
            body.Controls.Add(watch, 1, 1);
            if (session.IsUa)
            {
                var attributeHeader = new Panel { Dock = DockStyle.Top, Height = 30 };
                var attributeTitle = new Label
                {
                    Text = "Attributes", Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleLeft, Font = new Font(Font, FontStyle.Bold)
                };
                attributeHeader.Controls.Add(attributeTitle);
                attributesPanel.Visible = true;
                body.ColumnStyles[0].Width = 24;
                body.ColumnStyles[1].Width = 51;
                body.ColumnStyles[2].Width = 25;
                attributes.Columns.Add("Attribute", "Attribute");
                attributes.Columns.Add("Value", "Value");
                attributes.Columns[0].FillWeight = 42;
                attributes.Columns[1].FillWeight = 58;
                var copyAttribute = new ToolStripMenuItem("Copy");
                copyAttribute.Click += (_, __) => CopyAttributeValue();
                attributeMenu.Items.Add(copyAttribute);
                attributes.CellMouseDown += (_, e) =>
                {
                    if (e.RowIndex < 0 || e.ColumnIndex != 1)
                        return;
                    var valueCell = attributes.Rows[e.RowIndex].Cells[1];
                    selectedAttributeValue = Convert.ToString(valueCell.Value) ?? "";
                    attributes.CurrentCell = valueCell;
                    attributes.ClearSelection();
                    valueCell.Selected = true;
                    if (e.Button == MouseButtons.Right)
                        attributeMenu.Show(attributes, attributes.PointToClient(Cursor.Position));
                };
                attributes.KeyDown += (_, e) =>
                {
                    if (e.Control && e.KeyCode == Keys.C)
                    {
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                        CopyAttributeValue();
                    }
                };
                attributesPanel.Controls.Add(attributes);
                attributesPanel.Controls.Add(attributeHeader);
                body.Controls.Add(attributesPanel, 2, 0);
                body.SetRowSpan(attributesPanel, 3);
                watch.CurrentCellChanged += async (_, __) => await SyncSelectedAttributesAsync();
                watch.CellClick += async (_, e) =>
                {
                    if (e.RowIndex < 0)
                        return;
                    if (e.ColumnIndex >= 0 && watch.Columns[e.ColumnIndex].Name == "DeleteMonitor")
                    {
                        if (e.RowIndex < session.Tags.Count)
                            await session.RemoveAsync(session.Tags[e.RowIndex]);
                        return;
                    }
                    if (e.ColumnIndex == 0)
                    {
                        CopyNodeId(e.RowIndex);
                        return;
                    }
                    await SyncSelectedAttributesAsync();
                };
            }
            var writeBar = Bar();
            var write = ActionButton("Write");
            var remove = ActionButton("Delete Monitor");
            writeBar.Controls.AddRange(new Control[] { LabelFor("Value"), input, write });
            body.Controls.Add(writeBar, 1, 2);
            layout.Controls.Add(body, 0, 1);
            if (session.IsUa)
            {
                layout.RowCount = 4;
                layout.RowStyles[1].Height = 60;
                layout.RowStyles[2] = new RowStyle(SizeType.Percent, 40);
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
                howTo = new OpcUaHowToPanel();
                layout.Controls.Add(howTo, 0, 2);
                endpoint.TextChanged += (_, __) => UpdateCodeExamples();
                address.TextChanged += (_, __) => UpdateCodeExamples();
                UpdateCodeExamples();
            }
            else
            {
                layout.RowCount = 4;
                layout.RowStyles[1].Height = 60;
                layout.RowStyles[2] = new RowStyle(SizeType.Percent, 40);
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
                daHowTo = new OpcDaHowToPanel();
                layout.Controls.Add(daHowTo, 0, 2);
                server.TextChanged += (_, __) => UpdateDaCodeExamples();
                address.TextChanged += (_, __) => UpdateDaCodeExamples();
                watch.CurrentCellChanged += (_, __) =>
                {
                    int index = watch.CurrentRow?.Index ?? -1;
                    if (!renderingWatch && index >= 0 && index < session.Tags.Count)
                        daHowTo.UpdateExamples(server.Text, session.Tags[index].Address);
                };
                UpdateDaCodeExamples();
            }
            int statusRow = layout.RowCount - 1;
            layout.Controls.Add(status, 0, statusRow);
            Controls.Add(layout);

            connect.Click += async (_, __) => await ToggleConnectionAsync();
            browse.Click += async (_, __) => await BrowseAsync();
            tree.BeforeExpand += async (_, e) =>
            {
                var node = e.Node;
                if (node.Nodes.Count == 1 && node.Nodes[0].Tag == null && node.Tag is OpcBrowseItem item)
                    await BrowseAsync(node, item.Address);
            };
            tree.AfterSelect += (_, e) =>
            {
                var item = e.Node.Tag as OpcBrowseItem;
                if (item?.IsVariable == true)
                    address.Text = item.Address;
            };
            tree.NodeMouseDoubleClick += async (_, e) =>
            {
                if (e.Node.Tag is OpcBrowseItem item && item.IsVariable)
                    await session.AddAsync(item.Address);
            };
            add.Click += async (_, __) => await session.AddAsync(address.Text);
            write.Click += async (_, __) =>
            {
                var tag = Selection();
                if (tag != null) await session.WriteAsync(tag, input.Text);
            };
            remove.Click += async (_, __) =>
            {
                var tag = Selection();
                if (tag != null) await session.RemoveAsync(tag);
            };
            timer.Tick += async (_, __) => await session.RefreshAsync();
            session.Changed += Render;
            Render();
        }

        private void UpdateDaCodeExamples()
        {
            daHowTo?.UpdateExamples(server.Text, address.Text);
        }

        private void UpdateCodeExamples()
        {
            howTo?.UpdateExamples(endpoint.Text ?? "", address.Text ?? "", session.Connection);
        }

        private static FlowLayoutPanel Bar() => new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, WrapContents = true
        };

        private static Label LabelFor(string text) => new Label { Text = text, AutoSize = true, Margin = new Padding(4, 7, 3, 3) };
        private static Button ActionButton(string text) => new Button { Text = text, AutoSize = true };

        private OpcTagValue? Selection()
        {
            int index = watch.CurrentRow?.Index ?? -1;
            if (index < 0 || index >= session.Tags.Count)
            {
                session.Report("Select a watch item.");
                return null;
            }
            return session.Tags[index];
        }

        private void CopyNodeId(int index)
        {
            if (index < 0 || index >= session.Tags.Count)
                return;
            try
            {
                Clipboard.SetText(session.Tags[index].Address);
                session.Report("NodeId copied");
            }
            catch (System.Runtime.InteropServices.ExternalException ex)
            {
                session.Report(ex.Message);
            }
        }

        private void CopyAttributeValue()
        {
            if (selectedAttributeValue == null)
                return;
            try
            {
                Clipboard.SetDataObject(selectedAttributeValue);
                session.Report("Value copied");
            }
            catch (System.Runtime.InteropServices.ExternalException ex)
            {
                session.Report(ex.Message);
            }
        }

        private void DiscoverServer()
        {
            using var dialog = new OpcUaDiscoveryDialog(endpoint.Text, session.Connection);
            if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Selection == null || closing)
                return;
            endpoint.Text = dialog.Selection.Endpoint.Url;
            session.Connection = dialog.Selection;
            serverName.Text = dialog.Selection.Endpoint.ServerName;
            UpdateCodeExamples();
        }

        private async Task ToggleConnectionAsync()
        {
            connect.Enabled = false;
            timer.Stop();
            tree.Nodes.Clear();
            try
            {
                if (IsConnected)
                    await session.DisconnectAsync();
                else
                {
                    if (session.IsUa && session.Connection == null)
                    {
                        DiscoverServer();
                        if (session.Connection == null || closing)
                            return;
                    }
                    string target = session.IsUa ? endpoint.Text : server.Text;
                    bool ok = await session.ConnectAsync(target);
                    if (closing) return;
                    if (ok)
                    {
                        if (!session.UsesSubscription)
                            timer.Start();
                        await BrowseAsync();
                    }
                }
            }
            finally { if (!closing) connect.Enabled = true; }
        }

        private async Task BrowseAsync(TreeNode? parent = null, string? id = null)
        {
            var nodes = parent?.Nodes ?? tree.Nodes;
            nodes.Clear();
            foreach (var item in await session.BrowseAsync(id))
            {
                var node = nodes.Add(item.Name);
                node.Tag = item;
                node.ToolTipText = item.Address;
                if (item.MayHaveChildren) node.Nodes.Add("...");
            }
        }

        private void ClearAttributes()
        {
            attributeRequest++;
            attributeAddress = null;
            attributeValue = null;
            attributeQuality = null;
            attributes.Rows.Clear();
            selectedAttributeValue = null;
        }

        private async Task SyncSelectedAttributesAsync()
        {
            if (renderingWatch || closing || !session.IsUa)
                return;
            int index = watch.CurrentRow?.Index ?? -1;
            if (!IsConnected || index < 0 || index >= session.Tags.Count)
            {
                if (attributeAddress != null)
                    ClearAttributes();
                return;
            }
            if (attributeAddress != session.Tags[index].Address)
                await ShowAttributesAsync(index);
        }

        private async Task ShowAttributesAsync(int index)
        {
            if (closing || !IsConnected || index < 0 || index >= session.Tags.Count)
                return;
            var tag = session.Tags[index];
            string nodeId = tag.Address;
            bool sameNode = attributeAddress == nodeId;
            attributeAddress = nodeId;
            attributeValue = tag.Value;
            attributeQuality = tag.Quality;
            int request = ++attributeRequest;
            if (!sameNode)
                attributes.Rows.Clear();
            if (!sameNode)
                attributes.Rows.Add("NodeId", nodeId);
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
            string? selectedKey = attributes.CurrentCell?.OwningRow.Tag as string;
            int selectedColumn = attributes.CurrentCell?.ColumnIndex ?? 1;
            int scrollRow = attributes.FirstDisplayedScrollingRowIndex;
            var keys = new List<string>();
            string parent = "";
            foreach (var item in rows)
            {
                if (item.Level == 0)
                    parent = item.Attribute;
                keys.Add(parent + "/" + item.Level + "/" + item.Attribute);
            }

            bool sameRows = attributes.Rows.Count == rows.Count;
            for (int i = 0; sameRows && i < rows.Count; i++)
                sameRows = Equals(attributes.Rows[i].Tag, keys[i]);

            if (!sameRows)
            {
                attributes.Rows.Clear();
                for (int i = 0; i < rows.Count; i++)
                {
                    var item = rows[i];
                    int index = attributes.Rows.Add(item.Attribute, item.Value);
                    var row = attributes.Rows[index];
                    row.Tag = keys[i];
                    row.Cells[0].Style.Padding = new Padding(item.Level * 14, 0, 0, 0);
                    if (item.Level == 0)
                        row.Cells[0].Style.Font = new Font(attributes.Font, FontStyle.Bold);
                }
                attributes.ClearSelection();
                int selectedIndex = keys.IndexOf(selectedKey ?? "");
                if (selectedIndex >= 0)
                {
                    attributes.CurrentCell = attributes.Rows[selectedIndex].Cells[selectedColumn];
                    attributes.CurrentCell.Selected = true;
                }
                if (scrollRow >= 0 && scrollRow < attributes.Rows.Count)
                    attributes.FirstDisplayedScrollingRowIndex = scrollRow;
            }
            else
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    if (!Equals(attributes.Rows[i].Cells[1].Value, rows[i].Value))
                        attributes.Rows[i].Cells[1].Value = rows[i].Value;
                }
            }
            if (!attributeMenu.Visible && attributes.CurrentCell?.ColumnIndex == 1)
                selectedAttributeValue = Convert.ToString(attributes.CurrentCell.Value) ?? "";
        }

        private void Render()
        {
            status.Text = session.Status;
            settings.Enabled = !IsConnected;
            body.Enabled = IsConnected;
            connect.Text = IsConnected ? "Disconnect" : "Connect";
            if (attributeAddress != null && (!IsConnected ||
                !session.Tags.Exists(tag => tag.Address == attributeAddress)))
                ClearAttributes();
            renderingWatch = true;
            try
            {
                watch.RowCount = session.Tags.Count;
                for (int i = 0; i < session.Tags.Count; i++)
                {
                    string[] values = session.Columns(session.Tags[i]);
                    if (session.IsUa)
                    {
                        var rowValues = new object[values.Length + 2];
                        rowValues[0] = "⧉";
                        Array.Copy(values, 0, rowValues, 1, values.Length);
                        rowValues[rowValues.Length - 1] = "Delete Monitor";
                        watch.Rows[i].SetValues(rowValues);
                    }
                    else
                        OpcDaWatchColumns.SetRowValues(watch.Rows[i], values);
                }
            }
            finally
            {
                if (session.IsUa && session.Tags.Count > 0 && watch.CurrentRow == null)
                    watch.CurrentCell = watch.Rows[0].Cells[1];
                renderingWatch = false;
            }
            _ = SyncSelectedAttributesAsync();
            if (attributeAddress != null && attributesPanel.Visible && !attributeMenu.Visible)
            {
                int index = session.Tags.FindIndex(tag => tag.Address == attributeAddress);
                if (index >= 0)
                {
                    var tag = session.Tags[index];
                    if (!Equals(attributeValue, tag.Value) || attributeQuality != tag.Quality)
                        _ = ShowAttributesAsync(index);
                }
            }
        }

        public void CloseSession()
        {
            if (closing) return;
            closing = true;
            ClearAttributes();
            timer.Stop();
            timer.Dispose();
            session.CloseSession();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                CloseSession();
                attributeMenu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
