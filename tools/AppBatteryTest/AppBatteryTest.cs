using System;
using System.Text;
using RogBatteryTray;

internal static class AppBatteryTest
{
    public static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        BatteryResult result = BatteryService.Read();
        Console.WriteLine("Status: " + result.Status);
        Console.WriteLine("Device: " + result.DeviceName);
        Console.WriteLine("Percent: " + result.Percent);
        Console.WriteLine("Charging: " + result.Charging);
        Console.WriteLine("Voltage: " + result.Millivolts);
        Console.WriteLine("Detail: " + result.Detail);
        return result.Status == BatteryStatus.Success ? 0 : 1;
    }
}
