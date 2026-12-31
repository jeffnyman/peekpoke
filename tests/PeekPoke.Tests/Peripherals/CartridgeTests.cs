using PeekPoke.Media;
using PeekPoke.Peripherals;
using PeekPoke.Tests.Media;

namespace PeekPoke.Tests.Peripherals;

// Each cartridge design as seen from the expansion port: which lines it
// pulls, and which of its ROM shows when. The chips here are filled with
// their own bank number, or some other telltale, so a read says which
// chip answered.
public sealed class CartridgeTests
{
    [Fact]
    public void PlainEightKCartridgePullsExromAndShowsItsRomInTheFirstArea()
    {
        var cartridge = Plain(exromLine: false, gameLine: true, builder => builder.Chip(0, 0x8000, 0x2000, 0x81));

        Assert.False(cartridge.ExromLine);
        Assert.True(cartridge.GameLine);
        Assert.Equal(0x81, cartridge.ReadRomLow(0x0000));
        Assert.Equal(0x81, cartridge.ReadRomLow(0x1FFF));
    }

    [Fact]
    public void PlainSixteenKCartridgePullsBothLinesAndFillsBothAreas()
    {
        var cartridge = Plain(exromLine: false, gameLine: false, builder => builder
            .Chip(0, 0x8000, 0x2000, 0x81)
            .Chip(0, 0xA000, 0x2000, 0xA1));

        Assert.False(cartridge.ExromLine);
        Assert.False(cartridge.GameLine);
        Assert.Equal(0x81, cartridge.ReadRomLow(0x1234));
        Assert.Equal(0xA1, cartridge.ReadRomHigh(0x1234));
    }

    // Some images hold both halves of a 16K cartridge as a single chip.
    [Fact]
    public void SixteenKStoredAsOneChipIsSplitAcrossTheTwoAreas()
    {
        var rom = new byte[0x4000];
        Array.Fill(rom, (byte)0x81, 0, 0x2000);
        Array.Fill(rom, (byte)0xA1, 0x2000, 0x2000);
        var cartridge = Plain(exromLine: false, gameLine: false, builder => builder.Chip(0, 0x8000, rom));

        Assert.Equal(0x81, cartridge.ReadRomLow(0x1FFF));
        Assert.Equal(0xA1, cartridge.ReadRomHigh(0x0000));
    }

    // An Ultimax cartridge's ROM goes where the KERNAL would be. A 4K
    // one only decodes twelve address lines, so its contents show twice,
    // and the copy that matters is the one at the top, where the CPU
    // looks for its reset vector.
    [Fact]
    public void FourKUltimaxRomRepeatsToFillItsArea()
    {
        var rom = new byte[0x1000];
        rom[0x0FFC] = 0x34;
        rom[0x0000] = 0x12;
        var cartridge = Plain(exromLine: true, gameLine: false, builder => builder.Chip(0, 0xF000, rom));

        Assert.True(cartridge.ExromLine);
        Assert.False(cartridge.GameLine);
        Assert.Equal(0x34, cartridge.ReadRomHigh(0x1FFC));
        Assert.Equal(0x12, cartridge.ReadRomHigh(0x1000));
        Assert.Equal(0x12, cartridge.ReadRomHigh(0x0000));
    }

    [Fact]
    public void AreaWithNoChipBehindItReadsAsAllOnes()
    {
        var cartridge = Plain(exromLine: false, gameLine: true, builder => builder.Chip(0, 0x8000, 0x2000, 0x81));

        Assert.Equal(0xFF, cartridge.ReadRomHigh(0x0000));
    }

    [Fact]
    public void PlainCartridgeHasNothingInTheIoPages()
    {
        var cartridge = Plain(exromLine: false, gameLine: true, builder => builder.Chip(0, 0x8000, 0x2000, 0x81));

        Assert.Null(cartridge.ReadIo1(0x00));
        Assert.Null(cartridge.ReadIo2(0x00));
    }

    [Fact]
    public void PlainCartridgeWithAChipThatFitsNowhereIsTurnedAway()
    {
        var image = CrtFile.Parse(new CrtBuilder(0, exromLine: false, gameLine: true)
            .Chip(0, 0x8000, 0x8000, 0x81)
            .Build());

        Assert.Throws<ArgumentException>(() => Cartridge.FromCrt(image));
    }

    // Ocean: write the bank's number to $DE00. The games write it with
    // the top bit set, which means nothing.
    [Theory]
    [InlineData(0x00, 0)]
    [InlineData(0x83, 3)]
    [InlineData(0x0F, 15)]
    [InlineData(0xBF, 63)]
    public void OceanCartridgeSwitchesBanksOnAWriteToItsRegister(byte written, byte bank)
    {
        var cartridge = Banked(5, banks: 64, exromLine: false, gameLine: false);

        cartridge.WriteIo1(0x00, written);

        Assert.Equal(bank, cartridge.ReadRomLow(0x0000));
    }

