#:project ..\..\src\NWPLC.csproj

using System;
using NWPLC;

const string plcIp = "192.168.2.32";
const int plcPort = 9600;

const int valueCount = 1001;
const int valuesPerBatch = 64;
const int dWordCount = valueCount * 4; // Four D words per 64-bit value (D0..D4003).
const string startBitAddress = "CIO100.00";
const int bitCount = 101;
const string startWorkAddress = "W0.00";
const int workCount = 100;

Console.WriteLine("============================================================");
Console.WriteLine(" Omron FINS UDP Full Test (NWOmronFinsUdp)");
Console.WriteLine($" Target      : {plcIp}:{plcPort}");
Console.WriteLine($" Output Bit  : {startBitAddress} + {bitCount} bits (single and batch, CIO100.00..CIO106.04)");
Console.WriteLine($" Work Relay  : {startWorkAddress} + {workCount} bits (single and batch, W0.00..W6.03)");
Console.WriteLine($" Register D  : D0..D{dWordCount - 1} (single and {valueCount} values per type, {valuesPerBatch} per batch)");
Console.WriteLine(" Types       : Int16, UInt16, Int32, UInt32, Int64, UInt64, Float, Double");
Console.WriteLine(" Extra       : D0.5, H0, H0.00, T0, C0");
Console.WriteLine(" Read-Only   : T_Bit0, C_Bit0, A0, A0.00");
Console.WriteLine("============================================================");
Console.WriteLine();
Console.WriteLine($"[WARNING] This test overwrites CIO100.00..CIO106.04, W0.00..W6.03, clears D0..D{dWordCount - 1} between types, and writes D0.5, H0, H0.00, T0, and C0.");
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

using NWOmronFinsUdp plc = new NWOmronFinsUdp(plcIp, plcPort);
plc.AutoReconnect = true;
plc.ConnectTimeout = 5000;
plc.ReceiveTimeout = 5000;

Console.WriteLine($"Connecting to {plc.IpAddress}:{plc.Port} (FINS/UDP)...");
var connectResult = plc.Connect();
if (!connectResult.IsSuccess)
{
    WriteColoredLine($"[ERROR] Connect failed: {connectResult.ErrorMessage} (Code: {connectResult.ErrorCode})", ConsoleColor.Red);
    return 1;
}

WriteColoredLine($"[OK] Connected (DestNode={plc.DestinationNode}, SrcNode={plc.SourceNode}).", ConsoleColor.Green);

Random random = new Random();

// --- Part 1: Output Bit CIO Test (single + batch) ---
Console.WriteLine();
Console.WriteLine($"[Output Bit Test] Single {startBitAddress} and {bitCount} bits (CIO100.00..CIO106.04)");
bool singleCioPassed = WriteThenRead(
    startBitAddress,
    true,
    () => plc.WriteBool(startBitAddress, true),
    () => plc.ReadBool(startBitAddress));

bool[] expectedBits = new bool[bitCount];
for (int i = 0; i < bitCount; i++)
{
    expectedBits[i] = random.Next(2) == 1;
}

bool batchCioPassed = TestBitBatch(
    startBitAddress,
    "CIO",
    100,
    expectedBits,
    (address, values) => plc.WriteBool(address, values),
    (address, count) => plc.ReadBool(address, quantity: count));

bool cioPassed = singleCioPassed && batchCioPassed;
PrintResult("Output CIO (CIO100.00, CIO100.00..CIO106.04)", cioPassed);

// --- Part 2: Work Relay W Test (single + batch) ---
Console.WriteLine();
Console.WriteLine($"[Work Relay Test] Single {startWorkAddress} and {workCount} bits (W0.00..W6.03)");
bool singleWPassed = WriteThenRead(
    startWorkAddress,
    true,
    () => plc.WriteBool(startWorkAddress, true),
    () => plc.ReadBool(startWorkAddress));

bool[] expectedWork = new bool[workCount];
for (int i = 0; i < workCount; i++)
{
    expectedWork[i] = random.Next(2) == 1;
}

bool batchWPassed = TestBitBatch(
    startWorkAddress,
    "W",
    0,
    expectedWork,
    (address, values) => plc.WriteBool(address, values),
    (address, count) => plc.ReadBool(address, quantity: count));

bool workPassed = singleWPassed && batchWPassed;
PrintResult("Work Relay W (W0.00, W0.00..W6.03)", workPassed);

