#:project ..\src\NWPLC.csproj

using System;
using NWPLC;

const string plcIp = "192.168.2.35";
const int plcPort = 502;

const int wordStart = 0;
const int wordEnd = 1000;
const int wordCount = (wordEnd - wordStart) + 1;
const int wordBatchSize = 64;

const int bitCount = 101;

const int relayStart = 0;
const int relayEnd = 1000;
const int relayCount = (relayEnd - relayStart) + 1;
const int relayBatchSize = 256;

short[] expectedWords = new short[wordCount];
short[] actualWords = new short[wordCount];
string[] bitAddresses = new string[bitCount];
bool[] expectedBits = new bool[bitCount];
bool[] actualBits = new bool[bitCount];
bool[] expectedRelays = new bool[relayCount];
bool[] actualRelays = new bool[relayCount];

Random rng = new Random();
int negWordCount = 0;
int nonNegWordCount = 0;
int firstNegWordIdx = -1;
int firstPosWordIdx = -1;

for (int i = 0; i < wordCount; i++)
{
    short val = (short)rng.Next(short.MinValue, short.MaxValue + 1);
    expectedWords[i] = val;
    if (val < 0)
    {
        negWordCount = negWordCount + 1;
        if (firstNegWordIdx < 0)
        {
            firstNegWordIdx = i;
        }
    }
    else
    {
        nonNegWordCount = nonNegWordCount + 1;
        if (firstPosWordIdx < 0)
        {
            firstPosWordIdx = i;
        }
    }
}

int trueBitCount = 0;
int falseBitCount = 0;
for (int i = 0; i < bitCount; i++)
{
    // Delta Output Y uses octal numbering (Y0..Y7, Y10..Y17, ..., Y144 for 101 points)
    bitAddresses[i] = "Y" + Convert.ToString(i, 8);
    bool bitVal = rng.Next(0, 2) == 1;
    expectedBits[i] = bitVal;
    if (bitVal)
    {
        trueBitCount = trueBitCount + 1;
    }
    else
    {
        falseBitCount = falseBitCount + 1;
    }
}

int trueRelayCount = 0;
int falseRelayCount = 0;
for (int i = 0; i < relayCount; i++)
{
    bool relayVal = rng.Next(0, 2) == 1;
    expectedRelays[i] = relayVal;
    if (relayVal)
    {
        trueRelayCount = trueRelayCount + 1;
    }
    else
    {
        falseRelayCount = falseRelayCount + 1;
    }
}

Console.WriteLine("============================================================");
Console.WriteLine(" Delta DVP Ethernet Combined Word, Output Bit & Relay M Test (NWDeltaDVPEthernet)");
Console.WriteLine(" Target     : " + plcIp + ":" + plcPort);
Console.WriteLine(" Word Test  : D" + wordStart + "..D" + wordEnd + " (" + wordCount + " random Int16, Neg=" + negWordCount + ", NonNeg=" + nonNegWordCount + ")");
Console.WriteLine(" Output Bit : " + bitAddresses[0] + ".." + bitAddresses[bitCount - 1] + " (" + bitCount + " octal bool, True=" + trueBitCount + ", False=" + falseBitCount + ")");
Console.WriteLine(" Relay M    : M" + relayStart + "..M" + relayEnd + " (" + relayCount + " random bool, True=" + trueRelayCount + ", False=" + falseRelayCount + ")");
Console.WriteLine("============================================================");
Console.WriteLine();
Console.WriteLine("[WARNING] This test will overwrite D" + wordStart + "..D" + wordEnd + ", outputs " + bitAddresses[0] + ".." + bitAddresses[bitCount - 1] + ", and relays M" + relayStart + "..M" + relayEnd + ".");
Console.WriteLine("Please make sure the PLC program is empty (or not driving D0..D1000, " + bitAddresses[0] + ".." + bitAddresses[bitCount - 1] + ", and M0..M1000) before testing.");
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

Console.WriteLine("Connecting to " + plc.IpAddress + ":" + plc.Port + "...");
var connectResult = plc.Connect();
if (!connectResult.IsSuccess)
{
    WriteColoredLine("[ERROR] Connect failed: " + connectResult.ErrorMessage + " (Code: " + connectResult.ErrorCode + ")", ConsoleColor.Red);
    return 1;
}

