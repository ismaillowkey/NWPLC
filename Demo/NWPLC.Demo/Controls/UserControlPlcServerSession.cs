using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using NWPLC.PlcLib.Keyence;
using NWPLC.PlcLibServer.Idec;
using NWPLC.PlcLibServer.Keyence;
using NWPLC.PlcLibServer.Mitsubishi;
using NWPLC.DemoShared;
using NWPLC.PlcLibServer.Modbus;
using NWPLC.PlcLibServer.Omron;

namespace NWPLC.Demo.Controls
{
    /// <summary>
    /// Represents a single PLC <b>server</b> (slave) tab session inside the NWPLC Test Tool.
    /// The server layers live in <c>NWPLC.PlcLibServer</c> and sit outside <see cref="IPlcClient"/>;
    /// this control only starts/stops the listener, seeds the in-memory device image and
    /// streams every accepted request into a log box.
    /// </summary>
    public class UserControlPlcServerSession : UserControl
    {
        /// <summary>Protocol key of the Multi-Slave Modbus TCP Server tab.</summary>
        public const string ModbusServerKey = "Modbus TCP Server";

        /// <summary>Protocol key of the Haiwell TCP Server tab.</summary>
        public const string HaiwellServerKey = "Haiwell TCP Server";

        /// <summary>Protocol key of the Omron FINS TCP Server tab.</summary>
        public const string OmronServerKey = "Omron FINS Tcp Server";

        /// <summary>Protocol key of the Mitsubishi MC 3E server tab.</summary>
        public const string MitsubishiServerKey = "Mitsubishi FX5U Ethernet Server";

        /// <summary>Protocol key of the IDEC server tab.</summary>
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

        // Multi-slave Modbus UI controls
        private TextBox? _txtSlaveCount;
        private ComboBox? _cmbSlaveId;
        private CheckBox? _chkSlaveOnline;

        // Device image used while no listener exists yet (before Start / after Stop).
        private MitsubishiMcDeviceMemory? _detachedMitsubishiMemory;
        private IdecServerDeviceMemory? _detachedIdecMemory;

        // Values written through this UI, replayed into a freshly created server image.
        private readonly System.Collections.Generic.Dictionary<string, ushort> _wordSeeds =
            new System.Collections.Generic.Dictionary<string, ushort>();
        private readonly System.Collections.Generic.Dictionary<string, bool> _bitSeeds =
            new System.Collections.Generic.Dictionary<string, bool>();

        // Banner
        private Panel _pnlBanner = null!;
        private Label _lblBannerInfo = null!;

        // Connection Panel
        private Panel _pnlConnection = null!;
        private TextBox _txtIp = null!;
        private TextBox _txtPort = null!;
        private CheckBox? _chkUdp;
        private Button _btnStart = null!;
        private Button _btnStop = null!;
        private Label _lblState = null!;

        // Device Image Panel
        private ComboBox _cmbDevice = null!;
        private TextBox _txtIndex = null!;
        private TextBox _txtValue = null!;
        private Button _btnSet = null!;
        private Button _btnGet = null!;
        private TextBox _txtDump = null!;

        // Request Log Panel
        private TextBox _txtLog = null!;

        public UserControlPlcServerSession(string serverKey)
        {
            _serverKey = serverKey;
            InitializeComponentLayout();
            PopulateDeviceSelector();
            CreateServerInstance(_txtIp.Text.Trim(), ParsePortOrDefault(_txtPort.Text));
            RefreshStateLabel();
            RefreshDump();
        }

        private int ParsePortOrDefault(string text)
        {
            int port;
            if (int.TryParse(text.Trim(), out port))
            {
                if (port >= 1 && port <= 65535)
                {
                    return port;
                }
            }

            // The text box is seeded with a valid default, so this only runs when the
            // user typed something unusable before the control finished loading.
            if (_serverKey == M221ServerKey)
            {
                return 502;
            }
            if (_serverKey == KeyenceServerKey)
            {
                return 8501;
            }
            return 5007;
        }

        private void CreateServerInstance(string ip, int port)
        {
            if (_serverKey == ModbusServerKey)
            {
                int slaveCount = ParseSlaveCountOrDefault();
                NWModbusTCPServer server = new NWModbusTCPServer(ip, port, slaveCount);
                server.RequestReceived += ModbusServer_RequestReceived;
                server.ClientConnected += (s, c) => AppendLog("[CLIENT CONNECTED] " + c.ClientId);
                server.ClientDisconnected += (s, c) => AppendLog("[CLIENT DISCONNECTED] " + c.ClientId);
                _modbusServer = server;
                RefreshModbusSlaveDropdown();
            }
            else if (_serverKey == HaiwellServerKey)
            {
                int slaveCount = ParseSlaveCountOrDefault();
                NWHaiwellTCPServer server = new NWHaiwellTCPServer(ip, port, slaveCount);
                server.RequestReceived += ModbusServer_RequestReceived;
                server.ClientConnected += (s, c) => AppendLog("[CLIENT CONNECTED] " + c.ClientId);
                server.ClientDisconnected += (s, c) => AppendLog("[CLIENT DISCONNECTED] " + c.ClientId);
                _haiwellServer = server;
                RefreshModbusSlaveDropdown();
            }
            else if (_serverKey == OmronServerKey)
            {
                NWOmronFinsTcpServer server = new NWOmronFinsTcpServer(ip, port);
                server.RequestReceived += OmronServer_RequestReceived;
                server.ClientConnected += (ep) => AppendLog("[CLIENT CONNECTED] " + ep);
                server.ClientDisconnected += (ep) => AppendLog("[CLIENT DISCONNECTED] " + ep);
                _omronServer = server;
            }
            else if (_serverKey == MitsubishiServerKey)
            {
                NWMitsubishiFX5UEthernetServer server = new NWMitsubishiFX5UEthernetServer(ip, port);
                server.IsUDP = _chkUdp != null && _chkUdp.Checked;
                server.RequestReceived += MitsubishiServer_RequestReceived;
                _mitsubishiServer = server;
                ReplayMitsubishiSeeds(server.Devices);
            }
            else if (_serverKey == M221ServerKey)
            {
                var server = new NWSchneiderM221ServerTcp(ip, port);
                server.RequestReceived += ModbusServer_RequestReceived;
                server.ClientConnected += (s, c) => AppendLog("[CLIENT CONNECTED] " + c.ClientId);
                server.ClientDisconnected += (s, c) => AppendLog("[CLIENT DISCONNECTED] " + c.ClientId);
                M221DeviceImage.ReplaySeeds(server, _bitSeeds, _wordSeeds);
                _m221Server = server;
            }
            else if (_serverKey == KeyenceServerKey)
            {
                NWKeyenceKVTCPServer server = new NWKeyenceKVTCPServer(ip, port);
                server.RequestReceived += KeyenceServer_RequestReceived;
                server.ClientConnected += ep => AppendLog("[CLIENT CONNECTED] " + ep);
                server.ClientDisconnected += ep => AppendLog("[CLIENT DISCONNECTED] " + ep);
                _keyenceServer = server;
                ReplayKeyenceSeeds(server.Devices);
            }
            else
            {
                NWIdecTcpServer server = new NWIdecTcpServer(ip, port);
                server.RequestReceived += IdecServer_RequestReceived;
                _idecServer = server;
                ReplayIdecSeeds(server.Devices);
            }
        }

