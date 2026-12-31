using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NWPLC;
using NWPLC.PlcLib.Idec;
using NWPLC.PlcLibServer.Idec;
using Xunit;

namespace NWPLC.Tests
{
    public class IdecClientTests
    {
        [Fact]
        public void ClientDefaults_SeparateMaintenanceAsciiAndModbusTcp()
        {
            using (NWIdecFC6ATcp fc6a = new NWIdecFC6ATcp())
            using (NWIdecFC6ATcp fc6aCustom = new NWIdecFC6ATcp("127.0.0.1", 2101, 2, false))
            using (NWIdecMicroSmartTcp microSmart = new NWIdecMicroSmartTcp())
            using (NWIdecMicroTcp micro = new NWIdecMicroTcp())
            {
                Assert.Equal(2101, fc6a.Port);
                Assert.Equal(IdecPlcModel.FC6A, fc6a.Model);
                Assert.True(fc6a.AutoReconnect);
                Assert.Equal(EndianFormat.CDAB, fc6a.ByteOrder);

                Assert.Equal(2101, fc6aCustom.Port);
                Assert.Equal(2, fc6aCustom.SlaveId);
                Assert.False(fc6aCustom.AutoReconnect);
                Assert.Equal(IdecPlcModel.FC6A, fc6aCustom.Model);

                Assert.Equal(502, microSmart.Port);
                Assert.Equal(IdecPlcModel.MicroSmart, microSmart.Model);

                Assert.Equal(502, micro.Port);
                Assert.Equal(IdecPlcModel.Micro, micro.Model);
            }
        }

        [Fact]
        public void BuildReadWordFrame_UsesC33DeviceCodesAndHexAddressForD()
        {
            IdecAddress d100 = IdecAddress.Parse("D100");
            byte[] dFrame = IdecMaintenanceProtocol.BuildReadWordFrame(1, d100, 2);
            AssertFrameMatches(dFrame, "010RA006404");

            IdecAddress d0 = IdecAddress.Parse("D0");
            byte[] broadcastFrame = IdecMaintenanceProtocol.BuildReadWordFrame(0, d0, 1);
            AssertFrameMatches(broadcastFrame, "FF0RA000002");

            IdecAddress tp5 = IdecAddress.Parse("TP5");
            AssertFrameMatches(IdecMaintenanceProtocol.BuildReadWordFrame(1, tp5, 1), "010R_000501");

            IdecAddress tc5 = IdecAddress.Parse("TC5");
            AssertFrameMatches(IdecMaintenanceProtocol.BuildReadWordFrame(1, tc5, 2), "010R_000502");

            IdecAddress cp10 = IdecAddress.Parse("CP10");
            AssertFrameMatches(IdecMaintenanceProtocol.BuildReadWordFrame(1, cp10, 1), "010R`001001");

            IdecAddress cc10 = IdecAddress.Parse("CC10");
            AssertFrameMatches(IdecMaintenanceProtocol.BuildReadWordFrame(1, cc10, 2), "010R`001002");
        }

