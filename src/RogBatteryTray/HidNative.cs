using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace RogBatteryTray
{
    internal sealed class HidDevice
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

    internal sealed class HidSession : IDisposable
    {
        private const int ErrorIoPending = 997;
        private const int WaitObject0 = 0;
        private const int WaitTimeout = 258;

        [StructLayout(LayoutKind.Sequential)]
        private struct OVERLAPPED
        {
            public IntPtr Internal;
            public IntPtr InternalHigh;
            public int Offset;
            public int OffsetHigh;
            public IntPtr Event;
        }

        private readonly HidDevice device;
        private readonly IntPtr handle;
        private readonly IntPtr readEvent;
        private readonly IntPtr writeEvent;
        private bool disposed;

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

        [DllImport("hid.dll", SetLastError = true)]
        private static extern bool HidD_SetNumInputBuffers(
            IntPtr handle,
            uint numberBuffers);

        public HidSession(HidDevice device)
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
                throw new Win32Exception(error, "Unable to open the HID channel.");
            }

            if (!HidD_SetNumInputBuffers(handle, 64))
            {
                int error = Marshal.GetLastWin32Error();
                CloseHandle(handle);
                throw new Win32Exception(error, "Unable to set HID input buffers.");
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
                throw new Win32Exception(error, "Unable to create HID I/O events.");
            }
        }

        public byte[] Query(byte[] command, int timeoutMilliseconds)
        {
            ThrowIfDisposed();
            if (command.Length > device.OutputLength)
            {
                throw new InvalidOperationException("Command is larger than the HID output report.");
            }

            byte[] output = new byte[Math.Max(64, (int)device.OutputLength)];
            Array.Copy(command, output, command.Length);
            WriteReport(output);

            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);
            byte[] input = new byte[Math.Max(64, (int)device.InputLength)];

            while (DateTime.UtcNow < deadline)
            {
                int remaining = (int)Math.Max(
                    1,
                    Math.Min(1000, (deadline - DateTime.UtcNow).TotalMilliseconds));
                int length = ReadReport(input, remaining);
                if (length <= 0)
                {
                    continue;
                }

                if (length >= 3 && input[1] == 0xFF && input[2] == 0xAA)
                {
                    return input;
                }

                if (Matches(input, command))
                {
                    return input;
                }
            }

            throw new TimeoutException("The receiver did not answer the query.");
        }

        private void WriteReport(byte[] output)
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

                    WaitForIo(writeEvent, overlapped, 1000, "HID write timed out.");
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

        private int ReadReport(byte[] input, int timeoutMilliseconds)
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

                    int wait = WaitForSingleObject(readEvent, timeoutMilliseconds);
                    if (wait == WaitTimeout)
                    {
                        CancelIoEx(handle, overlapped);
                        GetOverlappedResult(
                            handle,
                            overlapped,
                            out bytesRead,
                            true);
                        return -1;
                    }

                    if (wait != WaitObject0 ||
                        !GetOverlappedResult(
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

        private static IntPtr AllocateOverlapped(IntPtr eventHandle)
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
            int timeoutMilliseconds,
            string timeoutMessage)
        {
            int wait = WaitForSingleObject(eventHandle, timeoutMilliseconds);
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

        private static bool Matches(byte[] input, byte[] command)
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

        private void ThrowIfDisposed()
        {
            if (disposed)
            {
                throw new ObjectDisposedException("HidSession");
            }
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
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

    internal static class HidNative
    {
        private const ushort AsusVendorId = 0x0B05;
        private const int ErrorNoMoreItems = 259;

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
        internal static extern SafeFileHandle CreateFile(
            string fileName,
            uint desiredAccess,
            uint shareMode,
            IntPtr securityAttributes,
            uint creationDisposition,
            uint flagsAndAttributes,
            IntPtr templateFile);

        public static List<HidDevice> EnumerateAsusDevices()
        {
            List<HidDevice> result = new List<HidDevice>();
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
                        if (error == ErrorNoMoreItems)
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

                        HidDevice device = ReadDeviceInfo(handle, path);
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

        private static HidDevice ReadDeviceInfo(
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
                            byte reportId = Marshal.ReadByte(
                                valueCaps,
                                index * 72 + 2);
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
            outputIds.Sort();

            HidDevice info = new HidDevice();
            info.Path = path;
            info.VendorId = attributes.VendorId;
            info.ProductId = attributes.ProductId;
            info.UsagePage = caps.UsagePage;
            info.Usage = caps.Usage;
            info.InputLength = caps.InputReportByteLength;
            info.OutputLength = caps.OutputReportByteLength;
            info.ProductName = product.ToString();
            info.OutputIds = outputIds;
            return info;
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
    }
}
