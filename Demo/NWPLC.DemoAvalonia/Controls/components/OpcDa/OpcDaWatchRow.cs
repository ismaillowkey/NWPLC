using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using NWPLC.DemoShared;

namespace NWPLC.DemoAvalonia.Controls.Components.OpcDa
{
    internal sealed class OpcDaWatchRow : Grid
    {
        private readonly TextBlock[] cells = new TextBlock[5];
        private readonly Button copy;
        private readonly Button remove;

        public OpcDaWatchRow(string[] values, OpcClientSession session)
        {
            ColumnDefinitions = new ColumnDefinitions("3*,1.5*,2*,1.5*,2*,110");
            for (int i = 0; i < cells.Length; i++)
            {
                var cell = new TextBlock
                {
                    Margin = new Thickness(3), VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                SetColumn(cell, i);
                Children.Add(cell);
                cells[i] = cell;
            }
            cells[0].Margin = new Thickness(37, 3, 3, 3);
            copy = new Button
            {
                Content = "?", Width = 29, Height = 23,
                Padding = new Thickness(0), Margin = new Thickness(3),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            ToolTip.SetTip(copy, "Copy Item ID");
            copy.Click += async (_, e) =>
            {
                e.Handled = true;
                if (copy.Tag is not string itemId)
                    return;
                var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                if (clipboard == null)
                    return;
                try
                {
                    await clipboard.SetTextAsync(itemId);
                    session.Report("Item ID copied");
                }
                catch (Exception ex) { session.Report(ex.Message); }
            };
            SetColumn(copy, 0);
            Children.Add(copy);
            remove = new Button
            {
                Content = "Delete Monitor", Margin = new Thickness(3), Padding = new Thickness(5, 1),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            remove.Click += async (_, e) =>
            {
                e.Handled = true;
                if (remove.Tag is not string itemId)
                    return;
                var tag = session.Tags.Find(item => item.Address == itemId);
                if (tag == null)
                    return;
                remove.IsEnabled = false;
                try { await session.RemoveAsync(tag); }
                finally { remove.IsEnabled = true; }
            };
            SetColumn(remove, 5);
            Children.Add(remove);
            UpdateValues(values);
        }

        public void UpdateValues(string[] values)
        {
            for (int i = 0; i < cells.Length; i++)
                cells[i].Text = values[i];
            // Rows are reused after deletion: both buttons must follow the current Item ID.
            copy.Tag = values[0];
            remove.Tag = values[0];
        }
    }
}
