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
/// for any particular C64. Beyond that, selecting more than one waveform
/// at once gives the bits they have in common, which is roughly what the
/// real chip does and not exactly. On a real chip the combination also
/// leaks back into the noise generator and the oscillator, and none of
/// that happens here. And the averaging down to the sample rate is plain
/// averaging, so very high notes can alias.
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
            _voices[register / 7].Write(register % 7, value);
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

        public void Write(int register, byte value)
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
                    WriteControl(value);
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

            var output = 0xFFF;

            if ((_control & Triangle) != 0)
            {
                // The top bit says whether the wave is on its way up or
                // down. Ring modulation flips that whenever the
                // neighbor's top bit is clear. And with the sawtooth
                // selected as well, the wave never turns around at all.
                var falling = (_accumulator & Halfway) != 0;
                if ((_control & Ring) != 0)
                {
                    falling ^= (ringSource._accumulator & Halfway) == 0;
                }

                if ((_control & Sawtooth) != 0)
                {
                    falling = false;
                }

                var count = falling ? ~_accumulator : _accumulator;
                output &= (int)((count >> 11) & 0xFFF);
            }

            if ((_control & Sawtooth) != 0)
            {
                output &= (int)(_accumulator >> 12);
            }

            if ((_control & Pulse) != 0)
            {
                var high = (_control & Test) != 0 || _pulseHigh;
                output &= high ? 0xFFF : 0x000;
            }

            if ((_control & Noise) != 0)
            {
                // Eight of the shift register's bits, scattered along
                // its length, make the top eight bits of the output.
                var bits =
                    (((_noise >> 20) & 1) << 7)
                    | (((_noise >> 18) & 1) << 6)
                    | (((_noise >> 14) & 1) << 5)
                    | (((_noise >> 11) & 1) << 4)
                    | (((_noise >> 9) & 1) << 3)
                    | (((_noise >> 5) & 1) << 2)
                    | (((_noise >> 2) & 1) << 1)
                    | (_noise & 1);
                output &= (int)(bits << 4);
            }

            return output;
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

        private void WriteControl(byte value)
        {
            var wasTesting = (_control & Test) != 0;
            _control = value;

            // Letting go of the test bit moves the noise generator along
            // one step, taking in the opposite of its bit 17.
            if (wasTesting && (value & Test) == 0)
            {
                _noise = ((_noise << 1) | (~(_noise >> 17) & 1)) & NoiseAllOnes;
                _testHeldFor = 0;
            }

        }
    }
}