// --- Part 3: Register D Tests (Int16..Double, single + multi) ---
var tests = new (string Name, Func<string, bool> Run)[]
{
    ("Int16", device => TestRegisters<short>(device, 1, -1234, () => (short)random.Next(short.MinValue, short.MaxValue + 1),
        (address, value) => plc.WriteInt16(address, value),
        address => plc.ReadInt16(address),
        (address, values) => plc.WriteInt16(address, values),
        (address, count) => plc.ReadInt16(address, quantity: count))),
    ("UInt16", device => TestRegisters<ushort>(device, 1, 60000, () => (ushort)random.Next(ushort.MaxValue + 1),
        (address, value) => plc.WriteUInt16(address, value),
        address => plc.ReadUInt16(address),
        (address, values) => plc.WriteUInt16(address, values),
        (address, count) => plc.ReadUInt16(address, quantity: count))),
    ("Int32", device => TestRegisters<int>(device, 2, -123456789, () => (int)random.NextInt64(int.MinValue, (long)int.MaxValue + 1),
        (address, value) => plc.WriteInt32(address, value),
        address => plc.ReadInt32(address),
        (address, values) => plc.WriteInt32(address, values),
        (address, count) => plc.ReadInt32(address, quantity: count))),
    ("UInt32", device => TestRegisters<uint>(device, 2, 3456789012U, () => (uint)random.NextInt64(0, (long)uint.MaxValue + 1),
        (address, value) => plc.WriteUInt32(address, value),
        address => plc.ReadUInt32(address),
        (address, values) => plc.WriteUInt32(address, values),
        (address, count) => plc.ReadUInt32(address, quantity: count))),
    ("Int64", device => TestRegisters<long>(device, 4, -1234567890123456789L, () => random.NextInt64(long.MinValue, long.MaxValue),
        (address, value) => plc.WriteInt64(address, value),
        address => plc.ReadInt64(address),
        (address, values) => plc.WriteInt64(address, values),
        (address, count) => plc.ReadInt64(address, quantity: count))),
    ("UInt64", device => TestRegisters<ulong>(device, 4, 12345678901234567890UL, () => ((ulong)random.NextInt64() << 1) | (uint)random.Next(2),
        (address, value) => plc.WriteUInt64(address, value),
        address => plc.ReadUInt64(address),
        (address, values) => plc.WriteUInt64(address, values),
        (address, count) => plc.ReadUInt64(address, quantity: count))),
    ("Float", device => TestRegisters<float>(device, 2, -123.75f, () => (random.NextSingle() - 0.5f) * 100000f,
        (address, value) => plc.WriteFloat(address, value),
        address => plc.ReadFloat(address),
        (address, values) => plc.WriteFloat(address, values),
        (address, count) => plc.ReadFloat(address, quantity: count))),
    ("Double", device => TestRegisters<double>(device, 4, -123456.875, () => (random.NextDouble() - 0.5) * 1000000000.0,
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
        Console.WriteLine($"Clearing D0..D{dWordCount - 1} before {test.Name}...");
        if (!ClearRegisters("D", dWordCount, valuesPerBatch))
        {
            WriteColoredLine("[FAIL] Register clear failed. Test stopped.", ConsoleColor.Red);
            return 1;
        }
    }

    Console.WriteLine();
    Console.WriteLine($"[{test.Name}] D registers");
    bool result = test.Run("D");
    PrintResult($"{test.Name} D single and multi", result);
    registersPassed = registersPassed && result;
}

// --- Part 4: Extra Omron Devices ---
Console.WriteLine();
Console.WriteLine("[Extra] D0.5, H0, H0.00, T0, C0");
bool dBitPassed = WriteThenRead("D0.5", true, () => plc.WriteBool("D0.5", true), () => plc.ReadBool("D0.5"));
bool h0Passed = WriteThenRead("H0", (ushort)1234, () => plc.WriteUInt16("H0", 1234), () => plc.ReadUInt16("H0"));
bool hBitPassed = WriteThenRead("H0.00", true, () => plc.WriteBool("H0.00", true), () => plc.ReadBool("H0.00"));
bool t0Passed = WriteThenRead("T0", (ushort)123, () => plc.WriteUInt16("T0", 123), () => plc.ReadUInt16("T0"));
bool c0Passed = WriteThenRead("C0", (ushort)456, () => plc.WriteUInt16("C0", 456), () => plc.ReadUInt16("C0"));
bool extraPassed = dBitPassed && h0Passed && hBitPassed && t0Passed && c0Passed;
PrintResult("Extra (D0.5, H0, H0.00, T0, C0)", extraPassed);

// --- Part 5: Read-Only Completion Flags & Auxiliary Area ---
Console.WriteLine();
Console.WriteLine("[Read-Only] T_Bit0, C_Bit0, A0, A0.00");
bool readOnlyPassed = true;
// FINS area 0x09 (Timer/Counter completion flags) cannot be written with Memory Area Write (01 02); test read-only.
readOnlyPassed = CheckReadOk("ReadBool T_Bit0", plc.ReadBool("T_Bit0")) && readOnlyPassed;
readOnlyPassed = CheckReadOk("ReadBool C_Bit0", plc.ReadBool("C_Bit0")) && readOnlyPassed;
readOnlyPassed = CheckReadOk("ReadUInt16 A0", plc.ReadUInt16("A0")) && readOnlyPassed;
readOnlyPassed = CheckReadOk("ReadBool A0.00", plc.ReadBool("A0.00")) && readOnlyPassed;
PrintResult("Read-only (T_Bit0, C_Bit0, A0, A0.00)", readOnlyPassed);

plc.Disconnect();

// --- Final Summary ---
bool overallPassed = cioPassed && workPassed && registersPassed && extraPassed && readOnlyPassed;
Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" FINAL TEST SUMMARY (NWOmronFinsUdp)");
Console.WriteLine("============================================================");
PrintResult("Output CIO (CIO100.00, CIO100.00..CIO106.04)", cioPassed);
PrintResult("Work Relay W (W0.00, W0.00..W6.03)", workPassed);
PrintResult($"Register D (D0..D{dWordCount - 1}, Int16..Double)", registersPassed);
PrintResult("Extra (D0.5, H0, H0.00, T0, C0)", extraPassed);
PrintResult("Read-only (T_Bit0, C_Bit0, A0, A0.00)", readOnlyPassed);
Console.WriteLine("============================================================");
PrintResult("Omron FINS UDP overall", overallPassed);

