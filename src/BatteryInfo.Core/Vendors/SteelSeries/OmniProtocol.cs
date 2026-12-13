using BatteryInfo.Core.Hid;
using BatteryInfo.Core.Model;

namespace BatteryInfo.Core.Vendors.SteelSeries;

public static class OmniProtocol
{
    public const ushort ProductId = 0x2290;
    public const byte ReportId = 1;
    public const int ReportLength = 64;

    public static bool IsStatusCollection(HidDeviceInfo device) => device is
    {
        Accessible: true, InterfaceNumber: 3, UsagePage: 0xFFC0, Usage: 1,
        OutputReportId: ReportId, OutputReportLength: ReportLength, InputReportLength: ReportLength
    };

    public static byte[] BuildStatusRequest()
    {
        var report = new byte[ReportLength];
        report[0] = ReportId;
        report[1] = SteelSeriesProtocol.GetStatus;
        return report;
    }

    public static bool TryParseStatus(ReadOnlySpan<byte> report, out SteelSeriesStatus status)
    {
        status = default;
        if (report.Length < 16 || report[0] != ReportId || report[1] != SteelSeriesProtocol.GetStatus) return false;
        bool connected = report[14] == 8 && report[15] != 1;
        if (connected && report[6] > 100) return false;
        var charge = report[15] switch
        {
            2 => ChargeState.Charging,
            4 => ChargeState.NotCharging,
            8 => ChargeState.Discharging,
            _ => ChargeState.Unknown
        };
        status = new SteelSeriesStatus(connected, report[6], charge);
        return true;
    }
}
