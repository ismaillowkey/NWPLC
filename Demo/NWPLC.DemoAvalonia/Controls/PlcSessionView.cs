using System;
using System.Collections.Generic;
using System.IO.Ports;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using NWPLC.PlcLib.Omron;
using NWPLC.PlcLib.Siemens;

namespace NWPLC.DemoAvalonia.Controls
{
    /// <summary>
    /// Avalonia equivalent of UserControlPlcSession:
    /// Top Navy Banner, protocol-specific connection header, middle <see cref="ReadWriteOpView"/>,
    /// GridSplitter, and bottom 4-tab How To &amp; Protocol Reference panel.
    /// </summary>
    public class PlcSessionView : UserControl
    {
        private readonly string _protocolKey;
        private IPlcClient? _plcClient;

        private TextBlock _lblBannerInfo = null!;
        private StackPanel _pnlConnectionBody = null!;
        private ReadWriteOpView _rwControl = null!;

        // Protocol-Specific Input Controls
        private TextBox? _txtIp;
        private TextBox? _txtPort;
        private TextBox? _txtConnTime;
        private TextBox? _txtRecvTime;
        private TextBox? _txtStation;
        private TextBox? _txtDestNode;
        private TextBox? _txtSourceNode;
        private TextBox? _txtNetworkNo;
        private TextBox? _txtPcNo;
        private TextBox? _txtCpuNo;
        private TextBox? _txtRack;
        private TextBox? _txtSlot;
        private ComboBox? _cmbDataFormat;
        private ComboBox? _cmbOmronModel;
        private ComboBox? _cmbIdecMode;
        private CheckBox? _chkAutoReconnect;
        private CheckBox? _chkAddressFromZero;
        private CheckBox? _chkUseUdp;

        // Serial Controls
        private ComboBox? _cmbComPort;
        private ComboBox? _cmbBaudRate;
        private ComboBox? _cmbDataBits;
        private ComboBox? _cmbParity;
        private ComboBox? _cmbStopBits;

        // USB Controls
        private TextBox? _txtUsbPath;

        // Simulator Status Label
        private TextBlock? _lblSimStatus;

        // Connect / Disconnect Buttons
        private Button _btnConnect = null!;
        private Button _btnDisconnect = null!;

        // Bottom 4-Tab How To Reference
        private TextBox _txtHowToConnect = null!;
        private TextBox _txtHowToRead = null!;
        private TextBox _txtHowToWrite = null!;
        private StackPanel _pnlAddressRows = null!;

        public PlcSessionView(string protocolKey)
        {
            _protocolKey = protocolKey;
            InitializeComponentLayout();
            ConfigureProtocolWorkspace();
            PopulateHowToTabs();
        }

        public bool IsPlcConnected
        {
            get
            {
                if (_plcClient == null)
                {
                    return false;
                }
                return _plcClient.IsConnected;
            }
        }

        public void CloseSession()
        {
            try
            {
                if (_rwControl != null)
                {
                    _rwControl.StopTimers();
                }
                if (_plcClient != null)
                {
                    _plcClient.Disconnect();
                    _plcClient.Dispose();
                    _plcClient = null;
                }
            }
            catch
            {
            }
        }

