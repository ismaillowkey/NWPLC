#:project ..\..\src\NWPLC.csproj

using System;
using NWPLC;

const string plcIp = "192.168.2.35";
const int plcPort = 502;

// Avoid Delta DVP special areas: M1000..M1999 (SM) and D1000..D1999 (SR, e.g. D1000=WDT, D1010=scan time).
const int dStart = 2000;
const int valueCount = 1001;
const int valuesPerBatch = 64;
const int dWordCount = valueCount * 4; // Four D words per 64-bit value (D2000..D6003).
const int dEnd = dStart + dWordCount - 1;
const int bitCount = 101;
const int relayCount = 1000; // M0..M999 (safe user relay area).
const int relayBatchSize = 256;

Console.WriteLine("============================================================");
Console.WriteLine(" Delta DVP Ethernet Full Test (NWDeltaDVPEthernet)");
Console.WriteLine($" Target     : {plcIp}:{plcPort}");
Console.WriteLine($" Bit M      : M0..M{relayCount - 1} (single and batches of {relayBatchSize}) + high bank M2000");
Console.WriteLine($" Output Y   : Y0..Y{Convert.ToString(bitCount - 1, 8)} ({bitCount} octal bool, single and batch)");
Console.WriteLine($" Register D : D{dStart}..D{dEnd} (single and {valueCount} values per type, {valuesPerBatch} per batch)");
Console.WriteLine(" Types      : Int16, UInt16, Int32, UInt32, Int64, UInt64, Float, Double");
Console.WriteLine(" Extra Word : D4096 (high bank), T0, C0 (UInt16), C200, C_32Bit200 (Int32)");
Console.WriteLine(" Extra Bit  : D0.5, S0, T_Bit0, C_Bit0");
Console.WriteLine(" Read-Only  : X0 (octal)");
Console.WriteLine("============================================================");
Console.WriteLine();
Console.WriteLine($"[WARNING] This test overwrites M0..M{relayCount - 1}, M2000, Y0..Y{Convert.ToString(bitCount - 1, 8)}, clears D{dStart}..D{dEnd} between types, and writes D0.5, D4096, S0, T0, T_Bit0, C0, C_Bit0, C200, and C_32Bit200.");
Console.WriteLine("Special ranges M1000..M1999 and D1000..D1999 are excluded.");
Console.WriteLine("Please make sure the PLC program is empty (or not driving the tested devices) before testing.");
Console.Write("Do you want to continue? (Y/N): ");

bool confirmed = false;
if (Console.IsInputRedirected)
{
    string? line = Console.ReadLine();
    if (line != null && line.Trim().Equals("Y", StringComparison.OrdinalIgnoreCase))
    {
        confirmed = true;
    }
}
else
{
    ConsoleKeyInfo keyInfo = Console.ReadKey(intercept: false);
    Console.WriteLine();
    if (keyInfo.Key == ConsoleKey.Y)
    {
        confirmed = true;
    }
}

if (!confirmed)
{
    Console.WriteLine("[CANCELLED] Test aborted by user. No data was written to the PLC.");
    return 0;
}

Console.WriteLine();

using NWDeltaDVPEthernet plc = new NWDeltaDVPEthernet(plcIp, plcPort);
plc.AutoReconnect = false;
plc.ConnectTimeout = 3000;
plc.ReceiveTimeout = 3000;

Console.WriteLine($"Connecting to {plc.IpAddress}:{plc.Port}...");
var connectResult = plc.Connect();
if (!connectResult.IsSuccess)
{
    WriteColoredLine($"[ERROR] Connect failed: {connectResult.ErrorMessage} (Code: {connectResult.ErrorCode})", ConsoleColor.Red);
    return 1;
}

WriteColoredLine("[OK] Connected.", ConsoleColor.Green);

Random random = new Random();

// --- Part 1: Relay M Bit Test (M0..M999 + high-bank M2000, avoids SM M1000..M1999) ---
Console.WriteLine();
Console.WriteLine($"[Relay M Test] Single M0 and batch M0..M{relayCount - 1}");
const bool singleBitValue = true;
bool singleMPassed = CheckWrite("WriteBool M0", plc.WriteBool("M0", singleBitValue))
    && CheckRead("ReadBool M0", plc.ReadBool("M0"), singleBitValue);

bool[] expectedRelays = new bool[relayCount];
for (int i = 0; i < relayCount; i++)
{
    expectedRelays[i] = random.Next(2) == 1;
}

