using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using NWPLC.PlcLibServer.Idec;
using NWPLC.PlcLibServer.Mitsubishi;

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
        /// <summary>Protocol key of the Mitsubishi MC 3E server tab.</summary>
        public const string MitsubishiServerKey = "Mitsubishi FX5U Ethernet Server";

        /// <summary>Protocol key of the IDEC server tab.</summary>
        public const string IdecServerKey = "IDEC Tcp Server";

        private readonly string _serverKey;

        private NWMitsubishiFX5UEthernetServer? _mitsubishiServer;
        private NWIdecTcpServer? _idecServer;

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

        private static int ParsePortOrDefault(string text)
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
            return 5007;
        }

        private void CreateServerInstance(string ip, int port)
        {
            if (_serverKey == MitsubishiServerKey)
            {
                NWMitsubishiFX5UEthernetServer server = new NWMitsubishiFX5UEthernetServer(ip, port);
                server.RequestReceived += MitsubishiServer_RequestReceived;
                _mitsubishiServer = server;
                ReplayMitsubishiSeeds(server.Devices);
            }
            else
            {
                NWIdecTcpServer server = new NWIdecTcpServer(ip, port);
                server.RequestReceived += IdecServer_RequestReceived;
                _idecServer = server;
                ReplayIdecSeeds(server.Devices);
            }
        }

        /// <summary>True while the underlying listener is accepting connections.</summary>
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

        /// <summary>Returns true when <paramref name="protocolKey"/> belongs to a server tab.</summary>
        public static bool IsServerKey(string protocolKey)
        {
            if (protocolKey == MitsubishiServerKey)
            {
                return true;
            }
            if (protocolKey == IdecServerKey)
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
                SplitterDistance = 420,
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

            _txtDump = new TextBox
            {
                Location = new Point(12, 58),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom,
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
            if (_serverKey == IdecServerKey)
            {
                return "2101";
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
            if (_mitsubishiServer != null)
            {
                result = _mitsubishiServer.Start();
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
            if (_mitsubishiServer != null)
            {
                if (string.Equals(_mitsubishiServer.IpAddress, ip, StringComparison.Ordinal) &&
                    _mitsubishiServer.Port == port)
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

            AppendLog("--- creating a new listener for " + ip + ":" + port + " ---");
            CreateServerInstance(ip, port);
        }

        private void BtnStop_Click(object? sender, EventArgs e)
        {
            // Stop only the listener; the instance (and its device image) stays alive so
            // the tab can be started again without losing the seeded values.
            if (_mitsubishiServer != null)
            {
                _mitsubishiServer.Stop();
            }
            if (_idecServer != null)
            {
                _idecServer.Stop();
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

            if (_serverKey == MitsubishiServerKey)
            {
                MitsubishiMcDeviceInfo[] devices = MitsubishiMcDeviceCatalog.All;
                for (int i = 0; i < devices.Length; i++)
                {
                    _cmbDevice.Items.Add(devices[i].Name);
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
            int index;
            if (!TryParseIndex(out index))
            {
                return;
            }

            bool ok;
            if (_serverKey == MitsubishiServerKey)
            {
                ok = SetMitsubishiValue(index);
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
            int index;
            if (!TryParseIndex(out index))
            {
                return;
            }

            bool isBit;
            ushort wordValue;
            bool bitValue;
            bool ok;

            if (_serverKey == MitsubishiServerKey)
            {
                ok = GetMitsubishiValue(index, out isBit, out wordValue, out bitValue);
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

        private void RefreshDump()
        {
            if (_txtDump == null)
            {
                return;
            }

            if (_serverKey == MitsubishiServerKey)
            {
                _txtDump.Text = BuildMitsubishiDump();
            }
            else
            {
                _txtDump.Text = BuildIdecDump();
            }
        }

        private const int DumpPointCount = 64;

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
    }
}
