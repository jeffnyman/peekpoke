using PeekPoke.Chips;
using PeekPoke.Cpu;

namespace PeekPoke.Machines.C64;

/// <summary>
/// A Commodore 64: the CPU, the memory, and the chips, wired together and
/// driven one clock cycle at a time.
/// </summary>
/// <remarks>
/// <para>
/// The machine does nothing on its own. It has no thread and no sense of
/// real time. It moves only when you call <see cref="Tick"/> or
/// <see cref="Run"/>, and given the same ROMs and the same inputs it will do
/// exactly the same thing every time.
/// </para>
/// <para>
/// This is a PAL machine, and it's still being built. So far it has a CPU,
/// memory, and a video chip that can draw text. There's no sound and no
/// keyboard yet.
/// </para>
/// </remarks>
public sealed class Commodore64
{
    /// <summary>
    /// Creates a machine with the given ROMs, as if it had just been switched
    /// on. The first seven cycles it runs will be the CPU's reset sequence.
    /// </summary>
    /// <param name="roms">The ROM images for the machine to use.</param>
    public Commodore64(C64RomSet roms)
    {
        ArgumentNullException.ThrowIfNull(roms);
        Memory = new C64Memory(roms);
        Vic = new VicII(Memory);
        Memory.Attach(Vic);
        Cpu = new Mos6502(Memory);
        Reset();
    }

    /// <summary>The CPU.</summary>
    public Mos6502 Cpu { get; }

    /// <summary>The machine's memory, including its ROMs and banking.</summary>
    public C64Memory Memory { get; }

    /// <summary>The video chip.</summary>
    public VicII Vic { get; }

    /// <summary>How many clock cycles the machine has run since it was created.</summary>
    public long Cycles { get; private set; }

    /// <summary>
    /// Presses the reset button. The CPU restarts from the reset vector and
    /// the ROMs are switched back in. RAM keeps its contents, and so does the
    /// video chip, which has no reset line of its own.
    /// </summary>
    public void Reset()
    {
        Memory.Reset();
        Cpu.Reset();
    }

    /// <summary>Runs the whole machine for exactly one clock cycle.</summary>
    public void Tick()
    {
        // The video chip owns the first half of every cycle and the CPU owns
        // the second, so the chip goes first and the CPU sees the result.
        Vic.Tick();
        Cpu.IrqLine = Vic.IrqLine;
        Cpu.Tick();
        Cycles++;
    }

    /// <summary>
    /// Runs the machine until the video chip finishes the frame it's
    /// drawing, which leaves a complete picture in its frame buffer.
    /// </summary>
    /// <remarks>
    /// A PAL frame is 19,656 cycles, so that's how many this runs when it's
    /// called at a frame boundary. Called partway through a frame, it runs
    /// only what's left of it.
    /// </remarks>
    public void RunFrame()
    {
        var frame = Vic.FrameCount;
        do
        {
            Tick();
        }
        while (Vic.FrameCount == frame);
    }

    /// <summary>Runs the machine for a number of clock cycles.</summary>
    /// <param name="cycles">How many cycles to run.</param>
    public void Run(long cycles)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cycles);
        for (var cycle = 0L; cycle < cycles; cycle++)
        {
            Tick();
        }
    }
}