WriteColoredLine("[OK] Connected.", ConsoleColor.Green);

// --- Part 1: Word Test (D0..D1000) ---
bool wordCompleted = true;
string wordError = string.Empty;
int wordMatchCount = 0;
int wordMismatchCount = 0;

Console.WriteLine();
Console.WriteLine("[Word Test] Writing random Int16 values to D" + wordStart + "..D" + wordEnd + "...");
int offset = 0;
while (offset < wordCount)
{
    int remaining = wordCount - offset;
    int chunkLength;
    if (remaining > wordBatchSize)
    {
        chunkLength = wordBatchSize;
    }
    else
    {
        chunkLength = remaining;
    }

    short[] chunk = new short[chunkLength];
    Array.Copy(expectedWords, offset, chunk, 0, chunkLength);

    // D{n} = Delta DVP Data Register n (signed Int16)
    string addr = "D" + (wordStart + offset);
    var writeRes = plc.WriteInt16(addr, chunk);
    if (!writeRes.IsSuccess)
    {
        wordCompleted = false;
        wordError = "Write failed at " + addr + ": " + writeRes.ErrorMessage + " (Code: " + writeRes.ErrorCode + ")";
        WriteColoredLine("[ERROR] " + wordError, ConsoleColor.Red);
        break;
    }

    offset = offset + chunkLength;
}

if (wordCompleted)
{
    Console.WriteLine("[Word Test] Reading back D" + wordStart + "..D" + wordEnd + "...");
    offset = 0;
    while (offset < wordCount)
    {
        int remaining = wordCount - offset;
        int chunkLength;
        if (remaining > wordBatchSize)
        {
            chunkLength = wordBatchSize;
        }
        else
        {
            chunkLength = remaining;
        }

        string addr = "D" + (wordStart + offset);
        var readRes = plc.ReadInt16(addr, quantity: (ushort)chunkLength);
        if (!readRes.IsSuccess || readRes.Data == null || readRes.Data.Length != chunkLength)
        {
            wordCompleted = false;
            if (readRes.ErrorMessage != null)
            {
                wordError = "Read failed at " + addr + ": " + readRes.ErrorMessage + " (Code: " + readRes.ErrorCode + ")";
            }
            else
            {
                wordError = "Read failed at " + addr + " (unexpected response length).";
            }
            WriteColoredLine("[ERROR] " + wordError, ConsoleColor.Red);
            break;
        }

        Array.Copy(readRes.Data, 0, actualWords, offset, chunkLength);
        offset = offset + chunkLength;
    }
}

if (wordCompleted)
{
    const int maxWordMismatch = 10;
    for (int i = 0; i < wordCount; i++)
    {
        if (expectedWords[i] == actualWords[i])
        {
            wordMatchCount = wordMatchCount + 1;
        }
        else
        {
            wordMismatchCount = wordMismatchCount + 1;
            if (wordMismatchCount <= maxWordMismatch)
            {
                WriteColoredLine("  [WORD MISMATCH] D" + (wordStart + i) + ": wrote " + expectedWords[i] + ", read " + actualWords[i], ConsoleColor.Red);
            }
        }
    }

    Console.WriteLine("  Sample D0=" + expectedWords[0] + "/" + actualWords[0] +
        ", D500=" + expectedWords[500] + "/" + actualWords[500] +
        ", D1000=" + expectedWords[1000] + "/" + actualWords[1000]);
    if (firstNegWordIdx >= 0)
    {
        Console.WriteLine("  Sample Neg D" + (wordStart + firstNegWordIdx) + ": wrote " + expectedWords[firstNegWordIdx] + ", read " + actualWords[firstNegWordIdx]);
    }
    if (firstPosWordIdx >= 0)
    {
        Console.WriteLine("  Sample Pos D" + (wordStart + firstPosWordIdx) + ": wrote " + expectedWords[firstPosWordIdx] + ", read " + actualWords[firstPosWordIdx]);
    }
}

// --- Part 2: Output Bit Test (Y0..Y144 octal) ---
bool bitCompleted = true;
string bitError = string.Empty;
int bitMatchCount = 0;
int bitMismatchCount = 0;

