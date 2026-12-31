using System;
using System.Collections.Generic;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NWPLC.PlcLib.Keyence;
using NWPLC.PlcLibServer.Idec;
using NWPLC.PlcLibServer.Keyence;
using NWPLC.PlcLibServer.Mitsubishi;
using NWPLC.DemoShared;
using NWPLC.PlcLibServer.Modbus;
using NWPLC.PlcLibServer.Omron;

namespace NWPLC.DemoAvalonia.Controls
{
    /// <summary>
    /// Avalonia equivalent of UserControlPlcServerSession for Multi-Slave Modbus TCP, Mitsubishi MC 3E, and IDEC TCP servers.
    /// </summary>
    public class PlcServerSessionView : UserControl
    {
        public const string ModbusServerKey = "Modbus TCP Server";
        public const string HaiwellServerKey = "Haiwell TCP Server";
        public const string OmronServerKey = "Omron FINS Tcp Server";
        public const string MitsubishiServerKey = "Mitsubishi FX5U Ethernet Server";
        public const string IdecServerKey = "IDEC Tcp Server";
        public const string M221ServerKey = M221DeviceImage.ProtocolKey;
        public const string KeyenceServerKey = "Keyence KV TCP Server";

        private readonly string _serverKey;
        private NWModbusTCPServer? _modbusServer;
        private NWHaiwellTCPServer? _haiwellServer;
        private NWOmronFinsTcpServer? _omronServer;
        private NWMitsubishiFX5UEthernetServer? _mitsubishiServer;
        private NWIdecTcpServer? _idecServer;
        private NWSchneiderM221ServerTcp? _m221Server;
        private NWKeyenceKVTCPServer? _keyenceServer;

        private TextBox? _txtSlaveCount;
        private CheckBox? _chkUdp;
        private TextBlock? _lblBannerInfo;
        private ComboBox? _cmbSlaveId;
        private CheckBox? _chkSlaveOnline;

        private readonly Dictionary<string, ushort> _wordSeeds = new Dictionary<string, ushort>();
        private readonly Dictionary<string, bool> _bitSeeds = new Dictionary<string, bool>();

        private TextBox _txtIp = null!;
        private TextBox _txtPort = null!;
        private Button _btnStart = null!;
        private Button _btnStop = null!;
        private TextBlock _lblState = null!;
        private ComboBox _cmbDevice = null!;
        private TextBox _txtIndex = null!;
        private TextBox _txtValue = null!;
        private TextBox _txtDump = null!;
        private TextBox _txtLog = null!;

        public PlcServerSessionView(string serverKey)
        {
            _serverKey = serverKey;
            InitializeLayout();
            PopulateDeviceSelector();
            CreateServerInstance((_txtIp.Text ?? "0.0.0.0").Trim(), ParsePortOrDefault(_txtPort.Text ?? ""));
            RefreshStateLabel();
            RefreshDump();
        }

        public static bool IsServerKey(string protocolKey)
        {
            if (protocolKey == ModbusServerKey || protocolKey == HaiwellServerKey || protocolKey == OmronServerKey || protocolKey == MitsubishiServerKey || protocolKey == IdecServerKey || protocolKey == KeyenceServerKey || protocolKey == M221ServerKey)
            {
                return true;
            }
            return false;
        }

        public bool IsServerRunning
        {
            get
            {
                if (_modbusServer != null)
                {
                    return _modbusServer.IsRunning;
                }
                if (_haiwellServer != null)
                {
                    return _haiwellServer.IsRunning;
                }
                if (_omronServer != null)
                {
                    return _omronServer.IsRunning;
                }
                if (_mitsubishiServer != null)
                {
                    return _mitsubishiServer.IsRunning;
                }
                if (_idecServer != null)
                {
                    return _idecServer.IsRunning;
                }
                if (_m221Server != null)
                {
                    return _m221Server.IsRunning;
                }
                if (_keyenceServer != null)
                {
                    return _keyenceServer.IsRunning;
                }
                return false;
            }
        }

        public void CloseSession()
        {
            try
            {
                if (_modbusServer != null)
                {
                    _modbusServer.Stop();
                    _modbusServer.Dispose();
                    _modbusServer = null;
                }
                if (_haiwellServer != null)
                {
                    _haiwellServer.Stop();
                    _haiwellServer.Dispose();
                    _haiwellServer = null;
                }
                if (_omronServer != null)
                {
                    _omronServer.Stop();
                    _omronServer.Dispose();
                    _omronServer = null;
                }
                if (_mitsubishiServer != null)
                {
                    _mitsubishiServer.Stop();
                    _mitsubishiServer.Dispose();
                    _mitsubishiServer = null;
                }
                if (_idecServer != null)
                {
                    _idecServer.Stop();
                    _idecServer.Dispose();
                    _idecServer = null;
                }
                if (_m221Server != null)
                {
                    _m221Server.Stop();
                    _m221Server.Dispose();
                    _m221Server = null;
                }
                if (_keyenceServer != null)
                {
                    _keyenceServer.Stop();
                    _keyenceServer.Dispose();
                    _keyenceServer = null;
                }
            }
            catch
            {
            }
        }

