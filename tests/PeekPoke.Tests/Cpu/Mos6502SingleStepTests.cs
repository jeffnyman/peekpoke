using System.Globalization;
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
    public static TheoryData<string> AllOpcodes() =>
        [.. Enumerable.Range(0, 256).Select(opcode => opcode.ToString("x2", CultureInfo.InvariantCulture))];

    [Theory]
    [MemberData(nameof(AllOpcodes))]
    public void OpcodeMatchesCycleForCycle(string opcode)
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
        // only there to stop a broken CPU from spinning forever. The opcodes
        // that jam the CPU never finish at all, so for those the test data
        // records a fixed number of cycles and that's how many get run.
        var expectedCount = expectedCycles.GetArrayLength();
        var mispredictedWrite = false;
        do
        {
            // The CPU has to know ahead of time whether a cycle will write,
            // because that decides whether RDY can hold it up. Check its
            // answer against what it then goes and does.
            var saysItWillWrite = cpu.WritesNextCycle;
            cpu.Tick();
            mispredictedWrite |= saysItWillWrite != bus.Accesses[^1].IsWrite;
        }
        while (cpu.IsJammed
            ? bus.Accesses.Count < expectedCount
            : !cpu.AtInstructionBoundary && bus.Accesses.Count < 16);

        var problems = new List<string>();

        if (mispredictedWrite)
        {
            problems.Add("WritesNextCycle got a cycle wrong");
        }

        Check(problems, "PC", final.GetProperty("pc").GetInt32(), cpu.PC);
        Check(problems, "S", final.GetProperty("s").GetInt32(), cpu.S);
        Check(problems, "A", final.GetProperty("a").GetInt32(), cpu.A);
        Check(problems, "X", final.GetProperty("x").GetInt32(), cpu.X);
        Check(problems, "Y", final.GetProperty("y").GetInt32(), cpu.Y);

        // Some of the test files record the status with the break bit set and
        // some don't. The break bit isn't a real flag inside the CPU, so it's
        // left out of the comparison.
        Check(problems, "P", final.GetProperty("p").GetInt32() & ~0x10, cpu.P);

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
