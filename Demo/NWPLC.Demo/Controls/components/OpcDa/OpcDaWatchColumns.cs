using System;
using System.Windows.Forms;
using NWPLC.DemoShared;

namespace NWPLC.Demo.Controls.Components.OpcDa
{
    internal static class OpcDaWatchColumns
    {
        public static void AddCopyColumn(DataGridView watch)
        {
            watch.Columns.Add(new DataGridViewButtonColumn
            {
                Name = "CopyItemId", HeaderText = "", Text = "?",
                UseColumnTextForButtonValue = true,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Width = 32, MinimumWidth = 32
            });
        }

        public static void Configure(DataGridView watch, OpcClientSession session)
        {
            watch.Columns[1].FillWeight = 190;
            watch.Columns[3].FillWeight = 145;
            watch.Columns.Add(new DataGridViewButtonColumn
            {
                Name = "DeleteMonitor", HeaderText = "", Text = "Delete Monitor",
                UseColumnTextForButtonValue = true,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Width = 105, MinimumWidth = 105
            });
            watch.CellClick += async (_, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= session.Tags.Count || e.ColumnIndex < 0)
                    return;
                var tag = session.Tags[e.RowIndex];
                string column = watch.Columns[e.ColumnIndex].Name;
                if (column == "CopyItemId")
                {
                    try
                    {
                        Clipboard.SetText(tag.Address);
                        session.Report("Item ID copied");
                    }
                    catch (System.Runtime.InteropServices.ExternalException ex)
                    {
                        session.Report(ex.Message);
                    }
                }
                else if (column == "DeleteMonitor")
                    await session.RemoveAsync(tag);
            };
        }

        public static void SetRowValues(DataGridViewRow row, string[] values)
        {
            var cells = new object[values.Length + 2];
            cells[0] = "?";
            Array.Copy(values, 0, cells, 1, values.Length);
            cells[cells.Length - 1] = "Delete Monitor";
            row.SetValues(cells);
            row.Cells[0].ToolTipText = "Copy Item ID";
        }
    }
}
