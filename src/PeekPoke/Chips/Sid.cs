namespace PeekPoke.Chips;

/// <summary>
/// The 6581 SID, the C64's sound chip: three voices, each an oscillator
/// with a volume envelope, mixed down to one output.
/// </summary>
/// <remarks>
/// <para>
/// Each voice has an oscillator that counts around a 24-bit circle at a
/// speed set by its frequency registers, and that count gets turned into
/// one of four waveforms: triangle, sawtooth, pulse, or noise. An
/// envelope generator then shapes how loud the voice is over time, with
/// the attack, decay, sustain, and release a program asks for. Voices can
/// also lean on their neighbors: one can restart another's oscillator
/// (sync), or flip its triangle wave over (ring modulation).
/// </para>
/// <para>
/// Like everything else here, the chip moves one clock cycle at a time
/// and knows nothing about real time. It makes one output value per
/// cycle, close to a million a second, and averages those down to the
/// rate set in <see cref="SampleRate"/>. The samples pile up until the
/// host takes them with <see cref="ReadSamples"/>.
/// </para>
/// <para>
/// Any of the voices can be sent through the chip's one filter on the
/// way out. It can pass the low end, the high end, or a band in the
/// middle, or any mix of those, and its cutoff can be swept around while
/// a note plays, which is where a lot of the chip's character comes from.
/// </para>
/// <para>
/// The digital side of the chip is from the datasheet and from published
/// measurements of real ones. The filter is the datasheet's filter: the
/// cutoff runs in a straight line from 30 Hz to 12 kHz. Real chips don't
/// do that. Their filters were analog, each one came out of the factory
/// a little different, and none of them followed a straight line. So
/// filtered sounds here are the right kind of sound without being a match
/// for any particular C64. And the averaging down to the sample rate is
/// plain averaging, so very high notes can alias.
/// </para>
/// <para>
/// Selecting more than one waveform at once is something the datasheet
/// warns against and programs do anyway. The chip ties the waveforms'
/// outputs together, and what comes out is settled by an analog tug of
/// war that differs a little from one chip to the next. Here it's a
/// small model of that tug of war, with its handful of numbers fitted to
/// samples of one real chip, and it comes out the same as those samples
/// nearly everywhere. The combination also reaches back into the chip:
/// it can clear bits in the noise generator, which is how a voice ends
/// up unable to make noise until the test bit revives it, and it can
/// knock the top bit off the oscillator's count. Both happen here, the
/// way test programs show real chips doing it.
/// </para>
/// </remarks>
public sealed class Sid
{
    /// <summary>How fast a PAL C64 clocks the chip, in cycles a second.</summary>
    public const int PalClockFrequency = 985_248;

    private const int RegisterCount = 0x20;
    private const int VoiceCount = 3;

    // A voice at full tilt swings this far either side of zero: half the
    // waveform's twelve bits, times the envelope's eight.
    private const int VoicePeak = 0x800 * 0xFF;

    // The 6581's output doesn't rest at zero. It sits well off to one
    // side, so turning the volume register up and down moves the output
    // even when no voice is making a sound. Programs play sampled sound
    // that way, four bits at a time. The real offset varies from chip to
    // chip. This puts it at one voice's worth.
    private const int OutputOffset = VoicePeak;

    // After the chip, the C64's audio goes through a capacitor that
    // blocks anything steady and lets through anything that moves. This
    // is the frequency below which it starts to cut.
    private const double OutputCouplingHertz = 16.0;

    // The datasheet's range for the filter cutoff, spread evenly over the
    // 2,048 values the cutoff registers can hold.
    private const double LowestCutoffHertz = 30.0;
    private const double HighestCutoffHertz = 12_000.0;
    private const int HighestCutoffSetting = 0x7FF;

    // How sharply the filter peaks at its cutoff, as the Q of a second
    // order filter. With the resonance register at zero it's as flat as
    // such a filter gets. The datasheet gives no numbers for the top end.
    // Real 6581s are known for a mild resonance, so this stays mild.
    private const double LeastResonance = 0.707;
    private const double ResonanceRange = 1.0;

