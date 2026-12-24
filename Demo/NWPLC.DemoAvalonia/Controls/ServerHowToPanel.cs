using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using NWPLC.DemoShared;

namespace NWPLC.DemoAvalonia.Controls
{
    internal static class ServerHowToPanel
    {
        public static Border Create(string protocolKey)
        {
            ServerReferenceContent reference = ServerReferenceContent.For(protocolKey);
            Border outer = new Border
            {
                Height = 280,
                Margin = new Thickness(4, 2, 4, 4),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(Color.FromRgb(248, 249, 252)),
                Padding = new Thickness(6, 4, 6, 6)
            };
            DockPanel dock = new DockPanel();
            TextBlock title = new TextBlock
            {
                Text = "How To & Protocol Reference (" + protocolKey + ")",
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(46, 77, 123)),
                Margin = new Thickness(2, 0, 0, 4)
            };
            DockPanel.SetDock(title, Dock.Top);
            dock.Children.Add(title);
            TabControl tabs = new TabControl { FontSize = 12 };
            tabs.Items.Add(CreateCodeTab("1. Connect", reference.Connect));
            tabs.Items.Add(CreateCodeTab("2. Read", reference.Read));
            tabs.Items.Add(CreateCodeTab("3. Write", reference.Write));
            tabs.Items.Add(CreateAddressTab(reference.Addresses));
            dock.Children.Add(tabs);
            outer.Child = dock;
            return outer;
        }

        private static TabItem CreateCodeTab(string title, string code)
        {
            DockPanel dock = new DockPanel();
            TextBox text = new TextBox
            {
                AcceptsReturn = true,
                IsReadOnly = true,
                TextWrapping = TextWrapping.NoWrap,
                Text = code,
                Background = new SolidColorBrush(Color.FromRgb(252, 253, 255)),
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                FontFamily = new FontFamily("Consolas, Courier New, monospace"),
                FontSize = 12,
                VerticalContentAlignment = VerticalAlignment.Top
            };
            Button copy = new Button
            {
                Content = "Copy Code",
                Width = 90,
                Height = 28,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            copy.Click += async (s, e) =>
            {
                TopLevel? top = TopLevel.GetTopLevel(dock);
                if (top != null && top.Clipboard != null)
                {
                    await top.Clipboard.SetTextAsync(text.Text ?? string.Empty);
                }
            };
            DockPanel.SetDock(copy, Dock.Right);
            dock.Children.Add(copy);
            dock.Children.Add(text);
            return new TabItem { Header = title, FontSize = 12, Content = dock };
        }

        private static TabItem CreateAddressTab(string[] addresses)
        {
            StackPanel rows = new StackPanel { Spacing = 1, Background = Brushes.White };
            rows.Children.Add(CreateAddressRow("Memory / Area", "Example Address", "Data Type", "Access", true));
            foreach (string address in addresses)
            {
                string[] cells = address.Split('|');
                rows.Children.Add(CreateAddressRow(cells[0], cells[1], cells[2], cells[3], false));
            }
            return new TabItem
            {
                Header = "4. Address List",
                FontSize = 12,
                Content = new ScrollViewer { Content = rows }
            };
        }

        private static Grid CreateAddressRow(string area, string address, string type, string access, bool header)
        {
            Grid grid = new Grid { Margin = new Thickness(2), Height = 26 };
            grid.ColumnDefinitions.Add(new ColumnDefinition(28, GridUnitType.Star));
            grid.ColumnDefinitions.Add(new ColumnDefinition(25, GridUnitType.Star));
            grid.ColumnDefinitions.Add(new ColumnDefinition(22, GridUnitType.Star));
            grid.ColumnDefinitions.Add(new ColumnDefinition(25, GridUnitType.Star));
            string[] values = { area, address, type, access };
            for (int i = 0; i < values.Length; i++)
            {
                TextBlock cell = new TextBlock
                {
                    Text = values[i],
                    Margin = new Thickness(6, 3),
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center
                };
                if (header)
                {
                    cell.FontWeight = FontWeight.Bold;
                }
                Grid.SetColumn(cell, i);
                grid.Children.Add(cell);
            }
            return grid;
        }
    }
}