        private int ParseSlaveCountOrDefault()
        {
            if (_txtSlaveCount != null)
            {
                int cnt;
                if (int.TryParse(_txtSlaveCount.Text.Trim(), out cnt) && cnt >= 1 && cnt <= 247)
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
            _cmbSlaveId.Items.Clear();
            ModbusSlaveDataStore[] slaves = active.GetAllSlaves();
            int selIdx = 0;
            for (int i = 0; i < slaves.Length; i++)
            {
                _cmbSlaveId.Items.Add(slaves[i].SlaveId.ToString());
                if (slaves[i].SlaveId == prev)
                {
                    selIdx = i;
                }
            }
            if (_cmbSlaveId.Items.Count > 0)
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
                _chkSlaveOnline.Checked = store.IsActive;
            }
        }

        /// <summary>True while the underlying listener is accepting connections.</summary>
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

        /// <summary>Returns true when <paramref name="protocolKey"/> belongs to a server tab.</summary>
        public static bool IsServerKey(string protocolKey)
        {
            if (protocolKey == ModbusServerKey)
            {
                return true;
            }
            if (protocolKey == HaiwellServerKey)
            {
                return true;
            }
            if (protocolKey == OmronServerKey)
            {
                return true;
            }
            if (protocolKey == MitsubishiServerKey)
            {
                return true;
            }
            if (protocolKey == IdecServerKey)
            {
                return true;
            }
            if (protocolKey == KeyenceServerKey || protocolKey == M221ServerKey)
            {
                return true;
            }
            return false;
        }

        /// <summary>Stops the listener and releases the port when the tab is closed.</summary>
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

        // =====================================================================
        // LAYOUT
        // =====================================================================

        private void InitializeComponentLayout()
        {
            this.SuspendLayout();
            this.BackColor = Color.FromArgb(245, 246, 250);
            this.Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            this.Size = new Size(1020, 760);
            this.Dock = DockStyle.Fill;

            BuildWorkspace();
            this.Controls.Add(ServerHowToPanel.Create(_serverKey));
            BuildConnectionPanel();
            BuildBanner();

            this.ResumeLayout(true);
        }

        private void BuildWorkspace()
        {
            SplitContainer split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterDistance = 230,
                BackColor = Color.FromArgb(210, 215, 226)
            };

            split.Panel1.Controls.Add(BuildDeviceImagePanel());
            split.Panel2.Controls.Add(BuildRequestLogPanel());

            this.Controls.Add(split);
        }

        private GroupBox BuildDeviceImagePanel()
        {
            GroupBox grp = new GroupBox
            {
                Text = "Server Device Image (in-memory PLC memory)",
                Dock = DockStyle.Fill,
                Padding = new Padding(8)
            };

            Label lblDevice = new Label { Text = "Device:", Location = new Point(12, 26), AutoSize = true };
            _cmbDevice = new ComboBox
            {
                Location = new Point(72, 23),
                Width = 210,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbDevice.SelectedIndexChanged += (s, e) => RefreshDump();

            Label lblIndex = new Label { Text = "Index:", Location = new Point(296, 26), AutoSize = true };
            _txtIndex = new TextBox { Location = new Point(344, 23), Width = 60, Text = "0" };

            Label lblValue = new Label { Text = "Value:", Location = new Point(418, 26), AutoSize = true };
            _txtValue = new TextBox { Location = new Point(466, 23), Width = 90, Text = "0" };

            _btnSet = new Button
            {
                Text = "Set",
                Location = new Point(568, 22),
                Size = new Size(74, 26),
                FlatStyle = FlatStyle.System
            };
            _btnSet.Click += BtnSet_Click;

            _btnGet = new Button
            {
                Text = "Get",
                Location = new Point(648, 22),
                Size = new Size(74, 26),
                FlatStyle = FlatStyle.System
            };
            _btnGet.Click += BtnGet_Click;

            if (_serverKey == ModbusServerKey || _serverKey == HaiwellServerKey)
            {
                Label lblSlaveId = new Label { Text = "Slave ID:", Location = new Point(734, 26), AutoSize = true };
                _cmbSlaveId = new ComboBox
                {
                    Location = new Point(794, 23),
                    Width = 60,
                    DropDownStyle = ComboBoxStyle.DropDownList
                };
                _cmbSlaveId.SelectedIndexChanged += (s, e) =>
                {
                    SyncModbusSlaveOnlineCheckbox();
                    RefreshDump();
                };

                _chkSlaveOnline = new CheckBox
                {
                    Text = "Online",
                    Location = new Point(864, 25),
                    AutoSize = true,
                    Checked = true
                };
                _chkSlaveOnline.CheckedChanged += (s, e) =>
                {
                    ModbusTCPServer? active = GetActiveModbusServer();
                    if (active != null)
                    {
                        byte sid = GetSelectedModbusSlaveId();
                        active.SetSlaveActive(sid, _chkSlaveOnline.Checked);
                    }
                };

                grp.Controls.Add(lblSlaveId);
                grp.Controls.Add(_cmbSlaveId);
                grp.Controls.Add(_chkSlaveOnline);
            }

            _txtDump = new TextBox
            {
                Location = new Point(12, 58),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Size = new Size(grp.Width - 32, 300),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = false,
                BackColor = Color.White,
                Font = new Font("Consolas", 9F)
            };

            Label lblHint = new Label
            {
                Text = "Value format: decimal (1234) or hex (0x04D2). For bit devices use 0/1 or true/false.",
                Location = new Point(12, grp.Height - 26),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            grp.Controls.Add(lblDevice);
            grp.Controls.Add(_cmbDevice);
            grp.Controls.Add(lblIndex);
            grp.Controls.Add(_txtIndex);
            grp.Controls.Add(lblValue);
            grp.Controls.Add(_txtValue);
            grp.Controls.Add(_btnSet);
            grp.Controls.Add(_btnGet);
            grp.Controls.Add(_txtDump);
            grp.Controls.Add(lblHint);

            grp.Resize += (s, e) =>
            {
                // Keep the hint below the memory dump when the reference panel reduces this area.
                _txtDump.Size = new Size(Math.Max(100, grp.ClientSize.Width - 24),
                    Math.Max(50, grp.ClientSize.Height - 90));
                lblHint.Location = new Point(12, grp.ClientSize.Height - 26);
            };

            return grp;
        }

        private GroupBox BuildRequestLogPanel()
        {
            GroupBox grp = new GroupBox
            {
                Text = "Accepted Request Log",
                Dock = DockStyle.Fill,
                Padding = new Padding(8)
            };

            _txtLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = false,
                BackColor = Color.White,
                Font = new Font("Consolas", 9F)
            };

            grp.Controls.Add(_txtLog);
            return grp;
        }

        private void BuildConnectionPanel()
        {
            _pnlConnection = new Panel
            {
                Dock = DockStyle.Top,
                Height = 44,
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };

            Label lblIp = new Label { Text = "Bind IP:", Location = new Point(12, 13), AutoSize = true };
            _txtIp = new TextBox { Location = new Point(70, 10), Width = 130, Text = "0.0.0.0" };

            Label lblPort = new Label { Text = "Port:", Location = new Point(214, 13), AutoSize = true };
            _txtPort = new TextBox { Location = new Point(248, 10), Width = 60, Text = GetDefaultPortText() };

            _btnStart = new Button
            {
                Text = "Start Server",
                Location = new Point(322, 8),
                Size = new Size(96, 27),
                FlatStyle = FlatStyle.System
            };
            _btnStart.Click += BtnStart_Click;

            _btnStop = new Button
            {
                Text = "Stop Server",
                Location = new Point(424, 8),
                Size = new Size(96, 27),
                Enabled = false,
                FlatStyle = FlatStyle.System
            };
            _btnStop.Click += BtnStop_Click;

            _lblState = new Label
            {
                Text = "State: Stopped",
                Location = new Point(536, 13),
                AutoSize = true,
                ForeColor = Color.Firebrick,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };

            _pnlConnection.Controls.Add(lblIp);
            _pnlConnection.Controls.Add(_txtIp);
            _pnlConnection.Controls.Add(lblPort);
            _pnlConnection.Controls.Add(_txtPort);

            if (_serverKey == ModbusServerKey || _serverKey == HaiwellServerKey)
            {
                Label lblSlaves = new Label { Text = "Slaves (1..247):", Location = new Point(322, 13), AutoSize = true };
                _txtSlaveCount = new TextBox { Location = new Point(416, 10), Width = 44, Text = "5" };
                _btnStart.Location = new Point(474, 8);
                _btnStop.Location = new Point(576, 8);
                _lblState.Location = new Point(684, 13);
                _pnlConnection.Controls.Add(lblSlaves);
                _pnlConnection.Controls.Add(_txtSlaveCount);
            }

            if (_serverKey == MitsubishiServerKey)
            {
                Label lblUdp = new Label { Text = "Transport:", Location = new Point(322, 13), AutoSize = true };
                _chkUdp = new CheckBox { Text = "UDP (MC 3E/UDP)", Location = new Point(386, 12), AutoSize = true, Checked = false };
                _btnStart.Location = new Point(520, 8);
                _btnStop.Location = new Point(622, 8);
                _lblState.Location = new Point(730, 13);
                _pnlConnection.Controls.Add(lblUdp);
                _pnlConnection.Controls.Add(_chkUdp);
            }

            _pnlConnection.Controls.Add(_btnStart);
            _pnlConnection.Controls.Add(_btnStop);
            _pnlConnection.Controls.Add(_lblState);

            this.Controls.Add(_pnlConnection);
        }

        private void BuildBanner()
        {
            _pnlBanner = new Panel
            {
                Dock = DockStyle.Top,
                Height = 32,
                BackColor = Color.FromArgb(46, 77, 123)
            };

            Label lblBadge = new Label
            {
                Text = "NW\r\nSRV",
                Location = new Point(6, 2),
                Size = new Size(34, 28),
                BackColor = Color.White,
                ForeColor = Color.FromArgb(46, 77, 123),
                Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter
            };

            _lblBannerInfo = new Label
            {
                Text = "Server (outside IPlcClient): " + _serverKey,
                Location = new Point(48, 7),
                AutoSize = true,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular)
            };

            _pnlBanner.Controls.Add(lblBadge);
            _pnlBanner.Controls.Add(_lblBannerInfo);
            this.Controls.Add(_pnlBanner);
        }

