using System;
using System.Drawing;
using System.IO.Ports;
using System.Threading.Tasks;
using System.Windows.Forms;
using NWPLC.PlcLib.Haiwell;
using NWPLC.PlcLib.Idec;
using NWPLC.PlcLib.Keyence;
using NWPLC.PlcLib.Modbus;
using NWPLC.PlcLib.Omron;
using NWPLC.PlcLib.Schneider;
using NWPLC.PlcLib.Siemens;

namespace NWPLC.Demo.Controls
{
    /// <summary>
    /// Represents a single PLC protocol tab session inside the NWPLC Test Tool.
    /// Builds a dedicated, protocol-specific connection header on top,
    /// the <see cref="UserControlReadWriteOp"/> workspace in the middle,
    /// and the 4-tab "How To &amp; Protocol Reference" panel at the bottom.
    /// </summary>
    public class UserControlPlcSession : UserControl
    {
        private readonly string _protocolKey;
        private IPlcClient? _plcClient;

        // Top Protocol Header Controls
        private Panel _pnlBanner = null!;
        private Label _lblBannerInfo = null!;
        private Panel _pnlConnection = null!;

        // Protocol-Specific Input Controls (created only when applicable to _protocolKey)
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

        // NetToCXSim.Core Status Label
        private Label? _lblSimStatus;

        // Connect / Disconnect Buttons
        private Button _btnConnect = null!;
        private Button _btnDisconnect = null!;

        // Read/Write Workspace
        private UserControlReadWriteOp _rwControl = null!;

        // Bottom "How To" TabControl (1. Connect, 2. Read, 3. Write, 4. Address List)
        private Panel _pnlHowToContainer = null!;
        private TabControl _tabHowTo = null!;
        private TextBox _txtHowToConnect = null!;
        private TextBox _txtHowToRead = null!;
        private TextBox _txtHowToWrite = null!;
        private DataGridView _dgvAddressList = null!;

        public UserControlPlcSession(string protocolKey)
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
            this.SuspendLayout();
            this.BackColor = Color.FromArgb(245, 246, 250);
            this.Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            this.Size = new Size(1020, 760);
            this.Dock = DockStyle.Fill;

            // 1. Read/Write Workspace (Dock Fill, added first so Top and Bottom panels dock around it)
            _rwControl = new UserControlReadWriteOp();
            _rwControl.Dock = DockStyle.Fill;
            _rwControl.MinimumSize = new Size(760, 290);
            _rwControl.Enabled = false;
            this.Controls.Add(_rwControl);

            // 2. Horizontal Splitter & Bottom "How To" TabControl (Dock Bottom)
            Splitter splitterBottom = new Splitter
            {
                Dock = DockStyle.Bottom,
                Height = 4,
                BackColor = Color.FromArgb(210, 215, 226)
            };
            this.Controls.Add(splitterBottom);

            BuildHowToBottomPanel();
            this.Controls.Add(_pnlHowToContainer);

            // 3. Dedicated Connection Config Panel for this Protocol (Dock Top)
            _pnlConnection = new Panel();
            _pnlConnection.Dock = DockStyle.Top;
            _pnlConnection.Height = 80;
            _pnlConnection.BackColor = Color.White;
            _pnlConnection.BorderStyle = BorderStyle.FixedSingle;
            BuildProtocolSpecificConnectionControls();
            this.Controls.Add(_pnlConnection);

            // 4. Top Navy Banner (Dock Top)
            _pnlBanner = new Panel();
            _pnlBanner.Dock = DockStyle.Top;
            _pnlBanner.Height = 32;
            _pnlBanner.BackColor = Color.FromArgb(46, 77, 123);

            Label lblBadge = new Label
            {
                Text = "NW\r\nPLC",
                Location = new Point(6, 2),
                Size = new Size(34, 28),
                BackColor = Color.White,
                ForeColor = Color.FromArgb(46, 77, 123),
                Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter
            };

            _lblBannerInfo = new Label
            {
                Text = "Protocols: " + _protocolKey,
                Location = new Point(48, 7),
                AutoSize = true,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular)
            };