if (overallPassed)
{
    return 0;
}
return 1;

bool TestRegisters<T>(
    string device,
    int wordsPerValue,
    T singleValue,
    Func<T> nextValue,
    Func<string, T, PlcResult> writeSingle,
    Func<string, PlcResult<T>> readSingle,
    Func<string, T[], PlcResult> writeBatch,
    Func<string, ushort, PlcResult<T[]>> readBatch) where T : struct
{
    string address = device + "0";
    bool singlePassed = WriteThenRead(
        address,
        singleValue,
        () => writeSingle(address, singleValue),
        () => readSingle(address));

    if (!singlePassed)
    {
        WriteColoredLine($"[SKIP] Batch test for {device} skipped because single write/read failed.", ConsoleColor.Yellow);
        return false;
    }

    T[] expected = new T[valueCount];
    for (int i = 0; i < expected.Length; i++)
    {
        expected[i] = nextValue();
    }

    return TestBatch(device, expected, valuesPerBatch, wordsPerValue, writeBatch, readBatch);
}

bool ClearRegisters(string device, int count, int chunkSize)
{
    for (int offset = 0; offset < count; offset += chunkSize)
    {
        int chunkWords = Math.Min(chunkSize, count - offset);
        string addr = device + offset;
        var write = plc.WriteWords(addr, new ushort[chunkWords]);
        if (!write.IsSuccess)
        {
            WriteColoredLine($"[ERROR] Clear {addr}: {write.ErrorMessage}", ConsoleColor.Red);
            WriteColoredLine($"[SKIP] Verify {addr} skipped because write failed.", ConsoleColor.Yellow);
            return false;
        }
    }

    for (int offset = 0; offset < count; offset += chunkSize)
    {
        int chunkWords = Math.Min(chunkSize, count - offset);
        string addr = device + offset;
        var read = plc.ReadWords(addr, quantity: (ushort)chunkWords);
        if (!read.IsSuccess)
        {
            WriteColoredLine($"[ERROR] Verify {addr}: {read.ErrorMessage}", ConsoleColor.Red);
            return false;
        }
        if (read.Data == null || read.Data.Length != chunkWords)
        {
            WriteColoredLine($"[ERROR] Verify {addr}: expected {chunkWords} words, received {read.Data?.Length ?? 0}.", ConsoleColor.Red);
            return false;
        }

        for (int i = 0; i < chunkWords; i++)
        {
            if (read.Data[i] != 0)
            {
                WriteColoredLine($"[FAIL] Clear {device}{offset + i}: expected 0, received {read.Data[i]}.", ConsoleColor.Red);
                return false;
            }
        }
    }

    Console.WriteLine($"[OK] Cleared and verified {device}0..{device}{count - 1}.");
    return true;
}

