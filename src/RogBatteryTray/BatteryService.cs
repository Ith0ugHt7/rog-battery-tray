using System;
using System.Collections.Generic;
using System.IO;

namespace RogBatteryTray
{
    internal enum BatteryStatus
    {
        Success,
        NoReceiver,
        NoPairedMouse,
        MouseAsleep,
        Error
    }

    internal sealed class BatteryResult
    {
        public BatteryStatus Status;
        public int Percent;
        public bool Charging;
        public int Millivolts;
        public ushort ProductId;
        public string DeviceName;
        public string Detail;
        public DateTime UpdatedAt;

        public static BatteryResult Failure(
            BatteryStatus status,
            string detail)
        {
            BatteryResult result = new BatteryResult();
            result.Status = status;
            result.Detail = detail;
            result.UpdatedAt = DateTime.Now;
            return result;
        }
    }

    internal sealed class PairedMouse
    {
        public ushort ProductId;
        public byte ControlReport;
        public byte EventReport;
    }

    internal static class BatteryService
    {
        private const ushort OmniProductId = 0x1ACE;
        private const ushort PairingUsagePage = 0xFF02;
        private const ushort MouseUsagePage = 0xFF01;

        public static BatteryResult Read()
        {
            try
            {
                List<HidDevice> devices = HidNative.EnumerateAsusDevices();
                HidDevice receiver = FindReceiver(devices);
                if (receiver == null)
                {
                    return BatteryResult.Failure(
                        BatteryStatus.NoReceiver,
                        "ROG OMNI receiver not found.");
                }

                byte[] pairing;
                using (HidSession receiverSession = new HidSession(receiver))
                {
                    pairing = receiverSession.Query(
                        new byte[] { 0x01, 0xA0, 0x00, 0x00 },
                        1800);
                }

                List<PairedMouse> paired = ParsePairing(pairing);
                if (paired.Count == 0)
                {
                    return BatteryResult.Failure(
                        BatteryStatus.NoPairedMouse,
                        "The receiver has no paired mouse.");
                }

                PairedMouse mouse = paired[0];
                string prefix = GetReceiverPrefix(receiver.Path);
                HidDevice control = FindMouseControl(devices, prefix, mouse.ControlReport);
                if (control == null)
                {
                    return BatteryResult.Failure(
                        BatteryStatus.Error,
                        "The mouse control channel was not found.");
                }

                using (HidSession mouseSession = new HidSession(control))
                {
                    byte[] alive;
                    try
                    {
                        alive = mouseSession.Query(
                            new byte[]
                            {
                                mouse.ControlReport,
                                0x12,
                                0x00,
                                0x02
                            },
                            1800);
                    }
                    catch (TimeoutException)
                    {
                        return Asleep(mouse.ProductId);
                    }

                    if (IsNoAnswer(alive) ||
                        alive.Length < 6 ||
                        alive[5] != 1)
                    {
                        return Asleep(mouse.ProductId);
                    }

                    byte[] power = mouseSession.Query(
                        new byte[]
                        {
                            mouse.ControlReport,
                            0x12,
                            0x07,
                            0x00
                        },
                        1800);

                    BatteryResult result = ParsePower(power);
                    result.ProductId = mouse.ProductId;
                    result.DeviceName = GetDeviceName(mouse.ProductId);
                    result.Detail = "2.4 GHz";
                    return result;
                }
            }
            catch (TimeoutException exception)
            {
                return BatteryResult.Failure(
                    BatteryStatus.Error,
                    exception.Message);
            }
            catch (Exception exception)
            {
                return BatteryResult.Failure(
                    BatteryStatus.Error,
                    exception.GetType().Name + ": " + exception.Message);
            }
        }

        private static BatteryResult Asleep(ushort productId)
        {
            BatteryResult result = BatteryResult.Failure(
                BatteryStatus.MouseAsleep,
                "The mouse is asleep, switched off, or out of range.");
            result.ProductId = productId;
            result.DeviceName = GetDeviceName(productId);
            return result;
        }

