using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NWPLC.Demo.Controls
{
    /// <summary>
    /// Reusable Read and Write test panel modeled after HslCommunication Test Tool.
    /// Operates polymorphically on any <see cref="IPlcClient"/> implementation.
    /// </summary>
    public class UserControlReadWriteOp : UserControl
    {
        private IPlcClient? _plcClient;

        // Read Controls
        private GroupBox _grpRead = null!;
        private TextBox _txtReadAddress = null!;
        private TextBox _txtReadQuantity = null!;
        private Label _lblReadSlave = null!;
        private TextBox _txtReadSlaveId = null!;
        private TextBox _txtReadResult = null!;
        private TextBox _txtReadStrLength = null!;
        private ComboBox _cmbReadEncoding = null!;
        private RadioButton _radFormatDec = null!;
        private RadioButton _radFormatHex = null!;
        private RadioButton _radFormatBit = null!;
        private RadioButton _radModeSync = null!;
        private RadioButton _radModeAsync = null!;
        private CheckBox _chkTimerRead = null!;
        private TextBox _txtTimerReadMs = null!;
        private Label _lblReadFreq = null!;
        private CheckBox _chkMaskDuplicates = null!;
        private TextBox _txtSearch = null!;
        private System.Windows.Forms.Timer _timerRead = null!;
        private int _readTickCount = 0;
        private string _lastReadLine = string.Empty;
        private string _lastReadMethod = "r-short";

        // Write Controls
        private GroupBox _grpWrite = null!;
        private TextBox _txtWriteAddress = null!;
        private Label _lblWriteSlave = null!;
        private TextBox _txtWriteSlaveId = null!;
        private TextBox _txtWriteValue = null!;
        private TextBox _txtWriteStrLength = null!;
        private ComboBox _cmbWriteEncoding = null!;
        private Label _lblTimeCost = null!;
        private Label _lblMaxTime = null!;
        private Label _lblMinTime = null!;
        private Label _lblAveTime = null!;
        private Label _lblTickCount = null!;
        private CheckBox _chkTimerWrite = null!;
        private TextBox _txtTimerWriteMs = null!;
        private System.Windows.Forms.Timer _timerWrite = null!;
        private string _lastWriteMethod = "w-short";

        // Write Timing Statistics
        private long _writeTotalTicks = 0;
        private double _writeTotalMs = 0;
        private double _writeMaxMs = 0;
        private double _writeMinMs = double.MaxValue;

        public UserControlReadWriteOp()
        {
            InitializeLayout();
        }

        /// <summary>
        /// Configures protocol-specific default Read/Write addresses and whether Slave/Station ID override is supported.
        /// </summary>
        public void ConfigureProtocolDefaults(string defaultReadAddress, string defaultWriteAddress, bool supportsSlaveOverride)
        {
            _txtReadAddress.Text = defaultReadAddress;
            _txtWriteAddress.Text = defaultWriteAddress;

            if (_lblReadSlave != null)
            {
                _lblReadSlave.Visible = supportsSlaveOverride;
            }
            if (_txtReadSlaveId != null)
            {
                _txtReadSlaveId.Visible = supportsSlaveOverride;
            }
            if (_lblWriteSlave != null)
            {
                _lblWriteSlave.Visible = supportsSlaveOverride;
            }
            if (_txtWriteSlaveId != null)
            {
                _txtWriteSlaveId.Visible = supportsSlaveOverride;
            }
        }

        /// <summary>
        /// Binds the active <see cref="IPlcClient"/> instance and optional default address hint.
        /// </summary>
        public void SetPlcClient(IPlcClient? client, string defaultAddress = "")
        {
            _plcClient = client;
            if (!string.IsNullOrEmpty(defaultAddress))
            {
                _txtReadAddress.Text = defaultAddress;
                _txtWriteAddress.Text = defaultAddress;
            }
        }

        /// <summary>
        /// Stops any active read/write polling timers when disconnecting or closing tab.
        /// </summary>
        public void StopTimers()
        {
            if (_timerRead != null)
            {
                _timerRead.Stop();
            }
            if (_chkTimerRead != null)
            {
                _chkTimerRead.Checked = false;
            }
            if (_timerWrite != null)
            {
                _timerWrite.Stop();
            }
            if (_chkTimerWrite != null)
            {
                _chkTimerWrite.Checked = false;
            }
        }

        private void InitializeLayout()
        {
            this.SuspendLayout();
            this.BackColor = Color.FromArgb(245, 246, 250);
            this.Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            this.Size = new Size(980, 360);
            this.MinimumSize = new Size(760, 290);

            TableLayoutPanel splitMain = new TableLayoutPanel();
            splitMain.Dock = DockStyle.Fill;
            splitMain.ColumnCount = 2;
            splitMain.RowCount = 1;
            splitMain.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60F));
            splitMain.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40F));
            splitMain.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            splitMain.Padding = new Padding(4);

            BuildReadGroupBox();
            BuildWriteGroupBox();

            splitMain.Controls.Add(_grpRead, 0, 0);
            splitMain.Controls.Add(_grpWrite, 1, 0);
            this.Controls.Add(splitMain);

            _timerRead = new System.Windows.Forms.Timer();
            _timerRead.Interval = 1000;
            _timerRead.Tick += TimerRead_Tick;

            _timerWrite = new System.Windows.Forms.Timer();
            _timerWrite.Interval = 1000;
            _timerWrite.Tick += TimerWrite_Tick;

            this.ResumeLayout(true);
        }

        private void BuildReadGroupBox()
        {
            _grpRead = new GroupBox();
            _grpRead.Text = "Single / Multiple Data Read Test";
            _grpRead.Size = new Size(540, 360);
            _grpRead.Dock = DockStyle.Fill;
            _grpRead.Padding = new Padding(8, 6, 8, 6);

            // Upper Content Panel (Dock Fill inside GroupBox)
            Panel pnlUpperRead = new Panel
            {
                Dock = DockStyle.Fill,
                Size = new Size(524, 290)
            };

            // Address Row
            Label lblAddr = new Label { Text = "address:", Location = new Point(2, 6), AutoSize = true };
            _txtReadAddress = new TextBox { Location = new Point(58, 3), Width = 165, Text = "4x1" };

            Label lblQty = new Label { Text = "qty:", Location = new Point(228, 6), AutoSize = true };
            _txtReadQuantity = new TextBox { Location = new Point(256, 3), Width = 36, Text = "1" };

            _lblReadSlave = new Label { Text = "slave:", Location = new Point(296, 6), AutoSize = true };
            _txtReadSlaveId = new TextBox { Location = new Point(334, 3), Width = 30, Text = "" };

            ToolTip tt = new ToolTip();
            tt.SetToolTip(_txtReadQuantity, "Quantity of items to read (1 = Single Read, >1 = Batch/Multiple Read)");
            tt.SetToolTip(_txtReadSlaveId, "Optional Slave ID override (leave blank to use default SlaveId)");

            // Left Options Column (Dec/Hex/Bit & Sync/Async)
            Label lblRes = new Label { Text = "result:", Location = new Point(2, 32), AutoSize = true };

            Panel pnlFormat = new Panel { Location = new Point(0, 52), Size = new Size(56, 78) };
            _radFormatDec = new RadioButton { Text = "Dec", Location = new Point(2, 2), AutoSize = true, Checked = true };
            _radFormatHex = new RadioButton { Text = "Hex", Location = new Point(2, 24), AutoSize = true };
            _radFormatBit = new RadioButton { Text = "Bit", Location = new Point(2, 46), AutoSize = true };
            pnlFormat.Controls.Add(_radFormatDec);
            pnlFormat.Controls.Add(_radFormatHex);
            pnlFormat.Controls.Add(_radFormatBit);

            Panel pnlMode = new Panel { Location = new Point(0, 136), Size = new Size(58, 54) };
            _radModeSync = new RadioButton { Text = "Sync", Location = new Point(2, 2), AutoSize = true };
            _radModeAsync = new RadioButton { Text = "Async", Location = new Point(2, 24), AutoSize = true, Checked = true };
            pnlMode.Controls.Add(_radModeSync);
            pnlMode.Controls.Add(_radModeAsync);

            Button btnClearLog = new Button
            {
                Text = "Clear",
                Location = new Point(0, 198),
                Size = new Size(54, 26),
                FlatStyle = FlatStyle.System
            };
            btnClearLog.Click += (s, e) => { _txtReadResult.Clear(); _lastReadLine = string.Empty; };

            // Result Multiline TextBox
            _txtReadResult = new TextBox
            {
                Location = new Point(58, 32),
                Size = new Size(272, 248),
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                ReadOnly = true,
                BackColor = Color.White,
                Font = new Font("Consolas", 9F)
            };

            // Right Side Read Buttons Panel
            Panel pnlReadButtons = new Panel
            {
                Location = new Point(332, 26),
                Size = new Size(194, 272)
            };

            AddReadButton(pnlReadButtons, "Read Bit", "r-bit", 2, 0);
            AddReadButton(pnlReadButtons, "r-byte", "r-byte", 96, 0);

            AddReadButton(pnlReadButtons, "r-short", "r-short", 2, 31);
            AddReadButton(pnlReadButtons, "r-ushort", "r-ushort", 96, 31);

            AddReadButton(pnlReadButtons, "r-int", "r-int", 2, 62);
            AddReadButton(pnlReadButtons, "r-uint", "r-uint", 96, 62);

            AddReadButton(pnlReadButtons, "r-long", "r-long", 2, 93);
            AddReadButton(pnlReadButtons, "r-ulong", "r-ulong", 96, 93);

            AddReadButton(pnlReadButtons, "r-float", "r-float", 2, 124);
            AddReadButton(pnlReadButtons, "r-double", "r-double", 96, 124);

            // Bordered String GroupBox (Read)
            GroupBox grpReadString = new GroupBox
            {
                Text = "String",
                Location = new Point(0, 155),
                Size = new Size(192, 114)
            };

            Label lblLen = new Label { Text = "length:", Location = new Point(6, 21), AutoSize = true };
            _txtReadStrLength = new TextBox { Location = new Point(50, 18), Width = 40, Text = "10" };
            tt.SetToolTip(_txtReadStrLength, "Number of 16-bit registers to read; characters per register depend on the selected string format.");
            grpReadString.Controls.Add(lblLen);
            grpReadString.Controls.Add(_txtReadStrLength);
            AddReadButton(grpReadString, "r-string", "r-string", 96, 16);

            AddReadButton(grpReadString, "r-string 2ch", "r-string-2char", 6, 48);
            AddReadButton(grpReadString, "r-string 2ch swap", "r-string-swap", 96, 48);

            Label lblEnc = new Label { Text = "Encoding:", Location = new Point(6, 85), AutoSize = true };
            _cmbReadEncoding = new ComboBox
            {
                Location = new Point(68, 82),
                Width = 116,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbReadEncoding.Items.AddRange(new object[] { "ASCII", "UTF8", "Unicode BE" });
            _cmbReadEncoding.SelectedIndex = 0;
            grpReadString.Controls.Add(lblEnc);
            grpReadString.Controls.Add(_cmbReadEncoding);

            pnlReadButtons.Controls.Add(grpReadString);

            pnlUpperRead.Resize += (s, e) =>
            {
                int rightX = pnlUpperRead.ClientSize.Width - pnlReadButtons.Width - 2;
                if (rightX < 200)
                {
                    rightX = 200;
                }
                pnlReadButtons.Left = rightX;

                int availW = rightX - _txtReadResult.Left - 6;
                if (availW > 80)
                {
                    _txtReadResult.Width = availW;
                }

                int availH = pnlUpperRead.ClientSize.Height - _txtReadResult.Top - 6;
                if (availH > 60)
                {
                    _txtReadResult.Height = availH;
                }
            };

            pnlUpperRead.Controls.Add(lblAddr);
            pnlUpperRead.Controls.Add(_txtReadAddress);
            pnlUpperRead.Controls.Add(lblQty);
            pnlUpperRead.Controls.Add(_txtReadQuantity);
            pnlUpperRead.Controls.Add(_lblReadSlave);
            pnlUpperRead.Controls.Add(_txtReadSlaveId);
            pnlUpperRead.Controls.Add(lblRes);
            pnlUpperRead.Controls.Add(pnlFormat);
            pnlUpperRead.Controls.Add(pnlMode);
            pnlUpperRead.Controls.Add(btnClearLog);
            pnlUpperRead.Controls.Add(_txtReadResult);
            pnlUpperRead.Controls.Add(pnlReadButtons);

            // Bottom Timer Read Bar (Dock Bottom inside GroupBox so it never clips)
            Panel pnlBottomRead = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 34
            };

            _chkTimerRead = new CheckBox { Text = "Timer Read", Location = new Point(2, 7), AutoSize = true };
            _txtTimerReadMs = new TextBox { Location = new Point(90, 5), Width = 48, Text = "1000" };
            _lblReadFreq = new Label { Text = "ms  Freq: 0", Location = new Point(142, 8), AutoSize = true };
            _chkMaskDuplicates = new CheckBox { Text = "Mask duplicates?", Location = new Point(225, 7), AutoSize = true };
            _txtSearch = new TextBox { Location = new Point(345, 5), Width = 95, Text = "" };
            Button btnFind = new Button { Text = "find", Location = new Point(445, 4), Size = new Size(48, 24) };

            _chkTimerRead.CheckedChanged += ChkTimerRead_CheckedChanged;
            btnFind.Click += BtnFind_Click;

            pnlBottomRead.Controls.Add(_chkTimerRead);
            pnlBottomRead.Controls.Add(_txtTimerReadMs);
            pnlBottomRead.Controls.Add(_lblReadFreq);
            pnlBottomRead.Controls.Add(_chkMaskDuplicates);
            pnlBottomRead.Controls.Add(_txtSearch);
            pnlBottomRead.Controls.Add(btnFind);

            // Add Fill panel first, then Bottom panel so DockStyle.Bottom takes bottom space cleanly
            _grpRead.Controls.Add(pnlUpperRead);
            _grpRead.Controls.Add(pnlBottomRead);
        }

        private void AddReadButton(Control parent, string text, string methodKey, int x, int y)
        {
            Button btn = new Button
            {
                Text = text,
                Tag = methodKey,
                Location = new Point(x, y),
                Size = new Size(88, 28),
                FlatStyle = FlatStyle.System
            };
            btn.Click += async (s, e) =>
            {
                _lastReadMethod = methodKey;
                await ExecuteReadOperationAsync(methodKey);
            };
            parent.Controls.Add(btn);
        }

        private void BuildWriteGroupBox()
        {
            _grpWrite = new GroupBox();
            _grpWrite.Text = "Single / Multiple Data Write Test";
            _grpWrite.Size = new Size(450, 360);
            _grpWrite.Dock = DockStyle.Fill;
            _grpWrite.Padding = new Padding(8, 6, 8, 6);

            // Upper Content Panel (Dock Fill inside GroupBox)
            Panel pnlUpperWrite = new Panel
            {
                Dock = DockStyle.Fill,
                Size = new Size(434, 290)
            };

            Label lblWAddr = new Label { Text = "Address:", Location = new Point(2, 6), AutoSize = true };
            _txtWriteAddress = new TextBox { Location = new Point(58, 3), Width = 110, Text = "4x1" };

            _lblWriteSlave = new Label { Text = "slave:", Location = new Point(174, 6), AutoSize = true };
            _txtWriteSlaveId = new TextBox { Location = new Point(212, 3), Width = 30, Text = "" };

            Label lblWVal = new Label { Text = "Value:", Location = new Point(2, 32), AutoSize = true };
            _txtWriteValue = new TextBox
            {
                Location = new Point(58, 30),
                Size = new Size(184, 72),
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                Text = "False",
                Font = new Font("Consolas", 9.5F)
            };

            // Note & Timing Stats Panel
            Panel pnlStats = new Panel
            {
                Location = new Point(2, 108),
                Size = new Size(240, 140)
            };

            Label lblNote1 = new Label
            {
                Text = "Note: Value string supports single or array\r\nif bool: true, false, 0, 1\r\nif array: [1,2,3] or 10,20,30",
                Location = new Point(0, 0),
                Size = new Size(238, 52),
                ForeColor = Color.FromArgb(90, 90, 90)
            };

            _lblTimeCost = new Label { Text = "Time-Cost:       - ms", Location = new Point(0, 58), AutoSize = true, ForeColor = Color.DimGray };
            _lblMaxTime = new Label { Text = "Max:    - ms", Location = new Point(0, 80), AutoSize = true, ForeColor = Color.DimGray };
            _lblMinTime = new Label { Text = "Min:    - ms", Location = new Point(116, 80), AutoSize = true, ForeColor = Color.DimGray };
            _lblAveTime = new Label { Text = "Ave:    - ms", Location = new Point(0, 102), AutoSize = true, ForeColor = Color.DimGray };
            _lblTickCount = new Label { Text = "Tick:   -", Location = new Point(116, 102), AutoSize = true, ForeColor = Color.DimGray };

            pnlStats.Controls.Add(lblNote1);
            pnlStats.Controls.Add(_lblTimeCost);
            pnlStats.Controls.Add(_lblMaxTime);
            pnlStats.Controls.Add(_lblMinTime);
            pnlStats.Controls.Add(_lblAveTime);
            pnlStats.Controls.Add(_lblTickCount);

            // Right Side Write Buttons Panel
            Panel pnlWriteButtons = new Panel
            {
                Location = new Point(242, 2),
                Size = new Size(194, 294)
            };

            AddWriteButton(pnlWriteButtons, "Write Bit", "w-bit", 2, 0);
            AddWriteButton(pnlWriteButtons, "w-byte", "w-byte", 96, 0);

            AddWriteButton(pnlWriteButtons, "w-short", "w-short", 2, 29);
            AddWriteButton(pnlWriteButtons, "w-ushort", "w-ushort", 96, 29);

            AddWriteButton(pnlWriteButtons, "w-int", "w-int", 2, 58);
            AddWriteButton(pnlWriteButtons, "w-uint", "w-uint", 96, 58);

            AddWriteButton(pnlWriteButtons, "w-long", "w-long", 2, 87);
            AddWriteButton(pnlWriteButtons, "w-ulong", "w-ulong", 96, 87);

            AddWriteButton(pnlWriteButtons, "w-float", "w-float", 2, 116);
            AddWriteButton(pnlWriteButtons, "w-double", "w-double", 96, 116);

            AddWriteButton(pnlWriteButtons, "w-hex", "w-hex", 2, 145);

            // Bordered String GroupBox (Write)
            GroupBox grpWriteString = new GroupBox
            {
                Text = "String",
                Location = new Point(0, 176),
                Size = new Size(192, 114)
            };

            Label lblWLen = new Label { Text = "length:", Location = new Point(6, 21), AutoSize = true };
            _txtWriteStrLength = new TextBox { Location = new Point(50, 18), Width = 40, Text = "10" };
            grpWriteString.Controls.Add(lblWLen);
            grpWriteString.Controls.Add(_txtWriteStrLength);
            AddWriteButton(grpWriteString, "w-string", "w-string", 96, 16);

            AddWriteButton(grpWriteString, "w-string 2ch", "w-string-2char", 6, 48);
            AddWriteButton(grpWriteString, "w-string 2ch swap", "w-string-swap", 96, 48);

            Label lblWEnc = new Label { Text = "Encoding:", Location = new Point(6, 85), AutoSize = true };
            _cmbWriteEncoding = new ComboBox
            {
                Location = new Point(68, 82),
                Width = 116,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbWriteEncoding.Items.AddRange(new object[] { "ASCII", "UTF8", "Unicode BE" });
            _cmbWriteEncoding.SelectedIndex = 0;
            grpWriteString.Controls.Add(lblWEnc);
            grpWriteString.Controls.Add(_cmbWriteEncoding);

            pnlWriteButtons.Controls.Add(grpWriteString);

            pnlUpperWrite.Resize += (s, e) =>
            {
                int rightX = pnlUpperWrite.ClientSize.Width - pnlWriteButtons.Width - 2;
                if (rightX < 180)
                {
                    rightX = 180;
                }
                pnlWriteButtons.Left = rightX;

                int availW = rightX - _txtWriteValue.Left - 6;
                if (availW > 80)
                {
                    _txtWriteValue.Width = availW;
                }

                int statsW = rightX - pnlStats.Left - 4;
                if (statsW > 140)
                {
                    pnlStats.Width = statsW;
                }
            };

            pnlUpperWrite.Controls.Add(lblWAddr);
            pnlUpperWrite.Controls.Add(_txtWriteAddress);
            pnlUpperWrite.Controls.Add(_lblWriteSlave);
            pnlUpperWrite.Controls.Add(_txtWriteSlaveId);
            pnlUpperWrite.Controls.Add(lblWVal);
            pnlUpperWrite.Controls.Add(_txtWriteValue);
            pnlUpperWrite.Controls.Add(pnlStats);
            pnlUpperWrite.Controls.Add(pnlWriteButtons);

            // Bottom Timer Write Bar (Dock Bottom inside GroupBox so it never clips)
            Panel pnlBottomWrite = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 34
            };

            _chkTimerWrite = new CheckBox { Text = "Timer Write", Location = new Point(2, 7), AutoSize = true };
            _txtTimerWriteMs = new TextBox { Location = new Point(92, 5), Width = 48, Text = "1000" };
            Label lblWriteHint = new Label { Text = "ms   (array: 10,20,30)", Location = new Point(146, 8), AutoSize = true, ForeColor = Color.DimGray };
            _chkTimerWrite.CheckedChanged += ChkTimerWrite_CheckedChanged;

            pnlBottomWrite.Controls.Add(_chkTimerWrite);
            pnlBottomWrite.Controls.Add(_txtTimerWriteMs);
            pnlBottomWrite.Controls.Add(lblWriteHint);

            // Add Fill panel first, then Bottom panel so DockStyle.Bottom takes bottom space cleanly
            _grpWrite.Controls.Add(pnlUpperWrite);
            _grpWrite.Controls.Add(pnlBottomWrite);
        }

        private void AddWriteButton(Control parent, string text, string methodKey, int x, int y)
        {
            Button btn = new Button
            {
                Text = text,
                Tag = methodKey,
                Location = new Point(x, y),
                Size = new Size(88, 28),
                FlatStyle = FlatStyle.System
            };
            btn.Click += async (s, e) =>
            {
                _lastWriteMethod = methodKey;
                await ExecuteWriteOperationAsync(methodKey, showSuccessDialog: true);
            };
            parent.Controls.Add(btn);
        }

        #region Read Execution Logic (Sync & Async, Single & Multiple)

        private async Task ExecuteReadOperationAsync(string methodKey)
        {
            if (_plcClient == null)
            {
                AppendReadLog("Error", "PLC client is not initialized.");
                return;
            }

            string address = _txtReadAddress.Text.Trim();
            if (string.IsNullOrEmpty(address))
            {
                AppendReadLog("Error", "Address cannot be empty.");
                return;
            }

            ushort quantity = 1;
            ushort parsedQty;
            if (ushort.TryParse(_txtReadQuantity.Text.Trim(), out parsedQty) && parsedQty > 0)
            {
                quantity = parsedQty;
            }

            byte? slaveOverride = ParseOptionalSlaveId(_txtReadSlaveId.Text);
            bool useAsync = _radModeAsync.Checked;
            Encoding encoding = GetSelectedEncoding(_cmbReadEncoding);
            StringDataFormat stringDataFormat = StringDataFormat.OneRegisterIs1Character;
            if (methodKey == "r-string-2char")
            {
                stringDataFormat = StringDataFormat.OneRegisterIs2CharacterNonSwap;
            }
            else if (methodKey == "r-string-swap")
            {
                stringDataFormat = StringDataFormat.OneRegisterIs2CharacterSwap;
            }

            Stopwatch sw = Stopwatch.StartNew();

            try
            {
                if (methodKey == "r-bit")
                {
                    if (quantity == 1)
                    {
                        PlcResult<bool> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadBoolAsync(address, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadBool(address, slaveOverride);
                        }
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<bool[]> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadBoolAsync(address, quantity, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadBool(address, quantity, slaveOverride);
                        }
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-byte")
                {
                    PlcResult<byte[]> res;
                    if (useAsync)
                    {
                        res = await _plcClient.ReadBytesAsync(address, quantity, slaveOverride);
                    }
                    else
                    {
                        res = _plcClient.ReadBytes(address, quantity, slaveOverride);
                    }
                    sw.Stop();
                    LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                }
                else if (methodKey == "r-short")
                {
                    if (quantity == 1)
                    {
                        PlcResult<short> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadInt16Async(address, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadInt16(address, slaveOverride);
                        }
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<short[]> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadInt16Async(address, quantity, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadInt16(address, quantity, slaveOverride);
                        }
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-ushort")
                {
                    if (quantity == 1)
                    {
                        PlcResult<ushort> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadUInt16Async(address, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadUInt16(address, slaveOverride);
                        }
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<ushort[]> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadUInt16Async(address, quantity, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadUInt16(address, quantity, slaveOverride);
                        }
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-int")
                {
                    if (quantity == 1)
                    {
                        PlcResult<int> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadInt32Async(address, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadInt32(address, slaveOverride);
                        }
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<int[]> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadInt32Async(address, quantity, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadInt32(address, quantity, slaveOverride);
                        }
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-uint")
                {
                    if (quantity == 1)
                    {
                        PlcResult<uint> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadUInt32Async(address, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadUInt32(address, slaveOverride);
                        }
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<uint[]> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadUInt32Async(address, quantity, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadUInt32(address, quantity, slaveOverride);
                        }
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-long")
                {
                    if (quantity == 1)
                    {
                        PlcResult<long> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadInt64Async(address, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadInt64(address, slaveOverride);
                        }
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<long[]> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadInt64Async(address, quantity, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadInt64(address, quantity, slaveOverride);
                        }
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-ulong")
                {
                    if (quantity == 1)
                    {
                        PlcResult<ulong> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadUInt64Async(address, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadUInt64(address, slaveOverride);
                        }
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<ulong[]> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadUInt64Async(address, quantity, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadUInt64(address, quantity, slaveOverride);
                        }
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-float")
                {
                    if (quantity == 1)
                    {
                        PlcResult<float> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadFloatAsync(address, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadFloat(address, slaveOverride);
                        }
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<float[]> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadFloatAsync(address, quantity, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadFloat(address, quantity, slaveOverride);
                        }
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-double")
                {
                    if (quantity == 1)
                    {
                        PlcResult<double> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadDoubleAsync(address, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadDouble(address, slaveOverride);
                        }
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<double[]> res;
                        if (useAsync)
                        {
                            res = await _plcClient.ReadDoubleAsync(address, quantity, slaveOverride);
                        }
                        else
                        {
                            res = _plcClient.ReadDouble(address, quantity, slaveOverride);
                        }
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-string" ||
                         methodKey == "r-string-2char" ||
                         methodKey == "r-string-swap")
                {
                    ushort strLen = 10;
                    ushort parsedLen;
                    if (ushort.TryParse(_txtReadStrLength.Text.Trim(), out parsedLen) && parsedLen > 0)
                    {
                        strLen = parsedLen;
                    }

                    PlcResult<string> res;
                    if (useAsync)
                    {
                        res = await _plcClient.ReadStringAsync(address, strLen, stringDataFormat, slaveOverride, encoding);
                    }
                    else
                    {
                        res = _plcClient.ReadString(address, strLen, stringDataFormat, slaveOverride, encoding);
                    }
                    sw.Stop();
                    LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                AppendReadLog(address, "Exception: " + ex.Message);
            }
        }

        private void LogSingleResult<T>(string address, PlcResult<T> res, double elapsedMs)
        {
            if (res.IsSuccess)
            {
                string formatted = FormatValue(res.Data);
                AppendReadLog(address, formatted + "   (" + elapsedMs.ToString("F1") + " ms)");
            }
            else
            {
                AppendReadLog(address, "[FAIL] " + res.ErrorMessage + " (Code: " + res.ErrorCode + ")");
            }
        }

        private void LogArrayResult<T>(string address, PlcResult<T[]> res, double elapsedMs)
        {
            if (res.IsSuccess && res.Data != null)
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("[");
                for (int i = 0; i < res.Data.Length; i++)
                {
                    if (i > 0)
                    {
                        sb.Append(", ");
                    }
                    sb.Append(FormatValue(res.Data[i]));
                }
                sb.Append("]   (");
                sb.Append(elapsedMs.ToString("F1"));
                sb.Append(" ms)");
                AppendReadLog(address, sb.ToString());
            }
            else
            {
                AppendReadLog(address, "[FAIL] " + res.ErrorMessage + " (Code: " + res.ErrorCode + ")");
            }
        }

        private string FormatValue<T>(T value)
        {
            if (value == null)
            {
                return "null";
            }

            if (_radFormatHex.Checked)
            {
                if (value is byte b) return "0x" + b.ToString("X2");
                if (value is short s) return "0x" + s.ToString("X4");
                if (value is ushort us) return "0x" + us.ToString("X4");
                if (value is int i) return "0x" + i.ToString("X8");
                if (value is uint ui) return "0x" + ui.ToString("X8");
                if (value is long l) return "0x" + l.ToString("X16");
                if (value is ulong ul) return "0x" + ul.ToString("X16");
            }
            else if (_radFormatBit.Checked)
            {
                if (value is byte b) return Convert.ToString(b, 2).PadLeft(8, '0');
                if (value is short s) return Convert.ToString(s, 2).PadLeft(16, '0');
                if (value is ushort us) return Convert.ToString(us, 2).PadLeft(16, '0');
                if (value is int i) return Convert.ToString(i, 2).PadLeft(32, '0');
            }

            return value.ToString() ?? string.Empty;
        }

        private void AppendReadLog(string address, string content)
        {
            if (_chkMaskDuplicates.Checked)
            {
                if (string.Equals(_lastReadLine, content, StringComparison.Ordinal))
                {
                    return;
                }
                _lastReadLine = content;
            }

            string timeStr = DateTime.Now.ToString("HH:mm:ss.fff");
            string line = "[" + timeStr + "] [" + address + "] " + content + Environment.NewLine;

            if (_txtReadResult.TextLength > 32000)
            {
                _txtReadResult.Clear();
            }
            _txtReadResult.AppendText(line);
        }

        #endregion

        #region Write Execution Logic (Sync & Async, Single & Multiple)

        private async Task ExecuteWriteOperationAsync(string methodKey, bool showSuccessDialog)
        {
            if (_plcClient == null)
            {
                MessageBox.Show("PLC client is not connected.", "NWPLC Write", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string address = _txtWriteAddress.Text.Trim();
            string rawValue = _txtWriteValue.Text.Trim();
            if (string.IsNullOrEmpty(address))
            {
                MessageBox.Show("Write address cannot be empty.", "NWPLC Write", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            byte? slaveOverride = ParseOptionalSlaveId(_txtWriteSlaveId.Text);
            bool useAsync = _radModeAsync.Checked;
            Encoding encoding = GetSelectedEncoding(_cmbWriteEncoding);

            Stopwatch sw = Stopwatch.StartNew();
            PlcResult result = PlcResult.Fail("Unknown write operation.");

            try
            {
                string[] tokens = SplitValueTokens(rawValue);

                if (methodKey == "w-bit")
                {
                    if (tokens.Length <= 1)
                    {
                        bool val = ParseBoolToken(rawValue);
                        if (useAsync)
                        {
                            result = await _plcClient.WriteBoolAsync(address, val, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteBool(address, val, slaveOverride);
                        }
                    }
                    else
                    {
                        bool[] vals = new bool[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = ParseBoolToken(tokens[i]);
                        }
                        if (useAsync)
                        {
                            result = await _plcClient.WriteBoolAsync(address, vals, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteBool(address, vals, slaveOverride);
                        }
                    }
                }
                else if (methodKey == "w-byte")
                {
                    byte[] vals = new byte[tokens.Length];
                    for (int i = 0; i < tokens.Length; i++)
                    {
                        vals[i] = byte.Parse(tokens[i], CultureInfo.InvariantCulture);
                    }
                    if (useAsync)
                    {
                        result = await _plcClient.WriteBytesAsync(address, vals, slaveOverride);
                    }
                    else
                    {
                        result = _plcClient.WriteBytes(address, vals, slaveOverride);
                    }
                }
                else if (methodKey == "w-short")
                {
                    if (tokens.Length <= 1)
                    {
                        short val = short.Parse(rawValue, CultureInfo.InvariantCulture);
                        if (useAsync)
                        {
                            result = await _plcClient.WriteInt16Async(address, val, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteInt16(address, val, slaveOverride);
                        }
                    }
                    else
                    {
                        short[] vals = new short[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = short.Parse(tokens[i], CultureInfo.InvariantCulture);
                        }
                        if (useAsync)
                        {
                            result = await _plcClient.WriteInt16Async(address, vals, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteInt16(address, vals, slaveOverride);
                        }
                    }
                }
                else if (methodKey == "w-ushort")
                {
                    if (tokens.Length <= 1)
                    {
                        ushort val = ushort.Parse(rawValue, CultureInfo.InvariantCulture);
                        if (useAsync)
                        {
                            result = await _plcClient.WriteUInt16Async(address, val, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteUInt16(address, val, slaveOverride);
                        }
                    }
                    else
                    {
                        ushort[] vals = new ushort[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = ushort.Parse(tokens[i], CultureInfo.InvariantCulture);
                        }
                        if (useAsync)
                        {
                            result = await _plcClient.WriteUInt16Async(address, vals, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteUInt16(address, vals, slaveOverride);
                        }
                    }
                }
                else if (methodKey == "w-int")
                {
                    if (tokens.Length <= 1)
                    {
                        int val = int.Parse(rawValue, CultureInfo.InvariantCulture);
                        if (useAsync)
                        {
                            result = await _plcClient.WriteInt32Async(address, val, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteInt32(address, val, slaveOverride);
                        }
                    }
                    else
                    {
                        int[] vals = new int[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = int.Parse(tokens[i], CultureInfo.InvariantCulture);
                        }
                        if (useAsync)
                        {
                            result = await _plcClient.WriteInt32Async(address, vals, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteInt32(address, vals, slaveOverride);
                        }
                    }
                }
                else if (methodKey == "w-uint")
                {
                    if (tokens.Length <= 1)
                    {
                        uint val = uint.Parse(rawValue, CultureInfo.InvariantCulture);
                        if (useAsync)
                        {
                            result = await _plcClient.WriteUInt32Async(address, val, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteUInt32(address, val, slaveOverride);
                        }
                    }
                    else
                    {
                        uint[] vals = new uint[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = uint.Parse(tokens[i], CultureInfo.InvariantCulture);
                        }
                        if (useAsync)
                        {
                            result = await _plcClient.WriteUInt32Async(address, vals, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteUInt32(address, vals, slaveOverride);
                        }
                    }
                }
                else if (methodKey == "w-long")
                {
                    if (tokens.Length <= 1)
                    {
                        long val = long.Parse(rawValue, CultureInfo.InvariantCulture);
                        if (useAsync)
                        {
                            result = await _plcClient.WriteInt64Async(address, val, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteInt64(address, val, slaveOverride);
                        }
                    }
                    else
                    {
                        long[] vals = new long[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = long.Parse(tokens[i], CultureInfo.InvariantCulture);
                        }
                        if (useAsync)
                        {
                            result = await _plcClient.WriteInt64Async(address, vals, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteInt64(address, vals, slaveOverride);
                        }
                    }
                }
                else if (methodKey == "w-ulong")
                {
                    if (tokens.Length <= 1)
                    {
                        ulong val = ulong.Parse(rawValue, CultureInfo.InvariantCulture);
                        if (useAsync)
                        {
                            result = await _plcClient.WriteUInt64Async(address, val, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteUInt64(address, val, slaveOverride);
                        }
                    }
                    else
                    {
                        ulong[] vals = new ulong[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = ulong.Parse(tokens[i], CultureInfo.InvariantCulture);
                        }
                        if (useAsync)
                        {
                            result = await _plcClient.WriteUInt64Async(address, vals, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteUInt64(address, vals, slaveOverride);
                        }
                    }
                }
                else if (methodKey == "w-float")
                {
                    if (tokens.Length <= 1)
                    {
                        float val = float.Parse(rawValue, CultureInfo.InvariantCulture);
                        if (useAsync)
                        {
                            result = await _plcClient.WriteFloatAsync(address, val, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteFloat(address, val, slaveOverride);
                        }
                    }
                    else
                    {
                        float[] vals = new float[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = float.Parse(tokens[i], CultureInfo.InvariantCulture);
                        }
                        if (useAsync)
                        {
                            result = await _plcClient.WriteFloatAsync(address, vals, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteFloat(address, vals, slaveOverride);
                        }
                    }
                }
                else if (methodKey == "w-double")
                {
                    if (tokens.Length <= 1)
                    {
                        double val = double.Parse(rawValue, CultureInfo.InvariantCulture);
                        if (useAsync)
                        {
                            result = await _plcClient.WriteDoubleAsync(address, val, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteDouble(address, val, slaveOverride);
                        }
                    }
                    else
                    {
                        double[] vals = new double[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = double.Parse(tokens[i], CultureInfo.InvariantCulture);
                        }
                        if (useAsync)
                        {
                            result = await _plcClient.WriteDoubleAsync(address, vals, slaveOverride);
                        }
                        else
                        {
                            result = _plcClient.WriteDouble(address, vals, slaveOverride);
                        }
                    }
                }
                else if (methodKey == "w-hex")
                {
                    byte[] hexBytes = ParseHexString(rawValue);
                    if (useAsync)
                    {
                        result = await _plcClient.WriteBytesAsync(address, hexBytes, slaveOverride);
                    }
                    else
                    {
                        result = _plcClient.WriteBytes(address, hexBytes, slaveOverride);
                    }
                }
                else if (methodKey == "w-string" || methodKey == "w-string-2char" || methodKey == "w-string-swap")
                {
                    StringDataFormat fmt = StringDataFormat.OneRegisterIs1Character;
                    if (methodKey == "w-string-2char")
                    {
                        fmt = StringDataFormat.OneRegisterIs2CharacterNonSwap;
                    }
                    else if (methodKey == "w-string-swap")
                    {
                        fmt = StringDataFormat.OneRegisterIs2CharacterSwap;
                    }

                    ushort charLen = (ushort)Math.Max(1, rawValue.Length);
                    ushort parsedWriteLen;
                    if (ushort.TryParse((_txtWriteStrLength.Text ?? string.Empty).Trim(), out parsedWriteLen) && parsedWriteLen > 0)
                    {
                        charLen = parsedWriteLen;
                    }
                    if (useAsync)
                    {
                        result = await _plcClient.WriteStringAsync(address, rawValue, characterLength: charLen, dataFormat: fmt, slaveId: slaveOverride, encoding: encoding);
                    }
                    else
                    {
                        result = _plcClient.WriteString(address, rawValue, characterLength: charLen, dataFormat: fmt, slaveId: slaveOverride, encoding: encoding);
                    }
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                MessageBox.Show("Invalid input or write error: " + ex.Message, "NWPLC Write Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            sw.Stop();
            UpdateWriteStatistics(sw.Elapsed.TotalMilliseconds);

            if (result.IsSuccess)
            {
                AppendReadLog(address, "[WRITE OK] Value='" + rawValue + "' (" + sw.Elapsed.TotalMilliseconds.ToString("F1") + " ms)");
            }
            else
            {
                AppendReadLog(address, "[WRITE FAIL] " + result.ErrorMessage);
                if (showSuccessDialog)
                {
                    MessageBox.Show("Write Failed: " + result.ErrorMessage, "NWPLC Write Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void UpdateWriteStatistics(double elapsedMs)
        {
            _writeTotalTicks++;
            _writeTotalMs += elapsedMs;
            if (elapsedMs > _writeMaxMs)
            {
                _writeMaxMs = elapsedMs;
            }
            if (elapsedMs < _writeMinMs)
            {
                _writeMinMs = elapsedMs;
            }
            double ave = _writeTotalMs / _writeTotalTicks;

            _lblTimeCost.Text = "Time-Cost:   " + elapsedMs.ToString("F1") + " ms";
            _lblMaxTime.Text = "Max:  " + _writeMaxMs.ToString("F1") + " ms";
            _lblMinTime.Text = "Min:  " + _writeMinMs.ToString("F1") + " ms";
            _lblAveTime.Text = "Ave:  " + ave.ToString("F1") + " ms";
            _lblTickCount.Text = "Tick: " + _writeTotalTicks;
        }

        #endregion

        #region Timers & Helpers

        private void ChkTimerRead_CheckedChanged(object? sender, EventArgs e)
        {
            if (_chkTimerRead.Checked)
            {
                int ms = 1000;
                int parsed;
                if (int.TryParse(_txtTimerReadMs.Text.Trim(), out parsed) && parsed >= 20)
                {
                    ms = parsed;
                }
                _timerRead.Interval = ms;
                _readTickCount = 0;
                _timerRead.Start();
            }
            else
            {
                _timerRead.Stop();
            }
        }

        private async void TimerRead_Tick(object? sender, EventArgs e)
        {
            _readTickCount++;
            _lblReadFreq.Text = "ms  Freq: " + _readTickCount;
            await ExecuteReadOperationAsync(_lastReadMethod);
        }

        private void ChkTimerWrite_CheckedChanged(object? sender, EventArgs e)
        {
            if (_chkTimerWrite.Checked)
            {
                int ms = 1000;
                int parsed;
                if (int.TryParse(_txtTimerWriteMs.Text.Trim(), out parsed) && parsed >= 50)
                {
                    ms = parsed;
                }
                _timerWrite.Interval = ms;
                _timerWrite.Start();
            }
            else
            {
                _timerWrite.Stop();
            }
        }

        private async void TimerWrite_Tick(object? sender, EventArgs e)
        {
            await ExecuteWriteOperationAsync(_lastWriteMethod, showSuccessDialog: false);
        }

        private void BtnFind_Click(object? sender, EventArgs e)
        {
            string query = _txtSearch.Text.Trim();
            if (string.IsNullOrEmpty(query))
            {
                return;
            }
            int idx = _txtReadResult.Text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                _txtReadResult.Focus();
                _txtReadResult.Select(idx, query.Length);
                _txtReadResult.ScrollToCaret();
            }
        }

        private static byte? ParseOptionalSlaveId(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }
            byte val;
            if (byte.TryParse(text.Trim(), out val))
            {
                return val;
            }
            return null;
        }

        private static Encoding GetSelectedEncoding(ComboBox cmb)
        {
            string sel = cmb.SelectedItem?.ToString() ?? "ASCII";
            if (string.Equals(sel, "UTF8", StringComparison.OrdinalIgnoreCase))
            {
                return Encoding.UTF8;
            }
            if (string.Equals(sel, "Unicode BE", StringComparison.OrdinalIgnoreCase))
            {
                return Encoding.BigEndianUnicode;
            }
            return Encoding.ASCII;
        }

        private static string[] SplitValueTokens(string raw)
        {
            string clean = raw.Trim();
            if (clean.StartsWith("[") && clean.EndsWith("]") && clean.Length >= 2)
            {
                clean = clean.Substring(1, clean.Length - 2).Trim();
            }

            // Support shorthand [val*count] e.g. 1*10
            if (clean.Contains("*") && !clean.Contains(","))
            {
                string[] multParts = clean.Split('*');
                if (multParts.Length == 2)
                {
                    int repeatCount;
                    if (int.TryParse(multParts[1].Trim(), out repeatCount) && repeatCount > 0 && repeatCount <= 1000)
                    {
                        string[] repeated = new string[repeatCount];
                        string itemVal = multParts[0].Trim();
                        for (int i = 0; i < repeatCount; i++)
                        {
                            repeated[i] = itemVal;
                        }
                        return repeated;
                    }
                }
            }

            if (clean.Contains(","))
            {
                string[] parts = clean.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    parts[i] = parts[i].Trim();
                }
                return parts;
            }

            return new string[] { clean };
        }

        private static bool ParseBoolToken(string token)
        {
            string clean = token.Trim();
            if (string.Equals(clean, "1", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(clean, "true", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(clean, "on", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return false;
        }

        private static byte[] ParseHexString(string hex)
        {
            string clean = hex.Replace(" ", "").Replace("-", "").Replace("0x", "").Replace("0X", "").Trim();
            if (clean.Length % 2 != 0)
            {
                clean = "0" + clean;
            }
            byte[] bytes = new byte[clean.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                bytes[i] = Convert.ToByte(clean.Substring(i * 2, 2), 16);
            }
            return bytes;
        }

        #endregion
    }
}