        private void InitializeLayout()
        {
            Background = new SolidColorBrush(Color.FromRgb(245, 246, 250));

            DockPanel root = new DockPanel();

            // 1. Top Navy Banner
            Border banner = new Border
            {
                Height = 32,
                Background = new SolidColorBrush(Color.FromRgb(46, 77, 123)),
                Padding = new Thickness(8, 0, 8, 0)
            };
            StackPanel bannerRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            Border badge = new Border
            {
                Width = 36,
                Height = 24,
                Background = Brushes.White,
                CornerRadius = new CornerRadius(2),
                Child = new TextBlock
                {
                    Text = "SRV",
                    FontSize = 10,
                    FontWeight = FontWeight.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(46, 77, 123)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            bannerRow.Children.Add(badge);
            _lblBannerInfo = new TextBlock
            {
                Text = "Server Mode (PlcLibServer): " + _serverKey,
                Foreground = Brushes.White,
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            bannerRow.Children.Add(_lblBannerInfo);
            banner.Child = bannerRow;
            DockPanel.SetDock(banner, Dock.Top);
            root.Children.Add(banner);

            // 2. Listener Config Panel
            string defaultPort = "5007";
            if (_serverKey == M221ServerKey || _serverKey == ModbusServerKey || _serverKey == HaiwellServerKey)
            {
                defaultPort = "502";
            }
            else if (_serverKey == OmronServerKey)
            {
                defaultPort = "9600";
            }
            else if (_serverKey == IdecServerKey)
            {
                defaultPort = "2101";
            }
            else if (_serverKey == KeyenceServerKey)
            {
                defaultPort = "8501";
            }

            Border connPanel = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 10, 12, 10)
            };
            StackPanel connRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            connRow.Children.Add(new TextBlock { Text = "Bind IP:", VerticalAlignment = VerticalAlignment.Center, FontSize = 12 });
            _txtIp = new TextBox { Text = "0.0.0.0", Width = 120, Height = 27, FontSize = 12, Padding = new Thickness(6, 3, 6, 3) };
            connRow.Children.Add(_txtIp);

            connRow.Children.Add(new TextBlock { Text = "Port:", VerticalAlignment = VerticalAlignment.Center, FontSize = 12 });
            _txtPort = new TextBox { Text = defaultPort, Width = 68, Height = 27, FontSize = 12, Padding = new Thickness(6, 3, 6, 3) };
            connRow.Children.Add(_txtPort);

            if (_serverKey == MitsubishiServerKey)
            {
                _chkUdp = new CheckBox
                {
                    Content = "UDP (MC 3E/UDP)",
                    IsChecked = false,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontSize = 12
                };
                connRow.Children.Add(_chkUdp);
            }

            if (_serverKey == ModbusServerKey || _serverKey == HaiwellServerKey)
            {
                connRow.Children.Add(new TextBlock { Text = "Slaves (1..247):", VerticalAlignment = VerticalAlignment.Center, FontSize = 12 });
                _txtSlaveCount = new TextBox { Text = "5", Width = 48, Height = 27, FontSize = 12, Padding = new Thickness(6, 3, 6, 3) };
                connRow.Children.Add(_txtSlaveCount);
            }

            _btnStart = new Button { Content = "Start Server", Width = 104, Height = 28, HorizontalContentAlignment = HorizontalAlignment.Center };
            _btnStart.Click += BtnStart_Click;
            _btnStop = new Button { Content = "Stop Server", Width = 104, Height = 28, IsEnabled = false, HorizontalContentAlignment = HorizontalAlignment.Center };
            _btnStop.Click += BtnStop_Click;

            _lblState = new TextBlock
            {
                Text = "Status: Stopped",
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.Firebrick,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };

            connRow.Children.Add(_btnStart);
            connRow.Children.Add(_btnStop);
            connRow.Children.Add(_lblState);
            connPanel.Child = connRow;
            DockPanel.SetDock(connPanel, Dock.Top);
            root.Children.Add(connPanel);

            // 3. Main Split (Left Device Image | Right Request Log)
            Grid mainGrid = new Grid { Margin = new Thickness(6) };
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition(50, GridUnitType.Star));
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition(50, GridUnitType.Star));