static bool TestBitBatch(
    string startAddress,
    string prefix,
    int baseWord,
    bool[] expected,
    Func<string, bool[], PlcResult> write,
    Func<string, ushort, PlcResult<bool[]>> read)
{
    var writeRes = write(startAddress, expected);
    if (!writeRes.IsSuccess)
    {
        WriteColoredLine($"[ERROR] WriteBool {startAddress} ({expected.Length} bits): {writeRes.ErrorMessage}", ConsoleColor.Red);
        WriteColoredLine($"[SKIP] ReadBool {startAddress} ({expected.Length} bits) skipped because write failed.", ConsoleColor.Yellow);
        return false;
    }

    var readRes = read(startAddress, (ushort)expected.Length);
    if (!readRes.IsSuccess)
    {
        WriteColoredLine($"[ERROR] ReadBool {startAddress} ({expected.Length} bits): {readRes.ErrorMessage}", ConsoleColor.Red);
        return false;
    }
    if (readRes.Data == null || readRes.Data.Length != expected.Length)
    {
        WriteColoredLine($"[ERROR] ReadBool {startAddress}: expected {expected.Length} bits, received {readRes.Data?.Length ?? 0}.", ConsoleColor.Red);
        return false;
    }

    int mismatches = 0;
    for (int i = 0; i < expected.Length; i++)
    {
        if (readRes.Data[i] != expected[i])
        {
            mismatches = mismatches + 1;
            if (mismatches <= 10)
            {
                int wordOffset = baseWord + (i / 16);
                int bitOffset = i % 16;
                WriteColoredLine($"[MISMATCH] {prefix}{wordOffset}.{bitOffset:D2}: wrote {expected[i]}, read {readRes.Data[i]}", ConsoleColor.Red);
            }
        }
    }

    int mid = expected.Length / 2;
    int last = expected.Length - 1;
    Console.WriteLine($"Sample: {prefix}{baseWord}.00={readRes.Data[0]}, {prefix}{baseWord + (mid / 16)}.{mid % 16:D2}={readRes.Data[mid]}, {prefix}{baseWord + (last / 16)}.{last % 16:D2}={readRes.Data[last]}");
    Console.WriteLine($"{startAddress}..{prefix}{baseWord + (last / 16)}.{last % 16:D2}: matched {expected.Length - mismatches}/{expected.Length}, mismatched {mismatches}");
    return mismatches == 0;
}

static bool WriteThenRead<T>(
    string address,
    T expected,
    Func<PlcResult> writeAction,
    Func<PlcResult<T>> readAction) where T : struct
{
    var writeRes = writeAction();
    if (!writeRes.IsSuccess)
    {
        WriteColoredLine($"[ERROR] Write {address}: {writeRes.ErrorMessage}", ConsoleColor.Red);
        WriteColoredLine($"[SKIP] Read {address} skipped because write failed.", ConsoleColor.Yellow);
        return false;
    }

    Console.WriteLine($"[OK] Write {address}");

    var readRes = readAction();
    if (!readRes.IsSuccess)
    {
        WriteColoredLine($"[ERROR] Read {address}: {readRes.ErrorMessage}", ConsoleColor.Red);
        return false;
    }

    if (!expected.Equals(readRes.Data))
    {
        WriteColoredLine($"[FAIL] Read {address}: expected {expected}, received {readRes.Data}", ConsoleColor.Red);
        return false;
    }

    Console.WriteLine($"[OK] Read {address}: {readRes.Data}");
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

static bool TestBatch<T>(
    string device,
    T[] expected,
    int batchSize,
    int pointsPerValue,
    Func<string, T[], PlcResult> write,
    Func<string, ushort, PlcResult<T[]>> read) where T : struct
{
    int lastPoint = (expected.Length * pointsPerValue) - 1;
    string range = $"{device}0..{device}{lastPoint}";
    Console.WriteLine();
    Console.WriteLine($"Writing {expected.Length} values to {range}...");
    for (int offset = 0; offset < expected.Length; offset += batchSize)
    {
        int count = Math.Min(batchSize, expected.Length - offset);
        T[] batch = new T[count];
        Array.Copy(expected, offset, batch, 0, count);
        string address = device + (offset * pointsPerValue);
        var result = write(address, batch);
        if (!result.IsSuccess)
        {
            WriteColoredLine($"[ERROR] Write {address} ({count} points): {result.ErrorMessage}", ConsoleColor.Red);
            WriteColoredLine($"[SKIP] Read back {range} skipped because write failed.", ConsoleColor.Yellow);
            return false;
        }
    }

    Console.WriteLine($"Reading back {range}...");
    T[] actual = new T[expected.Length];
    for (int offset = 0; offset < expected.Length; offset += batchSize)
    {
        int count = Math.Min(batchSize, expected.Length - offset);
        string address = device + (offset * pointsPerValue);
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
                WriteColoredLine($"[MISMATCH] {device}{i * pointsPerValue}: wrote {expected[i]}, read {actual[i]}", ConsoleColor.Red);
            }
        }
    }

    int middle = expected.Length / 2;
    int last = expected.Length - 1;
    Console.WriteLine($"Sample: {device}0={actual[0]}, {device}{middle * pointsPerValue}={actual[middle]}, {device}{last * pointsPerValue}={actual[last]}");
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