        private void InitializeComponentLayout()
        {
            Background = new SolidColorBrush(Color.FromRgb(245, 246, 250));

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition(GridLength.Auto)); // 0: Banner
            root.RowDefinitions.Add(new RowDefinition(GridLength.Auto)); // 1: Connection Panel
            root.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Star)); // 2: ReadWriteOp
            root.RowDefinitions.Add(new RowDefinition(5, GridUnitType.Pixel)); // 3: Splitter
            root.RowDefinitions.Add(new RowDefinition(280, GridUnitType.Pixel)); // 4: Bottom How-To Tabs

            // 0. Top Navy Banner
            Border banner = new Border
            {
                Height = 32,
                Background = new SolidColorBrush(Color.FromRgb(46, 77, 123)),
                Padding = new Thickness(6, 2, 8, 2)
            };
            StackPanel bannerRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            Border badge = new Border
            {
                Width = 34,
                Height = 26,
                Background = Brushes.White,
                CornerRadius = new CornerRadius(2),
                Child = new TextBlock
                {
                    Text = "NW\nPLC",
                    FontSize = 8.5,
                    FontWeight = FontWeight.Bold,
                    LineHeight = 9.5,
                    TextAlignment = TextAlignment.Center,
                    Foreground = new SolidColorBrush(Color.FromRgb(46, 77, 123)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            _lblBannerInfo = new TextBlock
            {
                Text = "Protocols: " + _protocolKey,
                Foreground = Brushes.White,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            bannerRow.Children.Add(badge);
            bannerRow.Children.Add(_lblBannerInfo);
            banner.Child = bannerRow;
            Grid.SetRow(banner, 0);
            root.Children.Add(banner);

            // 1. Dedicated Connection Config Panel
            Border connBorder = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(10, 8, 10, 8)
            };
            _pnlConnectionBody = new StackPanel { Spacing = 6 };
            BuildProtocolSpecificConnectionControls();
            connBorder.Child = _pnlConnectionBody;
            Grid.SetRow(connBorder, 1);
            root.Children.Add(connBorder);

            // 2. Read/Write Workspace
            _rwControl = new ReadWriteOpView
            {
                IsEnabled = false,
                MinHeight = 280
            };
            Grid.SetRow(_rwControl, 2);
            root.Children.Add(_rwControl);

            // 3. Horizontal GridSplitter
            GridSplitter splitter = new GridSplitter
            {
                ResizeDirection = GridResizeDirection.Rows,
                Background = new SolidColorBrush(Color.FromRgb(210, 215, 226)),
                Height = 5
            };
            Grid.SetRow(splitter, 3);
            root.Children.Add(splitter);

            // 4. Bottom 4-Tab "How To & Protocol Reference"
            Border howToBorder = BuildHowToBottomPanel();
            Grid.SetRow(howToBorder, 4);
            root.Children.Add(howToBorder);

            Content = root;
        }

        private void BuildProtocolSpecificConnectionControls()
        {
            if (_protocolKey == "Modbus Tcp" || _protocolKey == "Modbus RTU over TCP")
            {
                BuildModbusTcpConnectionPanel();
            }
            else if (_protocolKey == "Modbus Serial Rtu")
            {
                BuildModbusSerialConnectionPanel();
            }
            else if (_protocolKey == "Haiwell Tcp")
            {
                BuildHaiwellTcpConnectionPanel();
            }
            else if (_protocolKey == "Haiwell Serial Rtu")
            {
                BuildCommonSerialControls("19200", "8", "None", "Two", "Station ID:", "1", showOmronModel: false);
            }
            else if (_protocolKey == "NetToIDECWindldr.Core")
            {
                BuildSimulatorConnectionPanel("Start Simulation in WindLDR on this PC, then click Connect.");
            }
            else if (_protocolKey == "NetToMachineExpertBasic.Core")
            {
                BuildSimulatorConnectionPanel("Start the M221 simulator in Machine Expert - Basic, then click Connect.");
            }
            else if (_protocolKey == "NetToHaiwellHappy.Core")
            {
                BuildSimulatorConnectionPanel("Namespace: NetToHaiwellHappy.Core (HaiwellSimulatorEngine) - Direct local HaiwellHappy attach (Windows only)");
            }
            else if (_protocolKey == "Omron Fins Tcp")
            {
                BuildOmronFinsTcpConnectionPanel();
            }
            else if (_protocolKey == "Omron Fins Udp")
            {
                BuildOmronFinsUdpConnectionPanel();
            }
            else if (_protocolKey == "Omron HostLink Serial")
            {
                BuildCommonSerialControls("9600", "7", "Even", "Two", "HostLink Unit No (0..31):", "0", showOmronModel: true);
            }
            else if (_protocolKey == "Omron CP Usb Direct")
            {
                BuildOmronUsbConnectionPanel();
            }
            else if (_protocolKey == "NetToCXSim.Core")
            {
                BuildSimulatorConnectionPanel("Namespace: NetToCXSim.Core (IOmronSimulatorEngine / OmronSimulatorEngine) — Direct local CX-Simulator attach (Windows only)");
            }
            else if (_protocolKey == "FX5U Ethernet")
            {
                BuildMitsubishiFx5uEthernetConnectionPanel();
            }
            else if (_protocolKey == "FX3U Ethernet")
            {
                BuildMitsubishiFx3uEthernetConnectionPanel();
            }
            else if (_protocolKey == "QJ71E71 Ethernet" || _protocolKey == "MELSEC-Q Ethernet")
            {
                BuildMitsubishiQj71EthernetConnectionPanel();
            }
            else if (_protocolKey == "NetToGXSim2.Core")
            {
                BuildSimulatorConnectionPanel("Namespace: NetToGXSim2.Core (GxSimulatorEngine) — Direct local Mitsubishi GX Simulator 2 attach (Windows only)");
            }
            else if (_protocolKey == "NetToGXSim3.Core")
            {
                BuildSimulatorConnectionPanel("Namespace: NetToGXSim3.Core (GxSimulatorEngine) — Direct local Mitsubishi GX Simulator 3 attach (Windows only)");
            }
            else if (_protocolKey == "Keyence Kv Tcp")
            {
                BuildKeyenceTcpConnectionPanel();
            }
            else if (_protocolKey == "Keyence Kv Udp")
            {
                BuildKeyenceUdpConnectionPanel();
            }
            else if (_protocolKey.StartsWith("IDEC", StringComparison.OrdinalIgnoreCase))
            {
                BuildIdecTcpConnectionPanel();
            }
            else if (_protocolKey.StartsWith("Schneider", StringComparison.OrdinalIgnoreCase))
            {
                BuildSchneiderTcpConnectionPanel();
            }
            else if (_protocolKey == "NWDeltaDVPEthernet")
            {
                BuildDeltaTcpConnectionPanel();
            }
            else if (_protocolKey == "Siemens S7 Tcp")
            {
                BuildSiemensS7ConnectionPanel();
            }
            else
            {
                BuildModbusTcpConnectionPanel();
            }
        }

        private void BuildModbusTcpConnectionPanel()
        {
            StackPanel row1 = MakeRow();
            row1.Children.Add(MakeLabel("IP Address:"));
            _txtIp = MakeTextBox("127.0.0.1", 120);
            row1.Children.Add(_txtIp);

            row1.Children.Add(MakeLabel("Port:"));
            _txtPort = MakeTextBox("502", 56);
            row1.Children.Add(_txtPort);

            row1.Children.Add(MakeLabel("Default Slave ID:"));
            _txtStation = MakeTextBox("1", 44);
            row1.Children.Add(_txtStation);

            row1.Children.Add(MakeLabel("Conn-Time:"));
            _txtConnTime = MakeTextBox("3000", 56);
            row1.Children.Add(_txtConnTime);

            row1.Children.Add(MakeLabel("Recv-Time:"));
            _txtRecvTime = MakeTextBox("3000", 56);
            row1.Children.Add(_txtRecvTime);

            AddConnectDisconnectButtons(row1);

            StackPanel row2 = MakeRow();
            row2.Children.Add(MakeLabel("ByteOrder (32/64-bit):"));
            _cmbDataFormat = new ComboBox
            {
                Width = 86,
                FontSize = 11.5,
                ItemsSource = new[] { "CDAB", "ABCD", "BADC", "DCBA" },
                SelectedIndex = 0
            };
            _cmbDataFormat.SelectionChanged += (s, e) =>
            {
                if (_plcClient != null)
                {
                    _plcClient.ByteOrder = GetSelectedEndianFormat();
                }
                PopulateHowToTabs();
            };
            row2.Children.Add(_cmbDataFormat);

            _chkAddressFromZero = new CheckBox { Content = "Zero-Based Addressing (0-based)", FontSize = 11.5 };
            _chkAddressFromZero.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAddressFromZero);

            _chkAutoReconnect = new CheckBox { Content = "AutoReconnect (Default: False - Safe for Multi-Slave Gateway)", FontSize = 11.5 };
            _chkAutoReconnect.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAutoReconnect);

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
        }

        private void BuildModbusSerialConnectionPanel()
        {
            StackPanel row1 = MakeRow();
            row1.Children.Add(MakeLabel("COM Port:"));
            string[] ports = Array.Empty<string>();
            try
            {
                ports = SerialPort.GetPortNames();
            }
            catch
            {
            }
            if (ports.Length == 0)
            {
                ports = new[] { "COM1", "COM2", "/dev/ttyUSB0" };
            }
            _cmbComPort = new ComboBox { Width = 110, FontSize = 11.5, ItemsSource = ports, SelectedIndex = 0 };
            _cmbComPort.SelectionChanged += (s, e) => PopulateHowToTabs();
            row1.Children.Add(_cmbComPort);

            row1.Children.Add(MakeLabel("Baud:"));
            _cmbBaudRate = new ComboBox { Width = 84, FontSize = 11.5, ItemsSource = new[] { "4800", "9600", "19200", "38400", "57600", "115200" }, SelectedItem = "9600" };
            _cmbBaudRate.SelectionChanged += (s, e) => PopulateHowToTabs();
            row1.Children.Add(_cmbBaudRate);

            row1.Children.Add(MakeLabel("DataBits:"));
            _cmbDataBits = new ComboBox { Width = 54, FontSize = 11.5, ItemsSource = new[] { "7", "8" }, SelectedItem = "8" };
            _cmbDataBits.SelectionChanged += (s, e) => PopulateHowToTabs();
            row1.Children.Add(_cmbDataBits);

            row1.Children.Add(MakeLabel("Parity:"));
            _cmbParity = new ComboBox { Width = 78, FontSize = 11.5, ItemsSource = new[] { "None", "Even", "Odd" }, SelectedItem = "None" };
            _cmbParity.SelectionChanged += (s, e) => PopulateHowToTabs();
            row1.Children.Add(_cmbParity);

            row1.Children.Add(MakeLabel("StopBits:"));
            _cmbStopBits = new ComboBox { Width = 68, FontSize = 11.5, ItemsSource = new[] { "One", "Two" }, SelectedItem = "One" };
            _cmbStopBits.SelectionChanged += (s, e) => PopulateHowToTabs();
            row1.Children.Add(_cmbStopBits);

            AddConnectDisconnectButtons(row1);

            StackPanel row2 = MakeRow();
            row2.Children.Add(MakeLabel("Slave ID:"));
            _txtStation = MakeTextBox("1", 46);
            row2.Children.Add(_txtStation);

            row2.Children.Add(MakeLabel("Recv-Time (ms):"));
            _txtRecvTime = MakeTextBox("3000", 56);
            row2.Children.Add(_txtRecvTime);

            row2.Children.Add(MakeLabel("ByteOrder (32/64-bit):"));
            _cmbDataFormat = new ComboBox
            {
                Width = 86,
                FontSize = 11.5,
                ItemsSource = new[] { "CDAB", "ABCD", "BADC", "DCBA" },
                SelectedIndex = 0
            };
            _cmbDataFormat.SelectionChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_cmbDataFormat);

            _chkAddressFromZero = new CheckBox { Content = "Zero-Based Addressing (0-based)", FontSize = 11.5 };
            _chkAddressFromZero.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAddressFromZero);

            _chkAutoReconnect = new CheckBox { Content = "AutoReconnect (Default: False)", FontSize = 11.5 };
            _chkAutoReconnect.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAutoReconnect);

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
        }

        private void BuildHaiwellTcpConnectionPanel()
        {
            StackPanel row1 = MakeRow();
            row1.Children.Add(MakeLabel("IP Address:"));
            _txtIp = MakeTextBox("192.168.1.111", 125);
            row1.Children.Add(_txtIp);

            row1.Children.Add(MakeLabel("Port:"));
            _txtPort = MakeTextBox("502", 56);
            row1.Children.Add(_txtPort);

            row1.Children.Add(MakeLabel("Station ID:"));
            _txtStation = MakeTextBox("1", 46);
            row1.Children.Add(_txtStation);

            row1.Children.Add(MakeLabel("Conn-Time:"));
            _txtConnTime = MakeTextBox("3000", 56);
            row1.Children.Add(_txtConnTime);

            row1.Children.Add(MakeLabel("Recv-Time:"));
            _txtRecvTime = MakeTextBox("3000", 56);
            row1.Children.Add(_txtRecvTime);

            AddConnectDisconnectButtons(row1);

            StackPanel row2 = MakeRow();
            _chkAutoReconnect = new CheckBox { Content = "AutoReconnect (Default: False)", FontSize = 11.5 };
            _chkAutoReconnect.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAutoReconnect);
            row2.Children.Add(MakeDimInfo("Protocol: Haiwell Modbus TCP (Word Order: CDAB)"));

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
        }


        private void BuildOmronFinsTcpConnectionPanel()
        {
            StackPanel row1 = MakeRow();
            row1.Children.Add(MakeLabel("IP Address:"));
            _txtIp = MakeTextBox("192.168.250.1", 120);
            row1.Children.Add(_txtIp);

            row1.Children.Add(MakeLabel("FINS Port:"));
            _txtPort = MakeTextBox("9600", 56);
            row1.Children.Add(_txtPort);

            row1.Children.Add(MakeLabel("PLC Model:"));
            _cmbOmronModel = MakeOmronModelCombo();
            row1.Children.Add(_cmbOmronModel);

            row1.Children.Add(MakeLabel("Conn-Time:"));
            _txtConnTime = MakeTextBox("3000", 54);
            row1.Children.Add(_txtConnTime);

            row1.Children.Add(MakeLabel("Recv-Time:"));
            _txtRecvTime = MakeTextBox("3000", 54);
            row1.Children.Add(_txtRecvTime);

            AddConnectDisconnectButtons(row1);

            StackPanel row2 = MakeRow();
            row2.Children.Add(MakeLabel("DA1 (Dst Node, 0=Auto):"));
            _txtDestNode = MakeTextBox("0", 44);
            row2.Children.Add(_txtDestNode);

            row2.Children.Add(MakeLabel("SA1 (Src Node, 0=Auto):"));
            _txtSourceNode = MakeTextBox("1", 44);
            row2.Children.Add(_txtSourceNode);

            _chkAutoReconnect = new CheckBox { Content = "AutoReconnect (Default: False)", FontSize = 11.5 };
            _chkAutoReconnect.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAutoReconnect);

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
        }

        private void BuildOmronFinsUdpConnectionPanel()
        {
            StackPanel row1 = MakeRow();
            row1.Children.Add(MakeLabel("IP Address:"));
            _txtIp = MakeTextBox("192.168.2.32", 120);
            row1.Children.Add(_txtIp);

            row1.Children.Add(MakeLabel("FINS UDP Port:"));
            _txtPort = MakeTextBox("9600", 56);
            row1.Children.Add(_txtPort);

            row1.Children.Add(MakeLabel("PLC Model:"));
            _cmbOmronModel = MakeOmronModelCombo();
            row1.Children.Add(_cmbOmronModel);

            row1.Children.Add(MakeLabel("Recv-Time (ms):"));
            _txtRecvTime = MakeTextBox("3000", 56);
            row1.Children.Add(_txtRecvTime);

            AddConnectDisconnectButtons(row1);

            StackPanel row2 = MakeRow();
            row2.Children.Add(MakeLabel("DA1 (Dst Node, 0=From IP):"));
            _txtDestNode = MakeTextBox("1", 44);
            row2.Children.Add(_txtDestNode);

            row2.Children.Add(MakeLabel("SA1 (Src Node, 0=From Local IP):"));
            _txtSourceNode = MakeTextBox("0", 44);
            row2.Children.Add(_txtSourceNode);

            _chkAutoReconnect = new CheckBox { Content = "AutoReconnect (Default: False)", FontSize = 11.5 };
            _chkAutoReconnect.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAutoReconnect);

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
        }

        private void BuildOmronUsbConnectionPanel()
        {
            StackPanel row1 = MakeRow();
            row1.Children.Add(MakeLabel("USB Device Path:"));
            _txtUsbPath = MakeTextBox(@"\\.\OmronUsb0", 220);
            row1.Children.Add(_txtUsbPath);

            row1.Children.Add(MakeLabel("Recv-Time (ms):"));
            _txtRecvTime = MakeTextBox("3000", 58);
            row1.Children.Add(_txtRecvTime);

            AddConnectDisconnectButtons(row1);

            StackPanel row2 = MakeRow();
            _chkAutoReconnect = new CheckBox { Content = "AutoReconnect (Default: False)", FontSize = 11.5 };
            _chkAutoReconnect.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAutoReconnect);
            row2.Children.Add(MakeDimInfo("Direct USB FINS Pipe (Windows USB driver)"));

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
        }

        private void BuildMitsubishiFx5uEthernetConnectionPanel()
        {
            StackPanel row1 = MakeRow();
            row1.Children.Add(MakeLabel("IP Address:"));
            _txtIp = MakeTextBox("192.168.0.10", 125);
            row1.Children.Add(_txtIp);

            row1.Children.Add(MakeLabel("MC Port:"));
            _txtPort = MakeTextBox("5007", 58);
            row1.Children.Add(_txtPort);

            row1.Children.Add(MakeLabel("Conn-Time (ms):"));
            _txtConnTime = MakeTextBox("3000", 58);
            row1.Children.Add(_txtConnTime);

            row1.Children.Add(MakeLabel("Recv-Time (ms):"));
            _txtRecvTime = MakeTextBox("3000", 58);
            row1.Children.Add(_txtRecvTime);

            AddConnectDisconnectButtons(row1);

            StackPanel row2 = MakeRow();
            row2.Children.Add(MakeLabel("ByteOrder (32/64-bit):"));
            _cmbDataFormat = new ComboBox
            {
                Width = 86,
                FontSize = 11.5,
                ItemsSource = new[] { "ABCD", "CDAB", "BADC", "DCBA" },
                SelectedIndex = 0
            };
            _cmbDataFormat.SelectionChanged += (s, e) =>
            {
                if (_plcClient != null)
                {
                    _plcClient.ByteOrder = GetSelectedEndianFormat();
                }
                PopulateHowToTabs();
            };
            row2.Children.Add(_cmbDataFormat);

            _chkAutoReconnect = new CheckBox { Content = "AutoReconnect (Default: False)", FontSize = 11.5 };
            _chkAutoReconnect.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAutoReconnect);

            row2.Children.Add(MakeDimInfo("Mitsubishi MELSEC FX5U MC Protocol 3E Binary over TCP (Default Port 5007)"));

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
        }

        private void BuildMitsubishiFx3uEthernetConnectionPanel()
        {
            StackPanel row1 = MakeRow();
            row1.Children.Add(MakeLabel("IP Address:"));
            _txtIp = MakeTextBox("192.168.0.10", 125);
            row1.Children.Add(_txtIp);

            row1.Children.Add(MakeLabel("MC 1E Port:"));
            _txtPort = MakeTextBox("5000", 58);
            row1.Children.Add(_txtPort);

            row1.Children.Add(MakeLabel("Conn-Time (ms):"));
            _txtConnTime = MakeTextBox("3000", 58);
            row1.Children.Add(_txtConnTime);

            row1.Children.Add(MakeLabel("Recv-Time (ms):"));
            _txtRecvTime = MakeTextBox("3000", 58);
            row1.Children.Add(_txtRecvTime);

            AddConnectDisconnectButtons(row1);

            StackPanel row2 = MakeRow();
            row2.Children.Add(MakeLabel("ByteOrder (32/64-bit):"));
            _cmbDataFormat = new ComboBox
            {
                Width = 86,
                FontSize = 11.5,
                ItemsSource = new[] { "ABCD", "CDAB", "BADC", "DCBA" },
                SelectedIndex = 0
            };
            _cmbDataFormat.SelectionChanged += (s, e) =>
            {
                if (_plcClient != null)
                {
                    _plcClient.ByteOrder = GetSelectedEndianFormat();
                }
                PopulateHowToTabs();
            };
            row2.Children.Add(_cmbDataFormat);

            _chkAutoReconnect = new CheckBox { Content = "AutoReconnect (Default: False)", FontSize = 11.5 };
            _chkAutoReconnect.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAutoReconnect);

            row2.Children.Add(MakeDimInfo("Mitsubishi MELSEC FX3U MC Protocol 1E Binary over TCP (FX3U-ENET / Default Port 5000)"));

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
        }

        private void BuildMitsubishiQj71EthernetConnectionPanel()
        {
            StackPanel row1 = MakeRow();
            row1.Children.Add(MakeLabel("IP Address:"));
            _txtIp = MakeTextBox("192.168.0.10", 125);
            row1.Children.Add(_txtIp);

            row1.Children.Add(MakeLabel("MC 3E Port:"));
            _txtPort = MakeTextBox("5000", 58);
            row1.Children.Add(_txtPort);

            row1.Children.Add(MakeLabel("Conn-Time (ms):"));
            _txtConnTime = MakeTextBox("3000", 58);
            row1.Children.Add(_txtConnTime);

            row1.Children.Add(MakeLabel("Recv-Time (ms):"));
            _txtRecvTime = MakeTextBox("3000", 58);
            row1.Children.Add(_txtRecvTime);

            AddConnectDisconnectButtons(row1);

            StackPanel row2 = MakeRow();
            row2.Children.Add(MakeLabel("ByteOrder (32/64-bit):"));
            _cmbDataFormat = new ComboBox
            {
                Width = 86,
                FontSize = 11.5,
                ItemsSource = new[] { "ABCD", "CDAB", "BADC", "DCBA" },
                SelectedIndex = 0
            };
            _cmbDataFormat.SelectionChanged += (s, e) =>
            {
                if (_plcClient != null)
                {
                    _plcClient.ByteOrder = GetSelectedEndianFormat();
                }
                PopulateHowToTabs();
            };
            row2.Children.Add(_cmbDataFormat);

            _chkAutoReconnect = new CheckBox { Content = "AutoReconnect (Default: False)", FontSize = 11.5 };
            _chkAutoReconnect.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAutoReconnect);

            _chkUseUdp = new CheckBox { Content = "Is UDP", FontSize = 11.5 };
            _chkUseUdp.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkUseUdp);

            string qInfoText = "QJ71E71 MC 3E Binary (TCP / UDP, Hex X/Y/B/W, Default Port 5000)";
            if (_protocolKey == "MELSEC-Q Ethernet")
            {
                qInfoText = "MELSEC-Q Built-in Ethernet MC 3E Binary (TCP / UDP, Hex X/Y/B/W, Default Port 5000)";
            }
            row2.Children.Add(MakeDimInfo(qInfoText));

            StackPanel row3 = MakeRow();
            row3.Children.Add(MakeLabel("Network No:"));
            _txtNetworkNo = MakeTextBox("0", 52);
            _txtNetworkNo.IsReadOnly = true;
            _txtNetworkNo.Background = Brushes.WhiteSmoke;
            row3.Children.Add(_txtNetworkNo);

            row3.Children.Add(MakeLabel("PC / Station:"));
            _txtPcNo = MakeTextBox("FF", 52);
            _txtPcNo.IsReadOnly = true;
            _txtPcNo.Background = Brushes.WhiteSmoke;
            row3.Children.Add(_txtPcNo);

            row3.Children.Add(MakeLabel("CPU No:"));
            _txtCpuNo = MakeTextBox("1", 52);
            _txtCpuNo.TextChanged += (s, e) => PopulateHowToTabs();
            row3.Children.Add(_txtCpuNo);

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
            _pnlConnectionBody.Children.Add(row3);
        }

        private static ushort ResolveDestinationModuleIoFromCpuNo(string? cpuText)
        {
            if (string.IsNullOrWhiteSpace(cpuText))
            {
                return 0x03FF;
            }

            int cpuNo;
            if (!int.TryParse(cpuText.Trim(), out cpuNo))
            {
                return 0x03FF;
            }

            if (cpuNo <= 0)
            {
                return 0x03FF;
            }

            int ioAddress = 0x03E0 + (cpuNo - 1);
            if (ioAddress > 0x03FE)
            {
                return 0x03FF;
            }

            return (ushort)ioAddress;
        }

        private void BuildSimulatorConnectionPanel(string infoText)
        {
            StackPanel row1 = MakeRow();
            AddConnectDisconnectButtons(row1);

            _lblSimStatus = new TextBlock
            {
                Text = "Status: Disconnected",
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.Firebrick,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            row1.Children.Add(_lblSimStatus);

            StackPanel row2 = MakeRow();
            row2.Children.Add(MakeDimInfo(infoText));

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
        }

        private void BuildKeyenceTcpConnectionPanel()
        {
            StackPanel row1 = MakeRow();
            row1.Children.Add(MakeLabel("IP Address:"));
            _txtIp = MakeTextBox("192.168.0.10", 125);
            row1.Children.Add(_txtIp);

            row1.Children.Add(MakeLabel("HostLink Port:"));
            _txtPort = MakeTextBox("8501", 58);
            row1.Children.Add(_txtPort);

            row1.Children.Add(MakeLabel("Conn-Time (ms):"));
            _txtConnTime = MakeTextBox("3000", 56);
            row1.Children.Add(_txtConnTime);

            row1.Children.Add(MakeLabel("Recv-Time (ms):"));
            _txtRecvTime = MakeTextBox("3000", 56);
            row1.Children.Add(_txtRecvTime);

            AddConnectDisconnectButtons(row1);

            StackPanel row2 = MakeRow();
            _chkAutoReconnect = new CheckBox { Content = "AutoReconnect (Default: False)", FontSize = 11.5 };
            _chkAutoReconnect.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAutoReconnect);
            row2.Children.Add(MakeDimInfo("Protocol: Keyence Upper Link ASCII over TCP (KV-5000 / KV-7000 / KV-8000 / KV-Nano)"));

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
        }

        private void BuildKeyenceUdpConnectionPanel()
        {
            StackPanel row1 = MakeRow();
            row1.Children.Add(MakeLabel("IP Address:"));
            _txtIp = MakeTextBox("192.168.0.10", 125);
            row1.Children.Add(_txtIp);

            row1.Children.Add(MakeLabel("HostLink UDP Port:"));
            _txtPort = MakeTextBox("8501", 58);
            row1.Children.Add(_txtPort);

            row1.Children.Add(MakeLabel("Recv-Time (ms):"));
            _txtRecvTime = MakeTextBox("3000", 58);
            row1.Children.Add(_txtRecvTime);

            AddConnectDisconnectButtons(row1);

            StackPanel row2 = MakeRow();
            _chkAutoReconnect = new CheckBox { Content = "AutoReconnect (Default: False)", FontSize = 11.5 };
            _chkAutoReconnect.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAutoReconnect);
            row2.Children.Add(MakeDimInfo("Protocol: Keyence Upper Link ASCII over UDP (Connectionless)"));

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
        }

        private void BuildSiemensS7ConnectionPanel()
        {
            StackPanel row1 = MakeRow();
            row1.Children.Add(MakeLabel("IP Address:"));
            _txtIp = MakeTextBox("192.168.0.1", 120);
            row1.Children.Add(_txtIp);

            row1.Children.Add(MakeLabel("Port:"));
            _txtPort = MakeTextBox("102", 56);
            row1.Children.Add(_txtPort);

            row1.Children.Add(MakeLabel("Rack:"));
            _txtRack = MakeTextBox("0", 40);
            row1.Children.Add(_txtRack);

            row1.Children.Add(MakeLabel("Slot:"));
            _txtSlot = MakeTextBox("1", 40);
            row1.Children.Add(_txtSlot);

            row1.Children.Add(MakeLabel("Conn-Time (ms):"));
            _txtConnTime = MakeTextBox("3000", 56);
            row1.Children.Add(_txtConnTime);

            row1.Children.Add(MakeLabel("Recv-Time (ms):"));
            _txtRecvTime = MakeTextBox("3000", 56);
            row1.Children.Add(_txtRecvTime);

            AddConnectDisconnectButtons(row1);

            StackPanel row2 = MakeRow();
            _chkAutoReconnect = new CheckBox { Content = "AutoReconnect (Default: False)", FontSize = 11.5 };
            _chkAutoReconnect.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAutoReconnect);
            row2.Children.Add(MakeDimInfo("Protocol: Siemens S7-1200/1500 S7comm over ISO-on-TCP (Port 102) - Absolute I/Q/M/DB, DB must be NON-optimized"));

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
        }

        private void BuildIdecTcpConnectionPanel()
        {
            StackPanel row1 = MakeRow();
            row1.Children.Add(MakeLabel("IP Address:"));
            _txtIp = MakeTextBox("192.168.0.1", 115);
            row1.Children.Add(_txtIp);

            row1.Children.Add(MakeLabel("Protocol Mode:"));
            _cmbIdecMode = new ComboBox
            {
                Width = 195,
                FontSize = 11.5,
                ItemsSource = new[] { "Modbus TCP (Port 502)", "Maintenance ASCII (Port 2101)" },
                SelectedIndex = 0
            };
            _cmbIdecMode.SelectionChanged += (s, e) =>
            {
                if (_txtPort != null && _cmbIdecMode != null)
                {
                    if (_cmbIdecMode.SelectedIndex == 1)
                    {
                        _txtPort.Text = "2101";
                    }
                    else
                    {
                        _txtPort.Text = "502";
                    }
                }
                PopulateHowToTabs();
            };
            row1.Children.Add(_cmbIdecMode);

            row1.Children.Add(MakeLabel("Port:"));
            _txtPort = MakeTextBox("502", 52);
            row1.Children.Add(_txtPort);

            row1.Children.Add(MakeLabel("Station ID:"));
            _txtStation = MakeTextBox("1", 42);
            row1.Children.Add(_txtStation);

            AddConnectDisconnectButtons(row1);

            StackPanel row2 = MakeRow();
            row2.Children.Add(MakeLabel("Conn-Time (ms):"));
            _txtConnTime = MakeTextBox("3000", 56);
            row2.Children.Add(_txtConnTime);

            row2.Children.Add(MakeLabel("Recv-Time (ms):"));
            _txtRecvTime = MakeTextBox("3000", 56);
            row2.Children.Add(_txtRecvTime);

            _chkAutoReconnect = new CheckBox { Content = "AutoReconnect (Default: False)", FontSize = 11.5 };
            _chkAutoReconnect.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAutoReconnect);

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
        }

        private void BuildDeltaTcpConnectionPanel()
        {
            StackPanel row1 = MakeRow();
            row1.Children.Add(MakeLabel("IP Address:"));
            _txtIp = MakeTextBox("192.168.1.5", 125);
            row1.Children.Add(_txtIp);

            row1.Children.Add(MakeLabel("Port:"));
            _txtPort = MakeTextBox("502", 56);
            row1.Children.Add(_txtPort);

            row1.Children.Add(MakeLabel("Unit ID (Slave):"));
            _txtStation = MakeTextBox("1", 46);
            row1.Children.Add(_txtStation);

            row1.Children.Add(MakeLabel("Conn-Time:"));
            _txtConnTime = MakeTextBox("3000", 56);
            row1.Children.Add(_txtConnTime);

            row1.Children.Add(MakeLabel("Recv-Time:"));
            _txtRecvTime = MakeTextBox("3000", 56);
            row1.Children.Add(_txtRecvTime);

            AddConnectDisconnectButtons(row1);

            StackPanel row2 = MakeRow();
            _chkAutoReconnect = new CheckBox { Content = "AutoReconnect (Default: False)", FontSize = 11.5 };
            _chkAutoReconnect.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAutoReconnect);
            row2.Children.Add(MakeDimInfo("Protocol: Delta DVP Modbus TCP (X/Y octal; M/S/T/C/D; Word Order: CDAB)"));

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
        }

        private void BuildSchneiderTcpConnectionPanel()
        {
            StackPanel row1 = MakeRow();
            row1.Children.Add(MakeLabel("IP Address:"));
            _txtIp = MakeTextBox("192.168.0.10", 125);
            row1.Children.Add(_txtIp);

            row1.Children.Add(MakeLabel("Port:"));
            _txtPort = MakeTextBox("502", 56);
            row1.Children.Add(_txtPort);

            row1.Children.Add(MakeLabel("Unit ID (Slave):"));
            _txtStation = MakeTextBox("1", 46);
            row1.Children.Add(_txtStation);

            row1.Children.Add(MakeLabel("Conn-Time:"));
            _txtConnTime = MakeTextBox("3000", 56);
            row1.Children.Add(_txtConnTime);

            row1.Children.Add(MakeLabel("Recv-Time:"));
            _txtRecvTime = MakeTextBox("3000", 56);
            row1.Children.Add(_txtRecvTime);

            AddConnectDisconnectButtons(row1);

            StackPanel row2 = MakeRow();
            _chkAutoReconnect = new CheckBox { Content = "AutoReconnect (Default: False)", FontSize = 11.5 };
            _chkAutoReconnect.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAutoReconnect);
            row2.Children.Add(MakeDimInfo("Protocol: Schneider Modicon IEC 61131-3 over Modbus TCP (%MW, %MD, %M, %I, %Q, %SW)"));

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
        }

        private void BuildCommonSerialControls(
            string defaultBaud,
            string defaultDataBits,
            string defaultParity,
            string defaultStopBits,
            string stationLabelText,
            string defaultStation,
            bool showOmronModel)
        {
            StackPanel row1 = MakeRow();
            row1.Children.Add(MakeLabel("COM Port:"));
            string[] ports = Array.Empty<string>();
            try
            {
                ports = SerialPort.GetPortNames();
            }
            catch
            {
            }
            if (ports.Length == 0)
            {
                ports = new[] { "COM1", "COM2", "/dev/ttyUSB0" };
            }
            _cmbComPort = new ComboBox { Width = 110, FontSize = 11.5, ItemsSource = ports, SelectedIndex = 0 };
            _cmbComPort.SelectionChanged += (s, e) => PopulateHowToTabs();
            row1.Children.Add(_cmbComPort);

            row1.Children.Add(MakeLabel("Baud:"));
            _cmbBaudRate = new ComboBox { Width = 84, FontSize = 11.5, ItemsSource = new[] { "4800", "9600", "19200", "38400", "57600", "115200" }, SelectedItem = defaultBaud };
            _cmbBaudRate.SelectionChanged += (s, e) => PopulateHowToTabs();
            row1.Children.Add(_cmbBaudRate);

            row1.Children.Add(MakeLabel("DataBits:"));
            _cmbDataBits = new ComboBox { Width = 54, FontSize = 11.5, ItemsSource = new[] { "7", "8" }, SelectedItem = defaultDataBits };
            _cmbDataBits.SelectionChanged += (s, e) => PopulateHowToTabs();
            row1.Children.Add(_cmbDataBits);

            row1.Children.Add(MakeLabel("Parity:"));
            _cmbParity = new ComboBox { Width = 78, FontSize = 11.5, ItemsSource = new[] { "None", "Even", "Odd" }, SelectedItem = defaultParity };
            _cmbParity.SelectionChanged += (s, e) => PopulateHowToTabs();
            row1.Children.Add(_cmbParity);

            row1.Children.Add(MakeLabel("StopBits:"));
            _cmbStopBits = new ComboBox { Width = 68, FontSize = 11.5, ItemsSource = new[] { "One", "Two" }, SelectedItem = defaultStopBits };
            _cmbStopBits.SelectionChanged += (s, e) => PopulateHowToTabs();
            row1.Children.Add(_cmbStopBits);

            AddConnectDisconnectButtons(row1);

            StackPanel row2 = MakeRow();
            row2.Children.Add(MakeLabel(stationLabelText));
            _txtStation = MakeTextBox(defaultStation, 46);
            row2.Children.Add(_txtStation);

            if (showOmronModel)
            {
                row2.Children.Add(MakeLabel("PLC Model:"));
                _cmbOmronModel = MakeOmronModelCombo();
                row2.Children.Add(_cmbOmronModel);
            }

            row2.Children.Add(MakeLabel("Recv-Time (ms):"));
            _txtRecvTime = MakeTextBox("3000", 56);
            row2.Children.Add(_txtRecvTime);

            _chkAutoReconnect = new CheckBox { Content = "AutoReconnect (Default: False)", FontSize = 11.5 };
            _chkAutoReconnect.IsCheckedChanged += (s, e) => PopulateHowToTabs();
            row2.Children.Add(_chkAutoReconnect);

            _pnlConnectionBody.Children.Add(row1);
            _pnlConnectionBody.Children.Add(row2);
        }

        private void AddConnectDisconnectButtons(StackPanel targetRow)
        {
            _btnConnect = new Button
            {
                Content = "Connect",
                Width = 88,
                Height = 27,
                FontSize = 12,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _btnConnect.Click += BtnConnect_Click;

            _btnDisconnect = new Button
            {
                Content = "Disconnect",
                Width = 88,
                Height = 27,
                FontSize = 12,
                IsEnabled = false,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _btnDisconnect.Click += BtnDisconnect_Click;

            targetRow.Children.Add(_btnConnect);
            targetRow.Children.Add(_btnDisconnect);
        }

        private ComboBox MakeOmronModelCombo()
        {
            ComboBox cb = new ComboBox
            {
                Width = 102,
                FontSize = 11.5,
                ItemsSource = new[] { "CPSeries", "CJSeries", "CSSeries" },
                SelectedIndex = 0
            };
            cb.SelectionChanged += (s, e) => PopulateHowToTabs();
            return cb;
        }

        private static StackPanel MakeRow()
        {
            return new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private static TextBlock MakeLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private static TextBlock MakeDimInfo(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 11.5,
                Foreground = Brushes.DimGray,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private TextBox MakeTextBox(string text, double width)
        {
            TextBox tb = new TextBox
            {
                Text = text,
                Width = width,
                Height = 26,
                MinHeight = 26,
                FontSize = 12,
                Padding = new Thickness(5, 3, 5, 3),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            tb.TextChanged += (s, e) => PopulateHowToTabs();
            return tb;
        }

        private void ConfigureProtocolWorkspace()
        {
            string exampleAddr = "4x1  (or 0x1, 1x1, 3x1, 4x1.5, 2#4x1, s=2;4x1)";
            string defaultReadAddr = "4x1";
            string defaultWriteAddr = "4x1";
            bool supportsSlaveOverride = true;

            if (_protocolKey == "Modbus Tcp" || _protocolKey == "Modbus RTU over TCP")
            {
                exampleAddr = "4x1  (or 0x1, 1x1, 3x1, 4x1.5, 2#4x1, s=2;4x1)";
                defaultReadAddr = "4x1";
                defaultWriteAddr = "4x1";
                supportsSlaveOverride = true;
            }
            else if (_protocolKey == "Modbus Serial Rtu")
            {
                exampleAddr = "4x1  (or 0x1, 1x1, 3x1, 4x1.5, 2#4x1, s=2;4x1)";
                defaultReadAddr = "4x1";
                defaultWriteAddr = "4x1";
                supportsSlaveOverride = true;
            }
            else if (_protocolKey == "NetToIDECWindldr.Core")
            {
                exampleAddr = "M0  (or I0, Q0, D0, D100.5, TP0, CC0)";
                defaultReadAddr = "M0";
                defaultWriteAddr = "M0";
                supportsSlaveOverride = false;
            }
            else if (_protocolKey == "NetToMachineExpertBasic.Core")
            {
                exampleAddr = "%M0  (or I0.0, Q0.0, MW0, MW10:X3)";
                defaultReadAddr = "%M0";
                defaultWriteAddr = "%M0";
                supportsSlaveOverride = false;
            }
            else if (_protocolKey == "NetToHaiwellHappy.Core")
            {
                exampleAddr = "M0  (or X0, Y0, V0, V10.3, AI0, TV0, 33280)";
                defaultReadAddr = "M0";
                defaultWriteAddr = "M0";
                supportsSlaveOverride = false;
            }
            else if (_protocolKey.StartsWith("Haiwell", StringComparison.OrdinalIgnoreCase))
            {
                exampleAddr = "M0  (or V0, V100, V100.5, X0, Y0, SV0, 2#V100)";
                defaultReadAddr = "M0";
                defaultWriteAddr = "M0";
                supportsSlaveOverride = true;
            }
            else if (_protocolKey == "Omron Fins Tcp" || _protocolKey == "Omron Fins Udp" || _protocolKey == "Omron CP Usb Direct")
            {
                exampleAddr = "D0  (or D100, D100.5, CIO0.00, W0.00, H0, A0)";
                defaultReadAddr = "D0";
                defaultWriteAddr = "D0";
                supportsSlaveOverride = false;
            }
            else if (_protocolKey == "NetToCXSim.Core")
            {
                exampleAddr = "D0  (or D100, D100.5, CIO0.00, W0.0, H0.0, T0, C0)";
                defaultReadAddr = "D0";
                defaultWriteAddr = "D0";
                supportsSlaveOverride = false;
            }
            else if (_protocolKey == "FX5U Ethernet")
            {
                exampleAddr = "D0  (or D100.5, M0, L0, F0, X0, Y0, B0, W0, R0, SM400, SD1000)";
                defaultReadAddr = "D0";
                defaultWriteAddr = "D0";
                supportsSlaveOverride = false;
            }
            else if (_protocolKey == "FX3U Ethernet")
            {
                exampleAddr = "D0  (or D100.5, M0, S0, X0, Y0, T0, C0, TV0, CV0, SM8000, SD8000, R0)";
                defaultReadAddr = "D0";
                defaultWriteAddr = "D0";
                supportsSlaveOverride = false;
            }
            else if (_protocolKey == "QJ71E71 Ethernet" || _protocolKey == "MELSEC-Q Ethernet")
            {
                exampleAddr = "D0  (or D100.5, M0, L0, F0, V0, X1F, Y1F, B1F, W1F, R0, ZR0, SM400, SD0)";
                defaultReadAddr = "D0";
                defaultWriteAddr = "D0";
                supportsSlaveOverride = false;
            }
            else if (_protocolKey == "NetToGXSim2.Core" || _protocolKey == "NetToGXSim3.Core")
            {
                exampleAddr = "D0  (or D100, D100.5, M0, L0, X0, Y0, R0, W0)";
                defaultReadAddr = "D0";
                defaultWriteAddr = "D0";
                supportsSlaveOverride = false;
            }
            else if (_protocolKey == "Omron HostLink Serial")
            {
                exampleAddr = "D0  (or D100, D100.5, CIO0.00, W0.00, H0, A0)";
                defaultReadAddr = "D0";
                defaultWriteAddr = "D0";
                supportsSlaveOverride = true;
            }
            else if (_protocolKey.StartsWith("Keyence", StringComparison.OrdinalIgnoreCase))
            {
                exampleAddr = "DM100  (or DM100.5, MR0, R0, EM0, W0, ZF0)";
                defaultReadAddr = "DM100";
                defaultWriteAddr = "DM100";
                supportsSlaveOverride = false;
            }
            else if (_protocolKey.StartsWith("IDEC", StringComparison.OrdinalIgnoreCase))
            {
                exampleAddr = "D100  (or D100.5, M0, I0, Q0, T0, C0)";
                defaultReadAddr = "D100";
                defaultWriteAddr = "D100";
                supportsSlaveOverride = true;
            }
            else if (_protocolKey == "NWDeltaDVPEthernet")
            {
                exampleAddr = "D0 (or D100.5, X10, Y10, M0, S0, T0, C0, C_32Bit200)";
                defaultReadAddr = "D0";
                defaultWriteAddr = "D0";
                supportsSlaveOverride = true;
            }
            else if (_protocolKey.StartsWith("Schneider", StringComparison.OrdinalIgnoreCase))
            {
                exampleAddr = "%MW0  (or %MW10.5, %MD0, %M0, %I0.0, %Q0.0, %SW0)";
                defaultReadAddr = "%MW0";
                defaultWriteAddr = "%MW0";
                supportsSlaveOverride = true;
            }
            else if (_protocolKey == "Siemens S7 Tcp")
            {
                exampleAddr = "MW100  (or M0.0, I0.1, Q0.0, MB0, DB1.DBW0, DB1.DBX0.0)";
                defaultReadAddr = "MW100";
                defaultWriteAddr = "MW100";
                supportsSlaveOverride = false;
            }

            _lblBannerInfo.Text = "Protocols: " + _protocolKey + "      |   Supported Address: " + exampleAddr;
            _rwControl.ConfigureProtocolDefaults(defaultReadAddr, defaultWriteAddr, supportsSlaveOverride);
        }

        private async void BtnConnect_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            _btnConnect.IsEnabled = false;
            try
            {
                CloseSession();

                _plcClient = CreateConfiguredPlcClient();
                PlcResult res = await _plcClient.ConnectAsync();

                if (res.IsSuccess)
                {
                    _rwControl.SetPlcClient(_plcClient);
                    _rwControl.IsEnabled = true;
                    _btnDisconnect.IsEnabled = true;
                    SetConnectionInputsEnabled(false);
                    UpdateSimStatusLabel();
                    await DialogHelper.ShowMessageAsync(this, "NWPLC Connect", "Connected successfully to " + _protocolKey + "!");
                }
                else
                {
                    _btnConnect.IsEnabled = true;
                    UpdateSimStatusLabel();
                    await DialogHelper.ShowMessageAsync(this, "NWPLC Connect Failed", "Connection Failed:\n" + res.ErrorMessage, isError: true);
                }
            }
            catch (Exception ex)
            {
                _btnConnect.IsEnabled = true;
                UpdateSimStatusLabel();
                await DialogHelper.ShowMessageAsync(this, "NWPLC Error", "Error creating connection:\n" + ex.Message, isError: true);
            }
        }

        private void BtnDisconnect_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            CloseSession();
            _rwControl.IsEnabled = false;
            _btnConnect.IsEnabled = true;
            _btnDisconnect.IsEnabled = false;
            SetConnectionInputsEnabled(true);
            UpdateSimStatusLabel();
        }

        private void UpdateSimStatusLabel()
        {
            if (_lblSimStatus == null)
            {
                return;
            }

            if (_plcClient is NetToCXSim.Core.OmronSimulatorEngine sim && sim.IsConnected)
            {
                _lblSimStatus.Text = "Status: Connected (" + sim.DetectedCpuType + ", PID: " + sim.ProcessId + ")";
                _lblSimStatus.Foreground = Brushes.ForestGreen;
            }
            else if (_plcClient is NWIdecWindLdrSimulator windLdr && windLdr.IsConnected)
            {
                _lblSimStatus.Text = "Status: Connected (" + windLdr.DetectedCpuType + ", PID: " + windLdr.ProcessId + ")";
                _lblSimStatus.Foreground = Brushes.ForestGreen;
            }
            else if (_plcClient is NWMachineExpertBasicSimulator m221 && m221.IsConnected)
            {
                _lblSimStatus.Text = "Status: Connected (M221, PID: " + m221.ProcessId + ")";
                _lblSimStatus.Foreground = Brushes.ForestGreen;
            }
            else if (_plcClient is NetToHaiwellHappy.Core.HaiwellSimulatorEngine haiwellSim && haiwellSim.IsConnected)
            {
                _lblSimStatus.Text = "Status: Connected (" + haiwellSim.DetectedCpuType + ", PID: " + haiwellSim.ProcessId + ")";
                _lblSimStatus.Foreground = Brushes.ForestGreen;
            }
            else if (_plcClient is NetToGXSim2.Core.GxSimulatorEngine gx2 && gx2.IsConnected)
            {
                _lblSimStatus.Text = "Status: Connected (" + gx2.ConnectedEngineName + ")";
                _lblSimStatus.Foreground = Brushes.ForestGreen;
            }
            else if (_plcClient is NetToGXSim3.Core.GxSimulatorEngine gx3 && gx3.IsConnected)
            {
                _lblSimStatus.Text = "Status: Connected (" + gx3.ConnectedEngineName + ")";
                _lblSimStatus.Foreground = Brushes.ForestGreen;
            }
            else
            {
                _lblSimStatus.Text = "Status: Disconnected";
                _lblSimStatus.Foreground = Brushes.Firebrick;
            }
        }

        private void SetConnectionInputsEnabled(bool enabled)
        {
            if (_txtIp != null) _txtIp.IsEnabled = enabled;
            if (_txtPort != null) _txtPort.IsEnabled = enabled;
            if (_txtConnTime != null) _txtConnTime.IsEnabled = enabled;
            if (_txtRecvTime != null) _txtRecvTime.IsEnabled = enabled;
            if (_txtStation != null) _txtStation.IsEnabled = enabled;
            if (_txtDestNode != null) _txtDestNode.IsEnabled = enabled;
            if (_txtSourceNode != null) _txtSourceNode.IsEnabled = enabled;
            if (_txtCpuNo != null) _txtCpuNo.IsEnabled = enabled;
            if (_chkUseUdp != null) _chkUseUdp.IsEnabled = enabled;
            if (_cmbOmronModel != null) _cmbOmronModel.IsEnabled = enabled;
            if (_cmbIdecMode != null) _cmbIdecMode.IsEnabled = enabled;
            if (_chkAddressFromZero != null) _chkAddressFromZero.IsEnabled = enabled;
            if (_cmbComPort != null) _cmbComPort.IsEnabled = enabled;
            if (_cmbBaudRate != null) _cmbBaudRate.IsEnabled = enabled;
            if (_cmbDataBits != null) _cmbDataBits.IsEnabled = enabled;
            if (_cmbParity != null) _cmbParity.IsEnabled = enabled;
            if (_cmbStopBits != null) _cmbStopBits.IsEnabled = enabled;
            if (_txtUsbPath != null) _txtUsbPath.IsEnabled = enabled;
        }

        private EndianFormat GetSelectedEndianFormat()
        {
            string txt = _cmbDataFormat?.SelectedItem?.ToString() ?? "CDAB";
            if (txt == "ABCD") return EndianFormat.ABCD;
            if (txt == "BADC") return EndianFormat.BADC;
            if (txt == "DCBA") return EndianFormat.DCBA;
            return EndianFormat.CDAB;
        }

        private OmronPlcModel GetSelectedOmronModel()
        {
            string txt = _cmbOmronModel?.SelectedItem?.ToString() ?? "CPSeries";
            if (txt == "CJSeries") return OmronPlcModel.CJSeries;
            if (txt == "CSSeries") return OmronPlcModel.CSSeries;
            return OmronPlcModel.CPSeries;
        }

        private IPlcClient CreateConfiguredPlcClient()
        {
            string ip = (_txtIp?.Text ?? "127.0.0.1").Trim();
            int port = 502;
            if (_txtPort != null) int.TryParse((_txtPort.Text ?? "502").Trim(), out port);
            int connTimeout = 3000;
            if (_txtConnTime != null) int.TryParse((_txtConnTime.Text ?? "3000").Trim(), out connTimeout);
            int recvTimeout = 3000;
            if (_txtRecvTime != null) int.TryParse((_txtRecvTime.Text ?? "3000").Trim(), out recvTimeout);
            byte station = 1;
            if (_txtStation != null) byte.TryParse((_txtStation.Text ?? "1").Trim(), out station);
            byte dstNode = 0;
            if (_txtDestNode != null) byte.TryParse((_txtDestNode.Text ?? "0").Trim(), out dstNode);
            byte srcNode = 1;
            if (_txtSourceNode != null) byte.TryParse((_txtSourceNode.Text ?? "1").Trim(), out srcNode);

            bool autoReconnect = _chkAutoReconnect?.IsChecked == true;
            OmronPlcModel omronModel = GetSelectedOmronModel();

            IPlcClient client;

            if (_protocolKey == "Modbus Tcp")
            {
                bool zeroBased = _chkAddressFromZero?.IsChecked == true;
                client = new NWModbusTcp(ip, port, station, zeroBased, autoReconnect);
                client.ByteOrder = GetSelectedEndianFormat();
            }
            else if (_protocolKey == "Modbus RTU over TCP")
            {
                bool zeroBased = _chkAddressFromZero?.IsChecked == true;
                client = new NWModbusRTUOverTCP(ip, port, station, zeroBasedAddressing: zeroBased);
                client.AutoReconnect = autoReconnect;
                client.ByteOrder = GetSelectedEndianFormat();
            }
            else if (_protocolKey == "Modbus Serial Rtu")
            {
                string com = _cmbComPort?.SelectedItem?.ToString() ?? "COM1";
                int baud = 9600;
                if (_cmbBaudRate?.SelectedItem != null)
                {
                    int.TryParse(_cmbBaudRate.SelectedItem.ToString(), out baud);
                }
                int dataBits = 8;
                if (_cmbDataBits?.SelectedItem != null)
                {
                    int.TryParse(_cmbDataBits.SelectedItem.ToString(), out dataBits);
                }
                Parity parity = Parity.None;
                if (_cmbParity?.SelectedItem != null)
                {
                    parity = (Parity)Enum.Parse(typeof(Parity), _cmbParity.SelectedItem.ToString() ?? "None");
                }
                StopBits stopBits = StopBits.One;
                if (_cmbStopBits?.SelectedItem != null)
                {
                    stopBits = (StopBits)Enum.Parse(typeof(StopBits), _cmbStopBits.SelectedItem.ToString() ?? "One");
                }
                bool zeroBased = _chkAddressFromZero?.IsChecked == true;
                NWModbusRTU serialClient = new NWModbusRTU(
                    com, baud, station, parity, dataBits, stopBits, zeroBased, autoReconnect);
                serialClient.ByteOrder = GetSelectedEndianFormat();
                client = serialClient;
            }
            else if (_protocolKey == "Haiwell Tcp")
            {
                client = new NWHaiwellTcp(ip, port, station, autoReconnect);
            }
            else if (_protocolKey == "Haiwell Serial Rtu")
            {
                string com = _cmbComPort?.SelectedItem?.ToString() ?? "COM1";
                int baud = int.Parse(_cmbBaudRate?.SelectedItem?.ToString() ?? "19200");
                int dataBits = int.Parse(_cmbDataBits?.SelectedItem?.ToString() ?? "8");
                Parity parity = (Parity)Enum.Parse(typeof(Parity), _cmbParity?.SelectedItem?.ToString() ?? "None");
                StopBits stopBits = (StopBits)Enum.Parse(typeof(StopBits), _cmbStopBits?.SelectedItem?.ToString() ?? "Two");
                client = new NWHaiwellSerial(com, baud, station, parity, dataBits, stopBits, autoReconnect);
            }
            else if (_protocolKey == "Omron Fins Tcp")
            {
                client = new NWOmronFinsTcp(ip, port, dstNode, srcNode, autoReconnect, omronModel);
            }
            else if (_protocolKey == "Omron Fins Udp")
            {
                client = new NWOmronFinsUdp(ip, port, dstNode, srcNode, autoReconnect, omronModel);
            }
            else if (_protocolKey == "Omron HostLink Serial")
            {
                string com = _cmbComPort?.SelectedItem?.ToString() ?? "COM1";
                int baud = int.Parse(_cmbBaudRate?.SelectedItem?.ToString() ?? "9600");
                int dataBits = int.Parse(_cmbDataBits?.SelectedItem?.ToString() ?? "7");
                Parity parity = (Parity)Enum.Parse(typeof(Parity), _cmbParity?.SelectedItem?.ToString() ?? "Even");
                StopBits stopBits = (StopBits)Enum.Parse(typeof(StopBits), _cmbStopBits?.SelectedItem?.ToString() ?? "Two");
                client = new NWOmronSerial(com, baud, parity, dataBits, stopBits, station, autoReconnect, omronModel);
            }
            else if (_protocolKey == "Omron CP Usb Direct")
            {
                string usbPath = (_txtUsbPath?.Text ?? @"\\.\OmronUsb0").Trim();
                client = new NWOmronUsb(usbPath, 0, 1, autoReconnect);
            }
            else if (_protocolKey == "NetToCXSim.Core")
            {
                client = new NetToCXSim.Core.OmronSimulatorEngine();
                client.AutoReconnect = autoReconnect;
            }
            else if (_protocolKey == "NetToIDECWindldr.Core")
            {
                client = new NWIdecWindLdrSimulator();
                client.AutoReconnect = autoReconnect;
            }
            else if (_protocolKey == "NetToMachineExpertBasic.Core")
            {
                client = new NWMachineExpertBasicSimulator();
                client.AutoReconnect = autoReconnect;
            }
            else if (_protocolKey == "NetToHaiwellHappy.Core")
            {
                client = new NetToHaiwellHappy.Core.HaiwellSimulatorEngine();
                client.AutoReconnect = autoReconnect;
            }
            else if (_protocolKey == "FX5U Ethernet")
            {
                client = new NWMitsubishiFX5UEthernet(ip, port, autoReconnect);
            }
            else if (_protocolKey == "FX3U Ethernet")
            {
                client = new NWMitsubishiFX3UEthernet(ip, port, autoReconnect);
            }
            else if (_protocolKey == "QJ71E71 Ethernet" || _protocolKey == "MELSEC-Q Ethernet")
            {
                bool isUdp = false;
                if (_chkUseUdp != null && _chkUseUdp.IsChecked == true)
                {
                    isUdp = true;
                }
                ushort destModuleIo = ResolveDestinationModuleIoFromCpuNo(_txtCpuNo?.Text);
                if (_protocolKey == "MELSEC-Q Ethernet")
                {
                    NWMitsubishiMelsecQ qClient = new NWMitsubishiMelsecQ(ip, port, autoReconnect);
                    qClient.UseUDP = isUdp;
                    qClient.NetworkNumber = 0;
                    qClient.PcNumber = 0xFF;
                    qClient.DestinationModuleIo = destModuleIo;
                    client = qClient;
                }
                else
                {
                    NWMitsubishiQJ71E71Ethernet qClient = new NWMitsubishiQJ71E71Ethernet(ip, port, autoReconnect);
                    qClient.UseUDP = isUdp;
                    qClient.NetworkNumber = 0;
                    qClient.PcNumber = 0xFF;
                    qClient.DestinationModuleIo = destModuleIo;
                    client = qClient;
                }
            }
            else if (_protocolKey == "NetToGXSim2.Core")
            {
                client = new NetToGXSim2.Core.GxSimulatorEngine();
                client.AutoReconnect = autoReconnect;
            }
            else if (_protocolKey == "NetToGXSim3.Core")
            {
                client = new NetToGXSim3.Core.GxSimulatorEngine();
                client.AutoReconnect = autoReconnect;
            }
            else if (_protocolKey == "Keyence Kv Tcp")
            {
                client = new NWKeyenceTcp(ip, port, autoReconnect);
            }
            else if (_protocolKey == "Keyence Kv Udp")
            {
                client = new NWKeyenceUdp(ip, port, autoReconnect);
            }
            else if (_protocolKey == "IDEC FC6A Tcp")
            {
                client = new NWIdecFC6ATcp(ip, port, station, autoReconnect);
            }
            else if (_protocolKey == "IDEC MicroSmart Tcp")
            {
                client = new NWIdecMicroSmartTcp(ip, port, station, autoReconnect);
            }
            else if (_protocolKey == "IDEC Micro Tcp")
            {
                client = new NWIdecMicroTcp(ip, port, station, autoReconnect);
            }
            else if (_protocolKey == "NWDeltaDVPEthernet")
            {
                client = new NWDeltaDVPEthernet(ip, port: port, stationId: station);
                client.AutoReconnect = autoReconnect;
            }
            else if (_protocolKey == "Schneider M221 Tcp")
            {
                client = new NWSchneiderM221Tcp(ip, port, station, autoReconnect);
            }
            else if (_protocolKey == "Schneider M241 Tcp")
            {
                client = new NWSchneiderM241Tcp(ip, port, station, autoReconnect);
            }
            else if (_protocolKey == "Schneider M251 Tcp")
            {
                client = new NWSchneiderM251Tcp(ip, port, station, autoReconnect);
            }
            else if (_protocolKey == "Siemens S7 Tcp")
            {
                int rack = 0;
                if (_txtRack != null)
                {
                    int.TryParse((_txtRack.Text ?? "0").Trim(), out rack);
                }

                int slot = 1;
                if (_txtSlot != null)
                {
                    int.TryParse((_txtSlot.Text ?? "1").Trim(), out slot);
                }

                client = new NWSiemensS7Tcp(ip, port, rack, slot, autoReconnect);
            }
            else
            {
                client = new NWModbusTcp(ip, port, station, false, autoReconnect);
            }

            client.ConnectTimeout = connTimeout;
            client.ReceiveTimeout = recvTimeout;
            return client;
        }

        #region Bottom How-To Reference (1. Connect, 2. Read, 3. Write, 4. Address List)

        private Border BuildHowToBottomPanel()
        {
            Border outer = new Border
            {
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
                Text = "How To & Protocol Reference (" + _protocolKey + ")",
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(46, 77, 123)),
                Margin = new Thickness(2, 0, 0, 4)
            };
            DockPanel.SetDock(title, Dock.Top);
            dock.Children.Add(title);

            TabControl tabHowTo = new TabControl { FontSize = 12 };

            _txtHowToConnect = CreateCodeViewTextBox(out Control connectContent);
            _txtHowToRead = CreateCodeViewTextBox(out Control readContent);
            _txtHowToWrite = CreateCodeViewTextBox(out Control writeContent);

            ScrollViewer addrScroll = new ScrollViewer();
            _pnlAddressRows = new StackPanel { Spacing = 1, Background = Brushes.White };
            addrScroll.Content = _pnlAddressRows;

            tabHowTo.Items.Add(new TabItem { Header = "1. Connect", FontSize = 12, Content = connectContent });
            tabHowTo.Items.Add(new TabItem { Header = "2. Read", FontSize = 12, Content = readContent });
            tabHowTo.Items.Add(new TabItem { Header = "3. Write", FontSize = 12, Content = writeContent });
            tabHowTo.Items.Add(new TabItem { Header = "4. Address List", FontSize = 12, Content = addrScroll });

            dock.Children.Add(tabHowTo);
            outer.Child = dock;
            return outer;
        }

        private TextBox CreateCodeViewTextBox(out Control container)
        {
            DockPanel dock = new DockPanel();

            TextBox txtCode = new TextBox
            {
                AcceptsReturn = true,
                IsReadOnly = true,
                TextWrapping = TextWrapping.NoWrap,
                Background = new SolidColorBrush(Color.FromRgb(252, 253, 255)),
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                FontFamily = new FontFamily("Consolas, Courier New, monospace"),
                FontSize = 12,
                VerticalContentAlignment = VerticalAlignment.Top
            };

            Button btnCopy = new Button
            {
                Content = "Copy Code",
                Width = 90,
                Height = 28,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            btnCopy.Click += async (s, e) =>
            {
                TopLevel? top = TopLevel.GetTopLevel(this);
                if (top != null && top.Clipboard != null && !string.IsNullOrEmpty(txtCode.Text))
                {
                    await top.Clipboard.SetTextAsync(txtCode.Text);
                    await DialogHelper.ShowMessageAsync(this, "Copy Code", "C# example code copied to Clipboard!");
                }
            };

            DockPanel.SetDock(btnCopy, Dock.Right);
            dock.Children.Add(btnCopy);
            dock.Children.Add(txtCode);
            container = dock;
            return txtCode;
        }

        private void PopulateHowToTabs()
        {
            if (_txtHowToConnect == null)
            {
                return;
            }

            string ip = (_txtIp?.Text ?? "127.0.0.1").Trim();
            string port = (_txtPort?.Text ?? "502").Trim();
            string station = (_txtStation?.Text ?? "1").Trim();
            string dstNode = (_txtDestNode?.Text ?? "0").Trim();
            string srcNode = (_txtSourceNode?.Text ?? "1").Trim();
            string connTime = (_txtConnTime?.Text ?? "3000").Trim();
            string recvTime = (_txtRecvTime?.Text ?? "3000").Trim();
            string autoRecStr = "false";
            if (_chkAutoReconnect?.IsChecked == true)
            {
                autoRecStr = "true";
            }

            string className = "NWModbusTcp";
            string ctorArgs = "\"" + ip + "\", port: " + port + ", slaveId: " + station;
            string extraProps = "plc.AutoReconnect = " + autoRecStr + ";\nplc.ConnectTimeout = " + connTime + ";\nplc.ReceiveTimeout = " + recvTime + ";";
            string bitAddr = "0x1";
            string wordAddr = "4x1";
            string floatAddr = "4x10";
            string strAddr = "4x20";
            bool hasMultiSlaveExample = true;

            if (_protocolKey == "Modbus Tcp")
            {
                string zeroBasedStr = _chkAddressFromZero?.IsChecked == true ? "true" : "false";
                string endianStr = _cmbDataFormat?.SelectedItem?.ToString() ?? "CDAB";
                className = "NWModbusTcp";
                ctorArgs = "\"" + ip + "\", port: " + port + ", slaveId: " + station + ", zeroBasedAddressing: " + zeroBasedStr;
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";\nplc.ConnectTimeout = " + connTime + ";\nplc.ReceiveTimeout = " + recvTime + ";\nplc.ByteOrder = EndianFormat." + endianStr + ";";
            }
            else if (_protocolKey == "Modbus RTU over TCP")
            {
                string zeroBasedStr = "false";
                if (_chkAddressFromZero?.IsChecked == true) zeroBasedStr = "true";
                string endianStr = _cmbDataFormat?.SelectedItem?.ToString() ?? "CDAB";
                className = "NWModbusRTUOverTCP";
                ctorArgs = "\"" + ip + "\", port: " + port + ", slaveId: " + station +
                    ", zeroBasedAddressing: " + zeroBasedStr;
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";\nplc.ConnectTimeout = " + connTime +
                    ";\nplc.ReceiveTimeout = " + recvTime + ";\nplc.ByteOrder = EndianFormat." + endianStr + ";";
            }
            else if (_protocolKey == "Modbus Serial Rtu")
            {
                string com = _cmbComPort?.SelectedItem?.ToString() ?? "COM1";
                string baud = _cmbBaudRate?.SelectedItem?.ToString() ?? "9600";
                string dBits = _cmbDataBits?.SelectedItem?.ToString() ?? "8";
                string par = _cmbParity?.SelectedItem?.ToString() ?? "None";
                string sBits = _cmbStopBits?.SelectedItem?.ToString() ?? "One";
                string zeroBasedStr = _chkAddressFromZero?.IsChecked == true ? "true" : "false";
                string endianStr = _cmbDataFormat?.SelectedItem?.ToString() ?? "CDAB";
                className = "NWModbusRTU";
                ctorArgs = "\"" + com + "\", baudRate: " + baud + ", slaveId: " + station +
                    ", Parity." + par + ", dataBits: " + dBits + ", StopBits." + sBits +
                    ", zeroBasedAddressing: " + zeroBasedStr;
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";\nplc.ReceiveTimeout = " + recvTime + ";\nplc.ByteOrder = EndianFormat." + endianStr + ";";
                bitAddr = "0x1"; wordAddr = "4x1"; floatAddr = "4x10"; strAddr = "4x20";
            }
            else if (_protocolKey == "Haiwell Tcp")
            {
                className = "NWHaiwellTcp";
                ctorArgs = "\"" + ip + "\", port: " + port + ", stationId: " + station;
                bitAddr = "M0"; wordAddr = "V0"; floatAddr = "V10"; strAddr = "V20";
            }
            else if (_protocolKey == "Haiwell Serial Rtu")
            {
                string com = _cmbComPort?.SelectedItem?.ToString() ?? "COM1";
                string baud = _cmbBaudRate?.SelectedItem?.ToString() ?? "19200";
                string dBits = _cmbDataBits?.SelectedItem?.ToString() ?? "8";
                string par = _cmbParity?.SelectedItem?.ToString() ?? "None";
                string sBits = _cmbStopBits?.SelectedItem?.ToString() ?? "Two";
                className = "NWHaiwellSerial";
                ctorArgs = "\"" + com + "\", baudRate: " + baud + ", stationId: " + station + ", Parity." + par + ", dataBits: " + dBits + ", StopBits." + sBits;
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";\nplc.ReceiveTimeout = " + recvTime + ";";
                bitAddr = "M0"; wordAddr = "V0"; floatAddr = "V10"; strAddr = "V20";
            }
            else if (_protocolKey == "Omron Fins Tcp")
            {
                string modelStr = _cmbOmronModel?.SelectedItem?.ToString() ?? "CPSeries";
                className = "NWOmronFinsTcp";
                ctorArgs = "\"" + ip + "\", port: " + port + ", destinationNode: " + dstNode + ", sourceNode: " + srcNode + ", model: OmronPlcModel." + modelStr;
                bitAddr = "W0.00"; wordAddr = "D0"; floatAddr = "D10"; strAddr = "D20"; hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "Omron Fins Udp")
            {
                string modelStr = _cmbOmronModel?.SelectedItem?.ToString() ?? "CPSeries";
                className = "NWOmronFinsUdp";
                ctorArgs = "\"" + ip + "\", port: " + port + ", destinationNode: " + dstNode + ", sourceNode: " + srcNode + ", model: OmronPlcModel." + modelStr;
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";\nplc.ReceiveTimeout = " + recvTime + ";";
                bitAddr = "W0.00"; wordAddr = "D0"; floatAddr = "D10"; strAddr = "D20"; hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "Omron HostLink Serial")
            {
                string com = _cmbComPort?.SelectedItem?.ToString() ?? "COM1";
                string baud = _cmbBaudRate?.SelectedItem?.ToString() ?? "9600";
                string dBits = _cmbDataBits?.SelectedItem?.ToString() ?? "7";
                string par = _cmbParity?.SelectedItem?.ToString() ?? "Even";
                string sBits = _cmbStopBits?.SelectedItem?.ToString() ?? "Two";
                string modelStr = _cmbOmronModel?.SelectedItem?.ToString() ?? "CPSeries";
                className = "NWOmronSerial";
                ctorArgs = "\"" + com + "\", baudRate: " + baud + ", Parity." + par + ", dataBits: " + dBits + ", StopBits." + sBits + ", unitNumber: " + station + ", model: OmronPlcModel." + modelStr;
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";\nplc.ReceiveTimeout = " + recvTime + ";";
                bitAddr = "CIO0.00"; wordAddr = "D0"; floatAddr = "D10"; strAddr = "D20";
            }
            else if (_protocolKey == "Omron CP Usb Direct")
            {
                string usbPath = (_txtUsbPath?.Text ?? @"\\.\OmronUsb0").Trim();
                className = "NWOmronUsb";
                ctorArgs = "@\"" + usbPath + "\", destinationNode: 0, sourceNode: 1";
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";\nplc.ReceiveTimeout = " + recvTime + ";";
                bitAddr = "W0.00"; wordAddr = "D0"; floatAddr = "D10"; strAddr = "D20"; hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "NetToCXSim.Core")
            {
                className = "NetToCXSim.Core.OmronSimulatorEngine";
                ctorArgs = "";
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";";
                bitAddr = "W0.00"; wordAddr = "D0"; floatAddr = "D10"; strAddr = "D20"; hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "NetToIDECWindldr.Core")
            {
                className = "NWIdecWindLdrSimulator";
                ctorArgs = "";
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";";
                bitAddr = "M0"; wordAddr = "D0"; floatAddr = "D10"; strAddr = "D20"; hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "NetToMachineExpertBasic.Core")
            {
                className = "NWMachineExpertBasicSimulator";
                ctorArgs = "";
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";";
                bitAddr = "%M0"; wordAddr = "%MW0"; floatAddr = "%MW10"; strAddr = "%MW20"; hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "NetToHaiwellHappy.Core")
            {
                className = "NetToHaiwellHappy.Core.HaiwellSimulatorEngine";
                ctorArgs = "";
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";";
                bitAddr = "M0"; wordAddr = "V0"; floatAddr = "V10"; strAddr = "V20"; hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "FX5U Ethernet")
            {
                string fxByteOrder = "ABCD";
                if (_cmbDataFormat != null && _cmbDataFormat.SelectedItem != null)
                {
                    fxByteOrder = _cmbDataFormat.SelectedItem.ToString() ?? "ABCD";
                }
                className = "NWMitsubishiFX5UEthernet";
                ctorArgs = "\"" + ip + "\", port: " + port;
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";\nplc.ConnectTimeout = " + connTime + ";\nplc.ReceiveTimeout = " + recvTime + ";\nplc.ByteOrder = EndianFormat." + fxByteOrder + ";";
                bitAddr = "M0"; wordAddr = "D0"; floatAddr = "D10"; strAddr = "D20"; hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "FX3U Ethernet")
            {
                string fxByteOrder = "ABCD";
                if (_cmbDataFormat != null && _cmbDataFormat.SelectedItem != null)
                {
                    fxByteOrder = _cmbDataFormat.SelectedItem.ToString() ?? "ABCD";
                }
                className = "NWMitsubishiFX3UEthernet";
                ctorArgs = "\"" + ip + "\", port: " + port;
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";\nplc.ConnectTimeout = " + connTime + ";\nplc.ReceiveTimeout = " + recvTime + ";\nplc.ByteOrder = EndianFormat." + fxByteOrder + ";";
                bitAddr = "M0"; wordAddr = "D0"; floatAddr = "D10"; strAddr = "D20"; hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "QJ71E71 Ethernet" || _protocolKey == "MELSEC-Q Ethernet")
            {
                string qByteOrder = "ABCD";
                if (_cmbDataFormat != null && _cmbDataFormat.SelectedItem != null)
                {
                    qByteOrder = _cmbDataFormat.SelectedItem.ToString() ?? "ABCD";
                }
                string isUdpStr = "false";
                if (_chkUseUdp != null && _chkUseUdp.IsChecked == true)
                {
                    isUdpStr = "true";
                }
                if (_protocolKey == "MELSEC-Q Ethernet")
                {
                    className = "NWMitsubishiMelsecQ";
                }
                else
                {
                    className = "NWMitsubishiQJ71E71Ethernet";
                }
                ushort destIo = ResolveDestinationModuleIoFromCpuNo(_txtCpuNo?.Text);
                ctorArgs = "\"" + ip + "\", port: " + port;
                extraProps =
                    "plc.UseUDP = " + isUdpStr + "; // false = TCP, true = UDP\n" +
                    "plc.NetworkNumber = 0;\n" +
                    "plc.PcNumber = 0xFF;\n" +
                    "plc.DestinationModuleIo = 0x" + destIo.ToString("X4") + ";\n" +
                    "plc.AutoReconnect = " + autoRecStr + ";\n" +
                    "plc.ConnectTimeout = " + connTime + ";\n" +
                    "plc.ReceiveTimeout = " + recvTime + ";\n" +
                    "plc.ByteOrder = EndianFormat." + qByteOrder + ";";
                bitAddr = "M0"; wordAddr = "D0"; floatAddr = "D10"; strAddr = "D20"; hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "NetToGXSim2.Core")
            {
                className = "NetToGXSim2.Core.GxSimulatorEngine";
                ctorArgs = "";
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";";
                bitAddr = "M0"; wordAddr = "D0"; floatAddr = "D10"; strAddr = "D20"; hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "NetToGXSim3.Core")
            {
                className = "NetToGXSim3.Core.GxSimulatorEngine";
                ctorArgs = "";
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";";
                bitAddr = "M0"; wordAddr = "D0"; floatAddr = "D10"; strAddr = "D20"; hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "Keyence Kv Tcp")
            {
                className = "NWKeyenceTcp";
                ctorArgs = "\"" + ip + "\", port: " + port;
                bitAddr = "MR0"; wordAddr = "DM100"; floatAddr = "DM110"; strAddr = "DM120"; hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "Keyence Kv Udp")
            {
                className = "NWKeyenceUdp";
                ctorArgs = "\"" + ip + "\", port: " + port;
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";\nplc.ReceiveTimeout = " + recvTime + ";";
                bitAddr = "MR0"; wordAddr = "DM100"; floatAddr = "DM110"; strAddr = "DM120"; hasMultiSlaveExample = false;
            }
            else if (_protocolKey.StartsWith("IDEC", StringComparison.OrdinalIgnoreCase))
            {
                if (_protocolKey == "IDEC MicroSmart Tcp") className = "NWIdecMicroSmartTcp";
                else if (_protocolKey == "IDEC Micro Tcp") className = "NWIdecMicroTcp";
                else className = "NWIdecFC6ATcp";
                ctorArgs = "\"" + ip + "\", port: " + port + ", stationId: " + station;
                bitAddr = "M0"; wordAddr = "D100"; floatAddr = "D110"; strAddr = "D120";
            }
            else if (_protocolKey.StartsWith("Schneider", StringComparison.OrdinalIgnoreCase))
            {
                if (_protocolKey == "Schneider M241 Tcp") className = "NWSchneiderM241Tcp";
                else if (_protocolKey == "Schneider M251 Tcp") className = "NWSchneiderM251Tcp";
                else className = "NWSchneiderM221Tcp";
                ctorArgs = "\"" + ip + "\", port: " + port + ", unitId: " + station;
                bitAddr = "%M0"; wordAddr = "%MW0"; floatAddr = "%MW10"; strAddr = "%MW20";
            }
            else if (_protocolKey == "NWDeltaDVPEthernet")
            {
                className = "NWDeltaDVPEthernet";
                ctorArgs = "\"" + ip + "\", port: " + port + ", stationId: " + station;
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";\nplc.ConnectTimeout = " + connTime + ";\nplc.ReceiveTimeout = " + recvTime + ";";
                bitAddr = "M0";
                wordAddr = "D0";
                floatAddr = "D10";
                strAddr = "D20";
                hasMultiSlaveExample = true;
            }
            else if (_protocolKey == "Siemens S7 Tcp")
            {
                string rackStr = (_txtRack?.Text ?? "0").Trim();
                string slotStr = (_txtSlot?.Text ?? "1").Trim();
                className = "NWSiemensS7Tcp";
                ctorArgs = "\"" + ip + "\", port: " + port + ", rack: " + rackStr + ", slot: " + slotStr;
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";\nplc.ConnectTimeout = " + connTime + ";\nplc.ReceiveTimeout = " + recvTime + "; // Default ByteOrder: EndianFormat.ABCD (S7 big-endian)";
                bitAddr = "M0.0"; wordAddr = "MW100"; floatAddr = "MD200"; strAddr = "DB1.DBB20";
                hasMultiSlaveExample = false;
            }

            string plcDeclType = "IPlcClient";
            if (_protocolKey == "QJ71E71 Ethernet" || _protocolKey == "MELSEC-Q Ethernet")
            {
                plcDeclType = "var";
            }

            _txtHowToConnect.Text =
                "// ==========================================================================\n" +
                "// HOW TO CONNECT (" + _protocolKey + ")\n" +
                "// ==========================================================================\n" +
                "using NWPLC;\n\n" +
                plcDeclType + " plc = new " + className + "(" + ctorArgs + ");\n" +
                extraProps + "\n\n" +
                "var connRes = await plc.ConnectAsync();\n" +
                "if (!connRes.IsSuccess)\n" +
                "{\n" +
                "    Console.WriteLine(\"Connect Failed: \" + connRes.ErrorMessage);\n" +
                "    return;\n" +
                "}\n\n" +
                "await plc.DisconnectAsync();";

            string stringReadBlock;
            if (_protocolKey == "Siemens S7 Tcp")
            {
                stringReadBlock =
                    "// --- STRING READ (S7 STRING: length = maximum characters, 2-byte [max][actual] header parsed by driver) ---\n" +
                    "var rStr = await plc.ReadStringAsync(\"" + strAddr + "\", length: 20, encoding: Encoding.ASCII);\n\n" +
                    "if (rStr.IsSuccess)\n{\n    Console.WriteLine(\"String: \" + rStr.Data);\n}\nelse\n{\n    Console.WriteLine(\"String Read Error: \" + rStr.ErrorMessage);\n}\n\n";
            }
            else
            {
                stringReadBlock =
                    "// --- STRING READ (length = number of 16-bit registers to read) ---\n" +
                    "// 1) 1 register = 1 character -> length: 5 reads up to 5 characters.\n" +
                    "var rStr1Ch     = await plc.ReadStringAsync(\"" + strAddr + "\", length: 5, dataFormat: StringDataFormat.OneRegisterIs1Character, encoding: Encoding.ASCII);\n" +
                    "// 2) 1 register = 2 characters (non-swap) -> length: 5 reads up to 10 characters.\n" +
                    "var rStr2Ch     = await plc.ReadStringAsync(\"" + strAddr + "\", length: 5, dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap, encoding: Encoding.ASCII);\n" +
                    "// 3) 1 register = 2 characters (swap) -> length: 5 reads up to 10 characters.\n" +
                    "var rStr2ChSwap = await plc.ReadStringAsync(\"" + strAddr + "\", length: 5, dataFormat: StringDataFormat.OneRegisterIs2CharacterSwap, encoding: Encoding.ASCII);\n\n";
            }

            string readSnippet =
                "// ==========================================================================\n" +
                "// HOW TO READ DATA (" + _protocolKey + ")\n" +
                "// ==========================================================================\n\n" +
                "// --- A. SINGLE READ (Sync & Async) ---\n" +
                "var rBit = await plc.ReadBoolAsync(\"" + bitAddr + "\");\n" +
                "var rI16 = await plc.ReadInt16Async(\"" + wordAddr + "\");\n" +
                "var rU16 = await plc.ReadUInt16Async(\"" + wordAddr + "\");\n" +
                "var rI32 = await plc.ReadInt32Async(\"" + wordAddr + "\");\n" +
                "var rFlt = await plc.ReadFloatAsync(\"" + floatAddr + "\");\n\n" +
                stringReadBlock +
                "if (rI16.IsSuccess)\n{\n    Console.WriteLine(\"Value: \" + rI16.Data);\n}\nelse\n{\n    Console.WriteLine(\"Error: \" + rI16.ErrorMessage);\n}\n\n" +
                "// --- B. MULTIPLE / BATCH READ (always pass quantity: by name) ---\n" +
                "var batchWords  = await plc.ReadInt16Async(\"" + wordAddr + "\", quantity: 10);\n" +
                "var batchFloats = await plc.ReadFloatAsync(\"" + floatAddr + "\", quantity: 5);";

            if (hasMultiSlaveExample)
            {
                readSnippet += "\n\n// --- C. MULTI-SLAVE OVERRIDE ---\nvar slave2Data = await plc.ReadFloatAsync(\"" + floatAddr + "\", quantity: 3, slaveId: 2);";
            }
            else if (_protocolKey == "QJ71E71 Ethernet" || _protocolKey == "MELSEC-Q Ethernet")
            {
                readSnippet +=
                    "\n\n// --- C. MULTI-CPU READ (e.g., CPU No 2 -> DestinationModuleIo = 0x03E1) ---\n" +
                    "plc.DestinationModuleIo = 0x03E1; // CPU 1 = 0x03E0, CPU 2 = 0x03E1, CPU 3 = 0x03E2, CPU 4 = 0x03E3\n" +
                    "var cpu2Val = await plc.ReadInt16Async(\"" + wordAddr + "\");";
            }
            _txtHowToRead.Text = readSnippet;

            string stringWriteBlock;
            if (_protocolKey == "Siemens S7 Tcp")
            {
                stringWriteBlock =
                    "// --- STRING WRITE (S7 STRING: characterLength = capacity; header [max][actual] written, rest padded 0x00) ---\n" +
                    "var wStr = await plc.WriteStringAsync(\"" + strAddr + "\", \"HELLO\", characterLength: 20, dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap, encoding: Encoding.ASCII);\n\n" +
                    "if (!wStr.IsSuccess)\n{\n    Console.WriteLine(\"String Write Error: \" + wStr.ErrorMessage);\n}\n\n";
            }
            else
            {
                stringWriteBlock =
                    "// --- STRING WRITE (characterLength = total PLC field width; remaining bytes padded with 0x00) ---\n" +
                    "// 1) 1 register = 1 character -> characterLength: 5 writes 5 registers (read back with length: 5).\n" +
                    "var wStr1Ch     = await plc.WriteStringAsync(\"" + strAddr + "\", \"HELLO\", characterLength: 5, dataFormat: StringDataFormat.OneRegisterIs1Character, encoding: Encoding.ASCII);\n" +
                    "// 2) 1 register = 2 characters (non-swap) -> characterLength: 10 writes 5 registers (read back with length: 5).\n" +
                    "var wStr2Ch     = await plc.WriteStringAsync(\"" + strAddr + "\", \"HELLO\", characterLength: 10, dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap, encoding: Encoding.ASCII);\n" +
                    "// 3) 1 register = 2 characters (swap) -> characterLength: 10 writes 5 registers (read back with length: 5).\n" +
                    "var wStr2ChSwap = await plc.WriteStringAsync(\"" + strAddr + "\", \"HELLO\", characterLength: 10, dataFormat: StringDataFormat.OneRegisterIs2CharacterSwap, encoding: Encoding.ASCII);\n\n";
            }

            string writeSnippet =
                "// ==========================================================================\n" +
                "// HOW TO WRITE DATA (" + _protocolKey + ")\n" +
                "// ==========================================================================\n\n" +
                "// --- A. SINGLE WRITE ---\n" +
                "var wBit = await plc.WriteBoolAsync(\"" + bitAddr + "\", true);\n" +
                "var wI16 = await plc.WriteInt16Async(\"" + wordAddr + "\", 1234);\n" +
                "var wI32 = await plc.WriteInt32Async(\"" + wordAddr + "\", 100000);\n" +
                "var wFlt = await plc.WriteFloatAsync(\"" + floatAddr + "\", 230.5f);\n\n" +
                stringWriteBlock +
                "// --- B. BATCH ARRAY WRITE ---\n" +
                "var wArrBit = await plc.WriteBoolAsync(\"" + bitAddr + "\", new bool[] { true, false, true });\n" +
                "var wArrI16 = await plc.WriteInt16Async(\"" + wordAddr + "\", new short[] { 10, 20, 30, 40 });";

            if (hasMultiSlaveExample)
            {
                writeSnippet += "\n\n// --- C. MULTI-SLAVE OVERRIDE ---\nvar wSlave2 = await plc.WriteInt16Async(\"" + wordAddr + "\", 500, slaveId: 2);";
            }
            else if (_protocolKey == "QJ71E71 Ethernet" || _protocolKey == "MELSEC-Q Ethernet")
            {
                writeSnippet +=
                    "\n\n// --- C. MULTI-CPU WRITE (e.g., CPU No 2 -> DestinationModuleIo = 0x03E1) ---\n" +
                    "plc.DestinationModuleIo = 0x03E1; // CPU 1 = 0x03E0, CPU 2 = 0x03E1, CPU 3 = 0x03E2, CPU 4 = 0x03E3\n" +
                    "var wCpu2 = await plc.WriteInt16Async(\"" + wordAddr + "\", 500);";
            }
            _txtHowToWrite.Text = writeSnippet;

            PopulateAddressListRows();
        }

        private void PopulateAddressListRows()
        {
            _pnlAddressRows.Children.Clear();
            AddAddressRow("Memory / Area", "Prefix / Format", "Example", "Data Type", "Access", "Description", isHeader: true);

            List<string[]> rows = new List<string[]>();
            if (_protocolKey == "Modbus Tcp")
            {
                rows.Add(new[] { "Coil (0x)", "0x / 00001", "0x1, 00001", "Bit (Bool)", "R/W", "FC01 Read, FC05/FC15 Write Coils" });
                rows.Add(new[] { "Discrete Input (1x)", "1x / 10001", "1x1, 10001", "Bit (Bool)", "R", "FC02 Read Discrete Inputs" });
                rows.Add(new[] { "Input Register (3x)", "3x / 30001", "3x1, 30001", "Word / Float", "R", "FC04 Read Input Registers" });
                rows.Add(new[] { "Holding Register (4x)", "4x / 40001", "4x1, 40001", "Word / Float / String", "R/W", "FC03 Read, FC06/FC16 Write" });
                rows.Add(new[] { "Holding Bit (4x.b)", "4x.bit", "4x1.5", "Bit (Bool)", "R/W", "Bit 0..15 in Holding Register" });
                rows.Add(new[] { "Multi-Slave Prefix", "<id>#<addr>", "2#4x1, s=3;4x10", "Any", "R/W", "Route to specific RS-485 Slave ID" });
            }
            else if (_protocolKey == "Modbus RTU over TCP")
            {
                rows.Add(new[] { "Coil (0x)", "0x / 00001", "0x1, 00001", "Bit (Bool)", "R/W", "FC01 Read, FC05/FC15 Write Coils" });
                rows.Add(new[] { "Discrete Input (1x)", "1x / 10001", "1x1, 10001", "Bit (Bool)", "R", "FC02 Read Discrete Inputs" });
                rows.Add(new[] { "Input Register (3x)", "3x / 30001", "3x1, 30001", "Word / Float", "R", "FC04 Read Input Registers" });
                rows.Add(new[] { "Holding Register (4x)", "4x / 40001", "4x1, 40001", "Word / Float / String", "R/W", "FC03 Read, FC06/FC16 Write" });
                rows.Add(new[] { "Holding Bit (4x.b)", "4x.bit", "4x1.5", "Bit (Bool)", "R/W", "Bit 0..15 in Holding Register" });
                rows.Add(new[] { "Multi-Slave Prefix", "<id>#<addr>", "2#4x1, s=3;4x10", "Any", "R/W", "Selects the RTU Slave ID inside the TCP frame" });
            }
            else if (_protocolKey == "Modbus Serial Rtu")
            {
                rows.Add(new[] { "Coil (0x)", "0x / 00001", "0x1, 00001", "Bit (Bool)", "R/W", "FC01 Read, FC05/FC15 Write (RTU)" });
                rows.Add(new[] { "Discrete Input (1x)", "1x / 10001", "1x1, 10001", "Bit (Bool)", "R", "FC02 Read Discrete Inputs (RTU)" });
                rows.Add(new[] { "Input Register (3x)", "3x / 30001", "3x1, 30001", "Word / Float", "R", "FC04 Read Input Registers (RTU)" });
                rows.Add(new[] { "Holding Register (4x)", "4x / 40001", "4x1, 40001", "Word / Float / String", "R/W", "FC03 Read, FC06/FC16 Write (RTU)" });
                rows.Add(new[] { "Holding Bit (4x.b)", "4x.bit", "4x1.5", "Bit (Bool)", "R/W", "Bit 0..15 in Holding Register" });
                rows.Add(new[] { "Multi-Slave Prefix", "<id>#<addr>", "2#4x1, s=3;4x10", "Any", "R/W", "Overrides serial Slave ID per request" });
            }
            else if (_protocolKey == "NetToIDECWindldr.Core")
            {
                rows.Add(new[] { "Digital input", "I / X", "I0, X0", "Bit (Bool)", "Read / Write", "Simulator input relay" });
                rows.Add(new[] { "Digital output", "Q / Y", "Q0, Y0", "Bit (Bool)", "Read / Write", "Simulator output relay" });
                rows.Add(new[] { "Internal relay", "M / R / L", "M0, R0, L0", "Bit (Bool)", "Read / Write", "Internal, shift and link relays" });
                rows.Add(new[] { "Timer and counter contacts", "T / C", "T0, C0", "Bit (Bool)", "Read / Write", "Contact state" });
                rows.Add(new[] { "Data register", "D", "D0, D100", "Word", "Read / Write", "16-bit data register" });
                rows.Add(new[] { "Register bit", "D.bit", "D100.5", "Bit (Bool)", "Read / Write", "Bit 0 to 15 in a register" });
                rows.Add(new[] { "Timer values", "TP / TC", "TP0, TC0", "Word", "Read / Write", "Preset and current value" });
                rows.Add(new[] { "Counter values", "CP / CC", "CP0, CC0", "Word", "Read / Write", "Preset and current value" });
            }
            else if (_protocolKey == "NetToMachineExpertBasic.Core")
            {
                rows.Add(new[] { "Digital input", "%I", "%I0.0, I0.1", "Bit (Bool)", "Read / Write", "Input channel on the simulated CPU" });
                rows.Add(new[] { "Digital output", "%Q", "%Q0.0, Q0.1", "Bit (Bool)", "Read / Write", "Output channel on the simulated CPU" });
                rows.Add(new[] { "Memory bit", "%M", "%M0, M10", "Bit (Bool)", "Read / Write", "Internal relay" });
                rows.Add(new[] { "Memory word", "%MW", "%MW0, MW10", "Word", "Read / Write", "16-bit memory word" });
                rows.Add(new[] { "Word bit", "%MW:X", "%MW10:X3", "Bit (Bool)", "Read / Write", "Bit 0 to 15 in a memory word" });
            }
            else if (_protocolKey == "NetToHaiwellHappy.Core")
            {
                rows.Add(new[] { "Digital I/O", "X / Y", "X0, Y0", "Bit (Bool)", "R/W", "Direct simulator memory; X writes update the input source" });
                rows.Add(new[] { "Bit Areas", "M/T/C/SM/S/LM", "M0, T0, C0, SM0, S0, LM0", "Bit (Bool)", "R/W", "Simulator bit memory" });
                rows.Add(new[] { "Analog", "AI / AQ", "AI0, AQ0", "Word", "R/W", "Analog input and output memory" });
                rows.Add(new[] { "Data Registers", "V/TV/CV/SV/LV", "V0, TV0, CV0, SV0, LV0", "Word / Float / String", "R/W", "Simulator word memory (ABCD)" });
                rows.Add(new[] { "Register Bit", "V.bit", "V10.3", "Bit (Bool)", "R/W", "Bit 0..15 in a word" });
                rows.Add(new[] { "Raw Address", "0..65535", "33280", "Word / Bit", "R/W", "Haiwell internal memory address" });
            }
            else if (_protocolKey.StartsWith("Haiwell", StringComparison.OrdinalIgnoreCase))
            {
                rows.Add(new[] { "Digital Input (X)", "X", "X0, X10", "Bit (Bool)", "R", "External Digital Inputs" });
                rows.Add(new[] { "Digital Output (Y)", "Y", "Y0, Y10", "Bit (Bool)", "R/W", "External Digital Outputs" });
                rows.Add(new[] { "Internal Relay (M)", "M", "M0, M100", "Bit (Bool)", "R/W", "Auxiliary Relays (M0..M12287)" });
                rows.Add(new[] { "Data Register (V)", "V / D", "V0, V100", "Word / Float / String", "R/W", "General Data Registers (CDAB)" });
                rows.Add(new[] { "Register Bit (V.bit)", "V.b", "V100.0, V100.15", "Bit (Bool)", "R/W", "Bit 0..15 inside V Register" });
            }
            else if (_protocolKey.StartsWith("Omron", StringComparison.OrdinalIgnoreCase) || _protocolKey == "NetToCXSim.Core")
            {
                rows.Add(new[] { "Data Memory (DM)", "D / DM", "D0, D100", "Word / Float / String", "R/W", "Data Memory Words" });
                rows.Add(new[] { "Data Memory Bit", "D.bit", "D100.00, D100.15", "Bit (Bool)", "R/W", "Bit 0..15 in DM" });
                rows.Add(new[] { "Core I/O (CIO)", "CIO / CIO.b", "CIO0, CIO0.00", "Word / Bit", "R/W", "I/O & Internal Relay Area" });
                rows.Add(new[] { "Work Area (W)", "W / W.bit", "W0, W0.00", "Word / Bit", "R/W", "Internal Work Relays" });
                rows.Add(new[] { "Holding Area (H)", "H / H.bit", "H0, H10.00", "Word / Bit", "R/W", "Retentive Holding Area" });
                rows.Add(new[] { "Auxiliary Area (A)", "A / A.bit", "A0, A100.00", "Word / Bit", "R/W", "Auxiliary System Area" });
                rows.Add(new[] { "Timer / Counter", "T / C / TIM / CNT", "T0, C0", "Word / Bit", "R/W", "Completion Flag & Present Value" });
            }
            else if (_protocolKey == "QJ71E71 Ethernet" || _protocolKey == "MELSEC-Q Ethernet")
            {
                rows.Add(new[] { "Data Register (D)", "D", "D0, D100, D10000", "Word / Float / String", "R/W", "Data Registers (Decimal)" });
                rows.Add(new[] { "Data Register Bit", "D.bit", "D100.0, D100.15", "Bit (Bool)", "R/W", "Bit 0..15 inside D Register" });
                rows.Add(new[] { "File Register (R/ZR)", "R / ZR", "R0, ZR0, ZR1000", "Word / Float", "R/W", "File Registers (R / Serial ZR)" });
                rows.Add(new[] { "Link Register (W/SW)", "W / SW", "W0, W1F0, SW0", "Word (16-bit)", "R/W", "Link Registers (Hexadecimal)" });
                rows.Add(new[] { "Special Register (SD)", "SD", "SD0, SD2047", "Word (16-bit)", "R/W", "Q-Series Special Registers (0..2047)" });
                rows.Add(new[] { "Internal/Latch/Edge", "M/L/F/V/S", "M0, L0, F0, V0, S0", "Bit (Bool)", "R/W", "Decimal Bit Relays" });
                rows.Add(new[] { "Input/Output (X/Y)", "X/Y/DX/DY", "X0, X1F, Y0, Y1F", "Bit (Bool)", "R/W", "Q-Series Hex I/O (0..1FFF)" });
                rows.Add(new[] { "Link Relay (B/SB)", "B / SB", "B0, B1F, SB0", "Bit (Bool)", "R/W", "Link Relays (Hexadecimal)" });
                rows.Add(new[] { "Special Relay (SM)", "SM", "SM0, SM400", "Bit (Bool)", "R/W", "Q-Series Special Relays (0..2047)" });
                rows.Add(new[] { "Timer/Counter/Index", "TS/TN/CS/CN/Z", "TS0, TN0, CS0, CN0, Z0", "Bit / Word", "R/W", "Timers, Counters & Index Z0..Z15" });
            }
            else if (_protocolKey == "FX3U Ethernet")
            {
                rows.Add(new[] { "Data Register (D)", "D", "D0, D100, D7999", "Word / Float / String", "R/W", "Data Registers (D0..D7999)" });
                rows.Add(new[] { "Data Register Bit", "D.bit", "D100.0, D100.15", "Bit (Bool)", "R/W", "Bit 0..15 inside D Register" });
                rows.Add(new[] { "Special Register (SD)", "SD", "SD8000, SD8511", "Word (16-bit)", "R/W", "FX3U Special Data Registers (8000..8511)" });
                rows.Add(new[] { "Extension Register (R)", "R", "R0, R100, R32767", "Word / Float", "R/W", "Extension Registers (R0..R32767)" });
                rows.Add(new[] { "Internal Relay (M)", "M", "M0, M100, M7999", "Bit (Bool)", "R/W", "Internal Relays (Decimal Bit)" });
                rows.Add(new[] { "Special Relay (SM)", "SM", "SM8000, SM8511", "Bit (Bool)", "R/W", "FX3U Special Relays (8000..8511)" });
                rows.Add(new[] { "State Relay (S)", "S", "S0, S100, S4095", "Bit (Bool)", "R/W", "State Relays (S0..S4095)" });
                rows.Add(new[] { "Input / Output (X/Y)", "X / Y", "X0, X377, Y0, Y377", "Bit (Bool)", "R/W", "Octal I/O Relays (0..377 octal)" });
                rows.Add(new[] { "Timer Contact / Value", "T / TV (TN)", "T0, TV0, TN0", "Bit / Word", "R/W", "Timer Contact (0..511) & Present Value" });
                rows.Add(new[] { "Counter Contact / Value", "C / CV / CV2", "C0, CV0, CV200", "Bit / Word", "R/W", "Counter Contact (0..255), CV (0..199), CV2 (200..255)" });
            }
            else if (_protocolKey == "FX5U Ethernet" || _protocolKey == "NetToGXSim2.Core" || _protocolKey == "NetToGXSim3.Core")
            {
                rows.Add(new[] { "Data Register (D)", "D", "D0, D100", "Word / Float / String", "R/W", "Data Registers (D0..D7999)" });
                rows.Add(new[] { "Data Register Bit", "D.bit", "D100.0, D100.15", "Bit (Bool)", "R/W", "Bit 0..15 inside D Register" });
                rows.Add(new[] { "File Register (R/ZR)", "R / ZR", "R0, R100", "Word / Float", "R/W", "File Registers (R0..R32767)" });
                rows.Add(new[] { "Link Register (W)", "W", "W0, W100", "Word (16-bit)", "R/W", "Link Registers (W0..W511)" });
                rows.Add(new[] { "Internal Relay (M)", "M", "M0, M100", "Bit (Bool)", "R/W", "Internal Relays (Decimal Bit)" });
                rows.Add(new[] { "Latch Relay (L)", "L", "L0, L100", "Bit (Bool)", "R/W", "Latch Relays (Decimal Bit)" });
                rows.Add(new[] { "Input / Output (X/Y)", "X / Y", "X0, Y0", "Bit (Bool)", "R/W", "Octal I/O Relays" });
            }
            else if (_protocolKey.StartsWith("Keyence", StringComparison.OrdinalIgnoreCase))
            {
                rows.Add(new[] { "Data Memory (DM)", "DM / D", "DM100, DM100.5", "Word / Bit / Float", "R/W", "Data Memory Registers" });
                rows.Add(new[] { "Extended Memory (EM)", "EM", "EM0, EM100", "Word / Float", "R/W", "Extended Data Memory" });
                rows.Add(new[] { "Relay / MR / LR", "R / MR / LR", "R000, MR0, LR0", "Bit (Bool)", "R/W", "I/O, Internal & Latch Relays" });
            }
            else if (_protocolKey.StartsWith("IDEC", StringComparison.OrdinalIgnoreCase))
            {
                rows.Add(new[] { "Data Register (D)", "D / D.bit", "D0, D100, D100.5", "Word / Bit / Float", "R/W", "General Data Registers" });
                rows.Add(new[] { "Internal Relay (M)", "M", "M0, M100", "Bit (Bool)", "R/W", "Internal Auxiliary Relays" });
                rows.Add(new[] { "Input / Output", "I / Q / X / Y", "I0, Q0", "Bit (Bool)", "R / R/W", "Digital Inputs & Outputs" });
            }
            else if (_protocolKey == "Siemens S7 Tcp")
            {
                rows.Add(new[] { "Bit Memory (M)", "M / M.b", "M0.0, M10.3", "Bit (Bool)", "R/W", "Flag bits; bit 0..7 per byte" });
                rows.Add(new[] { "Memory Byte/Word/DWord/LReal", "MB/MW/MD/ML", "MB0, MW100, MD200, ML300", "Byte / Word / Int32 / Float / 64-bit", "R/W", "Absolute memory area" });
                rows.Add(new[] { "Input (I)", "I / IB/IW/ID/IL", "I0.0, IB0, IW0, ID0, IL0", "Bit / Byte / Word / DWord / LReal", "R", "Process image inputs" });
                rows.Add(new[] { "Output (Q)", "Q / QB/QW/QD/QL", "Q0.0, QB0, QW0, QD0, QL0", "Bit / Byte / Word / DWord / LReal", "R/W", "Process image outputs" });
                rows.Add(new[] { "Data Block (DB)", "DBn.DBB/DBW/DBD/DBL", "DB1.DBB0, DB1.DBW6, DB1.DBD8, DB1.DBL12", "Byte / Word / Int32 / Float / 64-bit", "R/W", "DB must be NON-optimized; enable PUT/GET" });
                rows.Add(new[] { "Data Block Bit (DBX)", "DBn.DBXb.b", "DB1.DBX0.0, DB1.DBX10.2", "Bit (Bool)", "R/W", "Bit 0..7 inside DB byte" });
                rows.Add(new[] { "S7 STRING", "DBn.DBBx", "DB1.DBB20", "String", "R/W", "Header [max][actual]; ReadString length = capacity" });
            }
            else if (_protocolKey == "NWDeltaDVPEthernet")
            {
                rows.Add(new[] { "Input / Output", "X / Y (octal)", "X10, Y10", "Bit", "R / R/W", "0..377 octal; X is read-only" });
                rows.Add(new[] { "Relay", "M / S", "M0, S0", "Bit", "R/W", "M0..4095; S0..1023" });
                rows.Add(new[] { "Timer / Counter", "T / C", "T0, C0, C_32Bit200", "Bit / Word", "R/W", "0..255; C200..255 uses 32-bit values" });
                rows.Add(new[] { "Data register", "D / D.b", "D0, D100.5", "Word / Bit", "R/W", "D0..11999; bit 0..15" });
            }
            else if (_protocolKey.StartsWith("Schneider", StringComparison.OrdinalIgnoreCase))
            {
                rows.Add(new[] { "Memory Word (%MW)", "%MW / %MW.b", "%MW0, %MW10.5", "Word / Bit / Float", "R/W", "Internal Memory Words" });
                rows.Add(new[] { "Memory Double (%MD)", "%MD", "%MD0, %MD10", "Int32 / Float", "R/W", "32-bit Double Word" });
                rows.Add(new[] { "Memory Bit (%M)", "%M", "%M0, %M100", "Bit (Bool)", "R/W", "Internal Boolean Bits" });
                rows.Add(new[] { "Digital I/O (%I/%Q)", "%I / %Q", "%I0.0, %Q0.0", "Bit (Bool)", "R / R/W", "Physical Discrete I/O" });
            }

            for (int i = 0; i < rows.Count; i++)
            {
                AddAddressRow(rows[i][0], rows[i][1], rows[i][2], rows[i][3], rows[i][4], rows[i][5], isHeader: false, alternate: (i % 2 == 1));
            }
        }

        private void AddAddressRow(string c0, string c1, string c2, string c3, string c4, string c5, bool isHeader, bool alternate = false)
        {
            Grid g = new Grid
            {
                Background = isHeader
                    ? new SolidColorBrush(Color.FromRgb(238, 242, 248))
                    : (alternate ? new SolidColorBrush(Color.FromRgb(248, 250, 252)) : Brushes.White)
            };
            g.ColumnDefinitions.Add(new ColumnDefinition(18, GridUnitType.Star));
            g.ColumnDefinitions.Add(new ColumnDefinition(14, GridUnitType.Star));
            g.ColumnDefinitions.Add(new ColumnDefinition(18, GridUnitType.Star));
            g.ColumnDefinitions.Add(new ColumnDefinition(16, GridUnitType.Star));
            g.ColumnDefinitions.Add(new ColumnDefinition(8, GridUnitType.Star));
            g.ColumnDefinitions.Add(new ColumnDefinition(26, GridUnitType.Star));

            string[] cols = new[] { c0, c1, c2, c3, c4, c5 };
            for (int i = 0; i < cols.Length; i++)
            {
                TextBlock tb = new TextBlock
                {
                    Text = cols[i],
                    FontSize = 11.5,
                    FontWeight = isHeader ? FontWeight.Bold : FontWeight.Normal,
                    Margin = new Thickness(6, 4, 6, 4),
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                Grid.SetColumn(tb, i);
                g.Children.Add(tb);
            }

            _pnlAddressRows.Children.Add(g);
        }

        #endregion
    }
}