Console.WriteLine();
Console.WriteLine("[Output Bit Test] Writing random bits to " + bitAddresses[0] + ".." + bitAddresses[bitCount - 1] + "...");
// Y0 = Delta DVP Output Y0 (octal)
var bitWriteRes = plc.WriteBool("Y0", expectedBits);
if (!bitWriteRes.IsSuccess)
{
    bitCompleted = false;
    bitError = "Write failed: " + bitWriteRes.ErrorMessage + " (Code: " + bitWriteRes.ErrorCode + ")";
    WriteColoredLine("[ERROR] " + bitError, ConsoleColor.Red);
}

if (bitCompleted)
{
    Console.WriteLine("[Output Bit Test] Reading back " + bitAddresses[0] + ".." + bitAddresses[bitCount - 1] + "...");
    var bitReadRes = plc.ReadBool("Y0", quantity: (ushort)bitCount);
    if (!bitReadRes.IsSuccess || bitReadRes.Data == null || bitReadRes.Data.Length != bitCount)
    {
        bitCompleted = false;
        if (bitReadRes.ErrorMessage != null)
        {
            bitError = "Read failed: " + bitReadRes.ErrorMessage + " (Code: " + bitReadRes.ErrorCode + ")";
        }
        else
        {
            bitError = "Read failed (unexpected response length).";
        }
        WriteColoredLine("[ERROR] " + bitError, ConsoleColor.Red);
    }
    else
    {
        actualBits = bitReadRes.Data;
    }
}

if (bitCompleted)
{
    const int maxBitMismatch = 10;
    for (int i = 0; i < bitCount; i++)
    {
        if (expectedBits[i] == actualBits[i])
        {
            bitMatchCount = bitMatchCount + 1;
        }
        else
        {
            bitMismatchCount = bitMismatchCount + 1;
            if (bitMismatchCount <= maxBitMismatch)
            {
                WriteColoredLine("  [BIT MISMATCH] " + bitAddresses[i] + ": wrote " + expectedBits[i] + ", read " + actualBits[i], ConsoleColor.Red);
            }
        }
    }

    Console.WriteLine("  Sample " + bitAddresses[0] + "=" + expectedBits[0] + "/" + actualBits[0] +
        ", " + bitAddresses[50] + "=" + expectedBits[50] + "/" + actualBits[50] +
        ", " + bitAddresses[100] + "=" + expectedBits[100] + "/" + actualBits[100]);
}

// --- Part 3: Relay M Test (M0..M1000) ---
bool relayCompleted = true;
string relayError = string.Empty;
int relayMatchCount = 0;
int relayMismatchCount = 0;

Console.WriteLine();
Console.WriteLine("[Relay M Test] Writing random bits to M" + relayStart + "..M" + relayEnd + "...");
offset = 0;
while (offset < relayCount)
{
    int remaining = relayCount - offset;
    int chunkLength;
    if (remaining > relayBatchSize)
    {
        chunkLength = relayBatchSize;
    }
    else
    {
        chunkLength = remaining;
    }

    bool[] chunk = new bool[chunkLength];
    Array.Copy(expectedRelays, offset, chunk, 0, chunkLength);

    // M{n} = Delta DVP Auxiliary Relay bit n
    string addr = "M" + (relayStart + offset);
    var writeRes = plc.WriteBool(addr, chunk);
    if (!writeRes.IsSuccess)
    {
        relayCompleted = false;
        relayError = "Write failed at " + addr + ": " + writeRes.ErrorMessage + " (Code: " + writeRes.ErrorCode + ")";
        WriteColoredLine("[ERROR] " + relayError, ConsoleColor.Red);
        break;
    }

    offset = offset + chunkLength;
}

if (relayCompleted)
{
    Console.WriteLine("[Relay M Test] Reading back M" + relayStart + "..M" + relayEnd + "...");
    offset = 0;
    while (offset < relayCount)
    {
        int remaining = relayCount - offset;
        int chunkLength;
        if (remaining > relayBatchSize)
        {
            chunkLength = relayBatchSize;
        }
        else
        {
            chunkLength = remaining;
        }

        string addr = "M" + (relayStart + offset);
        var readRes = plc.ReadBool(addr, quantity: (ushort)chunkLength);
        if (!readRes.IsSuccess || readRes.Data == null || readRes.Data.Length != chunkLength)
        {
            relayCompleted = false;
            if (readRes.ErrorMessage != null)
            {
                relayError = "Read failed at " + addr + ": " + readRes.ErrorMessage + " (Code: " + readRes.ErrorCode + ")";
            }
            else
            {
                relayError = "Read failed at " + addr + " (unexpected response length).";
            }
            WriteColoredLine("[ERROR] " + relayError, ConsoleColor.Red);
            break;
        }

        Array.Copy(readRes.Data, 0, actualRelays, offset, chunkLength);
        offset = offset + chunkLength;
    }
}

