using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

internal static class RogBatteryProbe
{
    private const ushort AsusVendorId = 0x0B05;
    private const ushort OmniProductId = 0x1ACE;
    private const ushort UsagePageMouseChannel = 0xFF01;
    private const ushort UsagePagePairingChannel = 0xFF02;
    private const int ErrorIoPending = 997;
    private const int WaitObject0 = 0;
    private const int WaitTimeout = 258;

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVICE_INTERFACE_DATA
    {
        public int Size;
        public Guid ClassGuid;
        public int Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDD_ATTRIBUTES
    {
        public int Size;
        public ushort VendorId;
        public ushort ProductId;
        public ushort VersionNumber;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDP_CAPS
    {
        public ushort Usage;
        public ushort UsagePage;
        public ushort InputReportByteLength;
        public ushort OutputReportByteLength;
        public ushort FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes;
        public ushort NumberInputButtonCaps;
        public ushort NumberInputValueCaps;
        public ushort NumberInputDataIndices;
        public ushort NumberOutputButtonCaps;
        public ushort NumberOutputValueCaps;
        public ushort NumberOutputDataIndices;
        public ushort NumberFeatureButtonCaps;
        public ushort NumberFeatureValueCaps;
        public ushort NumberFeatureDataIndices;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct OVERLAPPED
    {
        public IntPtr Internal;
        public IntPtr InternalHigh;
        public int Offset;
        public int OffsetHigh;
        public IntPtr Event;
    }

    private sealed class HidDeviceInfo
    {
        public string Path;
        public ushort VendorId;
        public ushort ProductId;
        public ushort UsagePage;
        public ushort Usage;
        public ushort InputLength;
        public ushort OutputLength;
        public string ProductName;
        public List<byte> OutputIds;
    }

    private sealed class PairedMouse
    {
        public ushort ProductId;
        public byte ControlReport;
        public byte EventReport;
    }

    private sealed class BatteryReading
    {
        public int Percent;
        public bool Charging;
        public int Millivolts;
    }

    [DllImport("hid.dll")]
    private static extern void HidD_GetHidGuid(out Guid guid);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetAttributes(
        SafeFileHandle handle,
        ref HIDD_ATTRIBUTES attributes);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetPreparsedData(
        SafeFileHandle handle,
        out IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern int HidP_GetCaps(
        IntPtr preparsedData,
        ref HIDP_CAPS capabilities);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern int HidP_GetValueCaps(
        int reportType,
        IntPtr valueCaps,
        ref ushort valueCapsLength,
        IntPtr preparsedData);

    [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool HidD_GetProductString(
        SafeFileHandle handle,
        StringBuilder buffer,
        int bufferLength);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetInputReport(
        SafeFileHandle handle,
        byte[] buffer,
        int bufferLength);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_SetNumInputBuffers(
        IntPtr handle,
        uint numberBuffers);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(
        ref Guid classGuid,
        IntPtr enumerator,
        IntPtr parent,
        int flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(
        IntPtr deviceInfoSet,
        IntPtr deviceInfoData,
        ref Guid interfaceClassGuid,
        int memberIndex,
        ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(
        IntPtr deviceInfoSet,
        ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData,
        IntPtr deviceInterfaceDetailData,
        int deviceInterfaceDetailDataSize,
        out int requiredSize,
        IntPtr deviceInfoData);

    [DllImport("setupapi.dll")]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    [DllImport(
        "kernel32.dll",
        EntryPoint = "CreateFileW",
        CharSet = CharSet.Unicode,
        SetLastError = true)]
    private static extern IntPtr CreateFileRaw(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadFile(
        IntPtr handle,
        IntPtr buffer,
        int numberOfBytesToRead,
        out int numberOfBytesRead,
        IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteFile(
        IntPtr handle,
        IntPtr buffer,
        int numberOfBytesToWrite,
        out int numberOfBytesWritten,
        IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateEvent(
        IntPtr eventAttributes,
        bool manualReset,
        bool initialState,
        IntPtr name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern int WaitForSingleObject(
        IntPtr handle,
        int milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetOverlappedResult(
        IntPtr handle,
        IntPtr overlapped,
        out int numberOfBytesTransferred,
        bool wait);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CancelIoEx(
        IntPtr handle,
        IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ResetEvent(IntPtr eventHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    public static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;

        try
        {
            List<HidDeviceInfo> devices = EnumerateAsusHidDevices();
            HidDeviceInfo receiver = FindPairingChannel(devices);
            if (receiver == null)
            {
                Console.WriteLine("ROG OMNI RECEIVER pairing channel was not found.");
                return 2;
            }

            Console.WriteLine("Receiver:     " + receiver.Path);
            Console.WriteLine("Receiver IDs: " + FormatIds(receiver.OutputIds));
            using (HidSession receiverSession = new HidSession(receiver))
            {
                byte[] pairingReply = receiverSession.Query(
                    new byte[] { 0x01, 0xA0, 0x00, 0x00 },
                    null);

                List<PairedMouse> paired = ParsePairing(pairingReply);
                Console.WriteLine("Paired mice:  " + paired.Count);
                for (int index = 0; index < paired.Count; index++)
                {
                    Console.WriteLine(string.Format(
                        "  PID {0:X4}, control report {1}, event report {2}",
                        paired[index].ProductId,
                        paired[index].ControlReport,
                        paired[index].EventReport));
                }

                if (paired.Count == 0)
                {
                    Console.WriteLine("No mouse is paired with the receiver.");
                    return 3;
                }

                string receiverPrefix = GetReceiverPrefix(receiver.Path);
                HidDeviceInfo mouseChannel = FindMouseChannel(
                    devices,
                    receiverPrefix,
                    paired[0].ControlReport);
                if (mouseChannel == null)
                {
                    Console.WriteLine("Mouse control channel was not found.");
                    return 4;
                }

                Console.WriteLine("Mouse:        PID " + paired[0].ProductId.ToString("X4"));
                Console.WriteLine("Control:      " + mouseChannel.Path);
                Console.WriteLine("Control IDs:  " + FormatIds(mouseChannel.OutputIds));

                using (HidSession mouseSession = new HidSession(mouseChannel))
                {
                    byte[] alive = mouseSession.Query(
                        new byte[]
                        {
                            paired[0].ControlReport,
                            0x12,
                            0x00,
                            0x02
                        },
                        null);

                    if (alive.Length < 5)
                    {
                        Console.WriteLine("Alive reply was too short.");
                        return 5;
                    }

                    if (alive[1] == 0xFF && alive[2] == 0xAA)
                    {
                        Console.WriteLine("Mouse is asleep, switched off, or out of range.");
                        return 6;
                    }

                    if (alive.Length < 6 || alive[5] != 1)
                    {
                        Console.WriteLine("Mouse is not connected.");
                        return 7;
                    }

                    byte[] powerReply = mouseSession.Query(
                        new byte[]
                        {
                            paired[0].ControlReport,
                            0x12,
                            0x07,
                            0x00
                        },
                        null);

                    BatteryReading reading = ParsePower(powerReply);
                    Console.WriteLine(string.Format(
                        "Battery:      {0}%{1}",
                        reading.Percent,
                        reading.Charging ? " (charging)" : string.Empty));
                    Console.WriteLine("Voltage:      " + reading.Millivolts + " mV");
                }
            }

            return 0;
        }
        catch (Exception exception)
        {
            Console.WriteLine("Battery query failed: " + exception.GetType().Name);
            Console.WriteLine(exception.Message);
            return 1;
        }
    }

    private static HidDeviceInfo FindPairingChannel(List<HidDeviceInfo> devices)
    {
        for (int index = 0; index < devices.Count; index++)
        {
            HidDeviceInfo device = devices[index];
            if (device.ProductId == OmniProductId &&
                device.UsagePage == UsagePagePairingChannel &&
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

    private static HidDeviceInfo FindMouseChannel(
        List<HidDeviceInfo> devices,
        string receiverPrefix,
        byte controlReport)
    {
        for (int index = 0; index < devices.Count; index++)
        {
            HidDeviceInfo device = devices[index];
            if (device.Path.StartsWith(
                    receiverPrefix,
                    StringComparison.OrdinalIgnoreCase) &&
                device.UsagePage == UsagePageMouseChannel &&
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
        string[] parts = path.Split(
            new string[] { "&col" },
            StringSplitOptions.None);
        return parts[0];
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
            throw new InvalidDataException("Invalid OMNI pairing list length.");
        }

        List<PairedMouse> mice = new List<PairedMouse>();
        for (int index = 0; index < count; index++)
        {
            int offset = 5 + index * 4;
            PairedMouse mouse = new PairedMouse();
            mouse.ProductId = (ushort)(input[offset] | (input[offset + 1] << 8));
            mouse.ControlReport = input[offset + 2];
            mouse.EventReport = input[offset + 3];
            if (mouse.ControlReport == 3 && mouse.EventReport == 5)
            {
                mice.Add(mouse);
            }
        }

        return mice;
    }

    private static BatteryReading ParsePower(byte[] input)
    {
        if (input[1] == 0xFF && input[2] == 0xAA)
        {
            throw new InvalidOperationException(
                "The receiver answered, but the mouse did not respond.");
        }

        if (input.Length < 11 ||
            input[1] != 0x12 ||
            input[2] != 0x07 ||
            input[3] != 0x00 ||
            input[4] != 0x00)
        {
            throw new InvalidDataException("Invalid mouse battery reply.");
        }

        int percent = input[5];
        if (percent < 0 || percent > 100)
        {
            throw new InvalidDataException("Mouse returned an invalid battery percentage.");
        }

        BatteryReading reading = new BatteryReading();
        reading.Percent = percent;
        reading.Charging = input[10] != 0;
        reading.Millivolts = input[8] | (input[9] << 8);
        return reading;
    }

    private static List<HidDeviceInfo> EnumerateAsusHidDevices()
    {
        List<HidDeviceInfo> result = new List<HidDeviceInfo>();
        Guid hidGuid;
        HidD_GetHidGuid(out hidGuid);
        IntPtr deviceInfoSet = SetupDiGetClassDevs(
            ref hidGuid,
            IntPtr.Zero,
            IntPtr.Zero,
            0x12);

        if (deviceInfoSet == new IntPtr(-1))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        try
        {
            for (int index = 0; ; index++)
            {
                SP_DEVICE_INTERFACE_DATA interfaceData =
                    new SP_DEVICE_INTERFACE_DATA();
                interfaceData.Size = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));

                if (!SetupDiEnumDeviceInterfaces(
                    deviceInfoSet,
                    IntPtr.Zero,
                    ref hidGuid,
                    index,
                    ref interfaceData))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == 259)
                    {
                        break;
                    }

                    throw new Win32Exception(error);
                }

                string path = GetDevicePath(deviceInfoSet, ref interfaceData);
                if (string.IsNullOrEmpty(path) ||
                    path.IndexOf(
                        "vid_0b05",
                        StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                using (SafeFileHandle handle = CreateFile(
                    path,
                    0,
                    3,
                    IntPtr.Zero,
                    3,
                    0,
                    IntPtr.Zero))
                {
                    if (handle.IsInvalid)
                    {
                        continue;
                    }

                    HidDeviceInfo device = ReadDeviceInfo(handle, path);
                    if (device != null && device.VendorId == AsusVendorId)
                    {
                        result.Add(device);
                    }
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(deviceInfoSet);
        }

        return result;
    }

    private static HidDeviceInfo ReadDeviceInfo(
        SafeFileHandle handle,
        string path)
    {
        HIDD_ATTRIBUTES attributes = new HIDD_ATTRIBUTES();
        attributes.Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES));
        if (!HidD_GetAttributes(handle, ref attributes))
        {
            return null;
        }

        IntPtr preparsedData;
        if (!HidD_GetPreparsedData(handle, out preparsedData))
        {
            return null;
        }

        HIDP_CAPS caps = new HIDP_CAPS();
        List<byte> outputIds = new List<byte>();
        try
        {
            if (HidP_GetCaps(preparsedData, ref caps) < 0)
            {
                return null;
            }

            ushort outputCount = caps.NumberOutputValueCaps;
            IntPtr valueCaps = Marshal.AllocHGlobal(
                Math.Max(1, (int)outputCount) * 72);
            try
            {
                if (outputCount > 0 &&
                    HidP_GetValueCaps(
                        1,
                        valueCaps,
                        ref outputCount,
                        preparsedData) >= 0)
                {
                    for (int index = 0; index < outputCount; index++)
                    {
                        byte reportId = Marshal.ReadByte(valueCaps, index * 72 + 2);
                        if (!outputIds.Contains(reportId))
                        {
                            outputIds.Add(reportId);
                        }
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(valueCaps);
            }
        }
        finally
        {
            HidD_FreePreparsedData(preparsedData);
        }

        StringBuilder product = new StringBuilder(256);
        HidD_GetProductString(handle, product, product.Capacity * 2);

        HidDeviceInfo info = new HidDeviceInfo();
        info.Path = path;
        info.VendorId = attributes.VendorId;
        info.ProductId = attributes.ProductId;
        info.UsagePage = caps.UsagePage;
        info.Usage = caps.Usage;
        info.InputLength = caps.InputReportByteLength;
        info.OutputLength = caps.OutputReportByteLength;
        info.ProductName = product.ToString();
        outputIds.Sort();
        info.OutputIds = outputIds;
        return info;
    }

    private static string FormatIds(List<byte> ids)
    {
        if (ids == null || ids.Count == 0)
        {
            return "(none)";
        }

        StringBuilder text = new StringBuilder();
        for (int index = 0; index < ids.Count; index++)
        {
            if (index > 0)
            {
                text.Append(", ");
            }

            text.Append("0x");
            text.Append(ids[index].ToString("X2"));
        }

        return text.ToString();
    }

    private static string GetDevicePath(
        IntPtr deviceInfoSet,
        ref SP_DEVICE_INTERFACE_DATA interfaceData)
    {
        int requiredSize;
        SetupDiGetDeviceInterfaceDetail(
            deviceInfoSet,
            ref interfaceData,
            IntPtr.Zero,
            0,
            out requiredSize,
            IntPtr.Zero);

        if (requiredSize <= 0)
        {
            return null;
        }

        IntPtr detail = Marshal.AllocHGlobal(requiredSize);
        try
        {
            Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
            if (!SetupDiGetDeviceInterfaceDetail(
                deviceInfoSet,
                ref interfaceData,
                detail,
                requiredSize,
                out requiredSize,
                IntPtr.Zero))
            {
                return null;
            }

            return Marshal.PtrToStringUni(new IntPtr(detail.ToInt64() + 4));
        }
        finally
        {
            Marshal.FreeHGlobal(detail);
        }
    }

    private sealed class HidSession : IDisposable
    {
        private readonly HidDeviceInfo device;
        private readonly IntPtr handle;
        private readonly IntPtr readEvent;
        private readonly IntPtr writeEvent;

        public HidSession(HidDeviceInfo device)
        {
            this.device = device;
            handle = CreateFileRaw(
                device.Path,
                0xC0000000,
                3,
                IntPtr.Zero,
                3,
                0x40000000,
                IntPtr.Zero);

            if (handle == new IntPtr(-1))
            {
                int error = Marshal.GetLastWin32Error();
                throw new Win32Exception(error, "Unable to open HID channel.");
            }

            readEvent = CreateEvent(IntPtr.Zero, false, false, IntPtr.Zero);
            writeEvent = CreateEvent(IntPtr.Zero, false, false, IntPtr.Zero);
            if (readEvent == IntPtr.Zero || writeEvent == IntPtr.Zero)
            {
                int error = Marshal.GetLastWin32Error();
                if (readEvent != IntPtr.Zero)
                {
                    CloseHandle(readEvent);
                }

                if (writeEvent != IntPtr.Zero)
                {
                    CloseHandle(writeEvent);
                }

                CloseHandle(handle);
                throw new Win32Exception(error, "Unable to create HID I/O event.");
            }

            if (!HidD_SetNumInputBuffers(handle, 64))
            {
                int error = Marshal.GetLastWin32Error();
                CloseHandle(handle);
                throw new Win32Exception(error, "Unable to set HID input buffers.");
            }

        }

        public byte[] Query(byte[] command, byte[] expectedReplyPrefix)
        {
            byte[] output = new byte[Math.Max(64, (int)device.OutputLength)];
            Array.Copy(command, output, command.Length);

            using (CancellationTokenSource timeout =
                new CancellationTokenSource(TimeSpan.FromMilliseconds(1600)))
            {
                byte[] input = new byte[Math.Max(64, (int)device.InputLength)];
                WriteReport(output, timeout);

                while (true)
                {
                    int length = ReadReport(input, timeout);

                    if (length == 0)
                    {
                        throw new IOException("HID channel disconnected.");
                    }

                    if (length >= 3 &&
                        input[1] == 0xFF &&
                        input[2] == 0xAA)
                    {
                        return input;
                    }

                    if (MatchesCommand(input, command))
                    {
                        return input;
                    }
                }
            }
        }

        private static bool MatchesCommand(byte[] input, byte[] command)
        {
            bool matches = input[0] == command[0] &&
                input[1] == command[1];
            int firstComparedByte = command[1] == 0xA0 ? command.Length : 2;
            for (int index = firstComparedByte;
                matches && index < command.Length;
                index++)
            {
                matches = input[index] == command[index];
            }

            return matches;
        }

        private void WriteReport(
            byte[] output,
            CancellationTokenSource timeout)
        {
            IntPtr buffer = Marshal.AllocHGlobal(output.Length);
            IntPtr overlapped = AllocateOverlapped(writeEvent);
            try
            {
                Marshal.Copy(output, 0, buffer, output.Length);
                ResetEvent(writeEvent);
                int bytesWritten;
                bool started = WriteFile(
                    handle,
                    buffer,
                    output.Length,
                    out bytesWritten,
                    overlapped);
                if (!started)
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error != ErrorIoPending)
                    {
                        throw new Win32Exception(error, "HID write failed.");
                    }

                    WaitForIo(
                        writeEvent,
                        overlapped,
                        timeout,
                        "HID write timed out.");
                    if (!GetOverlappedResult(
                        handle,
                        overlapped,
                        out bytesWritten,
                        false))
                    {
                        throw new Win32Exception(
                            Marshal.GetLastWin32Error(),
                            "HID write failed.");
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(overlapped);
                Marshal.FreeHGlobal(buffer);
            }
        }

        private int ReadReport(
            byte[] input,
            CancellationTokenSource timeout)
        {
            IntPtr buffer = Marshal.AllocHGlobal(input.Length);
            IntPtr overlapped = AllocateOverlapped(readEvent);
            try
            {
                ResetEvent(readEvent);
                int bytesRead;
                bool started = ReadFile(
                    handle,
                    buffer,
                    input.Length,
                    out bytesRead,
                    overlapped);
                if (!started)
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error != ErrorIoPending)
                    {
                        throw new Win32Exception(error, "HID read failed.");
                    }

                    WaitForIo(
                        readEvent,
                        overlapped,
                        timeout,
                        "HID read timed out.");
                    if (!GetOverlappedResult(
                        handle,
                        overlapped,
                        out bytesRead,
                        false))
                    {
                        throw new Win32Exception(
                            Marshal.GetLastWin32Error(),
                            "HID read failed.");
                    }
                }

                Marshal.Copy(buffer, input, 0, bytesRead);
                return bytesRead;
            }
            finally
            {
                Marshal.FreeHGlobal(overlapped);
                Marshal.FreeHGlobal(buffer);
            }
        }

        private IntPtr AllocateOverlapped(IntPtr eventHandle)
        {
            IntPtr pointer = Marshal.AllocHGlobal(
                Marshal.SizeOf(typeof(OVERLAPPED)));
            OVERLAPPED overlapped = new OVERLAPPED();
            overlapped.Event = eventHandle;
            Marshal.StructureToPtr(overlapped, pointer, false);
            return pointer;
        }

        private void WaitForIo(
            IntPtr eventHandle,
            IntPtr overlapped,
            CancellationTokenSource timeout,
            string timeoutMessage)
        {
            int wait = WaitForSingleObject(eventHandle, 1600);
            if (wait == WaitTimeout)
            {
                CancelIoEx(handle, overlapped);
                throw new TimeoutException(timeoutMessage);
            }

            if (wait != WaitObject0)
            {
                throw new Win32Exception(
                    wait,
                    "Waiting for HID I/O failed.");
            }
        }

        public void Dispose()
        {
            if (readEvent != IntPtr.Zero)
            {
                CloseHandle(readEvent);
            }

            if (writeEvent != IntPtr.Zero)
            {
                CloseHandle(writeEvent);
            }

            CloseHandle(handle);
        }
    }
}
