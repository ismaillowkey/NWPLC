using System;
using System.Drawing;
using System.Windows.Forms;
using NWPLC.DemoShared;

namespace NWPLC.Demo.Controls
{
    internal static class ServerHowToPanel
    {
        public static Panel Create(string protocolKey)
        {
            ServerReferenceContent reference = ServerReferenceContent.For(protocolKey);
            Panel outer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 300,
                Padding = new Padding(4, 2, 4, 4),
                BackColor = Color.FromArgb(245, 246, 250)
            };
            GroupBox group = new GroupBox
            {
                Text = "How To & Protocol Reference (" + protocolKey + ")",
                Dock = DockStyle.Fill,
                Padding = new Padding(6, 4, 6, 6)
            };
            TabControl tabs = new TabControl { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9F) };
            tabs.TabPages.Add(CreateCodeTab("1. Connect", reference.Connect));
            tabs.TabPages.Add(CreateCodeTab("2. Read", reference.Read));
            tabs.TabPages.Add(CreateCodeTab("3. Write", reference.Write));
            tabs.TabPages.Add(CreateAddressTab(reference.Addresses));
            group.Controls.Add(tabs);
            outer.Controls.Add(group);
            return outer;
        }

        private static TabPage CreateCodeTab(string title, string code)
        {
            TabPage page = new TabPage(title);
            TextBox text = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Text = code.Replace("\n", Environment.NewLine),
                BackColor = Color.FromArgb(252, 253, 255),
                ForeColor = Color.FromArgb(30, 41, 59),
                Font = new Font("Consolas", 9F)
            };
            Panel actions = new Panel
            {
                Dock = DockStyle.Right,
                Width = 96,
                Padding = new Padding(4),
                BackColor = Color.FromArgb(248, 249, 252)
            };
            Button copy = new Button
            {
                Text = "Copy Code",
                Dock = DockStyle.Top,
                Height = 28,
                FlatStyle = FlatStyle.System
            };
            copy.Click += (s, e) =>
            {
                Clipboard.SetText(text.Text);
                MessageBox.Show("C# example code copied to Clipboard!", "Copy Code",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            actions.Controls.Add(copy);
            page.Controls.Add(text);
            page.Controls.Add(actions);
            return page;
        }

        private static TabPage CreateAddressTab(string[] addresses)
        {
            TabPage page = new TabPage("4. Address List");
            DataGridView grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect
            };
            grid.Columns.Add("area", "Memory / Area");
            grid.Columns.Add("address", "Example Address");
            grid.Columns.Add("type", "Data Type");
            grid.Columns.Add("access", "Access");
            foreach (string address in addresses)
            {
                grid.Rows.Add(address.Split('|'));
            }
            page.Controls.Add(grid);
            return page;
        }
    }
}
