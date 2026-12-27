using System;
using System.Text;
using HidSharp;

internal static class HidSharpProbe
{
    public static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        HidDevice receiver = null;
        HidDevice control = null;

        foreach (HidDevice device in DeviceList.Local.GetHidDevices(0x0B05, 0x1ACE))
        {
            Console.WriteLine(string.Format(
                "{0} in={1} out={2}",
                device.DevicePath,
                device.GetMaxInputReportLength(),
                device.GetMaxOutputReportLength()));

            if (device.DevicePath.IndexOf(
                "mi_02&col01",
                StringComparison.OrdinalIgnoreCase) >= 0)
            {
                receiver = device;
            }
            else if (device.DevicePath.IndexOf(
                "mi_02&col03",
                StringComparison.OrdinalIgnoreCase) >= 0)
            {
                control = device;
            }
        }

        if (receiver == null || control == null)
        {
            Console.WriteLine("Receiver or control channel not found.");
            return 1;
        }

        byte[] pairing;
        byte[] alive;
        byte[] power;
        try
        {
            Console.WriteLine("Query pairing...");
            pairing = Query(
                receiver,
                new byte[] { 0x01, 0xA0, 0x00, 0x00 },
                64);
            Console.WriteLine("Pairing: " + Hex(pairing));

            Console.WriteLine("Query alive...");
            alive = Query(
                control,
                new byte[] { 0x03, 0x12, 0x00, 0x02 },
                64);
            Console.WriteLine("Alive:   " + Hex(alive));

            Console.WriteLine("Query power...");
            power = Query(
                control,
                new byte[] { 0x03, 0x12, 0x07, 0x00 },
                64);
            Console.WriteLine("Power:   " + Hex(power));
        }
        catch (Exception exception)
        {
            Console.WriteLine("Probe error: " + exception.GetType().Name);
            Console.WriteLine("Message:     " + exception.Message);
            return 2;
        }

        if (power.Length >= 11)
        {
            Console.WriteLine(string.Format(
                "Battery: {0}% charging={1} voltage={2}mV",
                power[5],
                power[10] != 0,
                power[8] | (power[9] << 8)));
        }

        return 0;
    }

    private static byte[] Query(
        HidDevice device,
        byte[] command,
        int reportLength)
    {
        using (HidStream stream = device.Open())
        {
            stream.ReadTimeout = 1500;
            stream.WriteTimeout = 1000;
            byte[] output = new byte[reportLength];
            Array.Copy(command, output, command.Length);
            stream.Write(output);

            byte[] input = new byte[Math.Max(reportLength, device.GetMaxInputReportLength())];
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(1800);
            while (DateTime.UtcNow < deadline)
            {
                int length = stream.Read(input, 0, input.Length);
                if (length == 0)
                {
                    continue;
                }

                bool matches = input[0] == command[0];
                for (int index = 1; matches && index < command.Length; index++)
                {
                    matches = input[index] == command[index];
                }

                if (matches)
                {
                    byte[] result = new byte[length];
                    Array.Copy(input, result, length);
                    return result;
                }
            }
        }

        throw new TimeoutException("No matching reply.");
    }

    private static string Hex(byte[] data)
    {
        StringBuilder value = new StringBuilder();
        for (int index = 0; index < data.Length; index++)
        {
            if (index > 0)
            {
                value.Append(' ');
            }

            value.Append(data[index].ToString("X2"));
        }

        return value.ToString();
    }
}