bool batchMPassed = TestBatch("M", 0, expectedRelays, relayBatchSize, 1,
    (address, values) => plc.WriteBool(address, values),
    (address, count) => plc.ReadBool(address, quantity: count));

bool highMPassed = CheckWrite("WriteBool M2000", plc.WriteBool("M2000", true))
    && CheckRead("ReadBool M2000", plc.ReadBool("M2000"), true);

bool relayPassed = singleMPassed && batchMPassed && highMPassed;
PrintResult($"Relay M (single M0, M0..M{relayCount - 1}, M2000)", relayPassed);

// --- Part 2: Output Bit Y Test (octal single + batch) ---
Console.WriteLine();
string lastY = "Y" + Convert.ToString(bitCount - 1, 8);
Console.WriteLine($"[Output Bit Y Test] Single Y0 and batch Y0..{lastY}");
bool singleYPassed = CheckWrite("WriteBool Y0", plc.WriteBool("Y0", true))
    && CheckRead("ReadBool Y0", plc.ReadBool("Y0"), true);

bool[] expectedBits = new bool[bitCount];
for (int i = 0; i < bitCount; i++)
{
    expectedBits[i] = random.Next(2) == 1;
}

bool batchYPassed = false;
var yWriteRes = plc.WriteBool("Y0", expectedBits);
if (!yWriteRes.IsSuccess)
{
    WriteColoredLine($"[ERROR] WriteBool Y0..{lastY}: {yWriteRes.ErrorMessage}", ConsoleColor.Red);
}
else
{
    var yReadRes = plc.ReadBool("Y0", quantity: (ushort)bitCount);
    if (!yReadRes.IsSuccess)
    {
        WriteColoredLine($"[ERROR] ReadBool Y0..{lastY}: {yReadRes.ErrorMessage}", ConsoleColor.Red);
    }
    else if (yReadRes.Data == null || yReadRes.Data.Length != bitCount)
    {
        WriteColoredLine($"[ERROR] ReadBool Y0..{lastY}: expected {bitCount} bits, received {yReadRes.Data?.Length ?? 0}.", ConsoleColor.Red);
    }
    else
    {
        int yMismatches = 0;
        for (int i = 0; i < bitCount; i++)
        {
            if (yReadRes.Data[i] != expectedBits[i])
            {
                yMismatches = yMismatches + 1;
                if (yMismatches <= 10)
                {
                    string yAddr = "Y" + Convert.ToString(i, 8);
                    WriteColoredLine($"[MISMATCH] {yAddr}: wrote {expectedBits[i]}, read {yReadRes.Data[i]}", ConsoleColor.Red);
                }
            }
        }
        int midIdx = bitCount / 2;
        string midY = "Y" + Convert.ToString(midIdx, 8);
        Console.WriteLine($"Sample: Y0={yReadRes.Data[0]}, {midY}={yReadRes.Data[midIdx]}, {lastY}={yReadRes.Data[bitCount - 1]}");
        Console.WriteLine($"Y0..{lastY}: matched {bitCount - yMismatches}/{bitCount}, mismatched {yMismatches}");
        batchYPassed = yMismatches == 0;
    }
}

bool outputYPassed = singleYPassed && batchYPassed;
PrintResult($"Output Y (single Y0, Y0..{lastY})", outputYPassed);