    [Fact]
    public void OceanCartridgeShowsTheSameBankInBothAreas()
    {
        var cartridge = Banked(5, banks: 16, exromLine: false, gameLine: false);

        cartridge.WriteIo1(0x00, 0x85);

        Assert.False(cartridge.ExromLine);
        Assert.False(cartridge.GameLine);
        Assert.Equal(5, cartridge.ReadRomLow(0x0100));
        Assert.Equal(5, cartridge.ReadRomHigh(0x0100));
    }

    // The one Ocean game that uses all 64 banks leaves the GAME line
    // alone, and its image says so.
    [Fact]
    public void OceanCartridgeTakesItsGameLineFromTheImage()
    {
        var cartridge = Banked(5, banks: 64, exromLine: false, gameLine: true);

        Assert.True(cartridge.GameLine);
    }

    [Fact]
    public void MagicDeskCartridgeSwitchesBanksOnAWriteToItsRegister()
    {
        var cartridge = Banked(19, banks: 16, exromLine: false, gameLine: true);

        cartridge.WriteIo1(0x00, 0x07);

        Assert.False(cartridge.ExromLine);
        Assert.True(cartridge.GameLine);
        Assert.Equal(7, cartridge.ReadRomLow(0x0000));
    }

    // Writing with the top bit set lets go of EXROM, and the machine
    // gets its RAM back.
    [Fact]
    public void MagicDeskCartridgeSwitchesItselfOffWithTheTopBit()
    {
        var cartridge = Banked(19, banks: 16, exromLine: false, gameLine: true);

        cartridge.WriteIo1(0x00, 0x80);
        Assert.True(cartridge.ExromLine);

        cartridge.WriteIo1(0x00, 0x02);
        Assert.False(cartridge.ExromLine);
        Assert.Equal(2, cartridge.ReadRomLow(0x0000));
    }

    [Fact]
    public void ResetSwitchesAMagicDeskCartridgeBackOn()
    {
        var cartridge = Banked(19, banks: 16, exromLine: false, gameLine: true);
        cartridge.WriteIo1(0x00, 0x85);

        cartridge.Reset();

        Assert.False(cartridge.ExromLine);
        Assert.Equal(0, cartridge.ReadRomLow(0x0000));
    }

    // The Game System design has no register to hold a value. Touching
    // an address is the whole message, and reading works as well as
    // writing.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GameSystemCartridgeSwitchesBanksByWhichAddressIsTouched(bool write)
    {
        var cartridge = Banked(15, banks: 64, exromLine: false, gameLine: true);

        if (write)
        {
            cartridge.WriteIo1(0x2A, 0x00);
        }
        else
        {
            Assert.Null(cartridge.ReadIo1(0x2A));
        }

        Assert.Equal(0x2A, cartridge.ReadRomLow(0x0000));
    }

    [Fact]
    public void DinamicCartridgeSwitchesBanksByWhichAddressIsRead()
    {
        var cartridge = Banked(17, banks: 16, exromLine: false, gameLine: true);

        Assert.Null(cartridge.ReadIo1(0x09));

        Assert.Equal(9, cartridge.ReadRomLow(0x0000));
    }

    [Fact]
    public void DinamicCartridgeTakesNoNoticeOfWrites()
    {
        var cartridge = Banked(17, banks: 16, exromLine: false, gameLine: true);

        cartridge.WriteIo1(0x09, 0x09);

        Assert.Equal(0, cartridge.ReadRomLow(0x0000));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(15)]
    [InlineData(17)]
    [InlineData(19)]
    public void ResetGoesBackToTheFirstBank(int hardwareType)
    {
        var cartridge = Banked(hardwareType, banks: 16, exromLine: false, gameLine: true);
        cartridge.WriteIo1(0x03, 0x03);
        _ = cartridge.ReadIo1(0x03);
        Assert.Equal(3, cartridge.ReadRomLow(0x0000));

        cartridge.Reset();

        Assert.Equal(0, cartridge.ReadRomLow(0x0000));
    }

    [Fact]
    public void BankThatTheImageLeftOutReadsAsAllOnes()
    {
        var image = CrtFile.Parse(new CrtBuilder(19, exromLine: false, gameLine: true)
            .Chip(0, 0x8000, 0x2000, 0x00)
            .Chip(2, 0x8000, 0x2000, 0x02)
            .Build());
        var cartridge = Cartridge.FromCrt(image);

        cartridge.WriteIo1(0x00, 0x01);

        Assert.Equal(0xFF, cartridge.ReadRomLow(0x0000));
    }