        private static HidDevice FindReceiver(List<HidDevice> devices)
        {
            for (int index = 0; index < devices.Count; index++)
            {
                HidDevice device = devices[index];
                if (device.ProductId == OmniProductId &&
                    device.UsagePage == PairingUsagePage &&
                    device.Usage == 1 &&
                    device.InputLength >= 64 &&
                    device.OutputLength >= 64 &&
                    device.OutputIds.Contains(1))
                {
                    return device;
                }
            }

            return null;
        }

        private static HidDevice FindMouseControl(
            List<HidDevice> devices,
            string receiverPrefix,
            byte controlReport)
        {
            for (int index = 0; index < devices.Count; index++)
            {
                HidDevice device = devices[index];
                if (device.Path.StartsWith(
                        receiverPrefix,
                        StringComparison.OrdinalIgnoreCase) &&
                    device.UsagePage == MouseUsagePage &&
                    device.Usage == 1 &&
                    device.InputLength >= 64 &&
                    device.OutputLength >= 64 &&
                    device.OutputIds.Contains(controlReport))
                {
                    return device;
                }
            }

            return null;
        }

        private static string GetReceiverPrefix(string path)
        {
            return path.Split(
                new string[] { "&col" },
                StringSplitOptions.None)[0];
        }

        private static List<PairedMouse> ParsePairing(byte[] input)
        {
            if (input.Length < 6 || input[0] != 0x01 || input[1] != 0xA0)
            {
                throw new InvalidDataException("Invalid OMNI pairing reply.");
            }

            int count = input[3] | (input[4] << 8);
            if (count > 14 || 5 + count * 4 > input.Length)
            {
                throw new InvalidDataException("Invalid pairing list length.");
            }

            List<PairedMouse> result = new List<PairedMouse>();
            for (int index = 0; index < count; index++)
            {
                int offset = 5 + index * 4;
                PairedMouse mouse = new PairedMouse();
                mouse.ProductId = (ushort)(input[offset] | (input[offset + 1] << 8));
                mouse.ControlReport = input[offset + 2];
                mouse.EventReport = input[offset + 3];
                if (mouse.ControlReport == 3 && mouse.EventReport == 5)
                {
                    result.Add(mouse);
                }
            }

            return result;
        }

        private static BatteryResult ParsePower(byte[] input)
        {
            if (IsNoAnswer(input))
            {
                throw new InvalidOperationException("The mouse did not respond.");
            }

            if (input.Length < 11 ||
                input[1] != 0x12 ||
                input[2] != 0x07 ||
                input[3] != 0x00 ||
                input[4] != 0x00)
            {
                throw new InvalidDataException("Invalid battery reply.");
            }

            int percent = input[5];
            if (percent < 0 || percent > 100)
            {
                throw new InvalidDataException("Invalid battery percentage.");
            }

            BatteryResult result = new BatteryResult();
            result.Status = BatteryStatus.Success;
            result.Percent = percent;
            result.Charging = input[10] != 0;
            result.Millivolts = input[8] | (input[9] << 8);
            result.UpdatedAt = DateTime.Now;
            return result;
        }

        private static bool IsNoAnswer(byte[] input)
        {
            return input.Length >= 3 && input[1] == 0xFF && input[2] == 0xAA;
        }

        private static string GetDeviceName(ushort productId)
        {
            switch (productId)
            {
                case 0x1A68:
                case 0x1A6A:
                    return "ROG KERIS WIRELESS AIMPOINT";
                case 0x1A72:
                    return "ROG GLADIUS III WIRELESS AIMPOINT";
                case 0x1A94:
                    return "ROG HARPE ACE AIM LAB EDITION";
                case 0x1B18:
                case 0x1B1A:
                    return "ROG KERIS II ACE";
                case 0x1C0C:
                case 0x1C0E:
                    return "ROG KERIS II ORIGIN";
                default:
                    return "ROG wireless mouse";
            }
        }
    }
}
