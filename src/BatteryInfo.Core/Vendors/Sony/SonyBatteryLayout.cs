using BatteryInfo.Core.Model;

namespace BatteryInfo.Core.Vendors.Sony;

/// <summary>One LE Audio bud of a Sony pair, as Windows records it (docs/protocols/sony.md §1).</summary>
/// <param name="Address">The bud's own LE address, e.g. 0xC8FC2DE12A72.</param>
/// <param name="Connected">Whether Windows reports the bud's LE link connected right now.</param>
/// <param name="Percent">Windows' copy of the bud's GATT Battery Level (0x2A19), or null.</param>
/// <param name="SideRank">Windows' <c>{995EF0B0-7EB3-4A8B-B9CE-068BB3F4AF69} 4</c>: 1 on the left bud, 0 on the right.</param>
public sealed record SonyBud(ulong Address, bool Connected, int? Percent, int? SideRank);

/// <summary>Turns a pair's buds into battery components (docs/protocols/sony.md §2-§3). Pure.</summary>
public static class SonyBatteryLayout
{
    private const int LeftRank = 1;
    private const int RightRank = 0;

    /// <summary>Left and right when the two buds carry side ranks 1 and 0; otherwise one value, the lower of the
    /// connected buds, rather than a guessed side. A bud that is not connected shows no value: Windows keeps its last
    /// level while it sits in the case.</summary>
    public static IReadOnlyList<BatteryComponent> Components(IReadOnlyList<SonyBud> buds)
    {
        if (buds is [var a, var b] && (a.SideRank, b.SideRank) is (LeftRank, RightRank) or (RightRank, LeftRank))
        {
            var (left, right) = a.SideRank == LeftRank ? (a, b) : (b, a);
            return [Component("Left", left), Component("Right", right)];
        }

        var lowest = buds.Select(Level).Where(p => p is not null).Min();
        return [BatteryComponent.Single(lowest, ChargeState.Unknown)];
    }

    private static BatteryComponent Component(string name, SonyBud bud) => new(name, Level(bud), ChargeState.Unknown);

    private static int? Level(SonyBud bud) => bud.Connected && bud.Percent is >= 0 and <= 100 ? bud.Percent : null;
}
