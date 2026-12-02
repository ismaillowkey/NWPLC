using System;
using System.Collections.Generic;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NWPLC.PlcLibServer.Idec;
using NWPLC.PlcLibServer.Mitsubishi;

namespace NWPLC.DemoAvalonia.Controls
{
    /// <summary>
    /// Avalonia equivalent of UserControlPlcServerSession for Mitsubishi MC 3E and IDEC TCP servers.
    /// </summary>
    public class PlcServerSessionView : UserControl
    {
        public const string MitsubishiServerKey = "Mitsubishi FX5U Ethernet Server";
        public const string IdecServerKey = "IDEC Tcp Server";

        private readonly string _serverKey;
        private NWMitsubishiFX5UEthernetServer? _mitsubishiServer;
        private NWIdecTcpServer? _idecServer;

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
            if (protocolKey == MitsubishiServerKey || protocolKey == IdecServerKey)
            {
                return true;
            }
            return false;
        }

        public bool IsServerRunning
        {
            get
            {
                if (_mitsubishiServer != null)
                {
                    return _mitsubishiServer.IsRunning;
                }
                if (_idecServer != null)
                {
                    return _idecServer.IsRunning;
                }
                return false;
            }
        }

        public void CloseSession()
        {
            try
            {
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
            bannerRow.Children.Add(new TextBlock
            {
                Text = "Server Mode (PlcLibServer): " + _serverKey,
                Foreground = Brushes.White,
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center
            });
            banner.Child = bannerRow;
            DockPanel.SetDock(banner, Dock.Top);
            root.Children.Add(banner);

            // 2. Listener Config Panel
            string defaultPort = "5007";
            if (_serverKey == IdecServerKey)
            {
                defaultPort = "2101";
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
            btnGet.Click += (s, e) => RefreshDump();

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

            root.Children.Add(mainGrid);
            Content = root;
        }

        private void PopulateDeviceSelector()
        {
            if (_serverKey == MitsubishiServerKey)
            {
                _cmbDevice.ItemsSource = new[] { "D", "M", "X", "Y", "W", "R", "L" };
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
            if (_serverKey == IdecServerKey)
            {
                return 2101;
            }
            return 5007;
        }

        private void CreateServerInstance(string ip, int port)
        {
            CloseSession();

            if (_serverKey == MitsubishiServerKey)
            {
                NWMitsubishiFX5UEthernetServer server = new NWMitsubishiFX5UEthernetServer(ip, port);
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
            if (_mitsubishiServer != null)
            {
                res = _mitsubishiServer.Start();
            }
            else if (_idecServer != null)
            {
                res = _idecServer.Start();
            }

            RefreshStateLabel();
            if (res.IsSuccess)
            {
                AppendLog("Server started on " + ip + ":" + port);
            }
            else
            {
                AppendLog("Start failed: " + res.ErrorMessage);
                await DialogHelper.ShowMessageAsync(this, "Server Start Failed", res.ErrorMessage ?? "Unknown error", isError: true);
            }
        }

        private void BtnStop_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (_mitsubishiServer != null)
            {
                _mitsubishiServer.Stop();
            }
            if (_idecServer != null)
            {
                _idecServer.Stop();
            }
            RefreshStateLabel();
            AppendLog("Server stopped.");
        }

        private void BtnSet_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            string devName = _cmbDevice.SelectedItem?.ToString() ?? "D";
            int idx = 0;
            int.TryParse((_txtIndex.Text ?? "0").Trim(), out idx);
            string valText = (_txtValue.Text ?? "0").Trim();
            string seedKey = devName + ":" + idx;

            if (_mitsubishiServer != null)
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
            }
        }

        private void RefreshDump()
        {
            string devName = _cmbDevice.SelectedItem?.ToString() ?? "D";
            int start = 0;
            int.TryParse((_txtIndex.Text ?? "0").Trim(), out start);
            if (start < 0)
            {
                start = 0;
            }

            StringBuilder sb = new StringBuilder();
            if (_mitsubishiServer != null)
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
