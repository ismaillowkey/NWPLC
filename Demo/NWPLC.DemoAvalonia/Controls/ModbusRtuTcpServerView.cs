using System;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NWPLC.PlcLibServer.Modbus;

namespace NWPLC.DemoAvalonia.Controls
{
    /// <summary>Demo tab for a multi-slave Modbus RTU over TCP server.</summary>
    public sealed class ModbusRtuTcpServerView : UserControl
    {
        public const string ProtocolKey = "Modbus RTU over TCP Server";
        private NWModbusRTUOverTCPServer? _server;
        private readonly TextBox _ip = new TextBox { Text = "0.0.0.0", Width = 120 };
        private readonly TextBox _port = new TextBox { Text = "502", Width = 68 };
        private readonly TextBox _count = new TextBox { Text = "5", Width = 48 };
        private readonly ComboBox _area = new ComboBox { Width = 110 };
        private readonly TextBox _index = new TextBox { Text = "0", Width = 64 };
        private readonly TextBox _value = new TextBox { Text = "0", Width = 80 };
        private readonly ComboBox _slave = new ComboBox { Width = 72 };
        private readonly CheckBox _online = new CheckBox { Content = "Slave Online", IsChecked = true };
        private readonly TextBox _dump = new TextBox
        {
            AcceptsReturn = true, IsReadOnly = true,
            FontFamily = new FontFamily("Consolas, Courier New, monospace"), FontSize = 12
        };
        private readonly TextBox _log = new TextBox
        {
            AcceptsReturn = true, IsReadOnly = true,
            FontFamily = new FontFamily("Consolas, Courier New, monospace"), FontSize = 12
        };
        private readonly Button _start = new Button { Content = "Start Server", Width = 104, Height = 28 };
        private readonly Button _stop = new Button { Content = "Stop Server", Width = 104, Height = 28, IsEnabled = false };
        private readonly TextBlock _state = new TextBlock
        {
            Text = "Status: Stopped", FontWeight = FontWeight.Bold,
            Foreground = Brushes.Firebrick, VerticalAlignment = VerticalAlignment.Center
        };

        public bool IsServerRunning { get { return _server != null && _server.IsRunning; } }

        public ModbusRtuTcpServerView()
        {
            BuildLayout();
            _area.Items.Add("0x Coil");
            _area.Items.Add("1x Discrete Input");
            _area.Items.Add("3x Input Register");
            _area.Items.Add("4x Holding Register");
            _area.SelectedIndex = 3;
            _area.SelectionChanged += (s, e) => RefreshDump();
            _slave.SelectionChanged += (s, e) =>
            {
                SyncSlaveOnline();
                RefreshDump();
            };
            _online.IsCheckedChanged += (s, e) =>
            {
                byte id;
                if (_server != null && TrySelectedSlave(out id))
                {
                    _server.SetSlaveActive(id, _online.IsChecked == true);
                    RefreshDump();
                }
            };
            _start.Click += (s, e) => StartServer();
            _stop.Click += (s, e) => StopServer();
            CreateServer("0.0.0.0", 502, 5);
        }

        private void BuildLayout()
        {
            DockPanel root = new DockPanel();
            Border banner = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(46, 77, 123)),
                Padding = new Thickness(12, 6)
            };
            StackPanel bannerRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            bannerRow.Children.Add(new TextBlock
            {
                Text = "NW SRV", Background = Brushes.White,
                Foreground = new SolidColorBrush(Color.FromRgb(46, 77, 123)),
                FontWeight = FontWeight.Bold, Padding = new Thickness(4)
            });
            bannerRow.Children.Add(new TextBlock
            {
                Text = "Server Mode (PlcLibServer): " + ProtocolKey,
                Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center
            });
            banner.Child = bannerRow;
            DockPanel.SetDock(banner, Dock.Top);
            root.Children.Add(banner);