// --- Part 3: Register D Tests (D2000..D6003, crosses D4095/D4096 split, avoids SR D1000..D1999) ---
var tests = new (string Name, Func<string, int, bool> Run)[]
{
    ("Int16", (device, startIndex) => TestRegisters<short>(device, startIndex, 1, -1234, () => (short)random.Next(short.MinValue, short.MaxValue + 1),
        (address, value) => plc.WriteInt16(address, value),
        address => plc.ReadInt16(address),
        (address, values) => plc.WriteInt16(address, values),
        (address, count) => plc.ReadInt16(address, quantity: count))),
    ("UInt16", (device, startIndex) => TestRegisters<ushort>(device, startIndex, 1, 60000, () => (ushort)random.Next(ushort.MaxValue + 1),
        (address, value) => plc.WriteUInt16(address, value),
        address => plc.ReadUInt16(address),
        (address, values) => plc.WriteUInt16(address, values),
        (address, count) => plc.ReadUInt16(address, quantity: count))),
    ("Int32", (device, startIndex) => TestRegisters<int>(device, startIndex, 2, -123456789, () => (int)random.NextInt64(int.MinValue, (long)int.MaxValue + 1),
        (address, value) => plc.WriteInt32(address, value),
        address => plc.ReadInt32(address),
        (address, values) => plc.WriteInt32(address, values),
        (address, count) => plc.ReadInt32(address, quantity: count))),
    ("UInt32", (device, startIndex) => TestRegisters<uint>(device, startIndex, 2, 3456789012U, () => (uint)random.NextInt64(0, (long)uint.MaxValue + 1),
        (address, value) => plc.WriteUInt32(address, value),
        address => plc.ReadUInt32(address),
        (address, values) => plc.WriteUInt32(address, values),
        (address, count) => plc.ReadUInt32(address, quantity: count))),
    ("Int64", (device, startIndex) => TestRegisters<long>(device, startIndex, 4, -1234567890123456789L, () => random.NextInt64(long.MinValue, long.MaxValue),
        (address, value) => plc.WriteInt64(address, value),
        address => plc.ReadInt64(address),
        (address, values) => plc.WriteInt64(address, values),
        (address, count) => plc.ReadInt64(address, quantity: count))),
    ("UInt64", (device, startIndex) => TestRegisters<ulong>(device, startIndex, 4, 12345678901234567890UL, () => ((ulong)random.NextInt64() << 1) | (uint)random.Next(2),
        (address, value) => plc.WriteUInt64(address, value),
        address => plc.ReadUInt64(address),
        (address, values) => plc.WriteUInt64(address, values),
        (address, count) => plc.ReadUInt64(address, quantity: count))),
    ("Float", (device, startIndex) => TestRegisters<float>(device, startIndex, 2, -123.75f, () => (random.NextSingle() - 0.5f) * 100000f,
        (address, value) => plc.WriteFloat(address, value),
        address => plc.ReadFloat(address),
        (address, values) => plc.WriteFloat(address, values),
        (address, count) => plc.ReadFloat(address, quantity: count))),
    ("Double", (device, startIndex) => TestRegisters<double>(device, startIndex, 4, -123456.875, () => (random.NextDouble() - 0.5) * 1000000000.0,
        (address, value) => plc.WriteDouble(address, value),
        address => plc.ReadDouble(address),
        (address, values) => plc.WriteDouble(address, values),
        (address, count) => plc.ReadDouble(address, quantity: count)))
};

bool registersPassed = true;
for (int i = 0; i < tests.Length; i++)
{
    var test = tests[i];
    if (i > 0)
    {
        Console.WriteLine();
        Console.WriteLine($"Clearing D{dStart}..D{dEnd} before {test.Name}...");
        if (!ClearRegisters("D", dStart, dWordCount))
        {
            WriteColoredLine("[FAIL] Register clear failed. Test stopped.", ConsoleColor.Red);
            return 1;
        }
    }

    Console.WriteLine();
    Console.WriteLine($"[{test.Name}] D registers (starting D{dStart})");
    bool result = test.Run("D", dStart);
    PrintResult($"{test.Name} D single and multi", result);
    registersPassed = registersPassed && result;
}

// --- Part 4: Extra Delta DVP Devices ---
Console.WriteLine();
Console.WriteLine("[Extra Word] D4096 (high bank), T0, C0 (UInt16), C200, C_32Bit200 (Int32)");
bool d4096Passed = CheckWrite("WriteUInt16 D4096", plc.WriteUInt16("D4096", 0x55AA))
    && CheckRead("ReadUInt16 D4096", plc.ReadUInt16("D4096"), (ushort)0x55AA);
bool t0WordPassed = CheckWrite("WriteUInt16 T0", plc.WriteUInt16("T0", 123))
    && CheckRead("ReadUInt16 T0", plc.ReadUInt16("T0"), (ushort)123);
bool c0WordPassed = CheckWrite("WriteUInt16 C0", plc.WriteUInt16("C0", 456))
    && CheckRead("ReadUInt16 C0", plc.ReadUInt16("C0"), (ushort)456);
bool c200Passed = CheckWrite("WriteInt32 C200", plc.WriteInt32("C200", 123456))
    && CheckRead("ReadInt32 C200", plc.ReadInt32("C200"), 123456);
bool c32Bit200Passed = CheckWrite("WriteInt32 C_32Bit200", plc.WriteInt32("C_32Bit200", 654321))
    && CheckRead("ReadInt32 C_32Bit200", plc.ReadInt32("C_32Bit200"), 654321);
bool extraWordPassed = d4096Passed && t0WordPassed && c0WordPassed && c200Passed && c32Bit200Passed;
PrintResult("Extra word D4096, T0, C0, C200, C_32Bit200", extraWordPassed);

