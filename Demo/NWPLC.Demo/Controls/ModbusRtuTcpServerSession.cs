using System;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using NWPLC.PlcLibServer.Modbus;

namespace NWPLC.Demo.Controls
{
    /// <summary>Demo tab for a multi-slave Modbus RTU over TCP server.</summary>
    public sealed class ModbusRtuTcpServerSession : UserControl
    {
        public const string ProtocolKey = "Modbus RTU over TCP Server";
        private NWModbusRTUOverTCPServer? _server;
        private readonly TextBox _ip = new TextBox { Text = "0.0.0.0", Location = new Point(70, 10), Width = 130 };
        private readonly TextBox _port = new TextBox { Text = "502", Location = new Point(248, 10), Width = 60 };
        private readonly TextBox _count = new TextBox { Text = "5", Location = new Point(416, 10), Width = 44 };
        private readonly ComboBox _area = new ComboBox { Location = new Point(72, 23), Width = 210, DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly TextBox _index = new TextBox { Text = "0", Location = new Point(344, 23), Width = 60 };
        private readonly TextBox _value = new TextBox { Text = "0", Location = new Point(466, 23), Width = 90 };
        private readonly ComboBox _slave = new ComboBox { Location = new Point(794, 23), Width = 60, DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly CheckBox _online = new CheckBox { Text = "Online", Location = new Point(864, 25), AutoSize = true, Checked = true };
        private readonly TextBox _dump = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            WordWrap = false, BackColor = Color.White, Font = new Font("Consolas", 9F), TabStop = false
        };
        private readonly TextBox _log = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            WordWrap = false, BackColor = Color.White, Font = new Font("Consolas", 9F), TabStop = false
        };
        private readonly Button _start = new Button { Text = "Start Server", Location = new Point(474, 8), Size = new Size(96, 27), FlatStyle = FlatStyle.System };
        private readonly Button _stop = new Button { Text = "Stop Server", Location = new Point(576, 8), Size = new Size(96, 27), Enabled = false, FlatStyle = FlatStyle.System };
        private readonly Label _state = new Label
        {
            Text = "State: Stopped", Location = new Point(684, 13), AutoSize = true,
            ForeColor = Color.Firebrick, Font = new Font("Segoe UI", 9F, FontStyle.Bold)
        };

        public bool IsServerRunning { get { return _server != null && _server.IsRunning; } }

        public ModbusRtuTcpServerSession()
        {
            Dock = DockStyle.Fill;
            BackColor = Color.FromArgb(245, 246, 250);
            Font = new Font("Segoe UI", 9F);
            BuildWorkspace();
            Controls.Add(ServerHowToPanel.Create(ProtocolKey));
            BuildConnectionPanel();
            BuildBanner();
            _area.Items.AddRange(new object[] { "0x Coil", "1x Discrete Input", "3x Input Register", "4x Holding Register" });
            _area.SelectedIndex = 3;
            _area.SelectedIndexChanged += (s, e) => RefreshDump();
            _slave.SelectedIndexChanged += (s, e) =>
            {
                SyncSlaveOnline();
                RefreshDump();
            };
            _online.CheckedChanged += (s, e) =>
            {
                byte id;
                if (_server != null && TrySelectedSlave(out id))
                {
                    _server.SetSlaveActive(id, _online.Checked);
                    RefreshDump();
                }
            };
            _start.Click += (s, e) => StartServer();
            _stop.Click += (s, e) => StopServer();
            CreateServer("0.0.0.0", 502, 5);
        }

