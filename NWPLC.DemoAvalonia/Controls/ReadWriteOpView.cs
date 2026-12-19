using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace NWPLC.DemoAvalonia.Controls
{
    /// <summary>
    /// Reusable Read and Write test panel for Avalonia mirroring NWPLC.Demo's UserControlReadWriteOp.
    /// Operates polymorphically on any <see cref="IPlcClient"/> implementation.
    /// </summary>
    public class ReadWriteOpView : UserControl
    {
        private IPlcClient? _plcClient;

        // Read Controls
        private TextBox _txtReadAddress = null!;
        private TextBox _txtReadQuantity = null!;
        private TextBlock _lblReadSlave = null!;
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
        private TextBlock _lblReadFreq = null!;
        private CheckBox _chkMaskDuplicates = null!;
        private TextBox _txtSearch = null!;
        private DispatcherTimer _timerRead = null!;
        private int _readTickCount = 0;
        private string _lastReadLine = string.Empty;
        private string _lastReadMethod = "r-short";

        // Write Controls
        private TextBox _txtWriteAddress = null!;
        private TextBlock _lblWriteSlave = null!;
        private TextBox _txtWriteSlaveId = null!;
        private TextBox _txtWriteValue = null!;
        private TextBox _txtWriteStrLength = null!;
        private ComboBox _cmbWriteEncoding = null!;
        private TextBlock _lblTimeCost = null!;
        private TextBlock _lblMaxTime = null!;
        private TextBlock _lblMinTime = null!;
        private TextBlock _lblAveTime = null!;
        private TextBlock _lblTickCount = null!;
        private CheckBox _chkTimerWrite = null!;
        private TextBox _txtTimerWriteMs = null!;
        private DispatcherTimer _timerWrite = null!;
        private string _lastWriteMethod = "w-short";

        // Write Timing Statistics
        private long _writeTotalTicks = 0;
        private double _writeTotalMs = 0;
        private double _writeMaxMs = 0;
        private double _writeMinMs = double.MaxValue;

        public ReadWriteOpView()
        {
            InitializeLayout();
        }

        public void ConfigureProtocolDefaults(string defaultReadAddress, string defaultWriteAddress, bool supportsSlaveOverride)
        {
            _txtReadAddress.Text = defaultReadAddress;
            _txtWriteAddress.Text = defaultWriteAddress;
            _lblReadSlave.IsVisible = supportsSlaveOverride;
            _txtReadSlaveId.IsVisible = supportsSlaveOverride;
            _lblWriteSlave.IsVisible = supportsSlaveOverride;
            _txtWriteSlaveId.IsVisible = supportsSlaveOverride;
        }

        public void SetPlcClient(IPlcClient? client, string defaultAddress = "")
        {
            _plcClient = client;
            if (!string.IsNullOrEmpty(defaultAddress))
            {
                _txtReadAddress.Text = defaultAddress;
                _txtWriteAddress.Text = defaultAddress;
            }
        }

        public void StopTimers()
        {
            if (_timerRead != null)
            {
                _timerRead.Stop();
            }
            if (_chkTimerRead != null)
            {
                _chkTimerRead.IsChecked = false;
            }
            if (_timerWrite != null)
            {
                _timerWrite.Stop();
            }
            if (_chkTimerWrite != null)
            {
                _chkTimerWrite.IsChecked = false;
            }
        }

        private void InitializeLayout()
        {
            Background = new SolidColorBrush(Color.FromRgb(245, 246, 250));

            Grid rootGrid = new Grid
            {
                Margin = new Thickness(4)
            };
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition(60, GridUnitType.Star));
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition(40, GridUnitType.Star));

            Border readCard = BuildReadGroupBox();
            readCard.Margin = new Thickness(0, 0, 3, 0);
            Border writeCard = BuildWriteGroupBox();
            writeCard.Margin = new Thickness(3, 0, 0, 0);

            Grid.SetColumn(readCard, 0);
            Grid.SetColumn(writeCard, 1);
            rootGrid.Children.Add(readCard);
            rootGrid.Children.Add(writeCard);

            Content = rootGrid;

            _timerRead = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
            _timerRead.Tick += TimerRead_Tick;

            _timerWrite = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
            _timerWrite.Tick += TimerWrite_Tick;
        }

        private Border BuildReadGroupBox()
        {
            Border card = CreateGroupBorder("Single / Multiple Data Read Test", out Grid body);

            body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            body.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Star));
            body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            // Row 0: Address / Qty / Slave
            StackPanel topRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Margin = new Thickness(0, 0, 0, 6)
            };

            topRow.Children.Add(MakeLabel("address:"));
            _txtReadAddress = MakeInput("4x1", 150);
            topRow.Children.Add(_txtReadAddress);

            topRow.Children.Add(MakeLabel("qty:"));
            _txtReadQuantity = MakeInput("1", 46);
            topRow.Children.Add(_txtReadQuantity);

            _lblReadSlave = MakeLabel("slave:");
            _txtReadSlaveId = MakeInput("", 42);
            topRow.Children.Add(_lblReadSlave);
            topRow.Children.Add(_txtReadSlaveId);

            Grid.SetRow(topRow, 0);
            body.Children.Add(topRow);

            // Row 1: Left options | Middle result box | Right read buttons
            Grid middleGrid = new Grid();
            middleGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            middleGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            middleGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

            // Left Options
            StackPanel leftOpts = new StackPanel { Spacing = 4, Width = 64 };
            leftOpts.Children.Add(new TextBlock { Text = "result:", FontSize = 12 });

            string fmtGroup = "fmt_" + Guid.NewGuid().ToString("N");
            _radFormatDec = new RadioButton { Content = "Dec", GroupName = fmtGroup, IsChecked = true, FontSize = 11.5, MinHeight = 20 };
            _radFormatHex = new RadioButton { Content = "Hex", GroupName = fmtGroup, FontSize = 11.5, MinHeight = 20 };
            _radFormatBit = new RadioButton { Content = "Bit", GroupName = fmtGroup, FontSize = 11.5, MinHeight = 20 };

            string modeGroup = "mode_" + Guid.NewGuid().ToString("N");
            _radModeSync = new RadioButton { Content = "Sync", GroupName = modeGroup, FontSize = 11.5, MinHeight = 20, Margin = new Thickness(0, 8, 0, 0) };
            _radModeAsync = new RadioButton { Content = "Async", GroupName = modeGroup, IsChecked = true, FontSize = 11.5, MinHeight = 20 };

            Button btnClear = new Button
            {
                Content = "Clear",
                Width = 58,
                Height = 26,
                Margin = new Thickness(0, 8, 0, 0),
                FontSize = 11.5,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(2)
            };
            btnClear.Click += (s, e) =>
            {
                _txtReadResult.Text = string.Empty;
                _lastReadLine = string.Empty;
            };

            leftOpts.Children.Add(_radFormatDec);
            leftOpts.Children.Add(_radFormatHex);
            leftOpts.Children.Add(_radFormatBit);
            leftOpts.Children.Add(_radModeSync);
            leftOpts.Children.Add(_radModeAsync);
            leftOpts.Children.Add(btnClear);

            // Result TextBox
            _txtReadResult = new TextBox
            {
                AcceptsReturn = true,
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily("Consolas, Courier New, monospace"),
                FontSize = 12,
                Background = Brushes.White,
                VerticalContentAlignment = VerticalAlignment.Top,
                Margin = new Thickness(6, 0, 6, 0)
            };

            // Right Read Buttons
            StackPanel rightBtns = new StackPanel { Spacing = 4, Width = 228 };
            rightBtns.Children.Add(MakeButtonRow(MakeReadButton("Read Bit", "r-bit"), MakeReadButton("r-byte", "r-byte")));
            rightBtns.Children.Add(MakeButtonRow(MakeReadButton("r-short", "r-short"), MakeReadButton("r-ushort", "r-ushort")));
            rightBtns.Children.Add(MakeButtonRow(MakeReadButton("r-int", "r-int"), MakeReadButton("r-uint", "r-uint")));
            rightBtns.Children.Add(MakeButtonRow(MakeReadButton("r-long", "r-long"), MakeReadButton("r-ulong", "r-ulong")));
            rightBtns.Children.Add(MakeButtonRow(MakeReadButton("r-float", "r-float"), MakeReadButton("r-double", "r-double")));

            // Bordered String Section (Read)
            StackPanel readStringContent = new StackPanel { Spacing = 4 };
            readStringContent.Children.Add(new TextBlock
            {
                Text = "String",
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(60, 75, 100))
            });

            StackPanel strLenRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            strLenRow.Children.Add(MakeLabel("length:"));
            _txtReadStrLength = MakeInput("10", 46);
            strLenRow.Children.Add(_txtReadStrLength);
            strLenRow.Children.Add(MakeReadButton("r-string", "r-string", 112));
            readStringContent.Children.Add(strLenRow);

            readStringContent.Children.Add(MakeButtonRow(
                MakeReadButton("r-string 2ch", "r-string-2char", 105),
                MakeReadButton("r-string 2ch swap", "r-string-swap", 105)));

            StackPanel encRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 2, 0, 0) };
            encRow.Children.Add(MakeLabel("Encoding:"));
            _cmbReadEncoding = new ComboBox
            {
                Width = 144,
                FontSize = 11.5,
                ItemsSource = new[] { "ASCII", "UTF8", "Unicode" },
                SelectedIndex = 0
            };
            encRow.Children.Add(_cmbReadEncoding);
            readStringContent.Children.Add(encRow);

            Border readStringBorder = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(180, 188, 200)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5),
                Margin = new Thickness(0, 2, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(250, 251, 253)),
                Child = readStringContent
            };
            rightBtns.Children.Add(readStringBorder);

            Grid.SetColumn(leftOpts, 0);
            Grid.SetColumn(_txtReadResult, 1);
            Grid.SetColumn(rightBtns, 2);
            middleGrid.Children.Add(leftOpts);
            middleGrid.Children.Add(_txtReadResult);
            middleGrid.Children.Add(rightBtns);

            Grid.SetRow(middleGrid, 1);
            body.Children.Add(middleGrid);

            // Row 2: Bottom Timer Read Bar
            StackPanel bottomBar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Margin = new Thickness(0, 6, 0, 0)
            };

            _chkTimerRead = new CheckBox { Content = "Timer Read", FontSize = 11.5 };
            _chkTimerRead.IsCheckedChanged += ChkTimerRead_IsCheckedChanged;
            _txtTimerReadMs = MakeInput("1000", 56);
            _lblReadFreq = MakeLabel("ms  Freq: 0");
            _chkMaskDuplicates = new CheckBox { Content = "Mask duplicates?", FontSize = 11.5 };
            _txtSearch = MakeInput("", 90);
            Button btnFind = new Button
            {
                Content = "find",
                Width = 48,
                Height = 26,
                FontSize = 11.5,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(2)
            };
            btnFind.Click += BtnFind_Click;

            bottomBar.Children.Add(_chkTimerRead);
            bottomBar.Children.Add(_txtTimerReadMs);
            bottomBar.Children.Add(_lblReadFreq);
            bottomBar.Children.Add(_chkMaskDuplicates);
            bottomBar.Children.Add(_txtSearch);
            bottomBar.Children.Add(btnFind);

            Grid.SetRow(bottomBar, 2);
            body.Children.Add(bottomBar);

            return card;
        }

        private Border BuildWriteGroupBox()
        {
            Border card = CreateGroupBorder("Single / Multiple Data Write Test", out Grid body);

            body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            body.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Star));
            body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            // Row 0: Address / Slave
            StackPanel topRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Margin = new Thickness(0, 0, 0, 6)
            };
            topRow.Children.Add(MakeLabel("Address:"));
            _txtWriteAddress = MakeInput("4x1", 120);
            topRow.Children.Add(_txtWriteAddress);

            _lblWriteSlave = MakeLabel("slave:");
            _txtWriteSlaveId = MakeInput("", 42);
            topRow.Children.Add(_lblWriteSlave);
            topRow.Children.Add(_txtWriteSlaveId);

            Grid.SetRow(topRow, 0);
            body.Children.Add(topRow);

            // Row 1: Left Value + Stats | Right Write Buttons
            Grid middleGrid = new Grid();
            middleGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            middleGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

            StackPanel leftCol = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 8, 0) };
            leftCol.Children.Add(new TextBlock { Text = "Value:", FontSize = 12 });
            _txtWriteValue = new TextBox
            {
                Text = "False",
                AcceptsReturn = true,
                Height = 76,
                FontFamily = new FontFamily("Consolas, Courier New, monospace"),
                FontSize = 12,
                Background = Brushes.White,
                VerticalContentAlignment = VerticalAlignment.Top
            };
            leftCol.Children.Add(_txtWriteValue);

            leftCol.Children.Add(new TextBlock
            {
                Text = "Note: Value string supports single or array\nif bool: true, false, 0, 1\nif array: [1,2,3] or 10,20,30",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(90, 90, 90)),
                TextWrapping = TextWrapping.Wrap
            });

            _lblTimeCost = new TextBlock { Text = "Time-Cost:  - ms", FontSize = 11.5, Foreground = Brushes.DimGray };
            _lblMaxTime = new TextBlock { Text = "Max: - ms", FontSize = 11.5, Foreground = Brushes.DimGray, Width = 100 };
            _lblMinTime = new TextBlock { Text = "Min: - ms", FontSize = 11.5, Foreground = Brushes.DimGray };
            _lblAveTime = new TextBlock { Text = "Ave: - ms", FontSize = 11.5, Foreground = Brushes.DimGray, Width = 100 };
            _lblTickCount = new TextBlock { Text = "Tick: -", FontSize = 11.5, Foreground = Brushes.DimGray };

            StackPanel rowMaxMin = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            rowMaxMin.Children.Add(_lblMaxTime);
            rowMaxMin.Children.Add(_lblMinTime);

            StackPanel rowAveTick = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            rowAveTick.Children.Add(_lblAveTime);
            rowAveTick.Children.Add(_lblTickCount);

            leftCol.Children.Add(_lblTimeCost);
            leftCol.Children.Add(rowMaxMin);
            leftCol.Children.Add(rowAveTick);

            StackPanel rightBtns = new StackPanel { Spacing = 4, Width = 228 };
            rightBtns.Children.Add(MakeButtonRow(MakeWriteButton("Write Bit", "w-bit"), MakeWriteButton("w-byte", "w-byte")));
            rightBtns.Children.Add(MakeButtonRow(MakeWriteButton("w-short", "w-short"), MakeWriteButton("w-ushort", "w-ushort")));
            rightBtns.Children.Add(MakeButtonRow(MakeWriteButton("w-int", "w-int"), MakeWriteButton("w-uint", "w-uint")));
            rightBtns.Children.Add(MakeButtonRow(MakeWriteButton("w-long", "w-long"), MakeWriteButton("w-ulong", "w-ulong")));
            rightBtns.Children.Add(MakeButtonRow(MakeWriteButton("w-float", "w-float"), MakeWriteButton("w-double", "w-double")));
            rightBtns.Children.Add(MakeWriteButton("w-hex", "w-hex", 110));

            // Bordered String Section (Write)
            StackPanel writeStringContent = new StackPanel { Spacing = 4 };
            writeStringContent.Children.Add(new TextBlock
            {
                Text = "String",
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(60, 75, 100))
            });

            StackPanel writeStrLenRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            writeStrLenRow.Children.Add(MakeLabel("length:"));
            _txtWriteStrLength = MakeInput("10", 46);
            writeStrLenRow.Children.Add(_txtWriteStrLength);
            writeStrLenRow.Children.Add(MakeWriteButton("w-string", "w-string", 112));
            writeStringContent.Children.Add(writeStrLenRow);

            writeStringContent.Children.Add(MakeButtonRow(
                MakeWriteButton("w-string 2ch", "w-string-2char", 105),
                MakeWriteButton("w-string 2ch swap", "w-string-swap", 105)));

            StackPanel encRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 2, 0, 0) };
            encRow.Children.Add(MakeLabel("Encoding:"));
            _cmbWriteEncoding = new ComboBox
            {
                Width = 144,
                FontSize = 11.5,
                ItemsSource = new[] { "ASCII", "UTF8", "Unicode" },
                SelectedIndex = 0
            };
            encRow.Children.Add(_cmbWriteEncoding);
            writeStringContent.Children.Add(encRow);

            Border writeStringBorder = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(180, 188, 200)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5),
                Margin = new Thickness(0, 2, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(250, 251, 253)),
                Child = writeStringContent
            };
            rightBtns.Children.Add(writeStringBorder);

            Grid.SetColumn(leftCol, 0);
            Grid.SetColumn(rightBtns, 1);
            middleGrid.Children.Add(leftCol);
            middleGrid.Children.Add(rightBtns);

            Grid.SetRow(middleGrid, 1);
            body.Children.Add(middleGrid);

            // Row 2: Bottom Timer Write Bar
            StackPanel bottomBar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Margin = new Thickness(0, 6, 0, 0)
            };

            _chkTimerWrite = new CheckBox { Content = "Timer Write", FontSize = 11.5 };
            _chkTimerWrite.IsCheckedChanged += ChkTimerWrite_IsCheckedChanged;
            _txtTimerWriteMs = MakeInput("1000", 56);
            TextBlock lblHint = new TextBlock
            {
                Text = "ms   (array: 10,20,30)",
                FontSize = 11.5,
                Foreground = Brushes.DimGray,
                VerticalAlignment = VerticalAlignment.Center
            };

            bottomBar.Children.Add(_chkTimerWrite);
            bottomBar.Children.Add(_txtTimerWriteMs);
            bottomBar.Children.Add(lblHint);

            Grid.SetRow(bottomBar, 2);
            body.Children.Add(bottomBar);

            return card;
        }

        private Button MakeReadButton(string text, string methodKey, double width = 110)
        {
            Button btn = new Button
            {
                Content = text,
                Width = width,
                Height = 27,
                FontSize = 11.5,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(2)
            };
            btn.Click += async (s, e) =>
            {
                _lastReadMethod = methodKey;
                await ExecuteReadOperationAsync(methodKey);
            };
            return btn;
        }

        private Button MakeWriteButton(string text, string methodKey, double width = 110)
        {
            Button btn = new Button
            {
                Content = text,
                Width = width,
                Height = 27,
                FontSize = 11.5,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(2)
            };
            btn.Click += async (s, e) =>
            {
                _lastWriteMethod = methodKey;
                await ExecuteWriteOperationAsync(methodKey, showSuccessDialog: true);
            };
            return btn;
        }

        private static StackPanel MakeButtonRow(Button left, Button right)
        {
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            row.Children.Add(left);
            row.Children.Add(right);
            return row;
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

        private static TextBox MakeInput(string text, double width)
        {
            return new TextBox
            {
                Text = text,
                Width = width,
                Height = 26,
                MinHeight = 26,
                FontSize = 12,
                Padding = new Thickness(5, 3, 5, 3),
                VerticalContentAlignment = VerticalAlignment.Center
            };
        }

        private static Border CreateGroupBorder(string title, out Grid bodyGrid)
        {
            Border outer = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(Color.FromRgb(248, 249, 252)),
                Padding = new Thickness(8, 6, 8, 8)
            };

            DockPanel dock = new DockPanel();
            TextBlock header = new TextBlock
            {
                Text = title,
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(46, 77, 123)),
                Margin = new Thickness(0, 0, 0, 6)
            };
            DockPanel.SetDock(header, Dock.Top);
            dock.Children.Add(header);

            bodyGrid = new Grid();
            dock.Children.Add(bodyGrid);
            outer.Child = dock;
            return outer;
        }

        #region Read Execution Logic

        private async Task ExecuteReadOperationAsync(string methodKey)
        {
            if (_plcClient == null)
            {
                AppendReadLog("Error", "PLC client is not initialized.");
                return;
            }

            string address = (_txtReadAddress.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(address))
            {
                AppendReadLog("Error", "Address cannot be empty.");
                return;
            }

            ushort quantity = 1;
            ushort parsedQty;
            if (ushort.TryParse((_txtReadQuantity.Text ?? string.Empty).Trim(), out parsedQty) && parsedQty > 0)
            {
                quantity = parsedQty;
            }

            byte? slaveOverride = ParseOptionalSlaveId(_txtReadSlaveId.Text ?? string.Empty);
            bool useAsync = _radModeAsync.IsChecked == true;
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
                        PlcResult<bool> res = useAsync
                            ? await _plcClient.ReadBoolAsync(address, slaveOverride)
                            : _plcClient.ReadBool(address, slaveOverride);
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<bool[]> res = useAsync
                            ? await _plcClient.ReadBoolAsync(address, quantity, slaveOverride)
                            : _plcClient.ReadBool(address, quantity, slaveOverride);
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-byte")
                {
                    PlcResult<byte[]> res = useAsync
                        ? await _plcClient.ReadBytesAsync(address, quantity, slaveOverride)
                        : _plcClient.ReadBytes(address, quantity, slaveOverride);
                    sw.Stop();
                    LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                }
                else if (methodKey == "r-short")
                {
                    if (quantity == 1)
                    {
                        PlcResult<short> res = useAsync
                            ? await _plcClient.ReadInt16Async(address, slaveOverride)
                            : _plcClient.ReadInt16(address, slaveOverride);
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<short[]> res = useAsync
                            ? await _plcClient.ReadInt16Async(address, quantity, slaveOverride)
                            : _plcClient.ReadInt16(address, quantity, slaveOverride);
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-ushort")
                {
                    if (quantity == 1)
                    {
                        PlcResult<ushort> res = useAsync
                            ? await _plcClient.ReadUInt16Async(address, slaveOverride)
                            : _plcClient.ReadUInt16(address, slaveOverride);
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<ushort[]> res = useAsync
                            ? await _plcClient.ReadUInt16Async(address, quantity, slaveOverride)
                            : _plcClient.ReadUInt16(address, quantity, slaveOverride);
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-int")
                {
                    if (quantity == 1)
                    {
                        PlcResult<int> res = useAsync
                            ? await _plcClient.ReadInt32Async(address, slaveOverride)
                            : _plcClient.ReadInt32(address, slaveOverride);
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<int[]> res = useAsync
                            ? await _plcClient.ReadInt32Async(address, quantity, slaveOverride)
                            : _plcClient.ReadInt32(address, quantity, slaveOverride);
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-uint")
                {
                    if (quantity == 1)
                    {
                        PlcResult<uint> res = useAsync
                            ? await _plcClient.ReadUInt32Async(address, slaveOverride)
                            : _plcClient.ReadUInt32(address, slaveOverride);
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<uint[]> res = useAsync
                            ? await _plcClient.ReadUInt32Async(address, quantity, slaveOverride)
                            : _plcClient.ReadUInt32(address, quantity, slaveOverride);
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-long")
                {
                    if (quantity == 1)
                    {
                        PlcResult<long> res = useAsync
                            ? await _plcClient.ReadInt64Async(address, slaveOverride)
                            : _plcClient.ReadInt64(address, slaveOverride);
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<long[]> res = useAsync
                            ? await _plcClient.ReadInt64Async(address, quantity, slaveOverride)
                            : _plcClient.ReadInt64(address, quantity, slaveOverride);
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-ulong")
                {
                    if (quantity == 1)
                    {
                        PlcResult<ulong> res = useAsync
                            ? await _plcClient.ReadUInt64Async(address, slaveOverride)
                            : _plcClient.ReadUInt64(address, slaveOverride);
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<ulong[]> res = useAsync
                            ? await _plcClient.ReadUInt64Async(address, quantity, slaveOverride)
                            : _plcClient.ReadUInt64(address, quantity, slaveOverride);
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-float")
                {
                    if (quantity == 1)
                    {
                        PlcResult<float> res = useAsync
                            ? await _plcClient.ReadFloatAsync(address, slaveOverride)
                            : _plcClient.ReadFloat(address, slaveOverride);
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<float[]> res = useAsync
                            ? await _plcClient.ReadFloatAsync(address, quantity, slaveOverride)
                            : _plcClient.ReadFloat(address, quantity, slaveOverride);
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-double")
                {
                    if (quantity == 1)
                    {
                        PlcResult<double> res = useAsync
                            ? await _plcClient.ReadDoubleAsync(address, slaveOverride)
                            : _plcClient.ReadDouble(address, slaveOverride);
                        sw.Stop();
                        LogSingleResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        PlcResult<double[]> res = useAsync
                            ? await _plcClient.ReadDoubleAsync(address, quantity, slaveOverride)
                            : _plcClient.ReadDouble(address, quantity, slaveOverride);
                        sw.Stop();
                        LogArrayResult(address, res, sw.Elapsed.TotalMilliseconds);
                    }
                }
                else if (methodKey == "r-string" || methodKey == "r-string-2char" || methodKey == "r-string-swap")
                {
                    ushort strLen = 10;
                    ushort parsedLen;
                    if (ushort.TryParse((_txtReadStrLength.Text ?? string.Empty).Trim(), out parsedLen) && parsedLen > 0)
                    {
                        strLen = parsedLen;
                    }

                    PlcResult<string> res = useAsync
                        ? await _plcClient.ReadStringAsync(address, strLen, stringDataFormat, slaveOverride, encoding)
                        : _plcClient.ReadString(address, strLen, stringDataFormat, slaveOverride, encoding);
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

        private string FormatValue(object? val)
        {
            if (val == null)
            {
                return "null";
            }

            if (_radFormatHex.IsChecked == true)
            {
                if (val is byte b) return "0x" + b.ToString("X2");
                if (val is short s) return "0x" + ((ushort)s).ToString("X4");
                if (val is ushort u) return "0x" + u.ToString("X4");
                if (val is int i) return "0x" + i.ToString("X8");
                if (val is uint ui) return "0x" + ui.ToString("X8");
                if (val is long l) return "0x" + l.ToString("X16");
                if (val is ulong ul) return "0x" + ul.ToString("X16");
            }
            else if (_radFormatBit.IsChecked == true)
            {
                if (val is byte b) return Convert.ToString(b, 2).PadLeft(8, '0');
                if (val is short s) return Convert.ToString((ushort)s, 2).PadLeft(16, '0');
                if (val is ushort u) return Convert.ToString(u, 2).PadLeft(16, '0');
                if (val is int i) return Convert.ToString(i, 2).PadLeft(32, '0');
            }

            return val.ToString() ?? string.Empty;
        }

        private void AppendReadLog(string address, string content)
        {
            if (_chkMaskDuplicates.IsChecked == true)
            {
                if (string.Equals(_lastReadLine, content, StringComparison.Ordinal))
                {
                    return;
                }
                _lastReadLine = content;
            }

            string timeStr = DateTime.Now.ToString("HH:mm:ss.fff");
            string line = "[" + timeStr + "] [" + address + "] " + content + Environment.NewLine;

            string current = _txtReadResult.Text ?? string.Empty;
            if (current.Length > 32000)
            {
                current = string.Empty;
            }

            _txtReadResult.Text = current + line;
            _txtReadResult.CaretIndex = _txtReadResult.Text.Length;
        }

        #endregion

        #region Write Execution Logic

        private async Task ExecuteWriteOperationAsync(string methodKey, bool showSuccessDialog)
        {
            if (_plcClient == null)
            {
                await DialogHelper.ShowMessageAsync(this, "NWPLC Write", "PLC client is not connected.", isError: true);
                return;
            }

            string address = (_txtWriteAddress.Text ?? string.Empty).Trim();
            string rawValue = (_txtWriteValue.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(address))
            {
                await DialogHelper.ShowMessageAsync(this, "NWPLC Write", "Write address cannot be empty.", isError: true);
                return;
            }

            byte? slaveOverride = ParseOptionalSlaveId(_txtWriteSlaveId.Text ?? string.Empty);
            bool useAsync = _radModeAsync.IsChecked == true;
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
                        result = useAsync
                            ? await _plcClient.WriteBoolAsync(address, val, slaveOverride)
                            : _plcClient.WriteBool(address, val, slaveOverride);
                    }
                    else
                    {
                        bool[] vals = new bool[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = ParseBoolToken(tokens[i]);
                        }
                        result = useAsync
                            ? await _plcClient.WriteBoolAsync(address, vals, slaveOverride)
                            : _plcClient.WriteBool(address, vals, slaveOverride);
                    }
                }
                else if (methodKey == "w-byte")
                {
                    byte[] vals = new byte[tokens.Length];
                    for (int i = 0; i < tokens.Length; i++)
                    {
                        vals[i] = byte.Parse(tokens[i], CultureInfo.InvariantCulture);
                    }
                    result = useAsync
                        ? await _plcClient.WriteBytesAsync(address, vals, slaveOverride)
                        : _plcClient.WriteBytes(address, vals, slaveOverride);
                }
                else if (methodKey == "w-short")
                {
                    if (tokens.Length <= 1)
                    {
                        short val = short.Parse(rawValue, CultureInfo.InvariantCulture);
                        result = useAsync
                            ? await _plcClient.WriteInt16Async(address, val, slaveOverride)
                            : _plcClient.WriteInt16(address, val, slaveOverride);
                    }
                    else
                    {
                        short[] vals = new short[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = short.Parse(tokens[i], CultureInfo.InvariantCulture);
                        }
                        result = useAsync
                            ? await _plcClient.WriteInt16Async(address, vals, slaveOverride)
                            : _plcClient.WriteInt16(address, vals, slaveOverride);
                    }
                }
                else if (methodKey == "w-ushort")
                {
                    if (tokens.Length <= 1)
                    {
                        ushort val = ushort.Parse(rawValue, CultureInfo.InvariantCulture);
                        result = useAsync
                            ? await _plcClient.WriteUInt16Async(address, val, slaveOverride)
                            : _plcClient.WriteUInt16(address, val, slaveOverride);
                    }
                    else
                    {
                        ushort[] vals = new ushort[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = ushort.Parse(tokens[i], CultureInfo.InvariantCulture);
                        }
                        result = useAsync
                            ? await _plcClient.WriteUInt16Async(address, vals, slaveOverride)
                            : _plcClient.WriteUInt16(address, vals, slaveOverride);
                    }
                }
                else if (methodKey == "w-int")
                {
                    if (tokens.Length <= 1)
                    {
                        int val = int.Parse(rawValue, CultureInfo.InvariantCulture);
                        result = useAsync
                            ? await _plcClient.WriteInt32Async(address, val, slaveOverride)
                            : _plcClient.WriteInt32(address, val, slaveOverride);
                    }
                    else
                    {
                        int[] vals = new int[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = int.Parse(tokens[i], CultureInfo.InvariantCulture);
                        }
                        result = useAsync
                            ? await _plcClient.WriteInt32Async(address, vals, slaveOverride)
                            : _plcClient.WriteInt32(address, vals, slaveOverride);
                    }
                }
                else if (methodKey == "w-uint")
                {
                    if (tokens.Length <= 1)
                    {
                        uint val = uint.Parse(rawValue, CultureInfo.InvariantCulture);
                        result = useAsync
                            ? await _plcClient.WriteUInt32Async(address, val, slaveOverride)
                            : _plcClient.WriteUInt32(address, val, slaveOverride);
                    }
                    else
                    {
                        uint[] vals = new uint[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = uint.Parse(tokens[i], CultureInfo.InvariantCulture);
                        }
                        result = useAsync
                            ? await _plcClient.WriteUInt32Async(address, vals, slaveOverride)
                            : _plcClient.WriteUInt32(address, vals, slaveOverride);
                    }
                }
                else if (methodKey == "w-long")
                {
                    if (tokens.Length <= 1)
                    {
                        long val = long.Parse(rawValue, CultureInfo.InvariantCulture);
                        result = useAsync
                            ? await _plcClient.WriteInt64Async(address, val, slaveOverride)
                            : _plcClient.WriteInt64(address, val, slaveOverride);
                    }
                    else
                    {
                        long[] vals = new long[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = long.Parse(tokens[i], CultureInfo.InvariantCulture);
                        }
                        result = useAsync
                            ? await _plcClient.WriteInt64Async(address, vals, slaveOverride)
                            : _plcClient.WriteInt64(address, vals, slaveOverride);
                    }
                }
                else if (methodKey == "w-ulong")
                {
                    if (tokens.Length <= 1)
                    {
                        ulong val = ulong.Parse(rawValue, CultureInfo.InvariantCulture);
                        result = useAsync
                            ? await _plcClient.WriteUInt64Async(address, val, slaveOverride)
                            : _plcClient.WriteUInt64(address, val, slaveOverride);
                    }
                    else
                    {
                        ulong[] vals = new ulong[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = ulong.Parse(tokens[i], CultureInfo.InvariantCulture);
                        }
                        result = useAsync
                            ? await _plcClient.WriteUInt64Async(address, vals, slaveOverride)
                            : _plcClient.WriteUInt64(address, vals, slaveOverride);
                    }
                }
                else if (methodKey == "w-float")
                {
                    if (tokens.Length <= 1)
                    {
                        float val = float.Parse(rawValue, CultureInfo.InvariantCulture);
                        result = useAsync
                            ? await _plcClient.WriteFloatAsync(address, val, slaveOverride)
                            : _plcClient.WriteFloat(address, val, slaveOverride);
                    }
                    else
                    {
                        float[] vals = new float[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = float.Parse(tokens[i], CultureInfo.InvariantCulture);
                        }
                        result = useAsync
                            ? await _plcClient.WriteFloatAsync(address, vals, slaveOverride)
                            : _plcClient.WriteFloat(address, vals, slaveOverride);
                    }
                }
                else if (methodKey == "w-double")
                {
                    if (tokens.Length <= 1)
                    {
                        double val = double.Parse(rawValue, CultureInfo.InvariantCulture);
                        result = useAsync
                            ? await _plcClient.WriteDoubleAsync(address, val, slaveOverride)
                            : _plcClient.WriteDouble(address, val, slaveOverride);
                    }
                    else
                    {
                        double[] vals = new double[tokens.Length];
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            vals[i] = double.Parse(tokens[i], CultureInfo.InvariantCulture);
                        }
                        result = useAsync
                            ? await _plcClient.WriteDoubleAsync(address, vals, slaveOverride)
                            : _plcClient.WriteDouble(address, vals, slaveOverride);
                    }
                }
                else if (methodKey == "w-hex")
                {
                    byte[] hexBytes = ParseHexString(rawValue);
                    result = useAsync
                        ? await _plcClient.WriteBytesAsync(address, hexBytes, slaveOverride)
                        : _plcClient.WriteBytes(address, hexBytes, slaveOverride);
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
                if (showSuccessDialog)
                {
                    await DialogHelper.ShowMessageAsync(this, "NWPLC Write Error", "Parse or Write Exception:\n" + ex.Message, isError: true);
                }
                return;
            }

            sw.Stop();
            double elapsed = sw.Elapsed.TotalMilliseconds;
            UpdateWriteStats(elapsed);

            if (result.IsSuccess)
            {
                if (showSuccessDialog)
                {
                    await DialogHelper.ShowMessageAsync(this, "NWPLC Write", "Write succeeded! (" + elapsed.ToString("F1") + " ms)");
                }
            }
            else
            {
                if (showSuccessDialog)
                {
                    await DialogHelper.ShowMessageAsync(this, "NWPLC Write Failed", "Write Failed:\n" + result.ErrorMessage + " (Code: " + result.ErrorCode + ")", isError: true);
                }
            }
        }

        private void UpdateWriteStats(double elapsedMs)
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
            double avg = _writeTotalMs / _writeTotalTicks;

            _lblTimeCost.Text = "Time-Cost:  " + elapsedMs.ToString("F1") + " ms";
            _lblMaxTime.Text = "Max: " + _writeMaxMs.ToString("F1") + " ms";
            _lblMinTime.Text = "Min: " + _writeMinMs.ToString("F1") + " ms";
            _lblAveTime.Text = "Ave: " + avg.ToString("F1") + " ms";
            _lblTickCount.Text = "Tick: " + _writeTotalTicks;
        }

        #endregion

        #region Timers & Helpers

        private void ChkTimerRead_IsCheckedChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (_chkTimerRead.IsChecked == true)
            {
                int ms = 1000;
                int parsed;
                if (int.TryParse((_txtTimerReadMs.Text ?? string.Empty).Trim(), out parsed) && parsed >= 50)
                {
                    ms = parsed;
                }
                _timerRead.Interval = TimeSpan.FromMilliseconds(ms);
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

        private void ChkTimerWrite_IsCheckedChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (_chkTimerWrite.IsChecked == true)
            {
                int ms = 1000;
                int parsed;
                if (int.TryParse((_txtTimerWriteMs.Text ?? string.Empty).Trim(), out parsed) && parsed >= 50)
                {
                    ms = parsed;
                }
                _timerWrite.Interval = TimeSpan.FromMilliseconds(ms);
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

        private void BtnFind_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            string term = (_txtSearch.Text ?? string.Empty).Trim();
            string text = _txtReadResult.Text ?? string.Empty;
            if (string.IsNullOrEmpty(term) || string.IsNullOrEmpty(text))
            {
                return;
            }

            int idx = text.IndexOf(term, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                _txtReadResult.Focus();
                _txtReadResult.SelectionStart = idx;
                _txtReadResult.SelectionEnd = idx + term.Length;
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

        private static Encoding GetSelectedEncoding(ComboBox combo)
        {
            string selected = combo.SelectedItem?.ToString() ?? "ASCII";
            if (selected == "UTF8")
            {
                return Encoding.UTF8;
            }
            if (selected == "Unicode")
            {
                return Encoding.Unicode;
            }
            return Encoding.ASCII;
        }

        private static string[] SplitValueTokens(string raw)
        {
            string clean = raw.Trim();
            if (clean.StartsWith("[") && clean.EndsWith("]"))
            {
                clean = clean.Substring(1, clean.Length - 2);
            }
            string[] parts = clean.Split(new[] { ',', ';', ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return parts;
        }

        private static bool ParseBoolToken(string token)
        {
            string t = token.Trim().ToLowerInvariant();
            if (t == "1" || t == "true" || t == "on")
            {
                return true;
            }
            return false;
        }

        private static byte[] ParseHexString(string raw)
        {
            string clean = raw.Replace("0x", "").Replace("0X", "").Replace("-", " ").Replace(",", " ");
            string[] parts = clean.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            List<byte> bytes = new List<byte>();
            foreach (string p in parts)
            {
                if (p.Length <= 2)
                {
                    bytes.Add(Convert.ToByte(p, 16));
                }
                else
                {
                    for (int i = 0; i + 1 < p.Length; i += 2)
                    {
                        bytes.Add(Convert.ToByte(p.Substring(i, 2), 16));
                    }
                }
            }
            return bytes.ToArray();
        }

        #endregion
    }
}