    [Fact]
    public void BankNumberTheDesignHasNoRoomForIsTurnedAway()
    {
        var image = CrtFile.Parse(new CrtBuilder(17, exromLine: false, gameLine: true)
            .Chip(16, 0x8000, 0x2000, 0x10)
            .Build());

        Assert.Throws<ArgumentException>(() => Cartridge.FromCrt(image));
    }

    // Simons' BASIC keeps its first half in view and brings its second
    // half in over the machine's own BASIC only when asked.
    [Fact]
    public void SimonsBasicBringsItsSecondHalfInOnAWriteAndTakesItOutOnARead()
    {
        var image = CrtFile.Parse(new CrtBuilder(4, exromLine: false, gameLine: true)
            .Chip(0, 0x8000, 0x2000, 0x81)
            .Chip(0, 0xA000, 0x2000, 0xA1)
            .Build());
        var cartridge = Cartridge.FromCrt(image);

        Assert.False(cartridge.ExromLine);
        Assert.True(cartridge.GameLine);
        Assert.Equal(0x81, cartridge.ReadRomLow(0x0000));

        cartridge.WriteIo1(0x00, 0x01);
        Assert.False(cartridge.GameLine);
        Assert.Equal(0xA1, cartridge.ReadRomHigh(0x0000));

        Assert.Null(cartridge.ReadIo1(0x00));
        Assert.True(cartridge.GameLine);

        cartridge.WriteIo1(0x00, 0x01);
        cartridge.Reset();
        Assert.True(cartridge.GameLine);
    }

    // An EasyFlash comes out of reset with GAME low and EXROM high,
    // which is the arrangement that puts the top of its second chip
    // where the CPU looks for the reset vector.
    [Fact]
    public void EasyFlashStartsWithItsSecondChipWhereTheResetVectorIs()
    {
        var cartridge = EasyFlash();

        Assert.False(cartridge.GameLine);
        Assert.True(cartridge.ExromLine);
        Assert.Equal(0xA0, cartridge.ReadRomHigh(0x1FFC));
    }

    // The control register at $DE02. Bit 1 pulls EXROM. Bit 0 pulls
    // GAME, but only with bit 2 set; with bit 2 clear the jumper on the
    // board holds GAME low whatever bit 0 says.
    [Theory]
    [InlineData(0x00, false, true)]
    [InlineData(0x01, false, true)]
    [InlineData(0x02, false, false)]
    [InlineData(0x03, false, false)]
    [InlineData(0x04, true, true)]
    [InlineData(0x05, false, true)]
    [InlineData(0x06, true, false)]
    [InlineData(0x07, false, false)]
    [InlineData(0x86, true, false)]
    public void EasyFlashControlRegisterSetsTheTwoLines(byte written, bool gameLine, bool exromLine)
    {
        var cartridge = EasyFlash();

        cartridge.WriteIo1(0x02, written);

        Assert.Equal(gameLine, cartridge.GameLine);
        Assert.Equal(exromLine, cartridge.ExromLine);
    }

    // One bank number chooses the bank of both chips. Only the low six
    // bits count.
    [Theory]
    [InlineData(0x00, 0)]
    [InlineData(0x07, 7)]
    [InlineData(0x3F, 63)]
    [InlineData(0xC5, 5)]
    public void EasyFlashSwitchesBothChipsOnAWriteToItsBankRegister(byte written, int bank)
    {
        var cartridge = EasyFlash();

        cartridge.WriteIo1(0x00, written);

        Assert.Equal(0x40 + bank, cartridge.ReadRomLow(0x0000));
        Assert.Equal(0xA0 + bank, cartridge.ReadRomHigh(0x0000));
    }

    [Fact]
    public void EasyFlashRegistersRepeatThroughTheirPage()
    {
        var cartridge = EasyFlash();

        cartridge.WriteIo1(0xF4, 0x09);
        cartridge.WriteIo1(0xF6, 0x04);

        Assert.Equal(0x49, cartridge.ReadRomLow(0x0000));
        Assert.True(cartridge.GameLine);
        Assert.Null(cartridge.ReadIo1(0x00));
        Assert.Null(cartridge.ReadIo1(0x02));
    }

    [Fact]
    public void EasyFlashHasAPageOfRamInTheSecondIoPage()
    {
        var cartridge = EasyFlash();

        cartridge.WriteIo2(0x00, 0x12);
        cartridge.WriteIo2(0xFF, 0x34);

        Assert.Equal((byte)0x12, cartridge.ReadIo2(0x00));
        Assert.Equal((byte)0x34, cartridge.ReadIo2(0xFF));
        Assert.Equal((byte)0x00, cartridge.ReadIo2(0x80));
    }