Console.WriteLine();
Console.WriteLine("[Extra Bit] D0.5, S0, T_Bit0, C_Bit0");
bool dBitPassed = CheckWrite("WriteBool D0.5", plc.WriteBool("D0.5", true))
    && CheckRead("ReadBool D0.5", plc.ReadBool("D0.5"), true);
bool s0Passed = CheckWrite("WriteBool S0", plc.WriteBool("S0", true))
    && CheckRead("ReadBool S0", plc.ReadBool("S0"), true);
bool tBit0Passed = CheckWrite("WriteBool T_Bit0", plc.WriteBool("T_Bit0", true))
    && CheckRead("ReadBool T_Bit0", plc.ReadBool("T_Bit0"), true);
bool cBit0Passed = CheckWrite("WriteBool C_Bit0", plc.WriteBool("C_Bit0", true))
    && CheckRead("ReadBool C_Bit0", plc.ReadBool("C_Bit0"), true);
bool extraBitPassed = dBitPassed && s0Passed && tBit0Passed && cBit0Passed;
PrintResult("Extra bit D0.5, S0, T_Bit0, C_Bit0", extraBitPassed);

Console.WriteLine();
Console.WriteLine("[Read-Only] X0 (octal)");
bool readOnlyPassed = CheckReadOk("ReadBool X0", plc.ReadBool("X0"));
PrintResult("Read-only X0", readOnlyPassed);

plc.Disconnect();

// --- Final Summary ---
bool overallPassed = relayPassed && outputYPassed && registersPassed && extraWordPassed && extraBitPassed && readOnlyPassed;
Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" FINAL TEST SUMMARY (NWDeltaDVPEthernet)");
Console.WriteLine("============================================================");
PrintResult($"Relay M (M0, M0..M{relayCount - 1}, M2000)", relayPassed);
PrintResult($"Output Y (Y0, Y0..{lastY})", outputYPassed);
PrintResult($"Register D (D{dStart}..D{dEnd}, Int16..Double)", registersPassed);
PrintResult("Extra word (D4096, T0, C0, C200, C_32Bit200)", extraWordPassed);
PrintResult("Extra bit (D0.5, S0, T_Bit0, C_Bit0)", extraBitPassed);
PrintResult("Read-only (X0)", readOnlyPassed);
Console.WriteLine("============================================================");
PrintResult("Delta DVP Ethernet overall", overallPassed);

if (overallPassed)
{
    return 0;
}
return 1;

bool TestRegisters<T>(
    string device,
    int startIndex,
    int wordsPerValue,
    T singleValue,
    Func<T> nextValue,
    Func<string, T, PlcResult> writeSingle,
    Func<string, PlcResult<T>> readSingle,
    Func<string, T[], PlcResult> writeBatch,
    Func<string, ushort, PlcResult<T[]>> readBatch) where T : struct
{
    string address = device + startIndex;
    bool singlePassed = CheckWrite("Single write " + address, writeSingle(address, singleValue))
        && CheckRead("Single read " + address, readSingle(address), singleValue);

    T[] expected = new T[valueCount];
    for (int i = 0; i < expected.Length; i++)
    {
        expected[i] = nextValue();
    }

    bool batchPassed = TestBatch(device, startIndex, expected, valuesPerBatch, wordsPerValue, writeBatch, readBatch);
    return singlePassed && batchPassed;
}

bool ClearRegisters(string device, int startIndex, int count)
{
    int endIndex = startIndex + count - 1;
    string startAddress = device + startIndex;
    var write = plc.WriteWords(startAddress, new ushort[count]);
    if (!write.IsSuccess)
    {
        WriteColoredLine($"[ERROR] Clear {startAddress}: {write.ErrorMessage}", ConsoleColor.Red);
        return false;
    }

    var read = plc.ReadWords(startAddress, quantity: (ushort)count);
    if (!read.IsSuccess)
    {
        WriteColoredLine($"[ERROR] Verify {startAddress}: {read.ErrorMessage}", ConsoleColor.Red);
        return false;
    }
    if (read.Data == null || read.Data.Length != count)
    {
        WriteColoredLine($"[ERROR] Verify {startAddress}: expected {count} words, received {read.Data?.Length ?? 0}.", ConsoleColor.Red);
        return false;
    }

    for (int i = 0; i < count; i++)
    {
        if (read.Data[i] != 0)
        {
            WriteColoredLine($"[FAIL] Clear {device}{startIndex + i}: expected 0, received {read.Data[i]}.", ConsoleColor.Red);
            return false;
        }
    }

    Console.WriteLine($"[OK] Cleared and verified {device}{startIndex}..{device}{endIndex}.");
    return true;
}