        private void BuildWorkspace()
        {
            SplitContainer split = new SplitContainer
            {
                Dock = DockStyle.Fill, Orientation = Orientation.Horizontal,
                SplitterDistance = 230, BackColor = Color.FromArgb(210, 215, 226)
            };
            GroupBox image = new GroupBox { Text = "Server Device Image (in-memory PLC memory)", Dock = DockStyle.Fill, Padding = new Padding(8) };
            Panel controls = new Panel { Dock = DockStyle.Top, Height = 53 };
            controls.Controls.Add(new Label { Text = "Device:", Location = new Point(12, 26), AutoSize = true });
            controls.Controls.Add(_area);
            controls.Controls.Add(new Label { Text = "Index:", Location = new Point(296, 26), AutoSize = true });
            controls.Controls.Add(_index);
            controls.Controls.Add(new Label { Text = "Value:", Location = new Point(418, 26), AutoSize = true });
            controls.Controls.Add(_value);
            Button set = new Button { Text = "Set", Location = new Point(568, 22), Size = new Size(74, 26), FlatStyle = FlatStyle.System };
            Button get = new Button { Text = "Get", Location = new Point(648, 22), Size = new Size(74, 26), FlatStyle = FlatStyle.System };
            set.Click += (s, e) => WriteValue();
            get.Click += (s, e) => ReadValue();
            controls.Controls.Add(set);
            controls.Controls.Add(get);
            controls.Controls.Add(new Label { Text = "Slave ID:", Location = new Point(734, 26), AutoSize = true });
            controls.Controls.Add(_slave);
            controls.Controls.Add(_online);
            image.Controls.Add(_dump);
            image.Controls.Add(controls);
            GroupBox requests = new GroupBox { Text = "Accepted Request Log", Dock = DockStyle.Fill, Padding = new Padding(8) };
            requests.Controls.Add(_log);
            split.Panel1.Controls.Add(image);
            split.Panel2.Controls.Add(requests);
            Controls.Add(split);
        }

        private void BuildConnectionPanel()
        {
            Panel panel = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            panel.Controls.Add(new Label { Text = "Bind IP:", Location = new Point(12, 13), AutoSize = true });
            panel.Controls.Add(_ip);
            panel.Controls.Add(new Label { Text = "Port:", Location = new Point(214, 13), AutoSize = true });
            panel.Controls.Add(_port);
            panel.Controls.Add(new Label { Text = "Slaves (1..247):", Location = new Point(322, 13), AutoSize = true });
            panel.Controls.Add(_count);
            panel.Controls.Add(_start);
            panel.Controls.Add(_stop);
            panel.Controls.Add(_state);
            Controls.Add(panel);
        }

        private void BuildBanner()
        {
            Panel panel = new Panel { Dock = DockStyle.Top, Height = 32, BackColor = Color.FromArgb(46, 77, 123) };
            panel.Controls.Add(new Label
            {
                Text = "NW\r\nSRV", Location = new Point(6, 2), Size = new Size(34, 28),
                BackColor = Color.White, ForeColor = Color.FromArgb(46, 77, 123),
                Font = new Font("Segoe UI", 7.5F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter
            });
            panel.Controls.Add(new Label
            {
                Text = "Server (outside IPlcClient): " + ProtocolKey, Location = new Point(48, 7),
                AutoSize = true, ForeColor = Color.White
            });
            Controls.Add(panel);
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
                RunOnUi(RefreshDump);
            };
            _server.ClientConnected += (s, client) => AppendLog("Connected: " + client.ClientId);
            _server.ClientDisconnected += (s, client) => AppendLog("Disconnected: " + client.ClientId);
            _slave.Items.Clear();
            foreach (ModbusSlaveDataStore slave in _server.GetAllSlaves()) _slave.Items.Add(slave.SlaveId.ToString());
            if (_slave.Items.Count > 0) _slave.SelectedIndex = 0;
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
                string ip = _ip.Text.Trim();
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
                _ip.ReadOnly = true;
                _port.ReadOnly = true;
                _count.ReadOnly = true;
                _start.Enabled = false;
                _stop.Enabled = true;
                _state.Text = "State: Running";
                _state.ForeColor = Color.DarkGreen;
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
            _ip.ReadOnly = false;
            _port.ReadOnly = false;
            _count.ReadOnly = false;
            _start.Enabled = true;
            _stop.Enabled = false;
            _state.Text = "State: Stopped";
            _state.ForeColor = Color.Firebrick;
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
            if (slave != null) _online.Checked = slave.IsActive;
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
                string value = _value.Text.Trim();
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
            _dump.SelectionStart = 0;
            _dump.SelectionLength = 0;
        }

        private void RunOnUi(Action action)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                if (IsHandleCreated) BeginInvoke(action);
                return;
            }
            action();
        }

        private void AppendLog(string message)
        {
            RunOnUi(() => _log.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " +
                message + Environment.NewLine));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _server != null)
            {
                _server.Dispose();
                _server = null;
            }
            base.Dispose(disposing);
        }
    }
}