        [Fact]
        public void BuildWriteWordFrame_EncodesHexAddressAndWordValues()
        {
            IdecAddress d256 = IdecAddress.Parse("D256");
            byte[] frame = IdecMaintenanceProtocol.BuildWriteWordFrame(1, d256, new ushort[] { 0x1234, 0xABCD });
            AssertFrameMatches(frame, "010WA0100041234ABCD");

            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildWriteWordFrame(1, IdecAddress.Parse("TP5"), new ushort[] { 0x1234 }),
                "010WT0005021234");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildWriteWordFrame(1, IdecAddress.Parse("TC5"), new ushort[] { 0x1234 }),
                "010Wt0005021234");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildWriteWordFrame(1, IdecAddress.Parse("CP10"), new ushort[] { 0x1234 }),
                "010WC0010021234");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildWriteWordFrame(1, IdecAddress.Parse("CC10"), new ushort[] { 0x1234 }),
                "010Wc0010021234");
        }

        [Fact]
        public void BuildReadAndWriteBitFrames_UseC33CodesAndHexAddressForM()
        {
            // Single bit reads
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildReadBitFrame(1, IdecAddress.Parse("I0.3"), 1),
                "010RX000301");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildReadBitFrame(1, IdecAddress.Parse("I10"), 1),
                "010RX001001");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildReadBitFrame(1, IdecAddress.Parse("Q1.2"), 1),
                "010RY001201");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildReadBitFrame(1, IdecAddress.Parse("Q10"), 1),
                "010RY001001");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildReadBitFrame(1, IdecAddress.Parse("Q80"), 1),
                "010RY008001");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildReadBitFrame(1, IdecAddress.Parse("M100"), 1),
                "010Rl006401");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildReadBitFrame(1, IdecAddress.Parse("R12"), 1),
                "010RR001201");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildReadBitFrame(1, IdecAddress.Parse("T7"), 1),
                "010R_000701");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildReadBitFrame(1, IdecAddress.Parse("C3"), 1),
                "010R`000301");

            // Multi-bit packed reads
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildReadBitFrame(1, IdecAddress.Parse("M100"), 10),
                "010Rl006402");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildReadBitFrame(1, IdecAddress.Parse("I0.0"), 8),
                "010RX000001");

            // Single bit writes
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildWriteBitFrame(1, IdecAddress.Parse("M10"), true),
                "010Wa000A1");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildWriteBitFrame(1, IdecAddress.Parse("M80"), true),
                "010Wa00501");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildWriteBitFrame(1, IdecAddress.Parse("M255"), true),
                "010Wa00FF1");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildWriteBitFrame(1, IdecAddress.Parse("Q10"), true),
                "010Wy00101");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildWriteBitFrame(1, IdecAddress.Parse("Q80"), true),
                "010Wy00801");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildWriteBitFrame(1, IdecAddress.Parse("I10"), true),
                "010Wx00101");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildWriteBitFrame(1, IdecAddress.Parse("Q0.5"), false),
                "010Wy00050");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildWriteBitFrame(1, IdecAddress.Parse("T2"), true),
                "010WT0002011");
            AssertFrameMatches(
                IdecMaintenanceProtocol.BuildWriteBitFrame(1, IdecAddress.Parse("C4"), false),
                "010WC0004010");
        }

        [Theory]
        [InlineData("Q08")]
        [InlineData("Q09")]
        [InlineData("Q18")]
        [InlineData("I8")]
        [InlineData("I19")]
        [InlineData("M8")]
        [InlineData("M9")]
        [InlineData("M18")]
        public void IdecAddressParse_RejectsBitDigit8Or9ForIQM(string invalidAddress)
        {
            Assert.Throws<FormatException>(() => IdecAddress.Parse(invalidAddress));
        }

        [Fact]
        public void ParseResponses_ValidateAckNakAndBcc()
        {
            byte[] validWordAck = BuildAckFrame("01", "1234ABCD");
            PlcResult<ushort[]> wordOk = IdecMaintenanceProtocol.ParseReadWordResponse(validWordAck, validWordAck.Length, 2);
            Assert.True(wordOk.IsSuccess);
            Assert.Equal(new ushort[] { 0x1234, 0xABCD }, wordOk.Data);

            // Timer/Counter info reads return 10 hex chars per item: current(4 BE) + preset(4 BE) + flags(2).
            byte[] timerCounterInfoAck = BuildAckFrame("01", "00050010800123045600");
            PlcResult<ushort[]> tcOk = IdecMaintenanceProtocol.ParseReadWordResponse(
                timerCounterInfoAck, timerCounterInfoAck.Length, 2, IdecDeviceType.TimerCurrent);
            Assert.True(tcOk.IsSuccess);
            Assert.Equal(new ushort[] { 0x0005, 0x0123 }, tcOk.Data);

            PlcResult<ushort[]> tpOk = IdecMaintenanceProtocol.ParseReadWordResponse(
                timerCounterInfoAck, timerCounterInfoAck.Length, 2, IdecDeviceType.TimerPreset);
            Assert.True(tpOk.IsSuccess);
            Assert.Equal(new ushort[] { 0x0010, 0x0456 }, tpOk.Data);

            PlcResult<ushort[]> ccOk = IdecMaintenanceProtocol.ParseReadWordResponse(
                timerCounterInfoAck, timerCounterInfoAck.Length, 2, IdecDeviceType.CounterCurrent);
            Assert.True(ccOk.IsSuccess);
            Assert.Equal(new ushort[] { 0x0005, 0x0123 }, ccOk.Data);

            PlcResult<ushort[]> cpOk = IdecMaintenanceProtocol.ParseReadWordResponse(
                timerCounterInfoAck, timerCounterInfoAck.Length, 2, IdecDeviceType.CounterPreset);
            Assert.True(cpOk.IsSuccess);
            Assert.Equal(new ushort[] { 0x0010, 0x0456 }, cpOk.Data);

            byte[] badBccWordAck = BuildAckFrame("01", "1234ABCD");
            badBccWordAck[badBccWordAck.Length - 2] = (byte)'Z';
            PlcResult<ushort[]> wordBadBcc = IdecMaintenanceProtocol.ParseReadWordResponse(badBccWordAck, badBccWordAck.Length, 2);
            Assert.False(wordBadBcc.IsSuccess);
            Assert.Equal(PlcErrorCode.InvalidResponse, wordBadBcc.ErrorCode);

            byte[] validBitAck = BuildAckFrame("01", "1");
            PlcResult<bool> bitOk = IdecMaintenanceProtocol.ParseReadBitResponse(validBitAck, validBitAck.Length, IdecDeviceType.InternalRelay);
            Assert.True(bitOk.IsSuccess);
            Assert.True(bitOk.Data);

            // Packed byte response: only bit 0 represents the requested starting bit.
            byte[] packedBitFalseAck = BuildAckFrame("01", "02");
            PlcResult<bool> packedBitFalse = IdecMaintenanceProtocol.ParseReadBitResponse(packedBitFalseAck, packedBitFalseAck.Length, IdecDeviceType.Output);
            Assert.True(packedBitFalse.IsSuccess);
            Assert.False(packedBitFalse.Data);

            byte[] packedBitTrueAck = BuildAckFrame("01", "03");
            PlcResult<bool> packedBitTrue = IdecMaintenanceProtocol.ParseReadBitResponse(packedBitTrueAck, packedBitTrueAck.Length, IdecDeviceType.Output);
            Assert.True(packedBitTrue.IsSuccess);
            Assert.True(packedBitTrue.Data);

            byte[] validTimerInfoAck = BuildAckFrame("01", "0005001080");
            PlcResult<bool> timerBitOk = IdecMaintenanceProtocol.ParseReadBitResponse(validTimerInfoAck, validTimerInfoAck.Length, IdecDeviceType.TimerContact);
            Assert.True(timerBitOk.IsSuccess);
            Assert.True(timerBitOk.Data);

            byte[] validWriteAck = BuildAckFrame("01", string.Empty);
            PlcResult writeOk = IdecMaintenanceProtocol.ParseWriteResponse(validWriteAck, validWriteAck.Length);
            Assert.True(writeOk.IsSuccess);

            byte[] badBccWriteAck = BuildAckFrame("01", string.Empty);
            badBccWriteAck[badBccWriteAck.Length - 3] = (byte)'X';
            PlcResult writeBadBcc = IdecMaintenanceProtocol.ParseWriteResponse(badBccWriteAck, badBccWriteAck.Length);
            Assert.False(writeBadBcc.IsSuccess);
            Assert.Equal(PlcErrorCode.InvalidResponse, writeBadBcc.ErrorCode);

            byte[] nakFrame = BuildNakFrame("01", "06");
            PlcResult writeNak = IdecMaintenanceProtocol.ParseWriteResponse(nakFrame, nakFrame.Length);
            Assert.False(writeNak.IsSuccess);
            Assert.Equal(PlcErrorCode.ProtocolError, writeNak.ErrorCode);
            Assert.Contains("06", writeNak.ErrorMessage);

            byte[] statusErrorAck = BuildAckFrameWithStatus("01", '2', string.Empty);
            PlcResult writeStatusErr = IdecMaintenanceProtocol.ParseWriteResponse(statusErrorAck, statusErrorAck.Length);
            Assert.False(writeStatusErr.IsSuccess);
            Assert.Equal(PlcErrorCode.ProtocolError, writeStatusErr.ErrorCode);
        }

        [Fact]
        public async Task NWIdecMicroSmartTcp_UsesModbusTcp_EvenOnNon502Port()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;

            using (CancellationTokenSource cts = new CancellationTokenSource())
            {
                byte[]? capturedRequest = null;

                Task serverTask = Task.Run(async () =>
                {
                    try
                    {
                        using (TcpClient clientSocket = await listener.AcceptTcpClientAsync())
                        using (NetworkStream stream = clientSocket.GetStream())
                        {
                            byte[] buffer = new byte[256];
                            int read = await stream.ReadAsync(buffer, 0, buffer.Length, cts.Token);
                            if (read >= 12)
                            {
                                capturedRequest = new byte[read];
                                Array.Copy(buffer, 0, capturedRequest, 0, read);

                                byte[] resp = new byte[]
                                {
                                    buffer[0], buffer[1], 0x00, 0x00, 0x00, 0x05,
                                    buffer[6], 0x03, 0x02, 0x12, 0x34
                                };
                                await stream.WriteAsync(resp, 0, resp.Length, cts.Token);
                            }
                        }
                    }
                    catch
                    {
                    }
                });

                using (NWIdecMicroSmartTcp client = new NWIdecMicroSmartTcp("127.0.0.1", port))
                {
                    client.AutoReconnect = false;
                    PlcResult conn = await client.ConnectAsync();
                    Assert.True(conn.IsSuccess);

                    PlcResult<ushort[]> res = await client.ReadWordsAsync("D100", quantity: 1);
                    Assert.True(res.IsSuccess);
                    Assert.Equal(new ushort[] { 0x1234 }, res.Data);
                    Assert.NotNull(capturedRequest);
                    Assert.Equal((byte)0x03, capturedRequest![7]);
                    Assert.Equal((byte)0x00, capturedRequest[8]);
                    Assert.Equal((byte)0x64, capturedRequest[9]);
                }

                cts.Cancel();
                listener.Stop();
                await serverTask;
            }
        }

        [Fact]
        public async Task NWIdecFC6ATcp_ReadAndWriteWordsAndBits_ValidatesAckNakAndBcc()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;

            using (CancellationTokenSource cts = new CancellationTokenSource())
            {
                bool returnNakForWrite = false;
                bool corruptBccForWrite = false;
                ushort d100Value = 0x0042;
                bool m100Value = false;

                Task serverTask = Task.Run(async () =>
                {
                    try
                    {
                        using (TcpClient clientSocket = await listener.AcceptTcpClientAsync())
                        using (NetworkStream stream = clientSocket.GetStream())
                        {
                            byte[] buffer = new byte[512];
                            while (!cts.IsCancellationRequested)
                            {
                                int read = await stream.ReadAsync(buffer, 0, buffer.Length, cts.Token);
                                if (read <= 0)
                                {
                                    break;
                                }

                                string payload = Encoding.ASCII.GetString(buffer, 1, read - 4);
                                byte[] reply;

                                if (payload == "010RA006402")
                                {
                                    reply = BuildAckFrame("01", d100Value.ToString("X4", CultureInfo.InvariantCulture));
                                }
                                else if (payload.StartsWith("010WA006402", StringComparison.Ordinal))
                                {
                                    if (returnNakForWrite)
                                    {
                                        reply = BuildNakFrame("01", "04");
                                    }
                                    else if (corruptBccForWrite)
                                    {
                                        reply = BuildAckFrame("01", string.Empty);
                                        reply[reply.Length - 2] = (byte)'#';
                                    }
                                    else
                                    {
                                        d100Value = ushort.Parse(payload.Substring(11, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                                        reply = BuildAckFrame("01", string.Empty);
                                    }
                                }
                                else if (payload == "010Rl006401")
                                {
                                    if (m100Value)
                                    {
                                        reply = BuildAckFrame("01", "01");
                                    }
                                    else
                                    {
                                        reply = BuildAckFrame("01", "00");
                                    }
                                }
                                else if (payload.StartsWith("010Wa0064", StringComparison.Ordinal))
                                {
                                    if (returnNakForWrite)
                                    {
                                        reply = BuildNakFrame("01", "06");
                                    }
                                    else if (corruptBccForWrite)
                                    {
                                        reply = BuildAckFrame("01", string.Empty);
                                        reply[reply.Length - 3] = (byte)'#';
                                    }
                                    else
                                    {
                                        m100Value = payload[9] == '1';
                                        reply = BuildAckFrame("01", string.Empty);
                                    }
                                }
                                else
                                {
                                    reply = BuildNakFrame("01", "03");
                                }

                                await stream.WriteAsync(reply, 0, reply.Length, cts.Token);
                            }
                        }
                    }
                    catch
                    {
                    }
                });

                using (NWIdecFC6ATcp client = new NWIdecFC6ATcp("127.0.0.1", port))
                {
                    client.AutoReconnect = false;
                    PlcResult conn = await client.ConnectAsync();
                    Assert.True(conn.IsSuccess);

                    // Sync & async word read/write
                    PlcResult<ushort[]> initialRead = client.ReadWords("D100", quantity: 1);
                    Assert.True(initialRead.IsSuccess);
                    Assert.Equal((ushort)0x0042, initialRead.Data[0]);

                    PlcResult writeWordOk = await client.WriteWordsAsync("D100", new ushort[] { 0x0555 });
                    Assert.True(writeWordOk.IsSuccess);

                    PlcResult<ushort[]> readAfterWrite = await client.ReadWordsAsync("D100", quantity: 1);
                    Assert.True(readAfterWrite.IsSuccess);
                    Assert.Equal((ushort)0x0555, readAfterWrite.Data[0]);

                    // Sync & async bit read/write (including D100.2 bit-in-word)
                    PlcResult writeBitOk = client.WriteBool("M100", true);
                    Assert.True(writeBitOk.IsSuccess);
                    PlcResult<bool> bitRead = await client.ReadBoolAsync("M100");
                    Assert.True(bitRead.IsSuccess);
                    Assert.True(bitRead.Data);

                    PlcResult<bool> dBitRead = client.ReadBool("D100.2");
                    Assert.True(dBitRead.IsSuccess);
                    Assert.True(dBitRead.Data);

                    // Write validation: NAK must fail with ProtocolError
                    returnNakForWrite = true;
                    PlcResult nakWordWrite = client.WriteWords("D100", new ushort[] { 1 });
                    Assert.False(nakWordWrite.IsSuccess);
                    Assert.Equal(PlcErrorCode.ProtocolError, nakWordWrite.ErrorCode);

                    PlcResult nakBitWrite = await client.WriteBoolAsync("M100", false);
                    Assert.False(nakBitWrite.IsSuccess);
                    Assert.Equal(PlcErrorCode.ProtocolError, nakBitWrite.ErrorCode);

                    // Write validation: bad BCC must fail with InvalidResponse
                    returnNakForWrite = false;
                    corruptBccForWrite = true;
                    PlcResult badBccWordWrite = await client.WriteWordsAsync("D100", new ushort[] { 2 });
                    Assert.False(badBccWordWrite.IsSuccess);
                    Assert.Equal(PlcErrorCode.InvalidResponse, badBccWordWrite.ErrorCode);

                    PlcResult badBccBitWrite = client.WriteBool("M100", false);
                    Assert.False(badBccBitWrite.IsSuccess);
                    Assert.Equal(PlcErrorCode.InvalidResponse, badBccBitWrite.ErrorCode);
                }

                cts.Cancel();
                listener.Stop();
                await serverTask;
            }
        }

        [Fact]
        public void NWIdecFC6ATcp_LoopbackWithNWIdecTcpServer_ReadsAndWritesMAndIOAndLowD()
        {
            int port = GetFreeTcpPort();
            using (NWIdecTcpServer server = new NWIdecTcpServer("127.0.0.1", port))
            {
                PlcResult startRes = server.Start();
                Assert.True(startRes.IsSuccess);

                server.Devices.TryWriteWords(IdecServerArea.DataRegisterD, 5, new ushort[] { 1234 });
                server.Devices.TryWriteBits(IdecServerArea.InputX, 3, new bool[] { true });

                using (NWIdecFC6ATcp client = new NWIdecFC6ATcp("127.0.0.1", port))
                {
                    client.AutoReconnect = false;
                    PlcResult connRes = client.Connect();
                    Assert.True(connRes.IsSuccess);

                    // M100 uses hex '0064' with 'a'/'l', already supported as hex by NWIdecTcpServer.
                    PlcResult writeM = client.WriteBool("M100", true);
                    Assert.True(writeM.IsSuccess);
                    PlcResult<bool> readM = client.ReadBool("M100");
                    Assert.True(readM.IsSuccess);
                    Assert.True(readM.Data);

                    // I0.3 and Q0.5 use decimal D4 with 'x'/'y'.
                    PlcResult<bool> readI = client.ReadBool("I0.3");
                    Assert.True(readI.IsSuccess);
                    Assert.True(readI.Data);

                    PlcResult writeQ = client.WriteBool("Q0.5", true);
                    Assert.True(writeQ.IsSuccess);
                    PlcResult<bool> readQ = client.ReadBool("Q0.5");
                    Assert.True(readQ.IsSuccess);
                    Assert.True(readQ.Data);

                    // D5 = "0005" (identical in decimal and hex).
                    PlcResult<short> readD5 = client.ReadInt16("D5");
                    Assert.True(readD5.IsSuccess);
                    Assert.Equal((short)1234, readD5.Data);

                    // Multi-bit ReadBool across M7 -> M10 -> M11 boundary and Q77 -> Q80 boundary.
                    Assert.True(client.WriteBool("M10", true).IsSuccess);
                    PlcResult<bool[]> multiM = client.ReadBool("M7", quantity: 3);
                    Assert.True(multiM.IsSuccess);
                    Assert.Equal(new bool[] { false, true, false }, multiM.Data);

                    Assert.True(client.WriteBool("Q80", true).IsSuccess);
                    PlcResult<bool[]> multiQ = client.ReadBool("Q77", quantity: 2);
                    Assert.True(multiQ.IsSuccess);
                    Assert.Equal(new bool[] { false, true }, multiQ.Data);

                    // Timer/Counter info read via '_' and '`'.
                    server.Devices.TryWriteWords(IdecServerArea.TimerWordT, 5, new ushort[] { 0x0042 });
                    PlcResult<ushort[]> readTc = client.ReadWords("TC5", quantity: 1);
                    Assert.True(readTc.IsSuccess);
                    Assert.Equal(new ushort[] { 0x0042 }, readTc.Data);

                    server.Devices.TryWriteWords(IdecServerArea.CounterWordC, 3, new ushort[] { 0x0077 });
                    PlcResult<ushort[]> readCc = client.ReadWords("CC3", quantity: 1);
                    Assert.True(readCc.IsSuccess);
                    Assert.Equal(new ushort[] { 0x0077 }, readCc.Data);
                }

                server.Stop();
            }
        }

        private static void AssertFrameMatches(byte[] frame, string expectedPayload)
        {
            Assert.True(frame.Length >= 4);
            Assert.Equal(IdecMaintenanceProtocol.ENQ, frame[0]);
            Assert.Equal(IdecMaintenanceProtocol.CR, frame[frame.Length - 1]);

            string actualPayload = Encoding.ASCII.GetString(frame, 1, frame.Length - 4);
            Assert.Equal(expectedPayload, actualPayload);

            string expectedBcc = IdecMaintenanceProtocol.CalculateBcc(frame, 0, frame.Length - 3);
            string actualBcc = Encoding.ASCII.GetString(frame, frame.Length - 3, 2);
            Assert.Equal(expectedBcc, actualBcc);
        }

        private static byte[] BuildAckFrame(string station, string payload)
        {
            return BuildAckFrameWithStatus(station, '0', payload);
        }

        private static byte[] BuildAckFrameWithStatus(string station, char status, string payload)
        {
            string bodyText = new string((char)IdecMaintenanceProtocol.ACK, 1) + station + status + payload;
            return AppendBccAndCr(bodyText);
        }

        private static byte[] BuildNakFrame(string station, string errorCode)
        {
            string bodyText = new string((char)IdecMaintenanceProtocol.NAK, 1) + station + errorCode;
            return AppendBccAndCr(bodyText);
        }

        private static byte[] AppendBccAndCr(string bodyText)
        {
            byte[] body = Encoding.ASCII.GetBytes(bodyText);
            string bcc = IdecMaintenanceProtocol.CalculateBcc(body, 0, body.Length);
            byte[] bccBytes = Encoding.ASCII.GetBytes(bcc);

            byte[] frame = new byte[body.Length + 3];
            Array.Copy(body, 0, frame, 0, body.Length);
            frame[body.Length] = bccBytes[0];
            frame[body.Length + 1] = bccBytes[1];
            frame[frame.Length - 1] = IdecMaintenanceProtocol.CR;
            return frame;
        }

        private static int GetFreeTcpPort()
        {
            TcpListener probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }
    }
}