static bool CheckWrite(string operation, PlcResult result)
{
    if (!result.IsSuccess)
    {
        WriteColoredLine($"[ERROR] {operation}: {result.ErrorMessage}", ConsoleColor.Red);
        return false;
    }

    Console.WriteLine($"[OK] {operation}");
    return true;
}

static bool CheckReadOk<T>(string operation, PlcResult<T> result) where T : struct
{
    if (!result.IsSuccess)
    {
        WriteColoredLine($"[ERROR] {operation}: {result.ErrorMessage}", ConsoleColor.Red);
        return false;
    }

    Console.WriteLine($"[OK] {operation}: {result.Data}");
    return true;
}

static bool CheckRead<T>(string operation, PlcResult<T> result, T expected) where T : struct
{
    if (!result.IsSuccess)
    {
        WriteColoredLine($"[ERROR] {operation}: {result.ErrorMessage}", ConsoleColor.Red);
        return false;
    }
    if (!expected.Equals(result.Data))
    {
        WriteColoredLine($"[FAIL] {operation}: expected {expected}, received {result.Data}", ConsoleColor.Red);
        return false;
    }

    Console.WriteLine($"[OK] {operation}: {result.Data}");
    return true;
}

static bool TestBatch<T>(
    string device,
    int startIndex,
    T[] expected,
    int batchSize,
    int pointsPerValue,
    Func<string, T[], PlcResult> write,
    Func<string, ushort, PlcResult<T[]>> read) where T : struct
{
    int lastPoint = startIndex + (expected.Length * pointsPerValue) - 1;
    string range = $"{device}{startIndex}..{device}{lastPoint}";
    Console.WriteLine();
    Console.WriteLine($"Writing {expected.Length} values to {range}...");
    for (int offset = 0; offset < expected.Length; offset += batchSize)
    {
        int count = Math.Min(batchSize, expected.Length - offset);
        T[] batch = new T[count];
        Array.Copy(expected, offset, batch, 0, count);
        string address = device + (startIndex + (offset * pointsPerValue));
        var result = write(address, batch);
        if (!result.IsSuccess)
        {
            WriteColoredLine($"[ERROR] Write {address} ({count} points): {result.ErrorMessage}", ConsoleColor.Red);
            return false;
        }
    }

    Console.WriteLine($"Reading back {range}...");
    T[] actual = new T[expected.Length];
    for (int offset = 0; offset < expected.Length; offset += batchSize)
    {
        int count = Math.Min(batchSize, expected.Length - offset);
        string address = device + (startIndex + (offset * pointsPerValue));
        var result = read(address, (ushort)count);
        if (!result.IsSuccess)
        {
            WriteColoredLine($"[ERROR] Read {address}: {result.ErrorMessage}", ConsoleColor.Red);
            return false;
        }
        if (result.Data == null || result.Data.Length != count)
        {
            WriteColoredLine($"[ERROR] Read {address}: expected {count} values, received {result.Data?.Length ?? 0}.", ConsoleColor.Red);
            return false;
        }
        Array.Copy(result.Data, 0, actual, offset, count);
    }

    int mismatches = 0;
    for (int i = 0; i < expected.Length; i++)
    {
        if (!expected[i].Equals(actual[i]))
        {
            mismatches = mismatches + 1;
            if (mismatches <= 10)
            {
                WriteColoredLine($"[MISMATCH] {device}{startIndex + (i * pointsPerValue)}: wrote {expected[i]}, read {actual[i]}", ConsoleColor.Red);
            }
        }
    }

    int middle = expected.Length / 2;
    int last = expected.Length - 1;
    Console.WriteLine($"Sample: {device}{startIndex}={actual[0]}, {device}{startIndex + (middle * pointsPerValue)}={actual[middle]}, {device}{startIndex + (last * pointsPerValue)}={actual[last]}");
    Console.WriteLine($"{range}: matched {expected.Length - mismatches}/{expected.Length}, mismatched {mismatches}");
    return mismatches == 0;
}

static void PrintResult(string label, bool passed)
{
    if (passed)
    {
        WriteColoredLine($"[PASS] {label}", ConsoleColor.Green);
    }
    else
    {
        WriteColoredLine($"[FAIL] {label}", ConsoleColor.Red);
    }
}

static void WriteColoredLine(string message, ConsoleColor color)
{
    ConsoleColor previousColor = Console.ForegroundColor;
    try
    {
        Console.ForegroundColor = color;
        Console.WriteLine(message);
    }
    finally
    {
        Console.ForegroundColor = previousColor;
    }
}