if (relayCompleted)
{
    const int maxRelayMismatch = 10;
    for (int i = 0; i < relayCount; i++)
    {
        if (expectedRelays[i] == actualRelays[i])
        {
            relayMatchCount = relayMatchCount + 1;
        }
        else
        {
            relayMismatchCount = relayMismatchCount + 1;
            if (relayMismatchCount <= maxRelayMismatch)
            {
                WriteColoredLine("  [RELAY MISMATCH] M" + (relayStart + i) + ": wrote " + expectedRelays[i] + ", read " + actualRelays[i], ConsoleColor.Red);
            }
        }
    }

    Console.WriteLine("  Sample M0=" + expectedRelays[0] + "/" + actualRelays[0] +
        ", M500=" + expectedRelays[500] + "/" + actualRelays[500] +
        ", M1000=" + expectedRelays[1000] + "/" + actualRelays[1000]);
}

plc.Disconnect();

// --- Final Summary ---
Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine(" FINAL TEST SUMMARY (NWDeltaDVPEthernet)");
Console.WriteLine("============================================================");

bool wordPassed = wordCompleted && wordMismatchCount == 0;
if (!wordCompleted)
{
    WriteColoredLine(" [WORD TEST  D0..D1000]  : FAIL (" + wordError + ")", ConsoleColor.Red);
}
else if (wordPassed)
{
    WriteColoredLine(" [WORD TEST  D0..D1000]  : PASS (Matched = " + wordMatchCount + "/" + wordCount + ", Mismatched = 0)", ConsoleColor.Green);
}
else
{
    WriteColoredLine(" [WORD TEST  D0..D1000]  : FAIL (Matched = " + wordMatchCount + "/" + wordCount + ", Mismatched = " + wordMismatchCount + ")", ConsoleColor.Red);
}

bool bitPassed = bitCompleted && bitMismatchCount == 0;
if (!bitCompleted)
{
    WriteColoredLine(" [BIT TEST   " + bitAddresses[0] + ".." + bitAddresses[bitCount - 1] + "]   : FAIL (" + bitError + ")", ConsoleColor.Red);
}
else if (bitPassed)
{
    WriteColoredLine(" [BIT TEST   " + bitAddresses[0] + ".." + bitAddresses[bitCount - 1] + "]   : PASS (Matched = " + bitMatchCount + "/" + bitCount + ", Mismatched = 0)", ConsoleColor.Green);
}
else
{
    WriteColoredLine(" [BIT TEST   " + bitAddresses[0] + ".." + bitAddresses[bitCount - 1] + "]   : FAIL (Matched = " + bitMatchCount + "/" + bitCount + ", Mismatched = " + bitMismatchCount + ")", ConsoleColor.Red);
}

bool relayPassed = relayCompleted && relayMismatchCount == 0;
if (!relayCompleted)
{
    WriteColoredLine(" [RELAY TEST M0..M1000]  : FAIL (" + relayError + ")", ConsoleColor.Red);
}
else if (relayPassed)
{
    WriteColoredLine(" [RELAY TEST M0..M1000]  : PASS (Matched = " + relayMatchCount + "/" + relayCount + ", Mismatched = 0)", ConsoleColor.Green);
}
else
{
    WriteColoredLine(" [RELAY TEST M0..M1000]  : FAIL (Matched = " + relayMatchCount + "/" + relayCount + ", Mismatched = " + relayMismatchCount + ")", ConsoleColor.Red);
}

Console.WriteLine("============================================================");

if (wordPassed && bitPassed && relayPassed)
{
    WriteColoredLine(" [OVERALL PASS] Word, Output Bit, and Relay M tests are 100% IDENTICAL.", ConsoleColor.Green);
    return 0;
}
else
{
    WriteColoredLine(" [OVERALL FAIL] One or more tests had errors or mismatches.", ConsoleColor.Red);
    return 1;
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
