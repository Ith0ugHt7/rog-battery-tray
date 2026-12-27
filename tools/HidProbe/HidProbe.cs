using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

internal static class HidProbe
{
    private const int DIGCF_PRESENT = 0x00000002;
    private const int DIGCF_DEVICEINTERFACE = 0x00000010;
    private const int ERROR_NO_MORE_ITEMS = 259;
    private const int ERROR_IO_PENDING = 997;
    private const int WAIT_OBJECT_0 = 0;
    private const int WAIT_TIMEOUT = 258;
    private const uint FILE_FLAG_OVERLAPPED = 0x40000000;
    private static readonly uint[] ReportDescriptorControlCodes = new uint[]
    {
        0x000B0001,
        0x000B0003,
        0x000B0007,
        0x000B0004
    };

    private static readonly Guid HidInterfaceGuid =
        new Guid("4d1e55b2-f16f-11cf-88cb-001111000030");

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVICE_INTERFACE_DATA
    {
        public int cbSize;
        public Guid InterfaceClassGuid;
        public int Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDD_ATTRIBUTES
    {
        public int Size;
        public ushort VendorID;
        public ushort ProductID;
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

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(
        ref Guid classGuid,
        IntPtr enumerator,
        IntPtr hwndParent,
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

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFile(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetAttributes(IntPtr device, ref HIDD_ATTRIBUTES attributes);

    [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool HidD_GetManufacturerString(
        IntPtr device,
        StringBuilder buffer,
        int bufferLength);

    [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool HidD_GetProductString(
        IntPtr device,
        StringBuilder buffer,
        int bufferLength);

    [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool HidD_GetSerialNumberString(
        IntPtr device,
        StringBuilder buffer,
        int bufferLength);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetPreparsedData(IntPtr device, out IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern int HidP_GetCaps(IntPtr preparsedData, ref HIDP_CAPS capabilities);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        IntPtr device,
        uint ioControlCode,
        IntPtr inputBuffer,
        int inputBufferSize,
        IntPtr outputBuffer,
        int outputBufferSize,
        out int bytesReturned,
        IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadFile(
        IntPtr device,
        byte[] buffer,
        int numberOfBytesToRead,
        out int numberOfBytesRead,
        ref OVERLAPPED overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateEvent(
        IntPtr eventAttributes,
        bool manualReset,
        bool initialState,
        IntPtr name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern int WaitForSingleObject(IntPtr handle, int milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetOverlappedResult(
        IntPtr device,
        ref OVERLAPPED overlapped,
        out int numberOfBytesTransferred,
        bool wait);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CancelIoEx(IntPtr device, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ResetEvent(IntPtr eventHandle);

    private struct GlobalState
    {
        public ushort UsagePage;
        public int LogicalMinimum;
        public int LogicalMaximum;
        public int ReportSize;
        public int ReportCount;
        public int ReportId;
    }

    private struct LocalState
    {
        public List<Usage> Usages;
    }

    private struct Usage
    {
        public ushort Page;
        public ushort Id;
    }

    private static bool monitorReports;
    private static int monitorSeconds = 15;
    private static uint monitorPage;

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        ushort filterVid = 0;
        if (args.Length > 0)
        {
            ushort.TryParse(
                args[0].Replace("0x", string.Empty),
                System.Globalization.NumberStyles.HexNumber,
                null,
                out filterVid);
        }

        if (args.Length > 1 && args[1] == "--monitor")
        {
            monitorReports = true;
            if (args.Length > 2)
            {
                int.TryParse(args[2], out monitorSeconds);
                if (monitorSeconds <= 0)
                {
                    monitorSeconds = 15;
                }
            }

            if (args.Length > 3)
            {
                uint.TryParse(
                    args[3].Replace("0x", string.Empty),
                    System.Globalization.NumberStyles.HexNumber,
                    null,
                    out monitorPage);
            }
        }

        Guid interfaceGuid = HidInterfaceGuid;
        IntPtr deviceInfoSet = SetupDiGetClassDevs(
            ref interfaceGuid,
            IntPtr.Zero,
            IntPtr.Zero,
            DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);

        if (deviceInfoSet == new IntPtr(-1))
        {
            Console.WriteLine("SetupDiGetClassDevs failed: " + Marshal.GetLastWin32Error());
            return 1;
        }

        int found = 0;
        int matched = 0;

        try
        {
            for (int index = 0; ; index++)
            {
                SP_DEVICE_INTERFACE_DATA interfaceData =
                    new SP_DEVICE_INTERFACE_DATA();
                interfaceData.cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));

                if (!SetupDiEnumDeviceInterfaces(
                    deviceInfoSet,
                    IntPtr.Zero,
                    ref interfaceGuid,
                    index,
                    ref interfaceData))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == ERROR_NO_MORE_ITEMS)
                    {
                        break;
                    }

                    Console.WriteLine("SetupDiEnumDeviceInterfaces failed: " + error);
                    break;
                }

                found++;
                string path = GetDevicePath(deviceInfoSet, ref interfaceData);
                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }

                IntPtr handle = CreateFile(
                    path,
                    0x80000000,
                    3,
                    IntPtr.Zero,
                    3,
                    monitorReports ? FILE_FLAG_OVERLAPPED : 0,
                    IntPtr.Zero);

                if (handle == new IntPtr(-1))
                {
                    continue;
                }

                try
                {
                    try
                    {
                    HIDD_ATTRIBUTES attributes = new HIDD_ATTRIBUTES();
                    attributes.Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES));
                    if (!HidD_GetAttributes(handle, ref attributes))
                    {
                        continue;
                    }

                    if (filterVid != 0 && attributes.VendorID != filterVid)
                    {
                        continue;
                    }

                    matched++;
                    PrintDevice(path, handle, attributes);
                    }
                    catch (Exception exception)
                    {
                        Console.WriteLine("Probe error:  " + exception.GetType().Name);
                        Console.WriteLine("Message:      " + exception.Message);
                    }
                }
                finally
                {
                    CloseHandle(handle);
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(deviceInfoSet);
        }

        Console.WriteLine();
        Console.WriteLine("HID interfaces found: " + found);
        Console.WriteLine("Matching interfaces:  " + matched);
        return 0;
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

    private static void PrintDevice(
        string path,
        IntPtr handle,
        HIDD_ATTRIBUTES attributes)
    {
        IntPtr preparsedData;
        HIDP_CAPS caps = new HIDP_CAPS();
        bool hasCaps = HidD_GetPreparsedData(handle, out preparsedData);
        if (hasCaps)
        {
            try
            {
                hasCaps = HidP_GetCaps(preparsedData, ref caps) == 0x00110000;
            }
            finally
            {
                HidD_FreePreparsedData(preparsedData);
            }
        }

        Console.WriteLine(new string('=', 88));
        Console.WriteLine("Path:         " + path);
        Console.WriteLine(string.Format(
            "VID/PID:      {0:X4}:{1:X4}  Version {2:X4}",
            attributes.VendorID,
            attributes.ProductID,
            attributes.VersionNumber));
        Console.WriteLine("Manufacturer: " + GetString(handle, 0));
        Console.WriteLine("Product:      " + GetString(handle, 1));
        Console.WriteLine("Serial:       " + GetString(handle, 2));

        if (!hasCaps)
        {
            Console.WriteLine("HID caps:     unavailable");
            return;
        }

        Console.WriteLine(string.Format(
            "Top usage:    {0:X4}:{1:X4}",
            caps.UsagePage,
            caps.Usage));
        Console.WriteLine(string.Format(
            "Report bytes: input={0}, output={1}, feature={2}",
            caps.InputReportByteLength,
            caps.OutputReportByteLength,
            caps.FeatureReportByteLength));
        Console.WriteLine(string.Format(
            "Collections:  {0}, input values={1}, feature values={2}",
            caps.NumberLinkCollectionNodes,
            caps.NumberInputValueCaps,
            caps.NumberFeatureValueCaps));

        const int descriptorBufferLength = 4096;
        IntPtr descriptorBuffer = Marshal.AllocHGlobal(descriptorBufferLength);
        try
        {
            int descriptorLength = 0;
            uint descriptorControlCode = 0;
            for (int index = 0; index < ReportDescriptorControlCodes.Length; index++)
            {
                uint candidate = ReportDescriptorControlCodes[index];
                bool succeeded = DeviceIoControl(
                    handle,
                    candidate,
                    IntPtr.Zero,
                    0,
                    descriptorBuffer,
                    descriptorBufferLength,
                    out descriptorLength,
                    IntPtr.Zero);
                int candidateError = Marshal.GetLastWin32Error();
                if (succeeded && descriptorLength > 0)
                {
                    descriptorControlCode = candidate;
                    break;
                }

                Console.WriteLine(string.Format(
                    "Descriptor:   IOCTL {0:X8} failed (Win32 {1})",
                    candidate,
                    candidateError));
            }

            if (descriptorControlCode == 0 || descriptorLength <= 0)
            {
                Console.WriteLine(string.Format(
                    "Descriptor:   unavailable (Win32 {0})",
                    Marshal.GetLastWin32Error()));
            }
            else
            {
                byte[] descriptor = new byte[descriptorBufferLength];
                Marshal.Copy(descriptorBuffer, descriptor, 0, descriptor.Length);

                Console.WriteLine(string.Format(
                    "Descriptor:   ({0} bytes, IOCTL {1:X8}) {2}",
                    descriptorLength,
                    descriptorControlCode,
                    ToHex(descriptor, descriptorLength)));
                Console.Out.Flush();
                PrintReportSummary(descriptor, descriptorLength);
                Console.Out.Flush();
            }
        }
        finally
        {
            Marshal.FreeHGlobal(descriptorBuffer);
        }

        if (monitorReports &&
            caps.UsagePage >= 0xFF00 &&
            caps.InputReportByteLength >= 64 &&
            (monitorPage == 0 || caps.UsagePage == monitorPage))
        {
            MonitorInputReports(handle, path, caps.InputReportByteLength);
        }
    }

    private static void MonitorInputReports(
        IntPtr handle,
        string path,
        int reportLength)
    {
        if (reportLength <= 0)
        {
            return;
        }

        Console.WriteLine(string.Format(
            "Monitor:      reading input reports for {0}s",
            monitorSeconds));
        Console.Out.Flush();

        IntPtr readEvent = CreateEvent(IntPtr.Zero, true, false, IntPtr.Zero);
        if (readEvent == IntPtr.Zero)
        {
            Console.WriteLine("CreateEvent failed: " + Marshal.GetLastWin32Error());
            return;
        }

        try
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(monitorSeconds);
            byte[] buffer = new byte[Math.Max(reportLength, 64)];

            while (DateTime.UtcNow < deadline)
            {
                ResetEvent(readEvent);
                OVERLAPPED overlapped = new OVERLAPPED();
                overlapped.Event = readEvent;

                int bytesRead;
                bool started = ReadFile(
                    handle,
                    buffer,
                    buffer.Length,
                    out bytesRead,
                    ref overlapped);
                if (!started)
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error != ERROR_IO_PENDING)
                    {
                        Console.WriteLine("ReadFile failed: " + error);
                        break;
                    }

                    int remaining = (int)Math.Max(
                        1,
                        Math.Min(
                            int.MaxValue,
                            (deadline - DateTime.UtcNow).TotalMilliseconds));
                    int wait = WaitForSingleObject(readEvent, remaining);
                    if (wait == WAIT_TIMEOUT)
                    {
                        CancelIoEx(handle, IntPtr.Zero);
                        break;
                    }

                    if (wait != WAIT_OBJECT_0)
                    {
                        Console.WriteLine("Wait failed: " + wait);
                        break;
                    }

                    if (!GetOverlappedResult(
                        handle,
                        ref overlapped,
                        out bytesRead,
                        false))
                    {
                        Console.WriteLine(
                            "GetOverlappedResult failed: " +
                            Marshal.GetLastWin32Error());
                        break;
                    }
                }

                if (bytesRead <= 0)
                {
                    continue;
                }

                Console.WriteLine(string.Format(
                    "{0:HH:mm:ss.fff} len={1} {2}",
                    DateTime.Now,
                    bytesRead,
                    ToHex(buffer, bytesRead)));
                Console.Out.Flush();
            }
        }
        finally
        {
            CloseHandle(readEvent);
        }
    }

    private static string GetString(IntPtr handle, int kind)
    {
        StringBuilder buffer = new StringBuilder(512);
        bool result;

        if (kind == 0)
        {
            result = HidD_GetManufacturerString(handle, buffer, buffer.Capacity * 2);
        }
        else if (kind == 1)
        {
            result = HidD_GetProductString(handle, buffer, buffer.Capacity * 2);
        }
        else
        {
            result = HidD_GetSerialNumberString(handle, buffer, buffer.Capacity * 2);
        }

        return result ? buffer.ToString() : string.Empty;
    }

    private static void PrintReportSummary(byte[] descriptor, int length)
    {
        GlobalState global = new GlobalState();
        LocalState local = new LocalState();
        local.Usages = new List<Usage>();
        Stack<GlobalState> globals = new Stack<GlobalState>();

        int offset = 0;
        while (offset < length)
        {
            byte prefix = descriptor[offset++];
            if (prefix == 0xFE)
            {
                if (offset + 2 > length)
                {
                    break;
                }

                int longSize = descriptor[offset];
                offset += 2;
                offset += longSize;
                continue;
            }

            int itemSize = prefix & 0x03;
            if (itemSize == 3)
            {
                itemSize = 4;
            }

            int tag = (prefix >> 4) & 0x0F;
            int type = (prefix >> 2) & 0x03;
            uint data = ReadUnsigned(descriptor, offset, itemSize, length);
            int signedData = ReadSigned(descriptor, offset, itemSize, length);
            offset += itemSize;

            if (type == 1)
            {
                switch (tag)
                {
                    case 0x0:
                        global.UsagePage = (ushort)data;
                        break;
                    case 0x1:
                        global.LogicalMinimum = signedData;
                        break;
                    case 0x2:
                        global.LogicalMaximum = signedData;
                        break;
                    case 0x7:
                        global.ReportSize = (int)data;
                        break;
                    case 0x8:
                        global.ReportId = (int)data;
                        break;
                    case 0x9:
                        global.ReportCount = (int)data;
                        break;
                    case 0xA:
                        globals.Push(global);
                        break;
                    case 0xB:
                        if (globals.Count > 0)
                        {
                            global = globals.Pop();
                        }
                        break;
                }
            }
            else if (type == 2)
            {
                if (tag == 0x0)
                {
                    AddUsage(local.Usages, data, itemSize, global.UsagePage);
                }
                else if (tag == 0x1)
                {
                    AddUsage(local.Usages, data, itemSize, global.UsagePage);
                }
                else if (tag == 0x2)
                {
                    ushort maxUsage = itemSize == 4 ? (ushort)data : (ushort)(data & 0xFFFF);
                    AddUsageRange(local.Usages, global.UsagePage, maxUsage);
                }
            }
            else if (type == 0 && (tag == 0x8 || tag == 0x9 || tag == 0xB))
            {
                if (IsBatteryUsagePage(global.UsagePage) || IsVendorUsagePage(global.UsagePage))
                {
                    Console.WriteLine(string.Format(
                        "  {0,-7} id={1,-3} page={2:X4} usages={3} logical={4}..{5} size={6} count={7}",
                        tag == 0x8 ? "Input" : tag == 0x9 ? "Output" : "Feature",
                        global.ReportId,
                        global.UsagePage,
                        FormatUsages(local.Usages),
                        global.LogicalMinimum,
                        global.LogicalMaximum,
                        global.ReportSize,
                        global.ReportCount));
                }

                local.Usages.Clear();
            }
            else if (type == 0 && tag == 0xA)
            {
                local.Usages.Clear();
            }
        }
    }

    private static void AddUsage(
        List<Usage> usages,
        uint data,
        int itemSize,
        ushort globalPage)
    {
        Usage usage = new Usage();
        if (itemSize == 4)
        {
            usage.Page = (ushort)(data >> 16);
            usage.Id = (ushort)(data & 0xFFFF);
        }
        else
        {
            usage.Page = globalPage;
            usage.Id = (ushort)(data & 0xFFFF);
        }

        usages.Add(usage);
    }

    private static void AddUsageRange(
        List<Usage> usages,
        ushort page,
        ushort maxUsage)
    {
        if (usages.Count == 0)
        {
            return;
        }

        ushort minUsage = usages[usages.Count - 1].Id;
        if (maxUsage < minUsage || maxUsage - minUsage > 256)
        {
            return;
        }

        for (int usage = minUsage + 1; usage <= maxUsage; usage++)
        {
            Usage item = new Usage();
            item.Page = page;
            item.Id = (ushort)usage;
            usages.Add(item);
        }
    }

    private static bool IsBatteryUsagePage(ushort page)
    {
        return page == 0x0006;
    }

    private static bool IsVendorUsagePage(ushort page)
    {
        return page >= 0xFF00;
    }

    private static string FormatUsages(List<Usage> usages)
    {
        if (usages.Count == 0)
        {
            return "-";
        }

        StringBuilder value = new StringBuilder();
        for (int index = 0; index < usages.Count; index++)
        {
            if (index > 0)
            {
                value.Append(',');
            }

            value.AppendFormat("{0:X4}:{1:X4}", usages[index].Page, usages[index].Id);
        }

        return value.ToString();
    }

    private static uint ReadUnsigned(byte[] data, int offset, int size, int length)
    {
        uint value = 0;
        for (int index = 0; index < size && offset + index < length; index++)
        {
            value |= (uint)data[offset + index] << (index * 8);
        }

        return value;
    }

    private static int ReadSigned(byte[] data, int offset, int size, int length)
    {
        if (size == 0)
        {
            return 0;
        }

        uint value = ReadUnsigned(data, offset, size, length);
        int bits = size * 8;
        if (bits < 32 && (value & (1u << (bits - 1))) != 0)
        {
            value |= uint.MaxValue << bits;
        }

        return unchecked((int)value);
    }

    private static string ToHex(byte[] data, int length)
    {
        StringBuilder value = new StringBuilder(length * 3);
        for (int index = 0; index < length; index++)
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