    private const byte LowPass = 0x10;
    private const byte BandPass = 0x20;
    private const byte HighPass = 0x40;

    private readonly int _clockFrequency;
    private readonly Voice[] _voices = [new(), new(), new()];

    private byte _volume;
    private bool _voice3Off;
    private byte _bus;

    private int _cutoffSetting;
    private byte _resonance;
    private byte _routing;
    private byte _filterMode;

    // The filter: two integrators in a loop. The first one's output is
    // the band in the middle, the second one's is the low end, and what
    // goes into the first is the high end.
    private double _band;
    private double _low;
    private double _cutoffStep;
    private double _damping;

    private int _sampleRate = 44_100;
    private float[] _samples;
    private int _firstSample;
    private int _sampleCount;

    // Turning cycles into samples: a running total of the output since
    // the last sample, and how far along the way to the next one.
    private double _sum;
    private int _summed;
    private int _phase;
    private double _lastIn;
    private double _lastOut;
    private double _coupling;

    /// <summary>Creates a chip clocked at the given frequency.</summary>
    /// <param name="clockFrequency">
    /// How many times a second the chip will be ticked. It has no way of
    /// knowing otherwise, and needs to in order to make samples at the
    /// right rate.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The frequency is zero or less.
    /// </exception>
    public Sid(int clockFrequency = PalClockFrequency)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clockFrequency);
        _clockFrequency = clockFrequency;
        _samples = new float[_sampleRate];
        UpdateCoupling();
        Reset();
    }

    /// <summary>
    /// How many samples a second to make. 44,100 unless told otherwise.
    /// Changing it throws away any samples waiting to be read.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The rate is zero or less, or more than the chip's clock.
    /// </exception>
    public int SampleRate
    {
        get => _sampleRate;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, _clockFrequency);
            _sampleRate = value;
            _samples = new float[value];
            _firstSample = 0;
            _sampleCount = 0;
            _sum = 0;
            _summed = 0;
            _phase = 0;
            UpdateCoupling();
        }
    }

    /// <summary>How many samples are waiting to be read.</summary>
    /// <remarks>
    /// The chip holds on to at most a second's worth. If nobody reads
    /// them, the oldest are dropped to make room, so a host that doesn't
    /// care about sound can simply ignore all this.
    /// </remarks>
    public int SamplesAvailable => _sampleCount;

    /// <summary>
    /// What's on the first paddle input. Reads back from the chip's POTX
    /// register. With no paddle plugged in it's 255.
    /// </summary>
    public byte PotX { get; set; } = 0xFF;

    /// <summary>
    /// What's on the second paddle input. Reads back from the chip's POTY
    /// register. With no paddle plugged in it's 255.
    /// </summary>
    public byte PotY { get; set; } = 0xFF;

    /// <summary>
    /// Takes samples out, oldest first. Each is one channel of sound
    /// between -1 and 1.
    /// </summary>
    /// <param name="destination">Where to put them.</param>
    /// <returns>
    /// How many were written: all that were waiting, or as many as there
    /// was room for.
    /// </returns>
    public int ReadSamples(Span<float> destination)
    {
        var count = Math.Min(destination.Length, _sampleCount);
        for (var index = 0; index < count; index++)
        {
            destination[index] = _samples[(_firstSample + index) % _samples.Length];
        }

        _firstSample = (_firstSample + count) % _samples.Length;
        _sampleCount -= count;
        return count;
    }

    /// <summary>
    /// Pulls the chip's reset line: every register goes to zero and every
    /// voice falls silent. The oscillators aren't touched: they stay
    /// wherever they had counted to. Samples already made are kept.
    /// </summary>
    public void Reset()
    {
        foreach (var voice in _voices)
        {
            voice.Reset();
        }

        _volume = 0;
        _voice3Off = false;
        _bus = 0;

        _cutoffSetting = 0;
        _resonance = 0;
        _routing = 0;
        _filterMode = 0;
        _band = 0;
        _low = 0;
        UpdateFilter();
    }

    /// <summary>Runs the chip for one clock cycle.</summary>
    public void Tick()
    {
        foreach (var voice in _voices)
        {
            voice.StepOscillator();
        }

        // Sync: a voice restarts its oscillator whenever the one before
        // it comes around to the halfway mark. Voice 1 follows voice 3.
        for (var index = 0; index < VoiceCount; index++)
        {
            _voices[index].SyncTo(_voices[(index + VoiceCount - 1) % VoiceCount]);
        }

        // Each voice goes one of two ways: through the filter, or
        // straight to the output. Voice 3 can also be switched off, but
        // only on the straight path. Sent through the filter, it's heard
        // no matter what.
        var direct = 0;
        var filtered = 0;
        for (var index = 0; index < VoiceCount; index++)
        {
            var voice = _voices[index];
            voice.StepEnvelope();

            var ringSource = _voices[(index + VoiceCount - 1) % VoiceCount];
            voice.HoldOutput(ringSource);
            var output = (voice.Waveform(ringSource) - 0x800) * voice.Level;
            voice.WriteBack(ringSource);

            if ((_routing & (1 << index)) != 0)
            {
                filtered += output;
            }
            else if (index != 2 || !_voice3Off)
            {
                direct += output;
            }
        }

        AddToSample((direct + Filter(filtered) + OutputOffset) * _volume);
    }

    /// <summary>Reads a register.</summary>
    /// <param name="address">
    /// The address being read. Only the low five bits matter, so the
    /// registers repeat every 32 addresses.
    /// </param>
    /// <returns>
    /// The register's value. Only four can really be read: the two
    /// paddles, voice 3's oscillator, and voice 3's envelope. The rest
    /// give back whatever last went across the chip's data lines, in
    /// either direction: the last value written, or the last value read
    /// from one of those four.
    /// </returns>
    public byte Read(ushort address)
    {
        switch (address & (RegisterCount - 1))
        {
            case 0x19:
                _bus = PotX;
                break;

            case 0x1A:
                _bus = PotY;
                break;

            case 0x1B:
                _bus = (byte)(_voices[2].Waveform(_voices[1]) >> 4);
                break;

            case 0x1C:
                _bus = _voices[2].Level;
                break;
        }

        return _bus;
    }

    /// <summary>Writes a register.</summary>
    /// <param name="address">
    /// The address being written. Only the low five bits matter.
    /// </param>
    /// <param name="value">The value to write.</param>
    public void Write(ushort address, byte value)
    {
        var register = address & (RegisterCount - 1);
        _bus = value;

        if (register < VoiceCount * 7)
        {
            var voice = register / 7;
            _voices[voice].Write(register % 7, value, _voices[(voice + VoiceCount - 1) % VoiceCount]);
        }
        else
        {
            switch (register)
            {
                // The cutoff is eleven bits: three here, eight in the next.
                case 0x15:
                    _cutoffSetting = (_cutoffSetting & 0x7F8) | (value & 0x07);
                    UpdateFilter();
                    break;

                case 0x16:
                    _cutoffSetting = (_cutoffSetting & 0x007) | (value << 3);
                    UpdateFilter();
                    break;

                // Bit 3 would send the external audio input through the
                // filter. Nothing is plugged into it here.
                case 0x17:
                    _resonance = (byte)(value >> 4);
                    _routing = (byte)(value & 0x07);
                    UpdateFilter();
                    break;

                case 0x18:
                    _volume = (byte)(value & 0x0F);
                    _filterMode = (byte)(value & (LowPass | BandPass | HighPass));
                    _voice3Off = (value & 0x80) != 0;
                    break;
            }
        }
    }

    // Runs the filter for one cycle and gives back whichever of its
    // outputs the mode bits ask for, added together. With none chosen,
    // whatever was sent into the filter is simply not heard.
    private double Filter(int input)
    {
        var high = input - _low - (_damping * _band);
        _band += _cutoffStep * high;
        _low += _cutoffStep * _band;

        var output = 0.0;
        if ((_filterMode & LowPass) != 0)
        {
            output += _low;
        }

        if ((_filterMode & BandPass) != 0)
        {
            output += _band;
        }

        if ((_filterMode & HighPass) != 0)
        {
            output += high;
        }

        return output;
    }

    private void UpdateFilter()
    {
        var cutoff = LowestCutoffHertz
            + ((HighestCutoffHertz - LowestCutoffHertz) * _cutoffSetting / HighestCutoffSetting);
        _cutoffStep = 2 * Math.Sin(Math.PI * cutoff / _clockFrequency);
        _damping = 1.0 / (LeastResonance + (ResonanceRange * _resonance / 15.0));
    }

    private void AddToSample(double output)
    {
        _sum += output;
        _summed++;

        _phase += _sampleRate;
        if (_phase < _clockFrequency)
        {
            return;
        }

        _phase -= _clockFrequency;

        // Three voices and the offset, all at full volume, is as loud as
        // it gets.
        var level = _sum / _summed / (15.0 * 4 * VoicePeak);
        _sum = 0;
        _summed = 0;

        var coupled = _coupling * (_lastOut + level - _lastIn);
        _lastIn = level;
        _lastOut = coupled;

        if (_sampleCount == _samples.Length)
        {
            _firstSample = (_firstSample + 1) % _samples.Length;
            _sampleCount--;
        }

        _samples[(_firstSample + _sampleCount) % _samples.Length] = (float)Math.Clamp(coupled * 2, -1.0, 1.0);
        _sampleCount++;
    }

    private void UpdateCoupling()
    {
        var timeConstant = 1.0 / (2 * Math.PI * OutputCouplingHertz);
        _coupling = timeConstant / (timeConstant + (1.0 / _sampleRate));
    }

    private sealed class Voice
    {
        private const byte Gate = 0x01;
        private const byte Sync = 0x02;
        private const byte Ring = 0x04;
        private const byte Test = 0x08;
        private const byte Triangle = 0x10;
        private const byte Sawtooth = 0x20;
        private const byte Pulse = 0x40;
        private const byte Noise = 0x80;

        private const int GateDelay = 4;
        private const int RateCounterStates = 0x7FFF;

        private const uint Halfway = 0x800000;
        private const uint NoiseClockBit = 0x080000;
        private const uint NoiseAllOnes = 0x7FFFFF;

        // Holding the test bit doesn't clear the noise generator at once.
        // Its bits drift up to ones over a while. How long varies from
        // chip to chip: test programs written against real 6581s show
        // that two frames isn't enough and that half a minute is plenty.
        // This is about a second.
        private const int CyclesToClearNoise = 1_000_000;

        // With no waveform selected, the output isn't driven by anything
        // and holds on to the last value it had, which then leaks away.
        // How long that takes varies from chip to chip. This is a couple
        // of seconds.
        private const int CyclesToForgetOutput = 2_000_000;

        // How many cycles go by between steps of the envelope at each of
        // the sixteen speeds. An attack is 255 steps, and these make the
        // times in the datasheet: 2 milliseconds for the fastest, 8
        // seconds for the slowest.
        // Where in the noise generator each of its eight output bits
        // comes from, lowest first.
        private static readonly int[] NoiseTaps = [0, 2, 5, 9, 11, 14, 18, 20];

        // What comes out when more than one of triangle, sawtooth, and
        // pulse are selected together. The chip ties their outputs
        // together line by line, and the result is an analog tug of war
        // that mostly ends in silence. See TieTogether for the model.
        // The lowest four lines can't be read back from the chip, so
        // nothing is known about them, and they borrow the fifth's
        // number. The same goes for the top line where the sawtooth is
        // involved, which borrows from the one below.
        private static readonly int[] TriangleSawtooth = TieTogether(
            0.05,
            [0.9976, 0.9976, 0.9976, 0.9976, 0.9976, 0.9976, 0.9976, 0.9976, 0.9976, 0.9977, 0.9977, 0.9977]);

        private static readonly int[] TrianglePulse = TieTogether(
            0.89,
            [0.7374, 0.7374, 0.7374, 0.7374, 0.7374, 0.7407, 0.7443, 0.7374, 0.7295, 0.7099, 0.7033, 0.6681]);

        private static readonly int[] SawtoothPulse = TieTogether(
            0.94,
            [0.7294, 0.7294, 0.7294, 0.7294, 0.7294, 0.7253, 0.7231, 0.7107, 0.7134, 0.6992, 0.6974, 0.6974]);

        private static readonly int[] AllThree = TieTogether(
            0.76,
            [0.9008, 0.9008, 0.9008, 0.9008, 0.9008, 0.8469, 0.8469, 0.8413, 0.8581, 0.8165, 0.7958, 0.7958]);

        // Noise and pulse together are a special case. The pulse ties
        // all twelve lines to each other, and the noise generator only
        // drives the top eight, leaving the bottom four low. That's
        // already nearly enough to drag everything down: with every
        // noise bit set, the lowest two still read as zero, and with
        // even one bit clear the whole output collapses.
        private static readonly int[] NoisePulse = TieTogether(
            0.96,
            [0.68, 0.68, 0.68, 0.68, 0.68, 0.68, 0.68, 0.68, 0.68, 0.68, 0.68, 0.68]);

        // The same tug of war, but asking a different question: not
        // whether a line reads as low, but whether it's low enough to
        // drag the noise generator's bit down with it. A line can sag
        // far enough to read as low and still not manage that.
        private static readonly int[] NoisePulseHeld = TieTogether(
            0.96,
            [0.65, 0.65, 0.65, 0.65, 0.65, 0.65, 0.65, 0.65, 0.65, 0.65, 0.65, 0.65]);

        private static readonly int[] RatePeriods =
            [9, 32, 63, 95, 149, 220, 267, 313, 392, 977, 1954, 3126, 3907, 11720, 19532, 31251];

        private ushort _frequency;
        private ushort _pulseWidth;
        private byte _control;
        private byte _attack;
        private byte _decay;
        private byte _sustain;
        private byte _release;

        // A chip that has just been switched on has its oscillators at
        // this value, every other bit set, and its noise generator one
        // step on from all ones.
        private uint _accumulator = 0x555555;
        private bool _passedHalfway;
        private bool _pulseHigh;
        private uint _noise = NoiseAllOnes - 1;
        private int _testHeldFor;
        private int _noiseShiftDue;
        private int _heldOutput;
        private int _heldOutputAge = CyclesToForgetOutput;

        private Phase _phase = Phase.Release;
        private int _rateCounter;
        private int _slowdownCounter;
        private int _slowdown = 1;
        private bool _restingAtZero = true;
        private int _gateLine;
        private bool _attackStarting;
        private int _stepDue;

        private enum Phase
        {
            Attack,
            DecayAndSustain,
            Release,
        }

        // How loud the envelope has the voice right now, 0 to 255.
        public byte Level { get; private set; }

        public void Reset()
        {
            _frequency = 0;
            _pulseWidth = 0;
            _control = 0;
            _attack = _decay = _sustain = _release = 0;
            _passedHalfway = false;
            _testHeldFor = 0;
            _noiseShiftDue = 0;
            _phase = Phase.Release;
            _rateCounter = 0;
            _slowdownCounter = 0;
            _slowdown = 1;
            _restingAtZero = true;
            _gateLine = 0;
            _attackStarting = false;
            _stepDue = 0;
            Level = 0;
        }

        public void Write(int register, byte value, Voice ringSource)
        {
            switch (register)
            {
                case 0:
                    _frequency = (ushort)((_frequency & 0xFF00) | value);
                    break;

                case 1:
                    _frequency = (ushort)((_frequency & 0x00FF) | (value << 8));
                    break;

                case 2:
                    _pulseWidth = (ushort)((_pulseWidth & 0x0F00) | value);
                    break;

                case 3:
                    _pulseWidth = (ushort)((_pulseWidth & 0x00FF) | ((value & 0x0F) << 8));
                    break;

                case 4:
                    WriteControl(value, ringSource);
                    break;

                case 5:
                    _attack = (byte)(value >> 4);
                    _decay = (byte)(value & 0x0F);
                    break;

                case 6:
                    _sustain = (byte)(value >> 4);
                    _release = (byte)(value & 0x0F);
                    break;
            }
        }

        public void StepOscillator()
        {
            // The test bit holds the oscillator at zero for as long as
            // it's set, and stops the noise generator. Held long enough,
            // it fills the noise generator with ones.
            if ((_control & Test) != 0)
            {
                _accumulator = 0;
                _passedHalfway = false;
                _pulseHigh = true;
                _noiseShiftDue = 0;

                if (_testHeldFor < CyclesToClearNoise && ++_testHeldFor == CyclesToClearNoise)
                {
                    _noise = NoiseAllOnes;
                }

                return;
            }

            // The pulse comparison takes a cycle to come through, so the
            // pulse output goes by where the oscillator was a cycle ago.
            _pulseHigh = (_accumulator >> 12) >= _pulseWidth;

            var before = _accumulator;
            _accumulator = (_accumulator + _frequency) & 0xFFFFFF;
            _passedHalfway = (before & Halfway) == 0 && (_accumulator & Halfway) != 0;

            // The noise generator is a 23-bit shift register that moves
            // along one place each time bit 19 of the oscillator goes
            // high, taking in bits 22 and 17 exclusive-ored together.
            // The move takes two cycles to come through.
            if (_noiseShiftDue > 0 && --_noiseShiftDue == 0)
            {
                // With noise and pulse tied together, lines that have
                // sagged don't change the generator while it sits
                // still, but they do get picked up as it steps.
                if ((_control & 0xF0) == (Noise | Pulse) && _pulseHigh)
                {
                    WriteBackToNoise(NoisePulseHeld[NoiseOutput() << 4]);
                }

                var incoming = ((_noise >> 22) ^ (_noise >> 17)) & 1;
                _noise = ((_noise << 1) | incoming) & NoiseAllOnes;
            }

            if ((before & NoiseClockBit) == 0 && (_accumulator & NoiseClockBit) != 0)
            {
                _noiseShiftDue = 2;
            }
        }

        public void SyncTo(Voice source)
        {
            if ((_control & Sync) != 0 && source._passedHalfway)
            {
                _accumulator = 0;
            }
        }

        // Remembers what the output was, for when no waveform is
        // selected and the output is left to hold its last value.
        public void HoldOutput(Voice ringSource)
        {
            if ((_control & 0xF0) != 0)
            {
                _heldOutput = Waveform(ringSource);
                _heldOutputAge = 0;
            }
            else if (_heldOutputAge < CyclesToForgetOutput)
            {
                _heldOutputAge++;
            }
        }

        // The oscillator's count as the selected waveform, twelve bits.
        public int Waveform(Voice ringSource)
        {
            if ((_control & 0xF0) == 0)
            {
                return _heldOutputAge < CyclesToForgetOutput ? _heldOutput : 0;
            }

            var output = Lines(_control, ringSource);

            if ((_control & Noise) != 0)
            {
                output &= NoiseOutput() << 4;

                if ((_control & Pulse) != 0)
                {
                    output = NoisePulse[output];
                }
            }

            return output;
        }

        // What the selected waveforms put on the twelve output lines,
        // leaving the noise generator out of it.
        private int Lines(byte control, Voice ringSource)
        {
            // The top bit says whether the triangle is on its way up or
            // down. Ring modulation flips that whenever the neighbor's
            // top bit is clear. And with the sawtooth selected as well,
            // the wave never turns around at all.
            var falling = (_accumulator & Halfway) != 0;
            if ((control & Ring) != 0)
            {
                falling ^= (ringSource._accumulator & Halfway) == 0;
            }

            if ((control & Sawtooth) != 0)
            {
                falling = false;
            }

            // The triangle only has eleven bits to it. Its lowest line
            // is always low.
            var triangle = (int)(((falling ? ~_accumulator : _accumulator) >> 11) & 0xFFE);
            var sawtooth = (int)(_accumulator >> 12);
            var pulseHigh = (control & Test) != 0 || _pulseHigh;

            return (control & (Triangle | Sawtooth | Pulse)) switch
            {
                Triangle => triangle,
                Sawtooth => sawtooth,
                Pulse => pulseHigh ? 0xFFF : 0x000,
                Triangle | Sawtooth => TriangleSawtooth[triangle & sawtooth],
                Triangle | Pulse => pulseHigh ? TrianglePulse[triangle] : 0x000,
                Sawtooth | Pulse => pulseHigh ? SawtoothPulse[sawtooth] : 0x000,
                Triangle | Sawtooth | Pulse => pulseHigh ? AllThree[triangle & sawtooth] : 0x000,
                _ => 0xFFF,
            };
        }

        // Eight of the shift register's bits, scattered along its length,
        // make the top eight bits of the noise output.
        private int NoiseOutput()
        {
            var output = 0;
            for (var bit = 0; bit < NoiseTaps.Length; bit++)
            {
                output |= (int)((_noise >> NoiseTaps[bit]) & 1) << bit;
            }

            return output;
        }

        // Selecting noise together with another waveform ties the two
        // together on the output lines, and a line that the other
        // waveform holds low drags the noise generator's bit down with
        // it. The bit stays cleared afterwards. Do this for long and the
        // generator ends up all zeros and silent, until the test bit
        // fills it again.
        private void WriteBackToNoise(int lines)
        {
            for (var bit = 0; bit < NoiseTaps.Length; bit++)
            {
                if ((lines & (0x010 << bit)) == 0)
                {
                    _noise &= ~(1u << NoiseTaps[bit]);
                }
            }
        }

        // The other thing the output lines can reach back into is the
        // oscillator itself. The top line goes straight to the top bit
        // of the count by way of the sawtooth's switch, so if a
        // combination of waveforms holds that line low while the
        // sawtooth is selected, the count loses its top bit.
        public void WriteBack(Voice ringSource)
        {
            if ((_control & Test) != 0)
            {
                return;
            }

            var combined = (_control & 0xF0) is not (0 or Triangle or Sawtooth or Pulse or Noise);
            if (!combined)
            {
                return;
            }

            if ((_control & Noise) != 0)
            {
                WriteBackToNoise(Lines(_control, ringSource));
            }

            if ((_control & Sawtooth) != 0 && (Waveform(ringSource) & 0x800) == 0)
            {
                _accumulator &= ~Halfway;
            }
        }

        // Works out what comes of tying a set of waveforms together.
        // Given the lines as they'd be if the waveforms simply agreed or
        // didn't, each line that would be high stays high only if enough
        // of the others are high as well, with nearer lines counting for
        // more. How quickly that falls off with distance, and how much is
        // enough for each line, were fitted to samples of a real chip.
        private static int[] TieTogether(double falloff, ReadOnlySpan<double> enough)
        {
            var table = new int[0x1000];
            for (var lines = 0; lines < table.Length; lines++)
            {
                for (var line = 0; line < 12; line++)
                {
                    if ((lines & (1 << line)) == 0)
                    {
                        continue;
                    }

                    var high = 0.0;
                    var all = 0.0;
                    for (var other = 0; other < 12; other++)
                    {
                        var weight = Math.Pow(falloff, Math.Abs(line - other));
                        all += weight;
                        if ((lines & (1 << other)) != 0)
                        {
                            high += weight;
                        }
                    }

                    if (high / all >= enough[line])
                    {
                        table[lines] |= 1 << line;
                    }
                }
            }

            return table;
        }

        public void StepEnvelope()
        {
            StepGate();

            if (_stepDue > 0 && --_stepDue == 0)
            {
                TakeStep();
            }

            // For the one cycle in which an attack starts, the chip
            // goes by the decay rate. Should the counter come up to
            // the attack rate's mark in that very cycle, it's missed.
            var rate = _phase switch
            {
                Phase.Attack => _attackStarting ? _decay : _attack,
                Phase.DecayAndSustain => _decay,
                _ => _release,
            };
            _attackStarting = false;

            // The counter is fifteen bits and only ever compared for an
            // exact match. Set a faster rate after it has already gone
            // past that rate's mark, and it has to go all the way around
            // before it gets there. Real chips do this, and music
            // written for them works around it. All the way around is
            // 32,767 cycles and not 32,768: the counter is the kind that
            // shifts instead of adding, and that kind skips one value.
            if (++_rateCounter == RateCounterStates)
            {
                _rateCounter = 0;
            }

            if (_rateCounter != RatePeriods[rate])
            {
                return;
            }

            _rateCounter = 0;

            // An attack climbs in a straight line. Decay and release fall
            // away in a curve, done by taking steps less and less often
            // the lower the level gets. Either way the step doesn't land
            // at once: it takes a cycle to come through, and a cycle
            // more when it had to wait its turn.
            if (_phase == Phase.Attack)
            {
                _slowdownCounter = 0;
                _stepDue = 1;
            }
            else if (++_slowdownCounter == _slowdown)
            {
                _slowdownCounter = 0;
                _stepDue = _slowdown > 1 ? 2 : 1;
            }
        }

        // A step moves the level whichever way the envelope is going by
        // the time the step lands, which may not be the way it was going
        // when the step was set off.
        private void TakeStep()
        {
            if (_restingAtZero)
            {
                return;
            }

            switch (_phase)
            {
                case Phase.Attack:
                    // An attack normally ends at the top. Start one when
                    // the level is already there, though, and the next
                    // step takes it over the top and around to zero,
                    // where it stays.
                    Level++;

                    if (Level == 0xFF)
                    {
                        _phase = Phase.DecayAndSustain;
                    }

                    break;

                case Phase.DecayAndSustain:
                    if (Level != _sustain * 0x11)
                    {
                        Level--;
                    }

                    break;

                default:
                    Level--;
                    break;
            }

            switch (Level)
            {
                case 0xFF:
                    _slowdown = 1;
                    break;

                case 0x5D:
                    _slowdown = 2;
                    break;

                case 0x36:
                    _slowdown = 4;
                    break;

                case 0x1A:
                    _slowdown = 8;
                    break;

                case 0x0E:
                    _slowdown = 16;
                    break;

                case 0x06:
                    _slowdown = 30;
                    break;

                case 0x00:
                    _slowdown = 1;
                    _restingAtZero = true;
                    break;
            }
        }

        // The gate bit takes a few cycles to get from the register to
        // the envelope.
        private void StepGate()
        {
            var was = (_gateLine >> (GateDelay - 1)) & 1;
            _gateLine = ((_gateLine << 1) | (_control & Gate)) & 0xFF;
            var now = (_gateLine >> (GateDelay - 1)) & 1;

            if (now == 1 && was == 0)
            {
                _phase = Phase.Attack;
                _attackStarting = true;
                _restingAtZero = false;
            }
            else if (now == 0 && was == 1)
            {
                _phase = Phase.Release;
            }
        }

        private void WriteControl(byte value, Voice ringSource)
        {
            var was = _control;
            var wasTesting = (was & Test) != 0;
            _control = value;

            // Letting go of the test bit moves the noise generator along
            // one step, taking in the opposite of its bit 17.
            if (wasTesting && (value & Test) == 0)
            {
                // If noise was tied to a triangle or sawtooth before
                // this and still is, the lines that waveform holds low
                // get into the step.
                var shared = (byte)(was & value);
                if ((shared & Noise) != 0 && (shared & (Triangle | Sawtooth)) != 0)
                {
                    WriteBackToNoise(Lines((byte)(shared | Test), ringSource));
                }
                else if ((was & 0xF0) == (Noise | Pulse) && (value & Pulse) == 0)
                {
                    // Noise and pulse alone, with the pulse going away:
                    // whatever lines had sagged far enough get into
                    // the step.
                    WriteBackToNoise(NoisePulseHeld[NoiseOutput() << 4]);
                }
                else if ((shared & Noise) != 0 && (shared & Pulse) != 0 && (was & (Triangle | Sawtooth)) != 0)
                {
                    // Dropping the triangle or sawtooth but keeping
                    // the pulse lets the lines start back up, and the
                    // lowest three don't make it in time.
                    WriteBackToNoise(0xF8F);
                }

                _noise = ((_noise << 1) | (~(_noise >> 17) & 1)) & NoiseAllOnes;
                _testHeldFor = 0;
            }
        }
    }
}