        private string GetDefaultPortText()
        {
            if (_serverKey == M221ServerKey || _serverKey == ModbusServerKey || _serverKey == HaiwellServerKey)
            {
                return "502";
            }
            if (_serverKey == OmronServerKey)
            {
                return "9600";
            }
            if (_serverKey == IdecServerKey)
            {
                return "2101";
            }
            if (_serverKey == KeyenceServerKey)
            {
                return "8501";
            }
            return "5007";
        }

        // =====================================================================
        // START / STOP
        // =====================================================================

        private void BtnStart_Click(object? sender, EventArgs e)
        {
            string ip = _txtIp.Text.Trim();
            int port;
            if (!int.TryParse(_txtPort.Text.Trim(), out port))
            {
                MessageBox.Show("Port must be a number between 1 and 65535.", "Invalid Port",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (port < 1 || port > 65535)
            {
                MessageBox.Show("Port must be a number between 1 and 65535.", "Invalid Port",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Recreate the listener only when the bind endpoint actually changed, so the
            // device image survives a Stop / Start cycle.
            EnsureServerInstance(ip, port);

            PlcResult result;
            if (_modbusServer != null)
            {
                result = _modbusServer.Start();
            }
            else if (_haiwellServer != null)
            {
                result = _haiwellServer.Start();
            }
            else if (_omronServer != null)
            {
                result = _omronServer.Start();
            }
            else if (_mitsubishiServer != null)
            {
                result = _mitsubishiServer.Start();
            }
            else if (_m221Server != null)
            {
                result = _m221Server.Start();
            }
            else if (_keyenceServer != null)
            {
                result = _keyenceServer.Start();
            }
            else
            {
                result = _idecServer!.Start();
            }

            if (!result.IsSuccess)
            {
                MessageBox.Show("Failed to start server: " + result.ErrorMessage, "Server Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                RefreshStateLabel();
                return;
            }

            AppendLog("--- server listening on " + ip + ":" + port + " ---");
            if (_serverKey == MitsubishiServerKey)
            {
                AppendLog("--- transport: MC 3E over " + (_mitsubishiServer != null && _mitsubishiServer.IsUDP ? "UDP" : "TCP") + " ---");
            }
            if (_serverKey == IdecServerKey)
            {
                AppendLog("--- transport: " + _idecServer!.Transport +
                          " (port 502 = ModbusTcp, else MaintenanceAscii) ---");
            }

            RefreshStateLabel();
            RefreshDump();
        }

        private void EnsureServerInstance(string ip, int port)
        {
            if (_modbusServer != null)
            {
                int slaveCount = ParseSlaveCountOrDefault();
                if (string.Equals(_modbusServer.IpAddress, ip, StringComparison.Ordinal) &&
                    _modbusServer.Port == port &&
                    _modbusServer.SlaveCount == slaveCount)
                {
                    return;
                }

                _modbusServer.Stop();
                _modbusServer.Dispose();
                _modbusServer = null;
            }
            else if (_haiwellServer != null)
            {
                int slaveCount = ParseSlaveCountOrDefault();
                if (string.Equals(_haiwellServer.IpAddress, ip, StringComparison.Ordinal) &&
                    _haiwellServer.Port == port &&
                    _haiwellServer.SlaveCount == slaveCount)
                {
                    return;
                }

                _haiwellServer.Stop();
                _haiwellServer.Dispose();
                _haiwellServer = null;
            }
            else if (_omronServer != null)
            {
                if (string.Equals(_omronServer.IpAddress, ip, StringComparison.Ordinal) &&
                    _omronServer.Port == port)
                {
                    return;
                }

                _omronServer.Stop();
                _omronServer.Dispose();
                _omronServer = null;
            }
            else if (_mitsubishiServer != null)
            {
                if (string.Equals(_mitsubishiServer.IpAddress, ip, StringComparison.Ordinal) &&
                    _mitsubishiServer.Port == port &&
                    _mitsubishiServer.IsUDP == (_chkUdp != null && _chkUdp.Checked))
                {
                    return;
                }

                _mitsubishiServer.Stop();
                _mitsubishiServer.Dispose();
                _mitsubishiServer = null;
            }
            else if (_idecServer != null)
            {
                if (string.Equals(_idecServer.IpAddress, ip, StringComparison.Ordinal) &&
                    _idecServer.Port == port)
                {
                    return;
                }

                _idecServer.Stop();
                _idecServer.Dispose();
                _idecServer = null;
            }
            else if (_m221Server != null)
            {
                if (_m221Server.IpAddress == ip && _m221Server.Port == port)
                {
                    return;
                }
                _m221Server.Dispose();
                _m221Server = null;
            }
            else if (_keyenceServer != null)
            {
                if (string.Equals(_keyenceServer.IpAddress, ip, StringComparison.Ordinal) &&
                    _keyenceServer.Port == port)
                {
                    return;
                }

                _keyenceServer.Stop();
                _keyenceServer.Dispose();
                _keyenceServer = null;
            }

            AppendLog("--- creating a new listener for " + ip + ":" + port + " ---");
            CreateServerInstance(ip, port);
        }

        private void BtnStop_Click(object? sender, EventArgs e)
        {
            // Stop only the listener; the instance (and its device image) stays alive so
            // the tab can be started again without losing the seeded values.
            if (_modbusServer != null)
            {
                _modbusServer.Stop();
            }
            if (_haiwellServer != null)
            {
                _haiwellServer.Stop();
            }
            if (_omronServer != null)
            {
                _omronServer.Stop();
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

            AppendLog("--- server stopped ---");
            RefreshStateLabel();
            RefreshDump();
        }

        private void RefreshStateLabel()
        {
            bool running = IsServerRunning;
            _btnStart.Enabled = !running;
            _btnStop.Enabled = running;
            _txtIp.ReadOnly = running;
            _txtPort.ReadOnly = running;
            if (_txtSlaveCount != null)
            {
                _txtSlaveCount.ReadOnly = running;
            }
            if (_chkUdp != null)
            {
                _chkUdp.Enabled = !running;
            }

            if (running)
            {
                _lblState.Text = "State: Running";
                _lblState.ForeColor = Color.SeaGreen;
            }
            else
            {
                _lblState.Text = "State: Stopped";
                _lblState.ForeColor = Color.Firebrick;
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
                    udp = _chkUdp.Checked;
                }

                string transport = "TCP";
                if (udp)
                {
                    transport = "UDP";
                }

                _lblBannerInfo.Text = "Server (outside IPlcClient): " + _serverKey +
                    "  |  MC 3E over " + transport;
            }
        }

        private void ModbusServer_RequestReceived(object? sender, ModbusTcpServerRequest request)
        {
            string status = "OK";
            if (!request.IsAccepted)
            {
                status = "EX=0x" + request.ExceptionCode.ToString("X2");
            }
            AppendLog("Modbus [" + request.RemoteEndPoint + "] Slave=" + request.SlaveId +
                      " FC=0x" + request.FunctionCode.ToString("X2") +
                      " Addr=" + request.StartAddress +
                      " Qty=" + request.Quantity + " -> " + status);
            RequestDumpRefresh();
        }

        private void OmronServer_RequestReceived(object? sender, OmronFinsServerRequest request)
        {
            AppendLog(request.ToString());
            RequestDumpRefresh();
        }

        private void MitsubishiServer_RequestReceived(object? sender, MitsubishiMcServerRequest request)
        {
            AppendLog(request.ToString());
            RequestDumpRefresh();
        }

        private void IdecServer_RequestReceived(object? sender, IdecServerRequest request)
        {
            AppendLog(request.ToString());
            RequestDumpRefresh();
        }

        private void KeyenceServer_RequestReceived(object? sender, KeyenceKvServerRequest request)
        {
            AppendLog(request.ToString());
            RequestDumpRefresh();
        }

        private void RequestDumpRefresh()
        {
            if (this.IsDisposed)
            {
                return;
            }

            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(RequestDumpRefresh));
                return;
            }

            RefreshDump();
        }

        private void AppendLog(string text)
        {
            if (this.IsDisposed)
            {
                return;
            }

            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action<string>(AppendLog), text);
                return;
            }

            string stamp = DateTime.Now.ToString("HH:mm:ss.fff");
            _txtLog.AppendText("[" + stamp + "] " + text + Environment.NewLine);
        }

        // =====================================================================
        // DEVICE SELECTOR + IMAGE ACCESS
        // =====================================================================

        private void PopulateDeviceSelector()
        {
            _cmbDevice.Items.Clear();

            if (_serverKey == ModbusServerKey)
            {
                _cmbDevice.Items.Add("4x Holding Register");
                _cmbDevice.Items.Add("3x Input Register");
                _cmbDevice.Items.Add("0x Coil");
                _cmbDevice.Items.Add("1x Discrete Input");
            }
            else if (_serverKey == HaiwellServerKey)
            {
                _cmbDevice.Items.Add("X");
                _cmbDevice.Items.Add("Y");
                _cmbDevice.Items.Add("M");
                _cmbDevice.Items.Add("T");
                _cmbDevice.Items.Add("C");
                _cmbDevice.Items.Add("SM");
                _cmbDevice.Items.Add("S");
                _cmbDevice.Items.Add("CR");
                _cmbDevice.Items.Add("AI");
                _cmbDevice.Items.Add("AQ");
                _cmbDevice.Items.Add("V");
                _cmbDevice.Items.Add("TV");
                _cmbDevice.Items.Add("CV");
                _cmbDevice.Items.Add("SV");
            }
            else if (_serverKey == OmronServerKey)
            {
                _cmbDevice.Items.Add("DM");
                _cmbDevice.Items.Add("CIO");
                _cmbDevice.Items.Add("WR");
                _cmbDevice.Items.Add("HR");
                _cmbDevice.Items.Add("AR");
                _cmbDevice.Items.Add("TIM");
                _cmbDevice.Items.Add("CNT");
            }
            else if (_serverKey == MitsubishiServerKey)
            {
                MitsubishiMcDeviceInfo[] devices = MitsubishiMcDeviceCatalog.All;
                for (int i = 0; i < devices.Length; i++)
                {
                    _cmbDevice.Items.Add(devices[i].Name);
                }
            }
            else if (_serverKey == M221ServerKey)
            {
                _cmbDevice.Items.AddRange(M221DeviceImage.Devices);
            }
            else if (_serverKey == KeyenceServerKey)
            {
                foreach (string name in Enum.GetNames(typeof(KeyenceDeviceType)))
                {
                    _cmbDevice.Items.Add(name);
                }
            }
            else
            {
                IdecServerDeviceInfo[] devices = IdecServerDeviceCatalog.All;
                for (int i = 0; i < devices.Length; i++)
                {
                    _cmbDevice.Items.Add(devices[i].Name);
                }
            }

            if (_cmbDevice.Items.Count > 0)
            {
                _cmbDevice.SelectedIndex = 0;
            }
        }

        private bool TryResolveMitsubishiDevice(out MitsubishiMcDeviceInfo info)
        {
            info = null!;
            string? name = _cmbDevice.SelectedItem as string;
            if (name == null)
            {
                return false;
            }

            MitsubishiMcDeviceInfo? found;
            if (!MitsubishiMcDeviceCatalog.TryGetByName(name, out found) || found == null)
            {
                return false;
            }

            info = found;
            return true;
        }

        private bool TryResolveIdecArea(out IdecServerDeviceInfo info)
        {
            info = null!;
            string? name = _cmbDevice.SelectedItem as string;
            if (name == null)
            {
                return false;
            }

            IdecServerDeviceInfo[] devices = IdecServerDeviceCatalog.All;
            for (int i = 0; i < devices.Length; i++)
            {
                if (string.Equals(devices[i].Name, name, StringComparison.Ordinal))
                {
                    info = devices[i];
                    return true;
                }
            }

            return false;
        }

        private bool TryParseIndex(out int index)
        {
            index = 0;
            if (_serverKey == KeyenceServerKey)
            {
                string deviceName = _cmbDevice.SelectedItem as string ?? "DM";
                try
                {
                    index = KeyenceAddress.Parse(deviceName + _txtIndex.Text.Trim()).DeviceIndex;
                    return true;
                }
                catch
                {
                    MessageBox.Show("Invalid Keyence device index.", "Invalid Index",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }
            }
            if (!int.TryParse(_txtIndex.Text.Trim(), out index))
            {
                MessageBox.Show("Index must be a number.", "Invalid Index",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            return true;
        }

        private static bool TryParseBitValue(string text, out bool value)
        {
            value = false;
            string trimmed = text.Trim();

            if (string.Equals(trimmed, "1", StringComparison.Ordinal))
            {
                value = true;
                return true;
            }
            if (string.Equals(trimmed, "0", StringComparison.Ordinal))
            {
                value = false;
                return true;
            }
            if (bool.TryParse(trimmed, out value))
            {
                return true;
            }

            return false;
        }

        private static bool TryParseWordValue(string text, out ushort value)
        {
            value = 0;
            string trimmed = text.Trim();

            if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                return ushort.TryParse(trimmed.Substring(2), System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out value);
            }

            return ushort.TryParse(trimmed, out value);
        }

        private void BtnSet_Click(object? sender, EventArgs e)
        {
            if (_m221Server != null)
            {
                AccessM221(true);
                return;
            }

            int index;
            if (!TryParseIndex(out index))
            {
                return;
            }

            bool ok;
            if (_serverKey == ModbusServerKey)
            {
                ok = SetModbusValue(index);
            }
            else if (_serverKey == HaiwellServerKey)
            {
                ok = SetHaiwellValue(index);
            }
            else if (_serverKey == OmronServerKey)
            {
                ok = SetOmronValue(index);
            }
            else if (_serverKey == MitsubishiServerKey)
            {
                ok = SetMitsubishiValue(index);
            }
            else if (_serverKey == KeyenceServerKey)
            {
                ok = SetKeyenceValue(index);
            }
            else
            {
                ok = SetIdecValue(index);
            }

            if (!ok)
            {
                MessageBox.Show("Failed to write the value. Check the device type, index range and value format.",
                    "Set Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            RefreshDump();
        }

        private bool SetModbusValue(int index)
        {
            if (_modbusServer == null || index < 0 || index > 65535)
            {
                return false;
            }
            byte slaveId = GetSelectedModbusSlaveId();
            string area = _cmbDevice.SelectedItem as string ?? "4x Holding Register";
            ushort addr = (ushort)index;

            if (area.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                bool bit;
                if (!TryParseBitValue(_txtValue.Text, out bit)) return false;
                return _modbusServer.WriteCoil(slaveId, addr, bit);
            }
            if (area.StartsWith("1x", StringComparison.OrdinalIgnoreCase))
            {
                bool bit;
                if (!TryParseBitValue(_txtValue.Text, out bit)) return false;
                return _modbusServer.WriteDiscreteInput(slaveId, addr, bit);
            }
            if (area.StartsWith("3x", StringComparison.OrdinalIgnoreCase))
            {
                ushort word;
                if (!TryParseWordValue(_txtValue.Text, out word)) return false;
                return _modbusServer.WriteInputRegister(slaveId, addr, word);
            }
            ushort holdWord;
            if (!TryParseWordValue(_txtValue.Text, out holdWord)) return false;
            return _modbusServer.WriteHoldingRegister(slaveId, addr, holdWord);
        }

        private bool SetOmronValue(int index)
        {
            if (_omronServer == null) return false;
            OmronFinsServerArea area = MapOmronArea(_cmbDevice.SelectedItem as string ?? "DM");
            ushort word;
            if (!TryParseWordValue(_txtValue.Text, out word)) return false;
            return _omronServer.Devices.TryWriteWords(area, index, new ushort[] { word });
        }

        private bool GetOmronValue(int index, out bool isBit, out ushort wordValue, out bool bitValue)
        {
            isBit = false;
            wordValue = 0;
            bitValue = false;
            if (_omronServer == null) return false;
            OmronFinsServerArea area = MapOmronArea(_cmbDevice.SelectedItem as string ?? "DM");
            ushort[] words;
            if (!_omronServer.Devices.TryReadWords(area, index, 1, out words)) return false;
            wordValue = words[0];
            return true;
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

        private bool SetMitsubishiValue(int index)
        {
            MitsubishiMcDeviceInfo info;
            if (!TryResolveMitsubishiDevice(out info))
            {
                return false;
            }

            MitsubishiMcDeviceMemory memory = GetMitsubishiMemory();
            if (info.IsBitDevice)
            {
                bool bit;
                if (!TryParseBitValue(_txtValue.Text, out bit))
                {
                    return false;
                }

                bool written = memory.TryWriteBits(info.Code, index, new bool[] { bit });
                if (written)
                {
                    _bitSeeds[info.Name + ":" + index] = bit;
                }
                return written;
            }

            ushort word;
            if (!TryParseWordValue(_txtValue.Text, out word))
            {
                return false;
            }

            bool ok = memory.TryWriteWords(info.Code, index, new ushort[] { word });
            if (ok)
            {
                _wordSeeds[info.Name + ":" + index] = word;
            }
            return ok;
        }

        private bool SetIdecValue(int index)
        {
            IdecServerDeviceInfo info;
            if (!TryResolveIdecArea(out info))
            {
                return false;
            }

            IdecServerDeviceMemory memory = GetIdecMemory();
            if (info.IsBitArea)
            {
                bool bit;
                if (!TryParseBitValue(_txtValue.Text, out bit))
                {
                    return false;
                }

                bool written = memory.TryWriteBits(info.Area, index, new bool[] { bit });
                if (written)
                {
                    _bitSeeds[info.Name + ":" + index] = bit;
                }
                return written;
            }

            ushort word;
            if (!TryParseWordValue(_txtValue.Text, out word))
            {
                return false;
            }

            bool ok = memory.TryWriteWords(info.Area, index, new ushort[] { word });
            if (ok)
            {
                _wordSeeds[info.Name + ":" + index] = word;
            }
            return ok;
        }

        private void BtnGet_Click(object? sender, EventArgs e)
        {
            if (_m221Server != null)
            {
                AccessM221(false);
                return;
            }

            int index;
            if (!TryParseIndex(out index))
            {
                return;
            }

            bool isBit;
            ushort wordValue;
            bool bitValue;
            bool ok;

            if (_serverKey == ModbusServerKey)
            {
                ok = GetModbusValue(index, out isBit, out wordValue, out bitValue);
            }
            else if (_serverKey == HaiwellServerKey)
            {
                ok = GetHaiwellValue(index, out isBit, out wordValue, out bitValue);
            }
            else if (_serverKey == OmronServerKey)
            {
                ok = GetOmronValue(index, out isBit, out wordValue, out bitValue);
            }
            else if (_serverKey == MitsubishiServerKey)
            {
                ok = GetMitsubishiValue(index, out isBit, out wordValue, out bitValue);
            }
            else if (_serverKey == KeyenceServerKey)
            {
                ok = GetKeyenceValue(index, out isBit, out wordValue, out bitValue);
            }
            else
            {
                ok = GetIdecValue(index, out isBit, out wordValue, out bitValue);
            }

            if (!ok)
            {
                MessageBox.Show("Failed to read the value. Check the device type and index range.",
                    "Get Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (isBit)
            {
                if (bitValue)
                {
                    _txtValue.Text = "1";
                }
                else
                {
                    _txtValue.Text = "0";
                }
            }
            else
            {
                _txtValue.Text = wordValue.ToString();
            }

            RefreshDump();
        }

        private bool GetModbusValue(int index, out bool isBit, out ushort wordValue, out bool bitValue)
        {
            isBit = false;
            wordValue = 0;
            bitValue = false;
            if (_modbusServer == null || index < 0 || index > 65535)
            {
                return false;
            }
            byte slaveId = GetSelectedModbusSlaveId();
            string area = _cmbDevice.SelectedItem as string ?? "4x Holding Register";
            ushort addr = (ushort)index;

            if (area.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                isBit = true;
                bool? v = _modbusServer.ReadCoil(slaveId, addr);
                if (!v.HasValue) return false;
                bitValue = v.Value;
                return true;
            }
            if (area.StartsWith("1x", StringComparison.OrdinalIgnoreCase))
            {
                isBit = true;
                bool? v = _modbusServer.ReadDiscreteInput(slaveId, addr);
                if (!v.HasValue) return false;
                bitValue = v.Value;
                return true;
            }
            if (area.StartsWith("3x", StringComparison.OrdinalIgnoreCase))
            {
                ushort? v = _modbusServer.ReadInputRegister(slaveId, addr);
                if (!v.HasValue) return false;
                wordValue = v.Value;
                return true;
            }
            ushort? hv = _modbusServer.ReadHoldingRegister(slaveId, addr);
            if (!hv.HasValue) return false;
            wordValue = hv.Value;
            return true;
        }

        private bool GetMitsubishiValue(int index, out bool isBit, out ushort wordValue, out bool bitValue)
        {
            isBit = false;
            wordValue = 0;
            bitValue = false;

            MitsubishiMcDeviceInfo info;
            if (!TryResolveMitsubishiDevice(out info))
            {
                return false;
            }

            MitsubishiMcDeviceMemory memory = GetMitsubishiMemory();
            if (info.IsBitDevice)
            {
                isBit = true;
                bool[] bits;
                if (!memory.TryReadBits(info.Code, index, 1, out bits))
                {
                    return false;
                }
                bitValue = bits[0];
                return true;
            }

            ushort[] words;
            if (!memory.TryReadWords(info.Code, index, 1, out words))
            {
                return false;
            }
            wordValue = words[0];
            return true;
        }

        private bool GetIdecValue(int index, out bool isBit, out ushort wordValue, out bool bitValue)
        {
            isBit = false;
            wordValue = 0;
            bitValue = false;

            IdecServerDeviceInfo info;
            if (!TryResolveIdecArea(out info))
            {
                return false;
            }

            IdecServerDeviceMemory memory = GetIdecMemory();
            if (info.IsBitArea)
            {
                isBit = true;
                bool[] bits;
                if (!memory.TryReadBits(info.Area, index, 1, out bits))
                {
                    return false;
                }
                bitValue = bits[0];
                return true;
            }

            ushort[] words;
            if (!memory.TryReadWords(info.Area, index, 1, out words))
            {
                return false;
            }
            wordValue = words[0];
            return true;
        }

        private bool TryResolveKeyenceDevice(out KeyenceDeviceType device)
        {
            string name = _cmbDevice.SelectedItem as string ?? string.Empty;
            return Enum.TryParse(name, out device);
        }

        private bool SetKeyenceValue(int index)
        {
            if (_keyenceServer == null || !TryResolveKeyenceDevice(out KeyenceDeviceType device))
            {
                return false;
            }

            string seedKey = device + ":" + index;
            if (KeyenceKvServerMemory.IsBitDevice(device))
            {
                if (!TryParseBitValue(_txtValue.Text, out bool bit)) return false;
                if (!_keyenceServer.Devices.TryWriteBits(device, index, new[] { bit })) return false;
                _bitSeeds[seedKey] = bit;
                return true;
            }

            if (!TryParseWordValue(_txtValue.Text, out ushort word)) return false;
            if (!_keyenceServer.Devices.TryWriteWords(device, index, new[] { word })) return false;
            _wordSeeds[seedKey] = word;
            return true;
        }

        private bool GetKeyenceValue(int index, out bool isBit, out ushort wordValue, out bool bitValue)
        {
            isBit = false;
            wordValue = 0;
            bitValue = false;
            if (_keyenceServer == null || !TryResolveKeyenceDevice(out KeyenceDeviceType device))
            {
                return false;
            }

            if (KeyenceKvServerMemory.IsBitDevice(device))
            {
                isBit = true;
                if (!_keyenceServer.Devices.TryReadBits(device, index, 1, out bool[] bits)) return false;
                bitValue = bits[0];
                return true;
            }

            if (!_keyenceServer.Devices.TryReadWords(device, index, 1, out ushort[] words)) return false;
            wordValue = words[0];
            return true;
        }

        private void ReplayKeyenceSeeds(KeyenceKvServerMemory memory)
        {
            foreach (KeyValuePair<string, ushort> seed in _wordSeeds)
            {
                string[] parts = seed.Key.Split(':');
                if (parts.Length != 2 || !Enum.TryParse(parts[0], out KeyenceDeviceType device) ||
                    !int.TryParse(parts[1], out int index)) continue;
                memory.TryWriteWords(device, index, new[] { seed.Value });
            }
            foreach (KeyValuePair<string, bool> seed in _bitSeeds)
            {
                string[] parts = seed.Key.Split(':');
                if (parts.Length != 2 || !Enum.TryParse(parts[0], out KeyenceDeviceType device) ||
                    !int.TryParse(parts[1], out int index)) continue;
                memory.TryWriteBits(device, index, new[] { seed.Value });
            }
        }

        private MitsubishiMcDeviceMemory GetMitsubishiMemory()
        {
            if (_mitsubishiServer != null)
            {
                return _mitsubishiServer.Devices;
            }

            // Allow seeding the image before Start() so the demo tab is useful right away.
            if (_detachedMitsubishiMemory == null)
            {
                _detachedMitsubishiMemory = new MitsubishiMcDeviceMemory();
            }
            return _detachedMitsubishiMemory;
        }

        private void ReplayMitsubishiSeeds(MitsubishiMcDeviceMemory memory)
        {
            foreach (KeyValuePair<string, ushort> seed in _wordSeeds)
            {
                MitsubishiMcDeviceInfo? info;
                int index;
                if (!TrySplitMitsubishiSeed(seed.Key, out info, out index))
                {
                    continue;
                }

                memory.TryWriteWords(info!.Code, index, new ushort[] { seed.Value });
            }

            foreach (KeyValuePair<string, bool> seed in _bitSeeds)
            {
                MitsubishiMcDeviceInfo? info;
                int index;
                if (!TrySplitMitsubishiSeed(seed.Key, out info, out index))
                {
                    continue;
                }

                memory.TryWriteBits(info!.Code, index, new bool[] { seed.Value });
            }
        }

        private static bool TrySplitMitsubishiSeed(
            string key,
            out MitsubishiMcDeviceInfo? info,
            out int index)
        {
            info = null;
            index = 0;

            int separator = key.LastIndexOf(':');
            if (separator <= 0)
            {
                return false;
            }

            string deviceName = key.Substring(0, separator);
            if (!int.TryParse(key.Substring(separator + 1), out index))
            {
                return false;
            }

            return MitsubishiMcDeviceCatalog.TryGetByName(deviceName, out info);
        }

        private void ReplayIdecSeeds(IdecServerDeviceMemory memory)
        {
            foreach (KeyValuePair<string, ushort> seed in _wordSeeds)
            {
                IdecServerDeviceInfo? info;
                int index;
                if (!TrySplitIdecSeed(seed.Key, out info, out index))
                {
                    continue;
                }

                memory.TryWriteWords(info!.Area, index, new ushort[] { seed.Value });
            }

            foreach (KeyValuePair<string, bool> seed in _bitSeeds)
            {
                IdecServerDeviceInfo? info;
                int index;
                if (!TrySplitIdecSeed(seed.Key, out info, out index))
                {
                    continue;
                }

                memory.TryWriteBits(info!.Area, index, new bool[] { seed.Value });
            }
        }

        private static bool TrySplitIdecSeed(string key, out IdecServerDeviceInfo? info, out int index)
        {
            info = null;
            index = 0;

            int separator = key.LastIndexOf(':');
            if (separator <= 0)
            {
                return false;
            }

            string deviceName = key.Substring(0, separator);
            if (!int.TryParse(key.Substring(separator + 1), out index))
            {
                return false;
            }

            IdecServerDeviceInfo[] devices = IdecServerDeviceCatalog.All;
            for (int i = 0; i < devices.Length; i++)
            {
                if (string.Equals(devices[i].Name, deviceName, StringComparison.Ordinal))
                {
                    info = devices[i];
                    return true;
                }
            }

            return false;
        }

        private IdecServerDeviceMemory GetIdecMemory()
        {
            if (_idecServer != null)
            {
                return _idecServer.Devices;
            }

            if (_detachedIdecMemory == null)
            {
                _detachedIdecMemory = new IdecServerDeviceMemory();
            }
            return _detachedIdecMemory;
        }

        // =====================================================================
        // DUMP
        // =====================================================================

        private void ShowM221Error(string message)
        {
            MessageBox.Show(message, M221ServerKey, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void AccessM221(bool write)
        {
            var server = _m221Server;
            if (server == null) return;
            string device = _cmbDevice.SelectedItem?.ToString() ?? "I";
            if (!M221DeviceImage.TryParse(device, _txtIndex.Text, out var point))
            {
                ShowM221Error("Enter a valid M221 address such as I0.0, Q0.0, M0 or MW0.");
                return;
            }

            _txtIndex.Text = point.IndexText;
            _cmbDevice.SelectedItem = point.Device;
            if (write)
            {
                var result = point.Set(server, _txtValue.Text ?? "", _bitSeeds, _wordSeeds);
                if (!result.IsSuccess)
                {
                    ShowM221Error(result.ErrorMessage);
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
            if (_txtDump == null)
            {
                return;
            }

            if (_serverKey == ModbusServerKey)
            {
                _txtDump.Text = BuildModbusDump();
            }
            else if (_serverKey == HaiwellServerKey)
            {
                _txtDump.Text = BuildHaiwellDump();
            }
            else if (_serverKey == OmronServerKey)
            {
                _txtDump.Text = BuildOmronDump();
            }
            else if (_serverKey == MitsubishiServerKey)
            {
                _txtDump.Text = BuildMitsubishiDump();
            }
            else if (_serverKey == KeyenceServerKey)
            {
                _txtDump.Text = BuildKeyenceDump();
            }
            else
            {
                _txtDump.Text = BuildIdecDump();
            }
        }

        private bool SetHaiwellValue(int index)
        {
            if (_haiwellServer == null || index < 0)
            {
                return false;
            }
            byte slaveId = GetSelectedModbusSlaveId();
            string dev = _cmbDevice.SelectedItem as string ?? "V";
            string addr = dev + index;

            if (IsHaiwellBitDevice(dev))
            {
                bool bit;
                if (!TryParseBitValue(_txtValue.Text, out bit))
                {
                    return false;
                }
                return _haiwellServer.InnerServer.WriteBool(addr, bit, slaveId).IsSuccess;
            }

            ushort word;
            if (!ushort.TryParse(_txtValue.Text.Trim(), out word))
            {
                return false;
            }
            return _haiwellServer.InnerServer.WriteWords(addr, new ushort[] { word }, slaveId).IsSuccess;
        }

        private bool GetHaiwellValue(int index, out bool isBit, out ushort wordValue, out bool bitValue)
        {
            isBit = false;
            wordValue = 0;
            bitValue = false;
            if (_haiwellServer == null || index < 0)
            {
                return false;
            }
            byte slaveId = GetSelectedModbusSlaveId();
            string dev = _cmbDevice.SelectedItem as string ?? "V";
            string addr = dev + index;

            if (IsHaiwellBitDevice(dev))
            {
                isBit = true;
                PlcResult<bool[]> res = _haiwellServer.InnerServer.ReadBool(addr, 1, slaveId);
                if (!res.IsSuccess || res.Data == null || res.Data.Length == 0)
                {
                    return false;
                }
                bitValue = res.Data[0];
                return true;
            }

            PlcResult<ushort[]> wRes = _haiwellServer.InnerServer.ReadWords(addr, 1, slaveId);
            if (!wRes.IsSuccess || wRes.Data == null || wRes.Data.Length == 0)
            {
                return false;
            }
            wordValue = wRes.Data[0];
            return true;
        }

        private string BuildHaiwellDump()
        {
            if (_haiwellServer == null)
            {
                return string.Empty;
            }
            byte slaveId = GetSelectedModbusSlaveId();
            ModbusSlaveDataStore? store = _haiwellServer.GetSlave(slaveId);
            if (store == null)
            {
                return "Slave " + slaveId + " not found.";
            }

            string dev = _cmbDevice.SelectedItem as string ?? "V";
            StringBuilder sb = new StringBuilder();
            string statusText = "ONLINE";
            if (!store.IsActive)
            {
                statusText = "OFFLINE";
            }
            sb.AppendLine("=== Haiwell TCP Slave ID: " + slaveId + " (" + statusText + ") - " + dev + "0.." + dev + "63 (Official Haiwell Modbus Map) ===");

            if (IsHaiwellBitDevice(dev))
            {
                PlcResult<bool[]> res = _haiwellServer.InnerServer.ReadBool(dev + "0", 64, slaveId);
                if (res.IsSuccess && res.Data != null)
                {
                    for (int i = 0; i < res.Data.Length; i++)
                    {
                        string bitChar = "0";
                        if (res.Data[i])
                        {
                            bitChar = "1";
                        }
                        sb.Append(dev + i.ToString("D2") + "=" + bitChar + "  ");
                        if ((i + 1) % 8 == 0)
                        {
                            sb.AppendLine();
                        }
                    }
                }
            }
            else
            {
                PlcResult<ushort[]> res = _haiwellServer.InnerServer.ReadWords(dev + "0", 64, slaveId);
                if (res.IsSuccess && res.Data != null)
                {
                    for (int i = 0; i < res.Data.Length; i++)
                    {
                        sb.Append(dev + i.ToString("D2") + "=" + res.Data[i].ToString().PadLeft(5) + "  ");
                        if ((i + 1) % 4 == 0)
                        {
                            sb.AppendLine();
                        }
                    }
                }
            }

            return sb.ToString();
        }

        private static bool IsHaiwellBitDevice(string dev)
        {
            if (dev == "X" || dev == "Y" || dev == "M" || dev == "T" || dev == "C" || dev == "SM" || dev == "S")
            {
                return true;
            }
            return false;
        }

        private string BuildModbusDump()
        {
            if (_modbusServer == null)
            {
                return string.Empty;
            }
            byte slaveId = GetSelectedModbusSlaveId();
            ModbusSlaveDataStore? store = _modbusServer.GetSlave(slaveId);
            if (store == null)
            {
                return "Slave " + slaveId + " not found.";
            }

            string area = _cmbDevice.SelectedItem as string ?? "4x Holding Register";
            StringBuilder sb = new StringBuilder();
            string statusText = "ONLINE";
            if (!store.IsActive) statusText = "OFFLINE";
            sb.AppendLine("=== Slave ID: " + slaveId + " (" + statusText + ") - " + area + " (0-based 0..63) ===");

            if (area.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || area.StartsWith("1x", StringComparison.OrdinalIgnoreCase))
            {
                bool[] bits;
                bool ok;
                if (area.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    ok = store.TryReadCoils(0, DumpPointCount, out bits);
                }
                else
                {
                    ok = store.TryReadDiscreteInputs(0, DumpPointCount, out bits);
                }
                if (ok)
                {
                    for (int i = 0; i < bits.Length; i++)
                    {
                        string bitChar = "0";
                        if (bits[i]) bitChar = "1";
                        sb.Append("[" + i.ToString("D2") + "]=" + bitChar + "  ");
                        if ((i + 1) % 8 == 0) sb.AppendLine();
                    }
                }
            }
            else
            {
                ushort[] words;
                bool ok;
                if (area.StartsWith("3x", StringComparison.OrdinalIgnoreCase))
                {
                    ok = store.TryReadInputRegisters(0, DumpPointCount, out words);
                }
                else
                {
                    ok = store.TryReadHoldingRegisters(0, DumpPointCount, out words);
                }
                if (ok)
                {
                    for (int i = 0; i < words.Length; i++)
                    {
                        sb.Append("[" + i.ToString("D2") + "]=" + words[i].ToString("D5") + " (0x" + words[i].ToString("X4") + ")  ");
                        if ((i + 1) % 4 == 0) sb.AppendLine();
                    }
                }
            }
            return sb.ToString();
        }

        private const int DumpPointCount = 64;

        private string BuildOmronDump()
        {
            if (_omronServer == null) return string.Empty;
            string name = _cmbDevice.SelectedItem as string ?? "DM";
            OmronFinsServerArea area = MapOmronArea(name);
            ushort[] words;
            if (!_omronServer.Devices.TryReadWords(area, 0, DumpPointCount, out words))
            {
                return name + ": image not available.";
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== Omron FINS Server - " + name + " (0..63) ===");
            for (int i = 0; i < words.Length; i++)
            {
                sb.Append(name + i.ToString("D2") + "=" + words[i].ToString("D5") + " (0x" + words[i].ToString("X4") + ")  ");
                if ((i + 1) % 4 == 0) sb.AppendLine();
            }
            return sb.ToString();
        }

        private string BuildMitsubishiDump()
        {
            MitsubishiMcDeviceInfo info;
            if (!TryResolveMitsubishiDevice(out info))
            {
                return string.Empty;
            }

            MitsubishiMcDeviceMemory memory = GetMitsubishiMemory();
            StringBuilder builder = new StringBuilder();

            if (info.IsBitDevice)
            {
                bool[] bits;
                if (!memory.TryReadBits(info.Code, 0, DumpPointCount, out bits))
                {
                    return info.Name + ": image not available.";
                }
                for (int i = 0; i < bits.Length; i++)
                {
                    builder.Append(info.Name);
                    builder.Append(i);
                    builder.Append('=');
                    if (bits[i])
                    {
                        builder.Append('1');
                    }
                    else
                    {
                        builder.Append('0');
                    }
                    builder.Append("   ");
                    if ((i + 1) % 8 == 0)
                    {
                        builder.AppendLine();
                    }
                }
                return builder.ToString();
            }

            ushort[] words;
            if (!memory.TryReadWords(info.Code, 0, DumpPointCount, out words))
            {
                return info.Name + ": image not available.";
            }
            for (int i = 0; i < words.Length; i++)
            {
                builder.Append(info.Name);
                builder.Append(i);
                builder.Append('=');
                builder.Append(words[i].ToString("D5"));
                builder.Append(" (0x");
                builder.Append(words[i].ToString("X4"));
                builder.Append(")   ");
                if ((i + 1) % 4 == 0)
                {
                    builder.AppendLine();
                }
            }
            return builder.ToString();
        }

        private string BuildIdecDump()
        {
            IdecServerDeviceInfo info;
            if (!TryResolveIdecArea(out info))
            {
                return string.Empty;
            }

            IdecServerDeviceMemory memory = GetIdecMemory();
            StringBuilder builder = new StringBuilder();

            if (info.IsBitArea)
            {
                bool[] bits;
                if (!memory.TryReadBits(info.Area, 0, DumpPointCount, out bits))
                {
                    return info.Name + ": image not available.";
                }
                for (int i = 0; i < bits.Length; i++)
                {
                    builder.Append(info.ProtocolCode);
                    builder.Append(i);
                    builder.Append('=');
                    if (bits[i])
                    {
                        builder.Append('1');
                    }
                    else
                    {
                        builder.Append('0');
                    }
                    builder.Append("   ");
                    if ((i + 1) % 8 == 0)
                    {
                        builder.AppendLine();
                    }
                }
                return builder.ToString();
            }

            ushort[] words;
            if (!memory.TryReadWords(info.Area, 0, DumpPointCount, out words))
            {
                return info.Name + ": image not available.";
            }
            for (int i = 0; i < words.Length; i++)
            {
                builder.Append(info.ProtocolCode);
                builder.Append(i);
                builder.Append('=');
                builder.Append(words[i].ToString("D5"));
                builder.Append(" (0x");
                builder.Append(words[i].ToString("X4"));
                builder.Append(")   ");
                if ((i + 1) % 4 == 0)
                {
                    builder.AppendLine();
                }
            }
            return builder.ToString();
        }

        private string BuildKeyenceDump()
        {
            if (_keyenceServer == null || !TryResolveKeyenceDevice(out KeyenceDeviceType device))
            {
                return string.Empty;
            }

            StringBuilder builder = new StringBuilder();
            builder.AppendLine("=== Keyence KV TCP Server - " + device + " ===");
            if (KeyenceKvServerMemory.IsBitDevice(device))
            {
                bool[] bits = Array.Empty<bool>();
                bool found = false;
                for (int count = DumpPointCount; count > 0; count--)
                {
                    if (_keyenceServer.Devices.TryReadBits(device, 0, count, out bits))
                    {
                        found = true;
                        break;
                    }
                }
                if (!found) return device + ": image not available.";
                for (int i = 0; i < bits.Length; i++)
                {
                    int index = KeyenceKvServerMemory.GetBitDeviceIndex(device, i);
                    string label = device == KeyenceDeviceType.B || device == KeyenceDeviceType.VB
                        ? index.ToString("X") : index.ToString();
                    builder.Append(device).Append(label).Append('=').Append(bits[i] ? '1' : '0').Append("   ");
                    if ((i + 1) % 8 == 0) builder.AppendLine();
                }
                return builder.ToString();
            }

            ushort[] words = Array.Empty<ushort>();
            bool hasWords = false;
            for (int count = DumpPointCount; count > 0; count--)
            {
                if (_keyenceServer.Devices.TryReadWords(device, 0, count, out words))
                {
                    hasWords = true;
                    break;
                }
            }
            if (!hasWords) return device + ": image not available.";
            for (int i = 0; i < words.Length; i++)
            {
                string label = device == KeyenceDeviceType.W ? i.ToString("X") : i.ToString();
                builder.Append(device).Append(label).Append('=').Append(words[i].ToString("D5"))
                    .Append(" (0x").Append(words[i].ToString("X4")).Append(")   ");
                if ((i + 1) % 4 == 0) builder.AppendLine();
            }
            return builder.ToString();
        }
    }
}