            _pnlBanner.Controls.Add(lblBadge);
            _pnlBanner.Controls.Add(_lblBannerInfo);
            this.Controls.Add(_pnlBanner);
            this.ResumeLayout(true);
        }

        // =====================================================================
        // PROTOCOL-SPECIFIC CONNECTION PANELS
        // =====================================================================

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
                BuildHaiwellSerialConnectionPanel();
            }
            else if (_protocolKey == "NetToIDECWindldr.Core")
            {
                BuildLocalSimulatorConnectionPanel("Start Simulation in WindLDR on this PC, then click Connect.");
            }
            else if (_protocolKey == "NetToMachineExpertBasic.Core")
            {
                BuildLocalSimulatorConnectionPanel("Start the M221 simulator in Machine Expert - Basic, then click Connect.");
            }
            else if (_protocolKey == "NetToHaiwellHappy.Core")
            {
                BuildLocalSimulatorConnectionPanel("Namespace: NetToHaiwellHappy.Core (HaiwellSimulatorEngine) - Direct local HaiwellHappy attach (No IP/Port required)");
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
                BuildOmronSerialConnectionPanel();
            }
            else if (_protocolKey == "Omron CP Usb Direct")
            {
                BuildOmronUsbConnectionPanel();
            }
            else if (_protocolKey == "NetToCXSim.Core")
            {
                BuildNetToCxSimConnectionPanel();
            }
            else if (_protocolKey == "FX5U Ethernet")
            {
                BuildMitsubishiFx5uEthernetConnectionPanel();
            }
            else if (_protocolKey == "FX3U Ethernet")
            {
                BuildMitsubishiFx3uEthernetConnectionPanel();
            }
            else if (_protocolKey == "QJ71E71 Ethernet" || _protocolKey == "MELSEC-Q Ethernet" || _protocolKey == "MELSEC-Q EasySocket")
            {
                BuildMitsubishiQj71EthernetConnectionPanel();
            }
            else if (_protocolKey == "NetToGXSim2.Core")
            {
                BuildNetToGxSim2ConnectionPanel();
            }
            else if (_protocolKey == "NetToGXSim3.Core")
            {
                BuildNetToGxSim3ConnectionPanel();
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

        /// <summary>
        /// 1. Modbus TCP: IP, Port, Default Slave ID, Conn-Time, Recv-Time, ByteOrder (CDAB/ABCD/BADC/DCBA), Zero-Based Addressing, AutoReconnect.
        /// </summary>
        private void BuildModbusTcpConnectionPanel()
        {
            Label lblIp = new Label { Text = "IP Address:", Location = new Point(12, 13), AutoSize = true };
            _txtIp = new TextBox { Location = new Point(82, 10), Width = 120, Text = "127.0.0.1" };

            Label lblPort = new Label { Text = "Port:", Location = new Point(214, 13), AutoSize = true };
            _txtPort = new TextBox { Location = new Point(248, 10), Width = 54, Text = "502" };

            Label lblSlave = new Label { Text = "Default Slave ID:", Location = new Point(314, 13), AutoSize = true };
            _txtStation = new TextBox { Location = new Point(412, 10), Width = 42, Text = "1" };

            Label lblConn = new Label { Text = "Conn-Time:", Location = new Point(468, 13), AutoSize = true };
            _txtConnTime = new TextBox { Location = new Point(540, 10), Width = 50, Text = "3000" };

            Label lblRecv = new Label { Text = "Recv-Time:", Location = new Point(602, 13), AutoSize = true };
            _txtRecvTime = new TextBox { Location = new Point(670, 10), Width = 50, Text = "3000" };

            CreateConnectDisconnectButtons(736, 8);

            // Row 2: ByteOrder, Zero-Based Addressing, AutoReconnect
            Label lblFormat = new Label { Text = "ByteOrder (32/64-bit):", Location = new Point(12, 46), AutoSize = true };
            _cmbDataFormat = new ComboBox
            {
                Location = new Point(142, 43),
                Width = 76,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbDataFormat.Items.AddRange(new object[] { "CDAB", "ABCD", "BADC", "DCBA" });
            _cmbDataFormat.SelectedItem = "CDAB";
            _cmbDataFormat.SelectedIndexChanged += CmbDataFormat_SelectedIndexChanged;

            _chkAddressFromZero = new CheckBox
            {
                Text = "Zero-Based Addressing (0-based)",
                Location = new Point(236, 45),
                AutoSize = true,
                Checked = false
            };

            _chkAutoReconnect = new CheckBox
            {
                Text = "AutoReconnect (Default: False - Safe for Multi-Slave Gateway)",
                Location = new Point(450, 45),
                AutoSize = true,
                Checked = false
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                lblIp, _txtIp, lblPort, _txtPort, lblSlave, _txtStation,
                lblConn, _txtConnTime, lblRecv, _txtRecvTime,
                lblFormat, _cmbDataFormat, _chkAddressFromZero, _chkAutoReconnect
            });

            AttachLiveSnippetUpdateEvents();
        }

        /// <summary>
        /// 1B. Modbus RTU Serial: COM Port, BaudRate (default 9600), DataBits (8), Parity (None), StopBits (One), Slave ID (1), Recv-Time, ByteOrder, Zero-Based Addressing, AutoReconnect.
        /// </summary>
        private void BuildModbusSerialConnectionPanel()
        {
            Label lblCom = new Label { Text = "COM Port:", Location = new Point(12, 13), AutoSize = true };
            _cmbComPort = new ComboBox
            {
                Location = new Point(78, 10),
                Width = 86,
                DropDownStyle = ComboBoxStyle.DropDown
            };
            string[] ports = SerialPort.GetPortNames();
            if (ports.Length > 0)
            {
                _cmbComPort.Items.AddRange(ports);
                _cmbComPort.SelectedIndex = 0;
            }
            else
            {
                _cmbComPort.Items.AddRange(new object[] { "COM1", "COM2", "COM3", "COM4" });
                _cmbComPort.SelectedIndex = 0;
            }

            Label lblBaud = new Label { Text = "BaudRate:", Location = new Point(176, 13), AutoSize = true };
            _cmbBaudRate = new ComboBox
            {
                Location = new Point(240, 10),
                Width = 76,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbBaudRate.Items.AddRange(new object[] { "4800", "9600", "19200", "38400", "57600", "115200" });
            _cmbBaudRate.SelectedItem = "9600";

            Label lblDataBits = new Label { Text = "DataBits:", Location = new Point(328, 13), AutoSize = true };
            _cmbDataBits = new ComboBox
            {
                Location = new Point(384, 10),
                Width = 46,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbDataBits.Items.AddRange(new object[] { "7", "8" });
            _cmbDataBits.SelectedItem = "8";

            Label lblParity = new Label { Text = "Parity:", Location = new Point(442, 13), AutoSize = true };
            _cmbParity = new ComboBox
            {
                Location = new Point(484, 10),
                Width = 68,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbParity.Items.AddRange(new object[] { "None", "Even", "Odd" });
            _cmbParity.SelectedItem = "None";

            Label lblStop = new Label { Text = "StopBits:", Location = new Point(562, 13), AutoSize = true };
            _cmbStopBits = new ComboBox
            {
                Location = new Point(618, 10),
                Width = 60,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbStopBits.Items.AddRange(new object[] { "One", "Two" });
            _cmbStopBits.SelectedItem = "One";

            CreateConnectDisconnectButtons(694, 8);

            Label lblStation = new Label { Text = "Slave ID:", Location = new Point(12, 46), AutoSize = true };
            _txtStation = new TextBox { Location = new Point(82, 43), Width = 44, Text = "1" };

            Label lblRecv = new Label { Text = "Recv-Time (ms):", Location = new Point(140, 46), AutoSize = true };
            _txtRecvTime = new TextBox { Location = new Point(236, 43), Width = 54, Text = "3000" };

            Label lblFormat = new Label { Text = "ByteOrder (32/64-bit):", Location = new Point(304, 46), AutoSize = true };
            _cmbDataFormat = new ComboBox
            {
                Location = new Point(434, 43),
                Width = 76,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbDataFormat.Items.AddRange(new object[] { "CDAB", "ABCD", "BADC", "DCBA" });
            _cmbDataFormat.SelectedItem = "CDAB";
            _cmbDataFormat.SelectedIndexChanged += CmbDataFormat_SelectedIndexChanged;

            _chkAddressFromZero = new CheckBox
            {
                Text = "Zero-Based Addressing (0-based)",
                Location = new Point(528, 45),
                AutoSize = true,
                Checked = false
            };

            _chkAutoReconnect = new CheckBox
            {
                Text = "AutoReconnect (Default: False)",
                Location = new Point(742, 45),
                AutoSize = true,
                Checked = false
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                lblCom, _cmbComPort, lblBaud, _cmbBaudRate, lblDataBits, _cmbDataBits,
                lblParity, _cmbParity, lblStop, _cmbStopBits,
                lblStation, _txtStation, lblRecv, _txtRecvTime,
                lblFormat, _cmbDataFormat, _chkAddressFromZero, _chkAutoReconnect
            });

            AttachLiveSnippetUpdateEvents();
        }

        /// <summary>
        /// 2A. Haiwell TCP: IP, Port (502), Station ID (1), Conn-Time, Recv-Time, AutoReconnect. (Weintek Haiwell uses CDAB word order).
        /// </summary>
        private void BuildHaiwellTcpConnectionPanel()
        {
            Label lblIp = new Label { Text = "IP Address:", Location = new Point(12, 13), AutoSize = true };
            _txtIp = new TextBox { Location = new Point(82, 10), Width = 125, Text = "192.168.1.111" };

            Label lblPort = new Label { Text = "Port:", Location = new Point(220, 13), AutoSize = true };
            _txtPort = new TextBox { Location = new Point(254, 10), Width = 54, Text = "502" };

            Label lblStation = new Label { Text = "Station ID:", Location = new Point(322, 13), AutoSize = true };
            _txtStation = new TextBox { Location = new Point(388, 10), Width = 44, Text = "1" };

            Label lblConn = new Label { Text = "Conn-Time:", Location = new Point(446, 13), AutoSize = true };
            _txtConnTime = new TextBox { Location = new Point(518, 10), Width = 52, Text = "3000" };

            Label lblRecv = new Label { Text = "Recv-Time:", Location = new Point(582, 13), AutoSize = true };
            _txtRecvTime = new TextBox { Location = new Point(650, 10), Width = 52, Text = "3000" };

            CreateConnectDisconnectButtons(720, 8);

            // Row 2
            _chkAutoReconnect = new CheckBox
            {
                Text = "AutoReconnect (Default: False)",
                Location = new Point(12, 45),
                AutoSize = true,
                Checked = false
            };

            Label lblInfo = new Label
            {
                Text = "Protocol: Haiwell Modbus TCP (Weintek HAIWELL_PLC_ETHERNET Standard - Word Order: CDAB)",
                Location = new Point(220, 46),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                lblIp, _txtIp, lblPort, _txtPort, lblStation, _txtStation,
                lblConn, _txtConnTime, lblRecv, _txtRecvTime,
                _chkAutoReconnect, lblInfo
            });

            AttachLiveSnippetUpdateEvents();
        }


        /// <summary>
        /// 2C. Haiwell Serial RTU: COM Port, BaudRate (default 19200), DataBits (8), Parity (None), StopBits (Two), Station ID (1), Recv-Time.
        /// </summary>
        private void BuildHaiwellSerialConnectionPanel()
        {
            BuildCommonSerialControls(
                defaultBaud: "19200",
                defaultDataBits: "8",
                defaultParity: "None",
                defaultStopBits: "Two",
                stationLabelText: "Station ID:",
                defaultStation: "1",
                showOmronModel: false);
        }

        /// <summary>
        /// 3A. Omron FINS/TCP: IP (192.168.250.1), Port (9600), PLC Model (CP/CJ/CS/NJNX), DA1 (Dst Node, 0=Auto), SA1 (Src Node, 0=Auto), Conn-Time, Recv-Time, AutoReconnect.
        /// </summary>
        private void BuildOmronFinsTcpConnectionPanel()
        {
            Label lblIp = new Label { Text = "IP Address:", Location = new Point(12, 13), AutoSize = true };
            _txtIp = new TextBox { Location = new Point(82, 10), Width = 120, Text = "192.168.250.1" };

            Label lblPort = new Label { Text = "FINS Port:", Location = new Point(214, 13), AutoSize = true };
            _txtPort = new TextBox { Location = new Point(276, 10), Width = 54, Text = "9600" };

            Label lblModel = new Label { Text = "PLC Model:", Location = new Point(342, 13), AutoSize = true };
            _cmbOmronModel = new ComboBox
            {
                Location = new Point(412, 10),
                Width = 96,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbOmronModel.Items.AddRange(new object[] { "CPSeries", "CJSeries", "CSSeries" });
            _cmbOmronModel.SelectedIndex = 0;

            Label lblConn = new Label { Text = "Conn-Time:", Location = new Point(520, 13), AutoSize = true };
            _txtConnTime = new TextBox { Location = new Point(590, 10), Width = 48, Text = "3000" };

            Label lblRecv = new Label { Text = "Recv-Time:", Location = new Point(648, 13), AutoSize = true };
            _txtRecvTime = new TextBox { Location = new Point(716, 10), Width = 48, Text = "3000" };

            CreateConnectDisconnectButtons(778, 8);

            // Row 2: DA1 (Destination Node), SA1 (Source Node), AutoReconnect
            Label lblDst = new Label { Text = "DA1 (Dst Node, 0=Auto):", Location = new Point(12, 46), AutoSize = true };
            _txtDestNode = new TextBox { Location = new Point(156, 43), Width = 40, Text = "0" };

            Label lblSrc = new Label { Text = "SA1 (Src Node, 0=Auto):", Location = new Point(212, 46), AutoSize = true };
            _txtSourceNode = new TextBox { Location = new Point(354, 43), Width = 40, Text = "1" };

            _chkAutoReconnect = new CheckBox
            {
                Text = "AutoReconnect (Default: False)",
                Location = new Point(414, 45),
                AutoSize = true,
                Checked = false
            };

            Label lblHint = new Label
            {
                Text = "(FINS/TCP Handshake auto-negotiates nodes when DA1=0)",
                Location = new Point(615, 46),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                lblIp, _txtIp, lblPort, _txtPort, lblModel, _cmbOmronModel,
                lblConn, _txtConnTime, lblRecv, _txtRecvTime,
                lblDst, _txtDestNode, lblSrc, _txtSourceNode, _chkAutoReconnect, lblHint
            });

            AttachLiveSnippetUpdateEvents();
        }

        /// <summary>
        /// 3B. Omron FINS/UDP: IP (192.168.2.32), Port (9600), PLC Model (CP/CJ/CS/NJNX), DA1 (Dst Node, 0=From IP), SA1 (Src Node, 0=From Local IP), Recv-Time, AutoReconnect.
        /// </summary>
        private void BuildOmronFinsUdpConnectionPanel()
        {
            Label lblIp = new Label { Text = "IP Address:", Location = new Point(12, 13), AutoSize = true };
            _txtIp = new TextBox { Location = new Point(82, 10), Width = 120, Text = "192.168.2.32" };

            Label lblPort = new Label { Text = "FINS UDP Port:", Location = new Point(214, 13), AutoSize = true };
            _txtPort = new TextBox { Location = new Point(302, 10), Width = 54, Text = "9600" };

            Label lblModel = new Label { Text = "PLC Model:", Location = new Point(368, 13), AutoSize = true };
            _cmbOmronModel = new ComboBox
            {
                Location = new Point(438, 10),
                Width = 96,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbOmronModel.Items.AddRange(new object[] { "CPSeries", "CJSeries", "CSSeries" });
            _cmbOmronModel.SelectedIndex = 0;

            Label lblRecv = new Label { Text = "Recv-Time (ms):", Location = new Point(548, 13), AutoSize = true };
            _txtRecvTime = new TextBox { Location = new Point(644, 10), Width = 54, Text = "3000" };

            CreateConnectDisconnectButtons(716, 8);

            // Row 2: DA1, SA1, AutoReconnect
            Label lblDst = new Label { Text = "DA1 (Dst Node, 0=From IP):", Location = new Point(12, 46), AutoSize = true };
            _txtDestNode = new TextBox { Location = new Point(172, 43), Width = 40, Text = "1" };

            Label lblSrc = new Label { Text = "SA1 (Src Node, 0=From Local IP):", Location = new Point(226, 46), AutoSize = true };
            _txtSourceNode = new TextBox { Location = new Point(416, 43), Width = 40, Text = "0" };

            _chkAutoReconnect = new CheckBox
            {
                Text = "AutoReconnect (Default: False)",
                Location = new Point(474, 45),
                AutoSize = true,
                Checked = false
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                lblIp, _txtIp, lblPort, _txtPort, lblModel, _cmbOmronModel,
                lblRecv, _txtRecvTime, lblDst, _txtDestNode, lblSrc, _txtSourceNode, _chkAutoReconnect
            });

            AttachLiveSnippetUpdateEvents();
        }

        /// <summary>
        /// 3C. Omron HostLink Serial: COM Port, BaudRate (default 9600), DataBits (7), Parity (Even), StopBits (Two), Unit No (0..31), PLC Model (CP/CJ/CS), Recv-Time.
        /// </summary>
        private void BuildOmronSerialConnectionPanel()
        {
            BuildCommonSerialControls(
                defaultBaud: "9600",
                defaultDataBits: "7",
                defaultParity: "Even",
                defaultStopBits: "Two",
                stationLabelText: "HostLink Unit No (0..31):",
                defaultStation: "0",
                showOmronModel: true);
        }

        /// <summary>
        /// 3D. Omron CP Direct USB: USB Symbolic Link Path (\\.\OmronUsb0), Recv-Time, AutoReconnect.
        /// </summary>
        private void BuildOmronUsbConnectionPanel()
        {
            Label lblUsb = new Label { Text = "USB Device Path:", Location = new Point(12, 13), AutoSize = true };
            _txtUsbPath = new TextBox { Location = new Point(116, 10), Width = 240, Text = @"\\.\OmronUsb0" };

            Label lblRecv = new Label { Text = "Recv-Time (ms):", Location = new Point(372, 13), AutoSize = true };
            _txtRecvTime = new TextBox { Location = new Point(470, 10), Width = 58, Text = "3000" };

            CreateConnectDisconnectButtons(550, 8);

            _chkAutoReconnect = new CheckBox
            {
                Text = "AutoReconnect (Default: False)",
                Location = new Point(12, 45),
                AutoSize = true,
                Checked = false
            };

            Label lblInfo = new Label
            {
                Text = "Direct USB FINS Pipe (Weintek OMRON_CP1H USB Driver - Auto-discovers Omron PLC USB GUID if path not found)",
                Location = new Point(220, 46),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                lblUsb, _txtUsbPath, lblRecv, _txtRecvTime, _chkAutoReconnect, lblInfo
            });

            AttachLiveSnippetUpdateEvents();
        }

        /// <summary>
        /// 3E. NetToCXSim.Core: Local Omron CX-Simulator direct process memory attach (CxCpuMain.exe / CxCpuMainCS2.exe).
        /// </summary>
        private void BuildNetToCxSimConnectionPanel()
        {
            CreateConnectDisconnectButtons(12, 8);

            _lblSimStatus = new Label
            {
                Text = "Status: Disconnected",
                Location = new Point(214, 13),
                AutoSize = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = Color.Firebrick
            };

            Label lblInfo = new Label
            {
                Text = "Namespace: NetToCXSim.Core (IOmronSimulatorEngine / OmronSimulatorEngine) — Direct local CX-Simulator attach (No IP/Port required)",
                Location = new Point(12, 46),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                _lblSimStatus, lblInfo
            });
        }

        private void BuildLocalSimulatorConnectionPanel(string infoText)
        {
            CreateConnectDisconnectButtons(12, 8);

            _lblSimStatus = new Label
            {
                Text = "Status: Disconnected",
                Location = new Point(214, 13),
                AutoSize = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = Color.Firebrick
            };

            Label lblInfo = new Label
            {
                Text = infoText,
                Location = new Point(12, 46),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _pnlConnection.Controls.AddRange(new Control[] { _lblSimStatus, lblInfo });
        }

        /// <summary>
        /// 3E-2. Mitsubishi FX5U Ethernet (MC Protocol 3E Binary over TCP): IP (192.168.0.10), Port (5007), Conn-Time, Recv-Time, ByteOrder, AutoReconnect.
        /// </summary>
        private void BuildMitsubishiFx5uEthernetConnectionPanel()
        {
            Label lblIp = new Label { Text = "IP Address:", Location = new Point(12, 13), AutoSize = true };
            _txtIp = new TextBox { Location = new Point(82, 10), Width = 130, Text = "192.168.0.10" };

            Label lblPort = new Label { Text = "MC Port:", Location = new Point(226, 13), AutoSize = true };
            _txtPort = new TextBox { Location = new Point(282, 10), Width = 58, Text = "5007" };

            Label lblConn = new Label { Text = "Conn-Time (ms):", Location = new Point(356, 13), AutoSize = true };
            _txtConnTime = new TextBox { Location = new Point(456, 10), Width = 54, Text = "3000" };

            Label lblRecv = new Label { Text = "Recv-Time (ms):", Location = new Point(524, 13), AutoSize = true };
            _txtRecvTime = new TextBox { Location = new Point(620, 10), Width = 54, Text = "3000" };

            CreateConnectDisconnectButtons(692, 8);

            Label lblFmt = new Label { Text = "ByteOrder (32/64-bit):", Location = new Point(12, 46), AutoSize = true };
            _cmbDataFormat = new ComboBox { Location = new Point(142, 43), Width = 78, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbDataFormat.Items.AddRange(new object[] { "ABCD", "CDAB", "BADC", "DCBA" });
            _cmbDataFormat.SelectedIndex = 0;

            _chkAutoReconnect = new CheckBox
            {
                Text = "AutoReconnect (Default: False)",
                Location = new Point(236, 45),
                AutoSize = true,
                Checked = false
            };

            Label lblInfo = new Label
            {
                Text = "Protocol: Mitsubishi MELSEC FX5U MC Protocol 3E Binary over TCP (Default Port 5007)",
                Location = new Point(445, 46),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                lblIp, _txtIp, lblPort, _txtPort, lblConn, _txtConnTime, lblRecv, _txtRecvTime,
                lblFmt, _cmbDataFormat, _chkAutoReconnect, lblInfo
            });
        }

        /// <summary>
        /// 3E-3. Mitsubishi FX3U Ethernet (MC Protocol 1E Binary over TCP): IP (192.168.0.10), Port (5000), Conn-Time, Recv-Time, ByteOrder, AutoReconnect.
        /// </summary>
        private void BuildMitsubishiFx3uEthernetConnectionPanel()
        {
            Label lblIp = new Label { Text = "IP Address:", Location = new Point(12, 13), AutoSize = true };
            _txtIp = new TextBox { Location = new Point(82, 10), Width = 130, Text = "192.168.0.10" };

            Label lblPort = new Label { Text = "MC 1E Port:", Location = new Point(226, 13), AutoSize = true };
            _txtPort = new TextBox { Location = new Point(302, 10), Width = 58, Text = "5000" };

            Label lblConn = new Label { Text = "Conn-Time (ms):", Location = new Point(374, 13), AutoSize = true };
            _txtConnTime = new TextBox { Location = new Point(474, 10), Width = 54, Text = "3000" };

            Label lblRecv = new Label { Text = "Recv-Time (ms):", Location = new Point(542, 13), AutoSize = true };
            _txtRecvTime = new TextBox { Location = new Point(638, 10), Width = 54, Text = "3000" };

            CreateConnectDisconnectButtons(708, 8);

            Label lblFmt = new Label { Text = "ByteOrder (32/64-bit):", Location = new Point(12, 46), AutoSize = true };
            _cmbDataFormat = new ComboBox { Location = new Point(142, 43), Width = 78, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbDataFormat.Items.AddRange(new object[] { "ABCD", "CDAB", "BADC", "DCBA" });
            _cmbDataFormat.SelectedIndex = 0;

            _chkAutoReconnect = new CheckBox
            {
                Text = "AutoReconnect (Default: False)",
                Location = new Point(236, 45),
                AutoSize = true,
                Checked = false
            };

            Label lblInfo = new Label
            {
                Text = "Protocol: Mitsubishi MELSEC FX3U MC Protocol 1E Binary over TCP (FX3U-ENET / Default Port 5000)",
                Location = new Point(445, 46),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                lblIp, _txtIp, lblPort, _txtPort, lblConn, _txtConnTime, lblRecv, _txtRecvTime,
                lblFmt, _cmbDataFormat, _chkAutoReconnect, lblInfo
            });
        }

        /// <summary>
        /// 3E-4. Mitsubishi QJ71E71 Ethernet (MC Protocol 3E Binary over TCP): IP (192.168.0.10), Port (5000), Conn-Time, Recv-Time, ByteOrder, AutoReconnect.
        /// </summary>
        private void BuildMitsubishiQj71EthernetConnectionPanel()
        {
            _pnlConnection.Height = 110;

            Label lblIp = new Label { Text = "IP Address:", Location = new Point(12, 13), AutoSize = true };
            _txtIp = new TextBox { Location = new Point(82, 10), Width = 130, Text = "192.168.0.10" };

            string portLabelText = "MC 3E Port:";
            string defaultPortText = "5000";
            if (_protocolKey == "MELSEC-Q EasySocket")
            {
                portLabelText = "Port:";
                defaultPortText = "5007";
            }

            Label lblPort = new Label { Text = portLabelText, Location = new Point(226, 13), AutoSize = true };
            _txtPort = new TextBox { Location = new Point(302, 10), Width = 58, Text = defaultPortText };

            Label lblConn = new Label { Text = "Conn-Time (ms):", Location = new Point(374, 13), AutoSize = true };
            _txtConnTime = new TextBox { Location = new Point(474, 10), Width = 54, Text = "3000" };

            Label lblRecv = new Label { Text = "Recv-Time (ms):", Location = new Point(542, 13), AutoSize = true };
            _txtRecvTime = new TextBox { Location = new Point(638, 10), Width = 54, Text = "3000" };

            CreateConnectDisconnectButtons(708, 8);

            Label lblFmt = new Label { Text = "ByteOrder (32/64-bit):", Location = new Point(12, 46), AutoSize = true };
            _cmbDataFormat = new ComboBox { Location = new Point(142, 43), Width = 78, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbDataFormat.Items.AddRange(new object[] { "ABCD", "CDAB", "BADC", "DCBA" });
            _cmbDataFormat.SelectedIndex = 0;

            _chkAutoReconnect = new CheckBox
            {
                Text = "AutoReconnect (Default: False)",
                Location = new Point(236, 45),
                AutoSize = true,
                Checked = false
            };

            _chkUseUdp = new CheckBox
            {
                Text = "Is UDP",
                Location = new Point(435, 45),
                AutoSize = true,
                Checked = false
            };
            _chkUseUdp.CheckedChanged += (s, e) =>
            {
                if (_protocolKey == "MELSEC-Q EasySocket" && _txtPort != null)
                {
                    if (_chkUseUdp.Checked && _txtPort.Text == "5007")
                    {
                        _txtPort.Text = "5006";
                    }
                    else if (!_chkUseUdp.Checked && _txtPort.Text == "5006")
                    {
                        _txtPort.Text = "5007";
                    }
                }
                PopulateHowToTabs();
            };

            Label lblNet = new Label { Text = "Network No:", Location = new Point(12, 79), AutoSize = true };
            _txtNetworkNo = new TextBox
            {
                Location = new Point(90, 76),
                Width = 48,
                Text = "0"
            };
            _txtNetworkNo.TextChanged += (s, e) => PopulateHowToTabs();

            Label lblPc = new Label { Text = "PC / Station:", Location = new Point(150, 79), AutoSize = true };
            _txtPcNo = new TextBox
            {
                Location = new Point(230, 76),
                Width = 48,
                Text = "FF"
            };
            _txtPcNo.TextChanged += (s, e) => PopulateHowToTabs();

            Label lblCpu = new Label { Text = "CPU No:", Location = new Point(290, 79), AutoSize = true };
            _txtCpuNo = new TextBox
            {
                Location = new Point(346, 76),
                Width = 48,
                Text = "1"
            };
            _txtCpuNo.TextChanged += (s, e) => PopulateHowToTabs();

            string qInfoText = "Protocol: QJ71E71 MC 3E Binary (TCP / UDP, Hex X/Y/B/W, Default Port 5000)";
            if (_protocolKey == "MELSEC-Q Ethernet")
            {
                qInfoText = "Protocol: MELSEC-Q Built-in Ethernet MC 3E Binary (TCP / UDP, Hex X/Y/B/W, Default Port 5000)";
            }
            else if (_protocolKey == "MELSEC-Q EasySocket")
            {
                qInfoText = "Protocol: MELSEC-Q EasySocket (TCP 5007 / UDP 5006, D/W/M/X/Y + Motion #)";
            }

            Label lblInfo = new Label
            {
                Text = qInfoText,
                Location = new Point(505, 46),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                lblIp, _txtIp, lblPort, _txtPort, lblConn, _txtConnTime, lblRecv, _txtRecvTime,
                lblFmt, _cmbDataFormat, _chkAutoReconnect, _chkUseUdp, lblInfo,
                lblNet, _txtNetworkNo, lblPc, _txtPcNo, lblCpu, _txtCpuNo
            });
        }

        private static byte ResolveNetworkNumber(string? networkText)
        {
            if (string.IsNullOrWhiteSpace(networkText))
            {
                return 0;
            }

            string trimmed = networkText.Trim();
            if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                string hexPart = trimmed.Substring(2);
                byte hexValue;
                if (byte.TryParse(
                    hexPart,
                    System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out hexValue))
                {
                    return hexValue;
                }

                return 0;
            }

            byte decimalValue;
            if (byte.TryParse(
                trimmed,
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,
                out decimalValue))
            {
                return decimalValue;
            }

            return 0;
        }

        private static byte ResolvePcNumber(string? pcText)
        {
            if (string.IsNullOrWhiteSpace(pcText))
            {
                return 0xFF;
            }

            string trimmed = pcText.Trim();
            if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(2);
            }

            byte hexValue;
            if (byte.TryParse(
                trimmed,
                System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture,
                out hexValue))
            {
                return hexValue;
            }

            return 0xFF;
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

        /// <summary>
        /// 3F. NetToGXSim2.Core: Local Mitsubishi GX Simulator 2 direct memory attach (Windows only).
        /// </summary>
        private void BuildNetToGxSim2ConnectionPanel()
        {
            CreateConnectDisconnectButtons(12, 8);

            _lblSimStatus = new Label
            {
                Text = "Status: Disconnected",
                Location = new Point(214, 13),
                AutoSize = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = Color.Firebrick
            };

            Label lblInfo = new Label
            {
                Text = "Namespace: NetToGXSim2.Core (GxSimulatorEngine) — Direct local Mitsubishi GX Simulator 2 attach (No IP/Port required, Windows only)",
                Location = new Point(12, 46),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                _lblSimStatus, lblInfo
            });
        }

        /// <summary>
        /// 3G. NetToGXSim3.Core: Local Mitsubishi GX Simulator 3 direct shared memory / COM attach.
        /// </summary>
        private void BuildNetToGxSim3ConnectionPanel()
        {
            CreateConnectDisconnectButtons(12, 8);

            _lblSimStatus = new Label
            {
                Text = "Status: Disconnected",
                Location = new Point(214, 13),
                AutoSize = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = Color.Firebrick
            };

            Label lblInfo = new Label
            {
                Text = "Namespace: NetToGXSim3.Core (GxSimulatorEngine) — Direct local Mitsubishi GX Simulator 3 attach (No IP/Port required)",
                Location = new Point(12, 46),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                _lblSimStatus, lblInfo
            });
        }

        /// <summary>
        /// 4A. Keyence KV Host Link TCP: IP (192.168.0.10), Port (8501), Conn-Time, Recv-Time, AutoReconnect. (NO Station ID!).
        /// </summary>
        private void BuildKeyenceTcpConnectionPanel()
        {
            Label lblIp = new Label { Text = "IP Address:", Location = new Point(12, 13), AutoSize = true };
            _txtIp = new TextBox { Location = new Point(82, 10), Width = 130, Text = "192.168.0.10" };

            Label lblPort = new Label { Text = "HostLink Port:", Location = new Point(226, 13), AutoSize = true };
            _txtPort = new TextBox { Location = new Point(312, 10), Width = 58, Text = "8501" };

            Label lblConn = new Label { Text = "Conn-Time (ms):", Location = new Point(386, 13), AutoSize = true };
            _txtConnTime = new TextBox { Location = new Point(486, 10), Width = 54, Text = "3000" };

            Label lblRecv = new Label { Text = "Recv-Time (ms):", Location = new Point(554, 13), AutoSize = true };
            _txtRecvTime = new TextBox { Location = new Point(650, 10), Width = 54, Text = "3000" };

            CreateConnectDisconnectButtons(722, 8);

            _chkAutoReconnect = new CheckBox
            {
                Text = "AutoReconnect (Default: False)",
                Location = new Point(12, 45),
                AutoSize = true,
                Checked = false
            };

            Label lblInfo = new Label
            {
                Text = "Protocol: Keyence Upper Link ASCII over TCP (KV-5000 / KV-7000 / KV-8000 / KV-Nano - No Station ID required)",
                Location = new Point(220, 46),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                lblIp, _txtIp, lblPort, _txtPort, lblConn, _txtConnTime, lblRecv, _txtRecvTime,
                _chkAutoReconnect, lblInfo
            });

            AttachLiveSnippetUpdateEvents();
        }

        /// <summary>
        /// 4B. Keyence KV Host Link UDP: IP (192.168.0.10), Port (8501), Recv-Time, AutoReconnect. (Connectionless, NO Station ID!).
        /// </summary>
        private void BuildKeyenceUdpConnectionPanel()
        {
            Label lblIp = new Label { Text = "IP Address:", Location = new Point(12, 13), AutoSize = true };
            _txtIp = new TextBox { Location = new Point(82, 10), Width = 130, Text = "192.168.0.10" };

            Label lblPort = new Label { Text = "HostLink UDP Port:", Location = new Point(226, 13), AutoSize = true };
            _txtPort = new TextBox { Location = new Point(338, 10), Width = 58, Text = "8501" };

            Label lblRecv = new Label { Text = "Recv-Time (ms):", Location = new Point(414, 13), AutoSize = true };
            _txtRecvTime = new TextBox { Location = new Point(512, 10), Width = 58, Text = "3000" };

            CreateConnectDisconnectButtons(590, 8);

            _chkAutoReconnect = new CheckBox
            {
                Text = "AutoReconnect (Default: False)",
                Location = new Point(12, 45),
                AutoSize = true,
                Checked = false
            };

            Label lblInfo = new Label
            {
                Text = "Protocol: Keyence Upper Link ASCII over UDP (Connectionless - No Station ID required)",
                Location = new Point(220, 46),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                lblIp, _txtIp, lblPort, _txtPort, lblRecv, _txtRecvTime, _chkAutoReconnect, lblInfo
            });

            AttachLiveSnippetUpdateEvents();
        }

        /// <summary>
        /// 7. Siemens S7-1200/1500 (S7comm over ISO-on-TCP, Port 102): IP, Port, Rack, Slot, Conn-Time, Recv-Time, AutoReconnect.
        /// Absolute addressing only (I, Q, M, DB). DB targets must be non-optimized in TIA Portal.
        /// </summary>
        private void BuildSiemensS7ConnectionPanel()
        {
            Label lblIp = new Label { Text = "IP Address:", Location = new Point(12, 13), AutoSize = true };
            _txtIp = new TextBox { Location = new Point(82, 10), Width = 120, Text = "192.168.0.1" };

            Label lblPort = new Label { Text = "Port:", Location = new Point(214, 13), AutoSize = true };
            _txtPort = new TextBox { Location = new Point(248, 10), Width = 54, Text = "102" };

            Label lblRack = new Label { Text = "Rack:", Location = new Point(314, 13), AutoSize = true };
            _txtRack = new TextBox { Location = new Point(354, 10), Width = 34, Text = "0" };

            Label lblSlot = new Label { Text = "Slot:", Location = new Point(396, 13), AutoSize = true };
            _txtSlot = new TextBox { Location = new Point(430, 10), Width = 34, Text = "1" };

            Label lblConn = new Label { Text = "Conn-Time (ms):", Location = new Point(474, 13), AutoSize = true };
            _txtConnTime = new TextBox { Location = new Point(574, 10), Width = 54, Text = "3000" };

            Label lblRecv = new Label { Text = "Recv-Time (ms):", Location = new Point(640, 13), AutoSize = true };
            _txtRecvTime = new TextBox { Location = new Point(736, 10), Width = 54, Text = "3000" };

            CreateConnectDisconnectButtons(808, 8);

            _chkAutoReconnect = new CheckBox
            {
                Text = "AutoReconnect (Default: False)",
                Location = new Point(12, 45),
                AutoSize = true,
                Checked = false
            };

            Label lblInfo = new Label
            {
                Text = "Protocol: Siemens S7-1200/1500 S7comm over ISO-on-TCP (Port 102) - Absolute I/Q/M/DB addressing, DB must be NON-optimized",
                Location = new Point(220, 46),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                lblIp, _txtIp, lblPort, _txtPort, lblRack, _txtRack, lblSlot, _txtSlot,
                lblConn, _txtConnTime, lblRecv, _txtRecvTime, _chkAutoReconnect, lblInfo
            });

            AttachLiveSnippetUpdateEvents();
        }

        /// <summary>
        /// 5. IDEC TCP (FC6A / MicroSmart / Micro): IP (192.168.0.1), Protocol Mode (Port 502 Modbus TCP vs Port 2101 Maintenance ASCII), Port, Station ID, Conn-Time, Recv-Time, AutoReconnect.
        /// </summary>
        private void BuildIdecTcpConnectionPanel()
        {
            Label lblIp = new Label { Text = "IP Address:", Location = new Point(12, 13), AutoSize = true };
            _txtIp = new TextBox { Location = new Point(82, 10), Width = 115, Text = "192.168.0.1" };

            Label lblMode = new Label { Text = "Protocol Mode:", Location = new Point(208, 13), AutoSize = true };
            _cmbIdecMode = new ComboBox
            {
                Location = new Point(298, 10),
                Width = 195,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbIdecMode.Items.Add("Modbus TCP (Port 502)");
            _cmbIdecMode.Items.Add("Maintenance ASCII (Port 2101)");
            _cmbIdecMode.SelectedIndex = 0;

            Label lblPort = new Label { Text = "Port:", Location = new Point(504, 13), AutoSize = true };
            _txtPort = new TextBox { Location = new Point(538, 10), Width = 48, Text = "502" };

            Label lblStation = new Label { Text = "Station ID:", Location = new Point(598, 13), AutoSize = true };
            _txtStation = new TextBox { Location = new Point(664, 10), Width = 38, Text = "1" };

            CreateConnectDisconnectButtons(718, 8);

            _cmbIdecMode.SelectedIndexChanged += (s, e) =>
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

            // Row 2: Conn-Time, Recv-Time, AutoReconnect
            Label lblConn = new Label { Text = "Conn-Time (ms):", Location = new Point(12, 46), AutoSize = true };
            _txtConnTime = new TextBox { Location = new Point(112, 43), Width = 54, Text = "3000" };

            Label lblRecv = new Label { Text = "Recv-Time (ms):", Location = new Point(180, 46), AutoSize = true };
            _txtRecvTime = new TextBox { Location = new Point(276, 43), Width = 54, Text = "3000" };

            _chkAutoReconnect = new CheckBox
            {
                Text = "AutoReconnect (Default: False)",
                Location = new Point(350, 45),
                AutoSize = true,
                Checked = false
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                lblIp, _txtIp, lblMode, _cmbIdecMode, lblPort, _txtPort, lblStation, _txtStation,
                lblConn, _txtConnTime, lblRecv, _txtRecvTime, _chkAutoReconnect
            });

            AttachLiveSnippetUpdateEvents();
        }

        /// <summary>
        /// 6. Schneider Modicon (M221 / M241 / M251) TCP: IP (192.168.0.10), Port (502), Unit ID (1), Conn-Time, Recv-Time, AutoReconnect.
        /// </summary>
        private void BuildDeltaTcpConnectionPanel()
        {
            Label lblIp = new Label { Text = "IP Address:", Location = new Point(12, 13), AutoSize = true };
            _txtIp = new TextBox { Location = new Point(82, 10), Width = 125, Text = "192.168.1.5" };

            Label lblPort = new Label { Text = "Port:", Location = new Point(220, 13), AutoSize = true };
            _txtPort = new TextBox { Location = new Point(254, 10), Width = 54, Text = "502" };

            Label lblUnit = new Label { Text = "Unit ID (Slave):", Location = new Point(322, 13), AutoSize = true };
            _txtStation = new TextBox { Location = new Point(414, 10), Width = 44, Text = "1" };

            Label lblConn = new Label { Text = "Conn-Time:", Location = new Point(472, 13), AutoSize = true };
            _txtConnTime = new TextBox { Location = new Point(544, 10), Width = 52, Text = "3000" };

            Label lblRecv = new Label { Text = "Recv-Time:", Location = new Point(608, 13), AutoSize = true };
            _txtRecvTime = new TextBox { Location = new Point(676, 10), Width = 52, Text = "3000" };

            CreateConnectDisconnectButtons(742, 8);

            _chkAutoReconnect = new CheckBox
            {
                Text = "AutoReconnect (Default: False)",
                Location = new Point(12, 45),
                AutoSize = true,
                Checked = false
            };

            Label lblInfo = new Label
            {
                Text = "Protocol: Delta DVP Modbus TCP (X/Y octal; M/S/T/C/D; Word Order: CDAB)",
                Location = new Point(220, 46),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                lblIp, _txtIp, lblPort, _txtPort, lblUnit, _txtStation,
                lblConn, _txtConnTime, lblRecv, _txtRecvTime, _chkAutoReconnect, lblInfo
            });

            AttachLiveSnippetUpdateEvents();
        }

        private void BuildSchneiderTcpConnectionPanel()
        {
            Label lblIp = new Label { Text = "IP Address:", Location = new Point(12, 13), AutoSize = true };
            _txtIp = new TextBox { Location = new Point(82, 10), Width = 125, Text = "192.168.0.10" };

            Label lblPort = new Label { Text = "Port:", Location = new Point(220, 13), AutoSize = true };
            _txtPort = new TextBox { Location = new Point(254, 10), Width = 54, Text = "502" };

            Label lblUnit = new Label { Text = "Unit ID (Slave):", Location = new Point(322, 13), AutoSize = true };
            _txtStation = new TextBox { Location = new Point(414, 10), Width = 44, Text = "1" };

            Label lblConn = new Label { Text = "Conn-Time:", Location = new Point(472, 13), AutoSize = true };
            _txtConnTime = new TextBox { Location = new Point(544, 10), Width = 52, Text = "3000" };

            Label lblRecv = new Label { Text = "Recv-Time:", Location = new Point(608, 13), AutoSize = true };
            _txtRecvTime = new TextBox { Location = new Point(676, 10), Width = 52, Text = "3000" };

            CreateConnectDisconnectButtons(742, 8);

            _chkAutoReconnect = new CheckBox
            {
                Text = "AutoReconnect (Default: False)",
                Location = new Point(12, 45),
                AutoSize = true,
                Checked = false
            };

            Label lblInfo = new Label
            {
                Text = "Protocol: Schneider Modicon IEC 61131-3 over Modbus TCP (%MW, %MD, %M, %I, %Q, %SW - Word Order: CDAB)",
                Location = new Point(220, 46),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                lblIp, _txtIp, lblPort, _txtPort, lblUnit, _txtStation,
                lblConn, _txtConnTime, lblRecv, _txtRecvTime, _chkAutoReconnect, lblInfo
            });

            AttachLiveSnippetUpdateEvents();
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
            Label lblCom = new Label { Text = "COM Port:", Location = new Point(12, 13), AutoSize = true };
            _cmbComPort = new ComboBox
            {
                Location = new Point(78, 10),
                Width = 86,
                DropDownStyle = ComboBoxStyle.DropDown
            };
            string[] ports = SerialPort.GetPortNames();
            if (ports.Length > 0)
            {
                _cmbComPort.Items.AddRange(ports);
                _cmbComPort.SelectedIndex = 0;
            }
            else
            {
                _cmbComPort.Items.AddRange(new object[] { "COM1", "COM2", "COM3", "COM4" });
                _cmbComPort.SelectedIndex = 0;
            }

            Label lblBaud = new Label { Text = "BaudRate:", Location = new Point(176, 13), AutoSize = true };
            _cmbBaudRate = new ComboBox
            {
                Location = new Point(240, 10),
                Width = 76,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbBaudRate.Items.AddRange(new object[] { "4800", "9600", "19200", "38400", "57600", "115200" });
            _cmbBaudRate.SelectedItem = defaultBaud;

            Label lblDataBits = new Label { Text = "DataBits:", Location = new Point(328, 13), AutoSize = true };
            _cmbDataBits = new ComboBox
            {
                Location = new Point(384, 10),
                Width = 46,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbDataBits.Items.AddRange(new object[] { "7", "8" });
            _cmbDataBits.SelectedItem = defaultDataBits;

            Label lblParity = new Label { Text = "Parity:", Location = new Point(442, 13), AutoSize = true };
            _cmbParity = new ComboBox
            {
                Location = new Point(484, 10),
                Width = 68,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbParity.Items.AddRange(new object[] { "None", "Even", "Odd" });
            _cmbParity.SelectedItem = defaultParity;

            Label lblStop = new Label { Text = "StopBits:", Location = new Point(562, 13), AutoSize = true };
            _cmbStopBits = new ComboBox
            {
                Location = new Point(618, 10),
                Width = 60,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbStopBits.Items.AddRange(new object[] { "One", "Two" });
            _cmbStopBits.SelectedItem = defaultStopBits;

            CreateConnectDisconnectButtons(694, 8);

            // Row 2: Station / Unit No, optional Omron PLC Model, Recv-Time, AutoReconnect
            Label lblStation = new Label { Text = stationLabelText, Location = new Point(12, 46), AutoSize = true };
            int stBoxX = 12 + (stationLabelText.Length * 6) + 12;
            if (stBoxX < 82)
            {
                stBoxX = 82;
            }
            _txtStation = new TextBox { Location = new Point(stBoxX, 43), Width = 44, Text = defaultStation };

            int nextX = stBoxX + 60;

            if (showOmronModel)
            {
                Label lblModel = new Label { Text = "PLC Model:", Location = new Point(nextX, 46), AutoSize = true };
                _cmbOmronModel = new ComboBox
                {
                    Location = new Point(nextX + 68, 43),
                    Width = 92,
                    DropDownStyle = ComboBoxStyle.DropDownList
                };
                _cmbOmronModel.Items.AddRange(new object[] { "CPSeries", "CJSeries", "CSSeries" });
                _cmbOmronModel.SelectedIndex = 0;
                _pnlConnection.Controls.Add(lblModel);
                _pnlConnection.Controls.Add(_cmbOmronModel);
                nextX += 174;
            }

            Label lblRecv = new Label { Text = "Recv-Time (ms):", Location = new Point(nextX, 46), AutoSize = true };
            _txtRecvTime = new TextBox { Location = new Point(nextX + 96, 43), Width = 54, Text = "3000" };
            nextX += 166;

            _chkAutoReconnect = new CheckBox
            {
                Text = "AutoReconnect (Default: False)",
                Location = new Point(nextX, 45),
                AutoSize = true,
                Checked = false
            };

            _pnlConnection.Controls.AddRange(new Control[]
            {
                lblCom, _cmbComPort, lblBaud, _cmbBaudRate, lblDataBits, _cmbDataBits,
                lblParity, _cmbParity, lblStop, _cmbStopBits,
                lblStation, _txtStation, lblRecv, _txtRecvTime, _chkAutoReconnect
            });

            AttachLiveSnippetUpdateEvents();
        }

        private void CreateConnectDisconnectButtons(int x, int y)
        {
            _btnConnect = new Button
            {
                Text = "Connect",
                Location = new Point(x, y),
                Size = new Size(88, 27),
                FlatStyle = FlatStyle.System
            };
            _btnConnect.Click += BtnConnect_Click;

            _btnDisconnect = new Button
            {
                Text = "Disconnect",
                Location = new Point(x + 94, y),
                Size = new Size(88, 27),
                Enabled = false,
                FlatStyle = FlatStyle.System
            };
            _btnDisconnect.Click += BtnDisconnect_Click;

            _pnlConnection.Controls.Add(_btnConnect);
            _pnlConnection.Controls.Add(_btnDisconnect);
        }

        private void AttachLiveSnippetUpdateEvents()
        {
            foreach (Control ctrl in _pnlConnection.Controls)
            {
                if (ctrl is TextBox tb)
                {
                    tb.TextChanged += (s, e) => PopulateHowToTabs();
                }
                else if (ctrl is ComboBox cb)
                {
                    cb.SelectedIndexChanged += (s, e) => PopulateHowToTabs();
                }
                else if (ctrl is CheckBox chk)
                {
                    chk.CheckedChanged += (s, e) => PopulateHowToTabs();
                }
            }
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
            else if (_protocolKey == "QJ71E71 Ethernet" || _protocolKey == "MELSEC-Q Ethernet" || _protocolKey == "MELSEC-Q EasySocket")
            {
                if (_protocolKey == "MELSEC-Q EasySocket")
                {
                    exampleAddr = "D0  (or #0, D100.5, M0, L0, F0, V0, X1F, Y1F, B1F, W1F, R0, ZR0, SM400, SD0)";
                }
                else
                {
                    exampleAddr = "D0  (or D100.5, M0, L0, F0, V0, X1F, Y1F, B1F, W1F, R0, ZR0, SM400, SD0)";
                }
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

        private async void BtnConnect_Click(object? sender, EventArgs e)
        {
            _btnConnect.Enabled = false;
            try
            {
                CloseSession();

                _plcClient = CreateConfiguredPlcClient();
                PlcResult res = await _plcClient.ConnectAsync();

                if (res.IsSuccess)
                {
                    _rwControl.SetPlcClient(_plcClient);
                    _rwControl.Enabled = true;
                    _btnDisconnect.Enabled = true;
                    SetConnectionInputsEnabled(false);
                    UpdateSimStatusLabel();
                    MessageBox.Show("Connected successfully to " + _protocolKey + "!", "NWPLC Connect", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    _btnConnect.Enabled = true;
                    UpdateSimStatusLabel();
                    MessageBox.Show("Connection Failed:\r\n" + res.ErrorMessage, "NWPLC Connect Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch (Exception ex)
            {
                _btnConnect.Enabled = true;
                UpdateSimStatusLabel();
                MessageBox.Show("Error creating connection:\r\n" + ex.Message, "NWPLC Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BtnDisconnect_Click(object? sender, EventArgs e)
        {
            CloseSession();
            _rwControl.Enabled = false;
            _btnConnect.Enabled = true;
            _btnDisconnect.Enabled = false;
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
                _lblSimStatus.ForeColor = Color.ForestGreen;
            }
            else if (_plcClient is NWIdecWindLdrSimulator windLdr && windLdr.IsConnected)
            {
                _lblSimStatus.Text = "Status: Connected (" + windLdr.DetectedCpuType + ", PID: " + windLdr.ProcessId + ")";
                _lblSimStatus.ForeColor = Color.ForestGreen;
            }
            else if (_plcClient is NWMachineExpertBasicSimulator m221 && m221.IsConnected)
            {
                _lblSimStatus.Text = "Status: Connected (M221, PID: " + m221.ProcessId + ")";
                _lblSimStatus.ForeColor = Color.ForestGreen;
            }
            else if (_plcClient is NetToHaiwellHappy.Core.HaiwellSimulatorEngine haiwellSim && haiwellSim.IsConnected)
            {
                _lblSimStatus.Text = "Status: Connected (" + haiwellSim.DetectedCpuType + ", PID: " + haiwellSim.ProcessId + ")";
                _lblSimStatus.ForeColor = Color.ForestGreen;
            }
            else if (_plcClient is NetToGXSim2.Core.GxSimulatorEngine gx2 && gx2.IsConnected)
            {
                _lblSimStatus.Text = "Status: Connected (" + gx2.ConnectedEngineName + ")";
                _lblSimStatus.ForeColor = Color.ForestGreen;
            }
            else if (_plcClient is NetToGXSim3.Core.GxSimulatorEngine gx3 && gx3.IsConnected)
            {
                _lblSimStatus.Text = "Status: Connected (" + gx3.ConnectedEngineName + ")";
                _lblSimStatus.ForeColor = Color.ForestGreen;
            }
            else
            {
                _lblSimStatus.Text = "Status: Disconnected";
                _lblSimStatus.ForeColor = Color.Firebrick;
            }
        }

        private void SetConnectionInputsEnabled(bool enabled)
        {
            foreach (Control ctrl in _pnlConnection.Controls)
            {
                if (ctrl != _btnConnect && ctrl != _btnDisconnect && ctrl != _cmbDataFormat && ctrl != _chkAutoReconnect && ctrl != _lblSimStatus)
                {
                    ctrl.Enabled = enabled;
                }
            }
        }

        private void CmbDataFormat_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (_plcClient != null)
            {
                _plcClient.ByteOrder = GetSelectedEndianFormat();
            }
        }

        private EndianFormat GetSelectedEndianFormat()
        {
            if (_cmbDataFormat != null && _cmbDataFormat.SelectedItem != null)
            {
                string txt = _cmbDataFormat.SelectedItem.ToString() ?? "CDAB";
                if (txt == "ABCD") return EndianFormat.ABCD;
                if (txt == "BADC") return EndianFormat.BADC;
                if (txt == "DCBA") return EndianFormat.DCBA;
            }
            return EndianFormat.CDAB;
        }

        private OmronPlcModel GetSelectedOmronModel()
        {
            if (_cmbOmronModel != null && _cmbOmronModel.SelectedItem != null)
            {
                string txt = _cmbOmronModel.SelectedItem.ToString() ?? "CPSeries";
                if (txt == "CJSeries") return OmronPlcModel.CJSeries;
                if (txt == "CSSeries") return OmronPlcModel.CSSeries;
            }
            return OmronPlcModel.CPSeries;
        }

        private IPlcClient CreateConfiguredPlcClient()
        {
            string ip = "127.0.0.1";
            if (_txtIp != null)
            {
                ip = _txtIp.Text.Trim();
            }

            int port = 502;
            if (_txtPort != null)
            {
                int.TryParse(_txtPort.Text.Trim(), out port);
            }

            int connTimeout = 3000;
            if (_txtConnTime != null)
            {
                int.TryParse(_txtConnTime.Text.Trim(), out connTimeout);
            }

            int recvTimeout = 3000;
            if (_txtRecvTime != null)
            {
                int.TryParse(_txtRecvTime.Text.Trim(), out recvTimeout);
            }

            byte station = 1;
            if (_txtStation != null)
            {
                byte.TryParse(_txtStation.Text.Trim(), out station);
            }

            byte dstNode = 0;
            if (_txtDestNode != null)
            {
                byte.TryParse(_txtDestNode.Text.Trim(), out dstNode);
            }

            byte srcNode = 1;
            if (_txtSourceNode != null)
            {
                byte.TryParse(_txtSourceNode.Text.Trim(), out srcNode);
            }

            bool autoReconnect = _chkAutoReconnect != null && _chkAutoReconnect.Checked;
            OmronPlcModel omronModel = GetSelectedOmronModel();

            IPlcClient client;

            if (_protocolKey == "Modbus Tcp")
            {
                bool zeroBased = _chkAddressFromZero != null && _chkAddressFromZero.Checked;
                client = new NWModbusTcp(ip, port, station, zeroBased, autoReconnect);
                client.ByteOrder = GetSelectedEndianFormat();
            }
            else if (_protocolKey == "Modbus RTU over TCP")
            {
                bool zeroBased = _chkAddressFromZero != null && _chkAddressFromZero.Checked;
                client = new NWModbusRTUOverTCP(ip, port, station, zeroBasedAddressing: zeroBased);
                client.AutoReconnect = autoReconnect;
                client.ByteOrder = GetSelectedEndianFormat();
            }
            else if (_protocolKey == "Modbus Serial Rtu")
            {
                string com = "COM1";
                if (_cmbComPort != null)
                {
                    com = _cmbComPort.Text.Trim();
                }

                int baud = 9600;
                if (_cmbBaudRate != null)
                {
                    int.TryParse(_cmbBaudRate.Text, out baud);
                }

                int dataBits = 8;
                if (_cmbDataBits != null)
                {
                    int.TryParse(_cmbDataBits.Text, out dataBits);
                }

                Parity parity = Parity.None;
                if (_cmbParity != null)
                {
                    parity = (Parity)Enum.Parse(typeof(Parity), _cmbParity.Text);
                }

                StopBits stopBits = StopBits.One;
                if (_cmbStopBits != null)
                {
                    stopBits = (StopBits)Enum.Parse(typeof(StopBits), _cmbStopBits.Text);
                }

                bool zeroBased = _chkAddressFromZero != null && _chkAddressFromZero.Checked;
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
                string com = "COM1";
                if (_cmbComPort != null)
                {
                    com = _cmbComPort.Text.Trim();
                }

                int baud = 19200;
                if (_cmbBaudRate != null)
                {
                    int.TryParse(_cmbBaudRate.Text, out baud);
                }

                int dataBits = 8;
                if (_cmbDataBits != null)
                {
                    int.TryParse(_cmbDataBits.Text, out dataBits);
                }

                Parity parity = Parity.None;
                if (_cmbParity != null)
                {
                    parity = (Parity)Enum.Parse(typeof(Parity), _cmbParity.Text);
                }

                StopBits stopBits = StopBits.Two;
                if (_cmbStopBits != null)
                {
                    stopBits = (StopBits)Enum.Parse(typeof(StopBits), _cmbStopBits.Text);
                }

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
                string com = "COM1";
                if (_cmbComPort != null)
                {
                    com = _cmbComPort.Text.Trim();
                }

                int baud = 9600;
                if (_cmbBaudRate != null)
                {
                    int.TryParse(_cmbBaudRate.Text, out baud);
                }

                int dataBits = 7;
                if (_cmbDataBits != null)
                {
                    int.TryParse(_cmbDataBits.Text, out dataBits);
                }

                Parity parity = Parity.Even;
                if (_cmbParity != null)
                {
                    parity = (Parity)Enum.Parse(typeof(Parity), _cmbParity.Text);
                }

                StopBits stopBits = StopBits.Two;
                if (_cmbStopBits != null)
                {
                    stopBits = (StopBits)Enum.Parse(typeof(StopBits), _cmbStopBits.Text);
                }

                client = new NWOmronSerial(com, baud, parity, dataBits, stopBits, station, autoReconnect, omronModel);
            }
            else if (_protocolKey == "Omron CP Usb Direct")
            {
                string usbPath = @"\\.\OmronUsb0";
                if (_txtUsbPath != null)
                {
                    usbPath = _txtUsbPath.Text.Trim();
                }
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
            else if (_protocolKey == "QJ71E71 Ethernet" || _protocolKey == "MELSEC-Q Ethernet" || _protocolKey == "MELSEC-Q EasySocket")
            {
                bool isUdp = false;
                if (_chkUseUdp != null && _chkUseUdp.Checked)
                {
                    isUdp = true;
                }
                byte networkNo = ResolveNetworkNumber(_txtNetworkNo?.Text);
                byte pcNo = ResolvePcNumber(_txtPcNo?.Text);
                ushort destModuleIo = ResolveDestinationModuleIoFromCpuNo(_txtCpuNo?.Text);
                if (_protocolKey == "MELSEC-Q EasySocket")
                {
                    NWMitsubishiEasySocket easyClient = new NWMitsubishiEasySocket(
                        ip,
                        port,
                        useUdp: isUdp,
                        networkNumber: networkNo,
                        pcNumber: pcNo,
                        destinationModuleIo: destModuleIo,
                        autoReconnect: autoReconnect);
                    client = easyClient;
                }
                else if (_protocolKey == "MELSEC-Q Ethernet")
                {
                    NWMitsubishiMelsecQ qClient = new NWMitsubishiMelsecQ(ip, port, autoReconnect);
                    qClient.UseUDP = isUdp;
                    qClient.NetworkNumber = networkNo;
                    qClient.PcNumber = pcNo;
                    qClient.DestinationModuleIo = destModuleIo;
                    client = qClient;
                }
                else
                {
                    NWMitsubishiQJ71E71Ethernet qClient = new NWMitsubishiQJ71E71Ethernet(ip, port, autoReconnect);
                    qClient.UseUDP = isUdp;
                    qClient.NetworkNumber = networkNo;
                    qClient.PcNumber = pcNo;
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
                    int.TryParse(_txtRack.Text.Trim(), out rack);
                }

                int slot = 1;
                if (_txtSlot != null)
                {
                    int.TryParse(_txtSlot.Text.Trim(), out slot);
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

        // =====================================================================
        // BOTTOM "HOW TO" TAB CONTROL (1. Connect, 2. Read, 3. Write, 4. Address List)
        // =====================================================================

        private void BuildHowToBottomPanel()
        {
            _pnlHowToContainer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 300,
                Padding = new Padding(4, 2, 4, 4),
                BackColor = Color.FromArgb(245, 246, 250)
            };

            GroupBox grpHowTo = new GroupBox
            {
                Text = "How To & Protocol Reference (" + _protocolKey + ")",
                Dock = DockStyle.Fill,
                Padding = new Padding(6, 4, 6, 6)
            };

            _tabHowTo = new TabControl
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular)
            };

            // Tab 1: 1. Connect
            TabPage tabConnect = new TabPage("1. Connect");
            _txtHowToConnect = CreateCodeViewTextBox(tabConnect);

            // Tab 2: 2. Read
            TabPage tabRead = new TabPage("2. Read");
            _txtHowToRead = CreateCodeViewTextBox(tabRead);

            // Tab 3: 3. Write
            TabPage tabWrite = new TabPage("3. Write");
            _txtHowToWrite = CreateCodeViewTextBox(tabWrite);

            // Tab 4: 4. Address List
            TabPage tabAddressList = new TabPage("4. Address List");
            _dgvAddressList = CreateAddressListDataGridView();
            tabAddressList.Controls.Add(_dgvAddressList);

            _tabHowTo.TabPages.Add(tabConnect);
            _tabHowTo.TabPages.Add(tabRead);
            _tabHowTo.TabPages.Add(tabWrite);
            _tabHowTo.TabPages.Add(tabAddressList);

            grpHowTo.Controls.Add(_tabHowTo);
            _pnlHowToContainer.Controls.Add(grpHowTo);
        }

        private static TextBox CreateCodeViewTextBox(TabPage parentTab)
        {
            Panel pnlTopAction = new Panel
            {
                Dock = DockStyle.Right,
                Width = 96,
                Padding = new Padding(4),
                BackColor = Color.FromArgb(248, 249, 252)
            };

            TextBox txtCode = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                BackColor = Color.FromArgb(252, 253, 255),
                ForeColor = Color.FromArgb(30, 41, 59),
                Font = new Font("Consolas", 9F)
            };

            Button btnCopy = new Button
            {
                Text = "Copy Code",
                Dock = DockStyle.Top,
                Height = 28,
                FlatStyle = FlatStyle.System
            };
            btnCopy.Click += (s, e) =>
            {
                if (!string.IsNullOrEmpty(txtCode.Text))
                {
                    Clipboard.SetText(txtCode.Text);
                    MessageBox.Show("C# example code copied to Clipboard!", "Copy Code", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };

            pnlTopAction.Controls.Add(btnCopy);
            parentTab.Controls.Add(txtCode);
            parentTab.Controls.Add(pnlTopAction);
            return txtCode;
        }

        private static DataGridView CreateAddressListDataGridView()
        {
            DataGridView dgv = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                GridColor = Color.FromArgb(226, 232, 240),
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                Font = new Font("Segoe UI", 8.75F)
            };

            dgv.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(238, 242, 248);
            dgv.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(30, 41, 59);
            dgv.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 8.75F, FontStyle.Bold);
            dgv.EnableHeadersVisualStyles = false;
            dgv.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 250, 252);

            dgv.Columns.Add("colArea", "Memory / Area");
            dgv.Columns.Add("colPrefix", "Prefix / Format");
            dgv.Columns.Add("colExample", "Example Address");
            dgv.Columns.Add("colDataType", "Data Type");
            dgv.Columns.Add("colAccess", "Access");
            dgv.Columns.Add("colDesc", "Description / Range & Notes");

            dgv.Columns[0].FillWeight = 18;
            dgv.Columns[1].FillWeight = 14;
            dgv.Columns[2].FillWeight = 18;
            dgv.Columns[3].FillWeight = 16;
            dgv.Columns[4].FillWeight = 10;
            dgv.Columns[5].FillWeight = 24;

            return dgv;
        }

        private void PopulateHowToTabs()
        {
            if (_txtHowToConnect == null)
            {
                return;
            }

            string ip = "127.0.0.1";
            if (_txtIp != null)
            {
                ip = _txtIp.Text.Trim();
            }

            string port = "502";
            if (_txtPort != null)
            {
                port = _txtPort.Text.Trim();
            }

            string station = "1";
            if (_txtStation != null)
            {
                station = _txtStation.Text.Trim();
            }

            string dstNode = "0";
            if (_txtDestNode != null)
            {
                dstNode = _txtDestNode.Text.Trim();
            }

            string srcNode = "1";
            if (_txtSourceNode != null)
            {
                srcNode = _txtSourceNode.Text.Trim();
            }

            string connTime = "3000";
            if (_txtConnTime != null)
            {
                connTime = _txtConnTime.Text.Trim();
            }

            string recvTime = "3000";
            if (_txtRecvTime != null)
            {
                recvTime = _txtRecvTime.Text.Trim();
            }

            string autoRecStr = "false";
            if (_chkAutoReconnect != null && _chkAutoReconnect.Checked)
            {
                autoRecStr = "true";
            }

            string className = "NWModbusTcp";
            string ctorArgs = "\"" + ip + "\", " + port + ", slaveId: " + station + ", autoReconnect: " + autoRecStr;
            string extraProps = "plc.ConnectTimeout = " + connTime + ";\r\nplc.ReceiveTimeout = " + recvTime + ";";
            string bitAddr = "0x1";
            string wordAddr = "4x1";
            string floatAddr = "4x10";
            string strAddr = "4x20";
            bool hasMultiSlaveExample = true;

            if (_protocolKey == "Modbus Tcp")
            {
                string zeroBasedStr = "false";
                if (_chkAddressFromZero != null && _chkAddressFromZero.Checked)
                {
                    zeroBasedStr = "true";
                }
                string endianStr = "CDAB";
                if (_cmbDataFormat != null && _cmbDataFormat.SelectedItem != null)
                {
                    endianStr = _cmbDataFormat.SelectedItem.ToString() ?? "CDAB";
                }
                className = "NWModbusTcp";
                ctorArgs = "\"" + ip + "\", port: " + port + ", slaveId: " + station + ", zeroBasedAddressing: " + zeroBasedStr + ", autoReconnect: " + autoRecStr;
                extraProps = "plc.ConnectTimeout = " + connTime + ";\r\nplc.ReceiveTimeout = " + recvTime + ";\r\nplc.ByteOrder = EndianFormat." + endianStr + ";";
                bitAddr = "0x1";
                wordAddr = "4x1";
                floatAddr = "4x10";
                strAddr = "4x20";
                hasMultiSlaveExample = true;
            }
            else if (_protocolKey == "Modbus RTU over TCP")
            {
                string zeroBasedStr = "false";
                if (_chkAddressFromZero != null && _chkAddressFromZero.Checked) zeroBasedStr = "true";
                string endianStr = "CDAB";
                if (_cmbDataFormat != null && _cmbDataFormat.SelectedItem != null)
                {
                    endianStr = _cmbDataFormat.SelectedItem.ToString() ?? "CDAB";
                }
                className = "NWModbusRTUOverTCP";
                ctorArgs = "\"" + ip + "\", port: " + port + ", slaveId: " + station +
                    ", zeroBasedAddressing: " + zeroBasedStr;
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";\r\nplc.ConnectTimeout = " + connTime +
                    ";\r\nplc.ReceiveTimeout = " + recvTime + ";\r\nplc.ByteOrder = EndianFormat." + endianStr + ";";
                hasMultiSlaveExample = true;
            }
            else if (_protocolKey == "Modbus Serial Rtu")
            {
                string com = "COM1";
                if (_cmbComPort != null) com = _cmbComPort.Text.Trim();
                string baud = "9600";
                if (_cmbBaudRate != null) baud = _cmbBaudRate.Text;
                string dBits = "8";
                if (_cmbDataBits != null) dBits = _cmbDataBits.Text;
                string par = "None";
                if (_cmbParity != null) par = _cmbParity.Text;
                string sBits = "One";
                if (_cmbStopBits != null) sBits = _cmbStopBits.Text;
                string zeroBasedStr = "false";
                if (_chkAddressFromZero != null && _chkAddressFromZero.Checked)
                {
                    zeroBasedStr = "true";
                }
                string endianStr = "CDAB";
                if (_cmbDataFormat != null && _cmbDataFormat.SelectedItem != null)
                {
                    endianStr = _cmbDataFormat.SelectedItem.ToString() ?? "CDAB";
                }

                className = "NWModbusRTU";
                ctorArgs = "\"" + com + "\", baudRate: " + baud + ", slaveId: " + station +
                    ", Parity." + par + ", dataBits: " + dBits + ", StopBits." + sBits +
                    ", zeroBasedAddressing: " + zeroBasedStr + ", autoReconnect: " + autoRecStr;
                extraProps = "plc.ReceiveTimeout = " + recvTime + ";\r\nplc.ByteOrder = EndianFormat." + endianStr + ";";
                bitAddr = "0x1";
                wordAddr = "4x1";
                floatAddr = "4x10";
                strAddr = "4x20";
                hasMultiSlaveExample = true;
            }
            else if (_protocolKey == "Haiwell Tcp")
            {
                className = "NWHaiwellTcp";
                ctorArgs = "\"" + ip + "\", port: " + port + ", stationId: " + station + ", autoReconnect: " + autoRecStr;
                extraProps = "plc.ConnectTimeout = " + connTime + ";\r\nplc.ReceiveTimeout = " + recvTime + "; // Default ByteOrder: EndianFormat.CDAB (Weintek Standard)";
                bitAddr = "M0";
                wordAddr = "V0";
                floatAddr = "V10";
                strAddr = "V20";
                hasMultiSlaveExample = true;
            }
            else if (_protocolKey == "Haiwell Serial Rtu")
            {
                string com = "COM1";
                if (_cmbComPort != null) com = _cmbComPort.Text.Trim();
                string baud = "19200";
                if (_cmbBaudRate != null) baud = _cmbBaudRate.Text;
                string dBits = "8";
                if (_cmbDataBits != null) dBits = _cmbDataBits.Text;
                string par = "None";
                if (_cmbParity != null) par = _cmbParity.Text;
                string sBits = "Two";
                if (_cmbStopBits != null) sBits = _cmbStopBits.Text;

                className = "NWHaiwellSerial";
                ctorArgs = "\"" + com + "\", baudRate: " + baud + ", stationId: " + station + ", Parity." + par + ", dataBits: " + dBits + ", StopBits." + sBits + ", autoReconnect: " + autoRecStr;
                extraProps = "plc.ReceiveTimeout = " + recvTime + ";";
                bitAddr = "M0";
                wordAddr = "V0";
                floatAddr = "V10";
                strAddr = "V20";
                hasMultiSlaveExample = true;
            }
            else if (_protocolKey == "Omron Fins Tcp")
            {
                string modelStr = "CPSeries";
                if (_cmbOmronModel != null) modelStr = _cmbOmronModel.Text;
                className = "NWOmronFinsTcp";
                ctorArgs = "\"" + ip + "\", port: " + port + ", destinationNode: " + dstNode + ", sourceNode: " + srcNode + ", autoReconnect: " + autoRecStr + ", OmronPlcModel." + modelStr;
                extraProps = "plc.ConnectTimeout = " + connTime + ";\r\nplc.ReceiveTimeout = " + recvTime + ";";
                bitAddr = "W0.00";
                wordAddr = "D0";
                floatAddr = "D10";
                strAddr = "D20";
                hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "Omron Fins Udp")
            {
                string modelStr = "CPSeries";
                if (_cmbOmronModel != null) modelStr = _cmbOmronModel.Text;
                className = "NWOmronFinsUdp";
                ctorArgs = "\"" + ip + "\", port: " + port + ", destinationNode: " + dstNode + ", sourceNode: " + srcNode + ", autoReconnect: " + autoRecStr + ", OmronPlcModel." + modelStr;
                extraProps = "plc.ReceiveTimeout = " + recvTime + ";";
                bitAddr = "W0.00";
                wordAddr = "D0";
                floatAddr = "D10";
                strAddr = "D20";
                hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "Omron HostLink Serial")
            {
                string com = "COM1";
                if (_cmbComPort != null) com = _cmbComPort.Text.Trim();
                string baud = "9600";
                if (_cmbBaudRate != null) baud = _cmbBaudRate.Text;
                string dBits = "7";
                if (_cmbDataBits != null) dBits = _cmbDataBits.Text;
                string par = "Even";
                if (_cmbParity != null) par = _cmbParity.Text;
                string sBits = "Two";
                if (_cmbStopBits != null) sBits = _cmbStopBits.Text;
                string modelStr = "CPSeries";
                if (_cmbOmronModel != null) modelStr = _cmbOmronModel.Text;

                className = "NWOmronSerial";
                ctorArgs = "\"" + com + "\", baudRate: " + baud + ", Parity." + par + ", dataBits: " + dBits + ", StopBits." + sBits + ", unitNumber: " + station + ", autoReconnect: " + autoRecStr + ", OmronPlcModel." + modelStr;
                extraProps = "plc.ReceiveTimeout = " + recvTime + ";";
                bitAddr = "CIO0.00";
                wordAddr = "D0";
                floatAddr = "D10";
                strAddr = "D20";
                hasMultiSlaveExample = true;
            }
            else if (_protocolKey == "Omron CP Usb Direct")
            {
                string usbPath = @"\\.\OmronUsb0";
                if (_txtUsbPath != null) usbPath = _txtUsbPath.Text.Trim();
                className = "NWOmronUsb";
                ctorArgs = "@\"" + usbPath + "\", destinationNode: 0, sourceNode: 1, autoReconnect: " + autoRecStr;
                extraProps = "plc.ReceiveTimeout = " + recvTime + ";";
                bitAddr = "W0.00";
                wordAddr = "D0";
                floatAddr = "D10";
                strAddr = "D20";
                hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "NetToCXSim.Core")
            {
                className = "NetToCXSim.Core.OmronSimulatorEngine";
                ctorArgs = "";
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";";
                bitAddr = "W0.00";
                wordAddr = "D0";
                floatAddr = "D10";
                strAddr = "D20";
                hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "NetToIDECWindldr.Core")
            {
                className = "NWIdecWindLdrSimulator";
                ctorArgs = "";
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";";
                bitAddr = "M0";
                wordAddr = "D0";
                floatAddr = "D10";
                strAddr = "D20";
                hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "NetToMachineExpertBasic.Core")
            {
                className = "NWMachineExpertBasicSimulator";
                ctorArgs = "";
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";";
                bitAddr = "%M0";
                wordAddr = "%MW0";
                floatAddr = "%MW10";
                strAddr = "%MW20";
                hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "NetToHaiwellHappy.Core")
            {
                className = "NetToHaiwellHappy.Core.HaiwellSimulatorEngine";
                ctorArgs = "";
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";";
                bitAddr = "M0";
                wordAddr = "V0";
                floatAddr = "V10";
                strAddr = "V20";
                hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "FX5U Ethernet")
            {
                string fxByteOrder = "ABCD";
                if (_cmbDataFormat != null && !string.IsNullOrWhiteSpace(_cmbDataFormat.Text))
                {
                    fxByteOrder = _cmbDataFormat.Text;
                }
                className = "NWMitsubishiFX5UEthernet";
                ctorArgs = "\"" + ip + "\", port: " + port;
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";\r\nplc.ConnectTimeout = " + connTime + ";\r\nplc.ReceiveTimeout = " + recvTime + ";\r\nplc.ByteOrder = EndianFormat." + fxByteOrder + ";";
                bitAddr = "M0";
                wordAddr = "D0";
                floatAddr = "D10";
                strAddr = "D20";
                hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "FX3U Ethernet")
            {
                string fxByteOrder = "ABCD";
                if (_cmbDataFormat != null && !string.IsNullOrWhiteSpace(_cmbDataFormat.Text))
                {
                    fxByteOrder = _cmbDataFormat.Text;
                }
                className = "NWMitsubishiFX3UEthernet";
                ctorArgs = "\"" + ip + "\", port: " + port;
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";\r\nplc.ConnectTimeout = " + connTime + ";\r\nplc.ReceiveTimeout = " + recvTime + ";\r\nplc.ByteOrder = EndianFormat." + fxByteOrder + ";";
                bitAddr = "M0";
                wordAddr = "D0";
                floatAddr = "D10";
                strAddr = "D20";
                hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "QJ71E71 Ethernet" || _protocolKey == "MELSEC-Q Ethernet" || _protocolKey == "MELSEC-Q EasySocket")
            {
                string qByteOrder = "ABCD";
                if (_cmbDataFormat != null && !string.IsNullOrWhiteSpace(_cmbDataFormat.Text))
                {
                    qByteOrder = _cmbDataFormat.Text;
                }
                string isUdpStr = "false";
                if (_chkUseUdp != null && _chkUseUdp.Checked)
                {
                    isUdpStr = "true";
                }
                if (_protocolKey == "MELSEC-Q EasySocket")
                {
                    className = "NWMitsubishiEasySocket";
                }
                else if (_protocolKey == "MELSEC-Q Ethernet")
                {
                    className = "NWMitsubishiMelsecQ";
                }
                else
                {
                    className = "NWMitsubishiQJ71E71Ethernet";
                }
                byte networkNo = ResolveNetworkNumber(_txtNetworkNo?.Text);
                byte pcNo = ResolvePcNumber(_txtPcNo?.Text);
                ushort destIo = ResolveDestinationModuleIoFromCpuNo(_txtCpuNo?.Text);
                ctorArgs = "\"" + ip + "\", port: " + port;
                extraProps =
                    "plc.UseUDP = " + isUdpStr + "; // false = TCP, true = UDP\r\n" +
                    "plc.NetworkNumber = " + networkNo + ";\r\n" +
                    "plc.PcNumber = 0x" + pcNo.ToString("X2") + ";\r\n" +
                    "plc.DestinationModuleIo = 0x" + destIo.ToString("X4") + ";\r\n" +
                    "plc.AutoReconnect = " + autoRecStr + ";\r\n" +
                    "plc.ConnectTimeout = " + connTime + ";\r\n" +
                    "plc.ReceiveTimeout = " + recvTime + ";\r\n" +
                    "plc.ByteOrder = EndianFormat." + qByteOrder + ";";
                bitAddr = "M0";
                wordAddr = "D0";
                floatAddr = "D10";
                strAddr = "D20";
                hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "NetToGXSim2.Core")
            {
                className = "NetToGXSim2.Core.GxSimulatorEngine";
                ctorArgs = "";
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";";
                bitAddr = "M0";
                wordAddr = "D0";
                floatAddr = "D10";
                strAddr = "D20";
                hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "NetToGXSim3.Core")
            {
                className = "NetToGXSim3.Core.GxSimulatorEngine";
                ctorArgs = "";
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";";
                bitAddr = "M0";
                wordAddr = "D0";
                floatAddr = "D10";
                strAddr = "D20";
                hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "Keyence Kv Tcp")
            {
                className = "NWKeyenceTcp";
                ctorArgs = "\"" + ip + "\", port: " + port + ", autoReconnect: " + autoRecStr;
                extraProps = "plc.ConnectTimeout = " + connTime + ";\r\nplc.ReceiveTimeout = " + recvTime + ";";
                bitAddr = "MR0";
                wordAddr = "DM100";
                floatAddr = "DM110";
                strAddr = "DM120";
                hasMultiSlaveExample = false;
            }
            else if (_protocolKey == "Keyence Kv Udp")
            {
                className = "NWKeyenceUdp";
                ctorArgs = "\"" + ip + "\", port: " + port + ", autoReconnect: " + autoRecStr;
                extraProps = "plc.ReceiveTimeout = " + recvTime + ";";
                bitAddr = "MR0";
                wordAddr = "DM100";
                floatAddr = "DM110";
                strAddr = "DM120";
                hasMultiSlaveExample = false;
            }
            else if (_protocolKey.StartsWith("IDEC", StringComparison.OrdinalIgnoreCase))
            {
                if (_protocolKey == "IDEC MicroSmart Tcp")
                {
                    className = "NWIdecMicroSmartTcp";
                }
                else if (_protocolKey == "IDEC Micro Tcp")
                {
                    className = "NWIdecMicroTcp";
                }
                else
                {
                    className = "NWIdecFC6ATcp";
                }
                ctorArgs = "\"" + ip + "\", port: " + port + ", stationId: " + station + ", autoReconnect: " + autoRecStr;
                extraProps = "plc.ConnectTimeout = " + connTime + ";\r\nplc.ReceiveTimeout = " + recvTime + ";";
                bitAddr = "M0";
                wordAddr = "D100";
                floatAddr = "D110";
                strAddr = "D120";
                hasMultiSlaveExample = true;
            }
            else if (_protocolKey.StartsWith("Schneider", StringComparison.OrdinalIgnoreCase))
            {
                if (_protocolKey == "Schneider M241 Tcp")
                {
                    className = "NWSchneiderM241Tcp";
                }
                else if (_protocolKey == "Schneider M251 Tcp")
                {
                    className = "NWSchneiderM251Tcp";
                }
                else
                {
                    className = "NWSchneiderM221Tcp";
                }
                ctorArgs = "\"" + ip + "\", port: " + port + ", unitId: " + station + ", autoReconnect: " + autoRecStr;
                extraProps = "plc.ConnectTimeout = " + connTime + ";\r\nplc.ReceiveTimeout = " + recvTime + ";";
                bitAddr = "%M0";
                wordAddr = "%MW0";
                floatAddr = "%MW10";
                strAddr = "%MW20";
                hasMultiSlaveExample = true;
            }
            else if (_protocolKey == "NWDeltaDVPEthernet")
            {
                className = "NWDeltaDVPEthernet";
                ctorArgs = "\"" + ip + "\", port: " + port + ", stationId: " + station;
                extraProps = "plc.AutoReconnect = " + autoRecStr + ";\r\nplc.ConnectTimeout = " + connTime + ";\r\nplc.ReceiveTimeout = " + recvTime + ";";
                bitAddr = "M0";
                wordAddr = "D0";
                floatAddr = "D10";
                strAddr = "D20";
                hasMultiSlaveExample = true;
            }
            else if (_protocolKey == "Siemens S7 Tcp")
            {
                int rackVal = 0;
                if (_txtRack != null)
                {
                    int.TryParse(_txtRack.Text.Trim(), out rackVal);
                }

                int slotVal = 1;
                if (_txtSlot != null)
                {
                    int.TryParse(_txtSlot.Text.Trim(), out slotVal);
                }

                className = "NWSiemensS7Tcp";
                ctorArgs = "\"" + ip + "\", port: " + port + ", rack: " + rackVal + ", slot: " + slotVal + ", autoReconnect: " + autoRecStr;
                extraProps = "plc.ConnectTimeout = " + connTime + ";\r\nplc.ReceiveTimeout = " + recvTime + "; // Default ByteOrder: EndianFormat.ABCD (S7 big-endian)";
                bitAddr = "M0.0";
                wordAddr = "MW100";
                floatAddr = "MD200";
                strAddr = "DB1.DBB20";
                hasMultiSlaveExample = false;
            }

            // 1. Connect Tab Content
            string plcDeclType = "IPlcClient";
            if (_protocolKey == "QJ71E71 Ethernet" || _protocolKey == "MELSEC-Q Ethernet" || _protocolKey == "MELSEC-Q EasySocket")
            {
                plcDeclType = "var";
            }

            _txtHowToConnect.Text =
                "// ==========================================================================\r\n" +
                "// HOW TO CONNECT (" + _protocolKey + ")\r\n" +
                "// ==========================================================================\r\n" +
                "using NWPLC;\r\n\r\n" +
                plcDeclType + " plc = new " + className + "(" + ctorArgs + ");\r\n" +
                extraProps + "\r\n\r\n" +
                "// Connect Asynchronously (or use plc.Connect() for Synchronous)\r\n" +
                "var connRes = await plc.ConnectAsync();\r\n" +
                "if (!connRes.IsSuccess)\r\n" +
                "{\r\n" +
                "    MessageBox.Show(\"Connect Failed: \" + connRes.ErrorMessage);\r\n" +
                "    return;\r\n" +
                "}\r\n\r\n" +
                "// Disconnect when application closes\r\n" +
                "plc.Disconnect();";

            // 2. Read Tab Content
            string stringReadBlock;
            if (_protocolKey == "Siemens S7 Tcp")
            {
                stringReadBlock =
                    "// --- STRING READ (S7 STRING: length = maximum characters, 2-byte [max][actual] header parsed by driver) ---\r\n" +
                    "var rStr = await plc.ReadStringAsync(\"" + strAddr + "\", length: 20, encoding: Encoding.ASCII);\r\n\r\n" +
                    "if (rStr.IsSuccess)\r\n" +
                    "{\r\n" +
                    "    Console.WriteLine(\"String: \" + rStr.Data);\r\n" +
                    "}\r\n" +
                    "else\r\n" +
                    "{\r\n" +
                    "    Console.WriteLine(\"String Read Error: \" + rStr.ErrorMessage);\r\n" +
                    "}\r\n\r\n";
            }
            else
            {
                stringReadBlock =
                    "// --- STRING READ (length = number of 16-bit registers to read) ---\r\n" +
                    "// Example: start at " + strAddr + " with length: 5 reads 5 consecutive 16-bit registers.\r\n" +
                    "// 1) 1 register = 1 character -> length: 5 reads up to 5 characters (high byte of each register).\r\n" +
                    "var rStr1Ch     = await plc.ReadStringAsync(\"" + strAddr + "\", length: 5, dataFormat: StringDataFormat.OneRegisterIs1Character, encoding: Encoding.ASCII);\r\n" +
                    "// 2) 1 register = 2 characters (non-swap, high byte then low byte) -> length: 5 reads up to 10 characters.\r\n" +
                    "var rStr2Ch     = await plc.ReadStringAsync(\"" + strAddr + "\", length: 5, dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap, encoding: Encoding.ASCII);\r\n" +
                    "// 3) 1 register = 2 characters (swap, low byte then high byte) -> length: 5 reads up to 10 characters.\r\n" +
                    "var rStr2ChSwap = await plc.ReadStringAsync(\"" + strAddr + "\", length: 5, dataFormat: StringDataFormat.OneRegisterIs2CharacterSwap, encoding: Encoding.ASCII);\r\n\r\n" +
                    "if (rStr2ChSwap.IsSuccess)\r\n" +
                    "{\r\n" +
                    "    Console.WriteLine(\"String: \" + rStr2ChSwap.Data);\r\n" +
                    "}\r\n" +
                    "else\r\n" +
                    "{\r\n" +
                    "    Console.WriteLine(\"String Read Error: \" + rStr2ChSwap.ErrorMessage);\r\n" +
                    "}\r\n\r\n";
            }

            string readSnippet =
                "// ==========================================================================\r\n" +
                "// HOW TO READ DATA (" + _protocolKey + ")\r\n" +
                "// Every read returns PlcResult<T> with IsSuccess, Data, and ErrorMessage.\r\n" +
                "// ==========================================================================\r\n\r\n" +
                "// --- A. SINGLE READ (Sync & Async) ---\r\n" +
                "var rBit = await plc.ReadBoolAsync(\"" + bitAddr + "\");\r\n" +
                "var rI16 = await plc.ReadInt16Async(\"" + wordAddr + "\");\r\n" +
                "var rU16 = await plc.ReadUInt16Async(\"" + wordAddr + "\");\r\n" +
                "var rI32 = await plc.ReadInt32Async(\"" + wordAddr + "\");\r\n" +
                "var rFlt = await plc.ReadFloatAsync(\"" + floatAddr + "\");\r\n\r\n" +
                stringReadBlock +
                "if (rI16.IsSuccess)\r\n" +
                "{\r\n" +
                "    Console.WriteLine(\"Value: \" + rI16.Data);\r\n" +
                "}\r\n" +
                "else\r\n" +
                "{\r\n" +
                "    Console.WriteLine(\"Error: \" + rI16.ErrorMessage);\r\n" +
                "}\r\n\r\n" +
                "// --- B. MULTIPLE / BATCH READ (quantity > 1) ---\r\n" +
                "var batchWords  = await plc.ReadInt16Async(\"" + wordAddr + "\", quantity: 10);\r\n" +
                "var batchFloats = await plc.ReadFloatAsync(\"" + floatAddr + "\", quantity: 5);";

            if (hasMultiSlaveExample)
            {
                readSnippet +=
                    "\r\n\r\n// --- C. MULTI-SLAVE / STATION OVERRIDE READ (Optional slaveId) ---\r\n" +
                    "var slave2Data  = await plc.ReadFloatAsync(\"" + floatAddr + "\", quantity: 3, slaveId: 2);";
            }
            else if (_protocolKey == "QJ71E71 Ethernet" || _protocolKey == "MELSEC-Q Ethernet" || _protocolKey == "MELSEC-Q EasySocket")
            {
                readSnippet +=
                    "\r\n\r\n// --- C. MULTI-CPU READ (e.g., CPU No 2 -> DestinationModuleIo = 0x03E1) ---\r\n" +
                    "plc.DestinationModuleIo = 0x03E1; // CPU 1 = 0x03E0, CPU 2 = 0x03E1, CPU 3 = 0x03E2, CPU 4 = 0x03E3\r\n" +
                    "var cpu2Val = await plc.ReadInt16Async(\"" + wordAddr + "\");";
            }

            _txtHowToRead.Text = readSnippet;

            // 3. Write Tab Content
            string stringWriteBlock;
            if (_protocolKey == "Siemens S7 Tcp")
            {
                stringWriteBlock =
                    "// --- STRING WRITE (S7 STRING: characterLength = capacity in characters; header [max][actual] auto-written, rest padded 0x00) ---\r\n" +
                    "var wStr = await plc.WriteStringAsync(\"" + strAddr + "\", \"HELLO\", characterLength: 20, dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap, encoding: Encoding.ASCII);\r\n\r\n" +
                    "if (!wStr.IsSuccess)\r\n" +
                    "{\r\n" +
                    "    Console.WriteLine(\"String Write Error: \" + wStr.ErrorMessage);\r\n" +
                    "}\r\n\r\n";
            }
            else
            {
                stringWriteBlock =
                    "// --- STRING WRITE (characterLength = total PLC field width in characters; remaining bytes padded with 0x00) ---\r\n" +
                    "// 1) 1 register = 1 character -> characterLength: 5 writes 5 registers (read back with length: 5).\r\n" +
                    "var wStr1Ch     = await plc.WriteStringAsync(\"" + strAddr + "\", \"HELLO\", characterLength: 5, dataFormat: StringDataFormat.OneRegisterIs1Character, encoding: Encoding.ASCII);\r\n" +
                    "// 2) 1 register = 2 characters (non-swap, high byte first) -> characterLength: 10 writes 5 registers (read back with length: 5).\r\n" +
                    "var wStr2Ch     = await plc.WriteStringAsync(\"" + strAddr + "\", \"HELLO\", characterLength: 10, dataFormat: StringDataFormat.OneRegisterIs2CharacterNonSwap, encoding: Encoding.ASCII);\r\n" +
                    "// 3) 1 register = 2 characters (swap, low byte first) -> characterLength: 10 writes 5 registers (read back with length: 5).\r\n" +
                    "var wStr2ChSwap = await plc.WriteStringAsync(\"" + strAddr + "\", \"HELLO\", characterLength: 10, dataFormat: StringDataFormat.OneRegisterIs2CharacterSwap, encoding: Encoding.ASCII);\r\n\r\n" +
                    "if (!wStr2ChSwap.IsSuccess)\r\n" +
                    "{\r\n" +
                    "    Console.WriteLine(\"String Write Error: \" + wStr2ChSwap.ErrorMessage);\r\n" +
                    "}\r\n\r\n";
            }

            string writeSnippet =
                "// ==========================================================================\r\n" +
                "// HOW TO WRITE DATA (" + _protocolKey + ")\r\n" +
                "// Every write returns PlcResult with IsSuccess and ErrorMessage.\r\n" +
                "// ==========================================================================\r\n\r\n" +
                "// --- A. SINGLE WRITE (Sync & Async) ---\r\n" +
                "var wBit = await plc.WriteBoolAsync(\"" + bitAddr + "\", true);\r\n" +
                "var wI16 = await plc.WriteInt16Async(\"" + wordAddr + "\", 1234);\r\n" +
                "var wI32 = await plc.WriteInt32Async(\"" + wordAddr + "\", 100000);\r\n" +
                "var wFlt = await plc.WriteFloatAsync(\"" + floatAddr + "\", 230.5f);\r\n\r\n" +
                stringWriteBlock +
                "if (!wI16.IsSuccess)\r\n" +
                "{\r\n" +
                "    Console.WriteLine(\"Write Error: \" + wI16.ErrorMessage);\r\n" +
                "}\r\n\r\n" +
                "// --- B. MULTIPLE / BATCH ARRAY WRITE ---\r\n" +
                "var wArrBit = await plc.WriteBoolAsync(\"" + bitAddr + "\", new bool[] { true, false, true });\r\n" +
                "var wArrI16 = await plc.WriteInt16Async(\"" + wordAddr + "\", new short[] { 10, 20, 30, 40 });\r\n" +
                "var wArrFlt = await plc.WriteFloatAsync(\"" + floatAddr + "\", new float[] { 12.5f, 50.0f });";

            if (hasMultiSlaveExample)
            {
                writeSnippet +=
                    "\r\n\r\n// --- C. MULTI-SLAVE / STATION OVERRIDE WRITE (Optional slaveId) ---\r\n" +
                    "var wSlave2 = await plc.WriteInt16Async(\"" + wordAddr + "\", 500, slaveId: 2);";
            }
            else if (_protocolKey == "QJ71E71 Ethernet" || _protocolKey == "MELSEC-Q Ethernet" || _protocolKey == "MELSEC-Q EasySocket")
            {
                writeSnippet +=
                    "\r\n\r\n// --- C. MULTI-CPU WRITE (e.g., CPU No 2 -> DestinationModuleIo = 0x03E1) ---\r\n" +
                    "plc.DestinationModuleIo = 0x03E1; // CPU 1 = 0x03E0, CPU 2 = 0x03E1, CPU 3 = 0x03E2, CPU 4 = 0x03E3\r\n" +
                    "var wCpu2 = await plc.WriteInt16Async(\"" + wordAddr + "\", 500);";
            }

            _txtHowToWrite.Text = writeSnippet;

            // 4. Address List Tab Rows
            PopulateAddressListRows();
        }

        private void PopulateAddressListRows()
        {
            _dgvAddressList.Rows.Clear();

            if (_protocolKey == "Modbus Tcp")
            {
                _dgvAddressList.Rows.Add("Coil (0x)", "0x / 00001", "0x1, 00001", "Bit (Bool)", "Read / Write", "FC01 Read Coils, FC05/FC15 Write Coils");
                _dgvAddressList.Rows.Add("Discrete Input (1x)", "1x / 10001", "1x1, 10001", "Bit (Bool)", "Read Only", "FC02 Read Discrete Inputs");
                _dgvAddressList.Rows.Add("Input Register (3x)", "3x / 30001", "3x1, 30001", "Word / Float / Int32", "Read Only", "FC04 Read Input Registers");
                _dgvAddressList.Rows.Add("Input Register Bit (3x.b)", "3x_Bit / 3x.bit", "3x1.0, 3x10.15", "Bit (Bool)", "Read Only", "Bit 0..15 extraction inside Input Register");
                _dgvAddressList.Rows.Add("Holding Register (4x)", "4x / 40001 / D", "4x1, 40001, 100", "Word / Float / Int32 / String", "Read / Write", "FC03 Read, FC06/FC16 Write Holding Registers");
                _dgvAddressList.Rows.Add("Holding Register Bit (4x.b)", "4x_Bit / 4x.bit", "4x1.5, 40001.0", "Bit (Bool)", "Read / Write", "Safe Read-Modify-Write bit 0..15 in Holding Register");
                _dgvAddressList.Rows.Add("Multi-Slave Prefix", "<slave>#<addr> / s=<slave>;<addr>", "2#4x1, s=3;4x10", "Any Bit / Word", "Read / Write", "Routes request to specific RS485 Slave ID via Gateway");
            }
            else if (_protocolKey == "Modbus RTU over TCP")
            {
                _dgvAddressList.Rows.Add("Coil (0x)", "0x / 00001", "0x1, 00001", "Bit (Bool)", "Read / Write", "FC01 Read, FC05/FC15 Write Coils");
                _dgvAddressList.Rows.Add("Discrete Input (1x)", "1x / 10001", "1x1, 10001", "Bit (Bool)", "Read Only", "FC02 Read Discrete Inputs");
                _dgvAddressList.Rows.Add("Input Register (3x)", "3x / 30001", "3x1, 30001", "Word / Float / Int32", "Read Only", "FC04 Read Input Registers");
                _dgvAddressList.Rows.Add("Input Register Bit (3x.b)", "3x_Bit / 3x.bit", "3x1.0, 3x10.15", "Bit (Bool)", "Read Only", "Bit 0..15 extraction inside Input Register");
                _dgvAddressList.Rows.Add("Holding Register (4x)", "4x / 40001 / D", "4x1, 40001, 100", "Word / Float / Int32 / String", "Read / Write", "FC03 Read, FC06/FC16 Write Holding Registers");
                _dgvAddressList.Rows.Add("Holding Register Bit (4x.b)", "4x_Bit / 4x.bit", "4x1.5, 40001.0", "Bit (Bool)", "Read / Write", "Safe Read-Modify-Write bit 0..15 in Holding Register");
                _dgvAddressList.Rows.Add("Multi-Slave Prefix", "<slave>#<addr> / s=<slave>;<addr>", "2#4x1, s=3;4x10", "Any Bit / Word", "Read / Write", "Selects the RTU Slave ID inside the TCP frame");
            }
            else if (_protocolKey == "Modbus Serial Rtu")
            {
                _dgvAddressList.Rows.Add("Coil (0x)", "0x / 00001", "0x1, 00001", "Bit (Bool)", "Read / Write", "FC01 Read Coils, FC05/FC15 Write Coils (RTU)");
                _dgvAddressList.Rows.Add("Discrete Input (1x)", "1x / 10001", "1x1, 10001", "Bit (Bool)", "Read Only", "FC02 Read Discrete Inputs (RTU)");
                _dgvAddressList.Rows.Add("Input Register (3x)", "3x / 30001", "3x1, 30001", "Word / Float / Int32", "Read Only", "FC04 Read Input Registers (RTU)");
                _dgvAddressList.Rows.Add("Input Register Bit (3x.b)", "3x_Bit / 3x.bit", "3x1.0, 3x10.15", "Bit (Bool)", "Read Only", "Bit 0..15 extraction inside Input Register");
                _dgvAddressList.Rows.Add("Holding Register (4x)", "4x / 40001 / D", "4x1, 40001, 100", "Word / Float / Int32 / String", "Read / Write", "FC03 Read, FC06/FC16 Write Holding Registers (RTU)");
                _dgvAddressList.Rows.Add("Holding Register Bit (4x.b)", "4x_Bit / 4x.bit", "4x1.5, 40001.0", "Bit (Bool)", "Read / Write", "Safe Read-Modify-Write bit 0..15 in Holding Register");
                _dgvAddressList.Rows.Add("Multi-Slave Prefix", "<slave>#<addr> / s=<slave>;<addr>", "2#4x1, s=3;4x10", "Any Bit / Word", "Read / Write", "Overrides the serial Slave ID per request");
            }
            else if (_protocolKey == "NetToIDECWindldr.Core")
            {
                _dgvAddressList.Rows.Add("Digital input", "I / X", "I0, X0", "Bit (Bool)", "Read / Write", "Simulator input relay");
                _dgvAddressList.Rows.Add("Digital output", "Q / Y", "Q0, Y0", "Bit (Bool)", "Read / Write", "Simulator output relay");
                _dgvAddressList.Rows.Add("Internal relay", "M / R / L", "M0, R0, L0", "Bit (Bool)", "Read / Write", "Internal, shift and link relays");
                _dgvAddressList.Rows.Add("Timer and counter contacts", "T / C", "T0, C0", "Bit (Bool)", "Read / Write", "Contact state");
                _dgvAddressList.Rows.Add("Data register", "D", "D0, D100", "Word", "Read / Write", "16-bit data register");
                _dgvAddressList.Rows.Add("Register bit", "D.bit", "D100.5", "Bit (Bool)", "Read / Write", "Bit 0 to 15 in a register");
                _dgvAddressList.Rows.Add("Timer values", "TP / TC", "TP0, TC0", "Word", "Read / Write", "Preset and current value");
                _dgvAddressList.Rows.Add("Counter values", "CP / CC", "CP0, CC0", "Word", "Read / Write", "Preset and current value");
            }
            else if (_protocolKey == "NetToMachineExpertBasic.Core")
            {
                _dgvAddressList.Rows.Add("Digital input", "%I", "%I0.0, I0.1", "Bit (Bool)", "Read / Write", "Input channel on the simulated CPU");
                _dgvAddressList.Rows.Add("Digital output", "%Q", "%Q0.0, Q0.1", "Bit (Bool)", "Read / Write", "Output channel on the simulated CPU");
                _dgvAddressList.Rows.Add("Memory bit", "%M", "%M0, M10", "Bit (Bool)", "Read / Write", "Internal relay");
                _dgvAddressList.Rows.Add("Memory word", "%MW", "%MW0, MW10", "Word", "Read / Write", "16-bit memory word");
                _dgvAddressList.Rows.Add("Word bit", "%MW:X", "%MW10:X3", "Bit (Bool)", "Read / Write", "Bit 0 to 15 in a memory word");
            }
            else if (_protocolKey == "NetToHaiwellHappy.Core")
            {
                _dgvAddressList.Rows.Add("Digital I/O", "X / Y", "X0, Y0", "Bit (Bool)", "Read / Write", "Direct simulator memory; X writes update the input source");
                _dgvAddressList.Rows.Add("Bit Areas", "M/T/C/SM/S/LM", "M0, T0, C0, SM0, S0, LM0", "Bit (Bool)", "Read / Write", "Simulator bit memory");
                _dgvAddressList.Rows.Add("Analog", "AI / AQ", "AI0, AQ0", "Word", "Read / Write", "Analog input and output memory");
                _dgvAddressList.Rows.Add("Data Registers", "V/TV/CV/SV/LV", "V0, TV0, CV0, SV0, LV0", "Word / Float / String", "Read / Write", "Simulator word memory (ABCD)");
                _dgvAddressList.Rows.Add("Register Bit", "V.bit", "V10.3", "Bit (Bool)", "Read / Write", "Bit 0..15 in a word");
                _dgvAddressList.Rows.Add("Raw Address", "0..65535", "33280", "Word / Bit", "Read / Write", "Haiwell internal memory address");
            }
            else if (_protocolKey.StartsWith("Haiwell", StringComparison.OrdinalIgnoreCase))
            {
                _dgvAddressList.Rows.Add("Digital Input (X)", "X", "X0, X1, X10", "Bit (Bool)", "Read Only", "External Digital Inputs");
                _dgvAddressList.Rows.Add("Digital Output (Y)", "Y", "Y0, Y1, Y10", "Bit (Bool)", "Read / Write", "External Digital Outputs");
                _dgvAddressList.Rows.Add("Internal Relay (M)", "M", "M0, M100", "Bit (Bool)", "Read / Write", "Internal Auxiliary Bit Relays (M0..M12287)");
                _dgvAddressList.Rows.Add("Step Relay (S)", "S", "S0, S10", "Bit (Bool)", "Read / Write", "Step / State Relays (S0..S2047)");
                _dgvAddressList.Rows.Add("Timer / Counter Bit", "T / C", "T0, C0", "Bit (Bool)", "Read / Write", "Timer / Counter Contact Status");
                _dgvAddressList.Rows.Add("Data Register (V)", "V / D", "V0, V100, D100", "Word / Int32 / Float / String", "Read / Write", "General Data Registers (V0..V14847) - 32-bit Order: CDAB");
                _dgvAddressList.Rows.Add("Register Bit (V.bit)", "V.b / D.b", "V100.0, V100.15", "Bit (Bool)", "Read / Write", "Bit 0..15 access inside V/D Data Register");
                _dgvAddressList.Rows.Add("Timer / Counter Present Value", "TV / CV / TCV / CCV", "TV0, CV0, TCV0", "Word (16-bit)", "Read / Write", "Timer / Counter Current Value Registers");
                _dgvAddressList.Rows.Add("Analog Input / Output", "AI / AQ", "AI0, AQ0", "Word (16-bit)", "Read / Write", "AI (Read Only), AQ (Read/Write)");
                _dgvAddressList.Rows.Add("System Bit / Register", "SM / SV", "SM0, SV0", "Bit / Word", "Read / Write", "Special System Relays and Registers");
            }
            else if (_protocolKey.StartsWith("Omron", StringComparison.OrdinalIgnoreCase) || _protocolKey == "NetToCXSim.Core")
            {
                _dgvAddressList.Rows.Add("Data Memory (DM)", "D / DM", "D0, D100, DM200", "Word / Int32 / Float / String", "Read / Write", "Data Memory Words (D0..D32767)");
                _dgvAddressList.Rows.Add("Data Memory Bit (DM.b)", "D.bit / DM.bit", "D100.00, D100.15", "Bit (Bool)", "Read / Write", "Bit 0..15 access in Data Memory");
                _dgvAddressList.Rows.Add("Core I/O Word (CIO)", "CIO", "CIO0, CIO100", "Word (16-bit)", "Read / Write", "I/O, Internal Relay & Link Area Words");
                _dgvAddressList.Rows.Add("Core I/O Bit (CIO.b)", "CIO.bit", "CIO0.00, CIO10.15", "Bit (Bool)", "Read / Write", "Channel.Bit access in CIO area");
                _dgvAddressList.Rows.Add("Work Area (W)", "W / W.bit", "W0, W0.00, W10.05", "Word / Bit", "Read / Write", "Internal Work Relay Words & Bits (W0..W511)");
                _dgvAddressList.Rows.Add("Holding Area (H)", "H / H.bit", "H0, H10.00", "Word / Bit", "Read / Write", "Retentive Holding Area Words & Bits (H0..H1535)");
                _dgvAddressList.Rows.Add("Auxiliary Area (A)", "A / A.bit", "A0, A100.00", "Word / Bit", "Read / Write", "Auxiliary System Area Words & Bits (A0..A959)");
                _dgvAddressList.Rows.Add("Extended Memory (EM)", "E / EM / EMn_", "EM0, E0_100", "Word / Int32 / Float", "Read / Write", "Extended Data Memory Banks");
                _dgvAddressList.Rows.Add("Timer / Counter PV", "TIM / CNT / T / C", "T0, C0", "Word (16-bit)", "Read / Write", "Timer / Counter Completion Flag & Present Value");
            }
            else if (_protocolKey.StartsWith("Keyence", StringComparison.OrdinalIgnoreCase))
            {
                _dgvAddressList.Rows.Add("Data Memory (DM)", "DM / D", "DM100, D100", "Word / Int32 / Float / String", "Read / Write", "Data Memory Registers (DM0..DM65534)");
                _dgvAddressList.Rows.Add("Data Memory Bit (DM.b)", "DM.bit", "DM100.0, DM100.15", "Bit (Bool)", "Read / Write", "Bit 0..15 inside DM register");
                _dgvAddressList.Rows.Add("Extended Data Memory (EM)", "EM", "EM0, EM100", "Word / Int32 / Float", "Read / Write", "Extended Data Memory (EM0..EM65534)");
                _dgvAddressList.Rows.Add("File Register (ZF)", "ZF", "ZF0, ZF1000", "Word / Int32 / Float", "Read / Write", "File Registers (ZF0..ZF524287)");
                _dgvAddressList.Rows.Add("Link Register (W)", "W", "W0, W100", "Word / Int32 / Float", "Read / Write", "Link Registers (W0..W32767)");
                _dgvAddressList.Rows.Add("Temporary Data Memory (TM)", "TM", "TM0, TM10", "Word (16-bit)", "Read / Write", "Temporary Registers (TM0..TM511)");
                _dgvAddressList.Rows.Add("Relay / I/O Bit (R)", "R", "R000, R100", "Bit (Bool)", "Read / Write", "External I/O and Internal Relays");
                _dgvAddressList.Rows.Add("Internal Auxiliary Relay (MR)", "MR / M", "MR0, MR100", "Bit (Bool)", "Read / Write", "Internal Utility Relays");
                _dgvAddressList.Rows.Add("Latch Relay (LR)", "LR", "LR0, LR100", "Bit (Bool)", "Read / Write", "Retentive Latch Relays");
                _dgvAddressList.Rows.Add("Control Relay / Memory", "CR / CM", "CR0, CM0", "Bit / Word", "Read / Write", "Special Control Relays (CR) and Control Memory (CM)");
            }
            else if (_protocolKey.StartsWith("IDEC", StringComparison.OrdinalIgnoreCase))
            {
                _dgvAddressList.Rows.Add("Data Register (D)", "D", "D0, D100, D1000", "Word / Int32 / Float / String", "Read / Write", "General Data Registers (D0..D7999 / D49999)");
                _dgvAddressList.Rows.Add("Data Register Bit (D.b)", "D.bit", "D100.0, D100.15", "Bit (Bool)", "Read / Write", "Bit 0..15 access inside Data Register");
                _dgvAddressList.Rows.Add("Internal Relay (M)", "M", "M0, M10, M100", "Bit (Bool)", "Read / Write", "Internal Auxiliary Relays (Octal/Decimal addressing)");
                _dgvAddressList.Rows.Add("Input (I / X)", "I / X", "I0, I10", "Bit (Bool)", "Read Only", "External Digital Inputs");
                _dgvAddressList.Rows.Add("Output (Q / Y)", "Q / Y", "Q0, Q10", "Bit (Bool)", "Read / Write", "External Digital Outputs");
                _dgvAddressList.Rows.Add("Shift Register (R)", "R", "R0, R10", "Bit (Bool)", "Read / Write", "Shift Register Bits");
                _dgvAddressList.Rows.Add("Timer / Counter", "T / C", "T0, C0", "Bit / Word", "Read / Write", "Timer and Counter Status / Current Value");
            }
            else if (_protocolKey == "Siemens S7 Tcp")
            {
                _dgvAddressList.Rows.Add("Bit Memory (M)", "M / M.b", "M0.0, M10.3", "Bit (Bool)", "Read / Write", "Flag bits; bit index 0..7 per byte");
                _dgvAddressList.Rows.Add("Memory Byte / Word / DWord / LReal", "MB / MW / MD / ML", "MB0, MW100, MD200, ML300", "Byte / Word / Int32 / Float / 64-bit", "Read / Write", "Absolute memory area (byte offset)");
                _dgvAddressList.Rows.Add("Input (I)", "I / I.b / IB/IW/ID/IL", "I0.0, IB0, IW0, ID0, IL0", "Bit / Byte / Word / DWord / LReal", "Read Only", "Process image inputs");
                _dgvAddressList.Rows.Add("Output (Q)", "Q / Q.b / QB/QW/QD/QL", "Q0.0, QB0, QW0, QD0, QL0", "Bit / Byte / Word / DWord / LReal", "Read / Write", "Process image outputs");
                _dgvAddressList.Rows.Add("Data Block (DB)", "DBn.DBB/DBW/DBD/DBL", "DB1.DBB0, DB1.DBW6, DB1.DBD8, DB1.DBL12", "Byte / Word / Int32 / Float / 64-bit", "Read / Write", "DB must be NON-optimized; enable PUT/GET on CPU");
                _dgvAddressList.Rows.Add("Data Block Bit (DBX)", "DBn.DBXb.b", "DB1.DBX0.0, DB1.DBX10.2", "Bit (Bool)", "Read / Write", "Bit index 0..7 inside DB byte");
                _dgvAddressList.Rows.Add("S7 STRING", "DBn.DBBx", "DB1.DBB20", "String", "Read / Write", "Header [max][actual]; ReadString length = capacity");
            }
            else if (_protocolKey == "NWDeltaDVPEthernet")
            {
                _dgvAddressList.Rows.Add("Input / Output", "X / Y (octal)", "X10, Y10", "Bit", "R / R/W", "0..377 octal; X is read-only" );
                _dgvAddressList.Rows.Add("Relay", "M / S", "M0, S0", "Bit", "R/W", "M0..4095; S0..1023" );
                _dgvAddressList.Rows.Add("Timer / Counter", "T / C", "T0, C0, C_32Bit200", "Bit / Word", "R/W", "0..255; C200..255 uses 32-bit values" );
                _dgvAddressList.Rows.Add("Data register", "D / D.b", "D0, D100.5", "Word / Bit", "R/W", "D0..11999; bit 0..15" );
            }
            else if (_protocolKey.StartsWith("Schneider", StringComparison.OrdinalIgnoreCase))
            {
                _dgvAddressList.Rows.Add("Memory Word (%MW)", "%MW / MW / 4x", "%MW0, %MW100", "Word / Int32 / Float / String", "Read / Write", "Internal Memory Words (%MW0..%MW65535)");                _dgvAddressList.Rows.Add("Memory Word Bit (%MW.b)", "%MWx.b", "%MW10.0, %MW10.15", "Bit (Bool)", "Read / Write", "Bit 0..15 extraction / RMW inside %MW");
                _dgvAddressList.Rows.Add("Memory Double Word (%MD)", "%MD / MD", "%MD0, %MD10", "Int32 / UInt32 / Float", "Read / Write", "32-bit Double Word mapped to %MW pairs");
                _dgvAddressList.Rows.Add("Memory Bit (%M)", "%M / M / 0x", "%M0, %M100", "Bit (Bool)", "Read / Write", "Internal Boolean Memory Bits");
                _dgvAddressList.Rows.Add("Digital Input (%I)", "%I / %IX / 1x", "%I0.0, %I0.5", "Bit (Bool)", "Read Only", "Physical Discrete Inputs");
                _dgvAddressList.Rows.Add("Digital Output (%Q)", "%Q / %QX", "%Q0.0, %Q0.3", "Bit (Bool)", "Read / Write", "Physical Discrete Outputs");
                _dgvAddressList.Rows.Add("Input Word (%IW)", "%IW / 3x", "%IW0, %IW1", "Word (16-bit)", "Read Only", "Analog / Physical Input Words");
                _dgvAddressList.Rows.Add("Output Word (%QW)", "%QW", "%QW0, %QW1", "Word (16-bit)", "Read / Write", "Analog / Physical Output Words");
                _dgvAddressList.Rows.Add("System Bit / Word", "%S / %SW", "%S0, %SW0", "Bit / Word", "Read / Write", "Modicon System Bits (%S) and System Words (%SW)");
            }
            else if (_protocolKey == "QJ71E71 Ethernet" || _protocolKey == "MELSEC-Q Ethernet" || _protocolKey == "MELSEC-Q EasySocket")
            {
                _dgvAddressList.Rows.Add("Data Register (D)", "D", "D0, D100, D10000", "Word / Int32 / Float / String", "Read / Write", "Data Registers (Decimal)");
                if (_protocolKey == "MELSEC-Q EasySocket")
                {
                    _dgvAddressList.Rows.Add("Motion Register (#)", "#", "#0, #100, #10.3", "Word / Int32 / Bit-in-Word", "Read / Write", "Motion CPU Register (Decimal, CPU No 2+)");
                }
                _dgvAddressList.Rows.Add("Data Register Bit (D.b)", "D.bit", "D100.0, D100.15", "Bit (Bool)", "Read / Write", "Bit 0..15 access inside D Register");
                _dgvAddressList.Rows.Add("File Register (R / ZR)", "R / ZR", "R0, ZR0, ZR1000", "Word / Int32 / Float", "Read / Write", "File Registers (R / Serial ZR)");
                _dgvAddressList.Rows.Add("Link Register (W / SW)", "W / SW", "W0, W1F0, SW0", "Word (16-bit)", "Read / Write", "Link Registers (Hexadecimal)");
                _dgvAddressList.Rows.Add("Special Register (SD)", "SD", "SD0, SD2047", "Word (16-bit)", "Read / Write", "Q-Series Special Registers (0..2047)");
                _dgvAddressList.Rows.Add("Internal / Latch / Edge", "M / L / F / V / S", "M0, L0, F0, V0, S0", "Bit (Bool)", "Read / Write", "Decimal Bit Relays");
                _dgvAddressList.Rows.Add("Input / Output (X / Y)", "X / Y / DX / DY", "X0, X1F, Y0, Y1F", "Bit (Bool)", "Read / Write", "Q-Series Hexadecimal I/O (0..1FFF)");
                _dgvAddressList.Rows.Add("Link Relay (B / SB)", "B / SB", "B0, B1F, SB0", "Bit (Bool)", "Read / Write", "Link Relays (Hexadecimal)");
                _dgvAddressList.Rows.Add("Special Relay (SM)", "SM", "SM0, SM400", "Bit (Bool)", "Read / Write", "Q-Series Special Relays (0..2047)");
                _dgvAddressList.Rows.Add("Timer / Counter / Index", "TS/TC/TN, CS/CC/CN, Z", "TS0, TN0, CS0, CN0, Z0", "Bit / Word", "Read / Write", "Timers, Counters & Index Registers (Z0..Z15)");
            }
            else if (_protocolKey == "FX3U Ethernet")
            {
                _dgvAddressList.Rows.Add("Data Register (D)", "D", "D0, D100, D7999", "Word / Int32 / Float / String", "Read / Write", "Data Registers (D0..D7999)");
                _dgvAddressList.Rows.Add("Data Register Bit (D.b)", "D.bit", "D100.0, D100.15", "Bit (Bool)", "Read / Write", "Bit 0..15 access inside D Register");
                _dgvAddressList.Rows.Add("Special Register (SD)", "SD", "SD8000, SD8511", "Word (16-bit)", "Read / Write", "FX3U Special Data Registers (8000..8511)");
                _dgvAddressList.Rows.Add("Extension Register (R)", "R", "R0, R100, R32767", "Word / Int32 / Float", "Read / Write", "Extension Registers (R0..R32767)");
                _dgvAddressList.Rows.Add("Internal Relay (M)", "M", "M0, M100, M7999", "Bit (Bool)", "Read / Write", "Internal Relays (Decimal Bit)");
                _dgvAddressList.Rows.Add("Special Relay (SM)", "SM", "SM8000, SM8511", "Bit (Bool)", "Read / Write", "FX3U Special Relays (8000..8511)");
                _dgvAddressList.Rows.Add("State Relay (S)", "S", "S0, S100, S4095", "Bit (Bool)", "Read / Write", "State Relays (S0..S4095)");
                _dgvAddressList.Rows.Add("Input / Output (X/Y)", "X / Y", "X0, X377, Y0, Y377", "Bit (Bool)", "Read / Write", "Octal I/O Relays (0..377 octal)");
                _dgvAddressList.Rows.Add("Timer Contact / Value", "T / TV (TN)", "T0, TV0, TN0", "Bit / Word", "Read / Write", "Timer Contact (0..511) & Present Value (TV/TN)");
                _dgvAddressList.Rows.Add("Counter Contact / Value", "C / CV / CV2", "C0, CV0, CV200", "Bit / Word", "Read / Write", "Counter Contact (0..255), 16-bit CV (0..199), 32-bit CV2 (200..255)");
            }
            else if (_protocolKey == "FX5U Ethernet" || _protocolKey == "NetToGXSim2.Core" || _protocolKey == "NetToGXSim3.Core")
            {
                _dgvAddressList.Rows.Add("Data Register (D)", "D", "D0, D100, D7999", "Word / Int32 / Float / String", "Read / Write", "Data Registers (D0..D7999)");
                _dgvAddressList.Rows.Add("Data Register Bit (D.b)", "D.bit", "D100.0, D100.15", "Bit (Bool)", "Read / Write", "Bit 0..15 access inside D Register");
                _dgvAddressList.Rows.Add("File Register (R / ZR)", "R / ZR", "R0, R100, ZR0", "Word / Int32 / Float", "Read / Write", "File Registers (R0..R32767)");
                _dgvAddressList.Rows.Add("Link Register (W)", "W", "W0, W100", "Word (16-bit)", "Read / Write", "Link Registers (W0..W511)");
                _dgvAddressList.Rows.Add("Internal Relay (M)", "M", "M0, M100, M7679", "Bit (Bool)", "Read / Write", "Internal Relays (Decimal Bit)");
                _dgvAddressList.Rows.Add("Latch Relay (L)", "L", "L0, L100, L7679", "Bit (Bool)", "Read / Write", "Latch Relays (Decimal Bit)");
                _dgvAddressList.Rows.Add("Input Relay (X)", "X", "X0, X7, X10", "Bit (Bool)", "Read / Write (Sim)", "Input Relays (Octal Bit)");
                _dgvAddressList.Rows.Add("Output Relay (Y)", "Y", "Y0, Y7, Y10", "Bit (Bool)", "Read / Write", "Output Relays (Octal Bit)");
            }
        }
    }
}