            // Left: Device Image Seed & Dump
            Border leftCard = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Background = Brushes.White,
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 4, 0)
            };
            DockPanel leftDock = new DockPanel();
            TextBlock leftTitle = new TextBlock
            {
                Text = "Device Image (Seed / Inspect 64 Points)",
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(46, 77, 123)),
                Margin = new Thickness(0, 0, 0, 8)
            };
            DockPanel.SetDock(leftTitle, Dock.Top);
            leftDock.Children.Add(leftTitle);

            StackPanel seedRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 0, 8) };
            _cmbDevice = new ComboBox { Width = 110, FontSize = 12 };
            _cmbDevice.SelectionChanged += (s, e) => RefreshDump();
            _txtIndex = new TextBox { Text = "0", Width = 64, Height = 27, FontSize = 12, Padding = new Thickness(5, 3, 5, 3) };
            _txtValue = new TextBox { Text = "1234", Width = 80, Height = 27, FontSize = 12, Padding = new Thickness(5, 3, 5, 3) };
            Button btnSet = new Button { Content = "Set", Width = 58, Height = 27, HorizontalContentAlignment = HorizontalAlignment.Center };
            btnSet.Click += BtnSet_Click;
            Button btnGet = new Button { Content = "Get", Width = 58, Height = 27, HorizontalContentAlignment = HorizontalAlignment.Center };
            btnGet.Click += (s, e) =>
            {
                if (_m221Server != null)
                {
                    AccessM221(false);
                    return;
                }
                RefreshDump();
            };
            if (_serverKey == M221ServerKey)
            {
                _txtValue.Text = "0";
            }

            seedRow.Children.Add(new TextBlock { Text = "Dev:", VerticalAlignment = VerticalAlignment.Center });
            seedRow.Children.Add(_cmbDevice);
            seedRow.Children.Add(new TextBlock { Text = "Idx:", VerticalAlignment = VerticalAlignment.Center });
            seedRow.Children.Add(_txtIndex);
            seedRow.Children.Add(new TextBlock { Text = "Val:", VerticalAlignment = VerticalAlignment.Center });
            seedRow.Children.Add(_txtValue);
            seedRow.Children.Add(btnSet);
            seedRow.Children.Add(btnGet);

            DockPanel.SetDock(seedRow, Dock.Top);
            leftDock.Children.Add(seedRow);

            if (_serverKey == ModbusServerKey || _serverKey == HaiwellServerKey)
            {
                StackPanel slaveRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 8) };
                slaveRow.Children.Add(new TextBlock { Text = "Slave ID:", VerticalAlignment = VerticalAlignment.Center, FontSize = 12 });
                _cmbSlaveId = new ComboBox { Width = 72, FontSize = 12 };
                _cmbSlaveId.SelectionChanged += (s, e) =>
                {
                    SyncModbusSlaveOnlineCheckbox();
                    RefreshDump();
                };
                slaveRow.Children.Add(_cmbSlaveId);

                _chkSlaveOnline = new CheckBox { Content = "Slave Online", IsChecked = true, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
                _chkSlaveOnline.IsCheckedChanged += (s, e) =>
                {
                    ModbusTCPServer? active = GetActiveModbusServer();
                    if (active != null)
                    {
                        byte sid = GetSelectedModbusSlaveId();
                        active.SetSlaveActive(sid, _chkSlaveOnline.IsChecked == true);
                        RefreshDump();
                    }
                };
                slaveRow.Children.Add(_chkSlaveOnline);

                DockPanel.SetDock(slaveRow, Dock.Top);
                leftDock.Children.Add(slaveRow);
            }

            _txtDump = new TextBox
            {
                AcceptsReturn = true,
                IsReadOnly = true,
                FontFamily = new FontFamily("Consolas, Courier New, monospace"),
                FontSize = 12,
                VerticalContentAlignment = VerticalAlignment.Top
            };
            leftDock.Children.Add(_txtDump);
            leftCard.Child = leftDock;

            // Right: Request Log
            Border rightCard = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Background = Brushes.White,
                Padding = new Thickness(10),
                Margin = new Thickness(4, 0, 0, 0)
            };
            DockPanel rightDock = new DockPanel();
            DockPanel logHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button btnClearLog = new Button { Content = "Clear", Width = 64, Height = 24, FontSize = 11.5, HorizontalContentAlignment = HorizontalAlignment.Center };
            btnClearLog.Click += (s, e) => _txtLog.Text = string.Empty;
            DockPanel.SetDock(btnClearLog, Dock.Right);
            logHeader.Children.Add(btnClearLog);
            logHeader.Children.Add(new TextBlock
            {
                Text = "Accepted Requests Log",
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(46, 77, 123)),
                VerticalAlignment = VerticalAlignment.Center
            });
            DockPanel.SetDock(logHeader, Dock.Top);
            rightDock.Children.Add(logHeader);

            _txtLog = new TextBox
            {
                AcceptsReturn = true,
                IsReadOnly = true,
                FontFamily = new FontFamily("Consolas, Courier New, monospace"),
                FontSize = 12,
                VerticalContentAlignment = VerticalAlignment.Top
            };
            rightDock.Children.Add(_txtLog);
            rightCard.Child = rightDock;

            Grid.SetColumn(leftCard, 0);
            Grid.SetColumn(rightCard, 1);
            mainGrid.Children.Add(leftCard);
            mainGrid.Children.Add(rightCard);

            Border howTo = ServerHowToPanel.Create(_serverKey);
            DockPanel.SetDock(howTo, Dock.Bottom);
            root.Children.Add(howTo);
            root.Children.Add(mainGrid);
            Content = root;
        }

        private void PopulateDeviceSelector()
        {
            if (_serverKey == ModbusServerKey)
            {
                _cmbDevice.ItemsSource = new[] { "4x Holding", "3x Input", "0x Coil", "1x Discrete" };
            }
            else if (_serverKey == HaiwellServerKey)
            {
                _cmbDevice.ItemsSource = new[] { "X", "Y", "M", "T", "C", "SM", "S", "CR", "AI", "AQ", "V", "TV", "CV", "SV" };
            }
            else if (_serverKey == OmronServerKey)
            {
                _cmbDevice.ItemsSource = new[] { "DM", "CIO", "WR", "HR", "AR", "TIM", "CNT" };
            }
            else if (_serverKey == MitsubishiServerKey)
            {
                _cmbDevice.ItemsSource = new[] { "D", "M", "X", "Y", "W", "R", "L" };
            }
            else if (_serverKey == M221ServerKey)
            {
                _cmbDevice.ItemsSource = M221DeviceImage.Devices;
            }
            else if (_serverKey == KeyenceServerKey)
            {
                _cmbDevice.ItemsSource = Enum.GetNames(typeof(KeyenceDeviceType));
            }
            else
            {
                _cmbDevice.ItemsSource = new[] { "D", "M", "X", "Y", "R", "T (contact)", "T (value)", "C (contact)", "C (value)" };
            }
            _cmbDevice.SelectedIndex = 0;
        }

        private int ParsePortOrDefault(string text)
        {
            int port;
            if (int.TryParse(text.Trim(), out port) && port >= 1 && port <= 65535)
            {
                return port;
            }
            if (_serverKey == M221ServerKey || _serverKey == ModbusServerKey || _serverKey == HaiwellServerKey)
            {
                return 502;
            }
            if (_serverKey == OmronServerKey)
            {
                return 9600;
            }
            if (_serverKey == IdecServerKey)
            {
                return 2101;
            }
            if (_serverKey == KeyenceServerKey)
            {
                return 8501;
            }
            return 5007;
        }

        private int ParseSlaveCountOrDefault()
        {
            if (_txtSlaveCount != null)
            {
                int cnt;
                if (int.TryParse((_txtSlaveCount.Text ?? "5").Trim(), out cnt) && cnt >= 1 && cnt <= 247)
                {
                    return cnt;
                }
            }
            return 5;
        }

        private byte GetSelectedModbusSlaveId()
        {
            if (_cmbSlaveId != null && _cmbSlaveId.SelectedItem != null)
            {
                byte id;
                if (byte.TryParse(_cmbSlaveId.SelectedItem.ToString(), out id))
                {
                    return id;
                }
            }
            return 1;
        }

        private ModbusTCPServer? GetActiveModbusServer()
        {
            if (_modbusServer != null)
            {
                return _modbusServer.InnerServer;
            }
            if (_haiwellServer != null)
            {
                return _haiwellServer.InnerServer.InnerServer;
            }
            return null;
        }

        private void RefreshModbusSlaveDropdown()
        {
            ModbusTCPServer? active = GetActiveModbusServer();
            if (_cmbSlaveId == null || active == null)
            {
                return;
            }
            byte prev = GetSelectedModbusSlaveId();
            ModbusSlaveDataStore[] slaves = active.GetAllSlaves();
            List<string> items = new List<string>();
            int selIdx = 0;
            for (int i = 0; i < slaves.Length; i++)
            {
                items.Add(slaves[i].SlaveId.ToString());
                if (slaves[i].SlaveId == prev)
                {
                    selIdx = i;
                }
            }
            _cmbSlaveId.ItemsSource = items;
            if (items.Count > 0)
            {
                _cmbSlaveId.SelectedIndex = selIdx;
            }
            SyncModbusSlaveOnlineCheckbox();
        }

        private void SyncModbusSlaveOnlineCheckbox()
        {
            ModbusTCPServer? active = GetActiveModbusServer();
            if (_chkSlaveOnline == null || active == null)
            {
                return;
            }
            ModbusSlaveDataStore? store = active.GetSlave(GetSelectedModbusSlaveId());
            if (store != null)
            {
                _chkSlaveOnline.IsChecked = store.IsActive;
            }
        }

        private void CreateServerInstance(string ip, int port)
        {
            if (_m221Server != null && _m221Server.IpAddress == ip && _m221Server.Port == port)
            {
                return;
            }
            CloseSession();

            if (_serverKey == ModbusServerKey)
            {
                int slaveCount = ParseSlaveCountOrDefault();
                NWModbusTCPServer server = new NWModbusTCPServer(ip, port, slaveCount);
                server.RequestReceived += (s, req) =>
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        string st = "OK";
                        if (!req.IsAccepted) st = "EX=0x" + req.ExceptionCode.ToString("X2");
                        AppendLog("Modbus [" + req.RemoteEndPoint + "] Slave=" + req.SlaveId + " FC=0x" + req.FunctionCode.ToString("X2") + " Addr=" + req.StartAddress + " Qty=" + req.Quantity + " -> " + st);
                        RefreshDump();
                    });
                };
                server.ClientConnected += (s, c) => Dispatcher.UIThread.Post(() => AppendLog("[CLIENT CONNECTED] " + c.ClientId));
                server.ClientDisconnected += (s, c) => Dispatcher.UIThread.Post(() => AppendLog("[CLIENT DISCONNECTED] " + c.ClientId));
                _modbusServer = server;
                RefreshModbusSlaveDropdown();
            }
            else if (_serverKey == HaiwellServerKey)
            {
                int slaveCount = ParseSlaveCountOrDefault();
                NWHaiwellTCPServer server = new NWHaiwellTCPServer(ip, port, slaveCount);
                server.RequestReceived += (s, req) =>
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        string st = "OK";
                        if (!req.IsAccepted)
                        {
                            st = "EX=0x" + req.ExceptionCode.ToString("X2");
                        }
                        AppendLog("Haiwell [" + req.RemoteEndPoint + "] Slave=" + req.SlaveId + " FC=0x" + req.FunctionCode.ToString("X2") + " Addr=" + req.StartAddress + " Qty=" + req.Quantity + " -> " + st);
                        RefreshDump();
                    });
                };
                server.ClientConnected += (s, c) => Dispatcher.UIThread.Post(() => AppendLog("[CLIENT CONNECTED] " + c.ClientId));
                server.ClientDisconnected += (s, c) => Dispatcher.UIThread.Post(() => AppendLog("[CLIENT DISCONNECTED] " + c.ClientId));
                _haiwellServer = server;
                RefreshModbusSlaveDropdown();
            }
            else if (_serverKey == OmronServerKey)
            {
                NWOmronFinsTcpServer server = new NWOmronFinsTcpServer(ip, port);
                server.RequestReceived += (s, req) =>
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        AppendLog(req.ToString());
                        RefreshDump();
                    });
                };
                server.ClientConnected += (ep) => Dispatcher.UIThread.Post(() => AppendLog("[CLIENT CONNECTED] " + ep));
                server.ClientDisconnected += (ep) => Dispatcher.UIThread.Post(() => AppendLog("[CLIENT DISCONNECTED] " + ep));
                _omronServer = server;
            }
            else if (_serverKey == MitsubishiServerKey)
            {
                NWMitsubishiFX5UEthernetServer server = new NWMitsubishiFX5UEthernetServer(ip, port);
                server.IsUDP = _chkUdp != null && _chkUdp.IsChecked == true;
                server.RequestReceived += (s, req) =>
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        AppendLog("MC 3E " + req.Command + " dev=0x" + req.DeviceCode.ToString("X2") + " addr=" + req.DeviceNumber + " pts=" + req.Points);
                        RefreshDump();
                    });
                };
                _mitsubishiServer = server;
                ReplaySeeds();
            }
            else if (_serverKey == M221ServerKey)
            {
                var server = new NWSchneiderM221ServerTcp(ip, port);
                server.RequestReceived += (s, req) => Dispatcher.UIThread.Post(() =>
                {
                    AppendLog("M221 [" + req.RemoteEndPoint + "] FC=0x" + req.FunctionCode.ToString("X2") +
                              " Addr=" + req.StartAddress + " Qty=" + req.Quantity + " EX=0x" + req.ExceptionCode.ToString("X2"));
                    RefreshDump();
                });
                server.ClientConnected += (s, c) => Dispatcher.UIThread.Post(() => AppendLog("[CLIENT CONNECTED] " + c.ClientId));
                server.ClientDisconnected += (s, c) => Dispatcher.UIThread.Post(() => AppendLog("[CLIENT DISCONNECTED] " + c.ClientId));
                M221DeviceImage.ReplaySeeds(server, _bitSeeds, _wordSeeds);
                _m221Server = server;
            }
            else if (_serverKey == KeyenceServerKey)
            {
                NWKeyenceKVTCPServer server = new NWKeyenceKVTCPServer(ip, port);
                server.RequestReceived += (s, req) => Dispatcher.UIThread.Post(() =>
                {
                    AppendLog(req.ToString());
                    RefreshDump();
                });
                server.ClientConnected += ep => Dispatcher.UIThread.Post(() => AppendLog("[CLIENT CONNECTED] " + ep));
                server.ClientDisconnected += ep => Dispatcher.UIThread.Post(() => AppendLog("[CLIENT DISCONNECTED] " + ep));
                _keyenceServer = server;
                ReplaySeeds();
            }
            else
            {
                NWIdecTcpServer server = new NWIdecTcpServer(ip, port);
                server.RequestReceived += (s, req) =>
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        AppendLog("IDEC " + req.Transport + " " + req.Area + " start=" + req.StartIndex + " cnt=" + req.Count);
                        RefreshDump();
                    });
                };
                _idecServer = server;
                ReplaySeeds();
            }
        }

        private async void BtnStart_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            string ip = (_txtIp.Text ?? "0.0.0.0").Trim();
            int port = ParsePortOrDefault(_txtPort.Text ?? "");
            CreateServerInstance(ip, port);

            PlcResult res = PlcResult.Fail("Server not created.");
            if (_modbusServer != null)
            {
                res = _modbusServer.Start();
            }
            else if (_haiwellServer != null)
            {
                res = _haiwellServer.Start();
            }
            else if (_omronServer != null)
            {
                res = _omronServer.Start();
            }
            else if (_mitsubishiServer != null)
            {
                res = _mitsubishiServer.Start();
            }
            else if (_idecServer != null)
            {
                res = _idecServer.Start();
            }
            else if (_m221Server != null)
            {
                res = _m221Server.Start();
            }
            else if (_keyenceServer != null)
            {
                res = _keyenceServer.Start();
            }

            RefreshStateLabel();
            if (res.IsSuccess)
            {
                AppendLog("Server started on " + ip + ":" + port);
                if (_serverKey == MitsubishiServerKey)
                {
                    AppendLog("Transport: MC 3E over " + (_mitsubishiServer != null && _mitsubishiServer.IsUDP ? "UDP" : "TCP"));
                }
            }
            else
            {
                AppendLog("Start failed: " + res.ErrorMessage);
                await DialogHelper.ShowMessageAsync(this, "Server Start Failed", res.ErrorMessage ?? "Unknown error", isError: true);
            }
        }

        private void BtnStop_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (_modbusServer != null)
            {
                _modbusServer.Stop();
            }
            if (_omronServer != null)
            {
                _omronServer.Stop();
            }
            if (_haiwellServer != null)
            {
                _haiwellServer.Stop();
            }
            if (_mitsubishiServer != null)
            {
                _mitsubishiServer.Stop();
            }
            if (_idecServer != null)
            {
                _idecServer.Stop();
            }
            if (_m221Server != null)
            {
                _m221Server.Stop();
            }
            if (_keyenceServer != null)
            {
                _keyenceServer.Stop();
            }
            RefreshStateLabel();
            AppendLog("Server stopped.");
        }

        private void BtnSet_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (_m221Server != null)
            {
                AccessM221(true);
                return;
            }

            string devName = _cmbDevice.SelectedItem?.ToString() ?? "D";
            int idx = 0;
            int.TryParse((_txtIndex.Text ?? "0").Trim(), out idx);
            string valText = (_txtValue.Text ?? "0").Trim();
            string seedKey = devName + ":" + idx;

            if (_modbusServer != null && idx >= 0 && idx <= 65535)
            {
                byte sid = GetSelectedModbusSlaveId();
                ushort addr = (ushort)idx;
                if (devName.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    bool b = valText == "1" || valText.Equals("true", StringComparison.OrdinalIgnoreCase);
                    _modbusServer.WriteCoil(sid, addr, b);
                }
                else if (devName.StartsWith("1x", StringComparison.OrdinalIgnoreCase))
                {
                    bool b = valText == "1" || valText.Equals("true", StringComparison.OrdinalIgnoreCase);
                    _modbusServer.WriteDiscreteInput(sid, addr, b);
                }
                else if (devName.StartsWith("3x", StringComparison.OrdinalIgnoreCase))
                {
                    ushort w = 0;
                    ushort.TryParse(valText, out w);
                    _modbusServer.WriteInputRegister(sid, addr, w);
                }
                else
                {
                    ushort w = 0;
                    ushort.TryParse(valText, out w);
                    _modbusServer.WriteHoldingRegister(sid, addr, w);
                }
            }
            else if (_haiwellServer != null && idx >= 0)
            {
                byte sid = GetSelectedModbusSlaveId();
                string addr = devName + idx;
                if (IsHaiwellBitDevice(devName))
                {
                    bool b = valText == "1" || valText.Equals("true", StringComparison.OrdinalIgnoreCase);
                    _haiwellServer.InnerServer.WriteBool(addr, b, sid);
                }
                else
                {
                    ushort w = 0;
                    ushort.TryParse(valText, out w);
                    _haiwellServer.InnerServer.WriteWords(addr, new ushort[] { w }, sid);
                }
            }
            else if (_omronServer != null && idx >= 0)
            {
                OmronFinsServerArea area = MapOmronArea(devName);
                ushort w = 0;
                ushort.TryParse(valText, out w);
                _omronServer.Devices.TryWriteWords(area, idx, new[] { w });
            }
            else if (_mitsubishiServer != null)
            {
                MitsubishiMcDeviceInfo? info;
                if (MitsubishiMcDeviceCatalog.TryGetByName(devName, out info) && info != null)
                {
                    if (info.IsBitDevice)
                    {
                        bool b = valText == "1" || valText.Equals("true", StringComparison.OrdinalIgnoreCase);
                        _mitsubishiServer.Devices.TryWriteBits(info.Code, idx, new[] { b });
                        _bitSeeds[seedKey] = b;
                    }
                    else
                    {
                        ushort w = 0;
                        ushort.TryParse(valText, out w);
                        _mitsubishiServer.Devices.TryWriteWords(info.Code, idx, new[] { w });
                        _wordSeeds[seedKey] = w;
                    }
                }
            }
            else if (_keyenceServer != null)
            {
                KeyenceAddress address;
                try
                {
                    address = KeyenceAddress.Parse(devName + (_txtIndex.Text ?? "0").Trim());
                }
                catch
                {
                    AppendLog("Invalid Keyence device index.");
                    return;
                }
                idx = address.DeviceIndex;
                seedKey = devName + ":" + idx;
                if (KeyenceKvServerMemory.IsBitDevice(address.DeviceType))
                {
                    if (valText != "0" && valText != "1")
                    {
                        AppendLog("Keyence bit value must be 0 or 1.");
                        return;
                    }
                    bool bit = valText == "1";
                    if (!_keyenceServer.Devices.TryWriteBits(address.DeviceType, idx, new[] { bit }))
                    {
                        AppendLog("Keyence bit address is out of range.");
                        return;
                    }
                    _bitSeeds[seedKey] = bit;
                }
                else
                {
                    if (!ushort.TryParse(valText, out ushort word) ||
                        !_keyenceServer.Devices.TryWriteWords(address.DeviceType, idx, new[] { word }))
                    {
                        AppendLog("Keyence word value or address is invalid.");
                        return;
                    }
                    _wordSeeds[seedKey] = word;
                }
            }
            else if (_idecServer != null)
            {
                IdecServerArea area = MapIdecArea(devName, out bool isBit);
                if (isBit)
                {
                    bool b = valText == "1" || valText.Equals("true", StringComparison.OrdinalIgnoreCase);
                    _idecServer.Devices.TryWriteBits(area, idx, new[] { b });
                    _bitSeeds[seedKey] = b;
                }
                else
                {
                    ushort w = 0;
                    ushort.TryParse(valText, out w);
                    _idecServer.Devices.TryWriteWords(area, idx, new[] { w });
                    _wordSeeds[seedKey] = w;
                }
            }

            RefreshDump();
        }

        private void ReplaySeeds()
        {
            foreach (KeyValuePair<string, ushort> kv in _wordSeeds)
            {
                string[] parts = kv.Key.Split(':');
                int idx = int.Parse(parts[1]);
                if (_mitsubishiServer != null)
                {
                    MitsubishiMcDeviceInfo? info;
                    if (MitsubishiMcDeviceCatalog.TryGetByName(parts[0], out info) && info != null && !info.IsBitDevice)
                    {
                        _mitsubishiServer.Devices.TryWriteWords(info.Code, idx, new[] { kv.Value });
                    }
                }
                else if (_idecServer != null)
                {
                    IdecServerArea area = MapIdecArea(parts[0], out bool isBit);
                    if (!isBit)
                    {
                        _idecServer.Devices.TryWriteWords(area, idx, new[] { kv.Value });
                    }
                }
                else if (_keyenceServer != null && Enum.TryParse(parts[0], out KeyenceDeviceType keyenceDevice))
                {
                    _keyenceServer.Devices.TryWriteWords(keyenceDevice, idx, new[] { kv.Value });
                }
            }

            foreach (KeyValuePair<string, bool> kv in _bitSeeds)
            {
                string[] parts = kv.Key.Split(':');
                int idx = int.Parse(parts[1]);
                if (_mitsubishiServer != null)
                {
                    MitsubishiMcDeviceInfo? info;
                    if (MitsubishiMcDeviceCatalog.TryGetByName(parts[0], out info) && info != null && info.IsBitDevice)
                    {
                        _mitsubishiServer.Devices.TryWriteBits(info.Code, idx, new[] { kv.Value });
                    }
                }
                else if (_idecServer != null)
                {
                    IdecServerArea area = MapIdecArea(parts[0], out bool isBit);
                    if (isBit)
                    {
                        _idecServer.Devices.TryWriteBits(area, idx, new[] { kv.Value });
                    }
                }
                else if (_keyenceServer != null && Enum.TryParse(parts[0], out KeyenceDeviceType keyenceDevice))
                {
                    _keyenceServer.Devices.TryWriteBits(keyenceDevice, idx, new[] { kv.Value });
                }
            }
        }

        private void AccessM221(bool write)
        {
            var server = _m221Server;
            if (server == null) return;
            string device = _cmbDevice.SelectedItem?.ToString() ?? "I";
            if (!M221DeviceImage.TryParse(device, _txtIndex.Text, out var point))
            {
                AppendLog("Enter a valid M221 address such as I0.0, Q0.0, M0 or MW0.");
                return;
            }

            _txtIndex.Text = point.IndexText;
            _cmbDevice.SelectedItem = point.Device;
            if (write)
            {
                var result = point.Set(server, _txtValue.Text ?? "", _bitSeeds, _wordSeeds);
                if (!result.IsSuccess)
                {
                    AppendLog(result.ErrorMessage);
                    return;
                }
            }
            _txtDump.Text = point.Dump(server, out string value);
            if (!write && value.Length > 0)
            {
                _txtValue.Text = value;
            }
        }

        private void RefreshDump()
        {
            if (_m221Server != null)
            {
                string device = _cmbDevice.SelectedItem?.ToString() ?? "I";
                if (M221DeviceImage.TryParse(device, _txtIndex.Text, out var point))
                {
                    _txtDump.Text = point.Dump(_m221Server, out _);
                }
                else
                {
                    _txtDump.Text = "Invalid M221 address.";
                }
                return;
            }
            string devName = _cmbDevice.SelectedItem?.ToString() ?? "D";
            int start = 0;
            int.TryParse((_txtIndex.Text ?? "0").Trim(), out start);
            if (start < 0)
            {
                start = 0;
            }

            StringBuilder sb = new StringBuilder();
            if (_modbusServer != null)
            {
                byte sid = GetSelectedModbusSlaveId();
                ModbusSlaveDataStore? store = _modbusServer.GetSlave(sid);
                if (store != null)
                {
                    string st = "ONLINE";
                    if (!store.IsActive) st = "OFFLINE";
                    sb.AppendLine("=== Slave ID: " + sid + " (" + st + ") - " + devName + " (0-based " + start + ".." + (start + 63) + ") ===");
                    if (devName.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || devName.StartsWith("1x", StringComparison.OrdinalIgnoreCase))
                    {
                        bool[] bits;
                        bool ok;
                        if (devName.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                        {
                            ok = store.TryReadCoils((ushort)start, 64, out bits);
                        }
                        else
                        {
                            ok = store.TryReadDiscreteInputs((ushort)start, 64, out bits);
                        }
                        if (ok)
                        {
                            for (int i = 0; i < bits.Length; i++)
                            {
                                string bc = "0";
                                if (bits[i]) bc = "1";
                                sb.Append("[" + (start + i).ToString("D2") + "]=" + bc + "  ");
                                if ((i + 1) % 8 == 0) sb.AppendLine();
                            }
                        }
                    }
                    else
                    {
                        ushort[] words;
                        bool ok;
                        if (devName.StartsWith("3x", StringComparison.OrdinalIgnoreCase))
                        {
                            ok = store.TryReadInputRegisters((ushort)start, 64, out words);
                        }
                        else
                        {
                            ok = store.TryReadHoldingRegisters((ushort)start, 64, out words);
                        }
                        if (ok)
                        {
                            for (int i = 0; i < words.Length; i++)
                            {
                                sb.Append("[" + (start + i).ToString("D2") + "]=" + words[i].ToString().PadLeft(5) + "  ");
                                if ((i + 1) % 4 == 0) sb.AppendLine();
                            }
                        }
                    }
                }
            }
            else if (_haiwellServer != null)
            {
                byte sid = GetSelectedModbusSlaveId();
                ModbusSlaveDataStore? store = _haiwellServer.GetSlave(sid);
                if (store != null)
                {
                    string st = "ONLINE";
                    if (!store.IsActive)
                    {
                        st = "OFFLINE";
                    }
                    sb.AppendLine("=== Haiwell TCP Slave ID: " + sid + " (" + st + ") - " + devName + start + ".." + devName + (start + 63) + " (Official Haiwell Modbus Map) ===");
                    if (IsHaiwellBitDevice(devName))
                    {
                        PlcResult<bool[]> res = _haiwellServer.InnerServer.ReadBool(devName + start, 64, sid);
                        if (res.IsSuccess && res.Data != null)
                        {
                            for (int i = 0; i < res.Data.Length; i++)
                            {
                                string bc = "0";
                                if (res.Data[i])
                                {
                                    bc = "1";
                                }
                                sb.Append(devName + (start + i).ToString("D2") + "=" + bc + "  ");
                                if ((i + 1) % 8 == 0)
                                {
                                    sb.AppendLine();
                                }
                            }
                        }
                    }
                    else
                    {
                        PlcResult<ushort[]> res = _haiwellServer.InnerServer.ReadWords(devName + start, 64, sid);
                        if (res.IsSuccess && res.Data != null)
                        {
                            for (int i = 0; i < res.Data.Length; i++)
                            {
                                sb.Append(devName + (start + i).ToString("D2") + "=" + res.Data[i].ToString().PadLeft(5) + "  ");
                                if ((i + 1) % 4 == 0)
                                {
                                    sb.AppendLine();
                                }
                            }
                        }
                    }
                }
            }
            else if (_omronServer != null)
            {
                OmronFinsServerArea area = MapOmronArea(devName);
                ushort[] words;
                if (_omronServer.Devices.TryReadWords(area, start, 64, out words))
                {
                    sb.AppendLine("=== Omron FINS Server - " + devName + " (" + start + ".." + (start + 63) + ") ===");
                    for (int i = 0; i < words.Length; i++)
                    {
                        sb.Append(devName + (start + i) + "=" + words[i].ToString().PadLeft(5) + "  ");
                        if ((i + 1) % 4 == 0) sb.AppendLine();
                    }
                }
            }
            else if (_mitsubishiServer != null)
            {
                MitsubishiMcDeviceInfo? info;
                if (MitsubishiMcDeviceCatalog.TryGetByName(devName, out info) && info != null)
                {
                    if (info.IsBitDevice)
                    {
                        bool[] bits;
                        if (_mitsubishiServer.Devices.TryReadBits(info.Code, start, 64, out bits))
                        {
                            for (int i = 0; i < bits.Length; i++)
                            {
                                string bitText = "0";
                                if (bits[i])
                                {
                                    bitText = "1";
                                }
                                sb.Append(devName + (start + i) + "=" + bitText + "  ");
                                if ((i + 1) % 8 == 0) sb.AppendLine();
                            }
                        }
                    }
                    else
                    {
                        ushort[] words;
                        if (_mitsubishiServer.Devices.TryReadWords(info.Code, start, 64, out words))
                        {
                            for (int i = 0; i < words.Length; i++)
                            {
                                sb.Append(devName + (start + i) + "=" + words[i].ToString().PadLeft(5) + "  ");
                                if ((i + 1) % 4 == 0) sb.AppendLine();
                            }
                        }
                    }
                }
            }
            else if (_keyenceServer != null)
            {
                KeyenceAddress address;
                try
                {
                    address = KeyenceAddress.Parse(devName + (_txtIndex.Text ?? "0").Trim());
                }
                catch
                {
                    _txtDump.Text = "Invalid Keyence device index.";
                    return;
                }

                start = address.DeviceIndex;
                bool isBitDevice = KeyenceKvServerMemory.IsBitDevice(address.DeviceType);
                sb.AppendLine("=== Keyence KV TCP Server - " + devName + " ===");
                if (isBitDevice)
                {
                    bool[] bits = Array.Empty<bool>();
                    for (int count = 64; count > 0; count--)
                    {
                        if (_keyenceServer.Devices.TryReadBits(address.DeviceType, start, count, out bits)) break;
                    }
                    if (KeyenceKvServerMemory.TryGetBitOffset(address.DeviceType, start, out int offset))
                    {
                        for (int i = 0; i < bits.Length; i++)
                        {
                            int deviceIndex = KeyenceKvServerMemory.GetBitDeviceIndex(address.DeviceType, offset + i);
                            string indexText = address.DeviceType == KeyenceDeviceType.B || address.DeviceType == KeyenceDeviceType.VB
                                ? deviceIndex.ToString("X") : deviceIndex.ToString();
                            sb.Append(devName).Append(indexText).Append('=').Append(bits[i] ? '1' : '0').Append("  ");
                            if ((i + 1) % 8 == 0) sb.AppendLine();
                        }
                    }
                }
                else
                {
                    ushort[] words = Array.Empty<ushort>();
                    for (int count = 64; count > 0; count--)
                    {
                        if (_keyenceServer.Devices.TryReadWords(address.DeviceType, start, count, out words)) break;
                    }
                    for (int i = 0; i < words.Length; i++)
                    {
                        string indexText = address.DeviceType == KeyenceDeviceType.W
                            ? (start + i).ToString("X") : (start + i).ToString();
                        sb.Append(devName).Append(indexText).Append('=').Append(words[i].ToString("D5")).Append("  ");
                        if ((i + 1) % 4 == 0) sb.AppendLine();
                    }
                }
            }
            else if (_idecServer != null)
            {
                IdecServerArea area = MapIdecArea(devName, out bool isBit);
                if (isBit)
                {
                    bool[] bits;
                    if (_idecServer.Devices.TryReadBits(area, start, 64, out bits))
                    {
                        for (int i = 0; i < bits.Length; i++)
                        {
                            sb.Append(devName + "[" + (start + i) + "]=" + (bits[i] ? "1" : "0") + "  ");
                            if ((i + 1) % 8 == 0) sb.AppendLine();
                        }
                    }
                }
                else
                {
                    ushort[] words;
                    if (_idecServer.Devices.TryReadWords(area, start, 64, out words))
                    {
                        for (int i = 0; i < words.Length; i++)
                        {
                            sb.Append(devName + "[" + (start + i) + "]=" + words[i].ToString().PadLeft(5) + "  ");
                            if ((i + 1) % 4 == 0) sb.AppendLine();
                        }
                    }
                }
            }

            _txtDump.Text = sb.ToString();
        }

        private static bool IsHaiwellBitDevice(string dev)
        {
            if (dev == "X" || dev == "Y" || dev == "M" || dev == "T" || dev == "C" || dev == "SM" || dev == "S")
            {
                return true;
            }
            return false;
        }

        private static OmronFinsServerArea MapOmronArea(string name)
        {
            if (name == "CIO") return OmronFinsServerArea.CIO;
            if (name == "WR") return OmronFinsServerArea.WR;
            if (name == "HR") return OmronFinsServerArea.HR;
            if (name == "AR") return OmronFinsServerArea.AR;
            if (name == "TIM") return OmronFinsServerArea.TIM;
            if (name == "CNT") return OmronFinsServerArea.CNT;
            return OmronFinsServerArea.DM;
        }

        private static IdecServerArea MapIdecArea(string name, out bool isBit)
        {
            if (name == "X") { isBit = true; return IdecServerArea.InputX; }
            if (name == "Y") { isBit = true; return IdecServerArea.OutputY; }
            if (name == "M") { isBit = true; return IdecServerArea.InternalRelayM; }
            if (name == "R") { isBit = true; return IdecServerArea.ShiftRegisterR; }
            if (name == "T (contact)") { isBit = true; return IdecServerArea.TimerContactT; }
            if (name == "T (value)") { isBit = false; return IdecServerArea.TimerWordT; }
            if (name == "C (contact)") { isBit = true; return IdecServerArea.CounterContactC; }
            if (name == "C (value)") { isBit = false; return IdecServerArea.CounterWordC; }
            isBit = false;
            return IdecServerArea.DataRegisterD;
        }

        private void RefreshStateLabel()
        {
            bool running = IsServerRunning;
            _btnStart.IsEnabled = !running;
            _btnStop.IsEnabled = running;
            _txtIp.IsEnabled = !running;
            _txtPort.IsEnabled = !running;
            if (_chkUdp != null)
            {
                _chkUdp.IsEnabled = !running;
            }
            if (_txtSlaveCount != null)
            {
                _txtSlaveCount.IsEnabled = !running;
            }

            if (running)
            {
                _lblState.Text = "Status: Running";
                _lblState.Foreground = Brushes.ForestGreen;
            }
            else
            {
                _lblState.Text = "Status: Stopped";
                _lblState.Foreground = Brushes.Firebrick;
            }

            if (_serverKey == MitsubishiServerKey && _lblBannerInfo != null)
            {
                bool udp = false;
                if (_mitsubishiServer != null)
                {
                    udp = _mitsubishiServer.IsUDP;
                }
                else if (_chkUdp != null)
                {
                    udp = _chkUdp.IsChecked == true;
                }

                string transport = "TCP";
                if (udp)
                {
                    transport = "UDP";
                }

                _lblBannerInfo.Text = "Server Mode (PlcLibServer): " + _serverKey +
                    "  |  MC 3E over " + transport;
            }
        }

        private void AppendLog(string message)
        {
            string line = "[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] " + message + Environment.NewLine;
            string current = _txtLog.Text ?? string.Empty;
            if (current.Length > 32000)
            {
                current = string.Empty;
            }
            _txtLog.Text = current + line;
            _txtLog.CaretIndex = _txtLog.Text.Length;
        }
    }
}
