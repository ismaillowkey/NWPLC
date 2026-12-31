#:project ..\..\src\NWPLC.csproj

using System;
using NWPLC;

const string plcIp = "192.168.2.37";
const int plcPort = 8501;

const int valueCount = 1001;
const int valuesPerBatch = 64;
const int dmWordCount = valueCount * 4; // Four DM words per 64-bit value (DM0..DM4003).
const int bitCount = 101;
const int relayCount = 1001;
const int relayBatchSize = 256;

Console.WriteLine("============================================================");
Console.WriteLine(" Keyence Host Link TCP Full Test (NWKeyenceTcp)");
Console.WriteLine($" Target       : {plcIp}:{plcPort}");
Console.WriteLine($" Relay MR     : MR0 + {relayCount} bits (single MR0 and batches of {relayBatchSize}, MR0..MR6208)");
Console.WriteLine($" Relay R      : R0 + {bitCount} bits (single R0 and batch, R0..R604)");
Console.WriteLine($" Register DM  : DM0..DM{dmWordCount - 1} (single and {valueCount} values per type, {valuesPerBatch} per batch)");
Console.WriteLine(" Types        : Int16, UInt16, Int32, UInt32, Int64, UInt64, Float, Double");
Console.WriteLine(" Extra Word   : EM0, FM0, W0 (hex)");
Console.WriteLine(" Extra Bit    : DM0.5, B0 (hex), LR0, VB10 (hex)");
Console.WriteLine(" Timer/Counter: T0, TC0, TS0, C0, CC0, CS0 (write+read if used in ladder; read-only check if empty PLC)");
Console.WriteLine(" Read-Only    : CR0, CM0");
Console.WriteLine("============================================================");
Console.WriteLine();
Console.WriteLine($"[WARNING] This test overwrites MR0..MR6208, R0..R604, clears DM0..DM{dmWordCount - 1} between types, and writes EM0, FM0, W0, DM0.5, B0, LR0, and VB10 (plus TC0, TS0, CC0, CS0 when T0/C0 exist in the PLC program).");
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

using NWKeyenceTcp plc = new NWKeyenceTcp(plcIp, plcPort);
plc.AutoReconnect = true;
plc.ConnectTimeout = 5000;
plc.ReceiveTimeout = 5000;

Console.WriteLine($"Connecting to {plc.IpAddress}:{plc.Port}...");
var connectResult = plc.Connect();
if (!connectResult.IsSuccess)
{
    WriteColoredLine($"[ERROR] Connect failed: {connectResult.ErrorMessage} (Code: {connectResult.ErrorCode})", ConsoleColor.Red);
    return 1;
}

WriteColoredLine("[OK] Connected.", ConsoleColor.Green);

Random random = new Random();

// --- Part 1: Internal Relay MR Test (single MR0 + channel-aligned batch MR0..MR6208) ---
Console.WriteLine();
Console.WriteLine($"[Relay MR Test] Single MR0 and {relayCount} bits starting at MR0");
bool singleMrPassed = WriteThenRead(
    "MR0",
    true,
    () => plc.WriteBool("MR0", true),
    () => plc.ReadBool("MR0"));

bool[] expectedRelays = new bool[relayCount];
for (int i = 0; i < relayCount; i++)
{
    expectedRelays[i] = random.Next(2) == 1;
}

bool batchMrPassed = TestMrBatch(expectedRelays, relayBatchSize,
    (address, values) => plc.WriteBool(address, values),
    (address, count) => plc.ReadBool(address, quantity: count));

bool relayPassed = singleMrPassed && batchMrPassed;
PrintResult("Relay MR (single MR0, MR0..MR6208)", relayPassed);

// --- Part 2: I/O Relay R Test (single R0 + batch R0..R604) ---
Console.WriteLine();
Console.WriteLine($"[Relay R Test] Single R0 and {bitCount} bits starting at R0");
bool singleRPassed = WriteThenRead(
    "R0",
    true,
    () => plc.WriteBool("R0", true),
    () => plc.ReadBool("R0"));