            Border connection = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 10)
            };
            StackPanel connectionRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            connectionRow.Children.Add(new TextBlock { Text = "Bind IP:", VerticalAlignment = VerticalAlignment.Center });
            connectionRow.Children.Add(_ip);
            connectionRow.Children.Add(new TextBlock { Text = "Port:", VerticalAlignment = VerticalAlignment.Center });
            connectionRow.Children.Add(_port);
            connectionRow.Children.Add(new TextBlock { Text = "Slaves (1..247):", VerticalAlignment = VerticalAlignment.Center });
            connectionRow.Children.Add(_count);
            connectionRow.Children.Add(_start);
            connectionRow.Children.Add(_stop);
            connectionRow.Children.Add(_state);
            connection.Child = connectionRow;
            DockPanel.SetDock(connection, Dock.Top);
            root.Children.Add(connection);

            Grid workspace = new Grid { Margin = new Thickness(6) };
            workspace.ColumnDefinitions.Add(new ColumnDefinition(50, GridUnitType.Star));
            workspace.ColumnDefinitions.Add(new ColumnDefinition(50, GridUnitType.Star));

            Border imageCard = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3),
                Background = Brushes.White, Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 4, 0)
            };
            DockPanel image = new DockPanel();
            TextBlock imageTitle = new TextBlock
            {
                Text = "Device Image (Seed / Inspect 64 Points)",
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(46, 77, 123)),
                Margin = new Thickness(0, 0, 0, 8)
            };
            DockPanel.SetDock(imageTitle, Dock.Top);
            image.Children.Add(imageTitle);
            StackPanel seed = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 6,
                Margin = new Thickness(0, 0, 0, 8)
            };
            seed.Children.Add(new TextBlock { Text = "Dev:", VerticalAlignment = VerticalAlignment.Center });
            seed.Children.Add(_area);
            seed.Children.Add(new TextBlock { Text = "Idx:", VerticalAlignment = VerticalAlignment.Center });
            seed.Children.Add(_index);
            seed.Children.Add(new TextBlock { Text = "Val:", VerticalAlignment = VerticalAlignment.Center });
            seed.Children.Add(_value);
            Button set = new Button { Content = "Set", Width = 58 };
            Button get = new Button { Content = "Get", Width = 58 };
            set.Click += (s, e) => WriteValue();
            get.Click += (s, e) => ReadValue();
            seed.Children.Add(set);
            seed.Children.Add(get);
            DockPanel.SetDock(seed, Dock.Top);
            image.Children.Add(seed);
            StackPanel slaveRow = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Margin = new Thickness(0, 0, 0, 8)
            };
            slaveRow.Children.Add(new TextBlock { Text = "Slave ID:", VerticalAlignment = VerticalAlignment.Center });
            slaveRow.Children.Add(_slave);
            slaveRow.Children.Add(_online);
            DockPanel.SetDock(slaveRow, Dock.Top);
            image.Children.Add(slaveRow);
            image.Children.Add(_dump);
            imageCard.Child = image;
            Grid.SetColumn(imageCard, 0);
            workspace.Children.Add(imageCard);

            Border logCard = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3),
                Background = Brushes.White, Padding = new Thickness(10),
                Margin = new Thickness(4, 0, 0, 0)
            };
            DockPanel logs = new DockPanel();
            DockPanel logHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button clear = new Button { Content = "Clear", Width = 64, Height = 24 };
            clear.Click += (s, e) => _log.Text = string.Empty;
            DockPanel.SetDock(clear, Dock.Right);
            logHeader.Children.Add(clear);
            logHeader.Children.Add(new TextBlock
            {
                Text = "Accepted Requests Log", FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(46, 77, 123))
            });
            DockPanel.SetDock(logHeader, Dock.Top);
            logs.Children.Add(logHeader);
            logs.Children.Add(_log);
            logCard.Child = logs;
            Grid.SetColumn(logCard, 1);
            workspace.Children.Add(logCard);
            Border howTo = ServerHowToPanel.Create(ProtocolKey);
            DockPanel.SetDock(howTo, Dock.Bottom);
            root.Children.Add(howTo);
            root.Children.Add(workspace);
            Content = root;
        }

        private void CreateServer(string ip, int port, int count)
        {
            if (_server != null) _server.Dispose();
            _server = new NWModbusRTUOverTCPServer(ip, port, count);
            _server.RequestReceived += (s, request) =>
            {
                AppendLog("Slave=" + request.SlaveId + " FC=0x" + request.FunctionCode.ToString("X2") +
                    " Addr=" + request.StartAddress + " Qty=" + request.Quantity +
                    " Exception=0x" + request.ExceptionCode.ToString("X2"));
                Dispatcher.UIThread.Post(RefreshDump);
            };
            _server.ClientConnected += (s, client) => AppendLog("Connected: " + client.ClientId);
            _server.ClientDisconnected += (s, client) => AppendLog("Disconnected: " + client.ClientId);
            _slave.Items.Clear();
            foreach (ModbusSlaveDataStore slave in _server.GetAllSlaves()) _slave.Items.Add(slave.SlaveId.ToString());
            if (_slave.ItemCount > 0) _slave.SelectedIndex = 0;
            RefreshDump();
        }

        private void StartServer()
        {
            if (IsServerRunning) return;
            int port;
            int count;
            if (!int.TryParse(_port.Text, out port) || port < 1 || port > 65535 ||
                !int.TryParse(_count.Text, out count) || count < 1 || count > 247)
            {
                AppendLog("Port must be 1..65535 and slave count must be 1..247.");
                return;
            }
            try
            {
                string ip = (_ip.Text ?? "").Trim();
                if (_server == null || _server.IpAddress != ip || _server.Port != port || _server.SlaveCount != count)
                {
                    CreateServer(ip, port, count);
                }
                var result = _server!.Start();
                if (!result.IsSuccess)
                {
                    AppendLog(result.ErrorMessage ?? "Start failed.");
                    return;
                }
                _ip.IsEnabled = false;
                _port.IsEnabled = false;
                _count.IsEnabled = false;
                _start.IsEnabled = false;
                _stop.IsEnabled = true;
                _state.Text = "Status: Running";
                _state.Foreground = Brushes.DarkGreen;
                AppendLog("Listening for RTU frames on " + ip + ":" + port);
            }
            catch (Exception ex)
            {
                AppendLog(ex.Message);
            }
        }

        public void StopServer()
        {
            if (_server != null) _server.Stop();
            _ip.IsEnabled = true;
            _port.IsEnabled = true;
            _count.IsEnabled = true;
            _start.IsEnabled = true;
            _stop.IsEnabled = false;
            _state.Text = "Status: Stopped";
            _state.Foreground = Brushes.Firebrick;
        }

        public void CloseSession()
        {
            if (_server != null)
            {
                _server.Dispose();
                _server = null;
            }
            StopServer();
        }

        private bool TrySelectedSlave(out byte id)
        {
            id = 0;
            return _slave.SelectedItem != null && byte.TryParse(_slave.SelectedItem.ToString(), out id);
        }

        private bool TrySelection(out byte id, out ushort offset)
        {
            offset = 0;
            if (_server != null && TrySelectedSlave(out id) && ushort.TryParse(_index.Text, out offset)) return true;
            id = 0;
            AppendLog("Choose a slave and a valid index (0..65535).");
            return false;
        }

        private void SyncSlaveOnline()
        {
            byte id;
            if (_server == null || !TrySelectedSlave(out id)) return;
            ModbusSlaveDataStore? slave = _server.GetSlave(id);
            if (slave != null) _online.IsChecked = slave.IsActive;
        }

        private void ReadValue()
        {
            byte id;
            ushort offset;
            if (!TrySelection(out id, out offset)) return;
            if (_area.SelectedIndex == 0)
            {
                bool? bit = _server!.ReadCoil(id, offset);
                if (bit.HasValue)
                {
                    if (bit.Value) _value.Text = "1";
                    else _value.Text = "0";
                }
                else _value.Text = "N/A";
            }
            else if (_area.SelectedIndex == 1)
            {
                bool? bit = _server!.ReadDiscreteInput(id, offset);
                if (bit.HasValue)
                {
                    if (bit.Value) _value.Text = "1";
                    else _value.Text = "0";
                }
                else _value.Text = "N/A";
            }
            else if (_area.SelectedIndex == 2) _value.Text = _server!.ReadInputRegister(id, offset)?.ToString() ?? "N/A";
            else _value.Text = _server!.ReadHoldingRegister(id, offset)?.ToString() ?? "N/A";
        }

        private void WriteValue()
        {
            byte id;
            ushort offset;
            if (!TrySelection(out id, out offset)) return;
            bool ok;
            if (_area.SelectedIndex <= 1)
            {
                bool bit = _value.Text == "1" || string.Equals(_value.Text, "true", StringComparison.OrdinalIgnoreCase);
                if (_area.SelectedIndex == 0) ok = _server!.WriteCoil(id, offset, bit);
                else ok = _server!.WriteDiscreteInput(id, offset, bit);
            }
            else
            {
                ushort word;
                string value = (_value.Text ?? "").Trim();
                if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    if (!ushort.TryParse(value.Substring(2), System.Globalization.NumberStyles.HexNumber, null, out word))
                    {
                        AppendLog("Invalid word value.");
                        return;
                    }
                }
                else if (!ushort.TryParse(value, out word))
                {
                    AppendLog("Invalid word value.");
                    return;
                }
                if (_area.SelectedIndex == 2) ok = _server!.WriteInputRegister(id, offset, word);
                else ok = _server!.WriteHoldingRegister(id, offset, word);
            }
            if (ok)
            {
                RefreshDump();
                AppendLog("Memory updated.");
            }
            else AppendLog("Memory update failed.");
        }

        private void RefreshDump()
        {
            if (_server == null || _area.SelectedItem == null) return;
            byte id;
            if (!TrySelectedSlave(out id)) return;
            ModbusSlaveDataStore? slave = _server.GetSlave(id);
            if (slave == null) return;
            string area = _area.SelectedItem.ToString() ?? "";
            string state = "ONLINE";
            if (!slave.IsActive) state = "OFFLINE";
            StringBuilder text = new StringBuilder();
            text.AppendLine("=== Slave ID: " + id + " (" + state + ") - " + area + " (0-based 0..63) ===");
            if (_area.SelectedIndex <= 1)
            {
                bool[] bits;
                bool ok;
                if (_area.SelectedIndex == 0) ok = slave.TryReadCoils(0, 64, out bits);
                else ok = slave.TryReadDiscreteInputs(0, 64, out bits);
                if (ok)
                {
                    for (int i = 0; i < bits.Length; i++)
                    {
                        string value = "0";
                        if (bits[i]) value = "1";
                        text.Append("[" + i.ToString("D2") + "]=" + value + "  ");
                        if ((i + 1) % 8 == 0) text.AppendLine();
                    }
                }
            }
            else
            {
                ushort[] words;
                bool ok;
                if (_area.SelectedIndex == 2) ok = slave.TryReadInputRegisters(0, 64, out words);
                else ok = slave.TryReadHoldingRegisters(0, 64, out words);
                if (ok)
                {
                    for (int i = 0; i < words.Length; i++)
                    {
                        text.Append("[" + i.ToString("D2") + "]=" + words[i].ToString("D5") +
                            " (0x" + words[i].ToString("X4") + ")  ");
                        if ((i + 1) % 4 == 0) text.AppendLine();
                    }
                }
            }
            _dump.Text = text.ToString();
        }

        private void AppendLog(string message)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _log.Text += "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message + Environment.NewLine;
                _log.CaretIndex = (_log.Text ?? "").Length;
            });
        }
    }
}
