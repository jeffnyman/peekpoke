namespace PeekPoke.Peripherals.Cartridges;

// A 512K flash memory chip of the Am29F040 kind, as its datasheet
// describes it from the outside.
//
// Flash reads like ROM. Writing to it doesn't store anything by itself:
// writes are commands, and a command only counts after two "unlock"
// writes that a program gone astray is unlikely to make by accident,
// $AA to address $555 and then $55 to address $2AA. Only the low eleven
// address lines are looked at for those. After the unlock comes the
// command, again at $555:
//
//   $A0  program: the next write is the one that stores a byte
//   $80  erase: needs a second unlock, then $30 written anywhere in a
//        64K sector to erase that sector, or $10 at $555 to erase the
//        whole chip
//   $90  autoselect: reads answer with who made the chip and what it
//        is, until the chip is told to go back to reading
//   $F0  go back to reading
//
// Programming can only turn ones into zeros. Erasing is what turns
// everything back into ones, and it only comes a sector at a time.
//
// A real chip takes a few microseconds to program a byte and about a
// second to erase a sector, and answers reads with status bits while
// it's busy. This one is done by the time anyone can look, which a
// program that polls for "finished" sees as finishing at once.
internal sealed class FlashChip
{
    public const int Size = 0x80000;

    private const int SectorSize = 0x10000;
    private const int FirstUnlockAddress = 0x555;
    private const int SecondUnlockAddress = 0x2AA;

    private const byte Manufacturer = 0x01;
    private const byte Device = 0xA4;

    private readonly byte[] _cells = new byte[Size];
    private State _state;

    public FlashChip() => Array.Fill(_cells, (byte)0xFF);

    private enum State
    {
        Reading,
        Unlocking,
        Unlocked,
        Programming,
        EraseAsked,
        EraseUnlocking,
        EraseUnlocked,
        Autoselect,
    }

    // Whether a program has changed anything the chip holds. Whoever
    // saves the chip's contents somewhere sets it back.
    public bool Changed { get; set; }

    // The chip's contents, a part at a time.
    public ReadOnlySpan<byte> Contents(int address, int length) => _cells.AsSpan(address, length);

    // Puts bytes in without going through the commands, the way a chip
    // arrives from whoever programmed it.
    public void Fill(int address, ReadOnlySpan<byte> data) => data.CopyTo(_cells.AsSpan(address));

    public byte Read(int address)
    {
        if (_state == State.Autoselect)
        {
            switch (address & 0xFF)
            {
                case 0x00:
                    return Manufacturer;
                case 0x01:
                    return Device;

                // Whether the sector is protected against writing. None
                // of them is.
                case 0x02:
                    return 0x00;
            }
        }

        return _cells[address];
    }

    public void Write(int address, byte value)
    {
        var where = address & 0x7FF;

        switch (_state)
        {
            case State.Programming:
                Changed = Changed || (_cells[address] & value) != _cells[address];
                _cells[address] &= value;
                _state = State.Reading;
                return;

            case State.Reading:
            case State.EraseAsked:
                if (where == FirstUnlockAddress && value == 0xAA)
                {
                    _state = _state == State.Reading ? State.Unlocking : State.EraseUnlocking;
                    return;
                }

                break;

            case State.Unlocking:
            case State.EraseUnlocking:
                if (where == SecondUnlockAddress && value == 0x55)
                {
                    _state = _state == State.Unlocking ? State.Unlocked : State.EraseUnlocked;
                    return;
                }

                break;

            case State.Unlocked when where == FirstUnlockAddress:
                switch (value)
                {
                    case 0xA0:
                        _state = State.Programming;
                        return;
                    case 0x80:
                        _state = State.EraseAsked;
                        return;
                    case 0x90:
                        _state = State.Autoselect;
                        return;
                }

                break;

            case State.EraseUnlocked:
                if (value == 0x30)
                {
                    Erase(address / SectorSize * SectorSize, SectorSize);
                }
                else if (value == 0x10 && where == FirstUnlockAddress)
                {
                    Erase(0, Size);
                }

                break;

            // Only the reset command gets the chip out of this one.
            case State.Autoselect when value != 0xF0:
                return;
        }

        // Anything that isn't the next step of a command drops the
        // whole command, and so does the reset command itself.
        _state = State.Reading;
    }

    public void Reset() => _state = State.Reading;

    private void Erase(int start, int length)
    {
        var cells = _cells.AsSpan(start, length);
        Changed = Changed || cells.ContainsAnyExcept((byte)0xFF);
        cells.Fill(0xFF);
    }
}
