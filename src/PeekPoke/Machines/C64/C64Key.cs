namespace PeekPoke.Machines.C64;

/// <summary>
/// The keys on a Commodore 64's keyboard, named for where they are and
/// what's printed on them, not for what a PC keyboard would call them.
/// </summary>
/// <remarks>
/// The C64 keyboard is positional. The machine has no idea what character a
/// key stands for until the KERNAL looks it up, and a shifted 2 is a double
/// quote, not an at sign. A host should map physical keys to these, not
/// characters. All but one of them sit on an eight-by-eight grid of wires,
/// and the value of each is its place on that grid: the wire on the first
/// CIA's port A times eight, plus the wire on port B.
/// </remarks>
public enum C64Key
{
    /// <summary>INST/DEL.</summary>
    Delete = 0,

    /// <summary>RETURN.</summary>
    Return = 1,

    /// <summary>Cursor left and right. Unshifted is right.</summary>
    CursorRight = 2,

    /// <summary>F7, and F8 with shift.</summary>
    F7 = 3,

    /// <summary>F1, and F2 with shift.</summary>
    F1 = 4,

    /// <summary>F3, and F4 with shift.</summary>
    F3 = 5,

    /// <summary>F5, and F6 with shift.</summary>
    F5 = 6,

    /// <summary>Cursor up and down. Unshifted is down.</summary>
    CursorDown = 7,

    /// <summary>The 3 key.</summary>
    Digit3 = 8,

    /// <summary>The W key.</summary>
    W = 9,

    /// <summary>The A key.</summary>
    A = 10,

    /// <summary>The 4 key.</summary>
    Digit4 = 11,

    /// <summary>The Z key.</summary>
    Z = 12,

    /// <summary>The S key.</summary>
    S = 13,

    /// <summary>The E key.</summary>
    E = 14,

    /// <summary>The left SHIFT key. SHIFT LOCK holds this same switch down.</summary>
    LeftShift = 15,

    /// <summary>The 5 key.</summary>
    Digit5 = 16,

    /// <summary>The R key.</summary>
    R = 17,

    /// <summary>The D key.</summary>
    D = 18,

    /// <summary>The 6 key.</summary>
    Digit6 = 19,

    /// <summary>The C key.</summary>
    C = 20,

    /// <summary>The F key.</summary>
    F = 21,

    /// <summary>The T key.</summary>
    T = 22,

    /// <summary>The X key.</summary>
    X = 23,

    /// <summary>The 7 key.</summary>
    Digit7 = 24,

    /// <summary>The Y key.</summary>
    Y = 25,

    /// <summary>The G key.</summary>
    G = 26,

    /// <summary>The 8 key.</summary>
    Digit8 = 27,

    /// <summary>The B key.</summary>
    B = 28,

    /// <summary>The H key.</summary>
    H = 29,

    /// <summary>The U key.</summary>
    U = 30,

    /// <summary>The V key.</summary>
    V = 31,

    /// <summary>The 9 key.</summary>
    Digit9 = 32,

    /// <summary>The I key.</summary>
    I = 33,

    /// <summary>The J key.</summary>
    J = 34,

    /// <summary>The 0 key.</summary>
    Digit0 = 35,

    /// <summary>The M key.</summary>
    M = 36,

    /// <summary>The K key.</summary>
    K = 37,

    /// <summary>The O key.</summary>
    O = 38,

    /// <summary>The N key.</summary>
    N = 39,

    /// <summary>The plus key.</summary>
    Plus = 40,

    /// <summary>The P key.</summary>
    P = 41,

    /// <summary>The L key.</summary>
    L = 42,

    /// <summary>The minus key.</summary>
    Minus = 43,

    /// <summary>The period key, and the greater-than sign with shift.</summary>
    Period = 44,

    /// <summary>The colon key, and the left square bracket with shift.</summary>
    Colon = 45,

    /// <summary>The at-sign key.</summary>
    At = 46,

    /// <summary>The comma key, and the less-than sign with shift.</summary>
    Comma = 47,

    /// <summary>The pound sterling key.</summary>
    Pound = 48,

    /// <summary>The asterisk key.</summary>
    Asterisk = 49,

    /// <summary>The semicolon key, and the right square bracket with shift.</summary>
    Semicolon = 50,

    /// <summary>CLR/HOME.</summary>
    Home = 51,

    /// <summary>The right SHIFT key.</summary>
    RightShift = 52,

    /// <summary>The equals-sign key.</summary>
    EqualsSign = 53,

    /// <summary>The up-arrow key, which is the power sign in BASIC.</summary>
    UpArrow = 54,

    /// <summary>The slash key, and the question mark with shift.</summary>
    Slash = 55,

    /// <summary>The 1 key.</summary>
    Digit1 = 56,

    /// <summary>The left-arrow key at the top left of the keyboard.</summary>
    LeftArrow = 57,

    /// <summary>CTRL.</summary>
    Control = 58,

    /// <summary>The 2 key.</summary>
    Digit2 = 59,

    /// <summary>The space bar.</summary>
    Space = 60,

    /// <summary>The Commodore key.</summary>
    Commodore = 61,

    /// <summary>The Q key.</summary>
    Q = 62,

    /// <summary>RUN/STOP.</summary>
    RunStop = 63,

    /// <summary>
    /// RESTORE. This one isn't on the grid. It's wired straight to the CPU's
    /// NMI line, which is why it works even when a program has hung.
    /// </summary>
    Restore = 64,
}
