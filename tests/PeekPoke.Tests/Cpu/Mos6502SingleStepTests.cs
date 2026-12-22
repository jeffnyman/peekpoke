using System.Text.Json;

using PeekPoke.Cpu;

namespace PeekPoke.Tests.Cpu;

/// <summary>
/// Runs the CPU against the SingleStepTests 6502 suite: ten thousand cases
/// per opcode, each one giving the state before a single instruction, the
/// state after it, and every bus access in between.
/// </summary>
public sealed class Mos6502SingleStepTests
{
    // The 151 documented opcodes. This list is kept here on purpose, rather
    // than read out of the CPU, so the tests don't lean on the thing they're
    // supposed to be checking.
    private static readonly string[] Documented =
    [
        "00", "01", "05", "06", "08", "09", "0a", "0d", "0e", "10", "11", "15", "16", "18", "19", "1d",
        "1e", "20", "21", "24", "25", "26", "28", "29", "2a", "2c", "2d", "2e", "30", "31", "35", "36",
        "38", "39", "3d", "3e", "40", "41", "45", "46", "48", "49", "4a", "4c", "4d", "4e", "50", "51",
        "55", "56", "58", "59", "5d", "5e", "60", "61", "65", "66", "68", "69", "6a", "6c", "6d", "6e",
        "70", "71", "75", "76", "78", "79", "7d", "7e", "81", "84", "85", "86", "88", "8a", "8c", "8d",
        "8e", "90", "91", "94", "95", "96", "98", "99", "9a", "9d", "a0", "a1", "a2", "a4", "a5", "a6",
        "a8", "a9", "aa", "ac", "ad", "ae", "b0", "b1", "b4", "b5", "b6", "b8", "b9", "ba", "bc", "bd",
        "be", "c0", "c1", "c4", "c5", "c6", "c8", "c9", "ca", "cc", "cd", "ce", "d0", "d1", "d5", "d6",
        "d8", "d9", "dd", "de", "e0", "e1", "e4", "e5", "e6", "e8", "e9", "ea", "ec", "ed", "ee", "f0",
        "f1", "f5", "f6", "f8", "f9", "fd", "fe",
    ];

    public static TheoryData<string> DocumentedOpcodes() => [.. Documented];

    [Theory]
    [MemberData(nameof(DocumentedOpcodes))]
    public void DocumentedOpcodeMatchesCycleForCycle(string opcode)
    {
        var path = TestData.Require("65x02", "6502", "v1", $"{opcode}.json");
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));

        var bus = new RecordingBus();
        var cases = 0;

        foreach (var testCase in document.RootElement.EnumerateArray())
        {
            var failure = RunCase(bus, testCase);
            if (failure is not null)
            {
                Assert.Fail(failure);
            }

            cases++;
        }

        Assert.True(cases > 0, "The test file had no cases in it.");
    }

    private static string? RunCase(RecordingBus bus, JsonElement testCase)
    {
        var initial = testCase.GetProperty("initial");
        var final = testCase.GetProperty("final");
        var expectedCycles = testCase.GetProperty("cycles");

        foreach (var cell in initial.GetProperty("ram").EnumerateArray())
        {
            bus.Memory[cell[0].GetInt32()] = cell[1].GetByte();
        }

        bus.Accesses.Clear();

        var cpu = new Mos6502(bus)
        {
            PC = initial.GetProperty("pc").GetUInt16(),
            S = initial.GetProperty("s").GetByte(),
            A = initial.GetProperty("a").GetByte(),
            X = initial.GetProperty("x").GetByte(),
            Y = initial.GetProperty("y").GetByte(),
            P = initial.GetProperty("p").GetByte(),
        };

        // No 6502 instruction runs longer than eight cycles, so the cap is
        // only there to stop a broken CPU from spinning forever.
        do
        {
            cpu.Tick();
        }
        while (!cpu.AtInstructionBoundary && bus.Accesses.Count < 16);

        var problems = new List<string>();

        Check(problems, "PC", final.GetProperty("pc").GetInt32(), cpu.PC);
        Check(problems, "S", final.GetProperty("s").GetInt32(), cpu.S);
        Check(problems, "A", final.GetProperty("a").GetInt32(), cpu.A);
        Check(problems, "X", final.GetProperty("x").GetInt32(), cpu.X);
        Check(problems, "Y", final.GetProperty("y").GetInt32(), cpu.Y);
        Check(problems, "P", final.GetProperty("p").GetInt32(), cpu.P);

        foreach (var cell in final.GetProperty("ram").EnumerateArray())
        {
            var address = cell[0].GetInt32();
            Check(problems, $"RAM ${address:X4}", cell[1].GetInt32(), bus.Memory[address]);
        }

        var expected = expectedCycles.EnumerateArray()
            .Select(cycle => new BusAccess(cycle[0].GetUInt16(), cycle[1].GetByte(), cycle[2].GetString() == "write"))
            .ToList();

        if (!expected.SequenceEqual(bus.Accesses))
        {
            problems.Add("bus activity differs");
        }

        // Wipe everything this case touched so the next one starts clean.
        foreach (var cell in initial.GetProperty("ram").EnumerateArray())
        {
            bus.Memory[cell[0].GetInt32()] = 0;
        }

        foreach (var access in bus.Accesses)
        {
            bus.Memory[access.Address] = 0;
        }

        if (problems.Count == 0)
        {
            return null;
        }

        return string.Join(
            Environment.NewLine,
            $"Case \"{testCase.GetProperty("name").GetString()}\": {string.Join("; ", problems)}",
            $"  initial:  {initial.GetRawText()}",
            $"  expected: {string.Join(", ", expected)}",
            $"  actual:   {string.Join(", ", bus.Accesses)}");
    }

    private static void Check(List<string> problems, string what, int expected, int actual)
    {
        if (expected != actual)
        {
            problems.Add($"{what} expected ${expected:X2} but was ${actual:X2}");
        }
    }
}