bool[] expectedBits = new bool[bitCount];
for (int i = 0; i < bitCount; i++)
{
    expectedBits[i] = random.Next(2) == 1;
}

bool batchRPassed = false;
var rWriteRes = plc.WriteBool("R0", expectedBits);
if (!rWriteRes.IsSuccess)
{
    WriteColoredLine($"[ERROR] WriteBool R0 ({bitCount} bits): {rWriteRes.ErrorMessage}", ConsoleColor.Red);
    WriteColoredLine("[SKIP] ReadBool R0..R604 skipped because write failed.", ConsoleColor.Yellow);
}
else
{
    var rReadRes = plc.ReadBool("R0", quantity: (ushort)bitCount);
    if (!rReadRes.IsSuccess)
    {
        WriteColoredLine($"[ERROR] ReadBool R0 ({bitCount} bits): {rReadRes.ErrorMessage}", ConsoleColor.Red);
    }
    else if (rReadRes.Data == null || rReadRes.Data.Length != bitCount)
    {
        WriteColoredLine($"[ERROR] ReadBool R0: expected {bitCount} bits, received {rReadRes.Data?.Length ?? 0}.", ConsoleColor.Red);
    }
    else
    {
        int rMismatches = 0;
        for (int i = 0; i < bitCount; i++)
        {
            if (rReadRes.Data[i] != expectedBits[i])
            {
                rMismatches = rMismatches + 1;
                if (rMismatches <= 10)
                {
                    WriteColoredLine($"[MISMATCH] R_idx[{i}]: wrote {expectedBits[i]}, read {rReadRes.Data[i]}", ConsoleColor.Red);
                }
            }
        }
        Console.WriteLine($"Sample: R_idx[0]={rReadRes.Data[0]}, R_idx[50]={rReadRes.Data[50]}, R_idx[100]={rReadRes.Data[100]}");
        Console.WriteLine($"R0..R604: matched {bitCount - rMismatches}/{bitCount}, mismatched {rMismatches}");
        batchRPassed = rMismatches == 0;
    }
}

bool outputRPassed = singleRPassed && batchRPassed;
PrintResult("Relay R (single R0, R0..R604)", outputRPassed);

// --- Part 3: Register DM Tests (Int16..Double, single + multi) ---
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
        Console.WriteLine($"Clearing DM0..DM{dmWordCount - 1} before {test.Name}...");
        if (!ClearRegisters("DM", dmWordCount, valuesPerBatch))
        {
            WriteColoredLine("[FAIL] Register clear failed. Test stopped.", ConsoleColor.Red);
            return 1;
        }
    }

    Console.WriteLine();
    Console.WriteLine($"[{test.Name}] DM registers");
    bool result = test.Run("DM");
    PrintResult($"{test.Name} DM single and multi", result);
    registersPassed = registersPassed && result;
}

// --- Part 4: Extra Keyence Devices ---
Console.WriteLine();
Console.WriteLine("[Extra Word] EM0, FM0, W0 (hex)");
bool em0Passed = WriteThenRead("EM0", (ushort)111, () => plc.WriteUInt16("EM0", 111), () => plc.ReadUInt16("EM0"));
bool fm0Passed = WriteThenRead("FM0", (ushort)222, () => plc.WriteUInt16("FM0", 222), () => plc.ReadUInt16("FM0"));
bool w0Passed = WriteThenRead("W0", (ushort)0x1234, () => plc.WriteUInt16("W0", 0x1234), () => plc.ReadUInt16("W0"));
bool extraWordPassed = em0Passed && fm0Passed && w0Passed;
PrintResult("Extra word EM0, FM0, W0", extraWordPassed);