    // Programs leave notes in the RAM for whatever runs after the next
    // reset, so the RAM has to come through one.
    [Fact]
    public void ResetPutsAnEasyFlashBackAtItsStartButKeepsItsRam()
    {
        var cartridge = EasyFlash();
        cartridge.WriteIo1(0x00, 0x05);
        cartridge.WriteIo1(0x02, 0x07);
        cartridge.WriteIo2(0x10, 0x99);

        cartridge.Reset();

        Assert.False(cartridge.GameLine);
        Assert.True(cartridge.ExromLine);
        Assert.Equal(0x40, cartridge.ReadRomLow(0x0000));
        Assert.Equal((byte)0x99, cartridge.ReadIo2(0x10));
    }

    // Images store the second chip's banks under $A000 or under $E000,
    // depending on what made them.
    [Fact]
    public void EasyFlashTakesItsSecondChipFromEitherAddress()
    {
        var image = CrtFile.Parse(new CrtBuilder(32, exromLine: true, gameLine: false)
            .Chip(0, 0xE000, 0x2000, 0xE0)
            .Chip(1, 0xA000, 0x2000, 0xA1)
            .Build());
        var cartridge = Cartridge.FromCrt(image);

        Assert.Equal(0xE0, cartridge.ReadRomHigh(0x0000));
        cartridge.WriteIo1(0x00, 0x01);
        Assert.Equal(0xA1, cartridge.ReadRomHigh(0x0000));
    }

    // Flash memory that was never written reads as all ones, and images
    // leave those banks out.
    [Fact]
    public void EasyFlashBankThatTheImageLeftOutReadsAsAllOnes()
    {
        var image = CrtFile.Parse(new CrtBuilder(32, exromLine: true, gameLine: false)
            .Chip(0, 0xA000, 0x2000, 0xA0)
            .Build());
        var cartridge = Cartridge.FromCrt(image);

        Assert.Equal(0xFF, cartridge.ReadRomLow(0x0000));
        cartridge.WriteIo1(0x00, 0x01);
        Assert.Equal(0xFF, cartridge.ReadRomHigh(0x0000));
    }

    [Theory]
    [InlineData(64, 0x8000, 0x2000)]
    [InlineData(0, 0x8000, 0x4000)]
    [InlineData(0, 0xC000, 0x2000)]
    public void EasyFlashChipThatFitsNowhereIsTurnedAway(int bank, int loadAddress, int size)
    {
        var image = CrtFile.Parse(new CrtBuilder(32, exromLine: true, gameLine: false)
            .Chip(bank, (ushort)loadAddress, size, 0x00)
            .Build());

        Assert.Throws<ArgumentException>(() => Cartridge.FromCrt(image));
    }

    [Fact]
    public void DesignThatIsNotKnownIsTurnedAwayByNumber()
    {
        var image = CrtFile.Parse(new CrtBuilder(1, exromLine: false, gameLine: false)
            .Chip(0, 0x8000, 0x2000, 0x00)
            .Build());

        var error = Assert.Throws<NotSupportedException>(() => Cartridge.FromCrt(image));
        Assert.Contains("type 1", error.Message, StringComparison.Ordinal);
    }

    private static Cartridge Plain(bool exromLine, bool gameLine, Func<CrtBuilder, CrtBuilder> chips) =>
        Cartridge.FromCrt(CrtFile.Parse(chips(new CrtBuilder(0, exromLine, gameLine)).Build()));

    // An EasyFlash with all 64 banks of both chips filled: the first
    // chip's with $40 plus the bank number, the second's with $A0 plus
    // it.
    private static Cartridge EasyFlash()
    {
        var builder = new CrtBuilder(32, exromLine: true, gameLine: false);
        for (var bank = 0; bank < 64; bank++)
        {
            builder.Chip(bank, 0x8000, 0x2000, (byte)(0x40 + bank));
            builder.Chip(bank, 0xA000, 0x2000, (byte)(0xA0 + bank));
        }

        return Cartridge.FromCrt(CrtFile.Parse(builder.Build()));
    }

    // A cartridge of the given design with every bank filled with its
    // own number.
    private static Cartridge Banked(int hardwareType, int banks, bool exromLine, bool gameLine)
    {
        var builder = new CrtBuilder(hardwareType, exromLine, gameLine);
        for (var bank = 0; bank < banks; bank++)
        {
            builder.Chip(bank, 0x8000, 0x2000, (byte)bank);
        }

        return Cartridge.FromCrt(CrtFile.Parse(builder.Build()));
    }
}