Console.WriteLine();
Console.WriteLine("[Extra Bit] DM0.5, B0 (hex), LR0, VB10 (hex)");
bool dmBitPassed = WriteThenRead("DM0.5", true, () => plc.WriteBool("DM0.5", true), () => plc.ReadBool("DM0.5"));
bool b0Passed = WriteThenRead("B0", true, () => plc.WriteBool("B0", true), () => plc.ReadBool("B0"));
bool lr0Passed = WriteThenRead("LR0", true, () => plc.WriteBool("LR0", true), () => plc.ReadBool("LR0"));
// Use VB10 instead of VB0: on KV-7500, VB0..VB2 can be held by the PLC (0x0006), ignoring ST VB0 writes.
bool vb10Passed = WriteThenRead("VB10", true, () => plc.WriteBool("VB10", true), () => plc.ReadBool("VB10"));
bool extraBitPassed = dmBitPassed && b0Passed && lr0Passed && vb10Passed;
PrintResult("Extra bit DM0.5, B0, LR0, VB10", extraBitPassed);

Console.WriteLine();
Console.WriteLine("[Timer/Counter] T0, TC0, TS0, C0, CC0, CS0");
bool timerSkippedWrites = false;
bool timerPassed = TestTimerOrCounter("T0", "TC0", 333, "TS0", 500, out timerSkippedWrites);
bool counterSkippedWrites = false;
bool counterPassed = TestTimerOrCounter("C0", "CC0", 444, "CS0", 600, out counterSkippedWrites);
bool timerCounterPassed = timerPassed && counterPassed;
string timerCounterSummary = "Timer/Counter (T0, TC0, TS0, C0, CC0, CS0)";
if (timerSkippedWrites || counterSkippedWrites)
{
    timerCounterSummary = "Timer/Counter (T0, TC0, TS0, C0, CC0, CS0; unused writes skipped on empty PLC)";
}
PrintResult(timerCounterSummary, timerCounterPassed);

Console.WriteLine();
Console.WriteLine("[Read-Only] CR0, CM0");
bool readOnlyPassed = true;
readOnlyPassed = CheckReadOk("ReadBool CR0", plc.ReadBool("CR0")) && readOnlyPassed;
readOnlyPassed = CheckReadOk("ReadUInt16 CM0", plc.ReadUInt16("CM0")) && readOnlyPassed;
PrintResult("Read-only CR0, CM0", readOnlyPassed);

plc.Disconnect();

// --- Final Summary ---
bool overallPassed = relayPassed && outputRPassed && registersPassed && extraWordPassed && extraBitPassed && timerCounterPassed && readOnlyPassed;
Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" FINAL TEST SUMMARY (NWKeyenceTcp)");
Console.WriteLine("============================================================");
PrintResult("Relay MR (MR0, MR0..MR6208)", relayPassed);
PrintResult("Relay R (R0, R0..R604)", outputRPassed);
PrintResult($"Register DM (DM0..DM{dmWordCount - 1}, Int16..Double)", registersPassed);
PrintResult("Extra word (EM0, FM0, W0)", extraWordPassed);
PrintResult("Extra bit (DM0.5, B0, LR0, VB10)", extraBitPassed);
PrintResult(timerCounterSummary, timerCounterPassed);
PrintResult("Read-only (CR0, CM0)", readOnlyPassed);
Console.WriteLine("============================================================");
PrintResult("Keyence TCP overall", overallPassed);

if (overallPassed)
{
    return 0;
}
return 1;

bool TestTimerOrCounter(
    string contactAddress,
    string currentAddress,
    ushort currentValue,
    string presetAddress,
    ushort presetValue,
    out bool skippedWrites)
{
    skippedWrites = false;

    var contactRes = plc.ReadBool(contactAddress);
    if (!contactRes.IsSuccess)
    {
        bool isUnusedDeviceError = false;
        if (contactRes.ErrorCode == 0 && contactRes.ErrorMessage.Contains("E0", StringComparison.Ordinal))
        {
            isUnusedDeviceError = true;
        }

        if (isUnusedDeviceError)
        {
            // Keyence KV returns E0 for timer/counter contacts and writes when the device is absent from the ladder program.
            skippedWrites = true;
            WriteColoredLine($"[SKIP] {contactAddress} returned E0 (not used in PLC ladder program). Skipping writes and checking read-only {currentAddress}/{presetAddress}.", ConsoleColor.Yellow);
            bool currentReadOk = CheckReadOk($"ReadUInt16 {currentAddress}", plc.ReadUInt16(currentAddress));
            bool presetReadOk = CheckReadOk($"ReadUInt16 {presetAddress}", plc.ReadUInt16(presetAddress));
            return currentReadOk && presetReadOk;
        }

        WriteColoredLine($"[ERROR] ReadBool {contactAddress}: {contactRes.ErrorMessage}", ConsoleColor.Red);
        return false;
    }

    Console.WriteLine($"[OK] ReadBool {contactAddress}: {contactRes.Data}");
    bool currentPassed = WriteThenRead(
        currentAddress,
        currentValue,
        () => plc.WriteUInt16(currentAddress, currentValue),
        () => plc.ReadUInt16(currentAddress));
    bool presetPassed = WriteThenRead(
        presetAddress,
        presetValue,
        () => plc.WriteUInt16(presetAddress, presetValue),
        () => plc.ReadUInt16(presetAddress));
    return currentPassed && presetPassed;
}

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
    // NWKeyenceEthernet does not auto-chunk large word transfers, so clear and verify per chunk.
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

static bool TestMrBatch(
    bool[] expected,
    int batchSize,
    Func<string, bool[], PlcResult> write,
    Func<string, ushort, PlcResult<bool[]>> read)
{
    Console.WriteLine();
    Console.WriteLine($"Writing {expected.Length} bits to MR0..MR6208...");
    for (int offset = 0; offset < expected.Length; offset += batchSize)
    {
        int count = Math.Min(batchSize, expected.Length - offset);
        bool[] batch = new bool[count];
        Array.Copy(expected, offset, batch, 0, count);

        // Keyence MR channel numbering has 16 bits per channel (e.g. offset 256 = channel 16 = MR1600).
        int channel = offset / 16;
        string address = "MR" + (channel * 100);
        var result = write(address, batch);
        if (!result.IsSuccess)
        {
            WriteColoredLine($"[ERROR] Write {address} ({count} bits): {result.ErrorMessage}", ConsoleColor.Red);
            WriteColoredLine("[SKIP] Read back MR0..MR6208 skipped because write failed.", ConsoleColor.Yellow);
            return false;
        }
    }

    Console.WriteLine("Reading back MR0..MR6208...");
    bool[] actual = new bool[expected.Length];
    for (int offset = 0; offset < expected.Length; offset += batchSize)
    {
        int count = Math.Min(batchSize, expected.Length - offset);
        int channel = offset / 16;
        string address = "MR" + (channel * 100);
        var result = read(address, (ushort)count);
        if (!result.IsSuccess)
        {
            WriteColoredLine($"[ERROR] Read {address}: {result.ErrorMessage}", ConsoleColor.Red);
            return false;
        }
        if (result.Data == null || result.Data.Length != count)
        {
            WriteColoredLine($"[ERROR] Read {address}: expected {count} bits, received {result.Data?.Length ?? 0}.", ConsoleColor.Red);
            return false;
        }
        Array.Copy(result.Data, 0, actual, offset, count);
    }

    int mismatches = 0;
    for (int i = 0; i < expected.Length; i++)
    {
        if (expected[i] != actual[i])
        {
            mismatches = mismatches + 1;
            if (mismatches <= 10)
            {
                WriteColoredLine($"[MISMATCH] MR_idx[{i}]: wrote {expected[i]}, read {actual[i]}", ConsoleColor.Red);
            }
        }
    }

    int mid = expected.Length / 2;
    int last = expected.Length - 1;
    Console.WriteLine($"Sample: MR_idx[0]={actual[0]}, MR_idx[{mid}]={actual[mid]}, MR_idx[{last}]={actual[last]}");
    Console.WriteLine($"MR0..MR6208: matched {expected.Length - mismatches}/{expected.Length}, mismatched {mismatches}");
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
